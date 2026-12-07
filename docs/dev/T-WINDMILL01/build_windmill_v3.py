# T-WINDMILL01 v3 — hybrid Bavarian mill / modern wind turbine.
# Steampunk + dieselpunk, meters, Z-up, front = -Y.
#
# v3 rebuild: every static detail is sunk into the surface it sits on, the top
# cap is one connected machine house on a yaw deck, and the rotor is sized like
# a real wind turbine (32 m diameter at a 22 m tower).

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

TAG = "WindMill"

TOWER_Z0 = 1.8
TOWER_Z1 = 24.0
R_BOTTOM = 7.0
R_TOP = 4.2
BRICK_TOP = 13.2
PAD_TOP = 0.4
CATWALK_Z = 14.0

HUB = Vector((0.0, -8.2, 26.6))
ROTOR_TIP = 16.0
HUB_RADIUS = 2.15
BEARING_RADIUS = 1.7

CAP_SECTIONS = [
    (-4.9, 3.3, 3.3, 26.05),
    (-3.3, 4.6, 4.2, 26.15),
    (0.0, 5.4, 4.6, 26.25),
    (2.8, 4.8, 4.2, 26.15),
    (4.7, 3.2, 3.3, 26.05),
]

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

ROOT = bpy.data.collections.new("WINDMILL")
scene.collection.children.link(ROOT)


def col(name, parent=ROOT):
    c = bpy.data.collections.new(name)
    parent.children.link(c)
    return c


C_BASE = col("00_BASE")
C_TOWER = col("10_TOWER")
C_TIMBER = col("20_TIMBER")
C_WINDOWS = col("30_WINDOWS")
C_GALLERY = col("40_GALLERY")
C_CROWN = col("50_CROWN")
C_CAP = col("60_CAP")
C_ANNEX = col("70_ANNEX")
C_ELECTRIC = col("80_ELECTRIC")
C_MOVING = col("90_MOVING")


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
        bsdf.inputs["Emission Strength"].default_value = 3.0
    m.diffuse_color = (*color, 1.0)
    return m


# Placeholders; Unity assigns the project's procedural Shader Graph materials
# by these names.
M_PATINA = make_mat("M_WIND_Steel_Patina", (0.33, 0.45, 0.42), 0.65, 0.48)
M_WARM = make_mat("M_WIND_Steel_Warm", (0.46, 0.42, 0.34), 0.60, 0.52)
M_BRICK = make_mat("M_WIND_Brick_Soot", (0.31, 0.21, 0.17), 0.0, 0.84)
M_BRICK_RED = make_mat("M_WIND_Brick_Red", (0.52, 0.29, 0.22), 0.0, 0.82)
M_WOOD = make_mat("M_WIND_Wood_Tar", (0.13, 0.09, 0.06), 0.0, 0.86)
M_WOOD_OCHRE = make_mat("M_WIND_Wood_Ochre", (0.36, 0.25, 0.13), 0.0, 0.80)
M_DARK = make_mat("M_WIND_Steel_Dark", (0.09, 0.11, 0.12), 0.82, 0.50)
M_RUST = make_mat("M_WIND_Iron_Rust", (0.31, 0.16, 0.08), 0.25, 0.82)
M_BRASS = make_mat("M_WIND_Brass", (0.63, 0.43, 0.17), 1.0, 0.34)
M_COPPER = make_mat("M_WIND_Copper", (0.49, 0.25, 0.14), 1.0, 0.40)
M_CONCRETE = make_mat("M_WIND_Concrete", (0.60, 0.59, 0.56), 0.0, 0.78)
M_CERAMIC = make_mat("M_WIND_Ceramic", (0.83, 0.81, 0.75), 0.0, 0.36)
M_SAFETY = make_mat("M_WIND_Safety", (0.82, 0.60, 0.07), 0.35, 0.52)
M_GLASS = make_mat("M_WIND_Glass", (0.23, 0.52, 0.43), 0.0, 0.12)
M_GLASS_AMBER = make_mat("M_WIND_Glass_Amber", (0.72, 0.45, 0.14), 0.0, 0.16)
M_LIGHT = make_mat("M_WIND_Light", (0.20, 0.90, 0.45), 0.0, 0.30, (0.18, 0.95, 0.42))
M_LIGHT_WARM = make_mat("M_WIND_Light_Warm", (0.95, 0.64, 0.24), 0.0, 0.30, (1.0, 0.62, 0.22))
M_RUBBER = make_mat("M_WIND_Rubber", (0.035, 0.035, 0.04), 0.0, 0.90)


def _select_only(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def move_to(obj, collection):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    collection.objects.link(obj)


def _finish(obj, name, material, collection, rotation=None, basis=None):
    obj.name = name
    if rotation is not None:
        obj.rotation_euler = rotation
    if basis is not None:
        obj.rotation_mode = 'QUATERNION'
        obj.rotation_quaternion = basis
    _select_only(obj)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    if material is not None:
        obj.data.materials.append(material)
    move_to(obj, collection)
    return obj


def box(name, loc, size, material, collection, rotation=None, basis=None):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
    obj = bpy.context.object
    obj.scale = size
    return _finish(obj, name, material, collection, rotation, basis)


def box_basis(name, center, x_axis, y_axis, size, material, collection):
    x = Vector(x_axis).normalized()
    y = Vector(y_axis).normalized()
    z = x.cross(y).normalized()
    m = Matrix((x, y, z)).transposed()
    return box(name, center, size, material, collection, basis=m.to_quaternion())


def cyl(name, loc, radius, depth, material, collection, axis='Z', verts=20):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc)
    obj = bpy.context.object
    rot = None
    if axis == 'X':
        rot = (0.0, math.pi / 2.0, 0.0)
    elif axis == 'Y':
        rot = (math.pi / 2.0, 0.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def cone(name, loc, r1, r2, depth, material, collection, axis='Z', verts=20):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc)
    obj = bpy.context.object
    rot = None
    if axis == 'X':
        rot = (0.0, math.pi / 2.0, 0.0)
    elif axis == 'Y':
        rot = (math.pi / 2.0, 0.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def torus(name, loc, major, minor, material, collection, axis='Z', major_seg=28, minor_seg=8):
    bpy.ops.mesh.primitive_torus_add(location=loc, major_radius=major, minor_radius=minor,
                                     major_segments=major_seg, minor_segments=minor_seg)
    obj = bpy.context.object
    rot = None
    if axis == 'Y':
        rot = (math.pi / 2.0, 0.0, 0.0)
    elif axis == 'X':
        rot = (0.0, math.pi / 2.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def sphere(name, loc, radius, material, collection, scale=(1, 1, 1), segments=14, rings=7):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, radius=radius, location=loc)
    obj = bpy.context.object
    obj.scale = scale
    return _finish(obj, name, material, collection)


def beam(name, a, b, width, depth, material, collection):
    a = Vector(a)
    b = Vector(b)
    d = b - a
    length = d.length
    if length < 1e-5:
        return None
    mid = (a + b) * 0.5
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=mid)
    obj = bpy.context.object
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = d.to_track_quat('Z', 'Y')
    obj.scale = (width, depth, length)
    return _finish(obj, name, material, collection)


