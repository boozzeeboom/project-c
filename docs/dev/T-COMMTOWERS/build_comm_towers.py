# T-COMMT10 - 10 communication towers for Project C.
# Blender 4.x, meters, Z-up, front = +Y. Steampunk/dieselpunk mix.
# One tower = one collection with Body, Rotor_* (own pivot), LOD1 and LOD2.

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

OUT = "/work/ctw_out"
TAU = 2.0 * math.pi
scene = bpy.context.scene


def reset_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras,
                  bpy.data.lights, bpy.data.images, bpy.data.curves):
        for item in list(block):
            if item.users == 0:
                block.remove(item)
    for coll in list(bpy.data.collections):
        bpy.data.collections.remove(coll)


reset_scene()
ROOT = bpy.data.collections.new("COMM_TOWERS")
scene.collection.children.link(ROOT)


def col(name, parent=ROOT):
    c = bpy.data.collections.new(name)
    parent.children.link(c)
    return c


def make_mat(name, color, metallic=0.0, roughness=0.6, emission=None, strength=6.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = strength
    m.diffuse_color = (*color, 1.0)
    return m


M = {
    "concrete": make_mat("M_COMMT_Concrete", (0.46, 0.45, 0.41), 0.0, 0.85),
    "oxide": make_mat("M_COMMT_Steel_Oxide", (0.20, 0.29, 0.26), 0.62, 0.52),
    "painted": make_mat("M_COMMT_Steel_Painted", (0.19, 0.27, 0.35), 0.68, 0.46),
    "dark": make_mat("M_COMMT_Steel_Dark", (0.075, 0.09, 0.10), 0.82, 0.50),
    "rust": make_mat("M_COMMT_Iron_Rust", (0.30, 0.15, 0.07), 0.28, 0.82),
    "brass": make_mat("M_COMMT_Brass", (0.64, 0.43, 0.16), 1.0, 0.32),
    "copper": make_mat("M_COMMT_Copper", (0.55, 0.27, 0.13), 1.0, 0.40),
    "bronze": make_mat("M_COMMT_Bronze_Dark", (0.20, 0.13, 0.07), 0.85, 0.48),
    "safety": make_mat("M_COMMT_Safety", (0.82, 0.58, 0.06), 0.35, 0.52),
    "glass": make_mat("M_COMMT_Glass", (0.20, 0.50, 0.48), 0.0, 0.12),
    "glass_amber": make_mat("M_COMMT_Glass_Amber", (0.62, 0.36, 0.10), 0.0, 0.15),
    "lamp_red": make_mat("M_COMMT_Lamp_Red", (0.90, 0.10, 0.06), 0.0, 0.25,
                         (1.0, 0.06, 0.03), 9.0),
    "lamp_amber": make_mat("M_COMMT_Lamp_Amber", (0.95, 0.55, 0.08), 0.0, 0.25,
                           (1.0, 0.45, 0.04), 8.0),
    "lamp_green": make_mat("M_COMMT_Lamp_Green", (0.20, 0.90, 0.35), 0.0, 0.25,
                           (0.12, 1.0, 0.28), 7.0),
    "lamp_cyan": make_mat("M_COMMT_Lamp_Cyan", (0.25, 0.80, 1.0), 0.0, 0.25,
                          (0.18, 0.75, 1.0), 8.0),
    "rubber": make_mat("M_COMMT_Rubber", (0.035, 0.035, 0.04), 0.0, 0.90),
    "canvas": make_mat("M_COMMT_Canvas", (0.52, 0.46, 0.34), 0.0, 0.94),
}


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


def cyl(name, loc, radius, depth, material, collection, axis='Z', verts=20, rotation=None):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc)
    obj = bpy.context.object
    rot = rotation
    if rot is None:
        if axis == 'X':
            rot = (0.0, math.pi / 2.0, 0.0)
        elif axis == 'Y':
            rot = (math.pi / 2.0, 0.0, 0.0)
    return _finish(obj, name, material, collection, rot)


def cone(name, loc, r1, r2, depth, material, collection, verts=20, rotation=None):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2,
                                    depth=depth, location=loc)
    return _finish(bpy.context.object, name, material, collection, rotation)


def sphere(name, loc, radius, material, collection, segs=16, rings=8):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segs, ring_count=rings,
                                         radius=radius, location=loc)
    return _finish(bpy.context.object, name, material, collection)


def torus(name, loc, major, minor, material, collection, axis='Z', rotation=None,
          major_seg=40, minor_seg=5):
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


def bar(name, a, b, radius, material, collection, verts=8):
    a = Vector(a)
    b = Vector(b)
    vec = b - a
    length = vec.length
    if length < 0.001:
        raise RuntimeError("bar: zero length " + name)
    mid = (a + b) * 0.5
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=length, location=mid)
    obj = bpy.context.object
    obj.rotation_euler = vec.to_track_quat('Z', 'Y').to_euler()
    return _finish(obj, name, material, collection)


def join(objs, name, collection=None):
    objs = [o for o in objs if o is not None]
    if not objs:
        raise RuntimeError("join: empty " + name)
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
              axis='Z', verts=48):
    mesh = bpy.data.meshes.new(name)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    bm = bmesh.new()
    y0, y1 = -length * 0.5, length * 0.5
    ro, ri = radius, radius - thickness
    out0, out1, inn0, inn1 = [], [], [], []
    for i in range(verts):
        a = TAU * i / verts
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


def lattice(P, prefix, z0, z1, r0, r1, bays, collection, sides=4, thickness=0.22,
            rot=math.pi / 4.0, mat_key="oxide", brace_thickness=0.13,
            cx=0.0, cy=0.0):
    mat = M[mat_key]
    levels = []
    for b in range(bays + 1):
        t = b / bays
        z = z0 + (z1 - z0) * t
        r = r0 + (r1 - r0) * t
        pts = [(cx + r * math.cos(rot + TAU * s / sides),
                cy + r * math.sin(rot + TAU * s / sides), z) for s in range(sides)]
        levels.append(pts)
    for b in range(bays):
        for s in range(sides):
            P.append(bar(f"{prefix}_Leg_{b:02d}_{s}", levels[b][s], levels[b + 1][s],
                         thickness, mat, collection, verts=6))
        for s in range(sides):
            s2 = (s + 1) % sides
            P.append(bar(f"{prefix}_Ring_{b:02d}_{s}", levels[b][s], levels[b][s2],
                         brace_thickness, mat, collection, verts=5))
            if b % 2 == 0:
                P.append(bar(f"{prefix}_DiagA_{b:02d}_{s}", levels[b][s],
                             levels[b + 1][s2], brace_thickness, mat, collection, verts=5))
            else:
                P.append(bar(f"{prefix}_DiagB_{b:02d}_{s}", levels[b][s2],
                             levels[b + 1][s], brace_thickness, mat, collection, verts=5))
    for s in range(sides):
        s2 = (s + 1) % sides
        P.append(bar(f"{prefix}_TopRing_{s}", levels[-1][s], levels[-1][s2],
                     brace_thickness, mat, collection, verts=5))


def rails_round(P, prefix, z, radius, collection, posts=20, height=1.8, mat_key="safety"):
    mat = M[mat_key]
    for i in range(posts):
        a = TAU * i / posts
        x, y = radius * math.cos(a), radius * math.sin(a)
        P.append(cyl(f"{prefix}_Post_{i}", (x, y, z + height * 0.5), 0.07, height,
                     mat, collection, verts=6))
    P.append(torus(f"{prefix}_RailLow", (0.0, 0.0, z + height * 0.55), radius, 0.06,
                   mat, collection, major_seg=48, minor_seg=4))
    P.append(torus(f"{prefix}_RailHigh", (0.0, 0.0, z + height), radius, 0.06,
                   mat, collection, major_seg=48, minor_seg=4))


def platform_round(P, prefix, z, radius, collection, depth=0.45):
    P.append(cyl(f"{prefix}_Deck", (0.0, 0.0, z), radius, depth, M["dark"], collection,
                 verts=48))
    P.append(torus(f"{prefix}_Trim", (0.0, 0.0, z + depth * 0.5), radius - 0.15, 0.12,
                   M["brass"], collection, major_seg=48, minor_seg=4))
    rails_round(P, prefix, z + depth * 0.5, radius - 0.35, collection)


def rails_square(P, prefix, z, half, collection, height=1.8):
    corners = [(-half, -half), (half, -half), (half, half), (-half, half)]
    for i in range(4):
        a = corners[i]
        b = corners[(i + 1) % 4]
        for k in range(5):
            t = k / 4.0
            x = a[0] + (b[0] - a[0]) * t
            y = a[1] + (b[1] - a[1]) * t
            P.append(cyl(f"{prefix}_Post_{i}_{k}", (x, y, z + height * 0.5), 0.07,
                         height, M["safety"], collection, verts=6))
        P.append(bar(f"{prefix}_Rail_{i}", (a[0], a[1], z + height),
                     (b[0], b[1], z + height), 0.07, M["safety"], collection, verts=6))
        P.append(bar(f"{prefix}_RailMid_{i}", (a[0], a[1], z + height * 0.52),
                     (b[0], b[1], z + height * 0.52), 0.055, M["safety"], collection, verts=6))


