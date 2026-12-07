# T-AIRP01 — Air Purifier Mega: layered air-purification plant for Project C.
# Blender 4.x, meters, Z-up, front = -Y. Exports one static body, three rotors
# and four hinged dampers as separate objects so Unity can animate them.

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

TAG = "AirPurifier_Mega"
W = 14.0          # X
D = 10.0          # Y
H = 16.4          # Z

scene = bpy.context.scene


def reset_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights):
        for item in list(block):
            if item.users == 0:
                block.remove(item)
    for coll in list(bpy.data.collections):
        bpy.data.collections.remove(coll)


reset_scene()

ROOT = bpy.data.collections.new("AIRPURIFIER")
scene.collection.children.link(ROOT)


def col(name, parent=ROOT):
    c = bpy.data.collections.new(name)
    parent.children.link(c)
    return c


C_BASE = col("00_BASE")
C_INTAKE = col("10_INTAKE")
C_FILTER = col("20_FILTERS")
C_PIPE = col("30_PIPES")
C_DECK = col("40_DECK")
C_TURBINE = col("50_TURBINES")
C_MOVE = col("60_MOVING")
C_MARK = col("90_MARKERS")


def make_mat(name, color, metallic=0.0, roughness=0.6, emission=None):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = 4.0
    m.diffuse_color = (*color, 1.0)
    return m


M_GREEN = make_mat("M_AIRP_Steel_Green", (0.17, 0.33, 0.29), 0.55, 0.58)
M_BLUE = make_mat("M_AIRP_Steel_Blue", (0.27, 0.40, 0.47), 0.70, 0.44)
M_DARK = make_mat("M_AIRP_Steel_Dark", (0.09, 0.11, 0.12), 0.80, 0.52)
M_RUST = make_mat("M_AIRP_Iron_Rust", (0.31, 0.16, 0.08), 0.25, 0.82)
M_BRASS = make_mat("M_AIRP_Brass", (0.63, 0.43, 0.17), 1.0, 0.34)
M_COPPER = make_mat("M_AIRP_Copper", (0.55, 0.28, 0.15), 1.0, 0.40)
M_FILTER = make_mat("M_AIRP_Filter", (0.58, 0.52, 0.39), 0.0, 0.95)
M_FILTER_FRESH = make_mat("M_AIRP_Filter_Fresh", (0.78, 0.75, 0.63), 0.0, 0.92)
M_SAFETY = make_mat("M_AIRP_Safety", (0.82, 0.60, 0.07), 0.35, 0.52)
M_GLASS = make_mat("M_AIRP_Glass", (0.23, 0.52, 0.43), 0.0, 0.12)
M_LIGHT = make_mat("M_AIRP_Light", (0.20, 0.90, 0.45), 0.0, 0.30, (0.18, 0.95, 0.42))
M_RUBBER = make_mat("M_AIRP_Rubber", (0.035, 0.035, 0.04), 0.0, 0.90)


def _select_only(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def _finish(obj, name, material, collection, rotation=None):
    obj.name = name
    if rotation is not None:
        obj.rotation_euler = rotation
    _select_only(obj)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    if material is not None:
        obj.data.materials.append(material)
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    collection.objects.link(obj)
    return obj


def box(name, loc, size, material, collection, rotation=None):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
    obj = bpy.context.object
    obj.scale = size
    return _finish(obj, name, material, collection, rotation)


def cyl(name, loc, radius, depth, material, collection, axis='Z', verts=24):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc)
    obj = bpy.context.object
    rot = None
    if axis == 'X':
        rot = (0.0, math.pi / 2.0, 0.0)
    elif axis == 'Y':
        rot = (math.pi / 2.0, 0.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def torus(name, loc, major, minor, material, collection, axis='Y'):
    bpy.ops.mesh.primitive_torus_add(location=loc, major_radius=major, minor_radius=minor,
                                     major_segments=32, minor_segments=8)
    obj = bpy.context.object
    rot = (math.pi / 2.0, 0.0, 0.0) if axis == 'Y' else None
    return _finish(obj, name, material, collection, rot)


def sphere(name, loc, radius, material, collection):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=radius, location=loc)
    return _finish(bpy.context.object, name, material, collection)


def bar(name, a, b, radius, material, collection, verts=10):
    a = Vector(a)
    b = Vector(b)
    vec = b - a
    length = vec.length
    mid = (a + b) * 0.5
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=length, location=mid)
    obj = bpy.context.object
    obj.rotation_euler = vec.to_track_quat('Z', 'Y').to_euler()
    return _finish(obj, name, material, collection)


def join(objs, name, collection=None):
    objs = [o for o in objs if o is not None]
    if not objs:
        raise RuntimeError("join: empty list " + name)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = name
    if collection is not None:
        for c in list(obj.users_collection):
            c.objects.unlink(obj)
        collection.objects.link(obj)
    return obj


def set_origin(obj, pivot):
    scene.cursor.location = Vector(pivot)
    _select_only(obj)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')


def shade_flat(obj):
    for p in obj.data.polygons:
        p.use_smooth = False


