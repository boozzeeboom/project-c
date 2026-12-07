# T-WINDMILL01 — Wind Turbine Mill: hybrid Bavarian mill / modern wind turbine.
# Steampunk + dieselpunk, meters, Z-up, front = -Y.
# Static body, rotor and anemometer are separate mesh objects with their own
# pivots so Unity can animate them without rebuilding the model.

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

TAG = "WindMill"

TOWER_Z0 = 1.2
TOWER_Z1 = 21.6
R_BOTTOM = 6.15
R_TOP = 4.25
BRICK_TOP = 14.4
CATWALK_Z = 13.45
HUB = Vector((0.0, -10.9, 23.9))
BLADE_TIP = 8.9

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
C_MARK = col("99_MARKERS")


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


# Placeholder colours; Unity assigns the project's procedural Shader Graph
# materials by these names.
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


def _finish(obj, name, material, collection, rotation=None):
    obj.name = name
    if rotation is not None:
        obj.rotation_euler = rotation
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
    if basis is not None:
        obj.rotation_mode = 'QUATERNION'
        obj.rotation_quaternion = basis
    return _finish(obj, name, material, collection, rotation)


def box_basis(name, center, x_axis, y_axis, size, material, collection):
    x = Vector(x_axis).normalized()
    y = Vector(y_axis).normalized()
    z = x.cross(y).normalized()
    m = Matrix((x, y, z)).transposed()
    q = m.to_quaternion()
    return box(name, center, size, material, collection, basis=q)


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