def platform_square(P, prefix, z, half, collection, depth=0.45):
    P.append(box(f"{prefix}_Deck", (0.0, 0.0, z), (half * 2.0, half * 2.0, depth),
                 M["dark"], collection))
    P.append(box(f"{prefix}_Rim", (0.0, 0.0, z + depth * 0.5),
                 (half * 2.0 + 0.5, half * 2.0 + 0.5, 0.2), M["brass"], collection))
    rails_square(P, prefix, z + depth * 0.5, half - 0.3, collection)


def ladder(P, prefix, x, y, z0, z1, collection, width=1.0, mat_key="safety"):
    mat = M[mat_key]
    for sx in (-0.5, 0.5):
        P.append(cyl(f"{prefix}_Rail_{sx}", (x + sx * width, y, (z0 + z1) * 0.5),
                     0.07, z1 - z0, mat, collection, verts=6))
    count = max(2, int((z1 - z0) / 1.1))
    for i in range(count + 1):
        z = z0 + (z1 - z0) * i / count
        P.append(cyl(f"{prefix}_Rung_{i}", (x, y, z), 0.05, width, mat, collection,
                     axis='X', verts=6))


def pipe_run(P, prefix, points, radius, collection, mat_key="copper"):
    mat = M[mat_key]
    for i in range(len(points) - 1):
        P.append(bar(f"{prefix}_Pipe_{i}", points[i], points[i + 1], radius, mat,
                     collection, verts=8))
    for i in range(1, len(points) - 1):
        P.append(sphere(f"{prefix}_Elbow_{i}", points[i], radius * 1.15, mat, collection,
                        segs=10, rings=6))


def dish_rot(elev_deg):
    return math.radians(-(90.0 - elev_deg))


def dish_parts(prefix, center, radius, depth, elev_deg, collection, mat_key="painted",
               feed=True):
    cx, cy, cz = center
    rot = dish_rot(elev_deg)
    e = math.radians(elev_deg)
    n = Vector((0.0, math.cos(e), math.sin(e)))
    parts = [paraboloid(prefix + "_Bowl", radius, depth, 0.85, M[mat_key], collection,
                        center, (rot, 0.0, 0.0), rings=7, segs=32)]
    rim_center = Vector((cx, cy, cz)) + n * depth
    parts.append(torus(prefix + "_Rim", tuple(rim_center), radius * 0.99, 0.16,
                       M["brass"], collection, rotation=(rot, 0.0, 0.0),
                       major_seg=40, minor_seg=4))
    if feed:
        feed_center = Vector((cx, cy, cz)) + n * (depth + radius * 0.55)
        parts.append(cone(prefix + "_FeedHorn", tuple(feed_center), 0.45, 1.25, 2.4,
                          M["brass"], collection, rotation=(rot, 0.0, 0.0), verts=12))
        for i in range(3):
            a = TAU * i / 3.0 + 0.3
            local = Vector((radius * 0.62 * math.cos(a),
                            radius * 0.62 * math.sin(a), depth * 0.62))
            local = Matrix.Rotation(rot, 4, 'X') @ local
            rim_pt = Vector((cx, cy, cz)) + local
            parts.append(bar(f"{prefix}_Strut_{i}", tuple(rim_pt), tuple(feed_center),
                             0.10, M["dark"], collection, verts=5))
        parts.append(sphere(prefix + "_FeedTip", tuple(feed_center + n * 0.6), 0.55,
                            M["lamp_green"], collection, segs=10, rings=6))
    return parts


def beacon(P, prefix, loc, collection, mat_key="lamp_red", size=1.0):
    x, y, z = loc
    P.append(cyl(prefix + "_Base", (x, y, z - 0.45 * size), 0.55 * size, 0.5 * size,
                 M["dark"], collection, verts=10))
    P.append(sphere(prefix + "_Lens", (x, y, z + 0.15 * size), 0.55 * size,
                    M[mat_key], collection, segs=14, rings=8))
    P.append(torus(prefix + "_Cage", (x, y, z + 0.15 * size), 0.62 * size, 0.05,
                   M["dark"], collection, major_seg=16, minor_seg=4))
    P.append(cyl(prefix + "_Cap", (x, y, z + 0.85 * size), 0.62 * size, 0.16,
                 M["dark"], collection, verts=10))


def horn(P, prefix, loc, mouth_r, depth, yaw_deg, collection, mat_key="brass"):
    x, y, z = loc
    yaw = math.radians(yaw_deg)
    dx, dy = -math.sin(yaw), math.cos(yaw)
    P.append(cone(prefix + "_Horn", (x, y, z), mouth_r, 0.28, depth, M[mat_key],
                  collection, verts=16, rotation=(-math.pi / 2.0, 0.0, yaw)))
    P.append(torus(prefix + "_Rim", (x + dx * depth * 0.5, y + dy * depth * 0.5, z),
                   mouth_r, 0.10, M["dark"], collection, axis='Y', major_seg=20,
                   minor_seg=4))
    P.append(box(prefix + "_Mount", (x - dx * depth * 0.55, y - dy * depth * 0.55, z),
                 (0.9, 0.9, 0.9),
                 M["dark"], collection))


def fan_unit(prefix, center, radius, collection, blades=6, mat_key="dark"):
    cx, cy, cz = center
    parts = [cyl(prefix + "_Hub", center, radius * 0.20, 1.2, M[mat_key], collection,
                 verts=14)]
    for i in range(blades):
        a = TAU * i / blades
        bx = cx + math.cos(a) * radius * 0.52
        by = cy + math.sin(a) * radius * 0.52
        parts.append(box(f"{prefix}_Blade_{i}", (bx, by, cz),
                         (radius * 0.82, radius * 0.20, 0.22), M[mat_key], collection,
                         rotation=(0.0, 0.0, a)))
    parts.append(torus(prefix + "_Cage", center, radius * 0.95, 0.14, M["brass"],
                       collection, major_seg=24, minor_seg=4))
    obj = join(parts, prefix, collection)
    set_origin(obj, center)
    return obj


def drum_unit(prefix, center, radius, height, collection, mat_key="painted", dipoles=4):
    cx, cy, cz = center
    parts = [cyl(prefix + "_Drum", center, radius, height, M[mat_key], collection,
                 verts=20)]
    parts.append(cyl(prefix + "_Cap", (cx, cy, cz + height * 0.5), radius * 0.55, 0.5,
                     M["brass"], collection, verts=16))
    for i in range(dipoles):
        a = TAU * i / dipoles
        p0 = (cx, cy, cz + height * 0.35)
        p1 = (cx + radius * 1.55 * math.cos(a), cy + radius * 1.55 * math.sin(a),
              cz + height * 0.35)
        parts.append(bar(f"{prefix}_Dipole_{i}", p0, p1, 0.10, M["brass"], collection,
                         verts=5))
        parts.append(sphere(f"{prefix}_Tip_{i}", p1, 0.22, M["lamp_amber"], collection,
                            segs=8, rings=5))
    obj = join(parts, prefix, collection)
    set_origin(obj, center)
    return obj


def anemometer_unit(prefix, center, collection):
    cx, cy, cz = center
    parts = [cyl(prefix + "_Hub", center, 0.25, 0.6, M["brass"], collection, verts=10)]
    for i in range(3):
        a = TAU * i / 3.0
        p1 = (cx + 1.6 * math.cos(a), cy + 1.6 * math.sin(a), cz)
        parts.append(bar(f"{prefix}_Arm_{i}", (cx, cy, cz), p1, 0.07, M["dark"], collection,
                         verts=4))
        parts.append(sphere(f"{prefix}_Cup_{i}", p1, 0.32, M["painted"], collection,
                            segs=10, rings=6))
    obj = join(parts, prefix, collection)
    set_origin(obj, center)
    return obj


def lod2_shell(L2, prefix, collection, base_half, base_h, mast_r0, mast_r1, mast_h,
               top_half, top_h, dish_r=0.0, lamp_key="lamp_red"):
    L2.append(box(prefix + "_L2Base", (0.0, 0.0, base_h * 0.5),
                  (base_half * 2.0, base_half * 2.0, base_h), M["concrete"], collection))
    L2.append(cone(prefix + "_L2Mast", (0.0, 0.0, base_h + mast_h * 0.5), mast_r0, mast_r1,
                   mast_h, M["oxide"], collection, verts=10))
    L2.append(box(prefix + "_L2Top", (0.0, 0.0, base_h + mast_h + top_h * 0.5),
                  (top_half * 2.0, top_half * 2.0, top_h), M["painted"], collection))
    z = base_h + mast_h + top_h
    if dish_r > 0.0:
        L2.append(cyl(prefix + "_L2Dish", (0.0, 0.0, z + dish_r * 0.25), dish_r,
                      dish_r * 0.18, M["painted"], collection, verts=12,
                      rotation=(math.radians(70.0), 0.0, 0.0)))
        z += dish_r * 0.35
    L2.append(sphere(prefix + "_L2Beacon", (0.0, 0.0, z + 0.8), 0.9, M[lamp_key],
                     collection, segs=8, rings=5))