def bar(name, a, b, radius, material, collection, verts=8):
    a = Vector(a)
    b = Vector(b)
    d = b - a
    length = d.length
    if length < 1e-5:
        return None
    mid = (a + b) * 0.5
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=length, location=mid)
    obj = bpy.context.object
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = d.to_track_quat('Z', 'Y')
    return _finish(obj, name, material, collection)


def disc(name, center, normal, radius, depth, material, collection, verts=24):
    normal = Vector(normal).normalized()
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=center)
    obj = bpy.context.object
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = normal.to_track_quat('Z', 'Y')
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
        move_to(obj, collection)
    return obj


def set_origin(obj, pivot):
    scene.cursor.location = Vector(pivot)
    _select_only(obj)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    scene.cursor.location = (0, 0, 0)


def shade_flat(obj):
    for p in obj.data.polygons:
        p.use_smooth = False


def tower_r(z):
    t = max(0.0, min(1.0, (z - TOWER_Z0) / (TOWER_Z1 - TOWER_Z0)))
    return R_BOTTOM + (R_TOP - R_BOTTOM) * t


def apothem(z):
    return tower_r(z) * math.cos(math.pi / 8.0)


def face_width(z):
    return 2.0 * apothem(z) * math.tan(math.pi / 8.0)


def face_point(angle_deg, z, tangent_offset=0.0, outward=0.0):
    a = math.radians(angle_deg)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    t = Vector((-math.sin(a), math.cos(a), 0.0))
    return n * (apothem(z) + outward) + t * tangent_offset + Vector((0.0, 0.0, z))


def face_normal(angle_deg):
    a = math.radians(angle_deg)
    return Vector((math.cos(a), math.sin(a), 0.0))


def face_tangent(angle_deg):
    a = math.radians(angle_deg)
    return Vector((-math.sin(a), math.cos(a), 0.0))


def oct_frustum(name, z0, z1, r0, r1, material, collection, segments=8):
    verts = []
    for z, r in ((z0, r0), (z1, r1)):
        for i in range(segments):
            a = math.radians(22.5 + 45.0 * i)
            verts.append((r * math.cos(a), r * math.sin(a), z))
    faces = []
    for i in range(segments):
        j = (i + 1) % segments
        faces.append((i, j, segments + j, segments + i))
    faces.append(tuple(range(segments - 1, -1, -1)))
    faces.append(tuple(range(segments, 2 * segments)))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.data.materials.append(material)
    shade_flat(obj)
    return obj


def oct_ring(name, z, inner, outer, thickness, material, collection, segments=8):
    z0 = z - thickness * 0.5
    z1 = z + thickness * 0.5
    verts = []
    for r in (inner, outer):
        for zz in (z0, z1):
            for i in range(segments):
                a = math.radians(22.5 + 45.0 * i)
                verts.append((r * math.cos(a), r * math.sin(a), zz))
    faces = []
    for i in range(segments):
        j = (i + 1) % segments
        b0, b1 = i, j
        t0, t1 = segments + i, segments + j
        o0, o1 = 2 * segments + i, 2 * segments + j
        ot0, ot1 = 3 * segments + i, 3 * segments + j
        faces.append((b0, b1, o1, o0))
        faces.append((t0, t1, ot1, ot0))
        faces.append((b0, t0, t1, b1))
        faces.append((o0, o1, ot1, ot0))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.data.materials.append(material)
    shade_flat(obj)
    return obj


def hull(name, sections, materials, collection, sides=18, roof_split=None):
    verts = []
    for (y, w, h, zc) in sections:
        for i in range(sides):
            a = 2.0 * math.pi * i / sides
            verts.append((0.5 * w * math.cos(a), y, zc + 0.5 * h * math.sin(a)))
    faces = []
    for s in range(len(sections) - 1):
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((s * sides + i, s * sides + j,
                          (s + 1) * sides + j, (s + 1) * sides + i))
    faces.append(tuple(range(sides - 1, -1, -1)))
    last = (len(sections) - 1) * sides
    faces.append(tuple(range(last, last + sides)))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    for m in materials:
        obj.data.materials.append(m)
    if roof_split is not None and len(materials) > 1:
        for p in mesh.polygons:
            zc = sum(mesh.vertices[v].co.z for v in p.vertices) / len(p.vertices)
            if zc > roof_split:
                p.material_index = 1
    shade_flat(obj)
    return obj


def cap_at(y):
    y = max(CAP_SECTIONS[0][0], min(CAP_SECTIONS[-1][0], y))
    for i in range(len(CAP_SECTIONS) - 1):
        y0, w0, h0, z0 = CAP_SECTIONS[i]
        y1, w1, h1, z1 = CAP_SECTIONS[i + 1]
        if y0 <= y <= y1:
            t = (y - y0) / (y1 - y0)
            return (w0 + (w1 - w0) * t, h0 + (h1 - h0) * t, z0 + (z1 - z0) * t)
    return CAP_SECTIONS[-1][1:]


static_parts = []


def S(obj):
    if obj is not None:
        static_parts.append(obj)
    return obj


def attach_box(name, angle, z, tangent, width, depth, height, material, collection, sink=0.08):
    """Box whose back face is sunk into the octagonal wall by `sink`."""
    n = face_normal(angle)
    t = face_tangent(angle)
    center = face_point(angle, z, tangent, depth * 0.5 - sink)
    return box_basis(name, center, t, n, (width, depth, height), material, collection)


def attach_disc(name, angle, z, tangent, radius, depth, material, collection, sink=0.06):
    n = face_normal(angle)
    center = face_point(angle, z, tangent, depth * 0.5 - sink)
    return disc(name, center, n, radius, depth, material, collection)


def window_rect(angle, z, width, height, tangent, material_frame=M_WARM,
                lit=False, collection=C_WINDOWS, tag=""):
    parts = []
    parts.append(attach_box("Window_Glass" + tag, angle, z, tangent, width, 0.06, height,
                            M_GLASS, collection, sink=0.02))
    if lit:
        parts.append(attach_box("Window_Glow" + tag, angle, z, tangent,
                                width * 0.72, 0.04, height * 0.72, M_LIGHT_WARM, collection, sink=0.01))
    frame = 0.13
    parts.append(attach_box("Window_FrameL" + tag, angle, z, tangent - width * 0.5 - frame * 0.4,
                            frame, 0.24, height + 0.24, material_frame, collection, sink=0.08))
    parts.append(attach_box("Window_FrameR" + tag, angle, z, tangent + width * 0.5 + frame * 0.4,
                            frame, 0.24, height + 0.24, material_frame, collection, sink=0.08))
    parts.append(attach_box("Window_FrameT" + tag, angle, z + height * 0.5 + frame * 0.4, tangent,
                            width + frame * 1.8, 0.24, frame, material_frame, collection, sink=0.08))
    parts.append(attach_box("Window_FrameB" + tag, angle, z - height * 0.5 - frame * 0.4, tangent,
                            width + frame * 1.8, 0.24, frame, material_frame, collection, sink=0.08))
    parts.append(attach_box("Window_Sill" + tag, angle, z - height * 0.5 - 0.18, tangent,
                            width + 0.6, 0.42, 0.18, M_CONCRETE, collection, sink=0.10))
    parts.append(attach_box("Window_Lintel" + tag, angle, z + height * 0.5 + 0.20, tangent,
                            width + 0.5, 0.36, 0.18, M_CONCRETE, collection, sink=0.10))
    return join(parts, "Window" + tag, collection)


