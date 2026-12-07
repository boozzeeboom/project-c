# T-WINDMILL01 v2 — Wind Turbine Mill: hybrid Bavarian mill / modern wind turbine.
# Steampunk + dieselpunk, meters, Z-up, front = -Y.
# Rebuild focused on composition: large rotor, no floating greebles, every static
# detail is sunk into its mounting surface, moving parts clear the body.

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

TAG = "WindMill"

TOWER_Z0 = 1.4
TOWER_Z1 = 24.0
R_BOTTOM = 6.6
R_TOP = 4.1
BRICK_TOP = 15.6
CATWALK_Z = 14.6
HUB = Vector((0.0, -13.0, 26.9))
ROTOR_TIP = 14.5
HUB_RADIUS = 1.8
BEARING_RADIUS = 1.9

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
C_NACELLE = col("60_NACELLE")
C_DETAIL = col("70_DETAILS")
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


def hull(name, sections, material, collection, sides=12):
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
    obj.data.materials.append(material)
    shade_flat(obj)
    return obj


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
    n = face_normal(angle)
    t = face_tangent(angle)
    parts = []
    # glass, frame, sill and lintel all bite into the wall and each other
    parts.append(attach_box("Window_Glass" + tag, angle, z, tangent, width, 0.06, height,
                            M_GLASS, collection, sink=0.03))
    if lit:
        parts.append(attach_box("Window_Glow" + tag, angle, z, tangent,
                                width * 0.72, 0.05, height * 0.72, M_LIGHT_WARM, collection, sink=0.02))
    frame = 0.12
    parts.append(attach_box("Window_FrameL" + tag, angle, z, tangent - width * 0.5,
                            frame, 0.20, height + 0.2, material_frame, collection))
    parts.append(attach_box("Window_FrameR" + tag, angle, z, tangent + width * 0.5,
                            frame, 0.20, height + 0.2, material_frame, collection))
    parts.append(attach_box("Window_FrameT" + tag, angle, z + height * 0.5, tangent,
                            width + 0.2, 0.20, frame, material_frame, collection))
    parts.append(attach_box("Window_FrameB" + tag, angle, z - height * 0.5, tangent,
                            width + 0.2, 0.20, frame, material_frame, collection))
    parts.append(attach_box("Window_Sill" + tag, angle, z - height * 0.5 - 0.10, tangent,
                            width + 0.6, 0.34, 0.16, M_CONCRETE, collection, sink=0.06))
    parts.append(attach_box("Window_Lintel" + tag, angle, z + height * 0.5 + 0.12, tangent,
                            width + 0.5, 0.30, 0.20, M_CONCRETE, collection, sink=0.06))
    return join(parts, "Window" + tag, collection)


def porthole(angle, z, tangent, radius, lit, collection=C_WINDOWS, tag=""):
    n = face_normal(angle)
    center = face_point(angle, z, tangent, 0.07)
    parts = []
    parts.append(disc("Porthole_Rim" + tag, center, n, radius + 0.10, 0.18, M_BRASS, collection))
    parts.append(disc("Porthole_Glass" + tag, center + n * 0.11, n, radius, 0.06,
                      M_GLASS_AMBER if lit else M_GLASS, collection))
    if lit:
        parts.append(disc("Porthole_Glow" + tag, center + n * 0.075, n, radius * 0.82, 0.03,
                          M_LIGHT_WARM, collection))
    for i in range(8):
        aa = 2.0 * math.pi * i / 8.0
        p = center + n * 0.09 + (face_tangent(angle) * math.cos(aa) +
                                 Vector((0, 0, 1)) * math.sin(aa)) * (radius + 0.06)
        parts.append(sphere("Porthole_Rivet" + tag + str(i), p, 0.045, M_BRASS, collection,
                            segments=8, rings=4))
    return join(parts, "Porthole" + tag, collection)


def ladder(angle, z0, z1, tangent, collection=C_DETAIL, tag=""):
    n = face_normal(angle)
    t = face_tangent(angle)
    parts = []
    for side in (-1, 1):
        p0 = face_point(angle, z0, tangent + side * 0.30, 0.24)
        p1 = face_point(angle, z1, tangent + side * 0.30, 0.24)
        parts.append(beam("Ladder_Rail" + tag + str(side), p0, p1, 0.07, 0.07, M_DARK, collection))
    z = z0 + 0.20
    i = 0
    while z <= z1 - 0.1:
        p0 = face_point(angle, z, tangent - 0.30, 0.28)
        p1 = face_point(angle, z, tangent + 0.30, 0.28)
        parts.append(beam("Ladder_Rung" + tag + str(i), p0, p1, 0.045, 0.05, M_RUST, collection))
        z += 0.42
        i += 1
    # brackets tie the rails to the wall
    for zz in (z0 + 1.0, (z0 + z1) * 0.5, z1 - 1.0):
        for side in (-1, 1):
            a = face_point(angle, zz, tangent + side * 0.30, 0.02)
            b = face_point(angle, zz, tangent + side * 0.30, 0.24)
            parts.append(beam("Ladder_Bracket" + tag + str(zz) + str(side), a, b,
                              0.08, 0.08, M_DARK, collection))
    return join(parts, "Ladder" + tag, collection)