def build_lod1(body, movers, name, collection):
    dups = []
    for o in [body] + movers:
        d = o.copy()
        d.data = o.data.copy()
        collection.objects.link(d)
        dups.append(d)
    l1 = join(dups, name, collection)
    set_origin(l1, (0.0, 0.0, 0.0))
    mod = l1.modifiers.new("Decimate", 'DECIMATE')
    mod.ratio = 0.42
    _select_only(l1)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    return l1


def finish_mesh(obj):
    shade_flat(obj)
    _select_only(obj)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.015)
    bpy.ops.object.mode_set(mode='OBJECT')
    obj.data.validate()


def tri_count(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)


TOWERS = []


def tower_shell(index, name, height, footprint):
    c = col(name)
    t = {
        "index": index,
        "name": name,
        "height": height,
        "footprint": footprint,
        "col": c,
        "body_col": col("00_BODY", c),
        "move_col": col("10_MOVING", c),
        "lod_col": col("80_LOD", c),
    }
    TOWERS.append(t)
    return t


# =====================================================================
# 01 - LATTICE SENTINEL
# =====================================================================
def build_01():
    t = tower_shell(1, "CTW_CommTower_01", 132.0, 44.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(cyl(p + "_Pad", (0, 0, 3.0), 22.0, 6.0, M["rust"], c, verts=8))
    P.append(cyl(p + "_Deck", (0, 0, 6.4), 23.5, 1.2, M["concrete"], c, verts=8))
    P.append(torus(p + "_DeckTrim", (0, 0, 7.0), 22.8, 0.45, M["brass"], c,
                   major_seg=8, minor_seg=5))
    for i in range(8):
        a = TAU * i / 8.0
        x, y = 24.0 * math.cos(a), 24.0 * math.sin(a)
        P.append(box(f"{p}_Anchor_{i}", (x, y, 2.4), (4.2, 4.2, 4.0), M["rust"], c,
                     rotation=(0, 0, a)))
        P.append(cyl(f"{p}_AnchorBolt_{i}", (x, y, 4.9), 0.36, 2.4, M["brass"], c, verts=8))
    P.append(box(p + "_Hut", (0, 15, 11.5), (16, 9, 9), M["concrete"], c))
    P.append(box(p + "_HutRoof", (0, 15, 16.4), (17.2, 10.2, 1.0), M["oxide"], c))
    P.append(box(p + "_HutDoor", (0, 10.45, 10.0), (3.2, 0.25, 5.4), M["dark"], c))
    P.append(box(p + "_HutGlass", (-4.2, 10.4, 13.2), (5.5, 0.2, 1.4), M["glass_amber"], c))
    P.append(cyl(p + "_HutStack", (-5.5, 17.5, 20.0), 0.7, 8.0, M["dark"], c, verts=10))
    P.append(cyl(p + "_HutStackCap", (-5.5, 17.5, 24.2), 1.0, 0.4, M["brass"], c, verts=10))
    for i in range(2):
        P.append(box(f"{p}_Transformer_{i}", (-13.0 + i * 6.0, -12.0, 9.2),
                     (4.5, 3.4, 3.6), M["painted"], c))
        P.append(cyl(f"{p}_TransformerFan_{i}", (-13.0 + i * 6.0, -13.8, 9.2),
                     1.1, 0.5, M["dark"], c, axis='Y', verts=12))

    lattice(P, p + "_Mast", 7.0, 104.0, 12.5, 3.2, 10, c, sides=4, thickness=0.26,
            brace_thickness=0.14)
    platform_round(P, p + "_Plat34", 34.0, 6.2, c)
    platform_round(P, p + "_Plat68", 68.0, 5.2, c)
    platform_square(P, p + "_Plat96", 96.0, 5.2, c)
    ladder(P, p + "_Ladder", 0, 3.2, 7.0, 104.0, c, width=1.1)
    for i in range(4):
        a = TAU * i / 4.0 + 0.8
        P.append(bar(f"{p}_Stay_{i}", (3.2 * math.cos(a), 3.2 * math.sin(a), 96.0),
                     (36.0 * math.cos(a), 36.0 * math.sin(a), 2.0), 0.07, M["dark"], c,
                     verts=4))

    mparts = [cyl(p + "_Spindle", (0, 0, 112.0), 0.9, 18.0, M["dark"], mc, verts=12)]
    mparts.append(torus(p + "_SpindleRing", (0, 0, 104.5), 1.9, 0.22, M["brass"], mc,
                        major_seg=20, minor_seg=4))
    for i, z in enumerate((108.0, 114.0, 120.0)):
        mparts.append(cyl(f"{p}_AntDrum_{i}", (0, 0, z), 1.5 + i * 0.25, 2.4,
                          M["painted"], mc, verts=14))
        for k in range(4):
            a = TAU * k / 4.0
            mparts.append(bar(f"{p}_AntDipole_{i}_{k}", (0, 0, z),
                              ((1.9 + i * 0.3) * math.cos(a),
                               (1.9 + i * 0.3) * math.sin(a), z),
                              0.09, M["brass"], mc, verts=5))
        mparts.append(torus(f"{p}_AntRing_{i}", (0, 0, z + 1.2), 1.9 + i * 0.3, 0.1,
                            M["lamp_amber"], mc, major_seg=16, minor_seg=4))
    mparts.append(box(p + "_AntCross", (0, 0, 122.2), (5.5, 0.5, 0.5), M["safety"], mc))
    mv = join(mparts, p + "_Rotor_AntennaStack", mc)
    set_origin(mv, (0.0, 0.0, 104.0))
    MV.append(mv)
    MV.append(fan_unit(p + "_Rotor_FanA", (5.0, 15.0, 19.0), 2.4, mc))
    MV.append(fan_unit(p + "_Rotor_FanB", (-5.0, 15.0, 19.0), 2.4, mc))
    beacon(P, p + "_Beacon", (0, 0, 126.5), c, "lamp_red", 1.2)
    for z in (34.0, 68.0, 96.0):
        for k in range(2):
            a = TAU * k / 2.0 + 0.4
            P.append(sphere(f"{p}_ObstLamp_{int(z)}_{k}",
                            (6.0 * math.cos(a), 6.0 * math.sin(a), z + 1.9),
                            0.32, M["lamp_amber"], c, segs=8, rings=5))
    P.append(box(p + "_HutLamp", (7.4, 10.35, 12.0), (0.7, 0.25, 0.7), M["lamp_green"], c))
    lod2_shell(L2, p, lc, 24.0, 7.0, 13.0, 2.2, 99.0, 5.0, 8.0, 5.0)
    return t, P, MV, L2


# =====================================================================
# 02 - BOILER RELAY
# =====================================================================
def build_02():
    t = tower_shell(2, "CTW_CommTower_02", 116.0, 52.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(cyl(p + "_Pad", (0, 0, 2.5), 24.0, 5.0, M["concrete"], c, verts=8))
    P.append(cyl(p + "_Boiler", (0, 0, 19.0), 15.0, 30.0, M["oxide"], c, verts=28))
    P.append(cone(p + "_BoilerDome", (0, 0, 37.0), 15.0, 8.0, 6.0, M["rust"], c, verts=28))
    for z in (10.0, 17.0, 24.0, 31.0):
        P.append(torus(f"{p}_BoilerBand_{int(z)}", (0, 0, z), 15.2, 0.36, M["brass"], c,
                       major_seg=32, minor_seg=5))
    for i in range(8):
        a = TAU * i / 8.0
        P.append(box(f"{p}_BoilerRib_{i}", (15.0 * math.cos(a), 15.0 * math.sin(a), 19.0),
                     (0.5, 1.1, 28.0), M["dark"], c, rotation=(0, 0, a)))
    P.append(cyl(p + "_Chimney", (11.0, 9.0, 25.0), 2.4, 50.0, M["rust"], c, verts=16))
    P.append(torus(p + "_ChimneyRing", (11.0, 9.0, 46.0), 2.6, 0.3, M["brass"], c,
                   major_seg=18, minor_seg=4))
    for i in range(4):
        a = TAU * i / 4.0 + 0.3
        P.append(cyl(f"{p}_BoilerFoot_{i}", (13.5 * math.cos(a), 13.5 * math.sin(a), 5.0),
                     1.4, 5.0, M["rust"], c, verts=10))
    P.append(box(p + "_PumpHouse", (0, -17.5, 9.0), (10.0, 7.0, 8.0), M["concrete"], c))
    P.append(box(p + "_PumpDoor", (0, -21.1, 7.8), (3.0, 0.25, 5.0), M["dark"], c))
    pipe_run(P, p + "_BoilerPipe", [(-15.2, 2.0, 12.0), (-18.0, 2.0, 12.0),
                                    (-18.0, 2.0, 26.0), (-15.2, 2.0, 26.0)], 0.42, c)
    pipe_run(P, p + "_PumpPipe", [(-5.0, -15.0, 12.0), (-5.0, -21.0, 12.0),
                                  (-5.0, -21.0, 3.0)], 0.30, c, "brass")
    P.append(torus(p + "_GearRing", (0, 0, 40.5), 11.0, 0.5, M["brass"], c,
                   major_seg=36, minor_seg=5))
    lattice(P, p + "_Mast", 40.0, 90.0, 10.0, 3.4, 8, c, sides=6, thickness=0.22,
            brace_thickness=0.12, rot=0.0)
    platform_round(P, p + "_Plat62", 62.0, 6.4, c)
    platform_round(P, p + "_Plat88", 88.0, 4.6, c)
    ladder(P, p + "_Ladder", 0, 3.3, 40.0, 90.0, c)

    dish = dish_parts(p + "_Rotor_Dish", (0, 0, 94.5), 16.0, 4.2, 28.0, mc, "painted")
    dish.append(cyl(p + "_Rotor_Turntable", (0, 0, 91.0), 4.2, 3.0, M["dark"], mc, verts=18))
    dish.append(torus(p + "_Rotor_Gear", (0, 0, 92.6), 5.4, 0.4, M["brass"], mc,
                      major_seg=24, minor_seg=4))
    mv = join(dish, p + "_Rotor_DishYaw", mc)
    set_origin(mv, (0.0, 0.0, 91.0))
    MV.append(mv)
    MV.append(fan_unit(p + "_Rotor_FanA", (0.0, -15.0, 26.0), 3.0, mc))
    beacon(P, p + "_Beacon", (0, 0, 99.0), c, "lamp_red", 1.0)
    for z in (46.0, 72.0):
        P.append(sphere(f"{p}_Amber_{int(z)}", (3.8, 0.0, z), 0.32, M["lamp_amber"], c,
                        segs=8, rings=5))
    P.append(box(p + "_HutLamp", (0, -21.2, 10.5), (1.2, 0.2, 0.7), M["lamp_green"], c))
    P.append(cyl(p + "_SteamVent", (-8.0, -12.0, 24.0), 0.7, 10.0, M["copper"], c, verts=10))
    P.append(torus(p + "_SteamValve", (-8.0, -12.0, 29.0), 1.1, 0.12, M["safety"], c,
                   major_seg=12, minor_seg=4))
    lod2_shell(L2, p, lc, 22.0, 6.0, 13.0, 3.0, 88.0, 5.0, 6.0, 12.0)
    return t, P, MV, L2


# =====================================================================
# 03 - DERRICK ARRAY
# =====================================================================
def build_03():
    t = tower_shell(3, "CTW_CommTower_03", 104.0, 52.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(box(p + "_Pad", (0, 0, 2.5), (30, 30, 5), M["concrete"], c))
    P.append(box(p + "_PadTrim", (0, 0, 5.2), (31.5, 31.5, 0.5), M["rust"], c))
    P.append(box(p + "_WinchHut", (0, 12.0, 9.0), (12, 9, 8), M["oxide"], c))
    P.append(box(p + "_WinchDoor", (0, 7.4, 7.8), (3.4, 0.25, 5.0), M["dark"], c))
    P.append(box(p + "_WinchGlass", (4.0, 7.5, 12.6), (3.0, 0.2, 1.2), M["glass_amber"], c))
    P.append(cyl(p + "_WinchDrum", (-6.5, 13.0, 6.5), 1.6, 3.0, M["brass"], c,
                 axis='Y', verts=14))
    feet = [(10.0, 7.0), (-10.0, 7.0), (10.0, -7.0), (-10.0, -7.0)]
    for i in range(4):
        hx = 2.4 if feet[i][0] > 0 else -2.4
        P.append(bar(f"{p}_DerrickLeg_{i}", (feet[i][0], feet[i][1], 5.0),
                     (hx, 0.0, 78.0), 0.55, M["oxide"], c, verts=8))
    for z in (24.0, 42.0, 60.0, 74.0):
        k = (z - 5.0) / 73.0
        sx = (10.0 * (1.0 - k) + 2.4 * k) / 10.0
        sy = (7.0 * (1.0 - k)) / 7.0
        for i in range(4):
            a = feet[i]
            b = feet[(i + 1) % 4]
            P.append(bar(f"{p}_DerrickRing_{int(z)}_{i}",
                         (a[0] * sx, a[1] * sy, z), (b[0] * sx, b[1] * sy, z),
                         0.18, M["oxide"], c, verts=6))
    P.append(box(p + "_Head", (0, 0, 79.5), (6.5, 3.0, 3.5), M["dark"], c))
    P.append(torus(p + "_PulleyA", (4.0, 0, 79.5), 1.8, 0.35, M["brass"], c, axis='Y',
                   major_seg=16, minor_seg=4))
    P.append(torus(p + "_PulleyB", (-4.0, 0, 79.5), 1.8, 0.35, M["brass"], c, axis='Y',
                   major_seg=16, minor_seg=4))
    P.append(box(p + "_Boom", (0, -9.0, 78.0), (3.0, 11.0, 2.2), M["rust"], c))
    P.append(bar(p + "_BoomStay", (0, -13.0, 79.0), (0, -4.0, 88.0), 0.25, M["dark"], c))
    P.append(box(p + "_CounterWeight", (0, -13.5, 72.5), (3.4, 3.0, 5.0), M["bronze"], c))
    P.append(bar(p + "_HoistCable", (0, -13.5, 78.0), (0, -13.5, 74.0), 0.07, M["dark"], c))
    for i, z in enumerate((48.0, 60.0)):
        horn(P, f"{p}_HornStatic_{i}", (0, 5.2, z), 1.3, 4.2, 0.0, c)
    platform_square(P, p + "_Plat70", 70.0, 4.0, c)
    ladder(P, p + "_Ladder", 0, -2.0, 5.0, 70.0, c)
    P.append(cyl(p + "_Spool", (-8.0, -12.0, 7.2), 2.6, 2.2, M["rubber"], c, axis='Y',
                 verts=16))
    P.append(torus(p + "_SpoolRim", (-8.0, -12.0, 7.2), 2.7, 0.18, M["brass"], c, axis='Y',
                   major_seg=18, minor_seg=4))
    pipe_run(P, p + "_Pipe", [(12.0, 8.0, 6.0), (12.0, 8.0, 30.0), (4.0, 4.0, 30.0)], 0.3, c)

    yoke = [cyl(p + "_YokeHub", (0, 0, 82.5), 1.2, 2.0, M["dark"], mc, verts=12),
            torus(p + "_YokeRing", (0, 0, 83.4), 4.8, 0.35, M["brass"], mc,
                  major_seg=20, minor_seg=4)]
    for i in range(2):
        a = math.pi * i
        hx = 4.2 * math.cos(a)
        hy = 4.2 * math.sin(a)
        yoke.append(cyl(f"{p}_YokeArm_{i}", (hx, hy, 84.4), 0.28, 3.4, M["safety"], mc,
                        axis='Z', verts=8))
        yoke.append(cone(f"{p}_RotorHorn_{i}", (hx * 1.55, hy * 1.55, 84.6), 1.7, 0.30,
                         4.6, M["brass"], mc, verts=14,
                         rotation=(math.pi / 2.0, 0.0, a)))
    yoke.append(drum_unit(p + "_YokeDrum", (0, 0, 91.0), 1.8, 3.0, mc))
    mv = join(yoke, p + "_Rotor_HornYoke", mc)
    set_origin(mv, (0.0, 0.0, 82.0))
    MV.append(mv)
    MV.append(anemometer_unit(p + "_Rotor_Anemo", (0, 0, 101.0), mc))
    beacon(P, p + "_Beacon", (0, 0, 99.0), c, "lamp_red", 1.0)
    for i in range(3):
        P.append(sphere(f"{p}_Amber_{i}", (2.2 * math.cos(TAU * i / 3.0),
                                           2.2 * math.sin(TAU * i / 3.0), 78.0),
                        0.30, M["lamp_amber"], c, segs=8, rings=5))
    P.append(box(p + "_HutLamp", (0, 7.2, 6.2), (1.4, 0.2, 0.6), M["lamp_green"], c))
    lod2_shell(L2, p, lc, 16.0, 6.0, 11.0, 2.0, 74.0, 5.0, 6.0, 6.0)
    return t, P, MV, L2


# =====================================================================
# 04 - QUADPOD MODERN
# =====================================================================
def build_04():
    t = tower_shell(4, "CTW_CommTower_04", 140.0, 56.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(cyl(p + "_Pad", (0, 0, 2.0), 28.0, 4.0, M["concrete"], c, verts=8))
    for i in range(4):
        a = TAU * i / 4.0 + math.pi / 4.0
        bx, by = 16.0 * math.cos(a), 16.0 * math.sin(a)
        tx, ty = 6.0 * math.cos(a), 6.0 * math.sin(a)
        P.append(box(f"{p}_Footing_{i}", (bx, by, 4.5), (7.0, 7.0, 5.0), M["rust"], c,
                     rotation=(0, 0, a)))
        P.append(bar(f"{p}_Leg_{i}", (bx, by, 6.0), (tx, ty, 96.0), 2.1, M["concrete"], c,
                     verts=12))
        P.append(cyl(f"{p}_LegCollar_{i}", (tx, ty, 96.0), 2.6, 2.0, M["oxide"], c, verts=14))
        for z in (30.0, 58.0, 82.0):
            k = (z - 6.0) / 90.0
            P.append(torus(f"{p}_LegRing_{i}_{int(z)}", (bx + (tx - bx) * k,
                                                         by + (ty - by) * k, z),
                           2.25, 0.18, M["brass"], c, major_seg=12, minor_seg=4))
    P.append(cyl(p + "_CoreShaft", (0, 0, 48.0), 2.8, 96.0, M["oxide"], c, verts=18))
    P.append(cyl(p + "_CoreCap", (0, 0, 96.5), 4.0, 2.0, M["dark"], c, verts=18))
    for z in (30.0, 58.0, 82.0):
        k = (z - 6.0) / 90.0
        r = 16.0 * (1.0 - k) + 6.0 * k
        for i in range(4):
            a0 = TAU * i / 4.0 + math.pi / 4.0
            a1 = TAU * (i + 1) / 4.0 + math.pi / 4.0
            P.append(bar(f"{p}_Cross_{int(z)}_{i}",
                         (r * math.cos(a0), r * math.sin(a0), z),
                         (r * math.cos(a1), r * math.sin(a1), z), 0.24, M["oxide"], c,
                         verts=6))
    P.append(cyl(p + "_CabinFloor", (0, 0, 61.0), 11.0, 1.0, M["dark"], c, verts=32))
    P.append(cyl(p + "_CabinGlass", (0, 0, 65.0), 10.0, 7.0, M["glass"], c, verts=32))
    for z in (61.8, 68.2):
        P.append(torus(f"{p}_CabinBand_{int(z * 10)}", (0, 0, z), 10.1, 0.22, M["brass"], c,
                       major_seg=32, minor_seg=4))
    P.append(cyl(p + "_CabinRoof", (0, 0, 69.0), 11.0, 1.0, M["oxide"], c, verts=32))
    rails_round(P, p + "_CabinRail", 69.5, 10.5, c, posts=24)
    P.append(box(p + "_CabinDoor", (0, 10.1, 65.0), (2.4, 0.3, 4.4), M["dark"], c))
    P.append(box(p + "_CabinSign", (0, 10.2, 67.6), (4.0, 0.2, 0.9), M["lamp_cyan"], c))
    lattice(P, p + "_Top", 96.0, 126.0, 5.6, 2.2, 5, c, sides=4, thickness=0.18,
            brace_thickness=0.10)
    platform_square(P, p + "_Plat120", 120.0, 3.0, c)
    ladder(P, p + "_Ladder", 3.0, 3.0, 7.0, 126.0, c)
    for i in range(4):
        a = TAU * i / 4.0
        px, py = 5.2 * math.cos(a), 5.2 * math.sin(a)
        P.append(bar(f"{p}_PanelArm_{i}", (px * 0.55, py * 0.55, 116.0),
                     (px * 1.6, py * 1.6, 116.0), 0.18, M["dark"], c, verts=5))
        P.append(box(f"{p}_Panel_{i}", (px * 1.95, py * 1.95, 116.0),
                     (0.35, 3.6, 7.5), M["painted"], c,
                     rotation=(0, 0, a + math.pi / 2.0)))
    MV.append(drum_unit(p + "_Rotor_Drum", (0, 0, 130.0), 2.6, 5.0, mc, "painted", 4))
    MV.append(anemometer_unit(p + "_Rotor_Anemo", (0, 0, 137.5), mc))
    beacon(P, p + "_Beacon", (0, 0, 141.0), c, "lamp_red", 1.1)
    for z in (96.0, 120.0):
        for k in range(3):
            a = TAU * k / 3.0
            P.append(sphere(f"{p}_Cyan_{int(z)}_{k}",
                            (2.6 * math.cos(a), 2.6 * math.sin(a), z),
                            0.3, M["lamp_cyan"], c, segs=8, rings=5))
    for i in range(4):
        a = TAU * i / 4.0
        P.append(sphere(f"{p}_FootLamp_{i}", (11.0 * math.cos(a), 11.0 * math.sin(a), 6.5),
                        0.30, M["lamp_green"], c, segs=8, rings=5))
    lod2_shell(L2, p, lc, 18.0, 5.0, 7.0, 2.0, 121.0, 3.0, 8.0, 5.0, "lamp_red")
    return t, P, MV, L2


# =====================================================================
# 05 - TELESCOPE STACK
# =====================================================================
def build_05():
    t = tower_shell(5, "CTW_CommTower_05", 152.0, 46.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(cyl(p + "_Pad", (0, 0, 3.0), 17.0, 6.0, M["concrete"], c, verts=8))
    P.append(cyl(p + "_Hut", (0, 14.0, 10.0), 5.0, 8.0, M["oxide"], c, verts=14))
    P.append(cyl(p + "_HutRoof", (0, 14.0, 14.5), 5.6, 1.0, M["rust"], c, verts=14))
    P.append(box(p + "_HutDoor", (0, 9.1, 8.0), (2.4, 0.3, 4.5), M["dark"], c))
    stages = [(0.0, 32.0, 6.6), (32.0, 64.0, 5.4), (64.0, 92.0, 4.4),
              (92.0, 118.0, 3.4), (118.0, 140.0, 2.4)]
    for i, (z0, z1, r) in enumerate(stages):
        P.append(cyl(f"{p}_Stage_{i}", (0, 0, (z0 + z1) * 0.5), r, z1 - z0,
                     M["oxide"] if i % 2 == 0 else M["painted"], c, verts=20))
        P.append(torus(f"{p}_Flange_{i}", (0, 0, z0 + 0.35), r + 0.35, 0.3, M["brass"], c,
                       major_seg=22, minor_seg=4))
    for z in (34.0, 66.0, 94.0, 120.0):
        platform_round(P, p + f"_Plat{int(z)}", z, 5.2 if z < 100 else 4.0, c)
    ladder(P, p + "_Ladder", 0, 6.8, 6.0, 140.0, c, width=0.9)
    anchors = []
    for i in range(6):
        a = TAU * i / 6.0
        ax, az = 46.0 * math.cos(a), 46.0 * math.sin(a)
        anchors.append((ax, az))
        P.append(box(f"{p}_Anchor_{i}", (ax, az, 2.0), (3.6, 3.6, 3.4), M["rust"], c,
                     rotation=(0, 0, a)))
    for lvl in (44.0, 96.0, 132.0):
        for i, (ax, az) in enumerate(anchors):
            P.append(bar(f"{p}_Guy_{int(lvl)}_{i}",
                         (2.4 * math.cos(TAU * i / 6.0), 2.4 * math.sin(TAU * i / 6.0), lvl),
                         (ax, az, 3.4), 0.05, M["dark"], c, verts=4))
    for i, (z, R) in enumerate(((104.0, 4.2), (120.0, 3.4))):
        side = 1.0 if i == 0 else -1.0
        P.append(bar(f"{p}_DishArm_{i}", (0, 0, z), (6.0 * side, 0, z), 0.22, M["dark"], c))
        P += dish_parts(p + f"_SideDish_{i}", (7.6 * side, 0, z), R, 1.2, 18.0, c,
                        "painted", feed=False)
    P.append(box(p + "_ControlBox", (-7.0, -10.0, 7.0), (4.0, 3.0, 5.0), M["painted"], c))
    pipe_run(P, p + "_CableDuct", [(0, 6.9, 8.0), (0, 6.9, 60.0), (0, 4.6, 60.0)], 0.20, c,
             "dark")

    ring = [cyl(p + "_RingSpindle", (0, 0, 143.0), 0.75, 8.0, M["dark"], mc, verts=12),
            torus(p + "_RingAntenna", (0, 0, 146.0), 4.4, 0.30, M["brass"], mc,
                  major_seg=28, minor_seg=4)]
    for i in range(4):
        a = TAU * i / 4.0
        ring.append(bar(f"{p}_RingArm_{i}", (0, 0, 146.0),
                        (4.4 * math.cos(a), 4.4 * math.sin(a), 146.0), 0.10, M["dark"], mc,
                        verts=4))
        ring.append(sphere(f"{p}_RingTip_{i}", (4.4 * math.cos(a), 4.4 * math.sin(a), 146.0),
                           0.22, M["lamp_green"], mc, segs=8, rings=5))
    mv = join(ring, p + "_Rotor_Ring", mc)
    set_origin(mv, (0.0, 0.0, 142.0))
    MV.append(mv)
    beacon(P, p + "_Beacon", (0, 0, 150.0), c, "lamp_red", 1.0)
    for z in (34.0, 66.0, 94.0, 120.0):
        P.append(sphere(f"{p}_Amber_{int(z)}", (5.6, 0.0, z + 2.2), 0.28,
                        M["lamp_amber"], c, segs=8, rings=5))
    P.append(box(p + "_HutLamp", (0, 9.2, 11.0), (1.2, 0.2, 0.6), M["lamp_green"], c))
    lod2_shell(L2, p, lc, 15.0, 6.0, 6.0, 1.6, 136.0, 3.0, 6.0, 5.0)
    return t, P, MV, L2


# =====================================================================
# 06 - DIESEL BASTION
# =====================================================================
def build_06():
    t = tower_shell(6, "CTW_CommTower_06", 96.0, 66.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(box(p + "_Bunker", (0, 0, 6.0), (32, 24, 12), M["concrete"], c))
    P.append(box(p + "_BunkerTrim", (0, 0, 12.3), (33.5, 25.5, 0.8), M["rust"], c))
    for i in range(6):
        x = -13.0 + i * 5.2
        P.append(box(f"{p}_Buttress_{i}", (x, -12.8, 6.0), (1.6, 2.2, 11.0), M["rust"], c))
    P.append(box(p + "_Door", (0, -12.2, 7.0), (5.0, 0.3, 7.0), M["dark"], c))
    P.append(box(p + "_DoorFrame", (0, -12.05, 7.0), (6.4, 0.2, 8.4), M["brass"], c))
    for i in range(3):
        P.append(cyl(f"{p}_Exhaust_{i}", (-8.0 + i * 8.0, 8.0, 19.0), 1.4, 14.0,
                     M["rust"], c, verts=12))
        P.append(torus(f"{p}_ExhaustCap_{i}", (-8.0 + i * 8.0, 8.0, 26.0), 1.55, 0.22,
                       M["brass"], c, major_seg=12, minor_seg=4))
    for i in range(2):
        P.append(cyl(f"{p}_FuelTank_{i}", (-20.0, -6.0 + i * 12.0, 8.0), 4.0, 12.0,
                     M["oxide"], c, axis='Z', verts=18))
        P.append(torus(f"{p}_FuelBand_{i}", (-20.0, -6.0 + i * 12.0, 10.0), 4.15, 0.22,
                       M["brass"], c, major_seg=18, minor_seg=4))
        pipe_run(P, f"{p}_FuelPipe_{i}", [(-20.0, -6.0 + i * 12.0, 14.0),
                                          (-20.0, -6.0 + i * 12.0, 16.0),
                                          (-16.0, 0.0, 16.0)], 0.26, c, "copper")
    P.append(box(p + "_CraneMast", (12.0, 0.0, 18.0), (2.4, 2.4, 12.0), M["safety"], c))
    P.append(box(p + "_CraneJib", (20.0, 0.0, 23.0), (16.0, 2.0, 1.6), M["safety"], c))
    P.append(bar(p + "_CraneCable", (26.0, 0.0, 23.0), (26.0, 0.0, 8.0), 0.06, M["dark"], c))
    P.append(box(p + "_CraneHook", (26.0, 0.0, 7.2), (1.2, 1.2, 1.8), M["bronze"], c))
    lattice(P, p + "_Mast", 12.0, 76.0, 7.0, 2.6, 8, c, sides=4, thickness=0.22,
            brace_thickness=0.11)
    platform_square(P, p + "_Plat48", 48.0, 3.6, c)
    platform_square(P, p + "_Plat72", 72.0, 2.8, c)
    ladder(P, p + "_Ladder", 0, 2.8, 12.0, 76.0, c, width=0.9)
    for i in range(2):
        horn(P, f"{p}_Horn_{i}", (0, 4.9, 40.0 + i * 12.0), 1.5, 4.8, 0.0, c)
    dish = dish_parts(p + "_Rotor_Dish", (0, 0, 80.0), 12.0, 3.4, 32.0, mc, "painted")
    dish.append(cyl(p + "_Rotor_Turntable", (0, 0, 76.5), 3.4, 2.6, M["dark"], mc, verts=16))
    dish.append(torus(p + "_Rotor_Gear", (0, 0, 78.0), 4.2, 0.35, M["brass"], mc,
                      major_seg=20, minor_seg=4))
    mv = join(dish, p + "_Rotor_DishYaw", mc)
    set_origin(mv, (0.0, 0.0, 76.5))
    MV.append(mv)
    MV.append(fan_unit(p + "_Rotor_FanA", (6.0, 5.0, 16.0), 2.6, mc))
    MV.append(fan_unit(p + "_Rotor_FanB", (-6.0, 5.0, 16.0), 2.6, mc))
    beacon(P, p + "_Beacon", (0, 0, 86.0), c, "lamp_red", 1.1)
    for i in range(4):
        a = TAU * i / 4.0
        P.append(sphere(f"{p}_Amber_{i}", (4.8 * math.cos(a), 4.8 * math.sin(a), 74.0),
                        0.30, M["lamp_amber"], c, segs=8, rings=5))
    P.append(box(p + "_DoorLamp", (0, -12.35, 11.5), (1.4, 0.2, 0.6), M["lamp_green"], c))
    lod2_shell(L2, p, lc, 22.0, 12.0, 8.0, 2.0, 76.0, 4.0, 6.0, 12.0)
    return t, P, MV, L2


def paraboloid(name, radius, depth, thickness, material, collection, location,
               rotation, rings=7, segs=32):
    mesh = bpy.data.meshes.new(name)
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    bm = bmesh.new()
    front, back = [], []
    cf = bm.verts.new((0.0, 0.0, 0.0))
    cb = bm.verts.new((0.0, 0.0, -thickness))
    for i in range(1, rings + 1):
        r = radius * i / rings
        z = depth * (r / radius) ** 2
        row_f, row_b = [], []
        for j in range(segs):
            a = TAU * j / segs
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
# =====================================================================
# 07 - SUSPENDED GONDOLA
# =====================================================================
def build_07():
    t = tower_shell(7, "CTW_CommTower_07", 122.0, 56.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(cyl(p + "_Pad", (0, 0, 2.5), 26.0, 5.0, M["concrete"], c, verts=8))
    legs = [math.pi / 2.0, math.pi / 2.0 + TAU / 3.0, math.pi / 2.0 + 2.0 * TAU / 3.0]
    for i, a in enumerate(legs):
        bx, by = 22.0 * math.cos(a), 22.0 * math.sin(a)
        P.append(box(f"{p}_Foot_{i}", (bx, by, 4.0), (6.0, 6.0, 4.0), M["rust"], c,
                     rotation=(0, 0, a)))
        P.append(bar(f"{p}_Leg_{i}", (bx, by, 5.0),
                     (1.2 * math.cos(a), 1.2 * math.sin(a), 84.0), 1.0, M["oxide"], c,
                     verts=10))
        P.append(bar(f"{p}_Outrigger_{i}", (bx * 1.45, by * 1.45, 4.0),
                     (2.0 * math.cos(a), 2.0 * math.sin(a), 78.0), 0.18, M["dark"], c,
                     verts=5))
    for z in (26.0, 48.0, 68.0):
        k = (z - 5.0) / 79.0
        r = 22.0 * (1.0 - k) + 1.2 * k
        for i in range(3):
            a0 = legs[i]
            a1 = legs[(i + 1) % 3]
            P.append(bar(f"{p}_Ring_{int(z)}_{i}", (r * math.cos(a0), r * math.sin(a0), z),
                         (r * math.cos(a1), r * math.sin(a1), z), 0.2, M["oxide"], c,
                         verts=6))
    P.append(box(p + "_Apex", (0, 0, 85.0), (5.0, 5.0, 4.0), M["dark"], c))
    P.append(torus(p + "_ApexRing", (0, 0, 86.5), 5.4, 0.28, M["brass"], c,
                   major_seg=20, minor_seg=4))
    P.append(cyl(p + "_GondolaFloor", (0, 0, 52.0), 8.6, 1.0, M["dark"], c, verts=24))
    P.append(cyl(p + "_GondolaBody", (0, 0, 60.0), 8.0, 14.0, M["oxide"], c, verts=24))
    P.append(cyl(p + "_GondolaGlass", (0, 0, 63.5), 8.15, 4.6, M["glass"], c, verts=24))
    for z in (54.0, 57.5, 66.5, 68.5):
        P.append(torus(f"{p}_GondolaBand_{int(z * 10)}", (0, 0, z), 8.1, 0.2, M["brass"],
                       c, major_seg=24, minor_seg=4))
    P.append(cyl(p + "_GondolaRoof", (0, 0, 69.5), 8.8, 1.2, M["rust"], c, verts=24))
    rails_round(P, p + "_GondolaRail", 70.1, 8.6, c, posts=20)
    P.append(box(p + "_GondolaDoor", (0, 8.0, 59.0), (2.4, 0.3, 5.0), M["dark"], c))
    for i in range(6):
        a = TAU * i / 6.0
        P.append(bar(f"{p}_Hanger_{i}", (8.0 * math.cos(a), 8.0 * math.sin(a), 70.0),
                     (2.4 * math.cos(a), 2.4 * math.sin(a), 86.0), 0.10, M["dark"], c,
                     verts=4))
    P.append(cyl(p + "_Mast", (0, 0, 89.0), 1.1, 24.0, M["oxide"], c, verts=12))
    P.append(bar(p + "_MidDishArm", (0, 0, 92.0), (5.4, 0, 92.0), 0.2, M["dark"], c))
    P += dish_parts(p + "_MidDish", (7.0, 0, 92.0), 4.0, 1.2, 22.0, c, "painted", feed=False)

    cross = [cyl(p + "_CrossHub", (0, 0, 104.0), 0.9, 4.0, M["dark"], mc, verts=12)]
    for i in range(4):
        a = TAU * i / 4.0
        cross.append(bar(f"{p}_CrossArm_{i}", (0, 0, 104.0),
                         (4.6 * math.cos(a), 4.6 * math.sin(a), 104.0), 0.12, M["brass"],
                         mc, verts=5))
        cross.append(sphere(f"{p}_CrossTip_{i}",
                            (4.6 * math.cos(a), 4.6 * math.sin(a), 104.0),
                            0.24, M["lamp_green"], mc, segs=8, rings=5))
        cross.append(cyl(f"{p}_CrossDrum_{i}",
                         (3.2 * math.cos(a), 3.2 * math.sin(a), 104.0), 0.5, 1.6,
                         M["painted"], mc, axis='Z', verts=10))
    mv = join(cross, p + "_Rotor_Cross", mc)
    set_origin(mv, (0.0, 0.0, 102.0))
    MV.append(mv)
    MV.append(anemometer_unit(p + "_Rotor_Anemo", (0, 0, 112.0), mc))
    beacon(P, p + "_Beacon", (0, 0, 116.0), c, "lamp_red", 1.0)
    for z in (52.0, 69.0, 86.0):
        for i in range(3):
            a = legs[i] + 0.3
            P.append(sphere(f"{p}_Amber_{int(z)}_{i}",
                            (9.0 * math.cos(a), 9.0 * math.sin(a), z), 0.28,
                            M["lamp_amber"], c, segs=8, rings=5))
    P.append(box(p + "_GondolaLamp", (0, 8.2, 62.0), (1.2, 0.2, 0.6), M["lamp_cyan"], c))
    P.append(box(p + "_Hut", (0, -14.0, 8.0), (10.0, 7.0, 7.0), M["concrete"], c))
    P.append(box(p + "_HutDoor", (0, -17.5, 7.0), (2.6, 0.25, 4.8), M["dark"], c))
    lod2_shell(L2, p, lc, 22.0, 5.0, 14.0, 1.5, 80.0, 8.0, 10.0, 5.0)
    return t, P, MV, L2


# =====================================================================
# 08 - TWIN HORN
# =====================================================================
def build_08():
    t = tower_shell(8, "CTW_CommTower_08", 100.0, 58.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(box(p + "_Pad", (0, 0, 2.5), (42, 26, 5), M["concrete"], c))
    P.append(box(p + "_PadTrim", (0, 0, 5.2), (43.5, 27.5, 0.5), M["rust"], c))
    for sgn in (-1.0, 1.0):
        P.append(box(f"{p}_Hut_{int(sgn)}", (13.0 * sgn, 13.0, 9.0), (10.0, 8.0, 8.0),
                     M["oxide"], c))
        P.append(box(f"{p}_HutDoor_{int(sgn)}", (13.0 * sgn, 9.1, 8.0),
                     (2.6, 0.25, 4.8), M["dark"], c))
        P.append(box(f"{p}_HutGlass_{int(sgn)}", (13.0 * sgn, 9.2, 12.4),
                     (4.2, 0.2, 1.1), M["glass_amber"], c))
        lattice(P, p + f"_Mast_{int(sgn)}", 5.0, 86.0, 3.8, 2.1, 9, c, sides=4,
                thickness=0.20, brace_thickness=0.10, cx=13.0 * sgn)
        P.append(cyl(f"{p}_MastCap_{int(sgn)}", (13.0 * sgn, 0, 87.0), 2.6, 1.0,
                     M["brass"], c, verts=12))
    for i, z in enumerate((30.0, 56.0, 78.0)):
        P.append(box(f"{p}_Bridge_{i}", (0, 0, z), (26.0, 2.6, 0.7), M["dark"], c))
        for sgn in (-1.0, 1.0):
            P.append(bar(f"{p}_BridgeRail_{i}_{int(sgn)}", (-13.0, 1.1 * sgn, z + 1.8),
                         (13.0, 1.1 * sgn, z + 1.8), 0.06, M["safety"], c, verts=5))
        P.append(bar(f"{p}_BridgeBrace_{i}", (-13.0, 0, z), (13.0, 0, z + 7.0),
                     0.14, M["oxide"], c, verts=5))
    P.append(box(p + "_TopBeam", (0, 0, 89.0), (26.0, 3.0, 1.2), M["safety"], c))
    ladder(P, p + "_LadderL", -13.0, 2.4, 5.0, 86.0, c, width=0.9)
    ladder(P, p + "_LadderR", 13.0, 2.4, 5.0, 86.0, c, width=0.9)
    horn(P, p + "_HornL", (-16.0, 0, 62.0), 2.2, 5.5, -90.0, c)
    horn(P, p + "_HornR", (16.0, 0, 62.0), 2.2, 5.5, 90.0, c)
    horn(P, p + "_HornL2", (-15.0, 0, 72.0), 1.5, 4.2, -90.0, c)
    horn(P, p + "_HornR2", (15.0, 0, 72.0), 1.5, 4.2, 90.0, c)
    pipe_run(P, p + "_PipeL", [(-13.0, 3.2, 6.0), (-13.0, 3.2, 50.0),
                               (-10.0, 0.0, 50.0)], 0.24, c, "copper")
    yoke = [cyl(p + "_YokeSpindle", (0, 0, 91.0), 1.1, 4.0, M["dark"], mc, verts=12),
            torus(p + "_YokeRing", (0, 0, 92.0), 4.0, 0.3, M["brass"], mc,
                  major_seg=20, minor_seg=4)]
    yoke.append(drum_unit(p + "_YokeDrum", (0, 0, 92.0), 3.4, 4.0, mc, "painted", 4))
    for i in range(2):
        a = math.pi * i
        yoke.append(cone(f"{p}_YokeHorn_{i}", (4.8 * math.cos(a), 4.8 * math.sin(a), 92.0),
                         1.4, 0.25, 4.0, M["brass"], mc, verts=14,
                         rotation=(-math.pi / 2.0, 0.0, a - math.pi / 2.0)))
    mv = join(yoke, p + "_Rotor_Yoke", mc)
    set_origin(mv, (0.0, 0.0, 90.0))
    MV.append(mv)
    MV.append(fan_unit(p + "_Rotor_FanL", (-13.0, 13.0, 16.0), 2.0, mc))
    MV.append(fan_unit(p + "_Rotor_FanR", (13.0, 13.0, 16.0), 2.0, mc))
    beacon(P, p + "_Beacon", (0, 0, 96.0), c, "lamp_red", 1.1)
    for sgn in (-1.0, 1.0):
        for z in (30.0, 56.0):
            P.append(sphere(f"{p}_Amber_{int(sgn)}_{int(z)}",
                            (13.0 * sgn, 0.0, z + 1.8), 0.30, M["lamp_amber"], c,
                            segs=8, rings=5))
        P.append(box(f"{p}_HutLamp_{int(sgn)}", (13.0 * sgn, 9.15, 10.8),
                     (1.2, 0.2, 0.6), M["lamp_green"], c))
    lod2_shell(L2, p, lc, 21.0, 5.0, 14.0, 2.0, 84.0, 6.0, 8.0, 6.0)
    return t, P, MV, L2


# =====================================================================
# 09 - GUYED SPIKE
# =====================================================================
def build_09():
    t = tower_shell(9, "CTW_CommTower_09", 168.0, 60.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(cyl(p + "_Pad", (0, 0, 1.8), 12.0, 3.6, M["concrete"], c, verts=6))
    P.append(box(p + "_Hut", (0, 10.0, 7.0), (10.0, 7.0, 7.0), M["oxide"], c))
    P.append(box(p + "_HutDoor", (0, 6.4, 6.0), (2.6, 0.25, 4.8), M["dark"], c))
    P.append(cyl(p + "_HutStack", (4.0, 11.0, 15.0), 0.6, 8.0, M["dark"], c, verts=10))
    anchors = []
    for i in range(8):
        a = TAU * i / 8.0 + 0.2
        ax, az = 55.0 * math.cos(a), 55.0 * math.sin(a)
        anchors.append((ax, az))
        P.append(box(f"{p}_Anchor_{i}", (ax, az, 2.0), (3.4, 3.4, 3.2), M["rust"], c,
                     rotation=(0, 0, a)))
    lattice(P, p + "_Mast", 4.0, 150.0, 5.0, 1.1, 16, c, sides=4, thickness=0.18,
            brace_thickness=0.09)
    platform_square(P, p + "_Plat52", 52.0, 2.6, c)
    platform_square(P, p + "_Plat104", 104.0, 2.0, c)
    ladder(P, p + "_Ladder", 0, 1.2, 4.0, 150.0, c, width=0.8)
    for lvl in (45.0, 95.0, 145.0):
        for i in range(4):
            idx = (i * 2) % 8
            ax, az = anchors[idx]
            P.append(bar(f"{p}_Guy_{int(lvl)}_{i}",
                         (1.0 * math.cos(TAU * idx / 8.0 + 0.2),
                          1.0 * math.sin(TAU * idx / 8.0 + 0.2), lvl),
                         (ax, az, 3.2), 0.05, M["dark"], c, verts=4))
    P.append(bar(p + "_DishArm", (0, 0, 120.0), (4.6, 0, 120.0), 0.18, M["dark"], c))
    P += dish_parts(p + "_SideDish", (6.0, 0, 120.0), 3.6, 1.0, 20.0, c,
                    "painted", feed=False)

    cross = [cyl(p + "_TopSpindle", (0, 0, 154.0), 0.55, 6.0, M["dark"], mc, verts=10)]
    for i in range(4):
        a = TAU * i / 4.0
        cross.append(bar(f"{p}_TopArm_{i}", (0, 0, 156.0),
                         (3.6 * math.cos(a), 3.6 * math.sin(a), 156.0), 0.09, M["brass"],
                         mc, verts=4))
        cross.append(sphere(f"{p}_TopTip_{i}",
                            (3.6 * math.cos(a), 3.6 * math.sin(a), 156.0),
                            0.2, M["lamp_green"], mc, segs=8, rings=5))
        cross.append(cyl(f"{p}_TopDrum_{i}", (2.6 * math.cos(a), 2.6 * math.sin(a), 156.0),
                         0.4, 1.4, M["painted"], mc, axis='Z', verts=8))
    mv = join(cross, p + "_Rotor_Top", mc)
    set_origin(mv, (0.0, 0.0, 152.0))
    MV.append(mv)
    beacon(P, p + "_Beacon", (0, 0, 160.0), c, "lamp_red", 0.9)
    MV.append(anemometer_unit(p + "_Rotor_Anemo", (0, 0, 163.0), mc))
    for z in (45.0, 95.0, 145.0):
        for i in range(2):
            a = TAU * i / 2.0 + 0.5
            P.append(sphere(f"{p}_Amber_{int(z)}_{i}",
                            (1.4 * math.cos(a), 1.4 * math.sin(a), z),
                            0.24, M["lamp_amber"], c, segs=8, rings=5))
    P.append(box(p + "_HutLamp", (0, 6.5, 9.4), (1.2, 0.2, 0.6), M["lamp_cyan"], c))
    lod2_shell(L2, p, lc, 10.0, 4.0, 5.0, 1.0, 146.0, 2.0, 8.0, 3.0)
    return t, P, MV, L2


# =====================================================================
# 10 - CHIMNEY RELAY
# =====================================================================
def build_10():
    t = tower_shell(10, "CTW_CommTower_10", 136.0, 44.0)
    P, MV, L2 = [], [], []
    p, c, mc, lc = t["name"], t["body_col"], t["move_col"], t["lod_col"]
    P.append(cyl(p + "_Pad", (0, 0, 2.0), 17.0, 4.0, M["concrete"], c, verts=8))
    stages = [(0.0, 32.0, 8.0), (32.0, 64.0, 7.0), (64.0, 96.0, 5.8)]
    for i, (z0, z1, r) in enumerate(stages):
        P.append(cone(f"{p}_Stack_{i}", (0, 0, (z0 + z1) * 0.5), r + 0.4, r - 0.4,
                      z1 - z0, M["concrete"] if i % 2 == 0 else M["rust"], c, verts=24))
        for z in (z0 + 1.0, z1 - 1.0):
            P.append(torus(f"{p}_StackBand_{i}_{int(z)}", (0, 0, z), r + 0.42, 0.26,
                           M["brass"], c, major_seg=24, minor_seg=4))
    for z in (32.0, 64.0, 96.0):
        platform_round(P, p + f"_Plat{int(z)}", z, 7.2 if z < 40 else 6.0, c)
    ladder(P, p + "_Ladder", 0, 8.4, 4.0, 96.0, c, width=1.0)
    lattice(P, p + "_ServiceTower", 60.0, 112.0, 3.2, 1.4, 6, c, sides=4,
            thickness=0.16, brace_thickness=0.09, cx=11.0)
    P.append(box(p + "_ServiceBridge", (5.6, 0, 62.0), (11.0, 2.2, 0.6), M["dark"], c))
    P.append(box(p + "_Hut", (0, 13.0, 6.0), (11.0, 7.0, 7.0), M["oxide"], c))
    P.append(box(p + "_HutDoor", (0, 9.4, 5.2), (2.6, 0.25, 4.8), M["dark"], c))
    P.append(cyl(p + "_HutStack", (-5.0, 14.0, 13.5), 0.7, 8.0, M["dark"], c, verts=10))
    for i in range(2):
        horn(P, f"{p}_Horn_{i}", (-3.0 + i * 6.0, 7.0, 70.0), 1.8, 5.0, 0.0, c)
    P.append(cyl(p + "_SteamPipe", (4.0, -7.0, 48.0), 0.6, 46.0, M["copper"], c, verts=12))
    P.append(torus(p + "_SteamValve", (4.0, -7.0, 70.0), 1.4, 0.16, M["safety"], c,
                   major_seg=14, minor_seg=4))
    P.append(cyl(p + "_SteamVentCap", (4.0, -7.0, 72.0), 1.1, 1.2, M["brass"], c, verts=12))
    P.append(pipe_run(P, p + "_PipeRun", [(-6.0, 13.0, 9.0), (-6.0, 13.0, 40.0),
                                          (-9.0, 6.0, 40.0)], 0.3, c, "copper"))

    dish = dish_parts(p + "_Rotor_Dish", (0, 0, 102.0), 10.0, 2.8, 35.0, mc, "painted")
    dish.append(cyl(p + "_Rotor_Turntable", (0, 0, 98.5), 3.0, 2.4, M["dark"], mc, verts=16))
    dish.append(torus(p + "_Rotor_Gear", (0, 0, 100.0), 3.8, 0.32, M["brass"], mc,
                      major_seg=20, minor_seg=4))
    mv = join(dish, p + "_Rotor_DishYaw", mc)
    set_origin(mv, (0.0, 0.0, 98.5))
    MV.append(mv)
    MV.append(anemometer_unit(p + "_Rotor_Anemo", (11.0, 0, 114.0), mc))
    beacon(P, p + "_Beacon", (11.0, 0, 118.0), c, "lamp_red", 1.0)
    beacon(P, p + "_TopBeacon", (0, 0, 112.0), c, "lamp_red", 0.8)
    for z in (32.0, 64.0, 96.0):
        for i in range(2):
            a = TAU * i / 2.0 + 0.4
            P.append(sphere(f"{p}_Amber_{int(z)}_{i}",
                            (7.4 * math.cos(a), 7.4 * math.sin(a), z + 1.6),
                            0.28, M["lamp_amber"], c, segs=8, rings=5))
    P.append(box(p + "_DoorLamp", (0, 9.25, 8.2), (1.2, 0.2, 0.6), M["lamp_green"], c))
    lod2_shell(L2, p, lc, 14.0, 6.0, 8.5, 4.0, 92.0, 4.0, 8.0, 8.0)
    return t, P, MV, L2


# =====================================================================
# BUILD / LOD / EXPORT
# =====================================================================
BUILDERS = [build_01, build_02, build_03, build_04, build_05,
            build_06, build_07, build_08, build_09, build_10]


def bounds_of(objs):
    bpy.context.view_layer.update()
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for obj in objs:
        for corner in obj.bound_box:
            w = obj.matrix_world @ Vector(corner)
            lo = Vector((min(lo[i], w[i]) for i in range(3)))
            hi = Vector((max(hi[i], w[i]) for i in range(3)))
    return lo, hi


def export_tower(t, body, movers, lod1, lod2):
    objs = [body] + movers + [lod1, lod2]
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = body
    path = os.path.join(OUT, t["name"] + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path,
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
    return path


def main():
    os.makedirs(OUT, exist_ok=True)
    summary = []
    for fn in BUILDERS:
        t, P, MV, L2 = fn()
        p = t["name"]

        body = join(P, p + "_Body", t["body_col"])
        set_origin(body, (0.0, 0.0, 0.0))
        finish_mesh(body)

        lod2 = join(L2, p + "_ProxyFar", t["lod_col"])
        set_origin(lod2, (0.0, 0.0, 0.0))
        finish_mesh(lod2)

        lod1 = build_lod1(body, MV, p + "_ProxyMid", t["lod_col"])
        finish_mesh(lod1)

        for mv in MV:
            finish_mesh(mv)

        lo, hi = bounds_of([body] + MV)
        size = hi - lo
        tris0 = tri_count(body) + sum(tri_count(m) for m in MV)
        tris1 = tri_count(lod1)
        tris2 = tri_count(lod2)
        path = export_tower(t, body, MV, lod1, lod2)

        summary.append({
            "name": p,
            "size": tuple(round(v, 2) for v in size),
            "tris_lod0": tris0,
            "tris_lod1": tris1,
            "tris_lod2": tris2,
            "movers": [m.name for m in MV],
            "fbx_bytes": os.path.getsize(path),
        })
        print("TOWER", p, "size", summary[-1]["size"], "tris",
              tris0, tris1, tris2, "movers", len(MV))

        # move aside so the next tower can be built at the origin
        shift = t["index"] * 260.0
        for o in [body, lod1, lod2] + MV:
            o.location.x += shift

    bpy.context.view_layer.update()
    blend = os.path.join(OUT, "CommTowers_Kit.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend)
    print("SUMMARY", summary)
    print("BLEND", blend, os.path.getsize(blend))
    print("DONE")


if __name__ == "__main__":
    main()


