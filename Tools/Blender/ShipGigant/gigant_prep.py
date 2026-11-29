"""T-GIGANT01: подготовка .blend «Гигант» к Unity.

Режимы:
    blender -b --python gigant_prep.py -- --mode dry-run
    blender -b --python gigant_prep.py -- --mode apply

Сухой прогон ничего не меняет: только печатает/пишет статистику.
Apply: чистка материалов, 5 групп, батчи (зона x материал x <=60k верт.),
двери вырезаются в JSON-манифест, прокси-коллайдеры в JSON, экспорт одного FBX.
"""
import bpy
import bmesh
import json
import math
import os
import re
import sys
import time
import traceback
from collections import Counter, defaultdict
from mathutils import Vector

SRC = r"Q:\Yandex.disk\Yandex.Disk\Project-C\models\ships\Gigant\ProjectC_ship_gigant_v2_1_1_1.blend"
PROJECT = r"C:\Projects\ProjectC_client"
OUT_DIR = os.path.join(PROJECT, "Tools", "Blender", "ShipGigant", "_out")
DOC_DIR = os.path.join(PROJECT, "docs", "dev", "gigant")
FBX_REL = r"Assets\_Project\Art\Models\Ships\Gigant\Gigant_VIS.fbx"

MAX_VERTS = 60000
BOLT_TARGET_TRIS = 200000

LOG_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "_out", "apply.log")


def _log_print(*args, **kwargs):
    kwargs["flush"] = True
    builtins_print(*args, **kwargs)
    try:
        os.makedirs(os.path.dirname(LOG_PATH), exist_ok=True)
        with open(LOG_PATH, "a", encoding="utf-8") as f:
            f.write(" ".join(str(a) for a in args) + "\n")
    except Exception:
        pass


builtins_print = print
print = _log_print

PART_TOKENS = {
    "WALL", "WALLS", "BULKHEAD", "FLOOR", "CEILING", "BOLTS", "BOLT", "MARKS",
    "PANELS", "BEAMS", "LAMP", "LAMPS", "LIGHTS", "BODY", "TOP", "LEGS", "SHELF",
    "BUNK", "DOOR", "FRAME", "LEAF", "HANDLES", "HANDLE", "HINGE", "HINGES",
    "STORAGE", "CRATES", "RACK", "BENCH", "TABLE", "CHAIR", "SCREEN", "PIPES",
    "PIPE", "TRIM", "SHELL", "SKIRT", "RAIL", "RAILS", "POSTS", "STOP", "SILL",
    "LINTEL", "BEAM", "TRACK", "SHOE", "CAB", "FIT", "FURN", "FURNITURE",
    "SHOP", "ROOM", "HALL",
}

FAMILY_MAP = {
    "Metal_Steel_Dark": "M_PC_Steel_v2_Dark",
    "Metal_Bronze": "M_PC_Bronze",
    "Metal_Brass": "M_PC_Bronze_Brass",
    "Metal_Bronze_Dark": "M_PC_Bronze_Dark",
    "Metal_Rust_Worn": "M_PC_IronRust",
    "Deck_Plating": "M_PC_Plate",
    "Lamp_Emissive": "M_PC_Lantern",
    "Glass_Lamp_Warm": "M_PC_Lantern",
    "Lamp_Glass_Warm": "M_PC_Lantern",
    "Glass_Clear_Tinted": "M_PC_Glass_Dark",
    "Glass_Nav_Green": "M_PC_Lantern_Green",
    "Glass_Nav_Red": "M_PC_Lantern_Red",
    "Glass_Nav_White": "M_PC_Glass",
}

# Окна/остекление, у которых в исходнике стоит металлический материал:
# без этого они уезжают в бронзу/сталь и стекло выглядит глухим.
# Матчим только полотно, не рамы/откосы/штапики и не плафоны ламп (*_LAMP_*_GLASS).
GLASS_OBJECT_RE = re.compile(r"(GLAZING(_GLASS)?_A|WINDOWS?_GLASS(_A)?)$")


def is_glass_object(obj_name):
    base = re.sub(r"\.\d+$", "", obj_name or "").upper()
    return bool(GLASS_OBJECT_RE.search(base))


def argv_mode():
    mode = "dry-run"
    if "--" in sys.argv:
        args = sys.argv[sys.argv.index("--") + 1:]
        if "--mode" in args:
            mode = args[args.index("--mode") + 1]
    return mode


def family_of(mat_name):
    base = re.sub(r"\.\d+$", "", mat_name or "")
    if base in FAMILY_MAP:
        return FAMILY_MAP[base]
    if base.startswith("Glass_"):
        return "M_PC_Glass"
    if base.startswith("Lamp_") or "Emissive" in base:
        return "M_PC_Lantern"
    if "Bronze_Dark" in base:
        return "M_PC_Bronze_Dark"
    if "Brass" in base:
        return "M_PC_Bronze_Brass"
    if "Bronze" in base:
        return "M_PC_Bronze"
    if "Rust" in base:
        return "M_PC_IronRust"
    if "Deck" in base or "Plate" in base:
        return "M_PC_Plate"
    return "M_PC_Steel_v2_Dark"