def porthole(angle, z, tangent, radius, lit, collection=C_WINDOWS, tag=""):
    n = face_normal(angle)
    center = face_point(angle, z, tangent, 0.06)
    parts = []
    parts.append(disc("Porthole_Rim" + tag, center, n, radius + 0.11, 0.20, M_BRASS, collection))
    parts.append(disc("Porthole_Glass" + tag, center + n * 0.105, n, radius, 0.06,
                      M_GLASS_AMBER if lit else M_GLASS, collection))
    if lit:
        parts.append(disc("Porthole_Glow" + tag, center + n * 0.085, n, radius * 0.82, 0.04,
                          M_LIGHT_WARM, collection))
    for i in range(8):
        aa = 2.0 * math.pi * i / 8.0
        p = center + n * 0.135 + (face_tangent(angle) * math.cos(aa) +
                                  Vector((0, 0, 1)) * math.sin(aa)) * (radius + 0.06)
        parts.append(sphere("Porthole_Rivet" + tag + str(i), p, 0.045, M_BRASS, collection,
                            segments=8, rings=4))
    return join(parts, "Porthole" + tag, collection)


def ladder(angle, z0, z1, tangent, collection=C_CAP, tag=""):
    parts = []
    rung_z = []
    z = z0 + 0.25
    while z <= z1 - 0.12:
        rung_z.append(z)
        z += 0.44
    zs = [z0] + rung_z + [z1]
    for side in (-1, 1):
        for k in range(len(zs) - 1):
            a = face_point(angle, zs[k], tangent + side * 0.32, 0.26)
            b = face_point(angle, zs[k + 1], tangent + side * 0.32, 0.26)
            parts.append(beam("Ladder_Rail" + tag + str(side) + "_" + str(k), a, b,
                              0.075, 0.075, M_DARK, collection))
        foot = face_point(angle, max(PAD_TOP + 0.13, z0 - 0.08), tangent + side * 0.32, 0.26)
        parts.append(box("Ladder_Foot" + tag + str(side), foot,
                         (0.28, 0.28, 0.32), M_RUST, collection))
    for i, z in enumerate(rung_z):
        p0 = face_point(angle, z, tangent - 0.44, 0.27)
        p1 = face_point(angle, z, tangent + 0.44, 0.27)
        parts.append(beam("Ladder_Rung" + tag + str(i), p0, p1, 0.052, 0.056, M_RUST, collection))
    for zz in (z0 + 1.0, (z0 + z1) * 0.5, z1 - 1.0):
        for side in (-1, 1):
            a = face_point(angle, zz, tangent + side * 0.32, -0.06)
            b = face_point(angle, zz, tangent + side * 0.32, 0.26)
            parts.append(beam("Ladder_Bracket" + tag + str(zz) + str(side), a, b,
                              0.09, 0.09, M_DARK, collection))
    return join(parts, "Ladder" + tag, collection)


def pipe_run(points, radius, material, collection, tag=""):
    parts = []
    for i in range(len(points) - 1):
        parts.append(bar("Pipe" + tag + str(i), points[i], points[i + 1], radius, material,
                         collection, verts=10))
        if i > 0:
            parts.append(sphere("Pipe_Elbow" + tag + str(i), points[i], radius * 1.35,
                                material, collection, segments=10, rings=6))
    return join(parts, "PipeRun" + tag, collection)


def cable(a, b, sag, radius, material, collection, tag="", segments=12):
    a = Vector(a)
    b = Vector(b)
    parts = []
    pts = []
    for i in range(segments + 1):
        k = i / segments
        p = a.lerp(b, k)
        p.z -= sag * 4.0 * k * (1.0 - k)
        pts.append(p)
    for i in range(segments):
        parts.append(bar("Cable" + tag + str(i), pts[i], pts[i + 1], radius, material,
                         collection, verts=6))
    return join(parts, "CableRun" + tag, collection)


def gear_flat(name, center, radius, thickness, teeth, tooth_len, tooth_w, material,
              collection, axis='Z'):
    parts = []
    center = Vector(center)
    if axis == 'Z':
        parts.append(torus(name + "_Ring", center, radius, thickness, material, collection,
                           axis='Z', major_seg=44, minor_seg=6))
        for i in range(teeth):
            aa = 2.0 * math.pi * i / teeth
            rad = Vector((math.cos(aa), math.sin(aa), 0.0))
            parts.append(box_basis(name + "_Tooth" + str(i), center + rad * (radius + tooth_len * 0.5),
                                   rad, Vector((0, 0, 1)),
                                   (tooth_len, thickness * 2.4, tooth_w), material, collection))
    else:
        parts.append(torus(name + "_Ring", center, radius, thickness, material, collection,
                           axis='Y', major_seg=44, minor_seg=6))
        for i in range(teeth):
            aa = 2.0 * math.pi * i / teeth
            rad = Vector((math.cos(aa), 0.0, math.sin(aa)))
            parts.append(box_basis(name + "_Tooth" + str(i), center + rad * (radius + tooth_len * 0.5),
                                   rad, Vector((0, 1, 0)),
                                   (tooth_len, tooth_w, thickness * 2.4), material, collection))
    return join(parts, name, collection)


# =====================================================================
# 00 — ground pad, plinth, steps, door
# =====================================================================

S(oct_frustum("Concrete_Pad", 0.0, PAD_TOP, 11.0, 10.9, M_CONCRETE, C_BASE))
S(oct_frustum("Brick_Plinth", PAD_TOP, TOWER_Z0, 7.7, 7.5, M_BRICK, C_BASE))
S(oct_ring("Plinth_Steel_Toe", PAD_TOP + 0.12, 7.42, 7.78, 0.20, M_RUST, C_BASE))
S(oct_ring("Plinth_Cornice", TOWER_Z0 - 0.12, 7.25, 7.78, 0.28, M_BRASS, C_BASE))

for i, (yc, zc) in enumerate(((-6.55, 1.15), (-7.15, 0.95), (-7.75, 0.75), (-8.35, 0.55))):
    S(box("Step" + str(i), (0.0, yc, zc), (5.2, 0.66, 0.32), M_CONCRETE, C_BASE))

for ang in (45, 135, 225, 315):
    a = math.radians(ang)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    p0 = n * (apothem(TOWER_Z0) - 0.05) + Vector((0, 0, TOWER_Z0 + 0.05))
    p1 = n * (apothem(7.8) - 0.02) + Vector((0, 0, 7.8))
    S(beam("Buttress" + str(ang), p0, p1, 1.25, 1.0, M_BRICK, C_BASE))
    n1 = Vector((math.cos(a), math.sin(a), 0.0))
    S(box_basis("Buttress_Cap" + str(ang), p1 + n1 * 0.10, face_tangent(ang), n1,
                (1.35, 1.10, 0.32), M_CONCRETE, C_BASE))

