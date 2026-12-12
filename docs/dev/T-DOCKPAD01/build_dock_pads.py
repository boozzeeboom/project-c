# T-DOCKPAD04: билдер визуала dock pads (4 класса) для Blender -> Unity.
# Запуск внутри Blender (MCP execute_blender_code): exec(open(r".../build_dock_pads.py").read())
# Принцип правил проекта: корень экспорта на вариант, префикс = ассет,
# под-коллекции "<ПАД> - <NN_ГРУППА>", референс не экспортируется.
# Материалы в Blender названы ровно как палитра M_PC_* — ремап на импорте FBX в Unity (этап T-DOCKPAD05).
# Экспорт: вариант паромных станций — FBX_SCALE_UNITS, apply_unit_scale=True, global_scale=1,
# axis_forward=-Z, axis_up=Y, object_types={MESH, EMPTY}. Проверка: fileScale=1, rootScale=1.
#
# Локальные оси пада (Blender): X = ширина, Y = длина (подход с -Y, забор с +Y), Z = вверх.
# После FBX: Blender +X -> Unity -X, +Y -> Unity -Z, +Z -> Unity +Y.

import bpy
import math
import os
from mathutils import Vector

OUT_FBX_DIR = r"C:\Projects\ProjectC_client\Assets\_Project\Art\Models\DockPad"
OUT_BLEND = r"C:\Projects\ProjectC_client\docs\dev\T-DOCKPAD01\DockPads.blend"

# Материалы палитры: имя -> (base_color RGB, metallic, roughness, emission_color|None, emission_strength)
MATERIALS = {
    "M_PC_Plate":          ((0.40, 0.42, 0.44), 0.85, 0.45, None, 0.0),
    "M_PC_Steel_v2":       ((0.46, 0.48, 0.51), 0.90, 0.42, None, 0.0),
    "M_PC_Steel_v2_Dark":  ((0.15, 0.16, 0.17), 0.90, 0.52, None, 0.0),
    "M_PC_Steel_v2_Light": ((0.72, 0.75, 0.78), 0.85, 0.38, None, 0.0),
    "M_PC_Steel_v2_Safety":((0.82, 0.52, 0.07), 0.20, 0.60, None, 0.0),
    "M_PC_Plastic_Rubber": ((0.045, 0.045, 0.05), 0.0, 0.92, None, 0.0),
    "M_PC_Lantern_Cool":   ((0.15, 0.75, 0.95), 0.0, 0.4, (0.15, 0.85, 1.0), 2.5),
    "M_PC_Lantern":        ((0.95, 0.55, 0.12), 0.0, 0.4, (1.0, 0.60, 0.15), 2.5),
}

# Классы: deckW/deckL — плита платформы; zoneW/zoneL — габариты невидимой зоны (для забора);
# contactZ — высота верха плиты в стыковке над началом пада; parkTopZ — верх плиты на парке.
CLASSES = [
    # key, root name, prefix, deckW, deckL, zoneW, zoneL, contactZ, thick, fenceH, signW, signH, parkTopZ, offsetX
    ("Light",   "DockPad_Light",   "DPLT", 12.0, 16.0,  18.0, 26.0,  3.0, 0.45, 3.4,  7.0, 2.4, 1.1, 0.0),
    ("Medium",  "DockPad_Medium",  "DPME", 18.0, 44.0,  28.0, 88.0,  4.2, 0.70, 4.6, 10.0, 3.6, 1.6, 90.0),
    ("Heavy",   "DockPad_Heavy",   "DPHV", 34.0, 76.0,  48.0, 150.0, 5.2, 1.00, 6.5, 17.0, 6.0, 2.4, 220.0),
    ("HeavyII", "DockPad_HeavyII", "DPH2", 90.0, 190.0, 120.0, 380.0, 7.0, 1.60, 9.5, 42.0, 12.0, 3.4, 560.0),
]

SEVEN_SEG = {
    0: "ABCDEF", 1: "BC", 2: "ABGED", 3: "ABGCD", 4: "FGBC",
    5: "AFGCD", 6: "AFGEDC", 7: "ABC", 8: "ABCDEFG", 9: "ABFGCD",
}


