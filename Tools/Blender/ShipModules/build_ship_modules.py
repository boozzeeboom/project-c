# T-MOD07: low-poly модели модулей корабля (Blender 5.x)
# Запуск: exec(open(r"C:\Projects\ProjectC_client\Tools\Blender\ShipModules\build_ship_modules.py").read())
#
# Правила проекта:
#  * один объект-меш на модуль; геометрия склеена по материалам:
#    в меше ровно один сабмеш на материал (порядок — каноническая палитра M_PC_*);
#  * 1 Blender unit = 1 м; origin = поверхность крепления;
#    Blender +Z = Unity +Y (вверх), Blender -Y = Unity +Z (вперёд);
#  * bottom-модули висят под Z=0, roof-модули растут над Z=0.

import bpy
import bmesh
import math
import os
import json

OUT_DIR = r"C:\Projects\ProjectC_client\Assets\_Project\Art\Models\Ships\Modules"
MANIFEST = r"C:\Projects\ProjectC_client\docs\dev\T-MOD07_module_visuals_manifest.json"
AXIS_TEST = os.path.join(OUT_DIR, "_axis_test.fbx")

os.makedirs(OUT_DIR, exist_ok=True)
os.makedirs(os.path.dirname(MANIFEST), exist_ok=True)

PALETTE = [
    ("M_PC_Steel_v2",        (0.42, 0.44, 0.47, 1), 0.85, 0.45, 0.0),
    ("M_PC_Steel_v2_Dark",   (0.20, 0.21, 0.23, 1), 0.80, 0.55, 0.0),
    ("M_PC_Steel_v2_Light",  (0.68, 0.70, 0.73, 1), 0.80, 0.35, 0.0),
    ("M_PC_Steel_v2_Safety", (0.85, 0.52, 0.07, 1), 0.30, 0.55, 0.0),
    ("M_PC_Bronze",          (0.58, 0.38, 0.16, 1), 0.85, 0.40, 0.0),
    ("M_PC_Bronze_Dark",     (0.33, 0.20, 0.09, 1), 0.80, 0.55, 0.0),
    ("M_PC_Glass_Green",     (0.12, 0.48, 0.28, 1), 0.10, 0.15, 0.0),
    ("M_PC_Lantern",         (1.00, 0.62, 0.12, 1), 0.00, 0.30, 3.0),
    ("M_PC_Lantern_Cool",    (0.52, 0.82, 1.00, 1), 0.00, 0.25, 4.0),
    ("M_PC_Lantern_Red",     (1.00, 0.08, 0.06, 1), 0.00, 0.30, 3.0),
    ("M_PC_Lantern_Green",   (0.10, 0.95, 0.18, 1), 0.00, 0.30, 3.0),
    ("M_PC_Plastic_Rubber",  (0.07, 0.07, 0.075, 1), 0.0, 0.95, 0.0),
    ("M_PC_Plastic_Blue",    (0.10, 0.28, 0.72, 1), 0.10, 0.45, 0.0),
    ("M_PC_Plastic_Red",     (0.72, 0.09, 0.07, 1), 0.10, 0.45, 0.0),
]
PAL_INDEX = {p[0]: i for i, p in enumerate(PALETTE)}
_mat_cache = {}


def get_mat(name):
    if name in _mat_cache:
        return _mat_cache[name]
    spec = PALETTE[PAL_INDEX[name]]
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf:
        bsdf.inputs['Base Color'].default_value = spec[1]
        bsdf.inputs['Metallic'].default_value = spec[2]
        bsdf.inputs['Roughness'].default_value = spec[3]
        if spec[4] > 0.0:
            try:
                bsdf.inputs['Emission Color'].default_value = spec[1]
                bsdf.inputs['Emission Strength'].default_value = spec[4]
            except KeyError:
                pass
    mat.diffuse_color = spec[1]
    _mat_cache[name] = mat
    return mat


def _xform(verts, faces, center, rot):
    cx, cy, cz = center
    rx, ry, rz = rot
    cxr, sxr = math.cos(rx), math.sin(rx)
    cyr, syr = math.cos(ry), math.sin(ry)
    czr, szr = math.cos(rz), math.sin(rz)
    out = []
    for x, y, z in verts:
        y, z = y * cxr - z * sxr, y * sxr + z * cxr
        x, z = x * cyr + z * syr, -x * syr + z * cyr
        x, y = x * czr - y * szr, x * szr + y * czr
        out.append((x + cx, y + cy, z + cz))
    return out, faces


def box(center, size, rot=(0, 0, 0)):
    hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
    v = [(-hx, -hy, -hz), (hx, -hy, -hz), (hx, hy, -hz), (-hx, hy, -hz),
         (-hx, -hy, hz), (hx, -hy, hz), (hx, hy, hz), (-hx, hy, hz)]
    f = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    return _xform(v, f, center, rot)