door_angle = 270.0
door_z = 3.1
door_w = 3.0
door_h = 3.4
n = face_normal(door_angle)
t = face_tangent(door_angle)
doors = []
doors.append(attach_box("Door_Panel", door_angle, door_z, 0.0, door_w, 0.20, door_h,
                        M_DARK, C_BASE, sink=0.05))
door_front = face_point(door_angle, door_z, 0.0, 0.20 * 0.5 - 0.05)
door_face = face_point(door_angle, door_z, 0.0, 0.15)
doors.append(box("Door_Seam", door_front + n * 0.02, (0.07, 0.05, door_h * 0.88), M_BRASS,
                 C_BASE, basis=n.to_track_quat('Y', 'Z')))
for side in (-1, 1):
    doors.append(torus("Door_Handle" + str(side), door_front + t * (side * 0.52) + n * 0.11,
                       0.17, 0.045, M_BRASS, C_BASE, axis='Y'))
    doors.append(attach_box("Door_Jamb" + str(side), door_angle, door_z,
                            side * (door_w * 0.5 + 0.22), 0.44, 0.55, door_h + 0.5,
                            M_CONCRETE, C_BASE, sink=0.12))
for i in range(7):
    zz = door_z - door_h * 0.40 + i * (door_h * 0.80 / 6.0)
    for side in (-1, 1):
        p = door_face + n * 0.03 + t * (side * door_w * 0.40) + Vector((0, 0, zz - door_z))
        doors.append(sphere("Door_Rivet%d_%d" % (i, side), p, 0.05, M_BRASS, C_BASE,
                            segments=8, rings=4))
doors.append(attach_box("Door_Lintel", door_angle, door_z + door_h * 0.5 + 0.25, 0.0,
                        door_w + 1.2, 0.62, 0.46, M_CONCRETE, C_BASE, sink=0.14))
doors.append(attach_box("Door_Sill", door_angle, door_z - door_h * 0.5 - 0.12, 0.0,
                        door_w + 0.9, 0.66, 0.26, M_CONCRETE, C_BASE, sink=0.12))
for side in (-1, 1):
    p0 = face_point(door_angle, door_z + door_h * 0.5 + 0.45, 0.0, 0.18)
    p1 = face_point(door_angle, door_z + door_h * 0.5 + 1.0, side * (door_w * 0.72 + 0.5), 0.18)
    doors.append(beam("Door_Pediment" + str(side), p0, p1, 0.36, 0.36, M_BRICK_RED, C_BASE))
doors.append(attach_box("Door_Sign", door_angle, door_z + door_h * 0.34, 0.0,
                        1.9, 0.10, 0.44, M_BRASS, C_BASE, sink=0.02))
S(join(doors, "Main_Door", C_BASE))

lamp_base = face_point(door_angle, door_z + door_h * 0.5 + 1.70, 0.0, -0.05)
S(beam("Door_Lamp_Bracket", lamp_base, lamp_base + n * 0.55, 0.13, 0.13, M_DARK, C_BASE))
S(sphere("Door_Lamp", lamp_base + n * 0.54, 0.16, M_LIGHT, C_BASE, segments=12, rings=6))

for i in range(4):
    S(box("Apron_Stripe_%d" % i, (-4.6 + i * 1.0, -7.4, PAD_TOP + 0.04),
          (0.52, 2.2, 0.08), M_SAFETY, C_BASE))

# =====================================================================
# 10 — tower shell and bands
# =====================================================================

S(oct_frustum("Tower_Brick", TOWER_Z0, BRICK_TOP, tower_r(TOWER_Z0), tower_r(BRICK_TOP),
              M_BRICK, C_TOWER, segments=8))
S(oct_frustum("Tower_Steel", BRICK_TOP, TOWER_Z1, tower_r(BRICK_TOP), tower_r(TOWER_Z1),
              M_PATINA, C_TOWER, segments=8))
S(oct_frustum("Tower_TopCap", TOWER_Z1 - 0.35, TOWER_Z1 + 0.05, tower_r(TOWER_Z1) - 0.10,
              tower_r(TOWER_Z1) - 0.10, M_DARK, C_TOWER, segments=8))

for level_z in (5.2, 8.2, 11.2, 13.2, 16.8, 20.4, 23.4, 24.0):
    mat = M_BRASS if level_z in (13.2, 24.0) else (M_DARK if level_z > BRICK_TOP else M_RUST)
    S(oct_ring("Tower_Band_" + str(level_z), level_z, tower_r(level_z) - 0.16,
               tower_r(level_z) + 0.16, 0.24, mat, C_TOWER))
S(oct_ring("Tower_Cornice", BRICK_TOP, tower_r(BRICK_TOP) - 0.16,
           tower_r(BRICK_TOP) + 0.30, 0.38, M_BRASS, C_TOWER))

# =====================================================================
# 20 — timber framing, embedded into the brick
# =====================================================================

timber = []
for ang in (0, 45, 90, 135, 180, 225, 270, 315):
    for side in (-1, 1):
        z0 = TOWER_Z0 + 0.05
        z1 = BRICK_TOP - 0.30
        off0 = side * face_width(z0) * 0.455
        off1 = side * face_width(z1) * 0.455
        a = face_point(ang, z0, off0, -0.02)
        b = face_point(ang, z1, off1, -0.02)
        timber.append(beam("Timber_V_%d_%d" % (ang, side), a, b, 0.18, 0.17, M_WOOD, C_TIMBER))
    if ang in (45, 135, 225, 315):
        for fz in (2.6, 5.6, 8.6, 11.1):
            zlo = fz
            zhi = fz + 2.3
            for sign in (-1, 1):
                a = face_point(ang, zlo, -sign * face_width(zlo) * 0.40, -0.02)
                b = face_point(ang, zhi, sign * face_width(zhi) * 0.40, -0.02)
                timber.append(beam("Timber_X_%d_%d_%d" % (ang, int(fz), sign), a, b,
                                   0.15, 0.14, M_WOOD, C_TIMBER))
S(join(timber, "Timber_Frame", C_TIMBER))

# =====================================================================
# 30 — windows on the brick and steel floors
# =====================================================================

window_sets = []
floor_z = [3.6, 6.6, 9.6, 12.6, 15.6, 18.6, 21.6]
for i, z in enumerate(floor_z):
    fw = face_width(z)
    if i < 4:
        if i > 0:
            window_sets.append(window_rect(270, z, 1.05, 1.8, -fw * 0.24, M_WARM,
                                           i % 2 == 0, C_WINDOWS, "_F_%d_L" % i))
            window_sets.append(window_rect(270, z, 1.05, 1.8, fw * 0.24, M_WARM,
                                           i % 2 == 1, C_WINDOWS, "_F_%d_R" % i))
        window_sets.append(window_rect(90, z, 1.0, 1.7, 0.0, M_DARK, i % 2 == 1,
                                       C_WINDOWS, "_B_%d" % i))
        side = 180 if i % 2 == 0 else 0
        window_sets.append(window_rect(side, z, 1.0, 1.7, 0.0, M_WARM, i % 3 == 0,
                                       C_WINDOWS, "_S_%d" % i))
    else:
        for side in (-1, 1):
            window_sets.append(porthole(270, z, side * fw * 0.24, 0.55, i % 2 == 1,
                                        C_WINDOWS, "_F_%d_%d" % (i, side)))
        window_sets.append(porthole(90, z, 0.0, 0.55, False, C_WINDOWS, "_B_%d" % i))
        window_sets.append(porthole(0, z, 0.0, 0.55, i % 2 == 1, C_WINDOWS, "_R_%d" % i))
        window_sets.append(porthole(180, z, 0.0, 0.55, False, C_WINDOWS, "_L_%d" % i))