def ensure_materials():
    for name, (col, metal, rough, emit, estr) in MATERIALS.items():
        mat = bpy.data.materials.get(name)
        if mat is None:
            mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = (*col, 1.0)
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Roughness"].default_value = rough
        if emit is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = (*emit, 1.0)
            bsdf.inputs["Emission Strength"].default_value = estr
        mat.diffuse_color = (*col, 1.0)


def get_collection(name):
    coll = bpy.data.collections.get(name)
    if coll is None:
        coll = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(coll)
    coll.hide_viewport = False
    return coll


def link_only(obj, coll):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    if coll.name not in [c.name for c in obj.users_collection]:
        coll.objects.link(obj)


def _apply(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)


def box(name, coll, loc, dims, mat_name, rot=(0, 0, 0), parent=None):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc, rotation=rot)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = dims
    _apply(obj)
    if mat_name:
        obj.data.materials.append(bpy.data.materials[mat_name])
    link_only(obj, coll)
    if parent is not None:
        parent_keep(obj, parent)
    return obj


def cyl(name, coll, loc, radius, depth, mat_name, rot=(0, 0, 0), parent=None, vertices=20):
    bpy.ops.mesh.primitive_cylinder_add(radius=radius, depth=depth, location=loc, rotation=rot, vertices=vertices)
    obj = bpy.context.active_object
    obj.name = name
    _apply(obj)
    if mat_name:
        obj.data.materials.append(bpy.data.materials[mat_name])
    link_only(obj, coll)
    if parent is not None:
        parent_keep(obj, parent)
    return obj


def cone(name, coll, loc, r1, r2, depth, mat_name, rot=(0, 0, 0), parent=None):
    bpy.ops.mesh.primitive_cone_add(radius1=r1, radius2=r2, depth=depth, location=loc, rotation=rot, vertices=16)
    obj = bpy.context.active_object
    obj.name = name
    _apply(obj)
    if mat_name:
        obj.data.materials.append(bpy.data.materials[mat_name])
    link_only(obj, coll)
    if parent is not None:
        parent_keep(obj, parent)
    return obj


def torus(name, coll, loc, major, minor, mat_name, rot=(0, 0, 0), parent=None):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, major_segments=20, minor_segments=10,
                                     location=loc, rotation=rot)
    obj = bpy.context.active_object
    obj.name = name
    _apply(obj)
    if mat_name:
        obj.data.materials.append(bpy.data.materials[mat_name])
    link_only(obj, coll)
    if parent is not None:
        parent_keep(obj, parent)
    return obj


def parent_keep(child, parent):
    mw = child.matrix_world.copy()
    child.parent = parent
    child.matrix_parent_inverse = parent.matrix_world.inverted()
    child.matrix_local = parent.matrix_world.inverted() @ mw


def join_parts(parts, name, coll, parent=None, mat_name=None):
    """Склеить части (join блок x материал): parts — объекты одного материала."""
    if not parts:
        return None
    bpy.ops.object.select_all(action="DESELECT")
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    link_only(obj, coll)
    if parent is not None:
        parent_keep(obj, parent)
    return obj


def empty(name, coll, loc, parent=None):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = 1.0
    obj.location = loc
    coll.objects.link(obj)
    if parent is not None:
        parent_keep(obj, parent)
    return obj