def cyl(center, r1, r2, depth, segs=10, rot=(0, 0, 0), caps=True):
    v = []
    f = []
    for i in range(segs):
        a = 2 * math.pi * i / segs
        v.append((r1 * math.cos(a), r1 * math.sin(a), -depth * 0.5))
    for i in range(segs):
        a = 2 * math.pi * i / segs
        v.append((r2 * math.cos(a), r2 * math.sin(a), depth * 0.5))
    for i in range(segs):
        j = (i + 1) % segs
        f.append((i, j, j + segs, i + segs))
    if caps:
        cb = len(v)
        v.append((0, 0, -depth * 0.5))
        ct = len(v)
        v.append((0, 0, depth * 0.5))
        for i in range(segs):
            j = (i + 1) % segs
            f.append((cb, j, i))
            f.append((ct, i + segs, j + segs))
    return _xform(v, f, center, rot)


def sphere(center, r, segs=10, rings=6):
    v = []
    f = []
    for j in range(1, rings):
        phi = math.pi * j / rings
        for i in range(segs):
            th = 2 * math.pi * i / segs
            v.append((r * math.sin(phi) * math.cos(th), r * math.sin(phi) * math.sin(th), r * math.cos(phi)))
    top = len(v)
    v.append((0, 0, r))
    bot = len(v)
    v.append((0, 0, -r))
    for i in range(segs):
        j = (i + 1) % segs
        f.append((top, i, j))
    for j in range(rings - 2):
        for i in range(segs):
            i2 = (i + 1) % segs
            a = j * segs + i
            b = j * segs + i2
            c = (j + 1) * segs + i2
            d = (j + 1) * segs + i
            f.append((a, d, c, b))
    base = (rings - 2) * segs
    for i in range(segs):
        i2 = (i + 1) % segs
        f.append((bot, base + i2, base + i))
    return _xform(v, f, center, (0, 0, 0))


def torus(center, R, r, major=12, minor=6, rot=(0, 0, 0)):
    v = []
    f = []
    for i in range(major):
        a = 2 * math.pi * i / major
        for j in range(minor):
            b = 2 * math.pi * j / minor
            v.append(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b)))
    for i in range(major):
        i2 = (i + 1) % major
        for j in range(minor):
            j2 = (j + 1) % minor
            f.append((i * minor + j, i2 * minor + j, i2 * minor + j2, i * minor + j2))
    return _xform(v, f, center, rot)


def octa(center, sx, sy, sz, rot=(0, 0, 0)):
    v = [(0, 0, sz), (sx, 0, 0), (0, sy, 0), (-sx, 0, 0), (0, -sy, 0), (0, 0, -sz)]
    f = [(0, 2, 1), (0, 3, 2), (0, 4, 3), (0, 1, 4), (5, 1, 2), (5, 2, 3), (5, 3, 4), (5, 4, 1)]
    return _xform(v, f, center, rot)


class Mod:
    def __init__(self):
        self.parts = []

    def add(self, geo, mat):
        v, f = geo
        self.parts.append((v, f, mat))

    def mesh(self, name):
        used = []
        for _, _, m in self.parts:
            if m not in used:
                used.append(m)
        used.sort(key=lambda n: PAL_INDEX[n])
        slot_of = {n: i for i, n in enumerate(used)}
        verts, faces, fmats = [], [], []
        for v, f, m in self.parts:
            base = len(verts)
            verts.extend(v)
            for face in f:
                faces.append(tuple(base + i for i in face))
                fmats.append(slot_of[m])
        me = bpy.data.meshes.new(name + "_mesh")
        me.from_pydata(verts, [], faces)
        for n in used:
            me.materials.append(get_mat(n))
        for i, poly in enumerate(me.polygons):
            poly.material_index = fmats[i]
            poly.use_smooth = False
        me.validate(verbose=False)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        me.update()
        return bpy.data.objects.new(name, me), used


# ---------------------------------------------------------------- archetypes
def build_lift(m, t):
    m.add(box((0, 0, -0.035), (0.46, 0.40, 0.07)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.18), 0.20, 0.17, 0.24, 10), "M_PC_Steel_v2")
    m.add(cyl((0, 0, -0.315), 0.17, 0.13, 0.05, 10), "M_PC_Bronze")
    m.add(cyl((0, 0, -0.345), 0.105, 0.105, 0.014, 10), "M_PC_Lantern_Cool")
    for k in range(4):
        a = math.pi * 0.25 + k * math.pi * 0.5
        m.add(box((0.205 * math.cos(a), 0.205 * math.sin(a), -0.17), (0.05, 0.10, 0.20), (0, 0, a)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0.17, 0.11, -0.10), 0.018, 0.018, 0.20, 6), "M_PC_Bronze_Dark")
    m.add(cyl((-0.17, -0.11, -0.10), 0.018, 0.018, 0.20, 6), "M_PC_Bronze_Dark")
    if t >= 1:
        m.add(torus((0, 0, -0.33), 0.155, 0.012, 10, 5), "M_PC_Lantern")
    if t >= 2:
        for k in range(4):
            a = math.pi * 0.25 + k * math.pi * 0.5
            m.add(box((0.17 * math.cos(a), 0.17 * math.sin(a), -0.19), (0.02, 0.02, 0.28)), "M_PC_Bronze")
    if t >= 3:
        m.add(cyl((0, 0, -0.26), 0.245, 0.21, 0.11, 10), "M_PC_Steel_v2_Dark")
        m.add(cyl((0.19, 0.14, -0.02), 0.022, 0.022, 0.03, 6), "M_PC_Lantern_Red")