for w in window_sets:
    S(w)

# =====================================================================
# 40 — catwalk, railing, supports, lamps
# =====================================================================

cat_inner = apothem(CATWALK_Z) - 0.25
cat_outer = cat_inner + 1.75
S(oct_ring("Catwalk_Deck", CATWALK_Z, cat_inner, cat_outer, 0.26, M_DARK, C_GALLERY))
for ang in (0, 45, 90, 135, 180, 225, 270, 315):
    a = math.radians(ang)
    n2 = Vector((math.cos(a), math.sin(a), 0.0))
    t2 = Vector((-math.sin(a), math.cos(a), 0.0))
    p = n2 * (cat_inner + 0.80) + Vector((0, 0, CATWALK_Z + 0.15))
    S(box_basis("Catwalk_Plank_%d" % ang, p, t2, n2, (1.9, 1.25, 0.08), M_WOOD_OCHRE, C_GALLERY))

rail_pts = []
for i in range(16):
    a = 2.0 * math.pi * i / 16.0
    rail_pts.append(Vector((math.cos(a), math.sin(a), 0.0)) * (cat_outer - 0.14))
rail = []
for i, p in enumerate(rail_pts):
    bottom = p + Vector((0, 0, CATWALK_Z - 0.10))
    top = p + Vector((0, 0, CATWALK_Z + 1.12))
    rail.append(beam("Rail_Post_%d" % i, bottom, top, 0.085, 0.085, M_DARK, C_GALLERY))
    if i % 4 == 0:
        rail.append(sphere("Rail_Cap_%d" % i, top + Vector((0, 0, 0.05)), 0.12, M_BRASS,
                           C_GALLERY, segments=10, rings=5))
for level in (0.48, 1.02):
    for i, p in enumerate(rail_pts):
        q = rail_pts[(i + 1) % len(rail_pts)]
        rail.append(beam("Rail_%d_%d" % (int(level * 10), i),
                         p + Vector((0, 0, CATWALK_Z + level)),
                         q + Vector((0, 0, CATWALK_Z + level)),
                         0.058, 0.058, M_DARK, C_GALLERY))
for ang in (22.5, 67.5, 112.5, 157.5, 202.5, 247.5, 292.5, 337.5):
    p0 = face_point(ang, CATWALK_Z - 0.14, 0.0, cat_outer - apothem(CATWALK_Z) - 0.05)
    p1 = face_point(ang, CATWALK_Z - 2.3, 0.0, -0.08)
    rail.append(beam("Catwalk_Support_%.1f" % ang, p0, p1, 0.15, 0.15, M_DARK, C_GALLERY))
S(join(rail, "Catwalk_Railing", C_GALLERY))

for ang in (45, 135, 225, 315):
    a = math.radians(ang)
    n2 = Vector((math.cos(a), math.sin(a), 0.0))
    p = n2 * (cat_outer - 0.24) + Vector((0, 0, CATWALK_Z + 1.05))
    S(beam("Catwalk_Lamp_Bracket_%d" % ang, p - n2 * 0.38, p + n2 * 0.20,
           0.11, 0.11, M_DARK, C_GALLERY))
    S(sphere("Catwalk_Lamp_%d" % ang, p + n2 * 0.21, 0.145, M_LIGHT_WARM, C_GALLERY,
             segments=12, rings=6))

# =====================================================================
# 50 — yaw crown: deck, gear ring, yaw drives
# =====================================================================

S(oct_ring("Yaw_Deck", 24.25, 3.55, 5.20, 0.50, M_DARK, C_CROWN))
S(gear_flat("Yaw_Gear", (0, 0, 24.52), 4.62, 0.18, 52, 0.30, 0.20, M_BRASS, C_CROWN, 'Z'))
S(oct_frustum("Cap_Drum", 24.28, 25.25, 3.35, 3.12, M_PATINA, C_CROWN))
S(oct_ring("Cap_Drum_Band", 25.20, 3.06, 3.24, 0.18, M_BRASS, C_CROWN))

for ang in (45, 135):
    a = math.radians(ang)
    rad = Vector((math.cos(a), math.sin(a), 0.0))
    tan = Vector((-math.sin(a), math.cos(a), 0.0))
    S(box_basis("Yaw_Motor_%d" % ang, rad * 3.85 + Vector((0, 0, 24.95)), tan, rad,
                (1.15, 1.45, 1.05), M_DARK, C_CROWN))
    S(cyl("Yaw_Pinion_%d" % ang, rad * 4.55 + Vector((0, 0, 24.52)), 0.36, 0.55,
          M_BRASS, C_CROWN, verts=16))
    S(beam("Yaw_Motor_Shaft_%d" % ang, rad * 3.85 + Vector((0, 0, 24.80)),
           rad * 4.55 + Vector((0, 0, 24.80)), 0.18, 0.18, M_BRASS, C_CROWN))

# =====================================================================
# 60 — machine-house cap and bearing
# =====================================================================

S(hull("Cap_Hull", CAP_SECTIONS, [M_PATINA, M_COPPER], C_CAP, sides=18, roof_split=26.72))

# brass ribs over the copper roof, each endpoint on the surface (half sunk)
rib_angles = (35.0, 70.0, 90.0, 110.0, 145.0)
for si, (y, w, h, zc) in enumerate(CAP_SECTIONS):
    pts = []
    for adeg in rib_angles:
        aa = math.radians(adeg)
        pts.append(Vector((0.5 * w * math.cos(aa), y, zc + 0.5 * h * math.sin(aa))))
    for k in range(len(pts) - 1):
        S(beam("Cap_Rib_%d_%d" % (si, k), pts[k], pts[k + 1], 0.085, 0.085, M_BRASS, C_CAP))
    if si > 0:
        py, pw, ph, pzc = CAP_SECTIONS[si - 1]
        ptop = Vector((0.0, py, pzc + 0.5 * ph))
        ctop = Vector((0.0, y, zc + 0.5 * h))
        S(beam("Cap_Spine_%d" % si, ptop, ctop, 0.12, 0.11, M_BRASS, C_CAP))

# front bearing and gear ring, sunk into the cap face
S(cyl("Nacelle_Bearing", (0, -5.40, 26.60), BEARING_RADIUS, 1.2, M_DARK, C_CAP, 'Y', 30))
S(disc("Bearing_Flange", (0, -5.92, 26.60), (0, 1, 0), 2.05, 0.24, M_WARM, C_CAP))
S(gear_flat("Bearing_Gear", (0, -6.08, 26.60), 1.95, 0.13, 30, 0.24, 0.17,
            M_BRASS, C_CAP, 'Y'))