def torus(name, loc, major, minor, material, collection, axis='Z', major_seg=32, minor_seg=8):
    bpy.ops.mesh.primitive_torus_add(location=loc, major_radius=major, minor_radius=minor,
                                     major_segments=major_seg, minor_segments=minor_seg)
    obj = bpy.context.object
    rot = None
    if axis == 'Y':
        rot = (math.pi / 2.0, 0.0, 0.0)
    elif axis == 'X':
        rot = (0.0, math.pi / 2.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def sphere(name, loc, radius, material, collection, scale=(1, 1, 1), segments=16, rings=8):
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


def face_point(angle_deg, z, tangent_offset=0.0, outward=0.0):
    a = math.radians(angle_deg)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    t = Vector((-math.sin(a), math.cos(a), 0.0))
    base = n * (apothem(z) + outward)
    return base + t * tangent_offset + Vector((0.0, 0.0, z))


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
    # top and bottom quads
    for i in range(segments):
        j = (i + 1) % segments
        b0, b1 = i, j
        t0, t1 = segments + i, segments + j
        o0, o1 = 2 * segments + i, 2 * segments + j
        ot0, ot1 = 3 * segments + i, 3 * segments + j
        # bottom annulus, top annulus, inner wall, outer wall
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


def hull(name, sections, material, collection, sides=10):
    verts = []
    for (y, w, h, zc) in sections:
        for i in range(sides):
            a = 2.0 * math.pi * i / sides
            x = 0.5 * w * math.cos(a)
            z = zc + 0.5 * h * math.sin(a)
            verts.append((x, y, z))
    faces = []
    for s in range(len(sections) - 1):
        for i in range(sides):
            j = (i + 1) % sides
            a0 = s * sides + i
            a1 = s * sides + j
            b0 = (s + 1) * sides + i
            b1 = (s + 1) * sides + j
            faces.append((a0, a1, b1, b0))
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


def window_rect(angle, z, width, height, material_frame=M_WARM, shutters=True,
                lit=False, porthole=False, collection=C_WINDOWS, tag="", offset=0.0):
    a = math.radians(angle)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    t = Vector((-math.sin(a), math.cos(a), 0.0))
    surf = apothem(z)
    center = n * surf + t * offset + Vector((0, 0, z))
    parts = []
    if porthole:
        parts.append(disc("Porthole_Rim" + tag, center + n * 0.06, n, 0.52, 0.16, M_BRASS, collection))
        parts.append(disc("Porthole_Cap" + tag, center + n * 0.12, n, 0.46, 0.10, material_frame, collection))
        parts.append(disc("Porthole_Glass" + tag, center + n * 0.19, n, 0.36, 0.06,
                          M_GLASS_AMBER if lit else M_GLASS, collection))
        if lit:
            parts.append(disc("Porthole_Glow" + tag, center + n * 0.15, n, 0.30, 0.02, M_LIGHT_WARM, collection))
        for i in range(8):
            aa = math.pi * 2.0 * i / 8.0
            p = center + n * 0.15 + (t * math.cos(aa) + Vector((0, 0, 1)) * math.sin(aa)) * 0.44
            parts.append(sphere("Porthole_Rivet" + tag + str(i), p, 0.045, M_BRASS, collection,
                                segments=8, rings=4))
        return join(parts, "Porthole" + tag, collection)

    # recessed glass and frame
    parts.append(box("Window_Glass" + tag, center + n * 0.03, (width, 0.06, height), M_GLASS, collection,
                     basis=n.to_track_quat('Y', 'Z')))
    if lit:
        parts.append(box("Window_Glow" + tag, center + n * 0.005, (width * 0.72, 0.03, height * 0.72),
                         M_LIGHT_WARM, collection, basis=n.to_track_quat('Y', 'Z')))
    frame = 0.12
    parts.append(box("Window_FrameL" + tag, center + t * (-width * 0.5) + n * 0.10,
                     (frame, 0.20, height + 0.2), material_frame, collection,
                     basis=n.to_track_quat('Y', 'Z')))
    parts.append(box("Window_FrameR" + tag, center + t * (width * 0.5) + n * 0.10,
                     (frame, 0.20, height + 0.2), material_frame, collection,
                     basis=n.to_track_quat('Y', 'Z')))
    parts.append(box("Window_FrameT" + tag, center + Vector((0, 0, height * 0.5)) + n * 0.10,
                     (width + 0.2, 0.20, frame), material_frame, collection,
                     basis=n.to_track_quat('Y', 'Z')))
    parts.append(box("Window_FrameB" + tag, center + Vector((0, 0, -height * 0.5)) + n * 0.10,
                     (width + 0.2, 0.20, frame), material_frame, collection,
                     basis=n.to_track_quat('Y', 'Z')))
    # heavy lintel and sill
    parts.append(box("Window_Sill" + tag, center + Vector((0, 0, -height * 0.5 - 0.14)) + n * 0.16,
                     (width + 0.7, 0.46, 0.16), M_CONCRETE, collection,
                     basis=n.to_track_quat('Y', 'Z')))
    parts.append(box("Window_Lintel" + tag, center + Vector((0, 0, height * 0.5 + 0.16)) + n * 0.14,
                     (width + 0.55, 0.38, 0.22), M_CONCRETE, collection,
                     basis=n.to_track_quat('Y', 'Z')))
    if shutters:
        for side in (-1, 1):
            hinge = center + t * (side * (width * 0.5 + 0.16)) + n * 0.12
            rot = math.radians(18.0 * side)
            xt = t * math.cos(rot) + n * math.sin(rot)
            yt = -t * math.sin(rot) + n * math.cos(rot)
            parts.append(box_basis("Window_Shutter" + tag + ("L" if side < 0 else "R"),
                                   hinge + xt * (width * 0.28), xt, yt,
                                   (width * 0.56, 0.07, height * 0.94), M_WOOD, collection))
    return join(parts, "Window" + tag, collection)


def ladder(angle, z0, z1, tangent_offset, collection=C_DETAIL, tag=""):
    a = math.radians(angle)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    t = Vector((-math.sin(a), math.cos(a), 0.0))
    parts = []
    for side in (-1, 1):
        pts = []
        for z in (z0, z1):
            pts.append(n * (apothem(z) + 0.28) + t * (tangent_offset + side * 0.28) + Vector((0, 0, z)))
        parts.append(beam("Ladder_Rail" + tag + str(side), pts[0], pts[1], 0.07, 0.07, M_DARK, collection))
    z = z0
    i = 0
    while z <= z1:
        p0 = n * (apothem(z) + 0.31) + t * (tangent_offset - 0.28) + Vector((0, 0, z))
        p1 = n * (apothem(z) + 0.31) + t * (tangent_offset + 0.28) + Vector((0, 0, z))
        parts.append(beam("Ladder_Rung" + tag + str(i), p0, p1, 0.045, 0.05, M_RUST, collection))
        z += 0.42
        i += 1
    return join(parts, "Ladder" + tag, collection)


def pipe_run(points, radius, material, collection, tag=""):
    parts = []
    for i in range(len(points) - 1):
        parts.append(bar("Pipe" + tag + str(i), points[i], points[i + 1], radius, material, collection, verts=10))
        if i > 0:
            parts.append(sphere("Pipe_Elbow" + tag + str(i), points[i], radius * 1.25, material, collection,
                                segments=10, rings=6))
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
        parts.append(bar("Cable" + tag + str(i), pts[i], pts[i + 1], radius, material, collection, verts=6))
    return join(parts, "CableRun" + tag, collection)


def gear_flat(name, center, radius, thickness, teeth, tooth_len, tooth_w, material, collection,
              axis='Z', tag=""):
    parts = []
    center = Vector(center)
    if axis == 'Z':
        parts.append(torus(name + "_Ring", center, radius, thickness, material, collection,
                           axis='Z', major_seg=40, minor_seg=6))
        for i in range(teeth):
            aa = 2.0 * math.pi * i / teeth
            rad = Vector((math.cos(aa), math.sin(aa), 0.0))
            tan = Vector((-math.sin(aa), math.cos(aa), 0.0))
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


def rivet_line(name, a, b, count, radius, material, collection):
    a = Vector(a)
    b = Vector(b)
    parts = []
    for i in range(count):
        k = (i + 0.5) / count if count > 0 else 0.5
        parts.append(sphere(name + str(i), a.lerp(b, k), radius, material, collection, segments=8, rings=4))
    return join(parts, name, collection)


# =====================================================================
# 00 — ground, plinth, buttresses, base door
# =====================================================================

S(oct_frustum("Concrete_Pad", 0.0, 0.34, 7.55, 7.45, M_CONCRETE, C_BASE))
S(oct_frustum("Brick_Plinth", 0.34, 1.2, 7.15, 6.98, M_BRICK, C_BASE))
S(oct_ring("Plinth_Steel_Toe", 0.40, 6.95, 7.26, 0.16, M_RUST, C_BASE))
S(oct_ring("Plinth_Cornice", 1.18, 6.75, 7.28, 0.22, M_BRASS, C_BASE))

# steps
for i, (z, y) in enumerate(((0.12, -7.75), (0.24, -7.55), (0.36, -7.35))):
    S(box("Step" + str(i), (0.0, y, z), (5.4, 0.55, z * 2.0), M_CONCRETE, C_BASE))

# corner buttresses on the diagonal faces
for ang in (45, 135, 225, 315):
    a = math.radians(ang)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    t = Vector((-math.sin(a), math.cos(a), 0.0))
    p0 = n * (apothem(1.2) + 0.02) + Vector((0, 0, 1.2))
    p1 = n * (apothem(6.2) + 0.02) + Vector((0, 0, 6.2))
    S(beam("Buttress" + str(ang), p0, p1, 1.15, 0.8, M_BRICK, C_BASE))
    S(box_basis("Buttress_Cap" + str(ang), p1 + n * 0.1, t, n, (1.25, 0.9, 0.28), M_CONCRETE, C_BASE))

# heavy arched-ish door: rectangular iron double door with stone surround
door_angle = 270.0
door_z = 2.55
door_w = 3.0
door_h = 2.75
doors = []
door_c = face_point(door_angle, door_z, 0.0, 0.06)
na = Vector((math.cos(math.radians(door_angle)), math.sin(math.radians(door_angle)), 0.0))
ta = Vector((-math.sin(math.radians(door_angle)), math.cos(math.radians(door_angle)), 0.0))
doors.append(box_basis("Door_Panel", door_c, ta, na, (door_w, 0.14, door_h), M_DARK, C_DETAIL))
doors.append(box("Door_Seam", door_c + na * 0.08, (0.06, 0.04, door_h * 0.92), M_BRASS, C_DETAIL,
                 basis=na.to_track_quat('Y', 'Z')))
for side in (-1, 1):
    doors.append(box("Door_Handle" + str(side), door_c + ta * (side * 0.45) + na * 0.12 +
                     Vector((0, 0, 0.1)), (0.08, 0.24, 0.08), M_BRASS, C_DETAIL,
                     basis=na.to_track_quat('Y', 'Z')))
    doors.append(torus("Door_HandleRing" + str(side), door_c + ta * (side * 0.45) + na * 0.17,
                       0.16, 0.035, M_BRASS, C_DETAIL, axis='Y'))
for side in (-1, 1):
    doors.append(box("Door_Jamb" + str(side), door_c + ta * (side * (door_w * 0.5 + 0.22)),
                     (0.4, 0.4, door_h + 0.55), M_CONCRETE, C_DETAIL,
                     basis=na.to_track_quat('Y', 'Z')))
doors.append(box("Door_Lintel", door_c + Vector((0, 0, door_h * 0.5 + 0.28)) + na * 0.04,
                 (door_w + 1.2, 0.48, 0.36), M_CONCRETE, C_DETAIL,
                 basis=na.to_track_quat('Y', 'Z')))
doors.append(box("Door_Sill", door_c + Vector((0, 0, -door_h * 0.5 - 0.12)) + na * 0.1,
                 (door_w + 1.0, 0.55, 0.2), M_CONCRETE, C_DETAIL,
                 basis=na.to_track_quat('Y', 'Z')))
# pediment
for side in (-1, 1):
    p0 = face_point(door_angle, door_h + 1.1, 0.0, 0.16)
    p1 = face_point(door_angle, door_h + 0.45, side * (door_w * 0.75 + 0.55), 0.16)
    doors.append(beam("Door_Pediment" + str(side), p0, p1, 0.36, 0.34, M_BRICK_RED, C_DETAIL))
# door rivets
for side in (-1, 1):
    a = face_point(door_angle, door_z - 1.05, side * (door_w * 0.43), 0.12)
    b = face_point(door_angle, door_z + 1.05, side * (door_w * 0.43), 0.12)
    doors.append(rivet_line("Door_Rivets" + str(side), a, b, 7, 0.05, M_BRASS, C_DETAIL))
doors.append(box("Door_Sign", face_point(door_angle, door_h + 0.72, 0.0, 0.22),
                 (1.7, 0.05, 0.46), M_BRASS, C_DETAIL,
                 basis=na.to_track_quat('Y', 'Z')))
S(join(doors, "Main_Door", C_DETAIL))

# warning lamp above the door
lamp_c = face_point(door_angle, door_h + 1.55, 0.0, 0.36)
S(box("Lamp_Bracket", lamp_c + na * 0.12, (0.12, 0.4, 0.12), M_DARK, C_DETAIL))
S(sphere("Door_Lamp", lamp_c + na * 0.28, 0.16, M_LIGHT, C_DETAIL, segments=12, rings=6))

# =====================================================================
# 10 — tower shell, cornices, timber framing
# =====================================================================

S(oct_frustum("Tower_Brick", TOWER_Z0, BRICK_TOP, tower_r(TOWER_Z0), tower_r(BRICK_TOP),
              M_BRICK, C_TOWER))
S(oct_frustum("Tower_Steel", BRICK_TOP, TOWER_Z1, tower_r(BRICK_TOP), tower_r(TOWER_Z1),
              M_PATINA, C_TOWER))

for level_z in (4.2, 7.2, 10.2, 13.2, 16.2, 19.2):
    mat = M_BRASS if level_z in (13.2, 19.2) else (M_DARK if level_z > BRICK_TOP else M_RUST)
    S(oct_ring("Tower_Band_" + str(level_z), level_z, tower_r(level_z) - 0.02,
               tower_r(level_z) + 0.16, 0.20, mat, C_TOWER))
S(oct_ring("Tower_Cornice_Brick", BRICK_TOP, tower_r(BRICK_TOP) - 0.02,
           tower_r(BRICK_TOP) + 0.26, 0.34, M_BRASS, C_TOWER))

# timber framing on the brick body
timber = []
for ang in (0, 45, 90, 135, 180, 225, 270, 315):
    face_w = 2.0 * apothem(7.0) * math.tan(math.pi / 8.0)
    if ang == 270:
        offsets = [(-face_w * 0.50, 1.45), (face_w * 0.50, 1.45),
                   (-face_w * 0.18, 4.45), (face_w * 0.18, 4.45)]
    elif ang in (0, 90, 180):
        offsets = [(-face_w * 0.50, 1.45), (face_w * 0.50, 1.45)]
    else:
        offsets = [(-face_w * 0.50, 1.45), (-face_w * 0.18, 1.45),
                   (face_w * 0.18, 1.45), (face_w * 0.50, 1.45)]
    for off, z0 in offsets:
        a = face_point(ang, z0, off, 0.14)
        b = face_point(ang, BRICK_TOP - 0.3, off, 0.14)
        timber.append(beam("Timber_V_%d_%.2f" % (ang, off), a, b, 0.16, 0.14, M_WOOD, C_TIMBER))
    # X-braces only on the four diagonal faces, away from windows
    if ang in (45, 135, 225, 315):
        for fz in (4.2, 7.2, 10.2):
            lo = fz + 0.25
            hi = fz + 2.75
            a = face_point(ang, lo, -face_w * 0.38, 0.15)
            b = face_point(ang, hi, face_w * 0.38, 0.15)
            timber.append(beam("Timber_D1_%d_%d" % (ang, int(fz)), a, b, 0.14, 0.12, M_WOOD, C_TIMBER))
            a = face_point(ang, lo, face_w * 0.38, 0.15)
            b = face_point(ang, hi, -face_w * 0.38, 0.15)
            timber.append(beam("Timber_D2_%d_%d" % (ang, int(fz)), a, b, 0.14, 0.12, M_WOOD, C_TIMBER))
S(join(timber, "Timber_Frame", C_TIMBER))

# =====================================================================
# 30 — windows
# =====================================================================

window_sets = []
floor_centers = [2.7, 5.7, 8.7, 11.7, 14.7, 17.7, 20.4]
for i, z in enumerate(floor_centers):
    if i < 5:
        fw = 2.0 * apothem(z) * math.tan(math.pi / 8.0)
        if i > 0:
            window_sets.append(window_rect(270, z, 1.05, 1.65, M_WARM, False, (i % 2 == 0), False,
                                           C_WINDOWS, "_F_%d_L" % i, offset=-fw * 0.31))
            window_sets.append(window_rect(270, z, 1.05, 1.65, M_WARM, False, (i % 2 == 1), False,
                                           C_WINDOWS, "_F_%d_R" % i, offset=fw * 0.31))
        window_sets.append(window_rect(90, z, 1.0, 1.55, M_DARK, True, (i % 2 == 1), False,
                                       C_WINDOWS, "_B_%d" % i))
        side = 180 if i % 2 == 0 else 0
        window_sets.append(window_rect(side, z, 0.95, 1.5, M_WARM, True, (i % 3 == 0), False,
                                       C_WINDOWS, "_S_%d" % i))
    else:
        window_sets.append(window_rect(270, z, 1.0, 1.0, M_DARK, False, (i % 2 == 1), True,
                                       C_WINDOWS, "_F_%d" % i))
        window_sets.append(window_rect(90, z, 1.0, 1.0, M_DARK, False, False, True,
                                       C_WINDOWS, "_B_%d" % i))
        window_sets.append(window_rect(0, z, 1.0, 1.0, M_DARK, False, False, True,
                                       C_WINDOWS, "_R_%d" % i))
        window_sets.append(window_rect(180, z, 1.0, 1.0, M_DARK, False, True, True,
                                       C_WINDOWS, "_L_%d" % i))
for w in window_sets:
    S(w)

# =====================================================================
# 40 — catwalk, railing, supports, lamps
# =====================================================================

cat_inner = tower_r(CATWALK_Z) + 0.05
cat_outer = cat_inner + 1.35
S(oct_ring("Catwalk_Deck", CATWALK_Z, cat_inner, cat_outer, 0.18, M_DARK, C_GALLERY))
for ang in (0, 45, 90, 135, 180, 225, 270, 315):
    a = math.radians(ang)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    t = Vector((-math.sin(a), math.cos(a), 0.0))
    p = n * (cat_inner + 0.68) + Vector((0, 0, CATWALK_Z + 0.12))
    S(box_basis("Catwalk_Plank_%d" % ang, p, t, n, (1.5, 1.05, 0.06), M_WOOD_OCHRE, C_GALLERY))

railing_pts = []
for i in range(16):
    a = 2.0 * math.pi * i / 16.0
    railing_pts.append(Vector((math.cos(a), math.sin(a), 0.0)) * (cat_outer - 0.12))
railing = []
for i, p in enumerate(railing_pts):
    top = p + Vector((0, 0, CATWALK_Z + 1.05))
    bottom = p + Vector((0, 0, CATWALK_Z + 0.02))
    railing.append(beam("Rail_Post_%d" % i, bottom, top, 0.08, 0.08, M_DARK, C_GALLERY))
    if i % 4 == 0:
        railing.append(sphere("Rail_Cap_%d" % i, top + Vector((0, 0, 0.05)), 0.11, M_BRASS, C_GALLERY,
                              segments=10, rings=5))
for level in (0.52, 1.02):
    for i, p in enumerate(railing_pts):
        q = railing_pts[(i + 1) % len(railing_pts)]
        railing.append(beam("Rail_%d_%d" % (int(level * 10), i),
                            p + Vector((0, 0, CATWALK_Z + level)),
                            q + Vector((0, 0, CATWALK_Z + level)),
                            0.055, 0.055, M_DARK, C_GALLERY))
# diagonal supports
for ang in (22.5, 67.5, 112.5, 157.5, 202.5, 247.5, 292.5, 337.5):
    p0 = face_point(ang, CATWALK_Z + 0.02, 0.0, 1.28)
    p1 = face_point(ang, CATWALK_Z - 1.75, 0.0, 0.08)
    railing.append(beam("Catwalk_Support_%.1f" % ang, p0, p1, 0.12, 0.12, M_DARK, C_GALLERY))
S(join(railing, "Catwalk_Railing", C_GALLERY))

for ang in (45, 135, 225, 315):
    a = math.radians(ang)
    n = Vector((math.cos(a), math.sin(a), 0.0))
    p = n * (cat_outer - 0.25) + Vector((0, 0, CATWALK_Z + 1.15))
    S(box("Catwalk_Lamp_Bracket_%d" % ang, p, (0.16, 0.4, 0.16), M_DARK, C_GALLERY,
          basis=n.to_track_quat('Y', 'Z')))
    S(sphere("Catwalk_Lamp_%d" % ang, p + n * 0.22, 0.14, M_LIGHT_WARM, C_GALLERY,
             segments=12, rings=6))

# =====================================================================
# 50 — crown, yaw gear, roof cap, finial, weather vane
# =====================================================================

S(oct_ring("Yaw_Deck", 21.75, tower_r(TOWER_Z1) - 0.1, tower_r(TOWER_Z1) + 0.85, 0.38, M_DARK, C_CROWN))
S(gear_flat("Yaw_Gear", (0, 0, 22.16), 4.35, 0.18, 44, 0.30, 0.20, M_BRASS, C_CROWN,
            axis='Z', tag="Yaw"))
S(oct_frustum("Crown_Drum", 22.34, 23.0, 4.32, 4.46, M_PATINA, C_CROWN))
S(oct_frustum("Roof_Cone", 23.0, 26.6, 4.78, 0.28, M_COPPER, C_CROWN))
S(oct_ring("Roof_Eave", 23.02, 4.48, 4.86, 0.18, M_BRASS, C_CROWN))
for ang in (22.5, 67.5, 112.5, 157.5, 202.5, 247.5, 292.5, 337.5):
    a = math.radians(ang)
    p0 = Vector((math.cos(a) * 4.72, math.sin(a) * 4.72, 23.08))
    p1 = Vector((math.cos(a) * 0.34, math.sin(a) * 0.34, 26.55))
    S(bar("Roof_Rib_%.1f" % ang, p0, p1, 0.07, M_BRASS, C_CROWN, verts=8))
S(cyl("Roof_Finial_Mast", (0, 0, 26.85), 0.10, 1.0, M_BRASS, C_CROWN, verts=12))
S(sphere("Roof_Finial_Ball", (0, 0, 27.40), 0.22, M_BRASS, C_CROWN, segments=16, rings=8))
S(cone("Roof_Finial_Spike", (0, 0, 28.15), 0.09, 0.0, 1.3, M_BRASS, C_CROWN, verts=10))
# weather vane arrow
S(bar("Vane_Shaft", (-1.25, 0, 27.78), (1.25, 0, 27.78), 0.055, M_BRASS, C_DETAIL, verts=8))
S(cone("Vane_Tip", (1.42, 0, 27.78), 0.24, 0.0, 0.5, M_BRASS, C_DETAIL, axis='X', verts=10))
for side in (-1, 1):
    S(box("Vane_Fin" + str(side), (-0.92, side * 0.22, 27.78), (0.7, 0.04, 0.34), M_BRASS, C_DETAIL))

# =====================================================================
# 60 — nacelle, front gear, exhausts, gauges
# =====================================================================

sections = [
    (-3.6, 3.9, 2.85, 23.45),
    (-5.0, 3.95, 2.95, 23.45),
    (-6.5, 3.65, 2.75, 23.42),
    (-8.2, 2.95, 2.30, 23.38),
    (-9.7, 2.00, 1.60, 23.34),
]
S(hull("Nacelle_Hull", sections, M_PATINA, C_NACELLE, sides=12))

# top spine and side hatches
S(box("Nacelle_Spine", (0.0, -6.45, 24.76), (0.42, 5.6, 0.24), M_WARM, C_NACELLE))
for side in (-1, 1):
    for k, y in enumerate((-4.7, -6.0, -7.4, -8.7)):
        x = side * (1.92 - 0.12 * k)
        S(box("Nacelle_Hatch_%d_%d" % (side, k), (x, y, 23.45), (0.06, 1.05, 0.95),
              M_WARM, C_NACELLE))
        S(rivet_line("Nacelle_Hatch_Rivets_%d_%d" % (side, k),
                     (x + side * 0.05, y - 0.42, 23.0), (x + side * 0.05, y - 0.42, 23.9),
                     4, 0.035, M_DARK, C_NACELLE))
# side vents
for side in (-1, 1):
    S(box("Nacelle_Vent_%d" % side, (side * 1.86, -5.55, 23.15), (0.08, 1.35, 0.85),
          M_DARK, C_NACELLE))
    for k in range(5):
        S(box("Nacelle_Vent_Slat_%d_%d" % (side, k), (side * 1.92, -5.55,
                                                      22.85 + k * 0.15),
              (0.06, 1.15, 0.055), M_RUST, C_NACELLE))

# front gear ring behind the hub
S(gear_flat("Rotor_Gear", (0, -10.16, HUB.z), 1.38, 0.16, 24, 0.26, 0.18, M_BRASS, C_NACELLE,
            axis='Y', tag="Rotor"))
S(cyl("Rotor_Hub_Guard", (0, -10.05, HUB.z), 1.28, 0.30, M_DARK, C_NACELLE, axis='Y', verts=28))

# exhaust stacks
for side in (-1, 1):
    x = side * 0.95
    S(cyl("Exhaust_Stack_%d" % side, (x, -4.85, 26.15), 0.22, 2.3, M_DARK, C_NACELLE, verts=18))
    S(cone("Exhaust_Cap_%d" % side, (x, -4.85, 27.36), 0.36, 0.05, 0.32, M_RUST, C_NACELLE, verts=18))
    S(torus("Exhaust_Band_%d" % side, (x, -4.85, 25.95), 0.235, 0.045, M_BRASS, C_NACELLE,
            axis='Z', major_seg=18, minor_seg=6))
    S(torus("Exhaust_Band2_%d" % side, (x, -4.85, 26.75), 0.225, 0.04, M_BRASS, C_NACELLE,
            axis='Z', major_seg=18, minor_seg=6))
    S(bar("Exhaust_Brace_%d" % side, (x, -5.2, 25.3), (x * 1.4, -4.4, 24.9), 0.05, M_RUST, C_NACELLE))

# gauges on the sides
for side in (-1, 1):
    c = Vector((side * 1.99, -7.25, 23.78))
    n = Vector((side, 0, 0))
    S(disc("Gauge_Rim_%d" % side, c, n, 0.23, 0.12, M_BRASS, C_NACELLE))
    S(disc("Gauge_Face_%d" % side, c + n * 0.07, n, 0.19, 0.05, M_GLASS_AMBER, C_NACELLE))
    S(box("Gauge_Needle_%d" % side, c + n * 0.11 + Vector((0, 0.02, 0.03)),
          (0.035, 0.03, 0.16), M_DARK, C_NACELLE, basis=n.to_track_quat('Y', 'Z')))

# warning beacon
S(sphere("Nacelle_Beacon", (0, -9.75, 24.45), 0.13, M_LIGHT, C_NACELLE, segments=12, rings=6))
S(box("Nacelle_Beacon_Bracket", (0, -9.7, 24.25), (0.16, 0.16, 0.3), M_DARK, C_NACELLE))

# rivet strips along the hull
S(rivet_line("Nacelle_Rivets_L", (-1.8, -4.1, 24.2), (-1.0, -9.4, 24.1), 14, 0.04, M_DARK, C_NACELLE))
S(rivet_line("Nacelle_Rivets_R", (1.8, -4.1, 24.2), (1.0, -9.4, 24.1), 14, 0.04, M_DARK, C_NACELLE))

# =====================================================================
# 70/80 — back annex, generator, stacks, transformer, pipes, cables
# =====================================================================

S(box("Annex_Body", (0.0, 6.65, 4.15), (9.0, 5.6, 7.7), M_BRICK, C_BASE))
S(box("Annex_Belt", (0.0, 6.65, 5.85), (9.15, 5.72, 0.22), M_BRASS, C_BASE))
S(box("Annex_Plinth", (0.0, 6.65, 0.55), (9.35, 5.9, 0.9), M_CONCRETE, C_BASE))
# gable roof: two slopes along X
for side in (-1, 1):
    p0 = Vector((0.0, 6.65 + side * 3.05, 7.55))
    p1 = Vector((0.0, 6.65, 8.85))
    S(beam("Annex_Roof_%d" % side, p0, p1, 9.7, 0.28, M_BRICK_RED, C_BASE))
S(beam("Annex_Ridge", (-4.85, 6.65, 8.9), (4.85, 6.65, 8.9), 0.22, 0.22, M_BRASS, C_BASE))
# roof vents and chimney
for x in (-2.4, 2.4):
    S(cyl("Annex_Vent_" + str(x), (x, 7.6, 9.3), 0.26, 0.8, M_RUST, C_BASE, verts=16))
    S(cone("Annex_Vent_Cap_" + str(x), (x, 7.6, 9.78), 0.4, 0.04, 0.26, M_DARK, C_BASE, verts=16))
S(cyl("Annex_Chimney", (-3.4, 8.6, 9.6), 0.38, 2.4, M_BRICK_RED, C_BASE, verts=16))
S(cone("Annex_Chimney_Cap", (-3.4, 8.6, 10.9), 0.5, 0.12, 0.36, M_RUST, C_BASE, verts=16))

# generator drum outside the +X side
S(cyl("Generator_Drum", (5.35, 6.6, 3.6), 1.05, 2.6, M_DARK, C_ELECTRIC, axis='X', verts=24))
for i in range(6):
    S(torus("Generator_Fin_%d" % i, (5.35 + (i - 2.5) * 0.42, 6.6, 3.6), 1.08, 0.055,
            M_RUST, C_ELECTRIC, axis='X', major_seg=24, minor_seg=6))
S(disc("Generator_End", (6.7, 6.6, 3.6), (1, 0, 0), 0.75, 0.10, M_BRASS, C_ELECTRIC))
S(box("Generator_Canopy", (5.35, 6.6, 5.05), (3.0, 2.8, 0.22), M_PATINA, C_ELECTRIC))
for side in (-1, 1):
    S(beam("Generator_Canopy_Strut_%d" % side,
           (5.35 + side * 1.3, 5.4, 5.0), (5.35 + side * 1.3, 7.8, 5.0),
           0.08, 0.08, M_DARK, C_ELECTRIC))
for px in (4.05, 6.65):
    for py in (5.45, 7.75):
        S(beam("Generator_Canopy_Post_%.1f_%.1f" % (px, py),
               (px, py, 4.45), (px, py, 4.98), 0.07, 0.07, M_DARK, C_ELECTRIC))

# annex windows (warm lit shop room)
for x in (-2.4, 0.0, 2.4):
    c = Vector((x, 9.48, 5.15))
    S(box("Annex_Window_Glass_%.1f" % x, c, (1.5, 0.06, 1.1), M_GLASS_AMBER, C_WINDOWS))
    S(box("Annex_Window_Glow_%.1f" % x, c + Vector((0, -0.04, 0)), (1.32, 0.03, 0.9),
          M_LIGHT_WARM, C_WINDOWS))
    S(box("Annex_Window_FrameT_%.1f" % x, c + Vector((0, 0.04, 0.62)), (1.75, 0.18, 0.12),
          M_DARK, C_WINDOWS))
    S(box("Annex_Window_FrameB_%.1f" % x, c + Vector((0, 0.04, -0.62)), (1.75, 0.18, 0.12),
          M_DARK, C_WINDOWS))
    S(box("Annex_Window_FrameL_%.1f" % x, c + Vector((-0.8, 0.04, 0)), (0.12, 0.18, 1.3),
          M_DARK, C_WINDOWS))
    S(box("Annex_Window_FrameR_%.1f" % x, c + Vector((0.8, 0.04, 0)), (0.12, 0.18, 1.3),
          M_DARK, C_WINDOWS))
    S(box("Annex_Window_Mullion_%.1f" % x, c + Vector((0, 0.08, 0)), (0.08, 0.1, 1.12),
          M_DARK, C_WINDOWS))

# annex door on +X side
door_x = 4.53
S(box("Annex_Door", (door_x, 6.5, 2.2), (0.12, 1.3, 2.4), M_DARK, C_DETAIL))
S(box("Annex_Door_Frame", (door_x + 0.06, 6.5, 2.2), (0.06, 1.55, 2.62), M_CONCRETE, C_DETAIL))
S(sphere("Annex_Door_Handle", (door_x + 0.16, 6.0, 2.1), 0.08, M_BRASS, C_DETAIL, segments=10, rings=5))

# two big stacks from the generator roof into the tower
for side in (-1, 1):
    x = side * 2.9
    S(cyl("Mill_Stack_%d" % side, (x, 7.55, 10.9), 0.42, 4.0, M_DARK, C_ELECTRIC, verts=20))
    S(cone("Mill_Stack_Cap_%d" % side, (x, 7.55, 13.02), 0.62, 0.1, 0.42, M_RUST, C_ELECTRIC, verts=20))
    S(torus("Mill_Stack_Band_%d" % side, (x, 7.55, 9.4), 0.45, 0.06, M_BRASS, C_ELECTRIC,
            axis='Z', major_seg=20, minor_seg=6))
    S(torus("Mill_Stack_Band2_%d" % side, (x, 7.55, 11.6), 0.44, 0.06, M_BRASS, C_ELECTRIC,
            axis='Z', major_seg=20, minor_seg=6))

# copper pipe run on the back/left, into the brick body
pipe_pts = [
    Vector((-4.6, 7.3, 9.0)),
    Vector((-5.6, 6.4, 10.5)),
    Vector((-5.65, 5.0, 12.8)),
    Vector((-5.4, 3.0, 15.6)),
    Vector((-4.7, 1.5, 18.0)),
    Vector((-4.0, 0.6, 20.4)),
]
S(pipe_run(pipe_pts, 0.12, M_COPPER, C_ELECTRIC, "_Main"))
for i, z in enumerate((11.0, 15.6, 19.4)):
    c = pipe_pts[2] if i == 0 else (pipe_pts[3] if i == 1 else pipe_pts[4])
    S(torus("Pipe_Valve_%d" % i, c, 0.22, 0.05, M_BRASS, C_ELECTRIC, axis='Y', major_seg=16, minor_seg=6))
    S(bar("Pipe_Valve_Handle_%d" % i, c + Vector((-0.3, 0, 0)), c + Vector((0.3, 0, 0)),
          0.045, M_BRASS, C_ELECTRIC))

# transformer outside, on its own concrete pad, with ceramic insulators
S(box("Transformer_Pad", (7.1, 5.2, 0.22), (2.8, 2.3, 0.44), M_CONCRETE, C_ELECTRIC))
S(box("Transformer_Cabinet", (7.1, 5.2, 2.05), (2.3, 1.8, 3.4), M_DARK, C_ELECTRIC))
S(box("Transformer_Top", (7.1, 5.2, 3.9), (2.55, 2.0, 0.22), M_RUST, C_ELECTRIC))
for i in range(6):
    x = 6.3 + (i % 3) * 0.8
    y = 4.7 + (i // 3) * 1.0
    S(cyl("Transformer_Insulator_%d" % i, (x, y, 4.35), 0.13, 0.7, M_CERAMIC, C_ELECTRIC, verts=12))
    S(torus("Transformer_Insulator_Rim_%d" % i, (x, y, 4.35), 0.145, 0.03, M_BRASS, C_ELECTRIC,
            axis='Z', major_seg=12, minor_seg=5))
S(box("Transformer_Stripe", (5.93, 5.2, 2.05), (0.05, 1.5, 0.3), M_SAFETY, C_ELECTRIC))

# cables: transformer to tower, nacelle rear to tower side
S(cable((7.1, 5.2, 4.4), (5.82, 3.8, 8.8), 1.4, 0.045, M_RUBBER, C_ELECTRIC, "_T1", 14))
S(cable((6.9, 4.6, 4.4), (5.55, 2.6, 9.2), 1.6, 0.045, M_RUBBER, C_ELECTRIC, "_T2", 14))
S(cable((1.1, -4.1, 24.3), (5.7, 2.6, 9.4), 1.1, 0.035, M_RUBBER, C_ELECTRIC, "_N1", 18))
S(cable((-1.1, -4.1, 24.3), (-5.5, 2.4, 8.9), 1.4, 0.035, M_RUBBER, C_ELECTRIC, "_N2", 18))

# ladders: annex roof -> catwalk and catwalk -> crown
S(ladder(90, 8.85, CATWALK_Z + 0.1, 1.15, C_DETAIL, "_Low"))
S(ladder(90, CATWALK_Z + 0.1, 21.8, 1.15, C_DETAIL, "_High"))

# ground cable trench and warning apron
S(box("Cable_Trench", (6.0, 3.5, 0.40), (4.0, 0.5, 0.08), M_RUBBER, C_ELECTRIC))
for i in range(4):
    S(box("Apron_Stripe_%d" % i, (-5.4 + i * 1.1, -8.1, 0.42), (0.55, 2.6, 0.05),
          M_SAFETY, C_DETAIL))

# =====================================================================
# 90 — rotor (separate) and anemometer (separate)
# =====================================================================


def blade(name, angle_deg, collection):
    stations = [
        (1.15, 1.55, 0.50, 24.0),
        (2.10, 1.70, 0.44, 20.0),
        (3.20, 1.50, 0.36, 15.0),
        (4.50, 1.20, 0.27, 10.0),
        (5.80, 0.90, 0.19, 6.0),
        (7.10, 0.62, 0.13, 3.0),
        (8.20, 0.40, 0.08, 1.0),
        (8.90, 0.18, 0.05, 0.0),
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
            p = Vector((xr, yr, r))
            ring.append(rot @ p)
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
            a0 = s * n + i
            a1 = s * n + j
            b0 = (s + 1) * n + i
            b1 = (s + 1) * n + j
            faces.append((a0, a1, b1, b0))
            if s == 0:
                face_mats.append(0)      # tarred root
            elif s >= len(rings) - 2:
                face_mats.append(2)      # safety tip
            else:
                face_mats.append(1)      # patina skin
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
    # brass leading edge
    le_pts = []
    for (r, c, t, twist) in stations:
        tw = math.radians(twist)
        x = -0.50 * c
        y = 0.0
        xr = x * math.cos(tw) - y * math.sin(tw)
        yr = x * math.sin(tw) + y * math.cos(tw)
        le_pts.append(rot @ Vector((xr, yr, r)))
    for i in range(len(le_pts) - 1):
        parts.append(bar(name + "_LE" + str(i), le_pts[i], le_pts[i + 1], 0.055,
                         M_BRASS, collection, verts=8))
    # sail ribs on the inner third, front face
    for r in (2.15, 3.15, 4.15):
        c = 1.55
        t = 0.50
        tw = math.radians(20.0)
        p0 = rot @ Vector((-0.5 * c, -0.45 * t, r))
        p1 = rot @ Vector((0.5 * c, -0.45 * t, r))
        parts.append(bar(name + "_Rib" + str(r), p0, p1, 0.035, M_BRASS, collection, verts=6))
    return parts


rotor_parts = []
rotor_parts.append(cyl("Rotor_Hub", (0, 0, 0), 1.15, 1.55, M_BRASS, C_MOVING, axis='Y', verts=28))
rotor_parts.append(cone("Rotor_Spinner", (0, -1.15, 0), 1.12, 0.05, 1.55, M_WARM, C_MOVING,
                        axis='Y', verts=28))
rotor_parts.append(torus("Rotor_Band_Front", (0, -0.70, 0), 1.12, 0.07, M_DARK, C_MOVING,
                         axis='Y', major_seg=28, minor_seg=6))
rotor_parts.append(torus("Rotor_Band_Back", (0, 0.68, 0), 1.18, 0.08, M_DARK, C_MOVING,
                         axis='Y', major_seg=28, minor_seg=6))
for ang in (0, 120, 240):
    rotor_parts.extend(blade("Rotor_Blade_%d" % ang, ang, C_MOVING))
rotor = join(rotor_parts, "WindMill_Rotor", C_MOVING)
shade_flat(rotor)
set_origin(rotor, (0, 0, 0))
rotor.location = HUB


def anemometer():
    parts = []
    c = Vector((0, 0, 0))
    parts.append(cyl("Anemometer_Mast", c, 0.06, 0.55, M_DARK, C_MOVING, verts=10))
    for i in range(3):
        a = 2.0 * math.pi * i / 3.0
        d = Vector((math.cos(a), math.sin(a), 0.0))
        p = d * 0.62
        parts.append(bar("Anemometer_Arm" + str(i), c, p, 0.025, M_BRASS, C_MOVING, verts=6))
        parts.append(sphere("Anemometer_Cup" + str(i), p + d * 0.12, 0.13,
                            M_WARM, C_MOVING, scale=(1.0, 0.55, 1.0), segments=10, rings=6))
    parts.append(cone("Anemometer_Cap", (0, 0, 0.32), 0.10, 0.0, 0.22, M_BRASS, C_MOVING, verts=10))
    obj = join(parts, "WindMill_Anemometer", C_MOVING)
    shade_flat(obj)
    set_origin(obj, (0, 0, 0))
    obj.location = (0.0, 2.2, 27.15)
    return obj


anemo = anemometer()

# =====================================================================
# finalize body, UVs, export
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

print("T-WINDMILL01 bounds min", tuple(round(v, 3) for v in mins), "max", tuple(round(v, 3) for v in maxs))
print("T-WINDMILL01 size", tuple(round(maxs[i] - mins[i], 3) for i in range(3)), "tris", tris)
print("T-WINDMILL01 objects:", [o.name for o in (body, rotor, anemo)])
print("T-WINDMILL01 materials:", sorted(m.name for m in bpy.data.materials))

out_dir = "/work/windmill_out"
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