def pipe_run(points, radius, material, collection, tag=""):
    parts = []
    for i in range(len(points) - 1):
        parts.append(bar("Pipe" + tag + str(i), points[i], points[i + 1], radius, material,
                         collection, verts=10))
        if i > 0:
            parts.append(sphere("Pipe_Elbow" + tag + str(i), points[i], radius * 1.30,
                                material, collection, segments=10, rings=6))
    return join(parts, "PipeRun" + tag, collection)


def cable(a, b, sag, radius, material, collection, tag="", segments=14):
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
                           axis='Z', major_seg=40, minor_seg=6))
        for i in range(teeth):
            aa = 2.0 * math.pi * i / teeth
            rad = Vector((math.cos(aa), math.sin(aa), 0.0))
            parts.append(box_basis(name + "_Tooth" + str(i), center + rad * (radius + tooth_len * 0.5),
                                   rad, Vector((0, 0, 1)),
                                   (tooth_len, thickness * 1.9, tooth_w), material, collection))
    else:
        parts.append(torus(name + "_Ring", center, radius, thickness, material, collection,
                           axis='Y', major_seg=40, minor_seg=6))
        for i in range(teeth):
            aa = 2.0 * math.pi * i / teeth
            rad = Vector((math.cos(aa), 0.0, math.sin(aa)))
            parts.append(box_basis(name + "_Tooth" + str(i), center + rad * (radius + tooth_len * 0.5),
                                   rad, Vector((0, 1, 0)),
                                   (tooth_len, tooth_w, thickness * 1.9), material, collection))
    return join(parts, name, collection)


# =====================================================================
# 00 — ground, plinth, base door
# =====================================================================

S(oct_frustum("Concrete_Pad", 0.0, 0.30, 9.4, 9.3, M_CONCRETE, C_BASE))
S(oct_frustum("Brick_Plinth", 0.30, TOWER_Z0, 7.3, 7.15, M_BRICK, C_BASE))
S(oct_ring("Plinth_Steel_Toe", 0.42, 7.05, 7.38, 0.18, M_RUST, C_BASE))
S(oct_ring("Plinth_Cornice", TOWER_Z0 - 0.10, 6.85, 7.40, 0.26, M_BRASS, C_BASE))

for i, (z, y) in enumerate(((0.12, -8.0), (0.24, -7.8), (0.36, -7.6))):
    S(box("Step" + str(i), (0.0, y, z), (5.6, 0.55, z * 2.0), M_CONCRETE, C_BASE))

for ang in (45, 135, 225, 315):
    a = math.radians(ang)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    p0 = n * (apothem(TOWER_Z0) + 0.02) + Vector((0, 0, TOWER_Z0))
    p1 = n * (apothem(6.8) + 0.02) + Vector((0, 0, 6.8))
    S(beam("Buttress" + str(ang), p0, p1, 1.15, 0.85, M_BRICK, C_BASE))
    S(box("Buttress_Cap" + str(ang), p1 + n * 0.12, (1.25, 0.95, 0.3), M_CONCRETE, C_BASE))

# heavy door, sunk into the brick
door_angle = 270.0
door_z = 2.75
door_w = 3.2
door_h = 2.9
doors = []
doors.append(attach_box("Door_Panel", door_angle, door_z, 0.0, door_w, 0.16, door_h,
                        M_DARK, C_DETAIL, sink=0.05))
n = face_normal(door_angle)
t = face_tangent(door_angle)
door_front = face_point(door_angle, door_z, 0.0, 0.16 * 0.5 - 0.05 + 0.02)
doors.append(box("Door_Seam", door_front, (0.06, 0.04, door_h * 0.9), M_BRASS, C_DETAIL,
                 basis=n.to_track_quat('Y', 'Z')))
for side in (-1, 1):
    doors.append(torus("Door_Handle" + str(side), door_front + t * (side * 0.42) + n * 0.02,
                       0.16, 0.04, M_BRASS, C_DETAIL, axis='Y'))
    doors.append(attach_box("Door_Jamb" + str(side), door_angle, door_z, side * (door_w * 0.5 + 0.18),
                            0.36, 0.42, door_h + 0.5, M_CONCRETE, C_DETAIL, sink=0.10))