S(torus("Bearing_Band", (0, -5.98, 26.60), 1.72, 0.12, M_BRASS, C_CAP, 'Y', 32, 6))
# static gearbox nose bridges the bearing and the rotating hub visually
S(cone("Gearbox_Nose", (0, -6.65, 26.60), 1.45, 0.85, 1.5, M_WARM, C_CAP, 'Y', 28))
S(torus("Gearbox_Nose_Ring", (0, -7.36, 26.60), 0.86, 0.07, M_BRASS, C_CAP, 'Y', 28, 6))

# cap side hatches, vents and gauges — all on sunk mounting plates
for y in (-3.4, -1.4, 1.0, 3.0):
    w, h, zc = cap_at(y)
    for side in (-1, 1):
        half = w * 0.5
        depth = 0.28
        sink = 0.18
        px = side * (half - sink + depth * 0.5)
        plate = box("Cap_Hatch_%d_%d" % (int(y * 10), side), (px, y, zc + 0.25),
                    (depth, 1.10, 0.95), M_WARM, C_CAP)
        S(plate)
        for k in (-1, 1):
            S(cyl("Cap_Hatch_Hinge_%d_%d_%d" % (int(y * 10), side, k),
                  (px + side * depth * 0.55, y + k * 0.40, zc + 0.25),
                  0.075, 0.20, M_BRASS, C_CAP, 'X', 10))

for y in (-0.2, 2.0):
    w, h, zc = cap_at(y)
    for side in (-1, 1):
        half = w * 0.5
        depth = 0.22
        sink = 0.16
        px = side * (half - sink + depth * 0.5)
        S(box("Cap_Gauge_Plate_%d_%d" % (int(y * 10), side), (px, y, zc + 0.30),
              (depth, 0.62, 0.62), M_DARK, C_CAP))
        gx = side * (half - sink + depth + 0.01)
        S(disc("Cap_Gauge_Rim_%d_%d" % (int(y * 10), side), (gx, y, zc + 0.30),
               (side, 0, 0), 0.23, 0.13, M_BRASS, C_CAP))
        S(disc("Cap_Gauge_Face_%d_%d" % (int(y * 10), side), (gx + side * 0.075, y, zc + 0.30),
               (side, 0, 0), 0.185, 0.05, M_GLASS_AMBER, C_CAP))
        S(box("Cap_Gauge_Needle_%d_%d" % (int(y * 10), side),
              (gx + side * 0.105, y + 0.03, zc + 0.34), (0.035, 0.04, 0.16),
              M_DARK, C_CAP))

# vent panel with slats, opposite the gauges
for y in (0.8,):
    w, h, zc = cap_at(y)
    for side in (-1, 1):
        half = w * 0.5
        depth = 0.24
        sink = 0.18
        px = side * (half - sink + depth * 0.5)
        S(box("Cap_Vent_Plate_%d" % side, (px, y, zc + 0.25),
              (depth, 1.45, 1.15), M_DARK, C_CAP))
        outer = side * (half - sink + depth + 0.01)
        for k in range(6):
            S(box("Cap_Vent_Slat_%d_%d" % (side, k),
                  (outer, y, zc + 0.25 - 0.42 + k * 0.17),
                  (0.06, 1.15, 0.07), M_RUST, C_CAP))

# cap access door on the right side
w, h, zc = cap_at(-2.4)
px = (w * 0.5 - 0.20 + 0.14)
S(box("Cap_Access_Door", (px, -2.4, zc - 0.35), (0.28, 1.25, 1.9), M_WARM, C_CAP))
S(box("Cap_Access_Frame", (px - 0.10, -2.4, zc - 0.35), (0.16, 1.48, 2.12), M_BRASS, C_CAP))
S(sphere("Cap_Access_Handle", (px + 0.17, -2.85, zc - 0.45), 0.075, M_BRASS, C_CAP,
         segments=10, rings=5))

# roof ventilator and exhaust stacks
for side in (-1, 1):
    x = side * 1.35
    y = 1.6
    S(cyl("Exhaust_Base_%d" % side, (x, y, 28.05), 0.48, 0.55, M_DARK, C_CAP, verts=18))
    S(cyl("Exhaust_Stack_%d" % side, (x, y, 29.10), 0.24, 3.0, M_DARK, C_CAP, verts=18))
    S(cone("Exhaust_Cap_%d" % side, (x, y, 30.72), 0.40, 0.06, 0.30, M_RUST, C_CAP, verts=18))
    for bz in (28.55, 29.25, 29.95):
        S(torus("Exhaust_Band_%d_%.2f" % (side, bz), (x, y, bz), 0.255, 0.045,
                M_BRASS, C_CAP, 'Z', 18, 6))
S(cyl("Steam_Whistle", (0.55, 1.6, 28.75), 0.12, 1.2, M_BRASS, C_CAP, verts=12))
S(cone("Steam_Whistle_Cap", (0.55, 1.6, 29.42), 0.20, 0.03, 0.18, M_RUST, C_CAP, verts=12))

# rear tail vane and stabiliser
S(box("Tail_Fin", (0.0, 4.85, 27.10), (0.22, 2.3, 3.3), M_WARM, C_CAP))
S(beam("Tail_Fin_Edge", (0.0, 6.02, 25.55), (0.0, 6.02, 28.65), 0.09, 0.09, M_BRASS, C_CAP))
S(box("Tail_Stabiliser", (0.0, 4.95, 25.35), (2.5, 1.7, 0.16), M_WARM, C_CAP))

# cap top marker light, mounted through the roof
S(cyl("Cap_Marker_Base", (0.0, 3.6, 28.15), 0.13, 0.45, M_DARK, C_CAP, verts=10))
S(sphere("Cap_Marker_Light", (0.0, 3.6, 28.42), 0.13, M_LIGHT, C_CAP, segments=10, rings=5))

# anemometer mast (static) — the spinning head is a separate object
S(cyl("Anemometer_Mast", (0.0, 2.7, 28.85), 0.075, 2.0, M_DARK, C_CAP, verts=12))
S(sphere("Anemometer_Mast_Ball", (0.0, 2.7, 29.75), 0.16, M_BRASS, C_CAP, segments=10, rings=5))

# =====================================================================
# 70 — annex, generator, stacks, transformer, pipes, cables
# =====================================================================

annex_cy = 7.3
S(box("Annex_Body", (0.0, annex_cy, 4.70), (9.4, 4.8, 7.0), M_BRICK, C_ANNEX))
S(box("Annex_Plinth", (0.0, annex_cy, 0.80), (9.7, 5.1, 0.9), M_CONCRETE, C_ANNEX))
S(box("Annex_Belt", (0.0, annex_cy, 6.10), (9.55, 4.92, 0.22), M_BRASS, C_ANNEX))
for side in (-1, 1):
    p0 = Vector((0.0, annex_cy + side * 2.55, 7.60))
    p1 = Vector((0.0, annex_cy, 9.05))
    S(beam("Annex_Roof_%d" % side, p0, p1, 9.9, 0.30, M_BRICK_RED, C_ANNEX))