COL_PARENT = {}
COL_CHILDREN = {}
OBJ_COLS = {}


def build_collection_maps():
    COL_PARENT.clear()
    COL_CHILDREN.clear()
    OBJ_COLS.clear()
    for c in bpy.data.collections:
        COL_CHILDREN[c.name] = [ch.name for ch in c.children]
        for ch in c.children:
            COL_PARENT[ch.name] = c.name
        for o in c.objects:
            OBJ_COLS.setdefault(o.name, []).append(c.name)


def object_collection(obj):
    cols = OBJ_COLS.get(obj.name)
    if not cols:
        return None
    return min(cols, key=lambda x: len(COL_CHILDREN.get(x, ())))


def path_of(obj, parent_name):
    c = object_collection(obj)
    parts = []
    guard = 0
    while c is not None and guard < 64:
        parts.append(c)
        guard += 1
        if c == parent_name:
            break
        c = COL_PARENT.get(c)
    parts.reverse()
    return "/".join(parts)


def blob_bbox(obj):
    pts = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return mn, mx


def clip_poly_axis(poly, axis, bound, keep_ge):
    """Сазерленд-Ходжман: отрезать полуплоскостью одну ось полигона."""
    out = []
    n = len(poly)
    for i in range(n):
        a = poly[i]
        b = poly[(i + 1) % n]
        da = (a[axis] - bound) if keep_ge else (bound - a[axis])
        db = (b[axis] - bound) if keep_ge else (bound - b[axis])
        if da >= 0.0:
            out.append(a)
        if (da >= 0.0) != (db >= 0.0):
            t = da / (da - db)
            out.append((a[0] + (b[0] - a[0]) * t,
                        a[1] + (b[1] - a[1]) * t,
                        a[2] + (b[2] - a[2]) * t))
    return out


def clip_tri_to_box(tri, bmn, bmx):
    """Пересечение треугольника с ячейкой сетки; None — мимо."""
    poly = tri
    for axis in (0, 1, 2):
        poly = clip_poly_axis(poly, axis, bmn[axis], True)
        if len(poly) < 3:
            return None
        poly = clip_poly_axis(poly, axis, bmx[axis], False)
        if len(poly) < 3:
            return None
    return poly


def deck_of(path, name):
    p = path.upper()
    n = name.upper()
    if "/F3_VERTICAL" in p or "/F3_LIFTS" in p:
        return "ST"
    if "/F6_SHELL" in p:
        return "F6"
    if "/F2_DECKS" in p or "DECK_SLAB" in n:
        return "F2"
    if "/T1_DECK" in p:
        return "T1"
    if "/T2_DECK" in p:
        return "T2"
    if "/T3_DECK" in p:
        return "T3"
    if "/D4" in p:
        return "D4"
    if "/D3" in p:
        return "D3"
    if "МАШИННОЕ" in p:
        return "D1"
    if "ЖИЛОЕ" in p:
        return "D2"
    if "/F7_DETAILS" in p:
        return "F7"
    return "X"


def section_of(center_y):
    if center_y < -60.0:
        return "FWD"
    if center_y > 60.0:
        return "AFT"
    return "MID"


def classify(path, name):
    p = path.upper()
    n = name.upper()
    if any(k in p for k in ("/F3_VERTICAL", "/F3_LIFTS")) or any(
            k in n for k in ("STAIR", "LADDER", "LIFT")):
        return "SHIP_STAIRS"
    if re.search(r"(^|_)LF[12](_|$)", n):
        return "SHIP_STAIRS"
    if any(k in p for k in ("/F6_SHELL", "/T1_DECK", "/T2_DECK", "/T3_DECK")):
        if "INTERIOR" not in p:
            return "SHIP_HULL"
    if "/F7_DETAILS" in p and ("GATE_" in n or "NAV_LIGHT" in n):
        return "SHIP_HULL"
    if "/F2_DECKS" in p or "DECK_SLAB" in n or "DECK_PLATE" in n or "_FLOOR" in n:
        return "SHIP_DECKS"
    if any(k in n for k in ("WALL", "BULKHEAD", "DOORWALL")) or "/F4_ROOM_WALLS" in p:
        return "SHIP_WALLS"
    return "SHIP_INTERIOR"


def is_bolt(name):
    return "BOLT" in name.upper()


def zone_key(path, name):
    tokens = path.upper().split("/")[1:]
    out = []
    for t in tokens:
        for part in t.split("_"):
            if part in PART_TOKENS and len(out) >= 2:
                break
            out.append(part)
        if len(out) >= 3:
            break
    if out:
        return "_".join(out[:3])
    return re.sub(r"[^A-Za-z0-9]+", "_", name.upper())[:24]