for i in range(7):
    zz = door_z - door_h * 0.4 + i * (door_h * 0.8 / 6.0)
    for side in (-1, 1):
        p = face_point(door_angle, zz, side * (door_w * 0.40), 0.14)
        doors.append(sphere("Door_Rivet%d_%d" % (i, side), p, 0.05, M_BRASS, C_DETAIL,
                            segments=8, rings=4))
doors.append(attach_box("Door_Lintel", door_angle, door_z + door_h * 0.5 + 0.22, 0.0,
                        door_w + 1.0, 0.50, 0.40, M_CONCRETE, C_DETAIL, sink=0.12))
doors.append(attach_box("Door_Sill", door_angle, door_z - door_h * 0.5 - 0.10, 0.0,
                        door_w + 0.8, 0.55, 0.20, M_CONCRETE, C_DETAIL, sink=0.10))
for side in (-1, 1):
    p0 = face_point(door_angle, door_z + door_h * 0.5 + 0.40, 0.0, 0.16)
    p1 = face_point(door_angle, door_z + door_h * 0.5 + 0.95, side * (door_w * 0.78 + 0.45), 0.16)
    doors.append(beam("Door_Pediment" + str(side), p0, p1, 0.34, 0.34, M_BRICK_RED, C_DETAIL))
doors.append(attach_box("Door_Sign", door_angle, door_z + door_h * 0.32, 0.0,
                        1.7, 0.07, 0.42, M_BRASS, C_DETAIL, sink=0.00))
S(join(doors, "Main_Door", C_DETAIL))

# lamp on a bracket above the door
lamp_base = face_point(door_angle, door_z + door_h * 0.5 + 1.55, 0.0, 0.0)
S(beam("Door_Lamp_Bracket", lamp_base, lamp_base + n * 0.45, 0.12, 0.12, M_DARK, C_DETAIL))
S(sphere("Door_Lamp", lamp_base + n * 0.42, 0.16, M_LIGHT, C_DETAIL, segments=12, rings=6))

# =====================================================================
# 10 — tower shell and bands
# =====================================================================

S(oct_frustum("Tower_Brick", TOWER_Z0, BRICK_TOP, tower_r(TOWER_Z0), tower_r(BRICK_TOP),
              M_BRICK, C_TOWER))
S(oct_frustum("Tower_Steel", BRICK_TOP, TOWER_Z1, tower_r(BRICK_TOP), tower_r(TOWER_Z1),
              M_PATINA, C_TOWER))
S(oct_frustum("Tower_TopCap", TOWER_Z1 - 0.30, TOWER_Z1 + 0.10, tower_r(TOWER_Z1) - 0.1,
              tower_r(TOWER_Z1) - 0.1, M_DARK, C_TOWER))

for level_z in (4.6, 7.8, 11.0, 14.2, 17.4, 20.6, 24.0):
    mat = M_BRASS if level_z in (14.2, 24.0) else (M_DARK if level_z > BRICK_TOP else M_RUST)
    S(oct_ring("Tower_Band_" + str(level_z), level_z, tower_r(level_z) - 0.15,
               tower_r(level_z) + 0.15, 0.24, mat, C_TOWER))
S(oct_ring("Tower_Cornice", BRICK_TOP, tower_r(BRICK_TOP) - 0.15,
           tower_r(BRICK_TOP) + 0.28, 0.36, M_BRASS, C_TOWER))

# =====================================================================
# 20 — timber framing, attached to the wall
# =====================================================================

timber = []
for ang in (0, 45, 90, 135, 180, 225, 270, 315):
    # two slanted edge posts follow the taper
    for side in (-1, 1):
        z0 = TOWER_Z0 + 0.05
        z1 = BRICK_TOP - 0.25
        off0 = side * face_width(z0) * 0.46
        off1 = side * face_width(z1) * 0.46
        a = face_point(ang, z0, off0, 0.0)
        b = face_point(ang, z1, off1, 0.0)
        timber.append(beam("Timber_V_%d_%d" % (ang, side), a, b, 0.17, 0.16, M_WOOD, C_TIMBER))
    # X braces only on diagonal faces, between the edge posts
    if ang in (45, 135, 225, 315):
        for fz in (4.6, 7.8, 11.0):
            zlo = fz + 0.30
            zhi = fz + 2.90
            for sign in (-1, 1):
                a = face_point(ang, zlo, -sign * face_width(zlo) * 0.40, 0.0)
                b = face_point(ang, zhi, sign * face_width(zhi) * 0.40, 0.0)
                timber.append(beam("Timber_X_%d_%d_%d" % (ang, int(fz), sign), a, b,
                                   0.15, 0.14, M_WOOD, C_TIMBER))
S(join(timber, "Timber_Frame", C_TIMBER))

# =====================================================================
# 30 — windows and portholes
# =====================================================================