S(beam("Annex_Ridge", (-4.95, annex_cy, 9.10), (4.95, annex_cy, 9.10), 0.24, 0.24,
       M_BRASS, C_ANNEX))
for x in (-2.4, 2.4):
    S(cyl("Annex_Vent_%d" % int(x), (x, 8.0, 9.35), 0.27, 1.9, M_RUST, C_ANNEX, verts=16))
    S(cone("Annex_Vent_Cap_%d" % int(x), (x, 8.0, 10.42), 0.42, 0.05, 0.28, M_DARK,
           C_ANNEX, verts=16))

# generator drum, half sunk into the annex wall, legs on the pad
S(cyl("Generator_Drum", (5.65, annex_cy, 3.40), 1.10, 2.5, M_DARK, C_ELECTRIC, 'X', 24))
for i in range(5):
    S(torus("Generator_Fin_%d" % i, (4.65 + i * 0.50, annex_cy, 3.40), 1.13, 0.055,
            M_RUST, C_ELECTRIC, 'X', 24, 6))
S(disc("Generator_End", (6.92, annex_cy, 3.40), (1, 0, 0), 0.78, 0.14, M_BRASS, C_ELECTRIC))
for x in (4.65, 6.35):
    S(box("Generator_Leg_%.2f" % x, (x, annex_cy, 1.35), (0.24, 0.62, 2.3), M_DARK, C_ELECTRIC))

# annex windows on the back face (+Y) and a side door (+X)
for x in (-2.4, 0.0, 2.4):
    c = Vector((x, annex_cy + 2.44, 5.15))
    S(box("Annex_Window_Glass_%.1f" % x, c, (1.5, 0.07, 1.1), M_GLASS_AMBER, C_WINDOWS))
    S(box("Annex_Window_Glow_%.1f" % x, c + Vector((0, 0.04, 0)), (1.32, 0.04, 0.9),
          M_LIGHT_WARM, C_WINDOWS))
    for dz in (0.64, -0.64):
        S(box("Annex_Window_FrameH_%.1f_%.1f" % (x, dz), c + Vector((0, 0.05, dz)),
              (1.75, 0.20, 0.12), M_DARK, C_WINDOWS))
    for dx in (-0.80, 0.80):
        S(box("Annex_Window_FrameV_%.1f_%.1f" % (x, dx), c + Vector((dx, 0.05, 0)),
              (0.12, 0.20, 1.3), M_DARK, C_WINDOWS))
S(box("Annex_Door_Frame", (4.73, 6.4, 2.30), (0.18, 1.55, 2.65), M_CONCRETE, C_ANNEX))
S(box("Annex_Door", (4.85, 6.4, 2.30), (0.14, 1.30, 2.40), M_DARK, C_ANNEX))
S(sphere("Annex_Door_Handle", (4.96, 5.92, 2.20), 0.08, M_BRASS, C_ANNEX,
         segments=10, rings=5))