def tube_mesh(name, center, radius, thickness, length, material, collection, axis='Y', verts=32):
    mesh = bpy.data.meshes.new(name)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    bm = bmesh.new()
    y0, y1 = -length * 0.5, length * 0.5
    ro, ri = radius, radius - thickness
    out0, out1, inn0, inn1 = [], [], [], []
    for i in range(verts):
        a = 2.0 * math.pi * i / verts
        c, s = math.cos(a), math.sin(a)
        out0.append(bm.verts.new((c * ro, y0, s * ro)))
        out1.append(bm.verts.new((c * ro, y1, s * ro)))
        inn0.append(bm.verts.new((c * ri, y0, s * ri)))
        inn1.append(bm.verts.new((c * ri, y1, s * ri)))
    for i in range(verts):
        j = (i + 1) % verts
        bm.faces.new((out0[i], out0[j], out1[j], out1[i]))
        bm.faces.new((inn1[i], inn1[j], inn0[j], inn0[i]))
        bm.faces.new((out0[j], out0[i], inn0[i], inn0[j]))
        bm.faces.new((out1[i], out1[j], inn1[j], inn1[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj.location = Vector(center)
    if axis == 'X':
        obj.rotation_euler = (0.0, 0.0, math.pi / 2.0)
    elif axis == 'Z':
        obj.rotation_euler = (-math.pi / 2.0, 0.0, 0.0)
    _select_only(obj)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    obj.data.materials.append(material)
    shade_flat(obj)
    return obj


def grille(name, center, width, height, material, collection, normal='Y', bar_size=0.038,
           spacing=0.22, depth=0.10):
    parts = []
    cx, cy, cz = center
    count_x = max(2, int(width / spacing))
    count_z = max(2, int(height / spacing))
    if normal == 'Y':
        for i in range(count_x + 1):
            x = cx - width * 0.5 + width * i / count_x
            parts.append(box(f"{name}_v{i}", (x, cy, cz), (bar_size, depth, height), material, collection))
        for i in range(count_z + 1):
            z = cz - height * 0.5 + height * i / count_z
            parts.append(box(f"{name}_h{i}", (cx, cy, z), (width, depth, bar_size), material, collection))
    else:
        for i in range(count_x + 1):
            y = cy - width * 0.5 + width * i / count_x
            parts.append(box(f"{name}_v{i}", (cx, y, cz), (depth, bar_size, height), material, collection))
        for i in range(count_z + 1):
            z = cz - height * 0.5 + height * i / count_z
            parts.append(box(f"{name}_h{i}", (cx, cy, z), (depth, width, bar_size), material, collection))
    return join(parts, name, collection)


static_parts = []


def S(obj):
    static_parts.append(obj)
    return obj


# =====================================================================
# 00 BASE — slab, corner columns, perimeter beams
# =====================================================================
S(box("Base_Slab", (0, 0, 0.25), (W + 0.8, D + 0.8, 0.50), M_RUST, C_BASE))
S(box("Base_Rim_F", (0, -D / 2 - 0.30, 0.55), (W + 0.8, 0.20, 0.60), M_DARK, C_BASE))
S(box("Base_Rim_B", (0, D / 2 + 0.30, 0.55), (W + 0.8, 0.20, 0.60), M_DARK, C_BASE))
S(box("Base_Rim_L", (-W / 2 - 0.30, 0, 0.55), (0.20, D + 0.4, 0.60), M_DARK, C_BASE))
S(box("Base_Rim_R", (W / 2 + 0.30, 0, 0.55), (0.20, D + 0.4, 0.60), M_DARK, C_BASE))

for sx in (-1, 1):
    for sy in (-1, 1):
        S(box(f"Corner_{sx}_{sy}", (sx * (W / 2 - 0.35), sy * (D / 2 - 0.35), 5.0),
              (0.62, 0.62, 9.1), M_GREEN, C_BASE))
        S(box(f"CornerFoot_{sx}_{sy}", (sx * (W / 2 - 0.35), sy * (D / 2 - 0.35), 0.75),
              (0.95, 0.95, 0.55), M_RUST, C_BASE))

S(box("Beam_Intake_Top", (0, 0, 4.15), (W + 0.2, D + 0.2, 0.34), M_GREEN, C_BASE))
S(box("Beam_Intake_Mid", (0, 0, 2.15), (W + 0.1, D + 0.1, 0.22), M_DARK, C_BASE))
S(box("Beam_Deck_Top", (0, 0, 9.25), (W + 0.3, D + 0.3, 0.30), M_GREEN, C_BASE))

# =====================================================================
# 10 INTAKE — dark inner plenum, four grille faces, hoods, bottom dampers
# =====================================================================
S(box("Intake_InnerDark", (0, 0, 2.35), (W - 1.0, D - 1.0, 3.05), M_DARK, C_INTAKE))

S(grille("Grille_Front", (0, -D / 2 - 0.02, 2.30), W - 1.0, 3.0, M_DARK, C_INTAKE,
         normal='Y', bar_size=0.045, spacing=0.25, depth=0.12))
S(grille("Grille_Back", (0, D / 2 + 0.02, 2.30), W - 1.0, 3.0, M_DARK, C_INTAKE,
         normal='Y', bar_size=0.045, spacing=0.25, depth=0.12))
S(grille("Grille_Left", (-W / 2 - 0.02, 0, 2.30), D - 1.0, 3.0, M_DARK, C_INTAKE,
         normal='X', bar_size=0.045, spacing=0.25, depth=0.12))
S(grille("Grille_Right", (W / 2 + 0.02, 0, 2.30), D - 1.0, 3.0, M_DARK, C_INTAKE,
         normal='X', bar_size=0.045, spacing=0.25, depth=0.12))

# Front mullions + rusted bottom skirt
for i in range(5):
    x = -W / 2 + 0.4 + i * (W - 0.8) / 4.0
    S(box(f"Mullion_F{i}", (x, -D / 2 - 0.08, 2.30), (0.20, 0.28, 3.2), M_GREEN, C_INTAKE))
for i in range(4):
    y = -D / 2 + 0.4 + i * (D - 0.8) / 3.0
    S(box(f"Mullion_L{i}", (-W / 2 - 0.08, y, 2.30), (0.28, 0.20, 3.2), M_GREEN, C_INTAKE))
    S(box(f"Mullion_R{i}", (W / 2 + 0.08, y, 2.30), (0.28, 0.20, 3.2), M_GREEN, C_INTAKE))
S(box("Skirt_F", (0, -D / 2 - 0.12, 0.72), (W, 0.22, 0.55), M_RUST, C_INTAKE))
S(box("Skirt_L", (-W / 2 - 0.12, 0, 0.72), (0.22, D, 0.55), M_RUST, C_INTAKE))
S(box("Skirt_R", (W / 2 + 0.12, 0, 0.72), (0.22, D, 0.55), M_RUST, C_INTAKE))

# Three intake mouth frames on the front (visual rhythm of the reference)
for i, x in enumerate((-4.55, 0.0, 4.55)):
    S(box(f"Hood_F{i}_T", (x, -D / 2 - 0.28, 3.90), (4.0, 0.55, 0.35), M_BLUE, C_INTAKE))
    S(box(f"Hood_F{i}_B", (x, -D / 2 - 0.28, 0.95), (4.0, 0.55, 0.28), M_BLUE, C_INTAKE))
    S(box(f"Hood_F{i}_L", (x - 2.0, -D / 2 - 0.28, 2.42), (0.28, 0.55, 3.2), M_BLUE, C_INTAKE))
    S(box(f"Hood_F{i}_R", (x + 2.0, -D / 2 - 0.28, 2.42), (0.28, 0.55, 3.2), M_BLUE, C_INTAKE))

# =====================================================================
# 20 FILTERS — cassette banks on front and sides
# =====================================================================
S(box("Filter_Shell", (0, 0, 6.35), (W - 1.4, D - 1.4, 4.1), M_GREEN, C_FILTER))
S(box("Filter_InnerDark", (0, 0, 6.35), (W - 2.0, D - 2.0, 3.6), M_DARK, C_FILTER))


def cassette(name, center, width, height, depth, rotation_z=0.0):
    parts = []
    cx, cy, cz = center
    parts.append(box(name + "_Frame", center, (width, depth, height), M_BRASS, C_FILTER,
                     rotation=(0, 0, rotation_z)))
    parts.append(box(name + "_Face", (cx, cy - 0.02 if rotation_z == 0 else cy, cz),
                     (width - 0.18, depth + 0.04, height - 0.18), M_FILTER, C_FILTER,
                     rotation=(0, 0, rotation_z)))
    for k in range(3):
        off = (k - 1) * height * 0.28
        if abs(rotation_z) < 0.01:
            parts.append(box(f"{name}_Seam{k}", (cx, cy - depth * 0.52, cz + off),
                             (width - 0.22, 0.05, 0.05), M_FILTER_FRESH, C_FILTER))
        else:
            parts.append(box(f"{name}_Seam{k}", (cx - depth * 0.52, cy, cz + off),
                             (0.05, width - 0.22, 0.05), M_FILTER_FRESH, C_FILTER))
    # steel clamps top/bottom
    if abs(rotation_z) < 0.01:
        parts.append(box(name + "_ClampT", (cx, cy - depth * 0.56, cz + height * 0.46),
                         (width * 0.9, 0.10, 0.10), M_DARK, C_FILTER))
        parts.append(box(name + "_ClampB", (cx, cy - depth * 0.56, cz - height * 0.46),
                         (width * 0.9, 0.10, 0.10), M_DARK, C_FILTER))
    else:
        parts.append(box(name + "_ClampT", (cx - depth * 0.56, cy, cz + height * 0.46),
                         (0.10, width * 0.9, 0.10), M_DARK, C_FILTER))
        parts.append(box(name + "_ClampB", (cx - depth * 0.56, cy, cz - height * 0.46),
                         (0.10, width * 0.9, 0.10), M_DARK, C_FILTER))
    return join(parts, name, C_FILTER)


for row, z in enumerate((5.35, 7.55)):
    for i in range(6):
        x = -5.0 + i * 2.0
        S(cassette(f"Cassette_F{row}_{i}", (x, -4.85, z), 1.80, 1.90, 0.62))
for row, z in enumerate((5.35, 7.55)):
    for i in range(4):
        y = -3.0 + i * 2.0
        S(cassette(f"Cassette_L{row}_{i}", (-6.85, y, z), 1.80, 1.90, 0.62, math.pi / 2))
        S(cassette(f"Cassette_R{row}_{i}", (6.85, y, z), 1.80, 1.90, 0.62, math.pi / 2))

# Support rails between the filter shell and the protruding cassettes
for z in (4.60, 6.45, 8.25):
    S(box(f"CassetteRail_F{z}", (0, -4.62, z), (12.8, 0.52, 0.22), M_DARK, C_FILTER))
    S(box(f"CassetteRail_L{z}", (-6.60, 0, z), (0.52, 8.8, 0.22), M_DARK, C_FILTER))
    S(box(f"CassetteRail_R{z}", (6.60, 0, z), (0.52, 8.8, 0.22), M_DARK, C_FILTER))

# Front/side mullions break the cassette wall into readable units
for i in range(7):
    x = -6.0 + i * 2.0
    S(box(f"CassetteMullion_F{i}", (x, -5.24, 6.45), (0.13, 0.20, 4.05), M_GREEN, C_FILTER))
S(box("CassetteBand_F", (0, -5.23, 6.45), (12.6, 0.17, 0.16), M_GREEN, C_FILTER))
for sx in (-1, 1):
    for i in range(5):
        y = -4.0 + i * 2.0
        S(box(f"CassetteMullion_S{sx}_{i}", (sx * 7.22, y, 6.45), (0.20, 0.13, 4.05),
              M_GREEN, C_FILTER))
    S(box(f"CassetteBand_S{sx}", (sx * 7.21, 0, 6.45), (0.17, 8.6, 0.16), M_GREEN, C_FILTER))

# Service catwalk in front of the filter bank
S(box("Catwalk_F", (0, -D / 2 - 0.95, 4.25), (W + 0.4, 1.1, 0.16), M_DARK, C_FILTER))
for i in range(9):
    x = -W / 2 + 0.2 + i * (W - 0.4) / 8.0
    S(box(f"CatwalkPost{i}", (x, -D / 2 - 1.42, 4.80), (0.09, 0.09, 1.1), M_SAFETY, C_FILTER))
S(box("CatwalkRailTop", (0, -D / 2 - 1.42, 5.32), (W, 0.09, 0.09), M_SAFETY, C_FILTER))
S(box("CatwalkRailMid", (0, -D / 2 - 1.42, 4.92), (W, 0.07, 0.07), M_SAFETY, C_FILTER))

# =====================================================================
# 30 PIPES — copper/brass manifolds, valves, gauges
# =====================================================================
for z in (4.55, 8.15):
    S(bar(f"Pipe_F{z}", (-W / 2 - 0.7, -D / 2 - 0.95, z), (W / 2 + 0.7, -D / 2 - 0.95, z),
          0.13, M_BRASS, C_PIPE))
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.15)
        S(sphere(f"Elbow_F{z}_{sx}", (x, -D / 2 - 0.95, z), 0.16, M_BRASS, C_PIPE))
        S(bar(f"Pipe_Side{z}_{sx}", (x, -D / 2 - 0.95, z),
              (x, D / 2 + 0.95, z), 0.11, M_COPPER, C_PIPE))
for x in (-5.0, 0.0, 5.0):
    S(cyl(f"ValveStem_{x}", (x, -D / 2 - 1.10, 6.35), 0.07, 1.5, M_BRASS, C_PIPE, axis='Z'))
    S(torus(f"ValveWheel_{x}", (x, -D / 2 - 1.10, 7.15), 0.30, 0.05, M_RUST, C_PIPE, axis='Y'))
    for k in range(3):
        a = k * math.pi / 3.0
        S(box(f"ValveSpoke_{x}_{k}", (x + math.cos(a) * 0.30, -D / 2 - 1.10, 7.15 + math.sin(a) * 0.30),
              (0.05, 0.03, 0.30), M_RUST, C_PIPE, rotation=(0, 0, a)))
for i, (x, z) in enumerate(((-3.2, 4.55), (3.2, 4.55), (-3.2, 8.15), (3.2, 8.15))):
    S(cyl(f"Gauge_{i}", (x, -D / 2 - 1.18, z + 0.55), 0.24, 0.16, M_BRASS, C_PIPE, axis='Y'))
    S(cyl(f"GaugeGlass_{i}", (x, -D / 2 - 1.27, z + 0.55), 0.18, 0.04, M_GLASS, C_PIPE, axis='Y'))
    S(box(f"GaugeNeedle_{i}", (x, -D / 2 - 1.31, z + 0.55), (0.02, 0.02, 0.22), M_DARK, C_PIPE,
          rotation=(0, 0.6, 0)))

# Vertical risers at the back corners
for sx in (-1, 1):
    x = sx * (W / 2 - 0.9)
    S(bar(f"Riser_{sx}", (x, D / 2 + 0.55, 1.0), (x, D / 2 + 0.55, 9.2), 0.11, M_COPPER, C_PIPE))
    S(sphere(f"RiserElbow_{sx}", (x, D / 2 + 0.55, 9.2), 0.14, M_BRASS, C_PIPE))

# =====================================================================
# 40 DECK — top plate, railings, ladder, control cabinet, vent boxes
# =====================================================================
S(box("Deck_Plate", (0, 0, 9.45), (W + 0.4, D + 0.4, 0.30), M_GREEN, C_DECK))
S(box("Deck_Rim_F", (0, -D / 2 - 0.28, 9.32), (W + 0.5, 0.28, 0.34), M_DARK, C_DECK))
S(box("Deck_Rim_B", (0, D / 2 + 0.28, 9.32), (W + 0.5, 0.28, 0.34), M_DARK, C_DECK))
S(box("Deck_Rim_L", (-W / 2 - 0.28, 0, 9.32), (0.28, D + 0.5, 0.34), M_DARK, C_DECK))
S(box("Deck_Rim_R", (W / 2 + 0.28, 0, 9.32), (0.28, D + 0.5, 0.34), M_DARK, C_DECK))

for side in ('F', 'B', 'L', 'R'):
    if side == 'F':
        xs = [-W / 2 + i * W / 8.0 for i in range(9)]
        for i, x in enumerate(xs):
            S(box(f"RailPost_F{i}", (x, -D / 2 - 0.6, 10.05), (0.09, 0.09, 1.25), M_SAFETY, C_DECK))
        S(box("RailTop_F", (0, -D / 2 - 0.6, 10.62), (W + 0.2, 0.09, 0.09), M_SAFETY, C_DECK))
        S(box("RailMid_F", (0, -D / 2 - 0.6, 10.12), (W + 0.2, 0.07, 0.07), M_SAFETY, C_DECK))
    elif side == 'B':
        for i in range(9):
            x = -W / 2 + i * W / 8.0
            S(box(f"RailPost_B{i}", (x, D / 2 + 0.6, 10.05), (0.09, 0.09, 1.25), M_SAFETY, C_DECK))
        S(box("RailTop_B", (0, D / 2 + 0.6, 10.62), (W + 0.2, 0.09, 0.09), M_SAFETY, C_DECK))
    else:
        sx = -1 if side == 'L' else 1
        x = sx * (W / 2 + 0.6)
        for i in range(6):
            y = -D / 2 + i * D / 5.0
            S(box(f"RailPost_{side}{i}", (x, y, 10.05), (0.09, 0.09, 1.25), M_SAFETY, C_DECK))
        S(box(f"RailTop_{side}", (x, 0, 10.62), (0.09, D + 0.2, 0.09), M_SAFETY, C_DECK))
        S(box(f"RailMid_{side}", (x, 0, 10.12), (0.07, D + 0.2, 0.07), M_SAFETY, C_DECK))

# Ladder on the back face
LADDER_X = 4.55
for sx in (-1, 1):
    S(bar(f"LadderRail_{sx}", (LADDER_X + sx * 0.45, D / 2 + 0.45, 0.6),
          (LADDER_X + sx * 0.45, D / 2 + 0.45, 9.4),
          0.055, M_DARK, C_DECK))
for i in range(18):
    z = 0.9 + i * 0.48
    S(bar(f"LadderRung{i}", (LADDER_X - 0.45, D / 2 + 0.45, z),
          (LADDER_X + 0.45, D / 2 + 0.45, z), 0.032, M_DARK, C_DECK))

# Rear service door, panel seams and pipe manifold (the back face reads from the street too)
S(box("RearDoor_Frame", (0, D / 2 - 0.64, 6.55), (2.8, 0.14, 3.3), M_DARK, C_FILTER))
S(box("RearDoor_Leaf", (0, D / 2 - 0.56, 6.55), (2.4, 0.10, 2.9), M_GREEN, C_FILTER))
S(box("RearDoor_HingeT", (-1.05, D / 2 - 0.50, 7.85), (0.16, 0.08, 0.55), M_BRASS, C_FILTER))
S(box("RearDoor_HingeB", (-1.05, D / 2 - 0.50, 5.25), (0.16, 0.08, 0.55), M_BRASS, C_FILTER))
S(box("RearDoor_Handle", (1.0, D / 2 - 0.47, 6.5), (0.10, 0.10, 0.55), M_BRASS, C_FILTER))
for i, x in enumerate((-4.6, -2.0, 2.0, 4.6)):
    S(box(f"RearSeam{i}", (x, D / 2 - 0.64, 6.45), (0.12, 0.10, 4.0), M_GREEN, C_FILTER))
S(box("RearBand", (0, D / 2 - 0.64, 8.35), (12.2, 0.10, 0.16), M_GREEN, C_FILTER))
S(box("RearBandLow", (0, D / 2 - 0.64, 4.45), (12.2, 0.10, 0.16), M_GREEN, C_FILTER))
for i, x in enumerate((-4.4, 4.4)):
    S(box(f"RearJunction{i}", (x, D / 2 - 0.52, 7.9), (0.7, 0.28, 0.8), M_BLUE, C_FILTER))
    S(cyl(f"RearJunctionLamp{i}", (x, D / 2 - 0.36, 8.05), 0.07, 0.06, M_LIGHT, C_FILTER, axis='Y'))
S(bar("RearPipe", (-6.1, D / 2 - 0.45, 9.2), (6.1, D / 2 - 0.45, 9.2), 0.10, M_COPPER, C_PIPE))
S(bar("RearPipeLow", (-6.1, D / 2 - 0.45, 4.55), (6.1, D / 2 - 0.45, 4.55), 0.10, M_BRASS, C_PIPE))

# Control cabinet (rear left) with vents and a lamp
S(box("Cabinet", (-5.2, 3.4, 10.35), (2.1, 1.0, 1.9), M_GREEN, C_DECK))
S(box("CabinetDoor", (-5.2, 2.88, 10.35), (1.9, 0.08, 1.7), M_DARK, C_DECK))
S(box("CabinetHandle", (-4.35, 2.82, 10.35), (0.10, 0.08, 0.30), M_BRASS, C_DECK))
for i in range(6):
    S(box(f"CabinetVent{i}", (-5.2, 2.83, 10.75 + i * 0.10), (1.2, 0.04, 0.04), M_DARK, C_DECK))
S(cyl("CabinetLamp", (-4.55, 2.80, 11.15), 0.09, 0.08, M_LIGHT, C_DECK, axis='Y'))

# =====================================================================
# 50 TURBINES — three shrouded fans, rotors are separate objects
# =====================================================================
rotors = []
TURB_X = (-4.55, 0.0, 4.55)
TURB_Z = 12.15
TURB_Y = 0.55

for idx, x in enumerate(TURB_X):
    S(box(f"Turbine_Base_{idx}", (x, TURB_Y, 9.95), (3.5, 3.7, 0.95), M_GREEN, C_TURBINE))
    S(box(f"Turbine_BaseRib_{idx}", (x, TURB_Y, 10.35), (2.9, 3.1, 0.20), M_DARK, C_TURBINE))
    for sx in (-1, 1):
        S(box(f"Turbine_Strut_{idx}_{sx}", (x + sx * 1.35, TURB_Y, 10.25), (0.30, 1.0, 1.0),
              M_BLUE, C_TURBINE))

    # Hollow duct (outer shroud) along Y
    S(tube_mesh(f"Turbine_Duct_{idx}", (x, TURB_Y, TURB_Z), 1.72, 0.18, 3.0, M_BLUE, C_TURBINE,
                axis='Y', verts=40))
    S(torus(f"Turbine_LipFront_{idx}", (x, TURB_Y - 1.50, TURB_Z), 1.70, 0.13, M_DARK, C_TURBINE, axis='Y'))
    S(torus(f"Turbine_LipBack_{idx}", (x, TURB_Y + 1.50, TURB_Z), 1.70, 0.11, M_DARK, C_TURBINE, axis='Y'))

    # Stator vanes behind the rotor
    for k in range(8):
        a = 2.0 * math.pi * k / 8.0
        S(box(f"Stator_{idx}_{k}", (x, TURB_Y + 0.35, TURB_Z), (0.09, 0.30, 1.25), M_DARK, C_TURBINE,
              rotation=(0, a, 0)))

    # Rear elbow/riser to the clean-air stack
    S(cyl(f"Turbine_RearRiser_{idx}", (x, TURB_Y + 1.80, 13.50), 0.65, 3.1, M_BLUE, C_TURBINE, axis='Z'))
    S(sphere(f"Turbine_RearElbow_{idx}", (x, TURB_Y + 1.55, 15.00), 0.69, M_BLUE, C_TURBINE))
    S(tube_mesh(f"Turbine_StackBell_{idx}", (x, TURB_Y + 1.55, 15.80), 0.95, 0.10, 0.9,
                M_DARK, C_TURBINE, axis='Z', verts=28))

    # Rotor: hub + 9 pitched blades + tip ring. Axis = Y, disc plane XZ.
    hub = cyl(f"RotorHub_{idx}", (x, TURB_Y - 1.15, TURB_Z), 0.48, 0.66, M_DARK, C_MOVE, axis='Y', verts=24)
    nose = cyl(f"RotorNose_{idx}", (x, TURB_Y - 1.52, TURB_Z), 0.34, 0.24, M_BLUE, C_MOVE, axis='Y', verts=20)
    bpy.ops.mesh.primitive_cone_add(vertices=20, radius1=0.34, radius2=0.08, depth=0.32,
                                    location=(x, TURB_Y - 1.71, TURB_Z))
    nose_tip = _finish(bpy.context.object, f"RotorNoseTip_{idx}", M_BLUE, C_MOVE,
                       rotation=(-math.pi / 2.0, 0.0, 0.0))

    blade_objs = []
    for b in range(9):
        r0, r1 = 0.38, 1.44
        w0, w1 = 0.24, 0.46
        thick = 0.065
        pitch = math.radians(26.0)
        base = [(-w0 * 0.5, 0.0), (w0 * 0.5, 0.0), (w1 * 0.5, 1.0), (-w1 * 0.5, 1.0)]
        verts = []
        for side in (-0.5, 0.5):
            for cw, t in base:
                y_local = side * thick
                z_local = cw * math.cos(pitch)
                y_local += cw * math.sin(pitch)
                r = r0 + (r1 - r0) * t
                verts.append(Vector((r, y_local, z_local)))
        faces = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
        mesh = bpy.data.meshes.new(f"BladeMesh_{idx}_{b}")
        mesh.from_pydata([tuple(v) for v in verts], [], faces)
        mesh.update()
        blade = bpy.data.objects.new(f"Blade_{idx}_{b}", mesh)
        C_MOVE.objects.link(blade)
        blade.location = (x, TURB_Y - 1.15, TURB_Z)
        blade.rotation_euler = (0.0, 2.0 * math.pi * b / 9.0, 0.0)
        _select_only(blade)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
        blade.data.materials.append(M_BLUE)
        blade_objs.append(blade)

    tip_ring = torus(f"RotorRing_{idx}", (x, TURB_Y - 1.15, TURB_Z), 1.45, 0.06, M_DARK, C_MOVE, axis='Y')
    rotor = join([hub, nose, nose_tip, tip_ring] + blade_objs, f"{TAG}_Rotor_0{idx + 1}", C_MOVE)
    shade_flat(rotor)
    set_origin(rotor, (x, TURB_Y - 1.15, TURB_Z))
    rotors.append(rotor)

# Central rear mast with warning lamp
S(bar("Mast", (0, D / 2 - 0.7, 9.5), (0, D / 2 - 0.7, 16.8), 0.10, M_DARK, C_TURBINE))
S(bar("MastArm", (0, D / 2 - 0.7, 16.5), (0, D / 2 - 2.2, 16.5), 0.06, M_DARK, C_TURBINE))
S(cyl("MastLamp", (0, D / 2 - 0.7, 17.0), 0.14, 0.18, M_LIGHT, C_TURBINE, axis='Z'))
S(bar("MastGuyL", (-2.4, D / 2 - 0.7, 15.5), (0, D / 2 - 0.7, 16.6), 0.025, M_DARK, C_TURBINE))
S(bar("MastGuyR", (2.4, D / 2 - 0.7, 15.5), (0, D / 2 - 0.7, 16.6), 0.025, M_DARK, C_TURBINE))

# Small roof vents / antennae on the deck
for i, (x, y) in enumerate(((-2.6, -3.3), (2.6, -3.3), (-2.6, 3.3), (2.6, 3.3))):
    S(box(f"DeckVent_{i}", (x, y, 10.0), (0.9, 0.9, 0.8), M_BLUE, C_DECK))
    S(cyl(f"DeckVentCap_{i}", (x, y, 10.45), 0.45, 0.12, M_DARK, C_DECK, axis='Z'))

# =====================================================================
# 60 MOVING — four hinged dampers, origin at their hinge
# =====================================================================
dampers = []


def damper(name, center, width, height, hinge, hinge_axis, sign):
    x, y, z = center
    parts = []
    half_w = width * 0.5
    half_h = height * 0.5

    if hinge_axis == 'X':
        # Outer frame keeps the louver bank open so the intake grille reads through it
        parts.append(box(name + "_FrameT", (x, y, z + half_h), (width, 0.22, 0.20), M_GREEN, C_MOVE))
        parts.append(box(name + "_FrameB", (x, y, z - half_h), (width, 0.22, 0.20), M_GREEN, C_MOVE))
        parts.append(box(name + "_FrameL", (x - half_w, y, z), (0.20, 0.22, height), M_GREEN, C_MOVE))
        parts.append(box(name + "_FrameR", (x + half_w, y, z), (0.20, 0.22, height), M_GREEN, C_MOVE))
        # Four pitched louver blades
        for k in range(4):
            zz = z - height * 0.34 + k * height * 0.225
            parts.append(box(f"{name}_Louver{k}", (x, y - 0.03 * sign, zz),
                             (width * 0.93, 0.10, 0.15), M_BLUE, C_MOVE,
                             rotation=(0.42 * sign, 0.0, 0.0)))
        # Diagonal brace
        parts.append(box(name + "_Brace", (x, y - 0.14 * sign, z), (0.10, 0.06, height * 1.1),
                         M_DARK, C_MOVE, rotation=(0.0, 0.0, 0.32)))
        parts.append(grille(name + "_Mesh", (x, y + 0.02 * sign, z), width * 0.86, height * 0.66,
                            M_DARK, C_MOVE, normal='Y', bar_size=0.028, spacing=0.18, depth=0.04))
        parts.append(box(name + "_Hinge", (x, hinge[1], hinge[2]), (width * 0.98, 0.12, 0.12),
                         M_BRASS, C_MOVE))
        parts.append(box(name + "_Edge", (x, y - 0.11 * sign, z - height * 0.5), (width * 0.98, 0.05, 0.10),
                         M_SAFETY, C_MOVE))
    else:
        parts.append(box(name + "_FrameT", (x, y, z + half_h), (0.22, width, 0.20), M_GREEN, C_MOVE))
        parts.append(box(name + "_FrameB", (x, y, z - half_h), (0.22, width, 0.20), M_GREEN, C_MOVE))
        parts.append(box(name + "_FrameL", (x, y - half_w, z), (0.22, 0.20, height), M_GREEN, C_MOVE))
        parts.append(box(name + "_FrameR", (x, y + half_w, z), (0.22, 0.20, height), M_GREEN, C_MOVE))
        for k in range(4):
            zz = z - height * 0.34 + k * height * 0.225
            parts.append(box(f"{name}_Louver{k}", (x - 0.03 * sign, y, zz),
                             (0.10, width * 0.93, 0.15), M_BLUE, C_MOVE,
                             rotation=(0.0, 0.42 * sign, 0.0)))
        parts.append(box(name + "_Brace", (x - 0.14 * sign, y, z), (0.06, 0.10, height * 1.1),
                         M_DARK, C_MOVE, rotation=(0.32, 0.0, 0.0)))
        parts.append(grille(name + "_Mesh", (x + 0.02 * sign, y, z), width * 0.86, height * 0.66,
                            M_DARK, C_MOVE, normal='X', bar_size=0.028, spacing=0.18, depth=0.04))
        parts.append(box(name + "_Hinge", (hinge[0], y, hinge[2]), (0.12, width * 0.98, 0.12),
                         M_BRASS, C_MOVE))
        parts.append(box(name + "_Edge", (x - 0.11 * sign, y, z - height * 0.5), (0.05, width * 0.98, 0.10),
                         M_SAFETY, C_MOVE))
    obj = join(parts, name, C_MOVE)
    shade_flat(obj)
    set_origin(obj, hinge)
    dampers.append((obj, hinge_axis, sign))
    return obj


# Front dampers (hinge along X, at the top edge, panel hangs down)
for i, x in enumerate((-3.55, 3.55)):
    damper(f"{TAG}_Damper_Front_{'L' if i == 0 else 'R'}",
           (x, -D / 2 - 0.55, 2.30), 5.4, 2.7,
           (x, -D / 2 - 0.55, 3.62), 'X', -1)

# Side dampers (hinge along Y, panel hangs down)
for i, sx in enumerate((-1, 1)):
    x = sx * (W / 2 + 0.55)
    damper(f"{TAG}_Damper_Side_{'L' if i == 0 else 'R'}",
           (x, 0.0, 2.30), 5.0, 2.7,
           (x, 0.0, 3.62), 'Y', sx)

# =====================================================================
# Finalize: join static body, unwrap UVs, export
# =====================================================================
body = join(static_parts, f"{TAG}_Body", C_MARK)
shade_flat(body)

for obj in [body] + rotors + [d[0] for d in dampers]:
    _select_only(obj)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.015)
    bpy.ops.object.mode_set(mode='OBJECT')

for obj in bpy.data.objects:
    if obj.type == 'MESH':
        obj.data.validate()

# Report bounds and meshes
bpy.context.view_layer.update()
mins = Vector((1e9, 1e9, 1e9))
maxs = Vector((-1e9, -1e9, -1e9))
tris = 0
for obj in [body] + rotors + [d[0] for d in dampers]:
    for corner in obj.bound_box:
        w = obj.matrix_world @ Vector(corner)
        mins = Vector((min(mins[i], w[i]) for i in range(3)))
        maxs = Vector((max(maxs[i], w[i]) for i in range(3)))
    obj.data.calc_loop_triangles()
    tris += len(obj.data.loop_triangles)

print("T-AIRP01 bounds min", tuple(round(v, 3) for v in mins), "max", tuple(round(v, 3) for v in maxs))
print("T-AIRP01 size", tuple(round(maxs[i] - mins[i], 3) for i in range(3)), "tris", tris)
print("T-AIRP01 objects:", [o.name for o in [body] + rotors + [d[0] for d in dampers]])
print("T-AIRP01 materials:", sorted(m.name for m in bpy.data.materials))

out_dir = "/work/airpurifier_out"
if not os.path.isdir(out_dir):
    os.makedirs(out_dir)
blend_path = os.path.join(out_dir, "AirPurifier_Mega.blend")
fbx_path = os.path.join(out_dir, "AirPurifier_Mega.fbx")
bpy.ops.wm.save_as_mainfile(filepath=blend_path)

bpy.ops.object.select_all(action='DESELECT')
for obj in [body] + rotors + [d[0] for d in dampers]:
    obj.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.export_scene.fbx(
    filepath=fbx_path,
    use_selection=True,
    object_types={'MESH'},
    apply_scale_options='FBX_SCALE_NONE',
    global_scale=1.0,
    axis_forward='-Z',
    axis_up='Y',
    use_mesh_modifiers=True,
    mesh_smooth_type='FACE',
    bake_anim=False,
    add_leaf_bones=False,
    path_mode='AUTO',
)
print("EXPORTED", blend_path)
print("EXPORTED", fbx_path, os.path.getsize(fbx_path), "bytes")