window_sets = []
floor_z = [3.0, 6.2, 9.4, 12.6, 15.8, 19.0, 21.9]
for i, z in enumerate(floor_z):
    fw = face_width(z)
    if i < 5:
        if i > 0:
            window_sets.append(window_rect(270, z, 1.1, 1.8, -fw * 0.24, M_WARM,
                                           i % 2 == 0, C_WINDOWS, "_F_%d_L" % i))
            window_sets.append(window_rect(270, z, 1.1, 1.8, fw * 0.24, M_WARM,
                                           i % 2 == 1, C_WINDOWS, "_F_%d_R" % i))
        window_sets.append(window_rect(90, z, 1.0, 1.7, 0.0, M_DARK, i % 2 == 1,
                                       C_WINDOWS, "_B_%d" % i))
        side = 180 if i % 2 == 0 else 0
        window_sets.append(window_rect(side, z, 1.0, 1.7, 0.0, M_WARM, i % 3 == 0,
                                       C_WINDOWS, "_S_%d" % i))
    else:
        for side in (-1, 1):
            window_sets.append(porthole(270, z, side * fw * 0.24, 0.52, i % 2 == 1,
                                        C_WINDOWS, "_F_%d_%d" % (i, side)))
        window_sets.append(porthole(90, z, 0.0, 0.52, False, C_WINDOWS, "_B_%d" % i))
        window_sets.append(porthole(0, z, 0.0, 0.52, i % 2 == 1, C_WINDOWS, "_R_%d" % i))
        window_sets.append(porthole(180, z, 0.0, 0.52, False, C_WINDOWS, "_L_%d" % i))
for w in window_sets:
    S(w)

# =====================================================================
# 40 — catwalk, railing, supports, lamps
# =====================================================================

cat_inner = tower_r(CATWALK_Z) - 0.15
cat_outer = tower_r(CATWALK_Z) + 1.45
S(oct_ring("Catwalk_Deck", CATWALK_Z, cat_inner, cat_outer, 0.22, M_DARK, C_GALLERY))
for ang in (0, 45, 90, 135, 180, 225, 270, 315):
    a = math.radians(ang)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    t = Vector((-math.sin(a), math.cos(a), 0.0))
    p = n * (cat_inner + 0.7) + Vector((0, 0, CATWALK_Z + 0.13))
    S(box_basis("Catwalk_Plank_%d" % ang, p, t, n, (1.55, 1.0, 0.06), M_WOOD_OCHRE, C_GALLERY))

rail_pts = []
for i in range(16):
    a = 2.0 * math.pi * i / 16.0
    rail_pts.append(Vector((math.cos(a), math.sin(a), 0.0)) * (cat_outer - 0.12))
rail = []
for i, p in enumerate(rail_pts):
    bottom = p + Vector((0, 0, CATWALK_Z - 0.12))
    top = p + Vector((0, 0, CATWALK_Z + 1.05))
    rail.append(beam("Rail_Post_%d" % i, bottom, top, 0.08, 0.08, M_DARK, C_GALLERY))
    if i % 4 == 0:
        rail.append(sphere("Rail_Cap_%d" % i, top + Vector((0, 0, 0.05)), 0.11, M_BRASS,
                           C_GALLERY, segments=10, rings=5))
for level in (0.45, 0.98):
    for i, p in enumerate(rail_pts):
        q = rail_pts[(i + 1) % len(rail_pts)]
        rail.append(beam("Rail_%d_%d" % (int(level * 10), i),
                         p + Vector((0, 0, CATWALK_Z + level)),
                         q + Vector((0, 0, CATWALK_Z + level)),
                         0.055, 0.055, M_DARK, C_GALLERY))
for ang in (22.5, 67.5, 112.5, 157.5, 202.5, 247.5, 292.5, 337.5):
    p0 = face_point(ang, CATWALK_Z - 0.10, 0.0, cat_outer - apothem(CATWALK_Z) - 0.02)
    p1 = face_point(ang, CATWALK_Z - 2.0, 0.0, 0.02)
    rail.append(beam("Catwalk_Support_%.1f" % ang, p0, p1, 0.14, 0.14, M_DARK, C_GALLERY))
S(join(rail, "Catwalk_Railing", C_GALLERY))

for ang in (45, 135, 225, 315):
    a = math.radians(ang)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    p = n * (cat_outer - 0.22) + Vector((0, 0, CATWALK_Z + 1.0))
    S(beam("Catwalk_Lamp_Bracket_%d" % ang, p - n * 0.35, p + n * 0.18,
           0.10, 0.10, M_DARK, C_GALLERY))
    S(sphere("Catwalk_Lamp_%d" % ang, p + n * 0.20, 0.14, M_LIGHT_WARM, C_GALLERY,
             segments=12, rings=6))

# =====================================================================
# 50 — crown: top deck, yaw gear, cupola
# =====================================================================

