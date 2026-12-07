# T-SATD01 — Satellite Dish Mega: communications landmark for Project C.
# Blender 4.x, meters, Z-up, front = -Y. Exports one static body plus separate
# moving objects (yaw base, dish bowl, gear ring, radar drum, six fans) so Unity
# can animate them. Overall height ~246 m (75 floors), main dish diameter 76 m.

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

TAG = "SatDish_Mega"
R_DISH = 38.0
DISH_DEPTH = 10.0
ELEV_DEG = 34.0
PIVOT_Z = 214.0
YAW_Z = 176.0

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

ROOT = bpy.data.collections.new("SATELLITE_DISH")
scene.collection.children.link(ROOT)


def col(name, parent=ROOT):
    c = bpy.data.collections.new(name)
    parent.children.link(c)
    return c


C_FOUND = col("00_FOUNDATION")
C_TOWER = col("10_TOWER")
C_BOILER = col("20_BOILER")
C_MACHINE = col("30_MACHINE")
C_UPPER = col("40_UPPER")
C_TURRET = col("50_TURRET")
C_YOKE = col("60_YOKE")
C_DISH = col("70_DISH")
C_MOVING = col("80_MOVING")
C_DETAIL = col("85_DETAILS")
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
        bsdf.inputs["Emission Strength"].default_value = 5.0
    m.diffuse_color = (*color, 1.0)
    return m


M_OXIDE = make_mat("M_SATD_Steel_Oxide", (0.20, 0.29, 0.26), 0.62, 0.52)
M_PAINT = make_mat("M_SATD_Steel_Painted", (0.19, 0.27, 0.35), 0.68, 0.46)
M_DARK = make_mat("M_SATD_Steel_Dark", (0.075, 0.090, 0.100), 0.82, 0.50)
M_RUST = make_mat("M_SATD_Iron_Rust", (0.30, 0.15, 0.07), 0.28, 0.82)
M_BRASS = make_mat("M_SATD_Brass", (0.64, 0.43, 0.16), 1.0, 0.32)
M_COPPER = make_mat("M_SATD_Copper", (0.55, 0.27, 0.13), 1.0, 0.40)
M_BRONZE_DARK = make_mat("M_SATD_Bronze_Dark", (0.20, 0.13, 0.07), 0.85, 0.48)
M_SAFETY = make_mat("M_SATD_Safety", (0.82, 0.58, 0.06), 0.35, 0.52)
M_GLASS = make_mat("M_SATD_Glass", (0.20, 0.50, 0.48), 0.0, 0.12)
M_LIGHT = make_mat("M_SATD_Light", (0.35, 0.82, 0.95), 0.0, 0.25, (0.30, 0.82, 1.0))
M_BEACON = make_mat("M_SATD_Beacon", (0.95, 0.12, 0.08), 0.0, 0.28, (1.0, 0.08, 0.04))
M_RUBBER = make_mat("M_SATD_Rubber", (0.035, 0.035, 0.040), 0.0, 0.90)
M_CANVAS = make_mat("M_SATD_Canvas", (0.52, 0.46, 0.34), 0.0, 0.94)
M_CREAM = make_mat("M_SATD_Cream", (0.78, 0.74, 0.62), 0.0, 0.90)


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


def cyl(name, loc, radius, depth, material, collection, axis='Z', verts=24, rotation=None):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc)
    obj = bpy.context.object
    rot = rotation
    if rot is None:
        if axis == 'X':
            rot = (0.0, math.pi / 2.0, 0.0)
        elif axis == 'Y':
            rot = (math.pi / 2.0, 0.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def cone(name, loc, r1, r2, depth, material, collection, verts=24, rotation=None):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc)
    return _finish(bpy.context.object, name, material, collection, rotation)


def torus(name, loc, major, minor, material, collection, axis='Z', rotation=None,
          major_seg=48, minor_seg=6):
    bpy.ops.mesh.primitive_torus_add(location=loc, major_radius=major, minor_radius=minor,
                                     major_segments=major_seg, minor_segments=minor_seg)
    obj = bpy.context.object
    rot = rotation
    if rot is None:
        if axis == 'X':
            rot = (0.0, math.pi / 2.0, 0.0)
        elif axis == 'Y':
            rot = (math.pi / 2.0, 0.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def sphere(name, loc, radius, material, collection, segs=16, rings=8):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segs, ring_count=rings, radius=radius, location=loc)
    return _finish(bpy.context.object, name, material, collection)


def bar(name, a, b, radius, material, collection, verts=10):
    a = Vector(a)
    b = Vector(b)
    vec = b - a
    length = vec.length
    if length < 0.0001:
        raise RuntimeError("bar: zero length " + name)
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


def tube_mesh(name, center, radius, thickness, length, material, collection,
              axis='Z', verts=64):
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
        obj.rotation_euler = (0.0, math.pi / 2.0, 0.0)
    elif axis == 'Y':
        obj.rotation_euler = (-math.pi / 2.0, 0.0, 0.0)
    _select_only(obj)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    obj.data.materials.append(material)
    shade_flat(obj)
    return obj