def build_pitch(m, t):
    m.add(box((0, 0, -0.03), (0.42, 0.36, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.10), 0.055, 0.055, 0.44, 8, (0, math.pi * 0.5, 0)), "M_PC_Bronze")
    m.add(box((0.20, 0, -0.14), (0.05, 0.28, 0.16)), "M_PC_Steel_v2")
    m.add(box((-0.20, 0, -0.14), (0.05, 0.28, 0.16)), "M_PC_Steel_v2")
    m.add(cyl((0, 0, -0.30), 0.10, 0.16, 0.28, 10), "M_PC_Steel_v2_Light")
    m.add(cyl((0, 0, -0.44), 0.07, 0.10, 0.06, 10), "M_PC_Bronze_Dark")
    m.add(cyl((0.16, -0.10, -0.06), 0.035, 0.035, 0.07, 8), "M_PC_Plastic_Blue")
    for k in range(3):
        a = math.pi * 2 * k / 3
        m.add(box((0.14 * math.cos(a), 0.14 * math.sin(a), -0.30), (0.03, 0.03, 0.20), (0, 0, a)), "M_PC_Bronze_Dark")
    if t >= 1:
        m.add(cyl((0, 0, -0.477), 0.065, 0.065, 0.012, 10), "M_PC_Lantern_Cool")
    if t >= 2:
        m.add(torus((0, 0, -0.10), 0.20, 0.018, 12, 5, (0, math.pi * 0.5, 0)), "M_PC_Bronze")
    if t >= 3:
        m.add(cyl((0, 0, -0.22), 0.215, 0.19, 0.07, 10), "M_PC_Steel_v2_Dark")
        m.add(box((0, 0.19, -0.03), (0.20, 0.03, 0.03)), "M_PC_Steel_v2_Safety")