S(oct_ring("Yaw_Deck", 24.25, 3.2, 5.0, 0.36, M_DARK, C_CROWN))
S(gear_flat("Yaw_Gear", (0, 0, 24.55), 4.55, 0.18, 44, 0.30, 0.20, M_BRASS, C_CROWN, 'Z'))
S(oct_frustum("Cupola_Drum", 24.30, 25.40, 2.00, 2.12, M_PATINA, C_CROWN))
S(oct_frustum("Cupola_Roof", 25.40, 29.00, 2.30, 0.18, M_COPPER, C_CROWN))
S(oct_ring("Cupola_Eave", 25.42, 2.05, 2.38, 0.20, M_BRASS, C_CROWN))
for ang in (22.5, 67.5, 112.5, 157.5, 202.5, 247.5, 292.5, 337.5):
    a = math.radians(ang)
    p0 = Vector((math.cos(a) * 2.26, math.sin(a) * 2.26, 25.48))
    p1 = Vector((math.cos(a) * 0.22, math.sin(a) * 0.22, 28.96))
    S(bar("Cupola_Rib_%.1f" % ang, p0, p1, 0.07, M_BRASS, C_CROWN, verts=8))
S(sphere("Cupola_Finial", (0, 0, 29.10), 0.22, M_BRASS, C_CROWN, segments=14, rings=7))
S(cyl("Anemometer_Mast", (0, 0, 29.65), 0.075, 1.30, M_DARK, C_CROWN, verts=12))
S(sphere("Anemometer_Mast_Ball", (0, 0, 29.10), 0.18, M_BRASS, C_CROWN, segments=12, rings=6))

# =====================================================================
# 60 — nacelle and bearing
# =====================================================================

sections = [
    (-3.2, 4.2, 3.1, 26.55),
    (-5.0, 4.4, 3.2, 26.55),
    (-7.0, 4.1, 3.0, 26.55),
    (-9.2, 3.4, 2.6, 26.55),
    (-11.6, 2.4, 1.9, 26.55),
]
S(hull("Nacelle_Hull", sections, M_PATINA, C_NACELLE, sides=14))
S(box("Nacelle_Platform", (0, -7.3, 24.73), (5.2, 10.4, 0.45), M_DARK, C_NACELLE))
S(box("Nacelle_Spine", (0, -6.4, 28.15), (0.5, 5.0, 0.30), M_WARM, C_NACELLE))

for side in (-1, 1):
    for k, y in enumerate((-4.6, -6.2, -7.8, -9.4)):
        x = side * (2.08 - 0.10 * k)
        S(box("Nacelle_Hatch_%d_%d" % (side, k), (x, y, 26.35), (0.09, 1.05, 0.95),
              M_WARM, C_NACELLE))
    S(box("Nacelle_Vent_%d" % side, (side * 2.00, -6.9, 25.85), (0.10, 1.45, 0.80),
          M_DARK, C_NACELLE))
    for k in range(5):
        S(box("Nacelle_Vent_Slat_%d_%d" % (side, k), (side * 2.03, -6.9, 25.52 + k * 0.14),
              (0.06, 1.20, 0.055), M_RUST, C_NACELLE))

# front bearing and static gear ring
S(cyl("Nacelle_Bearing", (0, -11.85, 26.90), BEARING_RADIUS, 1.45, M_DARK, C_NACELLE, 'Y', 30))
S(torus("Nacelle_Bearing_Ring", (0, -12.25, 26.90), BEARING_RADIUS + 0.03, 0.10,
        M_BRASS, C_NACELLE, 'Y', 32, 6))
S(gear_flat("Nacelle_Gear", (0, -12.10, 26.90), 2.05, 0.14, 28, 0.26, 0.18,
            M_BRASS, C_NACELLE, 'Y'))

# exhausts
for side in (-1, 1):
    x = side * 1.05
    S(cyl("Exhaust_Stack_%d" % side, (x, -5.15, 29.00), 0.22, 2.3, M_DARK, C_NACELLE, verts=18))
    S(cone("Exhaust_Cap_%d" % side, (x, -5.15, 30.20), 0.36, 0.05, 0.32, M_RUST, C_NACELLE, verts=18))
    S(torus("Exhaust_Band_%d" % side, (x, -5.15, 28.50), 0.235, 0.045, M_BRASS,
            C_NACELLE, 'Z', 18, 6))
    S(torus("Exhaust_Band2_%d" % side, (x, -5.15, 29.55), 0.225, 0.04, M_BRASS,
            C_NACELLE, 'Z', 18, 6))

# gauges
for side in (-1, 1):
    c = Vector((side * 2.12, -8.2, 26.55))
    n = Vector((side, 0, 0))
    S(disc("Gauge_Rim_%d" % side, c, n, 0.23, 0.14, M_BRASS, C_NACELLE))
    S(disc("Gauge_Face_%d" % side, c + n * 0.08, n, 0.19, 0.05, M_GLASS_AMBER, C_NACELLE))
    S(box("Gauge_Needle_%d" % side, c + n * 0.12 + Vector((0, 0.03, 0.03)),
          (0.035, 0.03, 0.16), M_DARK, C_NACELLE,
          basis=n.to_track_quat('Y', 'Z')))