def paraboloid(name, radius, depth, thickness, material, collection, location, rotation,
               rings=8, segs=48):
    mesh = bpy.data.meshes.new(name)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    bm = bmesh.new()
    front = []
    back = []
    cf = bm.verts.new((0.0, 0.0, 0.0))
    cb = bm.verts.new((0.0, 0.0, -thickness))
    for i in range(1, rings + 1):
        r = radius * i / rings
        z = depth * (r / radius) ** 2
        row_f = []
        row_b = []
        for j in range(segs):
            a = 2.0 * math.pi * j / segs
            c, s = math.cos(a), math.sin(a)
            row_f.append(bm.verts.new((c * r, s * r, z)))
            row_b.append(bm.verts.new((c * r, s * r, z - thickness)))
        front.append(row_f)
        back.append(row_b)
    for j in range(segs):
        j2 = (j + 1) % segs
        bm.faces.new((cf, front[0][j], front[0][j2]))
        bm.faces.new((cb, back[0][j2], back[0][j]))
    for i in range(rings - 1):
        for j in range(segs):
            j2 = (j + 1) % segs
            bm.faces.new((front[i][j], front[i + 1][j], front[i + 1][j2], front[i][j2]))
            bm.faces.new((back[i][j2], back[i + 1][j2], back[i + 1][j], back[i][j]))
    for j in range(segs):
        j2 = (j + 1) % segs
        bm.faces.new((front[rings - 1][j], front[rings - 1][j2],
                      back[rings - 1][j2], back[rings - 1][j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj.location = Vector(location)
    obj.rotation_euler = rotation
    _select_only(obj)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    obj.data.materials.append(material)
    shade_flat(obj)
    return obj


def dish_rot():
    return math.radians(-(90.0 - ELEV_DEG))


def dish_point(local):
    v = Matrix.Rotation(dish_rot(), 4, 'X') @ Vector(local)
    return (v.x, v.y, v.z + PIVOT_Z)


def gear_ring(name, z, radius, thickness, teeth, tooth_w, tooth_h, material, collection):
    parts = [tube_mesh(name + "_Ring", (0.0, 0.0, z), radius, thickness, 1.8,
                       material, collection, axis='Z', verts=96)]
    for i in range(teeth):
        a = 2.0 * math.pi * i / teeth
        r = radius + tooth_h * 0.5 - 0.2
        loc = (r * math.cos(a), r * math.sin(a), z)
        parts.append(box(f"{name}_Tooth_{i:03d}", loc, (tooth_w, tooth_h, 1.8),
                         material, collection, rotation=(0.0, 0.0, a)))
    return join(parts, name, collection)


def fan(name, center, radius, material, collection):
    cx, cy, cz = center
    parts = [cyl(name + "_Hub", center, radius * 0.20, 1.4, material, collection,
                 axis='Z', verts=16)]
    for i in range(6):
        a = 2.0 * math.pi * i / 6.0
        bx = cx + math.cos(a) * radius * 0.55
        by = cy + math.sin(a) * radius * 0.55
        parts.append(box(f"{name}_Blade_{i}", (bx, by, cz),
                         (radius * 0.85, radius * 0.22, 0.28),
                         material, collection, rotation=(0.0, 0.0, a)))
    parts.append(torus(name + "_Cage", center, radius * 0.96, 0.18, M_DARK, collection,
                       axis='Z', major_seg=32, minor_seg=5))
    obj = join(parts, name, collection)
    set_origin(obj, center)
    return obj


def catwalk(name, z, r_in, r_out, material, collection, rails=True):
    parts = [tube_mesh(name, (0.0, 0.0, z), r_out, r_out - r_in, 0.42,
                       material, collection, axis='Z', verts=64)]
    if rails:
        rail_r = r_out - 0.55
        for i in range(24):
            a = 2.0 * math.pi * i / 24.0
            x, y = rail_r * math.cos(a), rail_r * math.sin(a)
            parts.append(cyl(f"{name}_Post_{i}", (x, y, z + 0.95), 0.09, 1.7,
                             M_SAFETY, collection, axis='Z', verts=8))
        parts.append(torus(name + "_RailLow", (0.0, 0.0, z + 1.05), rail_r, 0.075,
                           M_SAFETY, collection, axis='Z', major_seg=64, minor_seg=5))
        parts.append(torus(name + "_RailHigh", (0.0, 0.0, z + 1.75), rail_r, 0.075,
                           M_SAFETY, collection, axis='Z', major_seg=64, minor_seg=5))
    return parts


def ladder(name, x, y, z0, z1, material, collection, width=1.2):
    parts = []
    for sx in (-0.5, 0.5):
        parts.append(cyl(f"{name}_Rail_{sx}", (x + sx * width, y, (z0 + z1) * 0.5),
                         0.075, z1 - z0, material, collection, axis='Z', verts=8))
    count = max(2, int((z1 - z0) / 1.25))
    for i in range(count + 1):
        z = z0 + (z1 - z0) * i / count
        parts.append(cyl(f"{name}_Rung_{i}", (x, y, z), 0.055, width,
                         material, collection, axis='X', verts=8))
    return parts


# =====================================================================
# 00 FOUNDATION
# =====================================================================
static_parts = []

static_parts.append(cyl("SatDish_Foundation_Pad", (0.0, 0.0, 3.0), 42.0, 6.0,
                        M_RUST, C_FOUND, axis='Z', verts=8))
static_parts.append(cyl("SatDish_Foundation_Deck", (0.0, 0.0, 6.4), 45.0, 1.2,
                        M_OXIDE, C_FOUND, axis='Z', verts=8))
static_parts.append(torus("SatDish_Foundation_Trim", (0.0, 0.0, 6.9), 44.2, 0.55,
                          M_BRASS, C_FOUND, axis='Z', major_seg=8, minor_seg=6))

for i in range(8):
    a = 2.0 * math.pi * i / 8.0
    x, y = 51.0 * math.cos(a), 51.0 * math.sin(a)
    static_parts.append(box(f"SatDish_Outrigger_{i}", (x, y, 1.8), (24.0, 3.2, 2.6),
                            M_DARK, C_FOUND, rotation=(0.0, 0.0, a)))
    ax, ay = 61.0 * math.cos(a), 61.0 * math.sin(a)
    static_parts.append(box(f"SatDish_Anchor_{i}", (ax, ay, 2.0), (5.5, 5.5, 4.0),
                            M_RUST, C_FOUND, rotation=(0.0, 0.0, a)))
    static_parts.append(cyl(f"SatDish_AnchorBolt_{i}", (ax, ay, 4.8), 0.45, 2.6,
                            M_BRASS, C_FOUND, axis='Z', verts=10))

for i in range(4):
    a = math.pi * 0.25 + math.pi * 0.5 * i
    x, y = 34.0 * math.cos(a), 34.0 * math.sin(a)
    static_parts.append(box(f"SatDish_Transformer_{i}", (x, y, 8.8), (6.0, 4.2, 4.2),
                            M_PAINT, C_FOUND, rotation=(0.0, 0.0, a)))
    static_parts.append(cyl(f"SatDish_TransformerFan_{i}", (x, y, 11.4), 1.4, 0.6,
                            M_DARK, C_FOUND, axis='Z', verts=16))

for i, (x, y) in enumerate(((30.0, 30.0), (-30.0, 30.0), (30.0, -30.0), (-30.0, -30.0))):
    static_parts.append(cyl(f"SatDish_CableDrum_{i}", (x, y, 8.0), 3.2, 4.5,
                            M_CANVAS, C_FOUND, axis='X', verts=20))
    static_parts.append(torus(f"SatDish_CableDrumRim_{i}", (x, y, 8.0), 3.2, 0.22,
                              M_RUBBER, C_FOUND, axis='X', major_seg=24, minor_seg=5))

static_parts.append(box("SatDish_Nameplate", (0.0, -45.8, 7.8), (9.0, 0.5, 2.2),
                        M_BRASS, C_FOUND))

# Auxiliary ground dishes on the outrigger ring.
for i, ang in enumerate((math.radians(35.0), math.radians(145.0))):
    x, y = 55.0 * math.cos(ang), 55.0 * math.sin(ang)
    static_parts.append(cyl(f"SatDish_AuxMast_{i}", (x, y, 9.0), 1.2, 18.0,
                            M_DARK, C_FOUND, axis='Z', verts=16))
    static_parts.append(cyl(f"SatDish_AuxYoke_{i}", (x, y, 18.0), 2.2, 1.4,
                            M_PAINT, C_FOUND, axis='Y', verts=20))
    rot = (math.radians(-(90.0 - 38.0)), 0.0, ang + math.pi * 0.5)
    aux = paraboloid(f"SatDish_AuxDish_{i}", 5.5, 1.9, 0.35, M_OXIDE, C_FOUND,
                     (x, y, 20.0), rot, rings=6, segs=32)
    static_parts.append(aux)
    static_parts.append(torus(f"SatDish_AuxRim_{i}", (x, y, 20.0), 5.5, 0.22,
                              M_BRASS, C_FOUND, rotation=rot, major_seg=32, minor_seg=5))

# =====================================================================
# 10 TOWER / 20 BOILER / 30 MACHINE / 40 UPPER
# =====================================================================
static_parts.append(cyl("SatDish_CentralShaft", (0.0, 0.0, 88.0), 6.4, 176.0,
                        M_DARK, C_TOWER, axis='Z', verts=40))
for z in range(16, 176, 16):
    static_parts.append(torus(f"SatDish_ShaftFlange_{z}", (0.0, 0.0, z), 6.9, 0.35,
                              M_BRASS, C_TOWER, axis='Z', major_seg=40, minor_seg=5))


def tower_lattice(z0, z1, r0, r1, levels, prefix, collection, ring_mat=M_DARK,
                  leg_mat=M_OXIDE, leg_r=1.05, ring_r=0.42):
    parts = []
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0
        parts.append(bar(f"{prefix}_Leg_{i}",
                         (r0 * math.cos(a), r0 * math.sin(a), z0),
                         (r1 * math.cos(a), r1 * math.sin(a), z1),
                         leg_r, leg_mat, collection))
    for k in range(levels + 1):
        t = k / levels
        z = z0 + (z1 - z0) * t
        r = r0 + (r1 - r0) * t
        pts = [(r * math.cos(2.0 * math.pi * i / 8.0),
                r * math.sin(2.0 * math.pi * i / 8.0), z) for i in range(8)]
        for i in range(8):
            parts.append(bar(f"{prefix}_Ring_{k}_{i}", pts[i], pts[(i + 1) % 8],
                             ring_r, ring_mat, collection))
        if k < levels:
            t2 = (k + 1) / levels
            z2 = z0 + (z1 - z0) * t2
            r2 = r0 + (r1 - r0) * t2
            pts2 = [(r2 * math.cos(2.0 * math.pi * i / 8.0),
                     r2 * math.sin(2.0 * math.pi * i / 8.0), z2) for i in range(8)]
            for i in range(8):
                parts.append(bar(f"{prefix}_BraceA_{k}_{i}", pts[i], pts2[(i + 1) % 8],
                                 0.28, ring_mat, collection))
                parts.append(bar(f"{prefix}_BraceB_{k}_{i}", pts[(i + 1) % 8], pts2[i],
                                 0.28, ring_mat, collection))
    return parts


static_parts += tower_lattice(8.0, 55.0, 18.0, 14.0, 6, "SatDish_Lower", C_TOWER)

# Boiler house.
static_parts.append(cyl("SatDish_BoilerShell", (0.0, 0.0, 34.0), 19.0, 34.0,
                        M_PAINT, C_BOILER, axis='Z', verts=48))
for i in range(16):
    a = 2.0 * math.pi * i / 16.0
    static_parts.append(box(f"SatDish_BoilerRib_{i}",
                            (19.2 * math.cos(a), 19.2 * math.sin(a), 34.0),
                            (1.0, 1.4, 34.0), M_DARK, C_BOILER,
                            rotation=(0.0, 0.0, a)))
for z in (20.0, 27.0, 34.0, 41.0, 48.0):
    static_parts.append(torus(f"SatDish_BoilerBand_{int(z)}", (0.0, 0.0, z), 19.25, 0.42,
                              M_BRASS, C_BOILER, axis='Z', major_seg=48, minor_seg=5))

static_parts.append(cyl("SatDish_BoilerDrum_A", (22.0, 0.0, 40.0), 4.2, 16.0,
                        M_RUST, C_BOILER, axis='Y', verts=24))
static_parts.append(cyl("SatDish_BoilerDrum_B", (-22.0, 0.0, 40.0), 4.2, 16.0,
                        M_RUST, C_BOILER, axis='Y', verts=24))
static_parts.append(cyl("SatDish_BoilerDrum_C", (0.0, 22.0, 40.0), 4.2, 16.0,
                        M_RUST, C_BOILER, axis='X', verts=24))
static_parts.append(cyl("SatDish_BoilerDrum_D", (0.0, -22.0, 40.0), 4.2, 16.0,
                        M_RUST, C_BOILER, axis='X', verts=24))
for i, (x, y, z) in enumerate(((22.0, -7.0, 40.0), (22.0, 7.0, 40.0),
                               (-22.0, -7.0, 40.0), (-22.0, 7.0, 40.0),
                               (-7.0, 22.0, 40.0), (7.0, 22.0, 40.0),
                               (-7.0, -22.0, 40.0), (7.0, -22.0, 40.0))):
    static_parts.append(sphere(f"SatDish_DrumCap_{i}", (x, y, z), 4.25, M_BRONZE_DARK,
                               C_BOILER, segs=16, rings=8))

for i in range(3):
    a = 2.0 * math.pi * i / 3.0 + 0.4
    x, y = 12.0 * math.cos(a), 12.0 * math.sin(a)
    static_parts.append(cyl(f"SatDish_Chimney_{i}", (x, y, 63.0), 2.3, 22.0,
                            M_RUST, C_BOILER, axis='Z', verts=24))
    static_parts.append(torus(f"SatDish_ChimneyCap_{i}", (x, y, 74.0), 2.45, 0.45,
                              M_DARK, C_BOILER, axis='Z', major_seg=24, minor_seg=5))
    static_parts.append(cyl(f"SatDish_ChimneyLip_{i}", (x, y, 75.2), 2.9, 0.6,
                            M_BRASS, C_BOILER, axis='Z', verts=24))

for i in range(4):
    a = math.pi * 0.25 + math.pi * 0.5 * i
    x, y = 25.0 * math.cos(a), 25.0 * math.sin(a)
    static_parts.append(cyl(f"SatDish_PressureTank_{i}", (x, y, 12.5), 4.2, 12.5,
                            M_CANVAS, C_BOILER, axis='Z', verts=24))
    static_parts.append(sphere(f"SatDish_PressureTankCap_{i}", (x, y, 18.75), 4.25,
                               M_RUST, C_BOILER, segs=16, rings=8))
    static_parts.append(torus(f"SatDish_PressureTankBand_{i}", (x, y, 14.0), 4.3, 0.28,
                              M_BRASS, C_BOILER, axis='Z', major_seg=24, minor_seg=5))

for z in (28.0, 34.0, 40.0):
    static_parts.append(cyl(f"SatDish_Gauge_{int(z)}", (0.0, -19.4, z), 1.25, 0.55,
                            M_CREAM, C_BOILER, axis='Y', verts=20))
    static_parts.append(torus(f"SatDish_GaugeRim_{int(z)}", (0.0, -19.7, z), 1.3, 0.12,
                              M_BRASS, C_BOILER, axis='Y', major_seg=20, minor_seg=5))

for i in range(6):
    a = 2.0 * math.pi * i / 6.0 + 0.3
    x, y = 13.0 * math.cos(a), 13.0 * math.sin(a)
    mat = M_COPPER if i % 2 == 0 else M_BRASS
    static_parts.append(cyl(f"SatDish_MainPipe_{i}", (x, y, 64.0), 0.72, 112.0,
                            mat, C_TOWER, axis='Z', verts=16))
    for z in range(16, 120, 12):
        static_parts.append(torus(f"SatDish_MainPipeFlange_{i}_{z}", (x, y, z), 0.95, 0.18,
                                  M_DARK, C_TOWER, axis='Z', major_seg=16, minor_seg=4))

static_parts.append(box("SatDish_CoalHopper", (0.0, -22.0, 26.0), (11.0, 7.0, 10.0),
                        M_RUST, C_BOILER, rotation=(0.20, 0.0, 0.0)))
static_parts.append(cyl("SatDish_CoalChute", (0.0, -24.0, 33.0), 1.6, 8.0,
                        M_DARK, C_BOILER, axis='Y', verts=16))

# Machine hall.
static_parts.append(cyl("SatDish_MachineHall", (0.0, 0.0, 89.0), 21.0, 62.0,
                        M_OXIDE, C_MACHINE, axis='Z', verts=48))
for i in range(20):
    a = 2.0 * math.pi * i / 20.0
    static_parts.append(box(f"SatDish_MachineRib_{i}",
                            (21.2 * math.cos(a), 21.2 * math.sin(a), 89.0),
                            (1.1, 1.5, 62.0), M_DARK, C_MACHINE,
                            rotation=(0.0, 0.0, a)))
for z in (60.0, 70.0, 80.0, 90.0, 100.0, 110.0, 119.0):
    static_parts.append(torus(f"SatDish_MachineBand_{int(z)}", (0.0, 0.0, z), 21.3, 0.46,
                              M_BRASS, C_MACHINE, axis='Z', major_seg=48, minor_seg=5))

for level in (70.0, 82.0, 94.0, 106.0):
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0 + math.pi / 8.0
        x, y = 21.35 * math.cos(a), 21.35 * math.sin(a)
        static_parts.append(cyl(f"SatDish_Porthole_{int(level)}_{i}", (x, y, level),
                                2.0, 0.55, M_GLASS, C_MACHINE,
                                rotation=(0.0, math.pi / 2.0, a), verts=20))
        static_parts.append(torus(f"SatDish_PortholeRim_{int(level)}_{i}", (x, y, level),
                                  2.05, 0.16, M_BRASS, C_MACHINE,
                                  rotation=(0.0, math.pi / 2.0, a),
                                  major_seg=20, minor_seg=5))

static_parts.append(torus("SatDish_MachineGear", (0.0, -22.2, 92.0), 9.0, 1.1,
                          M_BRASS, C_MACHINE, axis='Y', major_seg=48, minor_seg=6))
for i in range(18):
    a = 2.0 * math.pi * i / 18.0
    static_parts.append(box(f"SatDish_MachineGearTooth_{i}",
                            (9.6 * math.cos(a), -22.2, 92.0 + 9.6 * math.sin(a)),
                            (1.5, 2.2, 2.0), M_BRASS, C_MACHINE,
                            rotation=(0.0, a, 0.0)))
static_parts.append(cyl("SatDish_MachineGearHub", (0.0, -22.2, 92.0), 3.4, 4.0,
                        M_DARK, C_MACHINE, axis='Y', verts=24))

for i in range(6):
    a = 2.0 * math.pi * i / 6.0 + 0.5
    x, y = 21.35 * math.cos(a), 21.35 * math.sin(a)
    static_parts.append(box(f"SatDish_Radiator_{i}", (x, y, 104.0), (0.8, 6.0, 4.0),
                            M_DARK, C_MACHINE, rotation=(0.0, 0.0, a)))
    for k in range(5):
        static_parts.append(box(f"SatDish_RadiatorFin_{i}_{k}",
                                (x + 0.55 * math.cos(a), y + 0.55 * math.sin(a), 104.0 + (k - 2) * 0.65),
                                (0.25, 5.4, 0.18), M_BRASS, C_MACHINE,
                                rotation=(0.0, 0.0, a)))

static_parts += catwalk("SatDish_Catwalk_58", 58.0, 20.8, 26.5, M_DARK, C_MACHINE)
static_parts += catwalk("SatDish_Catwalk_88", 88.0, 20.8, 26.5, M_DARK, C_MACHINE, rails=False)
static_parts += catwalk("SatDish_Catwalk_112", 112.0, 20.8, 26.5, M_DARK, C_MACHINE)
static_parts.append(cyl("SatDish_RoofDeck", (0.0, 0.0, 121.0), 23.0, 1.6,
                        M_DARK, C_MACHINE, axis='Z', verts=48))
static_parts += ladder("SatDish_Ladder_L", -24.0, 0.0, 56.0, 120.0, M_SAFETY, C_MACHINE)
static_parts += ladder("SatDish_Ladder_R", 24.0, 0.0, 56.0, 120.0, M_SAFETY, C_MACHINE)

# Upper tower.
static_parts += tower_lattice(120.0, YAW_Z, 13.0, 10.0, 7, "SatDish_Upper", C_UPPER)
static_parts += ladder("SatDish_Ladder_Upper_L", -9.0, 0.0, 120.0, 170.0, M_SAFETY, C_UPPER)
static_parts += ladder("SatDish_Ladder_Upper_R", 9.0, 0.0, 120.0, 170.0, M_SAFETY, C_UPPER)

for i, (x, y, z, ang) in enumerate(((13.0, 0.0, 138.0, math.pi * 0.5),
                                     (-13.0, 0.0, 152.0, -math.pi * 0.5),
                                     (0.0, -13.0, 166.0, math.pi))):
    static_parts.append(cyl(f"SatDish_AuxTowerYoke_{i}", (x, y, z - 3.0), 1.8, 1.2,
                            M_PAINT, C_UPPER, axis='Y', verts=16))
    rot = (math.radians(-(90.0 - 42.0)), 0.0, ang)
    static_parts.append(paraboloid(f"SatDish_AuxTowerDish_{i}", 4.2, 1.4, 0.30,
                                   M_OXIDE, C_UPPER, (x, y, z), rot, rings=5, segs=28))
    static_parts.append(torus(f"SatDish_AuxTowerRim_{i}", (x, y, z), 4.2, 0.18,
                              M_BRASS, C_UPPER, rotation=rot, major_seg=28, minor_seg=5))

for i in range(6):
    a = 2.0 * math.pi * i / 6.0 + 0.2
    x, y = 10.5 * math.cos(a), 10.5 * math.sin(a)
    static_parts.append(cyl(f"SatDish_SpotlightHousing_{i}", (x, y, 158.0), 1.0, 2.2,
                            M_DARK, C_UPPER, rotation=(0.0, math.pi / 2.0, a), verts=16))
    static_parts.append(cone(f"SatDish_Spotlight_{i}",
                             (x + 1.4 * math.cos(a), y + 1.4 * math.sin(a), 158.0),
                             0.8, 1.25, 1.0, M_LIGHT, C_UPPER, verts=16,
                             rotation=(0.0, math.pi / 2.0, a)))

for i in range(4):
    a = 2.0 * math.pi * i / 4.0 + 0.3
    x, y = 8.0 * math.cos(a), 8.0 * math.sin(a)
    static_parts.append(cyl(f"SatDish_AntennaMast_{i}", (x, y, 180.0), 0.26, 16.0,
                            M_BRASS, C_UPPER, axis='Z', verts=10))
    for k in range(3):
        static_parts.append(cyl(f"SatDish_AntennaCross_{i}_{k}", (x, y, 174.0 + k * 3.0),
                                0.10, 2.6, M_BRASS, C_UPPER, axis='X', verts=8))

for i in range(4):
    a = 2.0 * math.pi * i / 4.0 + 0.4
    x, y = 10.8 * math.cos(a), 10.8 * math.sin(a)
    static_parts.append(cyl(f"SatDish_CableRun_{i}", (x, y, 88.0), 0.16, 176.0,
                            M_RUBBER, C_TOWER, axis='Z', verts=8))

# =====================================================================
# 50 TURRET (fixed) and 60 YAW BASE
# =====================================================================
static_parts.append(cyl("SatDish_TurretHousing", (0.0, 0.0, 172.0), 28.0, 8.0,
                        M_PAINT, C_TURRET, axis='Z', verts=48))
for i in range(16):
    a = 2.0 * math.pi * i / 16.0
    static_parts.append(box(f"SatDish_TurretGusset_{i}",
                            (28.0 * math.cos(a), 28.0 * math.sin(a), 172.0),
                            (1.2, 2.6, 8.0), M_DARK, C_TURRET, rotation=(0.0, 0.0, a)))
static_parts += catwalk("SatDish_TurretCatwalk", 168.0, 28.5, 33.0, M_DARK, C_TURRET)

for i in range(4):
    a = 2.0 * math.pi * i / 4.0 + 0.2
    x, y = 30.5 * math.cos(a), 30.5 * math.sin(a)
    static_parts.append(box(f"SatDish_DriveMotor_{i}", (x, y, 178.5), (4.2, 3.4, 5.0),
                            M_DARK, C_TURRET, rotation=(0.0, 0.0, a)))
    static_parts.append(cyl(f"SatDish_DriveGear_{i}", (x, y, 176.8), 1.8, 1.6,
                            M_BRASS, C_TURRET, axis='Z', verts=20))
    static_parts.append(sphere(f"SatDish_Beacon_{i}", (x * 1.05, y * 1.05, 181.5), 0.35,
                               M_BEACON, C_TURRET, segs=12, rings=6))

yaw_parts = []
yaw_parts.append(cyl("SatDish_YawTable", (0.0, 0.0, 177.2), 30.0, 2.2,
                     M_PAINT, C_YOKE, axis='Z', verts=64))
yaw_parts.append(cyl("SatDish_YawHub", (0.0, 0.0, 178.7), 26.0, 1.2,
                     M_DARK, C_YOKE, axis='Z', verts=48))
for i in range(12):
    a = 2.0 * math.pi * i / 12.0
    yaw_parts.append(box(f"SatDish_YawGusset_{i}",
                         (29.0 * math.cos(a), 29.0 * math.sin(a), 176.7),
                         (1.6, 3.2, 2.0), M_DARK, C_YOKE, rotation=(0.0, 0.0, a)))

# Two gantry rings outside the dish radius carry the elevation trunnions.
# Ring radius 42 > dish max extent 39.3, so the bowl tilts inside without clipping.
for side in (-1.0, 1.0):
    sx = side * 42.0
    yaw_parts.append(bar(f"SatDish_YokeOutrigger_{side}",
                         (side * 28.0, 0.0, 177.5), (sx, 0.0, 177.5),
                         1.6, M_OXIDE, C_YOKE))
    for sy in (-14.0, 14.0):
        yaw_parts.append(bar(f"SatDish_YokeLeg_{side}_{sy}",
                             (sx, sy, 177.5), (sx, 0.0, 201.0),
                             1.8, M_OXIDE, C_YOKE))
    yaw_parts.append(bar(f"SatDish_YokeColumn_{side}",
                         (sx, 0.0, 177.5), (sx, 0.0, PIVOT_Z),
                         2.1, M_OXIDE, C_YOKE))
    yaw_parts.append(bar(f"SatDish_YokeBraceA_{side}",
                         (sx, -14.0, 188.0), (sx, 14.0, 188.0), 0.8, M_DARK, C_YOKE))
    yaw_parts.append(bar(f"SatDish_YokeBraceB_{side}",
                         (sx, -10.0, 198.0), (sx, 10.0, 198.0), 0.8, M_DARK, C_YOKE))
    yaw_parts.append(torus(f"SatDish_GantryRing_{side}", (sx, 0.0, PIVOT_Z),
                           42.0, 2.0, M_PAINT, C_YOKE, axis='X',
                           major_seg=64, minor_seg=8))
    for k in range(4):
        a = math.pi * 0.25 + math.pi * 0.5 * k
        yaw_parts.append(bar(f"SatDish_GantrySpoke_{side}_{k}",
                             (sx, 42.0 * math.sin(a), PIVOT_Z + 42.0 * math.cos(a)),
                             (sx, 0.0, PIVOT_Z), 0.7, M_DARK, C_YOKE))
    yaw_parts.append(cyl(f"SatDish_TrunnionHousing_{side}", (sx, 0.0, PIVOT_Z),
                         5.0, 10.0, M_PAINT, C_YOKE, axis='X', verts=28))
    yaw_parts.append(cyl(f"SatDish_TrunnionPin_{side}", (sx - side * 4.0, 0.0, PIVOT_Z),
                         2.2, 12.0, M_BRASS, C_YOKE, axis='X', verts=20))

yaw_parts.append(cyl("SatDish_YawCableDrum", (0.0, -25.0, 180.0), 4.0, 5.0,
                     M_CANVAS, C_YOKE, axis='X', verts=24))
yaw_parts.append(torus("SatDish_YawCableDrumRim", (0.0, -25.0, 180.0), 4.0, 0.22,
                       M_RUBBER, C_YOKE, axis='X', major_seg=24, minor_seg=5))
yaw_parts += catwalk("SatDish_YawCatwalk", 179.2, 27.0, 29.2, M_DARK, C_YOKE, rails=False)
for i in range(20):
    a = 2.0 * math.pi * i / 20.0
    yaw_parts.append(cyl(f"SatDish_YawRailPost_{i}",
                         (28.4 * math.cos(a), 28.4 * math.sin(a), 180.2), 0.08, 1.7,
                         M_SAFETY, C_YOKE, axis='Z', verts=8))
yaw_parts.append(torus("SatDish_YawRail", (0.0, 0.0, 181.1), 28.4, 0.075,
                       M_SAFETY, C_YOKE, axis='Z', major_seg=64, minor_seg=5))

# =====================================================================
# 70 DISH BOWL
# =====================================================================
bowl_parts = []
bowl_parts.append(paraboloid("SatDish_DishShell", R_DISH, DISH_DEPTH, 0.85,
                             M_OXIDE, C_DISH, (0.0, 0.0, PIVOT_Z), (dish_rot(), 0.0, 0.0),
                             rings=9, segs=64))
bowl_parts.append(torus("SatDish_DishRim", dish_point((0.0, 0.0, DISH_DEPTH)),
                        R_DISH, 1.05, M_BRASS, C_DISH, rotation=(dish_rot(), 0.0, 0.0),
                        major_seg=64, minor_seg=8))

for i in range(24):
    a = 2.0 * math.pi * i / 24.0
    for k in range(9):
        r0 = R_DISH * k / 9.0
        r1 = R_DISH * (k + 1) / 9.0
        z0 = DISH_DEPTH * (r0 / R_DISH) ** 2 + 0.55
        z1 = DISH_DEPTH * (r1 / R_DISH) ** 2 + 0.55
        p0 = dish_point((r0 * math.cos(a), r0 * math.sin(a), z0))
        p1 = dish_point((r1 * math.cos(a), r1 * math.sin(a), z1))
        bowl_parts.append(bar(f"SatDish_DishRib_{i}_{k}", p0, p1, 0.36,
                              M_BRASS if i % 4 == 0 else M_DARK, C_DISH, verts=8))

for i, r in enumerate((6.0, 12.0, 18.0, 24.0, 30.0, 36.0)):
    z = DISH_DEPTH * (r / R_DISH) ** 2 + 0.58
    bowl_parts.append(torus(f"SatDish_DishRing_{i}", dish_point((0.0, 0.0, z)),
                            r, 0.28, M_DARK, C_DISH, rotation=(dish_rot(), 0.0, 0.0),
                            major_seg=64, minor_seg=5))

for i in range(16):
    a = 2.0 * math.pi * i / 16.0
    p0 = dish_point((0.0, 0.0, -5.0))
    p1 = dish_point((R_DISH * 0.96 * math.cos(a), R_DISH * 0.96 * math.sin(a),
                     DISH_DEPTH - 1.2))
    bowl_parts.append(bar(f"SatDish_BackRib_{i}", p0, p1, 0.55, M_RUST, C_DISH, verts=8))

# Rear trunnion ring at the elevation-pivot plane: the gantry pins land here.
bowl_parts.append(torus("SatDish_TrunnionRing", dish_point((0.0, 0.0, 0.0)),
                        32.0, 0.85, M_DARK, C_DISH,
                        rotation=(dish_rot(), 0.0, 0.0), major_seg=64, minor_seg=6))
for i in range(8):
    a = 2.0 * math.pi * i / 8.0
    bowl_parts.append(bar(f"SatDish_TrunnionSpoke_{i}",
                          dish_point((0.0, 0.0, -5.0)),
                          dish_point((32.0 * math.cos(a), 32.0 * math.sin(a), 0.0)),
                          0.42, M_DARK, C_DISH, verts=8))

for i, r in enumerate((12.0, 24.0, 34.0)):
    z = -4.2 - i * 1.1
    bowl_parts.append(torus(f"SatDish_BackRing_{i}", dish_point((0.0, 0.0, z)),
                            r, 0.32, M_RUST, C_DISH, rotation=(dish_rot(), 0.0, 0.0),
                            major_seg=48, minor_seg=5))

bowl_parts.append(cyl("SatDish_DishHub", dish_point((0.0, 0.0, -5.0)), 8.0, 9.0,
                      M_PAINT, C_DISH, rotation=(dish_rot(), 0.0, 0.0), verts=40))
bowl_parts.append(box("SatDish_CounterweightMain", dish_point((0.0, -2.0, -12.0)),
                      (23.0, 11.0, 10.0), M_RUST, C_DISH,
                      rotation=(dish_rot(), 0.0, 0.0)))
for side in (-1.0, 1.0):
    bowl_parts.append(box(f"SatDish_CounterweightSide_{side}",
                          dish_point((side * 14.5, -1.0, -9.0)),
                          (10.0, 8.0, 8.0), M_DARK, C_DISH,
                          rotation=(dish_rot(), 0.0, 0.0)))

focus = R_DISH * R_DISH / (4.0 * DISH_DEPTH)
for i, a in enumerate((math.pi * 0.5, math.pi * 7.0 / 6.0, math.pi * 11.0 / 6.0)):
    p0 = dish_point((R_DISH * 0.94 * math.cos(a), R_DISH * 0.94 * math.sin(a),
                     DISH_DEPTH - 0.5))
    p1 = dish_point((0.0, 0.0, focus - 3.0))
    bowl_parts.append(bar(f"SatDish_FeedStrut_{i}", p0, p1, 0.42, M_BRASS, C_DISH, verts=10))

bowl_parts.append(cyl("SatDish_FeedHorn", dish_point((0.0, 0.0, focus)), 2.4, 6.0,
                      M_BRASS, C_DISH, rotation=(dish_rot(), 0.0, 0.0), verts=28))
bowl_parts.append(cyl("SatDish_FeedThroat", dish_point((0.0, 0.0, focus - 4.0)), 1.2, 3.0,
                      M_COPPER, C_DISH, rotation=(dish_rot(), 0.0, 0.0), verts=20))
bowl_parts.append(torus("SatDish_FeedRing", dish_point((0.0, 0.0, focus - 3.0)), 2.8, 0.22,
                        M_DARK, C_DISH, rotation=(dish_rot(), 0.0, 0.0),
                        major_seg=28, minor_seg=5))
bowl_parts.append(cyl("SatDish_SubReflector", dish_point((0.0, 0.0, focus + 3.2)), 1.9, 0.5,
                      M_CREAM, C_DISH, rotation=(dish_rot(), 0.0, 0.0), verts=24))
for i in range(4):
    a = math.pi * 0.25 + math.pi * 0.5 * i
    bowl_parts.append(bar(f"SatDish_SubReflectorRod_{i}",
                          dish_point((1.9 * math.cos(a), 1.9 * math.sin(a), focus + 3.2)),
                          dish_point((1.9 * math.cos(a), 1.9 * math.sin(a), focus + 1.2)),
                          0.08, M_BRASS, C_DISH, verts=6))

for i in range(3):
    a = 2.0 * math.pi * i / 3.0
    bowl_parts.append(sphere(f"SatDish_DishBeacon_{i}",
                             dish_point((R_DISH * 0.99 * math.cos(a),
                                         R_DISH * 0.99 * math.sin(a), DISH_DEPTH + 1.1)),
                             0.45, M_BEACON, C_DISH, segs=12, rings=6))

for i in range(2):
    a = math.pi * 0.35 + math.pi * i
    bowl_parts.append(bar(f"SatDish_FeedCable_{i}",
                          dish_point((0.9 * math.cos(a), 0.9 * math.sin(a), -2.0)),
                          dish_point((0.9 * math.cos(a), 0.9 * math.sin(a), focus - 2.5)),
                          0.10, M_RUBBER, C_DISH, verts=6))

# Invisible-by-size marker on the dish boresight. Kept as a separate mesh so
# Unity can read its transform and resolve the FBX elevation sign.
aim_marker = box("SatDish_Mega_AimMarker", dish_point((0.0, 0.0, focus + 4.0)),
                 (0.45, 0.45, 0.45), M_DARK, C_MARK)

# =====================================================================
# 80 MOVING: gear ring, radar drum, six roof fans
# =====================================================================
gear = gear_ring("SatDish_GearRing", 174.4, 33.0, 2.4, 96, 1.9, 2.2,
                 M_BRASS, C_MOVING)
set_origin(gear, (0.0, 0.0, 174.4))

radar_parts = []
radar_parts.append(cyl("SatDish_RadarMast", (24.0, -16.0, 182.5), 0.75, 9.0,
                       M_DARK, C_MOVING, axis='Z', verts=16))
radar_parts.append(cyl("SatDish_RadarBase", (24.0, -16.0, 187.0), 2.0, 1.2,
                       M_PAINT, C_MOVING, axis='Z', verts=20))
radar_parts.append(cyl("SatDish_RadarDrum", (24.0, -16.0, 189.0), 2.8, 4.0,
                       M_OXIDE, C_MOVING, axis='Z', verts=24))
for i in range(4):
    a = 2.0 * math.pi * i / 4.0
    radar_parts.append(bar(f"SatDish_RadarDipole_{i}",
                           (24.0, -16.0, 189.6),
                           (24.0 + 4.5 * math.cos(a), -16.0 + 4.5 * math.sin(a), 189.6),
                           0.12, M_BRASS, C_MOVING, verts=6))
radar_parts.append(sphere("SatDish_RadarCap", (24.0, -16.0, 191.2), 1.0,
                          M_BRASS, C_MOVING, segs=16, rings=8))
radar = join(radar_parts, "SatDish_Mega_RadarDrum", C_MOVING)
set_origin(radar, (24.0, -16.0, 189.0))

fans = []
fan_centers = ((14.0, 10.0, 122.5), (-14.0, 10.0, 122.5),
               (14.0, -10.0, 122.5), (-14.0, -10.0, 122.5),
               (0.0, 18.0, 122.5), (0.0, -18.0, 122.5))
for i, center in enumerate(fan_centers):
    fans.append(fan(f"SatDish_Mega_Fan_{i + 1:02d}", center, 4.6, M_DARK, C_MOVING))
    static_parts.append(torus(f"SatDish_FanHousing_{i + 1:02d}", center, 4.9, 0.35,
                              M_BRASS, C_MACHINE, axis='Z', major_seg=32, minor_seg=5))

# =====================================================================
# FINALIZE: join static body, moving parts, UVs, export
# =====================================================================
body = join(static_parts, "SatDish_Mega_Body", C_MARK)
yaw_base = join(yaw_parts, "SatDish_Mega_YawBase", C_YOKE)
bowl = join(bowl_parts, "SatDish_Mega_Bowl", C_DISH)

for obj in [body, yaw_base, bowl, gear, radar] + fans:
    shade_flat(obj)
    _select_only(obj)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.015)
    bpy.ops.object.mode_set(mode='OBJECT')

for obj in bpy.data.objects:
    if obj.type == 'MESH':
        obj.data.validate()

bpy.context.view_layer.update()
all_objects = [body, yaw_base, bowl, gear, radar, aim_marker] + fans
mins = Vector((1e9, 1e9, 1e9))
maxs = Vector((-1e9, -1e9, -1e9))
tris = 0
for obj in all_objects:
    for corner in obj.bound_box:
        w = obj.matrix_world @ Vector(corner)
        mins = Vector((min(mins[i], w[i]) for i in range(3)))
        maxs = Vector((max(maxs[i], w[i]) for i in range(3)))
    obj.data.calc_loop_triangles()
    tris += len(obj.data.loop_triangles)

print("T-SATD01 bounds min", tuple(round(v, 3) for v in mins),
      "max", tuple(round(v, 3) for v in maxs))
print("T-SATD01 size", tuple(round(maxs[i] - mins[i], 3) for i in range(3)), "tris", tris)
print("T-SATD01 objects:", [o.name for o in all_objects])
print("T-SATD01 pivots:", {o.name: tuple(round(v, 2) for v in o.location) for o in all_objects})
print("T-SATD01 materials:", sorted(m.name for m in bpy.data.materials))

out_dir = "/work/satdish_out"
if not os.path.isdir(out_dir):
    os.makedirs(out_dir)
blend_path = os.path.join(out_dir, "SatDish_Mega.blend")
fbx_path = os.path.join(out_dir, "SatDish_Mega.fbx")
bpy.ops.wm.save_as_mainfile(filepath=blend_path)

bpy.ops.object.select_all(action='DESELECT')
for obj in all_objects:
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