def main():
    mode = argv_mode()
    t0 = time.time()
    bpy.ops.wm.open_mainfile(filepath=SRC, load_ui=False)
    build_collection_maps()
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(DOC_DIR, exist_ok=True)

    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    info = {}
    nose_y = []
    stern_y = []
    for idx, o in enumerate(meshes):
        me = o.data
        mn, mx = blob_bbox(o)
        info[o.name] = {
            "tris": sum(p.loop_total - 2 for p in me.polygons),
            "verts": len(me.vertices),
            "min": (mn.x, mn.y, mn.z),
            "max": (mx.x, mx.y, mx.z),
            "path": path_of(o, "Ship_Gigant"),
        }
        n = o.name.upper()
        if n.startswith("NOSE_") or "NOSE_STEM" in n:
            nose_y.append((mn.y + mx.y) * 0.5)
        if n.startswith("STERN_") or "STERN_CAP" in n:
            stern_y.append((mn.y + mx.y) * 0.5)
        if idx % 4000 == 0:
            print("INFO %d/%d %.1fs" % (idx, len(meshes), time.time() - t0), flush=True)
    print("INFO done %.1fs" % (time.time() - t0), flush=True)
    nose_y = min(nose_y) if nose_y else -203.8
    stern_y = max(stern_y) if stern_y else 200.4
    print("AXIS nose_y=%.2f stern_y=%.2f" % (nose_y, stern_y))

    # --- двери: сборка = родитель коллекции листа >=1.5 м -------------------
    parent_of = {}
    for c in bpy.data.collections:
        for ch in c.children:
            parent_of[ch.name] = c.name

    leaf_large = []
    leaf_hist = Counter()
    for o in meshes:
        if "LEAF" not in o.name.upper():
            continue
        mn, mx = info[o.name]["min"], info[o.name]["max"]
        maxdim = max(mx[i] - mn[i] for i in range(3))
        leaf_hist["<1.5" if maxdim < 1.5 else "<1.9" if maxdim < 1.9 else ">=1.9"] += 1
        if maxdim >= 1.9:
            leaf_large.append(o.name)
    print("LEAF histogram", dict(leaf_hist))
    leaf_cols = set()
    for o in meshes:
        if o.name in leaf_large:
            for c in OBJ_COLS.get(o.name, ()):
                leaf_cols.add(c)

    assembly_cols = set()
    for col in leaf_cols:
        parent = parent_of.get(col)
        assembly_cols.add(parent if parent else col)

    def collect(col_name, acc):
        if col_name in acc:
            return
        acc.add(col_name)
        for ch in COL_CHILDREN.get(col_name, ()):
            collect(ch, acc)

    assembly_all = set()
    for a in assembly_cols:
        collect(a, assembly_all)
    door_objs = set()
    for o in meshes:
        for c in OBJ_COLS.get(o.name, ()):
            if c in assembly_all:
                door_objs.add(o.name)
                break
    # крупные ворота/рампы вне сборок
    for o in meshes:
        n = o.name.upper()
        if o.name in door_objs:
            continue
        if ("DOOR" in n or "GATE_" in n) and "LOCKER" not in n:
            mn, mx = info[o.name]["min"], info[o.name]["max"]
            if max(mx[i] - mn[i] for i in range(3)) >= 1.5:
                door_objs.add(o.name)

    door_tris = sum(info[n]["tris"] for n in door_objs)
    print("DOORS assemblies=%d objects=%d leaves_large=%d tris=%d"
          % (len(assembly_cols), len(door_objs), len(leaf_large), door_tris))

    # мусор вне корпуса: детали, улетевшие по X дальше ±60 м
    strays = [n for n, i in info.items() if abs((i["min"][0] + i["max"][0]) * 0.5) > 60.0]
    if strays:
        print("STRAYS", len(strays), strays[:10])
        bpy.data.batch_remove([bpy.data.objects[n] for n in strays if n in bpy.data.objects])
        for n in strays:
            info.pop(n, None)
            door_objs.discard(n)
        meshes = [o for o in bpy.data.objects if o.type == "MESH"]

    # --- классификация -----------------------------------------------------
    groups = Counter()
    group_tris = Counter()
    group_verts = Counter()
    cells = Counter()
    cell_verts = Counter()
    bolt_tris = 0
    for o in meshes:
        if o.name not in info:
            continue
        if o.name in door_objs:
            continue
        it = info[o.name]
        g = classify(it["path"], o.name)
        deck = deck_of(it["path"], o.name)
        cy = (it["min"][1] + it["max"][1]) * 0.5
        cell = "%s_%s_%s" % (g.replace("SHIP_", ""), deck, section_of(cy))
        groups[g] += 1
        group_tris[g] += it["tris"]
        group_verts[g] += it["verts"]
        cells[cell] += 1
        cell_verts[cell] += it["verts"]
        if is_bolt(o.name):
            bolt_tris += it["tris"]

    print("GROUPS")
    total_t = sum(group_tris.values())
    for g in sorted(groups, key=lambda x: -group_tris[x]):
        print("  %-14s obj=%6d tris=%9d (%5.1f%%) verts=%8d chunks=%d"
              % (g, groups[g], group_tris[g], 100.0 * group_tris[g] / total_t,
                 group_verts[g], int(math.ceil(group_verts[g] / MAX_VERTS))))
    print("BOLT tris=%d" % bolt_tris)
    print("CELLS", len(cells))
    for c in sorted(cell_verts, key=lambda x: -cell_verts[x])[:20]:
        print("  %-22s verts=%7d chunks~%d" % (c, cell_verts[c], int(math.ceil(cell_verts[c] / MAX_VERTS))))

    stats = {
        "mode": mode,
        "nose_y": nose_y,
        "stern_y": stern_y,
        "objects": len(meshes),
        "tris": sum(i["tris"] for i in info.values()),
        "verts": sum(i["verts"] for i in info.values()),
        "doors": {"assemblies": len(assembly_cols), "objects": len(door_objs),
                  "leaves_large": len(leaf_large), "tris": door_tris},
        "groups": {g: {"objects": groups[g], "tris": group_tris[g], "verts": group_verts[g]} for g in groups},
        "bolt_tris": bolt_tris,
        "cells": {c: {"objects": cells[c], "verts": cell_verts[c]} for c in cells},
    }
    with open(os.path.join(OUT_DIR, "dryrun_stats.json"), "w", encoding="utf-8") as f:
        json.dump(stats, f, ensure_ascii=False, indent=1)

    if mode != "apply":
        print("DRY-RUN done in %.1fs" % (time.time() - t0))
        return

    # ===================== APPLY ==========================================
    if bpy.context.object is not None and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    for o in bpy.data.objects:
        if o.hide_viewport:
            o.hide_viewport = False
        if o.hide_select:
            o.hide_select = False
        if o.hide_get():
            o.hide_set(False)

    def unhide_lc(lc):
        if lc.exclude:
            lc.exclude = False
        if lc.hide_viewport:
            lc.hide_viewport = False
        for ch in lc.children:
            unhide_lc(ch)

    unhide_lc(bpy.context.view_layer.layer_collection)
    if any(lc.exclude for lc in bpy.context.view_layer.layer_collection.children):
        bpy.context.view_layer.update()

    # 1. материалы: снять неиспользуемые слоты, привести к палитре ---------
    palette = {}
    for o in meshes:
        if o.name not in info:
            continue
        me = o.data
        used = sorted({p.material_index for p in me.polygons})
        old_mats = [s.material for s in o.material_slots]
        new_mats = []
        remap = {}
        glazing = is_glass_object(o.name)
        for idx in used:
            src = old_mats[idx] if idx < len(old_mats) else None
            target_name = family_of(src.name if src else "")
            if glazing:
                target_name = "M_PC_Glass_Dark"
            elif classify(info[o.name]["path"], o.name) == "SHIP_HULL" and target_name == "M_PC_Steel_v2_Dark":
                target_name = "M_PC_Steel_v2_Hull_Dark"
            if target_name not in palette:
                mat = bpy.data.materials.get(target_name)
                if mat is None:
                    mat = bpy.data.materials.new(target_name)
                    mat.use_nodes = True
                palette[target_name] = mat
            remap[idx] = len(new_mats)
            new_mats.append(palette[target_name])
        for p in me.polygons:
            p.material_index = remap.get(p.material_index, 0)
        me.materials.clear()
        for m in new_mats:
            me.materials.append(m)
    print("MATERIALS", {k: v.users for k, v in palette.items()})
    glass_objs = sorted(o.name for o in meshes if is_glass_object(o.name))
    print("GLAZING OBJECTS", len(glass_objs), glass_objs[:24])
    print("PHASE materials done %.1fs" % (time.time() - t0))

    # 2. двери и коллайдеры ------------------------------------------------
    # Деки и лестницы — AABB объектов (плоские, этого достаточно).
    # Корпус и стены — тайлы по треугольникам: один меш обшивки на 400 м
    # в AABB давал монолит 76x400x14 и заполнял машинное отделение.
    TILE_MAX = {"SHIP_HULL": 30.0, "SHIP_WALLS": 24.0}
    collider_groups = defaultdict(list)

    def split_single_tri(tri, tmn, tmx, max_dim):
        """Один крупный треугольник режем слэбами вдоль длинной оси."""
        size = [tmx[i] - tmn[i] for i in range(3)]
        axis = size.index(max(size))
        n = max(1, int(math.ceil(size[axis] / max_dim)))
        step = size[axis] / n
        out = []
        for k in range(n):
            lo = list(tmn)
            hi = list(tmx)
            lo[axis] = tmn[axis] + k * step
            hi[axis] = lo[axis] + step
            poly = clip_tri_to_box(tri, lo, hi)
            if poly is None:
                continue
            pmn = [min(v[i] for v in poly) for i in range(3)]
            pmx = [max(v[i] for v in poly) for i in range(3)]
            if max(pmx[i] - pmn[i] for i in range(3)) < 0.15:
                continue
            out.append((pmn, pmx))
        return out

    def kd_split(items, max_dim, depth, out):
        mn = [min(it[1][i] for it in items) for i in range(3)]
        mx = [max(it[2][i] for it in items) for i in range(3)]
        size = [mx[i] - mn[i] for i in range(3)]
        if max(size) <= max_dim:
            out.append((mn, mx))
            return
        if len(items) == 1:
            out.extend(split_single_tri(items[0][0], mn, mx, max_dim))
            return
        if depth >= 12:
            # страховка: редкая геометрия, где медиана не сжимает габарит
            for it in items:
                out.extend(split_single_tri(it[0], it[1], it[2], max_dim))
            return
        axis = size.index(max(size))
        # медианный сплит: половина треугольников в каждую ветку,
        # габарит сжимается на каждом уровне даже при неравномерной плотности
        items = sorted(items, key=lambda it: it[3][axis])
        h = len(items) // 2
        kd_split(items[:h], max_dim, depth + 1, out)
        kd_split(items[h:], max_dim, depth + 1, out)

    def surface_boxes(o, max_dim):
        """AABB листьев k-d дерева по треугольникам (поверхность, не объём)."""
        me = o.data
        mw = o.matrix_world
        verts = [mw @ v.co for v in me.vertices]
        items = []
        for p in me.polygons:
            idx = p.vertices
            if len(idx) < 3:
                continue
            v0 = verts[idx[0]]
            for k in range(1, len(idx) - 1):
                a = verts[idx[k]]
                b = verts[idx[k + 1]]
                tri = ((v0.x, v0.y, v0.z), (a.x, a.y, a.z), (b.x, b.y, b.z))
                tmn = [min(v[i] for v in tri) for i in range(3)]
                tmx = [max(v[i] for v in tri) for i in range(3)]
                c = [(tmn[i] + tmx[i]) * 0.5 for i in range(3)]
                items.append((tri, tmn, tmx, c))
        out = []
        if items:
            kd_split(items, max_dim, 0, out)
        return out

    def step_boxes(o, slice_z):
        """Лестницы: тонкие плиты по Z (проступи), чтобы по ним можно было идти."""
        me = o.data
        mw = o.matrix_world
        verts = [mw @ v.co for v in me.vertices]
        cells = {}
        for p in me.polygons:
            idx = p.vertices
            if len(idx) < 3:
                continue
            v0 = verts[idx[0]]
            for k in range(1, len(idx) - 1):
                a = verts[idx[k]]
                b = verts[idx[k + 1]]
                tri = ((v0.x, v0.y, v0.z), (a.x, a.y, a.z), (b.x, b.y, b.z))
                z0 = min(v[2] for v in tri)
                z1 = max(v[2] for v in tri)
                for iz in range(int(math.floor(z0 / slice_z)), int(math.floor(z1 / slice_z)) + 1):
                    poly = clip_tri_to_box(
                        tri,
                        (-1e6, -1e6, iz * slice_z),
                        (1e6, 1e6, (iz + 1) * slice_z),
                    )
                    if poly is None:
                        continue
                    pmn = [min(v[i] for v in poly) for i in range(3)]
                    pmx = [max(v[i] for v in poly) for i in range(3)]
                    cell = cells.get(iz)
                    if cell is None:
                        cells[iz] = [pmn, pmx]
                    else:
                        for i in range(3):
                            cell[0][i] = min(cell[0][i], pmn[i])
                            cell[1][i] = max(cell[1][i], pmx[i])
        return [tuple(c) for c in cells.values()]

    for o in meshes:
        if o.name not in info:
            continue
        if o.name in door_objs:
            continue
        it = info[o.name]
        g = classify(it["path"], o.name)
        if g not in ("SHIP_DECKS", "SHIP_WALLS", "SHIP_HULL", "SHIP_STAIRS"):
            continue
        mn, mx = it["min"], it["max"]
        size = [mx[i] - mn[i] for i in range(3)]
        if max(size) < 0.12 or min(size) < 0.02:
            continue
        deck = deck_of(it["path"], o.name)
        cy = (mn[1] + mx[1]) * 0.5
        key = "%s_%s_%s" % (g, deck, section_of(cy))
        if g in TILE_MAX:
            collider_groups[key].extend(surface_boxes(o, TILE_MAX[g]))
        elif g == "SHIP_STAIRS" and deck != "ST":
            collider_groups[key].extend(step_boxes(o, 0.4))
        else:
            collider_groups[key].append((mn, mx))

    def merge_boxes(boxes):
        boxes = [[list(b[0]), list(b[1])] for b in boxes]
        for axis in (1, 0, 2):
            changed = True
            guard = 0
            while changed and guard < 6:
                changed = False
                guard += 1
                boxes.sort(key=lambda b: b[0][axis])
                out = []
                for b in boxes:
                    if not out:
                        out.append(b)
                        continue
                    a = out[-1]
                    gap = b[0][axis] - a[1][axis]
                    other_ok = True
                    for ax in range(3):
                        if ax == axis:
                            continue
                        lo = max(a[0][ax], b[0][ax])
                        hi = min(a[1][ax], b[1][ax])
                        ov = hi - lo
                        need = 0.6 * min(a[1][ax] - a[0][ax], b[1][ax] - b[0][ax])
                        if ov < need:
                            other_ok = False
                            break
                    if -0.06 <= gap <= 0.06 and other_ok:
                        a[0][axis] = min(a[0][axis], b[0][axis])
                        a[1][axis] = max(a[1][axis], b[1][axis])
                        changed = True
                    else:
                        out.append(b)
                boxes = out
        return boxes

    colliders = []
    for key in sorted(collider_groups):
        merged = collider_groups[key]
        # листья k-d уже нужной гранулярности; обратный мерж вернул бы
        # монолиты от кривой обшивки — не сливаем
        for mn, mx in merged:
            size = [mx[i] - mn[i] for i in range(3)]
            if max(size) < 0.15 or min(size) < 0.03:
                continue
            # страховка: не дать одному боксу накрыть полкорпуса
            if size[0] > 120.0 or (size[1] > 120.0 and size[2] > 14.0):
                continue
            colliders.append({
                "cell": key,
                "center": [(mn[i] + mx[i]) * 0.5 for i in range(3)],
                "size": size,
            })
    with open(os.path.join(OUT_DIR, "colliders.json"), "w", encoding="utf-8") as f:
        json.dump({"source": SRC, "count": len(colliders), "boxes": colliders}, f, ensure_ascii=False, indent=1)
    print("COLLIDERS", len(colliders))
    print("PHASE colliders done %.1fs" % (time.time() - t0))

    # двери: манифест
    assembly_of_obj = {}
    for n in door_objs:
        chosen = None
        for c in OBJ_COLS.get(n, ()):
            cur = c
            guard = 0
            while cur is not None and guard < 64:
                guard += 1
                if cur in assembly_cols:
                    chosen = cur
                    break
                cur = COL_PARENT.get(cur)
            if chosen:
                break
        assembly_of_obj[n] = chosen or (OBJ_COLS.get(n, ["<unknown>"])[0])

    doors = []
    by_assembly = defaultdict(list)
    for n in door_objs:
        by_assembly[assembly_of_obj[n]].append(n)
    r3 = lambda v: round(v, 3)
    for path in sorted(by_assembly):
        objs = by_assembly[path]
        mn = [min(info[n]["min"][i] for n in objs) for i in range(3)]
        mx = [max(info[n]["max"][i] for n in objs) for i in range(3)]
        leaves = [n for n in objs if "LEAF" in n.upper()]
        lmn = [min(info[n]["min"][i] for n in leaves) for i in range(3)] if leaves else mn
        lmx = [max(info[n]["max"][i] for n in leaves) for i in range(3)] if leaves else mx
        size = [lmx[i] - lmn[i] for i in range(3)]
        width_axis = 0 if size[0] >= size[1] else 1
        doors.append({
            "id": path.split("/")[-1],
            "collection": path,
            "objects": len(objs),
            "has_leaf": bool(leaves),
            "opening_center": [r3((mn[i] + mx[i]) * 0.5) for i in range(3)],
            "opening_size": [r3(mx[i] - mn[i]) for i in range(3)],
            "leaf_center": [r3((lmn[i] + lmx[i]) * 0.5) for i in range(3)],
            "leaf_size": [r3(v) for v in size],
            "width_axis": "X" if width_axis == 0 else "Y",
            "height": r3(size[2]),
        })
    with open(os.path.join(DOC_DIR, "Gigant_Doors.json"), "w", encoding="utf-8") as f:
        json.dump({"source": SRC, "count": len(doors), "doors": doors}, f, ensure_ascii=False, indent=1)
    print("DOOR MANIFEST", len(doors))
    print("PHASE doors done %.1fs" % (time.time() - t0))

    # 3. удалить двери ------------------------------------------------------
    doomed = [bpy.data.objects.get(n) for n in door_objs]
    doomed = [o for o in doomed if o is not None]
    bpy.data.batch_remove(doomed)
    print("PHASE doors removed %.1fs" % (time.time() - t0))

    # 4. слить по (группа, палуба, секция), болты отдельно -------------------
    merge_col = bpy.data.collections.new("_MERGE")
    bpy.context.scene.collection.children.link(merge_col)

    def merge_objects(objs, name):
        bm = bmesh.new()
        mats = []
        mat_index = {}
        for o in objs:
            me = o.data
            local = list(me.materials)
            remap = []
            for m in local:
                key = m.name if m is not None else "<none>"
                idx2 = mat_index.get(key)
                if idx2 is None:
                    idx2 = len(mats)
                    mat_index[key] = idx2
                    mats.append(m)
                remap.append(idx2)
            v0 = len(bm.verts)
            f0 = len(bm.faces)
            bm.from_mesh(me)
            bm.verts.ensure_lookup_table()
            bm.faces.ensure_lookup_table()
            M = o.matrix_world
            for i in range(v0, len(bm.verts)):
                bm.verts[i].co = M @ bm.verts[i].co
            for i in range(f0, len(bm.faces)):
                f = bm.faces[i]
                mi = f.material_index
                f.material_index = remap[mi] if mi < len(remap) else 0
        new_me = bpy.data.meshes.new(name)
        bm.to_mesh(new_me)
        bm.free()
        for m in mats:
            if m is not None:
                new_me.materials.append(m)
        ob = bpy.data.objects.new(name, new_me)
        merge_col.objects.link(ob)
        return ob

    def split_by_material(obj, base):
        me = obj.data
        if len(me.polygons) == 0:
            bpy.data.objects.remove(obj, do_unlink=True)
            return []
        groups = defaultdict(list)
        for p in me.polygons:
            groups[p.material_index].append(p.index)
        if len(groups) == 1:
            gi = next(iter(groups))
            mat = me.materials[gi] if gi < len(me.materials) else None
            me.materials.clear()
            if mat is not None:
                me.materials.append(mat)
            for p in me.polygons:
                p.material_index = 0
            return [obj]
        result = []
        for gi, face_ids in groups.items():
            new_me = me.copy()
            bm = bmesh.new()
            bm.from_mesh(new_me)
            bm.faces.ensure_lookup_table()
            keep = set(face_ids)
            doomed = [f for f in bm.faces if f.index not in keep]
            if doomed:
                bmesh.ops.delete(bm, geom=doomed, context="FACES")
            bm.to_mesh(new_me)
            bm.free()
            mat = me.materials[gi] if gi < len(me.materials) else None
            new_me.materials.clear()
            if mat is not None:
                new_me.materials.append(mat)
            for p in new_me.polygons:
                p.material_index = 0
            ob = bpy.data.objects.new(base, new_me)
            merge_col.objects.link(ob)
            result.append(ob)
        bpy.data.objects.remove(obj, do_unlink=True)
        return result

    buckets = defaultdict(list)
    for o in bpy.data.objects:
        if o.type != "MESH" or o.name not in info:
            continue
        it = info[o.name]
        g = classify(it["path"], o.name)
        deck = deck_of(it["path"], o.name)
        cy = (it["min"][1] + it["max"][1]) * 0.5
        sec = section_of(cy)
        bolt = is_bolt(o.name)
        buckets[(g, deck, sec, bolt)].append(o)

    root = bpy.data.objects.new("Gigant_VIS", None)
    bpy.context.scene.collection.objects.link(root)
    group_roots = {}
    for g in ("SHIP_DECKS", "SHIP_WALLS", "SHIP_INTERIOR", "SHIP_HULL", "SHIP_STAIRS"):
        e = bpy.data.objects.new(g, None)
        bpy.context.scene.collection.objects.link(e)
        e.parent = root
        group_roots[g] = e

    made = []
    bolt_objects = []
    print("PHASE buckets ready %.1fs" % (time.time() - t0))
    for (g, deck, sec, bolt), objs in sorted(buckets.items()):
        objs = [o for o in objs if o.name in bpy.data.objects]
        if not objs:
            continue
        if bolt:
            target = merge_objects(objs, "BOLT_%s_%s_%s" % (g, deck, sec))
            bolt_objects.append(target)
            continue
        objs.sort(key=lambda o: (info[o.name]["min"][1] + info[o.name]["max"][1]) * 0.5)
        pack = []
        pack_verts = 0
        idx = 0
        for o in objs:
            v = info[o.name]["verts"]
            if pack and pack_verts + v > MAX_VERTS:
                idx += 1
                made.append(("SEP", g, deck, sec, pack, idx))
                pack = []
                pack_verts = 0
            pack.append(o)
            pack_verts += v
        if pack:
            idx += 1
            made.append(("SEP", g, deck, sec, pack, idx))

    # 4a. merge + split by material
    final_meshes = []
    for mi, (kind, g, deck, sec, pack, idx) in enumerate(made):
        if mi % 10 == 0:
            print("MERGE %d/%d %.1fs" % (mi, len(made), time.time() - t0))
        base = "GIG_%s_%s_%s_%02d" % (g.replace("SHIP_", ""), deck, sec, idx)
        target = merge_objects(pack, base)
        parts = split_by_material(target, base)
        for part in parts:
            if part.name not in bpy.data.objects or len(part.data.vertices) == 0:
                if part.name in bpy.data.objects:
                    bpy.data.objects.remove(part, do_unlink=True)
                continue
            mat = part.data.materials[0].name if part.data.materials else "M_PC_Steel_v2_Dark"
            short = mat.replace("M_PC_", "").replace(".", "_")
            name = "%s_%s" % (base, short)
            if name in bpy.data.objects and bpy.data.objects[name] is not part:
                name = "%s_%s_%d" % (base, short, len(part.data.vertices))
            part.name = name
            part.data.name = name
            final_meshes.append(part)
    print("PHASE merge done %.1fs" % (time.time() - t0))

    # 4b. болты: decimate + split by material
    total_bolt_verts = sum(len(o.data.vertices) for o in bolt_objects if o.name in bpy.data.objects)
    total_bolt_tris = 0
    for o in bolt_objects:
        if o.name not in bpy.data.objects:
            continue
        total_bolt_tris += sum(p.loop_total - 2 for p in o.data.polygons)
    ratio = min(1.0, BOLT_TARGET_TRIS / max(1, total_bolt_tris))
    print("BOLT merge objects=%d verts=%d tris=%d ratio=%.3f"
          % (len(bolt_objects), total_bolt_verts, total_bolt_tris, ratio))
    print("PHASE bolts start %.1fs" % (time.time() - t0))
    for b in bolt_objects:
        if b.name not in bpy.data.objects:
            continue
        bolt_base = b.name
        if ratio < 0.999:
            mod = b.modifiers.new("dec", "DECIMATE")
            mod.decimate_type = "COLLAPSE"
            mod.ratio = ratio
            bpy.ops.object.select_all(action="DESELECT")
            b.select_set(True)
            bpy.context.view_layer.objects.active = b
            bpy.ops.object.modifier_apply(modifier=mod.name)
        parts = split_by_material(b, bolt_base)
        for part in parts:
            if part.name not in bpy.data.objects or len(part.data.vertices) == 0:
                if part.name in bpy.data.objects:
                    bpy.data.objects.remove(part, do_unlink=True)
                continue
            mat = part.data.materials[0].name if part.data.materials else "M_PC_Steel_v2_Dark"
            short = mat.replace("M_PC_", "").replace(".", "_")
            name = "%s_%s" % (bolt_base, short)
            if name in bpy.data.objects and bpy.data.objects[name] is not part:
                name = "%s_%s_%d" % (bolt_base, short, len(part.data.vertices))
            part.name = name
            part.data.name = name
            final_meshes.append(part)

    # 4c. разложить по группам
    for m in final_meshes:
        g = None
        for key in group_roots:
            if m.name.startswith("GIG_%s_" % key.replace("SHIP_", "")) or m.name.startswith("BOLT_%s_" % key):
                g = key
                break
        if g is None:
            g = "SHIP_INTERIOR"
        m.parent = group_roots[g]

    # 5. зонды осей ---------------------------------------------------------
    for nm, y in (("AXIS_PROBE_NOSE", nose_y), ("AXIS_PROBE_STERN", stern_y)):
        me = bpy.data.meshes.new(nm)
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=0.2)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(nm, me)
        bpy.context.scene.collection.objects.link(ob)
        ob.location = (0.0, y, 0.0)
        ob.parent = root

    # 6. экспорт ------------------------------------------------------------
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for m in final_meshes:
        m.select_set(True)
    for e in group_roots.values():
        e.select_set(True)
    for nm in ("AXIS_PROBE_NOSE", "AXIS_PROBE_STERN"):
        o = bpy.data.objects.get(nm)
        if o:
            o.select_set(True)
    os.makedirs(os.path.dirname(os.path.join(PROJECT, FBX_REL)), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(PROJECT, FBX_REL),
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        axis_forward="-Z",
        axis_up="Y",
        global_scale=1.0,
        apply_scale_options="FBX_SCALE_NONE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
    )

    # 7. отчёт --------------------------------------------------------------
    report = {
        "mode": mode,
        "nose_y": nose_y,
        "stern_y": stern_y,
        "final_meshes": len(final_meshes),
        "final_verts": sum(len(m.data.vertices) for m in final_meshes),
        "final_tris": sum(sum(p.loop_total - 2 for p in m.data.polygons) for m in final_meshes),
        "materials": sorted({mat.name for m in final_meshes for mat in m.data.materials}),
        "colliders": len(colliders),
        "doors": len(doors),
        "groups": {g: {"meshes": len([m for m in final_meshes if m.parent == group_roots[g]])} for g in group_roots},
    }
    with open(os.path.join(OUT_DIR, "apply_report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    print("APPLY REPORT", json.dumps(report, ensure_ascii=False))
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT_DIR, "Gigant_prep.blend"))
    print("APPLY done in %.1fs" % (time.time() - t0))


try:
    main()
except Exception:
    print("FATAL\n" + traceback.format_exc())
    raise