S(sphere("Nacelle_Beacon", (0, -11.2, 28.15), 0.13, M_LIGHT, C_NACELLE, segments=12, rings=6))
S(box("Nacelle_Beacon_Bracket", (0, -11.2, 27.95), (0.16, 0.16, 0.3), M_DARK, C_NACELLE))

# copper roof plates on the nacelle top (attached, no floating cap)
for k, (y, w) in enumerate(((-4.4, 4.0), (-6.2, 4.2), (-8.0, 3.6), (-9.6, 2.8))):
    S(box("Nacelle_Roof_%d" % k, (0, y, 28.10), (w, 1.35, 0.16), M_COPPER, C_NACELLE))
    S(bar("Nacelle_Roof_Rib_%d" % k, (-w * 0.5, y, 28.20), (w * 0.5, y, 28.20),
          0.035, M_BRASS, C_NACELLE, verts=6))

# =====================================================================
# 70/80 — annex, generator, stacks, transformer, pipes, cables
# =====================================================================

S(box("Annex_Body", (0.0, 6.65, 4.25), (9.0, 5.6, 7.6), M_BRICK, C_BASE))
S(box("Annex_Belt", (0.0, 6.65, 5.95), (9.15, 5.72, 0.22), M_BRASS, C_BASE))
S(box("Annex_Plinth", (0.0, 6.65, 0.55), (9.35, 5.9, 0.9), M_CONCRETE, C_BASE))
for side in (-1, 1):
    p0 = Vector((0.0, 6.65 + side * 3.05, 7.55))
    p1 = Vector((0.0, 6.65, 8.85))
    S(beam("Annex_Roof_%d" % side, p0, p1, 9.7, 0.28, M_BRICK_RED, C_BASE))
S(beam("Annex_Ridge", (-4.85, 6.65, 8.9), (4.85, 6.65, 8.9), 0.22, 0.22, M_BRASS, C_BASE))
for x in (-2.4, 2.4):
    S(cyl("Annex_Vent_" + str(x), (x, 7.6, 9.25), 0.26, 0.8, M_RUST, C_BASE, verts=16))
    S(cone("Annex_Vent_Cap_" + str(x), (x, 7.6, 9.75), 0.4, 0.04, 0.26, M_DARK, C_BASE, verts=16))

# generator drum half-sunk into the +X annex wall
S(cyl("Generator_Drum", (5.10, 6.6, 3.20), 1.05, 2.4, M_DARK, C_ELECTRIC, 'X', 24))
for i in range(5):
    S(torus("Generator_Fin_%d" % i, (5.10 + (i - 2) * 0.44, 6.6, 3.20), 1.08, 0.055,
            M_RUST, C_ELECTRIC, 'X', 24, 6))
S(disc("Generator_End", (6.30, 6.6, 3.20), (1, 0, 0), 0.75, 0.12, M_BRASS, C_ELECTRIC))
for x in (4.45, 5.75):
    S(box("Generator_Leg_%.2f" % x, (x, 6.6, 1.55), (0.22, 0.55, 2.4), M_DARK, C_ELECTRIC))

# lit annex windows and side door
for x in (-2.4, 0.0, 2.4):
    c = Vector((x, 9.48, 5.15))
    S(box("Annex_Window_Glass_%.1f" % x, c, (1.5, 0.07, 1.1), M_GLASS_AMBER, C_WINDOWS))
    S(box("Annex_Window_Glow_%.1f" % x, c + Vector((0, -0.035, 0)), (1.32, 0.04, 0.9),
          M_LIGHT_WARM, C_WINDOWS))
    S(box("Annex_Window_FrameT_%.1f" % x, c + Vector((0, 0.03, 0.62)), (1.75, 0.18, 0.12),
          M_DARK, C_WINDOWS))
    S(box("Annex_Window_FrameB_%.1f" % x, c + Vector((0, 0.03, -0.62)), (1.75, 0.18, 0.12),
          M_DARK, C_WINDOWS))
    S(box("Annex_Window_FrameL_%.1f" % x, c + Vector((-0.8, 0.03, 0)), (0.12, 0.18, 1.3),
          M_DARK, C_WINDOWS))
    S(box("Annex_Window_FrameR_%.1f" % x, c + Vector((0.8, 0.03, 0)), (0.12, 0.18, 1.3),
          M_DARK, C_WINDOWS))