def digit_mesh(slot_name, coll, center, w, h, depth, mat_name):
    """Сегментная цифра: центр (x,y,z) на плоскости знака (лицо смотрит -Y)."""
    t = h * 0.16
    cx, cy, cz = center
    seg_h = (w, depth, t)          # горизонтальные A/G/D
    seg_v = (t, depth, h * 0.5)    # вертикальные B/C/E/F
    pos = {
        "A": ((cx, cy, cz + h * 0.5 - t * 0.5), seg_h),
        "G": ((cx, cy, cz), seg_h),
        "D": ((cx, cy, cz - h * 0.5 + t * 0.5), seg_h),
        "B": ((cx + w * 0.5 - t * 0.5, cy, cz + h * 0.25), seg_v),
        "C": ((cx + w * 0.5 - t * 0.5, cy, cz - h * 0.25), seg_v),
        "E": ((cx - w * 0.5 + t * 0.5, cy, cz - h * 0.25), seg_v),
        "F": ((cx - w * 0.5 + t * 0.5, cy, cz + h * 0.25), seg_v),
    }
    objs = {}
    for dgt in range(10):
        parts = []
        for sname in SEVEN_SEG[dgt]:
            loc, dims = pos[sname]
            parts.append(box(f"{slot_name}_{dgt}_{sname}", coll, loc, dims, mat_name))
        objs[dgt] = join_parts(parts, f"{slot_name}_{dgt}", coll)
    return objs