def build_thrust(m, t):
    m.add(box((0, 0, -0.03), (0.30, 0.55, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.16), 0.15, 0.15, 0.66, 10, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2")
    m.add(cyl((0, -0.42, -0.16), 0.10, 0.15, 0.18, 10, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Light")
    m.add(cyl((0, 0.42, -0.16), 0.16, 0.12, 0.16, 10, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    m.add(cyl((0, 0.505, -0.16), 0.105, 0.105, 0.012, 10, (math.pi * 0.5, 0, 0)), "M_PC_Lantern")
    m.add(box((0.16, 0, -0.16), (0.04, 0.50, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(box((-0.16, 0, -0.16), (0.04, 0.50, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(torus((0, -0.10, -0.16), 0.158, 0.012, 10, 5, (math.pi * 0.5, 0, 0)), "M_PC_Bronze_Dark")
    m.add(torus((0, 0.20, -0.16), 0.158, 0.012, 10, 5, (math.pi * 0.5, 0, 0)), "M_PC_Bronze_Dark")
    if t >= 1:
        m.add(cyl((0.19, -0.05, -0.20), 0.05, 0.05, 0.26, 8, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Dark")
        m.add(cyl((-0.19, -0.05, -0.20), 0.05, 0.05, 0.26, 8, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Dark")
    if t >= 2:
        m.add(cyl((0.12, 0.44, -0.16), 0.05, 0.035, 0.10, 8, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
        m.add(cyl((-0.12, 0.44, -0.16), 0.05, 0.035, 0.10, 8, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    if t >= 3:
        m.add(box((0, 0.03, -0.05), (0.34, 0.40, 0.05)), "M_PC_Steel_v2_Safety")
        m.add(cyl((0, 0.52, -0.16), 0.06, 0.06, 0.05, 8, (math.pi * 0.5, 0, 0)), "M_PC_Lantern_Cool")


def build_yaw(m, t):
    m.add(box((0, 0, -0.03), (0.34, 0.44, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.10), 0.07, 0.07, 0.30, 8, (0, math.pi * 0.5, 0)), "M_PC_Bronze")
    m.add(box((0, 0.10, -0.22), (0.05, 0.38, 0.30), (0.26, 0, 0)), "M_PC_Steel_v2")
    m.add(box((0, -0.06, -0.20), (0.10, 0.16, 0.26), (-0.18, 0, 0)), "M_PC_Steel_v2_Light")
    m.add(box((0, 0.30, -0.32), (0.04, 0.18, 0.16), (0.45, 0, 0)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0.16, 0.02, -0.06), 0.014, 0.014, 0.03, 6), "M_PC_Lantern_Red")
    m.add(cyl((-0.16, 0.02, -0.06), 0.014, 0.014, 0.03, 6), "M_PC_Lantern_Green")
    m.add(cyl((0.10, -0.12, -0.16), 0.02, 0.02, 0.18, 6, (0.4, 0, 0)), "M_PC_Bronze_Dark")
    if t >= 1:
        m.add(box((0.15, 0.02, -0.16), (0.04, 0.22, 0.16), (0.2, 0, 0.15)), "M_PC_Steel_v2_Dark")
        m.add(box((-0.15, 0.02, -0.16), (0.04, 0.22, 0.16), (0.2, 0, -0.15)), "M_PC_Steel_v2_Dark")
    if t >= 2:
        m.add(cyl((0.13, 0.05, -0.24), 0.02, 0.02, 0.20, 6, (0.5, 0, 0)), "M_PC_Bronze")
    if t >= 3:
        m.add(box((0, 0.10, -0.27), (0.03, 0.30, 0.20), (0.48, 0, 0)), "M_PC_Steel_v2_Safety")
        m.add(cyl((0, 0.34, -0.40), 0.018, 0.018, 0.03, 6), "M_PC_Lantern")


def build_roll(m, t):
    m.add(box((0, 0, -0.03), (0.40, 0.40, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.18), 0.22, 0.22, 0.38, 12, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2")
    m.add(cyl((0, -0.21, -0.18), 0.24, 0.24, 0.05, 12, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    m.add(cyl((0, 0.21, -0.18), 0.24, 0.24, 0.05, 12, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    m.add(torus((0, 0, -0.18), 0.18, 0.02, 12, 5, (math.pi * 0.5, 0, 0)), "M_PC_Bronze_Dark")
    for k in range(3):
        a = math.pi * 2 * k / 3
        m.add(box((0.215 * math.cos(a), 0, -0.18 + 0.215 * math.sin(a)), (0.03, 0.30, 0.05), (a, 0, 0)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.18), 0.035, 0.035, 0.50, 8, (math.pi * 0.5, 0, 0)), "M_PC_Bronze_Dark")
    if t >= 1:
        m.add(cyl((0.0, 0.0, -0.36), 0.15, 0.15, 0.24, 10, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Dark")
    if t >= 2:
        for sx in (-1, 1):
            m.add(box((sx * 0.21, 0, -0.12), (0.03, 0.34, 0.22)), "M_PC_Bronze")
    if t >= 3:
        m.add(cyl((0, 0, -0.18), 0.245, 0.245, 0.10, 12, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Safety")
        m.add(cyl((0.20, 0.16, -0.02), 0.02, 0.02, 0.03, 6), "M_PC_Lantern_Red")


def build_cargo(m, t):
    m.add(box((0, 0, -0.20), (0.52, 0.72, 0.34)), "M_PC_Steel_v2")
    for i in range(4):
        y = -0.27 + i * 0.18
        m.add(box((0, y, -0.20), (0.54, 0.03, 0.36)), "M_PC_Steel_v2_Dark")
    for sx in (-1, 1):
        for sy in (-1, 1):
            m.add(box((sx * 0.24, sy * 0.34, -0.20), (0.06, 0.06, 0.36)), "M_PC_Bronze")
    m.add(box((0, -0.365, -0.20), (0.44, 0.02, 0.28)), "M_PC_Steel_v2_Dark")
    m.add(box((0.18, -0.37, -0.10), (0.12, 0.01, 0.04)), "M_PC_Steel_v2_Safety")
    m.add(box((0, 0, -0.40), (0.30, 0.50, 0.02)), "M_PC_Plastic_Rubber")
    if t >= 1:
        m.add(box((0.36, 0, -0.20), (0.18, 0.40, 0.24)), "M_PC_Steel_v2_Dark")
        m.add(box((-0.36, 0, -0.20), (0.18, 0.40, 0.24)), "M_PC_Steel_v2_Dark")
    if t >= 2:
        m.add(cyl((0.32, 0.20, -0.06), 0.02, 0.02, 0.14, 6), "M_PC_Bronze_Dark")
        m.add(box((0, 0.20, -0.40), (0.40, 0.05, 0.03)), "M_PC_Bronze")
    if t >= 3:
        m.add(box((0, 0, -0.20), (0.58, 0.30, 0.38)), "M_PC_Steel_v2_Dark")
        m.add(cyl((0.24, -0.20, -0.02), 0.02, 0.02, 0.03, 6), "M_PC_Lantern_Red")


def build_comm(m, t):
    m.add(box((0, 0, 0.045), (0.30, 0.30, 0.09)), "M_PC_Steel_v2_Dark")
    m.add(torus((0, 0, 0.095), 0.15, 0.02, 12, 5), "M_PC_Bronze")
    mast_h = 0.42 + 0.10 * t
    m.add(cyl((0, 0, 0.09 + mast_h * 0.5), 0.036, 0.022, mast_h, 8), "M_PC_Steel_v2")
    m.add(cyl((0.10, 0.06, 0.09 + mast_h * 0.30), 0.012, 0.012, mast_h * 0.55, 6), "M_PC_Bronze_Dark")
    top_z = 0.09 + mast_h
    m.add(sphere((0, 0, top_z + 0.02), 0.035, 8, 5), "M_PC_Bronze")
    if t == 0:
        m.add(cyl((0, 0, top_z + 0.13), 0.008, 0.006, 0.22, 6), "M_PC_Steel_v2_Light")
    elif t == 1:
        m.add(box((0, 0, top_z + 0.14), (0.02, 0.12, 0.28)), "M_PC_Steel_v2_Light")
        m.add(cyl((0, 0.10, top_z + 0.04), 0.06, 0.10, 0.06, 8, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    elif t == 2:
        m.add(box((0, 0.02, top_z + 0.10), (0.24, 0.05, 0.26)), "M_PC_Steel_v2_Dark")
        for sx in (-1, 1):
            m.add(cyl((sx * 0.12, 0, top_z + 0.03), 0.008, 0.008, 0.16, 6), "M_PC_Bronze")
    else:
        m.add(cyl((0, 0, top_z - 0.05), 0.05, 0.24, 0.10, 12), "M_PC_Steel_v2_Light")
        m.add(cyl((0, 0, top_z - 0.13), 0.03, 0.03, 0.12, 8), "M_PC_Bronze")
        m.add(box((0.10, 0, top_z - 0.02), (0.06, 0.14, 0.06)), "M_PC_Bronze_Dark")
    m.add(cyl((0, 0, top_z + 0.06), 0.018, 0.018, 0.02, 6), "M_PC_Lantern_Green")
    if t >= 2:
        m.add(box((0, 0, 0.12), (0.34, 0.34, 0.03)), "M_PC_Steel_v2_Light")


def build_alt_lower(m, t):
    m.add(box((0, 0, -0.03), (0.44, 0.44, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(box((0, 0, -0.19), (0.44, 0.56, 0.30)), "M_PC_Steel_v2")
    for sx in (-1, 1):
        m.add(box((sx * 0.23, 0, -0.19), (0.05, 0.50, 0.24), (0, 0, 0.10 * sx)), "M_PC_Steel_v2_Light")
    for i in range(3):
        m.add(box((0, -0.285, -0.13 - i * 0.07), (0.30, 0.02, 0.04)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0.23, 0.12, -0.16), 0.055, 0.055, 0.03, 10, (0, math.pi * 0.5, 0)), "M_PC_Bronze")
    m.add(cyl((0.245, 0.12, -0.16), 0.040, 0.040, 0.012, 10, (0, math.pi * 0.5, 0)), "M_PC_Glass_Green")
    m.add(cyl((-0.18, -0.16, -0.06), 0.025, 0.025, 0.12, 6), "M_PC_Bronze_Dark")
    m.add(cyl((-0.18, 0.16, -0.06), 0.025, 0.025, 0.12, 6), "M_PC_Bronze_Dark")
    if t >= 1:
        for i in range(3):
            m.add(box((0, -0.10 + i * 0.12, -0.345), (0.34, 0.03, 0.02)), "M_PC_Bronze")
    if t >= 2:
        for sx in (-1, 1):
            m.add(cyl((sx * 0.26, 0.10, -0.22), 0.05, 0.05, 0.26, 8, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Dark")
    if t >= 3:
        m.add(box((0, 0, -0.36), (0.40, 0.60, 0.04)), "M_PC_Steel_v2_Dark")
        m.add(cyl((0.18, 0.20, -0.38), 0.018, 0.018, 0.03, 6), "M_PC_Lantern_Red")


def build_alt_upper(m, t):
    m.add(box((0, 0, 0.03), (0.36, 0.40, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, 0.19), 0.13, 0.13, 0.32, 10, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2")
    fins = 5 + 2 * t
    for i in range(fins):
        m.add(box((0, 0.02, 0.28 + i * 0.045), (0.30, 0.26, 0.015)), "M_PC_Steel_v2_Light" if i % 2 == 0 else "M_PC_Steel_v2_Dark")
    top = 0.28 + fins * 0.045
    m.add(cyl((0, 0, top + 0.03), 0.10, 0.06, 0.06, 8), "M_PC_Bronze")
    m.add(cyl((0, 0, top + 0.07), 0.045, 0.045, 0.012, 8), "M_PC_Lantern_Cool")
    for sx in (-1, 1):
        m.add(cyl((sx * 0.16, -0.10, 0.20), 0.02, 0.02, 0.26, 6), "M_PC_Bronze_Dark")
    m.add(cyl((0.185, 0.10, 0.15), 0.04, 0.04, 0.02, 8, (0, math.pi * 0.5, 0)), "M_PC_Glass_Green")
    if t >= 1:
        m.add(cyl((-0.10, 0.16, 0.30), 0.05, 0.05, 0.20, 8), "M_PC_Steel_v2_Dark")
    if t >= 2:
        m.add(box((0, 0.0, 0.12), (0.40, 0.44, 0.03)), "M_PC_Bronze")
    if t >= 3:
        m.add(box((0, 0.0, 0.06), (0.42, 0.46, 0.05)), "M_PC_Steel_v2_Safety")
        m.add(cyl((0.16, -0.16, 0.36), 0.018, 0.018, 0.03, 6), "M_PC_Lantern_Red")


def build_meziy(m, t, axis):
    m.add(box((0, 0, -0.03), (0.44, 0.44, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.19), 0.12, 0.20, 0.30, 10), "M_PC_Steel_v2_Dark")
    m.add(torus((0, 0, -0.10), 0.17, 0.018, 12, 5), "M_PC_Bronze")
    m.add(cyl((0, 0, -0.335), 0.14, 0.10, 0.04, 10), "M_PC_Bronze_Dark")
    glow = "M_PC_Lantern" if axis == "thrust" else "M_PC_Lantern_Cool"
    m.add(octa((0, 0, -0.415), 0.075, 0.075, 0.115), glow)
    m.add(cyl((0, 0, -0.385), 0.075, 0.075, 0.012, 8), glow)
    fins = 3 + t
    for k in range(fins):
        a = math.pi * 2 * k / fins
        m.add(box((0.18 * math.cos(a), 0.18 * math.sin(a), -0.22), (0.035, 0.08, 0.26), (0.18, 0, a)), "M_PC_Bronze")
    for k in range(3):
        a = math.pi * 2 * k / 3
        m.add(box((0.145 * math.cos(a), 0.145 * math.sin(a), -0.18), (0.025, 0.025, 0.18), (0, 0, a)), "M_PC_Steel_v2_Dark")
    if t >= 3:
        m.add(torus((0, 0, -0.34), 0.155, 0.012, 12, 5), glow)
        m.add(cyl((0, 0, -0.245), 0.235, 0.21, 0.05, 10), "M_PC_Steel_v2_Safety")
    if axis == "yaw":
        m.add(box((0.24, 0, -0.12), (0.05, 0.16, 0.20), (0, 0.3, 0)), "M_PC_Steel_v2_Dark")
        m.add(box((-0.24, 0, -0.12), (0.05, 0.16, 0.20), (0, -0.3, 0)), "M_PC_Steel_v2_Dark")
    elif axis == "thrust":
        m.add(cyl((0, 0, -0.40), 0.10, 0.06, 0.10, 10), "M_PC_Bronze")


def build_spec_trim(m):
    m.add(box((0, 0, -0.03), (0.30, 0.50, 0.05)), "M_PC_Steel_v2_Dark")
    m.add(box((0, 0, -0.10), (0.10, 0.44, 0.10)), "M_PC_Steel_v2")
    for sx in (-1, 1):
        m.add(box((sx * 0.22, 0.02, -0.10), (0.34, 0.26, 0.03), (0, 0, 0.18 * sx)), "M_PC_Steel_v2_Light")
        m.add(cyl((sx * 0.10, -0.16, -0.06), 0.02, 0.02, 0.16, 6, (0.5, 0, 0)), "M_PC_Bronze")
    m.add(cyl((0, 0.22, -0.06), 0.022, 0.022, 0.03, 6), "M_PC_Lantern_Green")


def build_spec_courier(m):
    m.add(box((0, 0, -0.03), (0.28, 0.36, 0.05)), "M_PC_Steel_v2_Dark")
    m.add(sphere((0, 0, -0.17), 0.16, 10, 6), "M_PC_Steel_v2")
    m.add(torus((0, 0, -0.17), 0.155, 0.018, 12, 5, (math.pi * 0.5, 0, 0)), "M_PC_Lantern_Cool")
    m.add(torus((0, 0, -0.17), 0.155, 0.018, 12, 5, (0, 0, 0)), "M_PC_Lantern_Cool")
    for k in range(4):
        a = math.pi * 0.5 * k
        m.add(box((0.15 * math.cos(a), 0.15 * math.sin(a), -0.17), (0.03, 0.03, 0.30), (0, 0, a)), "M_PC_Bronze")
    m.add(cyl((0.20, 0, -0.17), 0.035, 0.035, 0.12, 6), "M_PC_Bronze_Dark")
    m.add(cyl((-0.20, 0, -0.17), 0.035, 0.035, 0.12, 6), "M_PC_Bronze_Dark")
    m.add(cyl((0, 0, -0.34), 0.07, 0.05, 0.06, 8), "M_PC_Steel_v2_Dark")


def build_spec_bastion(m):
    m.add(box((0, 0, -0.03), (0.44, 0.50, 0.06)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.20), 0.24, 0.24, 0.44, 12, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2")
    for sx in (-1, 1):
        m.add(box((sx * 0.22, 0, -0.20), (0.06, 0.40, 0.34)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, -0.24, -0.20), 0.26, 0.26, 0.04, 12, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    m.add(cyl((0, 0.24, -0.20), 0.26, 0.26, 0.04, 12, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    for k in range(6):
        a = math.pi * 2 * k / 6
        m.add(sphere((0.19 * math.cos(a), -0.26, -0.20 + 0.19 * math.sin(a)), 0.02, 6, 4), "M_PC_Bronze_Dark")
    m.add(box((0, 0, -0.37), (0.30, 0.46, 0.03)), "M_PC_Steel_v2_Safety")
    m.add(cyl((0, 0, -0.395), 0.06, 0.06, 0.012, 8), "M_PC_Lantern_Red")


def build_engine(m, t):
    m.add(box((0, 0, 0.02), (0.12, 0.40, 0.14)), "M_PC_Steel_v2_Dark")
    m.add(cyl((0, 0, -0.15), 0.22, 0.22, 1.00, 12, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2")
    m.add(cyl((0, -0.58, -0.15), 0.12, 0.22, 0.18, 12, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Light")
    m.add(cyl((0, 0.53, -0.15), 0.22, 0.16, 0.10, 12, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    m.add(torus((0, 0.58, -0.15), 0.20, 0.03, 12, 6, (math.pi * 0.5, 0, 0)), "M_PC_Bronze_Dark")
    m.add(torus((0, 0.625, -0.15), 0.15, 0.012, 12, 5, (math.pi * 0.5, 0, 0)), "M_PC_Lantern")
    for k in range(3):
        a = math.pi * 2 * k / 3
        m.add(box((0, 0.56, -0.15), (0.035, 0.02, 0.32), (0, a, 0)), "M_PC_Steel_v2_Light")
    m.add(sphere((0, 0.56, -0.15), 0.06, 8, 5), "M_PC_Bronze")
    for sx in (-1, 1):
        m.add(box((sx * 0.23, 0, -0.10), (0.04, 0.46, 0.10)), "M_PC_Steel_v2_Dark")
        m.add(box((sx * 0.16, 0, 0.02), (0.06, 0.20, 0.16), (0, 0, 0.3 * sx)), "M_PC_Bronze")
    m.add(cyl((0, 0.10, 0.02), 0.03, 0.03, 0.18, 6), "M_PC_Bronze_Dark")
    if t >= 1:
        for sx in (-1, 1):
            m.add(cyl((sx * 0.30, 0.10, -0.20), 0.09, 0.09, 0.34, 10, (math.pi * 0.5, 0, 0)), "M_PC_Steel_v2_Dark")
    if t >= 2:
        m.add(box((0, 0, -0.30), (0.42, 0.80, 0.03)), "M_PC_Steel_v2_Safety")
        m.add(torus((0, -0.20, -0.15), 0.225, 0.02, 12, 5, (math.pi * 0.5, 0, 0)), "M_PC_Bronze")
    if t >= 3:
        m.add(box((0, 0, -0.15), (0.50, 1.04, 0.06)), "M_PC_Steel_v2_Dark")
        m.add(cyl((0.28, 0.42, -0.10), 0.02, 0.02, 0.03, 6), "M_PC_Lantern_Red")


MODULES = [
    ("MODULE_LIFT_ENH", "lift", 0, ""), ("MODULE_LIFT_T2", "lift", 1, ""),
    ("MODULE_LIFT_T3", "lift", 2, ""), ("MODULE_LIFT_T4", "lift", 3, ""),
    ("MODULE_PITCH_ENH", "pitch", 0, ""), ("MODULE_PITCH_T2", "pitch", 1, ""),
    ("MODULE_PITCH_T3", "pitch", 2, ""), ("MODULE_PITCH_T4", "pitch", 3, ""),
    ("MODULE_YAW_ENH", "yaw", 0, ""), ("MODULE_YAW_T2", "yaw", 1, ""),
    ("MODULE_YAW_T3", "yaw", 2, ""), ("MODULE_YAW_T4", "yaw", 3, ""),
    ("MODULE_ROLL_T1", "roll", 0, ""), ("MODULE_ROLL", "roll", 1, ""),
    ("MODULE_ROLL_T3", "roll", 2, ""), ("MODULE_ROLL_T4", "roll", 3, ""),
    ("MODULE_THRUST_T1", "thrust", 0, ""), ("MODULE_THRUST_T2", "thrust", 1, ""),
    ("MODULE_THRUST_T3", "thrust", 2, ""), ("MODULE_THRUST_T4", "thrust", 3, ""),
    ("MODULE_CARGO_T1", "cargo", 0, ""), ("MODULE_CARGO_T2", "cargo", 1, ""),
    ("MODULE_CARGO_T3", "cargo", 2, ""), ("MODULE_CARGO_T4", "cargo", 3, ""),
    ("MODULE_COMM_RANGE_T1", "comm", 0, ""), ("MODULE_COMM_RANGE_T2", "comm", 1, ""),
    ("MODULE_COMM_RANGE_T3", "comm", 2, ""), ("MODULE_COMM_RANGE_T4", "comm", 3, ""),
    ("MODULE_ALT_LOWER_900", "alt_lower", 0, ""), ("MODULE_ALT_LOWER_600", "alt_lower", 1, ""),
    ("MODULE_ALT_LOWER_300", "alt_lower", 2, ""), ("MODULE_ALT_LOWER_UNLIMITED", "alt_lower", 3, ""),
    ("MODULE_ALT_UPPER_5800", "alt_upper", 0, ""), ("MODULE_ALT_UPPER_7500", "alt_upper", 1, ""),
    ("MODULE_ALT_UPPER_9900", "alt_upper", 2, ""), ("MODULE_ALT_UPPER_UNLIMITED", "alt_upper", 3, ""),
    ("MODULE_MEZIY_PITCH", "meziy", 1, "pitch"), ("MODULE_MEZIY_ROLL", "meziy", 1, "roll"),
    ("MODULE_MEZIY_YAW", "meziy", 1, "yaw"), ("MODULE_MEZIY_THRUST", "meziy", 2, "thrust"),
    ("MODULE_MEZIY_YAW_T4", "meziy", 3, "yaw"), ("MODULE_MEZIY_THRUST_T4", "meziy", 3, "thrust"),
    ("MODULE_SPEC_TRIM_T1", "spec_trim", 0, ""), ("MODULE_SPEC_COURIER_T3", "spec_courier", 0, ""),
    ("MODULE_SPEC_BASTION_T4", "spec_bastion", 0, ""),
    ("MODULE_Left_engine", "engine", 0, ""), ("MODULE_ENGINE_T2", "engine", 1, ""),
    ("MODULE_ENGINE_T3", "engine", 2, ""), ("MODULE_ENGINE_T4", "engine", 3, ""),
]

BUILDERS = {
    "lift": lambda m, t, a: build_lift(m, t),
    "pitch": lambda m, t, a: build_pitch(m, t),
    "yaw": lambda m, t, a: build_yaw(m, t),
    "thrust": lambda m, t, a: build_thrust(m, t),
    "roll": lambda m, t, a: build_roll(m, t),
    "cargo": lambda m, t, a: build_cargo(m, t),
    "comm": lambda m, t, a: build_comm(m, t),
    "alt_lower": lambda m, t, a: build_alt_lower(m, t),
    "alt_upper": lambda m, t, a: build_alt_upper(m, t),
    "meziy": lambda m, t, a: build_meziy(m, t, a),
    "spec_trim": lambda m, t, a: build_spec_trim(m),
    "spec_courier": lambda m, t, a: build_spec_courier(m),
    "spec_bastion": lambda m, t, a: build_spec_bastion(m),
    "engine": lambda m, t, a: build_engine(m, t),
}

ROOF = {"comm", "alt_upper"}

scene = bpy.context.scene
col = bpy.data.collections.new("PC_SHIP_MODULES_TMP")
scene.collection.children.link(col)

manifest = {"modules": {}, "axis_test": AXIS_TEST}
created = []

for mod_id, family, tier, axis in MODULES:
    m = Mod()
    BUILDERS[family](m, tier, axis)
    ob, used = m.mesh(mod_id)
    col.objects.link(ob)
    ob.location = (0, 0, 0)
    created.append(ob)

    tris = sum(max(1, len(p.vertices) - 2) for p in ob.data.polygons)
    xs = [v[0] for v in ob.bound_box]
    ys = [v[1] for v in ob.bound_box]
    zs = [v[2] for v in ob.bound_box]
    out_path = os.path.join(OUT_DIR, mod_id + ".fbx")
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(
        filepath=out_path, use_selection=True, object_types={'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_NONE',
        bake_space_transform=False, axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False,
    )
    manifest["modules"][mod_id] = {
        "family": family, "tier": tier + 1,
        "materials": used, "triangles": tris,
        "bounds_blender_min": [min(xs), min(ys), min(zs)],
        "bounds_blender_max": [max(xs), max(ys), max(zs)],
        "roof": family in ROOF,
        "fbx": out_path,
    }

m = Mod()
m.add(box((1.0, 0, 0), (0.2, 0.2, 0.2)), "M_PC_Plastic_Red")
m.add(box((0, 1.0, 0), (0.2, 0.2, 0.2)), "M_PC_Plastic_Blue")
m.add(box((0, 0, 1.0), (0.2, 0.2, 0.2)), "M_PC_Steel_v2_Safety")
axis_ob, _ = m.mesh("_axis_test")
col.objects.link(axis_ob)
bpy.ops.object.select_all(action='DESELECT')
axis_ob.select_set(True)
bpy.context.view_layer.objects.active = axis_ob
bpy.ops.export_scene.fbx(
    filepath=AXIS_TEST, use_selection=True, object_types={'MESH'},
    apply_unit_scale=True, apply_scale_options='FBX_SCALE_NONE',
    bake_space_transform=False, axis_forward='-Z', axis_up='Y',
    use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False,
)

with open(MANIFEST, "w", encoding="utf-8") as f:
    json.dump(manifest, f, ensure_ascii=False, indent=2)

for ob in created + [axis_ob]:
    bpy.data.objects.remove(ob, do_unlink=True)
bpy.data.collections.remove(col)

print("PC_MODULES_OK count=%d manifest=%s" % (len(created), MANIFEST))