S(box("Annex_Door", (4.53, 6.5, 2.2), (0.12, 1.3, 2.4), M_DARK, C_DETAIL))
S(box("Annex_Door_Frame", (4.58, 6.5, 2.2), (0.08, 1.55, 2.62), M_CONCRETE, C_DETAIL))
S(sphere("Annex_Door_Handle", (4.66, 6.0, 2.1), 0.08, M_BRASS, C_DETAIL, segments=10, rings=5))

# two big stacks, bases sunk through the annex roof
for side in (-1, 1):
    x = side * 2.9
    S(cyl("Mill_Stack_%d" % side, (x, 7.55, 10.4), 0.42, 4.6, M_DARK, C_ELECTRIC, verts=20))
    S(cone("Mill_Stack_Cap_%d" % side, (x, 7.55, 12.8), 0.62, 0.1, 0.42, M_RUST, C_ELECTRIC, verts=20))
    S(torus("Mill_Stack_Band_%d" % side, (x, 7.55, 9.2), 0.45, 0.06, M_BRASS,
            C_ELECTRIC, 'Z', 20, 6))
    S(torus("Mill_Stack_Band2_%d" % side, (x, 7.55, 11.4), 0.44, 0.06, M_BRASS,
            C_ELECTRIC, 'Z', 20, 6))

# pipe run on the back-left, centers slightly inside the wall so the pipe is attached
pipe_pts = [
    face_point(135, 9.5, 1.0, 0.06),
    face_point(135, 12.5, 1.0, 0.06),
    face_point(135, 15.5, 1.0, 0.06),
    face_point(135, 18.5, 0.7, 0.06),
    face_point(135, 21.0, 0.3, 0.06),
]
S(pipe_run(pipe_pts, 0.10, M_COPPER, C_ELECTRIC, "_Main"))
for i, p in enumerate(pipe_pts[1:4], 1):
    S(torus("Pipe_Valve_%d" % i, p, 0.18, 0.045, M_BRASS, C_ELECTRIC, 'Y', 16, 6))
    S(bar("Pipe_Valve_Handle_%d" % i, p + Vector((-0.26, 0, 0)), p + Vector((0.26, 0, 0)),
          0.045, M_BRASS, C_ELECTRIC))
for i, p in enumerate(pipe_pts):
    if i in (0, 2, 4):
        S(beam("Pipe_Bracket_%d" % i, p - face_normal(135) * 0.10, p,
               0.10, 0.10, M_DARK, C_ELECTRIC))