# transformer on the pad, top plate and bushings all overlap
S(box("Transformer_Cabinet", (7.0, 4.4, 2.15), (2.4, 1.8, 3.5), M_DARK, C_ELECTRIC))
S(box("Transformer_Top", (7.0, 4.4, 3.95), (2.65, 2.0, 0.30), M_RUST, C_ELECTRIC))
for i in range(6):
    x = 6.25 + (i % 3) * 0.75
    y = 3.95 + (i // 3) * 0.90
    S(cyl("Transformer_Insulator_%d" % i, (x, y, 4.45), 0.13, 0.85, M_CERAMIC, C_ELECTRIC, verts=12))
    S(sphere("Transformer_Bushing_%d" % i, (x, y, 4.90), 0.10, M_BRASS, C_ELECTRIC,
             segments=8, rings=4))
S(box("Transformer_Stripe", (5.78, 4.4, 2.15), (0.06, 1.5, 0.30), M_SAFETY, C_ELECTRIC))

# cable duct: starts inside the tower, ends inside the transformer
S(beam("Cable_Duct", (4.3, 4.4, 0.62), (7.0, 4.4, 0.62), 0.52, 0.42, M_RUBBER, C_ELECTRIC))

# cables end inside bushings and inside the tower wall
S(cable((6.25, 3.95, 4.85), face_point(45, 10.5, 0.0, -0.15), 1.1, 0.05,
        M_RUBBER, C_ELECTRIC, "_T1", 12))
S(cable((7.75, 4.85, 4.85), face_point(45, 8.0, 0.7, -0.15), 1.3, 0.05,
        M_RUBBER, C_ELECTRIC, "_T2", 12))
S(cable((1.3, 1.8, 27.6), face_point(135, 20.5, 0.0, -0.15), 1.4, 0.04,
        M_RUBBER, C_ELECTRIC, "_N1", 16))
S(cable((-1.3, 1.8, 27.6), face_point(225, 19.5, 0.0, -0.15), 1.5, 0.04,
        M_RUBBER, C_ELECTRIC, "_N2", 16))

# steam pipe on the back-left, brackets tie it to the wall
pipe_pts = [
    face_point(135, 4.2, 1.0, 0.03),
    face_point(135, 8.0, 1.0, 0.03),
    face_point(135, 12.0, 0.9, 0.03),
    face_point(135, 16.0, 0.6, 0.03),
    face_point(135, 20.5, 0.2, 0.03),
    face_point(135, 23.2, 0.0, 0.03),
]
S(pipe_run(pipe_pts, 0.11, M_COPPER, C_ELECTRIC, "_Main"))
for i, p in enumerate(pipe_pts[1:-1], 1):
    S(torus("Pipe_Valve_%d" % i, p, 0.19, 0.05, M_BRASS, C_ELECTRIC, 'Y', 16, 6))
    S(bar("Pipe_Valve_Handle_%d" % i, p + Vector((-0.28, 0, 0)), p + Vector((0.28, 0, 0)),
          0.05, M_BRASS, C_ELECTRIC))
for i, p in enumerate(pipe_pts):
    if i in (0, 2, 4):
        S(beam("Pipe_Bracket_%d" % i, p - face_normal(135) * 0.12, p,
               0.10, 0.10, M_DARK, C_ELECTRIC))

# ladders: pad -> catwalk, catwalk -> yaw deck
S(ladder(180, PAD_TOP + 0.25, CATWALK_Z + 0.15, 1.85, C_CAP, "_Low"))
S(ladder(90, CATWALK_Z + 0.15, 24.30, 1.55, C_CAP, "_High"))

# =====================================================================
# 90 — rotor and anemometer (separate moving objects)
# =====================================================================


def blade(name, angle_deg, collection):
    stations = [
        (2.00, 3.30, 0.85, 24.0),
        (2.80, 3.10, 0.75, 22.0),
        (4.20, 2.80, 0.62, 18.0),
        (6.50, 2.40, 0.48, 13.0),
        (9.50, 1.90, 0.36, 9.0),
        (12.50, 1.40, 0.26, 5.0),
        (14.80, 1.00, 0.19, 2.0),
        (16.00, 0.66, 0.13, 0.0),
    ]
    profile = [
        (-0.50, 0.00),
        (-0.38, 0.38),
        (-0.10, 0.50),
        (0.22, 0.36),
        (0.50, 0.06),
        (0.42, -0.10),
        (0.10, -0.22),
        (-0.30, -0.18),
    ]
    rot = Matrix.Rotation(math.radians(angle_deg), 3, 'Y')
    rings = []
    for (r, c, t, twist) in stations:
        tw = math.radians(twist)
        ring = []
        for (px, py) in profile:
            x = px * c
            y = py * t
            xr = x * math.cos(tw) - y * math.sin(tw)
            yr = x * math.sin(tw) + y * math.cos(tw)
            ring.append(rot @ Vector((xr, yr, r)))
        rings.append(ring)
    verts = []
    for ring in rings:
        verts.extend(ring)
    faces = []
    face_mats = []
    nprof = len(profile)
    for s in range(len(rings) - 1):
        for i in range(nprof):
            j = (i + 1) % nprof
            faces.append((s * nprof + i, s * nprof + j,
                          (s + 1) * nprof + j, (s + 1) * nprof + i))
            face_mats.append(0 if s == 0 else (2 if s >= len(rings) - 2 else 1))
    faces.append(tuple(range(nprof - 1, -1, -1)))
    face_mats.append(0)
    last = (len(rings) - 1) * nprof
    faces.append(tuple(range(last, last + nprof)))
    face_mats.append(2)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.materials.append(M_WOOD)
    mesh.materials.append(M_PATINA)
    mesh.materials.append(M_SAFETY)
    for p, mi in zip(mesh.polygons, face_mats):
        p.material_index = mi
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    shade_flat(obj)
    parts = [obj]
    le = []
    for (r, c, t, twist) in stations:
        tw = math.radians(twist)
        le.append(rot @ Vector((-0.50 * c, 0.0, r)))
    for i in range(len(le) - 1):
        parts.append(bar(name + "_LE" + str(i), le[i], le[i + 1], 0.080, M_BRASS, collection))
    # rounded safety tip overlapping the last blade segment
    tip = rot @ Vector((0.0, 0.0, 16.0))
    parts.append(sphere(name + "_Tip", tip, 0.30, M_SAFETY, collection,
                        scale=(1.0, 0.45, 1.0), segments=10, rings=5))
    return parts


rotor_parts = []
rotor_parts.append(cyl("Rotor_Shaft", (0, 0.20, 0), 0.60, 4.8, M_DARK, C_MOVING, 'Y', 16))
rotor_parts.append(cyl("Rotor_Hub", (0, 0, 0), HUB_RADIUS, 1.5, M_BRASS, C_MOVING, 'Y', 30))
rotor_parts.append(torus("Rotor_Band_Back", (0, 0.66, 0), HUB_RADIUS + 0.03, 0.11,
                         M_DARK, C_MOVING, 'Y', 30, 6))
rotor_parts.append(torus("Rotor_Band_Front", (0, -0.66, 0), HUB_RADIUS + 0.03, 0.11,
                         M_BRASS, C_MOVING, 'Y', 30, 6))
rotor_parts.append(cone("Rotor_Spinner", (0, -1.75, 0), 2.10, 0.06, 1.8, M_WARM, C_MOVING, 'Y', 30))
for ang in (0, 120, 240):
    rotor_parts.extend(blade("Rotor_Blade_%d" % ang, ang, C_MOVING))
    a = math.radians(ang)
    rad = Vector((math.cos(a), 0.0, math.sin(a)))
    tan = Vector((-math.sin(a), 0.0, math.cos(a)))
    rotor_parts.append(box_basis("Rotor_Clamp_%d" % ang, rad * (HUB_RADIUS - 0.15), tan,
                                 Vector((0, 1, 0)), (1.05, 0.55, 0.95), M_WARM, C_MOVING))
rotor = join(rotor_parts, "WindMill_Rotor", C_MOVING)
shade_flat(rotor)
set_origin(rotor, (0, 0, 0))
rotor.location = HUB


def anemometer():
    parts = []
    parts.append(cyl("Anemometer_Axle", (0, 0, 0), 0.055, 0.60, M_DARK, C_MOVING, verts=10))
    for i in range(3):
        a = 2.0 * math.pi * i / 3.0
        d = Vector((math.cos(a), math.sin(a), 0.0))
        p = d * 0.80
        parts.append(bar("Anemometer_Arm" + str(i), (0, 0, 0), p, 0.03, M_BRASS, C_MOVING, verts=6))
        parts.append(sphere("Anemometer_Cup" + str(i), p + d * 0.15, 0.16,
                            M_WARM, C_MOVING, scale=(1.0, 0.55, 1.0), segments=10, rings=6))
    parts.append(cone("Anemometer_Cap", (0, 0, 0.32), 0.10, 0.0, 0.20, M_BRASS, C_MOVING, verts=10))
    obj = join(parts, "WindMill_Anemometer", C_MOVING)
    shade_flat(obj)
    set_origin(obj, (0, 0, 0))
    obj.location = (0.0, 2.7, 30.05)
    return obj


anemo = anemometer()

# =====================================================================
# finalize, UV, export
# =====================================================================

body = join(static_parts, "WindMill_Tower_Body", C_TOWER)
shade_flat(body)

for obj in (body, rotor, anemo):
    _select_only(obj)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.015)
    bpy.ops.object.mode_set(mode='OBJECT')

for obj in bpy.data.objects:
    if obj.type == 'MESH':
        obj.data.validate()

bpy.context.view_layer.update()
mins = Vector((1e9, 1e9, 1e9))
maxs = Vector((-1e9, -1e9, -1e9))
tris = 0
for obj in (body, rotor, anemo):
    for corner in obj.bound_box:
        w = obj.matrix_world @ Vector(corner)
        mins = Vector((min(mins[i], w[i]) for i in range(3)))
        maxs = Vector((max(maxs[i], w[i]) for i in range(3)))
    obj.data.calc_loop_triangles()
    tris += len(obj.data.loop_triangles)

print("T-WINDMILL01v3 bounds min", tuple(round(v, 3) for v in mins),
      "max", tuple(round(v, 3) for v in maxs))
print("T-WINDMILL01v3 size", tuple(round(maxs[i] - mins[i], 3) for i in range(3)), "tris", tris)
print("T-WINDMILL01v3 rotor diameter", ROTOR_TIP * 2.0, "tower height", TOWER_Z1 - TOWER_Z0)
print("T-WINDMILL01v3 objects:", [o.name for o in (body, rotor, anemo)])

out_dir = "/work/windmill_v3"
if not os.path.isdir(out_dir):
    os.makedirs(out_dir)
blend_path = os.path.join(out_dir, "WindMill_Mega.blend")
fbx_path = os.path.join(out_dir, "WindMill_Mega.fbx")
bpy.ops.wm.save_as_mainfile(filepath=blend_path)

bpy.ops.object.select_all(action='DESELECT')
for obj in (body, rotor, anemo):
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