def build_variant(spec):
    (key, root_name, pfx, deckW, deckL, zoneW, zoneL, contactZ, thick,
     fenceH, signW, signH, parkTopZ, offsetX) = spec

    # Очистка прежних объектов этого варианта (повторный запуск)
    for ob in list(bpy.data.objects):
        if ob.name.startswith(pfx + "_") or ob.name == root_name:
            bpy.data.objects.remove(ob, do_unlink=True)

    c_plat = get_collection(f"{pfx} - 05_PLATFORM")
    c_cabl = get_collection(f"{pfx} - 10_CABLES")
    c_fenc = get_collection(f"{pfx} - 20_FENCE")
    c_sign = get_collection(f"{pfx} - 30_SIGN")
    c_park = get_collection(f"{pfx} - 40_PARK")
    c_mark = get_collection(f"{pfx} - 90_MARKER")

    root = empty(root_name, c_mark, (offsetX, 0, 0))
    origin = Vector((offsetX, 0, 0))
    plat_root = empty(f"{pfx}_PlatformRoot", c_mark, tuple(origin), parent=root)
    empty(f"{pfx}_StagingCenter", c_mark, tuple(origin), parent=root)

    s = thick  # характерный масштаб толщины класса
    deck_top = contactZ
    deck_cz = deck_top - thick * 0.5
    deck_bot = deck_top - thick

    # ---------- ПЛАТФОРМА (движется с PlatformRoot) ----------
    deck = box(f"{pfx}_PLT_Deck", c_plat, tuple(origin + Vector((0, 0, deck_cz))),
               (deckW, deckL, thick), "M_PC_Plate")
    bev = deck.modifiers.new("bev", "BEVEL")
    bev.width = thick * 0.12
    bev.segments = 2
    parent_keep(deck, plat_root)

    # Рёбра под плитой: продольные балки + поперечины
    beams = []
    beam_h = max(0.5, thick * 1.6)
    for sx in (-1, 1):
        beams.append(box(f"{pfx}_beam{sx:+d}", c_plat,
                         tuple(origin + Vector((sx * deckW * 0.28, 0, deck_bot - beam_h * 0.5))),
                         (max(0.4, thick * 1.2), deckL * 0.92, beam_h), "M_PC_Steel_v2_Dark"))
    rib_n = max(3, int(deckL // 12))
    for i in range(rib_n):
        y = -deckL * 0.42 + i * (deckL * 0.84 / max(1, rib_n - 1))
        beams.append(box(f"{pfx}_rib{i}", c_plat,
                         tuple(origin + Vector((0, y, deck_bot - beam_h * 0.42))),
                         (deckW * 0.9, max(0.3, thick * 0.9), beam_h * 0.8), "M_PC_Steel_v2_Dark"))
    join_parts(beams, f"{pfx}_PLT_Underframe", c_plat, parent=plat_root)

    # Торцевой пояс безопасности по периметру верха
    band = []
    bw = max(0.25, thick * 0.9)
    bz = deck_top + 0.04
    band.append(box(f"{pfx}_bandF", c_plat, tuple(origin + Vector((0, -deckL * 0.5 + bw * 0.5, bz))), (deckW, bw, 0.08), "M_PC_Steel_v2_Safety"))
    band.append(box(f"{pfx}_bandB", c_plat, tuple(origin + Vector((0, deckL * 0.5 - bw * 0.5, bz))), (deckW, bw, 0.08), "M_PC_Steel_v2_Safety"))
    band.append(box(f"{pfx}_bandL", c_plat, tuple(origin + Vector((-deckW * 0.5 + bw * 0.5, 0, bz))), (bw, deckL, 0.08), "M_PC_Steel_v2_Safety"))
    band.append(box(f"{pfx}_bandR", c_plat, tuple(origin + Vector((deckW * 0.5 - bw * 0.5, 0, bz))), (bw, deckL, 0.08), "M_PC_Steel_v2_Safety"))
    join_parts(band, f"{pfx}_PLT_SafetyBand", c_plat, parent=plat_root)

    # Центральный коннектор стыковки с днищем: пилон + контактная плита + направляющие конусы
    conn = []
    py_h = max(0.6, thick * 1.8)
    conn.append(box(f"{pfx}_connPylon", c_plat, tuple(origin + Vector((0, 0, deck_top + py_h * 0.5))),
                    (max(1.2, deckW * 0.16), max(1.2, deckL * 0.10), py_h), "M_PC_Steel_v2_Dark"))
    conn.append(cyl(f"{pfx}_connPlate", c_plat, tuple(origin + Vector((0, 0, deck_top + py_h + 0.12))),
                    max(0.8, deckW * 0.11), 0.24, "M_PC_Steel_v2"))
    for sx in (-1, 1):
        for sy in (-1, 1):
            conn.append(cone(f"{pfx}_connGuide{sx:+d}{sy:+d}", c_plat,
                             tuple(origin + Vector((sx * deckW * 0.10, sy * deckL * 0.065, deck_top + py_h * 0.55))),
                             max(0.3, thick * 0.9), 0.05, py_h * 0.9, "M_PC_Steel_v2_Safety"))
    join_parts(conn[:2], f"{pfx}_PLT_Connector", c_plat, parent=plat_root)
    join_parts(conn[2:], f"{pfx}_PLT_Guides", c_plat, parent=plat_root)

    # Кабельные барабаны по кормовым углам + шины-трубки по палубе к коннектору
    drums = []
    for sx in (-1, 1):
        dx = sx * (deckW * 0.5 - max(1.0, thick * 2.4))
        dy = deckL * 0.5 - max(1.4, thick * 3.0)
        drums.append(cyl(f"{pfx}_drum{sx:+d}", c_cabl, tuple(origin + Vector((dx, dy, deck_top + max(0.5, thick * 1.1)))),
                         max(0.45, thick * 1.1), max(1.0, thick * 2.6), "M_PC_Steel_v2_Dark", rot=(0, math.radians(90), 0)))
        drums.append(box(f"{pfx}_drumFrame{sx:+d}", c_cabl, tuple(origin + Vector((dx, dy, deck_top + thick * 0.35))),
                         (max(0.4, thick * 0.8), max(0.8, thick * 1.6), max(0.7, thick * 0.7)), "M_PC_Steel_v2_Dark"))
    join_parts(drums, f"{pfx}_CBL_Drums", c_cabl, parent=plat_root)

    buses = []
    for sx in (-1, 1):
        # Шина-трубка: от барабана к коннектору. Ось цилиндра выставляется кватернионом
        # по вектору между точками (Euler-подбор здесь давал кривые палки на скриншоте).
        p_drum = origin + Vector((sx * (deckW * 0.5 - max(1.0, thick * 2.4)),
                                  deckL * 0.5 - max(1.4, thick * 3.0),
                                  deck_top + max(0.5, thick * 1.1)))
        p_conn = origin + Vector((sx * deckW * 0.11, deckL * 0.055, deck_top + py_h * 0.5))
        mid = (p_drum + p_conn) * 0.5
        direction = p_conn - p_drum
        length = direction.length
        bus = cyl(f"{pfx}_bus{sx:+d}", c_cabl, tuple(mid), max(0.13, thick * 0.30), length, "M_PC_Plastic_Rubber")
        bus.rotation_mode = "QUATERNION"
        bus.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(direction.normalized())
        _apply(bus)
        buses.append(bus)
    join_parts(buses, f"{pfx}_CBL_BusLines", c_cabl, parent=plat_root)

    # Шланги-петли под бортами плиты: компактные U-петли, верх спрятан под плитой
    # (T-DOCKPAD04 fix: крупные торы выглядели как колёса на бортах).
    hoses = []
    hose_n = max(2, int(deckL // 14))
    hose_r = max(0.45, thick * 0.95)
    for side in (-1, 1):
        for i in range(hose_n):
            y = -deckL * 0.38 + i * (deckL * 0.76 / max(1, hose_n - 1)) if hose_n > 1 else 0.0
            hoses.append(torus(f"{pfx}_hose{side:+d}_{i}", c_cabl,
                               tuple(origin + Vector((side * (deckW * 0.5 - hose_r * 0.35), y,
                                                      deck_bot - hose_r * 0.45))),
                               hose_r, max(0.10, thick * 0.26), "M_PC_Plastic_Rubber",
                               rot=(0, math.radians(90), 0)))
    join_parts(hoses, f"{pfx}_CBL_Hoses", c_cabl, parent=plat_root)

    # Угловые лампы платформы (отдельные меши на цвет — драйвер таблички/платформы переключает видимость)
    for lamp_mat, lamp_suffix in (("M_PC_Lantern_Cool", "LampCyan"), ("M_PC_Lantern", "LampAmber")):
        lamps = []
        for sx in (-1, 1):
            for sy in (-1, 1):
                lamps.append(box(f"{pfx}_lamp{sx:+d}{sy:+d}", c_plat,
                                 tuple(origin + Vector((sx * (deckW * 0.5 - bw), sy * (deckL * 0.5 - bw), deck_top + 0.16))),
                                 (max(0.35, thick * 0.8), max(0.35, thick * 0.8), 0.32), lamp_mat))
        join_parts(lamps, f"{pfx}_PLT_{lamp_suffix}", c_plat, parent=plat_root)

    # ---------- ЗАБОР-БАМПЕР (статик, без коллайдера — решение пользователя) ----------
    fence_y = zoneL * 0.5 + 3.0
    fence_w = zoneW + max(4.0, zoneW * 0.15)

    posts = []
    post_step = 6.0
    n_posts = max(2, int(fence_w // post_step) + 1)
    for i in range(n_posts):
        x = -fence_w * 0.5 + i * (fence_w / (n_posts - 1))
        posts.append(box(f"{pfx}_fpost{i}", c_fenc, tuple(origin + Vector((x, fence_y, fenceH * 0.5))),
                         (max(0.3, thick * 0.55), max(0.3, thick * 0.55), fenceH), "M_PC_Steel_v2_Dark"))
    join_parts(posts, f"{pfx}_FNC_Posts", c_fenc, parent=root)

    rails = []
    for rz in (0.55, 0.85):
        rails.append(box(f"{pfx}_frail{rz}", c_fenc, tuple(origin + Vector((0, fence_y, fenceH * rz))),
                         (fence_w, max(0.18, thick * 0.4), max(0.22, thick * 0.5)), "M_PC_Steel_v2"))
    bumper_z = fenceH * 0.30
    rails.append(box(f"{pfx}_fbumper", c_fenc, tuple(origin + Vector((0, fence_y - max(0.2, thick * 0.35), bumper_z))),
                     (fence_w, max(0.4, thick * 0.8), max(0.5, thick * 1.1)), "M_PC_Plastic_Rubber"))
    join_parts(rails, f"{pfx}_FNC_Rails", c_fenc, parent=root)

    # Боковые крылья забора (направляющие «воронка» к подходу)
    wings = []
    wing_len = max(6.0, fence_w * 0.22)
    for sx in (-1, 1):
        ang = math.radians(35) * sx
        cx = sx * (fence_w * 0.5 + math.sin(math.radians(35)) * wing_len * 0.5)
        cy = fence_y - math.cos(math.radians(35)) * wing_len * 0.5
        wings.append(box(f"{pfx}_wing{sx:+d}", c_fenc, tuple(origin + Vector((cx, cy, fenceH * 0.62))),
                         (wing_len, max(0.18, thick * 0.4), fenceH * 0.55), "M_PC_Steel_v2", rot=(0, 0, -ang)))
        wings.append(box(f"{pfx}_wingpost{sx:+d}", c_fenc,
                         tuple(origin + Vector((sx * (fence_w * 0.5 + math.sin(math.radians(35)) * wing_len), cy - math.cos(math.radians(35)) * wing_len * 0.5, fenceH * 0.5))),
                         (max(0.3, thick * 0.55), max(0.3, thick * 0.55), fenceH), "M_PC_Steel_v2_Dark"))
    join_parts(wings, f"{pfx}_FNC_Wings", c_fenc, parent=root)

    # ---------- ТАБЛИЧКА (на заборе, лицо смотрит -Y к подходящему борту) ----------
    sign_cz = fenceH * 0.66
    sign_plate_y = fence_y - max(0.35, thick * 0.7)
    plate = box(f"{pfx}_SIGN_Plate", c_sign, tuple(origin + Vector((0, sign_plate_y, sign_cz))),
                (signW, max(0.25, thick * 0.6), signH * 1.45), "M_PC_Steel_v2_Dark", parent=root)
    # Окантовка-рамка таблички (светлая сталь)
    frame_t = max(0.18, signH * 0.07)
    frame = []
    frame.append(box(f"{pfx}_signFT", c_sign, tuple(origin + Vector((0, sign_plate_y - 0.02, sign_cz + signH * 0.725))), (signW + frame_t, max(0.3, thick * 0.7), frame_t), "M_PC_Steel_v2_Light"))
    frame.append(box(f"{pfx}_signFB", c_sign, tuple(origin + Vector((0, sign_plate_y - 0.02, sign_cz - signH * 0.725))), (signW + frame_t, max(0.3, thick * 0.7), frame_t), "M_PC_Steel_v2_Light"))
    frame.append(box(f"{pfx}_signFL", c_sign, tuple(origin + Vector((-signW * 0.5 - frame_t * 0.5, sign_plate_y - 0.02, sign_cz))), (frame_t, max(0.3, thick * 0.7), signH * 1.45), "M_PC_Steel_v2_Light"))
    frame.append(box(f"{pfx}_signFR", c_sign, tuple(origin + Vector((signW * 0.5 + frame_t * 0.5, sign_plate_y - 0.02, sign_cz))), (frame_t, max(0.3, thick * 0.7), signH * 1.45), "M_PC_Steel_v2_Light"))
    join_parts(frame, f"{pfx}_SIGN_Frame", c_sign, parent=root)

    # Цифры: два слота (десятки/единицы), каждая цифра 0-9 отдельным мешем (префаб включает нужную)
    digit_h = signH * 0.95
    digit_w = digit_h * 0.58
    digit_depth = max(0.14, digit_h * 0.09)
    face_y = sign_plate_y - max(0.21, thick * 0.35)
    slot_dx = digit_w * 0.72
    for slot, sx in (("A", -1), ("B", 1)):
        digits = digit_mesh(f"{pfx}_SIGN_Digit{slot}", c_sign,
                            (origin.x + sx * slot_dx, face_y, origin.z + sign_cz),
                            digit_w, digit_h, digit_depth, "M_PC_Lantern_Cool")
        for dgt, obj in digits.items():
            parent_keep(obj, root)

    # Лампы состояния над табличкой: корпус + cyan/amber линзы отдельными мешами
    lamp_y = sign_plate_y - max(0.3, thick * 0.6)
    lamp_z = sign_cz + signH * 0.725 + frame_t + max(0.35, signH * 0.16)
    housing_w = signW * 0.7
    box(f"{pfx}_SIGN_LampHousing", c_sign, tuple(origin + Vector((0, sign_plate_y, lamp_z))),
        (housing_w, max(0.3, thick * 0.6), max(0.5, signH * 0.30)), "M_PC_Steel_v2_Dark", parent=root)
    lens_w = housing_w * 0.42
    lens_h = max(0.34, signH * 0.20)
    box(f"{pfx}_SIGN_LampCyan", c_sign, tuple(origin + Vector((-housing_w * 0.25, lamp_y, lamp_z))),
        (lens_w, max(0.2, thick * 0.45), lens_h), "M_PC_Lantern_Cool", parent=root)
    box(f"{pfx}_SIGN_LampAmber", c_sign, tuple(origin + Vector((housing_w * 0.25, lamp_y, lamp_z))),
        (lens_w, max(0.2, thick * 0.45), lens_h), "M_PC_Lantern", parent=root)
    empty(f"{pfx}_SignCenter", c_mark, tuple(origin + Vector((0, face_y, sign_cz))), parent=root)

    # ---------- ПАРК ПЛАТФОРМЫ (статик за забором: опоры + направляющие) ----------
    park_y = fence_y + 5.0 + deckL * 0.5
    empty(f"{pfx}_PlatformPark", c_mark, tuple(origin + Vector((0, park_y, parkTopZ))), parent=root)

    park_parts = []
    for sx in (-1, 1):
        tx = sx * (deckW * 0.5 - max(0.8, thick * 1.4))
        park_parts.append(box(f"{pfx}_parkTower{sx:+d}", c_park,
                              tuple(origin + Vector((tx, park_y, parkTopZ * 0.5))),
                              (max(0.6, thick * 1.4), max(0.8, thick * 1.8), parkTopZ), "M_PC_Steel_v2_Dark"))
        park_parts.append(box(f"{pfx}_parkBeam{sx:+d}", c_park,
                              tuple(origin + Vector((tx, park_y, parkTopZ - thick * 0.3))),
                              (max(0.5, thick * 1.1), deckL * 0.7, max(0.4, thick * 0.8)), "M_PC_Steel_v2"))
    park_parts.append(box(f"{pfx}_parkCross", c_park, tuple(origin + Vector((0, park_y + deckL * 0.30, parkTopZ * 0.55))),
                          (deckW * 0.95, max(0.5, thick), max(0.5, thick * 1.1)), "M_PC_Steel_v2_Dark"))
    join_parts(park_parts, f"{pfx}_PRK_Support", c_park, parent=root)

    guide_parts = []
    for sx in (-1, 1):
        gx = sx * (deckW * 0.5 - max(0.8, thick * 1.4))
        gy0 = -deckL * 0.5
        gy1 = park_y
        guide_parts.append(box(f"{pfx}_guide{sx:+d}", c_park,
                               tuple(origin + Vector((gx, (gy0 + gy1) * 0.5, 0.18))),
                               (max(0.35, thick * 0.7), gy1 - gy0, 0.36), "M_PC_Steel_v2_Safety"))
    join_parts(guide_parts, f"{pfx}_PRK_Guides", c_park, parent=root)

    print(f"[DockPads] built {root_name}: deck {deckW}x{deckL} fenceY={fence_y:.1f} parkY={park_y:.1f} sign {signW}x{signH}")
    return root


def export_variant(root):
    os.makedirs(OUT_FBX_DIR, exist_ok=True)
    filepath = os.path.join(OUT_FBX_DIR, root.name + ".fbx")
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        axis_forward="-Z",
        axis_up="Y",
        apply_scale_options="FBX_SCALE_UNITS",
        apply_unit_scale=True,
        global_scale=1.0,
        use_mesh_modifiers=True,
        mesh_smooth_type="OFF",
    )
    print(f"[DockPads] exported {filepath}")


def main():
    ensure_materials()
    # Сброс дефолтной сцены (Cube/Light/Camera) — только если это стартовая сцена без нашей работы
    for ob in list(bpy.data.objects):
        if ob.name in ("Cube", "Light", "Camera"):
            bpy.data.objects.remove(ob, do_unlink=True)

    roots = []
    for spec in CLASSES:
        roots.append(build_variant(spec))

    for root in roots:
        export_variant(root)

    os.makedirs(os.path.dirname(OUT_BLEND), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
    print(f"[DockPads] saved {OUT_BLEND}")
    print("[DockPads] DONE")


main()