# transformer on the big pad, with a low cable duct to the tower
S(box("Transformer_Cabinet", (7.2, 5.0, 2.05), (2.4, 1.8, 3.5), M_DARK, C_ELECTRIC))
S(box("Transformer_Top", (7.2, 5.0, 3.95), (2.65, 2.0, 0.22), M_RUST, C_ELECTRIC))
for i in range(6):
    x = 6.4 + (i % 3) * 0.8
    y = 4.5 + (i // 3) * 1.0
    S(cyl("Transformer_Insulator_%d" % i, (x, y, 4.40), 0.13, 0.75, M_CERAMIC, C_ELECTRIC, verts=12))
    S(torus("Transformer_Insulator_Rim_%d" % i, (x, y, 4.40), 0.145, 0.03, M_BRASS,
            C_ELECTRIC, 'Z', 12, 5))
S(box("Transformer_Stripe", (6.0, 5.0, 2.05), (0.05, 1.5, 0.3), M_SAFETY, C_ELECTRIC))
S(box("Cable_Duct", (5.9, 3.1, 0.45), (4.2, 0.5, 0.18), M_RUBBER, C_ELECTRIC))

# cables end inside the transformer and the tower
S(cable((7.2, 5.0, 4.5), face_point(135, 10.5, 0.0, -0.1), 1.3, 0.045,
        M_RUBBER, C_ELECTRIC, "_T1", 14))
S(cable((6.9, 4.2, 4.4), face_point(135, 8.0, 0.6, -0.1), 1.5, 0.045,
        M_RUBBER, C_ELECTRIC, "_T2", 14))
S(cable((1.1, -4.0, 27.0), face_point(135, 19.0, 0.0, -0.1), 1.2, 0.035,
        M_RUBBER, C_ELECTRIC, "_N1", 18))
S(cable((-1.1, -4.0, 27.0), face_point(225, 18.0, 0.0, -0.1), 1.4, 0.035,
        M_RUBBER, C_ELECTRIC, "_N2", 18))

# ladders: ground -> catwalk, catwalk -> yaw deck
S(ladder(180, TOWER_Z0 + 0.1, CATWALK_Z + 0.1, 1.85, C_DETAIL, "_Low"))
S(ladder(90, CATWALK_Z + 0.1, 24.25, 1.55, C_DETAIL, "_High"))

# painted safety stripes, sunk into the pad
for i in range(4):
    S(box("Apron_Stripe_%d" % i, (-5.4 + i * 1.1, -9.0, 0.315), (0.55, 2.6, 0.05),
          M_SAFETY, C_DETAIL))

# =====================================================================
# 90 — rotor and anemometer (separate objects)
# =====================================================================


def blade(name, angle_deg, collection):
    stations = [
        (1.50, 2.30, 0.65, 22.0),
        (2.60, 2.50, 0.55, 18.0),
        (4.20, 2.20, 0.45, 14.0),
        (6.40, 1.80, 0.34, 10.0),
        (8.80, 1.40, 0.26, 7.0),
        (11.20, 1.00, 0.18, 4.0),
        (13.20, 0.70, 0.12, 2.0),
        (ROTOR_TIP, 0.35, 0.08, 0.0),
    ]
    profile = [
        (-0.50, 0.00),
        (-0.35, 0.45),
        (-0.05, 0.50),
        (0.30, 0.30),
        (0.50, 0.00),
        (0.30, -0.20),
        (-0.05, -0.30),
        (-0.35, -0.35),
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
    n = len(profile)
    for s in range(len(rings) - 1):
        for i in range(n):
            j = (i + 1) % n
            faces.append((s * n + i, s * n + j, (s + 1) * n + j, (s + 1) * n + i))
            face_mats.append(0 if s == 0 else (2 if s >= len(rings) - 2 else 1))
    faces.append(tuple(range(n - 1, -1, -1)))
    face_mats.append(0)
    last = (len(rings) - 1) * n
    faces.append(tuple(range(last, last + n)))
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
    # brass leading edge, sitting on the surface
    le = []
    for (r, c, t, twist) in stations:
        tw = math.radians(twist)
        le.append(rot @ Vector((-0.50 * c, 0.0, r)))
    for i in range(len(le) - 1):
        parts.append(bar(name + "_LE" + str(i), le[i], le[i + 1], 0.07, M_BRASS, collection))
    return parts


rotor_parts = []
rotor_parts.append(cyl("Rotor_Hub", (0, 0, 0), HUB_RADIUS, 1.8, M_BRASS, C_MOVING, 'Y', 30))
rotor_parts.append(cone("Rotor_Spinner", (0, -1.6, 0), 1.65, 0.06, 2.0, M_WARM, C_MOVING, 'Y', 30))
rotor_parts.append(torus("Rotor_Band_Back", (0, 0.82, 0), 1.82, 0.10, M_DARK, C_MOVING,
                         'Y', 30, 6))
rotor_parts.append(torus("Rotor_Band_Front", (0, -0.82, 0), 1.70, 0.08, M_BRASS, C_MOVING,
                         'Y', 30, 6))
for ang in (0, 120, 240):
    rotor_parts.extend(blade("Rotor_Blade_%d" % ang, ang, C_MOVING))
rotor = join(rotor_parts, "WindMill_Rotor", C_MOVING)
shade_flat(rotor)
set_origin(rotor, (0, 0, 0))
rotor.location = HUB


def anemometer():
    parts = []
    parts.append(cyl("Anemometer_Axle", (0, 0, 0), 0.055, 0.55, M_DARK, C_MOVING, verts=10))
    for i in range(3):
        a = 2.0 * math.pi * i / 3.0
        d = Vector((math.cos(a), math.sin(a), 0.0))
        p = d * 0.72
        parts.append(bar("Anemometer_Arm" + str(i), (0, 0, 0), p, 0.025, M_BRASS, C_MOVING, verts=6))
        parts.append(sphere("Anemometer_Cup" + str(i), p + d * 0.13, 0.14,
                            M_WARM, C_MOVING, scale=(1.0, 0.55, 1.0), segments=10, rings=6))
    parts.append(cone("Anemometer_Cap", (0, 0, 0.30), 0.09, 0.0, 0.20, M_BRASS, C_MOVING, verts=10))
    obj = join(parts, "WindMill_Anemometer", C_MOVING)
    shade_flat(obj)
    set_origin(obj, (0, 0, 0))
    obj.location = (0.0, 0.0, 30.10)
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

print("T-WINDMILL01v2 bounds min", tuple(round(v, 3) for v in mins), "max", tuple(round(v, 3) for v in maxs))
print("T-WINDMILL01v2 size", tuple(round(maxs[i] - mins[i], 3) for i in range(3)), "tris", tris)
print("T-WINDMILL01v2 rotor diameter", ROTOR_TIP * 2.0, "tower height", TOWER_Z1 - TOWER_Z0)
print("T-WINDMILL01v2 objects:", [o.name for o in (body, rotor, anemo)])

out_dir = "/work/windmill_v2"
if not os.path.isdir(out_dir):
    os.makedirs(out_dir)
blend_path = os.path.join(out_dir, "WindMill_Mega_v2.blend")
fbx_path = os.path.join(out_dir, "WindMill_Mega_v2.fbx")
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
