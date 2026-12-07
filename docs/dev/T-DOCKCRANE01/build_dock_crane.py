"""T-DOCKCRANE01 - rail-mounted dock loading crane (Blender -> Unity FBX).

Steampunk + dieselpunk mix: riveted steel gantry, brass boilers and gauges,
copper pipes, diesel power pack, exhaust stack, green glass cab.

Static geometry is joined into one multi-material body mesh. Moving parts
(rail carriage, slewing superstructure, luffing boom, telescopic jib,
trolley, hoist cable, hook block, hanging crate and the top crate of the
dock stack) are separate meshes with origins on their pivots.

The boom is modelled already luffed 20 degrees; the runtime mechanism
animates a small delta around that baked pose. Axis handling in Unity is
done by the prefab builder from the actual imported pivots.
"""

import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector


OUT_DIR = "/work/Assets/_Project/Art/Models/Stations/DockCrane"
BLEND_PATH = "/work/docs/dev/T-DOCKCRANE01/DockCrane_SteamDiesel.blend"
FBX_PATH = OUT_DIR + "/DockCrane_SteamDiesel.fbx"

DOCK_STACK = Vector((0.0, -8.5, 0.0))
BOOM_PIVOT = Vector((0.0, -1.2, 5.6))
BOOM_ANGLE = math.radians(20.0)
BOOM_FWD = Vector((0.0, -math.cos(BOOM_ANGLE), math.sin(BOOM_ANGLE)))
BOOM_UP = Vector((0.0, math.sin(BOOM_ANGLE), math.cos(BOOM_ANGLE)))
EXT_PIVOT = BOOM_PIVOT + BOOM_FWD * 6.0
TROLLEY_S = 9.5
TROLLEY_H = 0.55
TROLLEY_POS = BOOM_PIVOT + BOOM_FWD * TROLLEY_S + BOOM_UP * TROLLEY_H
CABLE_TOP = TROLLEY_POS + Vector((0.0, 0.0, -0.50))
CABLE_LENGTH = 5.0
HOOK_TOP = CABLE_TOP + Vector((0.0, 0.0, -CABLE_LENGTH))


MATERIALS = {
    "M_DOCK_Steel_Iron": ((0.155, 0.185, 0.200, 1.0), 0.72, 0.44, None),
    "M_DOCK_Steel_Deep": ((0.065, 0.075, 0.085, 1.0), 0.80, 0.36, None),
    "M_DOCK_Steel_Rust": ((0.300, 0.165, 0.090, 1.0), 0.48, 0.64, None),
    "M_DOCK_Deck": ((0.130, 0.150, 0.160, 1.0), 0.55, 0.58, None),
    "M_DOCK_Brass": ((0.400, 0.280, 0.110, 1.0), 0.86, 0.30, None),
    "M_DOCK_Copper": ((0.360, 0.180, 0.100, 1.0), 0.88, 0.34, None),
    "M_DOCK_Safety": ((0.680, 0.480, 0.050, 1.0), 0.18, 0.55, None),
    "M_DOCK_Glass": ((0.070, 0.250, 0.210, 1.0), 0.08, 0.08, None),
    "M_DOCK_Light": ((0.900, 0.720, 0.360, 1.0), 0.00, 0.25, (0.55, 0.78, 0.42)),
    "M_DOCK_Rope": ((0.320, 0.270, 0.170, 1.0), 0.00, 0.92, None),
    "M_DOCK_Crate": ((0.280, 0.190, 0.105, 1.0), 0.00, 0.88, None),
    "M_DOCK_Crate_Dark": ((0.180, 0.120, 0.070, 1.0), 0.00, 0.90, None),
}


def reset_scene():
    # Do not call read_factory_settings here: the live MCP session drops its
    # connection when the file is replaced mid-session. Clear through the API.
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for collection in list(bpy.data.collections):
        bpy.data.collections.remove(collection)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh)
    for mat in list(bpy.data.materials):
        bpy.data.materials.remove(mat)
    for img in list(bpy.data.images):
        if img.users == 0:
            bpy.data.images.remove(img)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    root = bpy.data.collections.new("DOCKCRANE")
    scene.collection.children.link(root)
    for name in (
        "00_RAILS", "10_CARRIAGE", "20_SLEW", "30_BOOM",
        "40_TROLLEY", "50_CARGO", "60_MARKERS",
    ):
        child = bpy.data.collections.new(name)
        root.children.link(child)


def make_materials():
    for name, (color, metallic, roughness, emission) in MATERIALS.items():
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = color
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if emission is not None:
            bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
            bsdf.inputs["Emission Strength"].default_value = 2.6
        mat.diffuse_color = color


def col(name):
    return bpy.data.collections[name]


def material(name):
    return bpy.data.materials[name]


def _finish(name, verts, faces, mat_name, collection, smooth_mask=None):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in verts], [], faces)
    mesh.update(calc_edges=True)

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()

    mesh.materials.append(material(mat_name))
    for i, poly in enumerate(mesh.polygons):
        poly.use_smooth = True if smooth_mask is None else bool(smooth_mask[i])

    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    return obj


def _rot(rot_x, rot_y, rot_z):
    return (Matrix.Rotation(rot_z, 3, "Z") @
            Matrix.Rotation(rot_y, 3, "Y") @
            Matrix.Rotation(rot_x, 3, "X"))


def box(name, center, size, mat_name, collection, rot_x=0.0, rot_y=0.0, rot_z=0.0):
    sx, sy, sz = (size[0] * 0.5, size[1] * 0.5, size[2] * 0.5)
    verts = [
        (-sx, -sy, -sz), (sx, -sy, -sz), (sx, sy, -sz), (-sx, sy, -sz),
        (-sx, -sy, sz), (sx, -sy, sz), (sx, sy, sz), (-sx, sy, sz),
    ]
    rot = _rot(rot_x, rot_y, rot_z)
    c = Vector(center)
    verts = [rot @ Vector(v) + c for v in verts]
    faces = [
        (0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4),
        (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7),
    ]
    return _finish(name, verts, faces, mat_name, collection, [False] * len(faces))


def _axis_matrix(axis):
    a = Vector(axis)
    if a.length < 1e-8:
        a = Vector((0.0, 0.0, 1.0))
    return Vector((0.0, 0.0, 1.0)).rotation_difference(a.normalized()).to_matrix()


def cyl(name, center, radius, depth, mat_name, collection, axis=(0, 0, 1),
        seg=16, radius_top=None, smooth=True, caps=True):
    r1 = float(radius)
    r2 = float(radius if radius_top is None else radius_top)
    rot = _axis_matrix(axis)
    c = Vector(center)
    hz = depth * 0.5
    verts = []
    for z, r in ((-hz, r1), (hz, r2)):
        for i in range(seg):
            a = 2.0 * math.pi * i / seg
            verts.append(rot @ Vector((math.cos(a) * r, math.sin(a) * r, z)) + c)

    faces = []
    smooth_mask = []
    for i in range(seg):
        j = (i + 1) % seg
        faces.append((i, j, seg + j, seg + i))
        smooth_mask.append(smooth)
    if caps:
        faces.append(tuple(reversed(range(seg))))
        smooth_mask.append(False)
        faces.append(tuple(range(seg, seg * 2)))
        smooth_mask.append(False)
    return _finish(name, verts, faces, mat_name, collection, smooth_mask)


def rod(name, p1, p2, radius, mat_name, collection, seg=12):
    a = Vector(p1)
    b = Vector(p2)
    d = b - a
    if d.length < 1e-5:
        return None
    return cyl(name, (a + b) * 0.5, radius, d.length, mat_name, collection,
               axis=d, seg=seg)


def beam(name, p1, p2, width, height, mat_name, collection):
    a = Vector(p1)
    b = Vector(p2)
    d = b - a
    if d.length < 1e-5:
        return None
    rot = _axis_matrix(d)
    wx = width * 0.5
    hy = height * 0.5
    verts = [
        rot @ Vector((-wx, -hy, 0.0)) + a,
        rot @ Vector((wx, -hy, 0.0)) + a,
        rot @ Vector((wx, hy, 0.0)) + a,
        rot @ Vector((-wx, hy, 0.0)) + a,
        rot @ Vector((-wx, -hy, d.length)) + a,
        rot @ Vector((wx, -hy, d.length)) + a,
        rot @ Vector((wx, hy, d.length)) + a,
        rot @ Vector((-wx, hy, d.length)) + a,
    ]
    faces = [
        (0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4),
        (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7),
    ]
    return _finish(name, verts, faces, mat_name, collection, [False] * len(faces))


def sphere(name, center, radius, mat_name, collection, seg=8, rings=5):
    c = Vector(center)
    verts = []
    for r in range(rings + 1):
        phi = math.pi * r / rings
        z = math.cos(phi) * radius
        rr = math.sin(phi) * radius
        for i in range(seg):
            theta = 2.0 * math.pi * i / seg
            verts.append(c + Vector((math.cos(theta) * rr, math.sin(theta) * rr, z)))
    faces = []
    for r in range(rings):
        for i in range(seg):
            j = (i + 1) % seg
            a = r * seg + i
            b = r * seg + j
            d = (r + 1) * seg + j
            e = (r + 1) * seg + i
            faces.append((a, b, d, e))
    return _finish(name, verts, faces, mat_name, collection)


def torus(name, center, major_r, minor_r, mat_name, collection,
          axis=(0, 0, 1), major_seg=20, minor_seg=6):
    rot = _axis_matrix(axis)
    c = Vector(center)
    verts = []
    for i in range(major_seg):
        u = 2.0 * math.pi * i / major_seg
        for j in range(minor_seg):
            v = 2.0 * math.pi * j / minor_seg
            rr = major_r + minor_r * math.cos(v)
            p = Vector((math.cos(u) * rr, math.sin(u) * rr, minor_r * math.sin(v)))
            verts.append(rot @ p + c)
    faces = []
    for i in range(major_seg):
        ni = (i + 1) % major_seg
        for j in range(minor_seg):
            nj = (j + 1) % minor_seg
            faces.append((i * minor_seg + j, ni * minor_seg + j,
                          ni * minor_seg + nj, i * minor_seg + nj))
    return _finish(name, verts, faces, mat_name, collection)


def ring_slab(name, center, inner_r, outer_r, thickness, mat_name, collection, seg=28):
    cx, cy, cz = center
    h = thickness * 0.5
    verts = []
    for z in (-h, h):
        for r in (inner_r, outer_r):
            for i in range(seg):
                a = 2.0 * math.pi * i / seg
                verts.append(Vector((cx + math.cos(a) * r, cy + math.sin(a) * r, cz + z)))
    faces = []
    for i in range(seg):
        j = (i + 1) % seg
        faces.append((i, j, seg + j, seg + i))
        faces.append((2 * seg + i, 2 * seg + j, 3 * seg + j, 3 * seg + i))
        faces.append((i, 2 * seg + i, 2 * seg + j, j))
        faces.append((seg + i, seg + j, 3 * seg + j, 3 * seg + i))
    return _finish(name, verts, faces, mat_name, collection)


def rivet_line(name, p1, p2, spacing, radius, mat_name, collection, normal=(0, 0, 1)):
    a = Vector(p1)
    b = Vector(p2)
    d = b - a
    if d.length < spacing:
        return
    count = max(2, int(d.length / spacing) + 1)
    n = Vector(normal).normalized() * (radius * 0.45)
    for i in range(count):
        p = a + d * (i / float(count - 1))
        sphere("%s_%02d" % (name, i), p + n, radius, mat_name, collection, seg=6, rings=4)


def bolt_ring(name, center, radius, count, bolt_r, mat_name, collection):
    c = Vector(center)
    for i in range(count):
        a = 2.0 * math.pi * i / count
        sphere("%s_%02d" % (name, i),
               c + Vector((math.cos(a) * radius, math.sin(a) * radius, 0.0)),
               bolt_r, mat_name, collection, seg=6, rings=4)


def bp(s, x=0.0, h=0.0):
    return BOOM_PIVOT + BOOM_FWD * s + Vector((x, 0.0, 0.0)) + BOOM_UP * h


def ep(s, x=0.0, h=0.0):
    return EXT_PIVOT + BOOM_FWD * s + Vector((x, 0.0, 0.0)) + BOOM_UP * h


def marker(name, position, size=0.6):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = "PLAIN_AXES"
    empty.empty_display_size = size
    empty.location = position
    col("60_MARKERS").objects.link(empty)
    return empty


def crate(name, center, size, collection, wood="M_DOCK_Crate", hang=False):
    cx, cy, cz = center
    sx, sy, sz = size
    hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
    parts = []

    parts.append(box(name + "_Core", (cx, cy, cz),
                     (sx * 0.965, sy * 0.965, sz * 0.965), wood, collection))

    for sx_sign in (-1.0, 1.0):
        for sy_sign in (-1.0, 1.0):
            parts.append(box(name + "_Corner_%d%d" % (int(sx_sign > 0), int(sy_sign > 0)),
                             (cx + sx_sign * (hx - 0.07), cy + sy_sign * (hy - 0.07), cz),
                             (0.14, 0.14, sz + 0.03), "M_DOCK_Steel_Deep", collection))

    for i in range(4):
        z = cz - hz + sz * (i + 0.5) / 4.0
        parts.append(box(name + "_SlatX_%d" % i, (cx, cy + hy + 0.015, z),
                         (sx * 0.90, 0.05, sz * 0.17), "M_DOCK_Crate_Dark", collection))
        parts.append(box(name + "_SlatXb_%d" % i, (cx, cy - hy - 0.015, z),
                         (sx * 0.90, 0.05, sz * 0.17), "M_DOCK_Crate_Dark", collection))
        parts.append(box(name + "_SlatY_%d" % i, (cx + hx + 0.015, cy, z),
                         (0.05, sy * 0.90, sz * 0.17), "M_DOCK_Crate_Dark", collection))
        parts.append(box(name + "_SlatYb_%d" % i, (cx - hx - 0.015, cy, z),
                         (0.05, sy * 0.90, sz * 0.17), "M_DOCK_Crate_Dark", collection))

    for sx_sign in (-1.0, 1.0):
        parts.append(box(name + "_Band_%d" % int(sx_sign > 0),
                         (cx + sx_sign * sx * 0.26, cy, cz),
                         (0.07, sy + 0.06, sz + 0.06), "M_DOCK_Steel_Rust", collection))
    parts.append(box(name + "_BandY", (cx, cy, cz), (sx + 0.06, 0.07, sz + 0.06),
                     "M_DOCK_Steel_Rust", collection))

    parts.append(box(name + "_Label", (cx, cy - hy - 0.055, cz + hz * 0.18),
                     (sx * 0.46, 0.02, sz * 0.20), "M_DOCK_Safety", collection))
    for i in range(3):
        parts.append(box(name + "_Stripe_%d" % i,
                         (cx + (i - 1) * sx * 0.42, cy - hy - 0.07, cz - hz * 0.42),
                         (sx * 0.16, 0.02, sz * 0.12), "M_DOCK_Safety", collection,
                         rot_z=math.radians(45)))

    for sx_sign in (-1.0, 1.0):
        parts.append(rod(name + "_Rope_%d" % int(sx_sign > 0),
                         (cx + sx_sign * hx, cy - hy * 0.55, cz + hz + 0.02),
                         (cx + sx_sign * hx, cy + hy * 0.55, cz + hz + 0.02),
                         0.035, "M_DOCK_Rope", collection, seg=6))

    if hang:
        for i, (ox, oy) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
            parts.append(rod(name + "_LiftRope_%d" % i,
                             (cx + ox * hx * 0.55, cy + oy * hy * 0.55, cz + hz),
                             (cx, cy, cz + hz + 0.55), 0.022,
                             "M_DOCK_Rope", collection, seg=6))

    merged = join(parts, name)
    merged.data.transform(Matrix.Translation(-Vector(center)))
    merged.location = center
    bpy.context.view_layer.update()
    return merged


# ---------------------------------------------------------------------------
# Static dock rails
# ---------------------------------------------------------------------------

def build_rails():
    c = col("00_RAILS")
    length = 32.0
    for side in (-1.0, 1.0):
        y = side * 3.9
        box("Rail_Foot_%+d" % int(side), (0, y, 0.05), (length, 0.42, 0.10),
            "M_DOCK_Steel_Rust", c)
        box("Rail_Web_%+d" % int(side), (0, y, 0.16), (length, 0.16, 0.12),
            "M_DOCK_Steel_Deep", c)
        box("Rail_Head_%+d" % int(side), (0, y, 0.28), (length, 0.26, 0.10),
            "M_DOCK_Steel_Iron", c)
        rivet_line("Rail_Rivet_A_%+d" % int(side), (-14.6, y + side * 0.22, 0.29),
                   (14.6, y + side * 0.22, 0.29), 1.1, 0.042,
                   "M_DOCK_Steel_Deep", c, normal=(0, 0, 0.04))
        for i in range(5):
            x = -12.0 + i * 6.0
            box("Rail_Clamp_%+d_%d" % (int(side), i), (x, y, 0.36),
                (0.62, 0.62, 0.12), "M_DOCK_Steel_Deep", c)
            for bx in (-0.22, 0.22):
                cyl("Rail_Bolt_%+d_%d_%d" % (int(side), i, int(bx > 0)),
                    (x + bx, y + side * 0.18, 0.43), 0.045, 0.05,
                    "M_DOCK_Brass", c, axis=(0, 0, 1), seg=6)

    for i in range(16):
        x = -15.0 + i * 2.0
        box("Sleeper_%02d" % i, (x, 0.0, 0.07), (0.56, 8.9, 0.16),
            "M_DOCK_Steel_Deep", c)
        for side in (-1.0, 1.0):
            box("Sleeper_Plate_%02d_%+d" % (i, int(side)),
                (x, side * 3.9, 0.17), (0.34, 0.62, 0.05),
                "M_DOCK_Steel_Rust", c)

    box("Cable_Trough", (0, 0, 0.09), (29.0, 0.62, 0.10), "M_DOCK_Steel_Deep", c)
    for i in range(10):
        x = -13.0 + i * 2.9
        box("Trough_Cover_%02d" % i, (x, 0, 0.16), (2.55, 0.86, 0.07),
            "M_DOCK_Deck", c)
        for bx in (-1.18, 1.18):
            cyl("Trough_Bolt_%02d_%d" % (i, int(bx > 0)),
                (x + bx, 0, 0.21), 0.04, 0.04, "M_DOCK_Brass", c,
                axis=(0, 0, 1), seg=6)

    for side in (-1.0, 1.0):
        x = side * 15.9
        box("Buffer_Base_%+d" % int(side), (x, 0.0, 0.55), (0.6, 8.9, 0.9),
            "M_DOCK_Steel_Deep", c)
        for ry in (-3.9, 3.9):
            box("Buffer_Pad_%+d_%+d" % (int(side), int(ry > 0)),
                (x - side * 0.55, ry, 0.62), (0.32, 0.9, 0.72),
                "M_DOCK_Steel_Rust", c)
            for k in range(3):
                cyl("Buffer_Spring_%+d_%+d_%d" % (int(side), int(ry > 0), k),
                    (x + side * (0.18 + k * 0.12), ry, 0.62), 0.13, 0.09,
                    "M_DOCK_Steel_Deep", c, axis=(1, 0, 0), seg=10)
            box("Buffer_Stripe_%+d_%+d" % (int(side), int(ry > 0)),
                (x, ry, 0.95), (0.62, 0.9, 0.12), "M_DOCK_Safety", c)


# ---------------------------------------------------------------------------
# Moving rail carriage
# ---------------------------------------------------------------------------

def build_carriage():
    c = col("10_CARRIAGE")
    parts = []

    for side in (-1.0, 1.0):
        parts.append(box("Frame_Girder_%+d" % int(side), (0, side * 3.1, 1.02),
                         (9.8, 0.52, 0.88), "M_DOCK_Steel_Iron", c))
        rivet_line("Frame_Rivet_%+d" % int(side), (-4.4, side * 3.38, 1.10),
                   (4.4, side * 3.38, 1.10), 0.52, 0.045,
                   "M_DOCK_Steel_Deep", c, normal=(0, side * 0.05, 0.0))
        parts.append(box("Frame_Skirt_%+d" % int(side), (0, side * 3.36, 0.62),
                         (9.0, 0.12, 0.55), "M_DOCK_Steel_Deep", c))

    for x in (-3.2, 0.0, 3.2):
        parts.append(box("Crossbeam_%+d" % int(x * 10), (x, 0, 1.04),
                         (0.58, 7.3, 0.66), "M_DOCK_Steel_Iron", c))

    parts.append(box("Deck", (0, 0, 1.50), (9.2, 7.2, 0.14), "M_DOCK_Deck", c))
    parts.append(box("Deck_Trim_Front", (0, -3.62, 1.56), (9.2, 0.14, 0.12),
                     "M_DOCK_Safety", c))
    parts.append(box("Deck_Trim_Back", (0, 3.62, 1.56), (9.2, 0.14, 0.12),
                     "M_DOCK_Safety", c))
    for side in (-1.0, 1.0):
        parts.append(box("Deck_Trim_Side_%+d" % int(side),
                         (4.58 * side, 0, 1.56), (0.14, 7.2, 0.12),
                         "M_DOCK_Safety", c))

    for x in (-3.3, 3.3):
        for side in (-1.0, 1.0):
            y = side * 3.9
            parts.append(cyl("Wheel_%d_%d" % (int(x * 10), int(side)),
                             (x, y, 0.66), 0.66, 0.52, "M_DOCK_Steel_Deep", c,
                             axis=(0, 1, 0), seg=18))
            parts.append(cyl("Wheel_Flange_%d_%d" % (int(x * 10), int(side)),
                             (x, y - side * 0.30, 0.66), 0.74, 0.08,
                             "M_DOCK_Steel_Rust", c, axis=(0, 1, 0), seg=18))
            parts.append(cyl("Wheel_Hub_%d_%d" % (int(x * 10), int(side)),
                             (x, y, 0.66), 0.22, 0.56, "M_DOCK_Brass", c,
                             axis=(0, 1, 0), seg=12))
            parts.append(box("Axle_Housing_%d_%d" % (int(x * 10), int(side)),
                             (x, y - side * 0.45, 0.92), (1.05, 0.42, 0.58),
                             "M_DOCK_Steel_Iron", c))
            parts.append(box("Spring_%d_%d" % (int(x * 10), int(side)),
                             (x, y - side * 0.28, 1.18), (1.15, 0.36, 0.32),
                             "M_DOCK_Steel_Rust", c))

    for x in (-4.55, 4.55):
        parts.append(box("Sweeper_%+d" % int(x), (x, 0, 0.28), (0.16, 8.3, 0.5),
                         "M_DOCK_Steel_Deep", c, rot_z=math.radians(8)))
        parts.append(box("Sweeper_Stripe_%+d" % int(x), (x, 0, 0.55),
                         (0.18, 8.3, 0.10), "M_DOCK_Safety", c))

    # Diesel power pack
    parts.append(box("Engine_Skid", (-2.25, -0.15, 1.70), (3.9, 2.6, 0.24),
                     "M_DOCK_Steel_Deep", c))
    parts.append(box("Engine_Block", (-2.25, -0.15, 2.55), (3.45, 2.2, 1.5),
                     "M_DOCK_Steel_Iron", c))
    for i in range(4):
        parts.append(box("Engine_Head_%d" % i, (-3.55 + i * 0.85, -0.15, 3.42),
                         (0.70, 1.75, 0.30), "M_DOCK_Steel_Deep", c))
    for side in (-1.0, 1.0):
        parts.append(box("Engine_Vent_%+d" % int(side),
                         (-2.25, -0.15 + side * 1.13, 2.55), (3.1, 0.10, 1.05),
                         "M_DOCK_Steel_Deep", c))
        for i in range(5):
            parts.append(box("Engine_Louver_%+d_%d" % (int(side), i),
                             (-3.0 + i * 0.38, -0.15 + side * 1.19, 2.55),
                             (0.26, 0.04, 0.92), "M_DOCK_Brass", c))
    parts.append(box("Engine_Grille_Frame", (-4.02, -0.15, 2.55),
                     (0.12, 2.35, 1.55), "M_DOCK_Brass", c))
    for i in range(8):
        parts.append(box("Engine_Grille_%d" % i, (-4.10, -0.15 + (i - 3.5) * 0.25, 2.55),
                         (0.04, 0.12, 1.35), "M_DOCK_Steel_Deep", c))
    parts.append(cyl("Exhaust_Stack", (-3.45, 0.95, 4.35), 0.30, 2.1,
                     "M_DOCK_Steel_Deep", c, seg=16))
    parts.append(cyl("Exhaust_Cap", (-3.45, 0.95, 5.42), 0.38, 0.20,
                     "M_DOCK_Steel_Rust", c, seg=16, radius_top=0.28))
    parts.append(torus("Exhaust_Band_A", (-3.45, 0.95, 3.95), 0.31, 0.06,
                       "M_DOCK_Copper", c, major_seg=16, minor_seg=5))
    parts.append(torus("Exhaust_Band_B", (-3.45, 0.95, 4.85), 0.31, 0.06,
                       "M_DOCK_Copper", c, major_seg=16, minor_seg=5))
    parts.append(rod("Exhaust_Elbow", (-3.25, 0.35, 3.35), (-3.45, 0.95, 3.9),
                     0.26, "M_DOCK_Steel_Deep", c, seg=12))

    parts.append(cyl("Fuel_Tank", (-2.25, -2.35, 2.12), 0.58, 2.3,
                     "M_DOCK_Steel_Rust", c, axis=(1, 0, 0), seg=16))
    for x in (-3.05, -2.25, -1.45):
        parts.append(torus("Fuel_Band_%+d" % int(x * 10), (x, -2.35, 2.12),
                           0.59, 0.045, "M_DOCK_Steel_Deep", c,
                           axis=(1, 0, 0), major_seg=16, minor_seg=5))
    parts.append(cyl("Fuel_Filler", (-2.25, -2.35, 2.72), 0.10, 0.16,
                     "M_DOCK_Brass", c, seg=8))

    # Steam boiler
    parts.append(box("Boiler_Base", (2.75, 2.05, 1.73), (1.7, 1.7, 0.28),
                     "M_DOCK_Steel_Deep", c))
    parts.append(cyl("Boiler_Shell", (2.75, 2.05, 2.85), 0.74, 2.1,
                     "M_DOCK_Copper", c, seg=20))
    parts.append(sphere("Boiler_Dome", (2.75, 2.05, 3.92), 0.58,
                        "M_DOCK_Brass", c, seg=16, rings=8))
    for z in (2.10, 2.75, 3.40):
        parts.append(torus("Boiler_Band_%d" % int(z * 100), (2.75, 2.05, z),
                           0.755, 0.055, "M_DOCK_Brass", c,
                           major_seg=20, minor_seg=5))
    parts.append(cyl("Boiler_Chimney", (3.15, 2.35, 4.35), 0.16, 0.7,
                     "M_DOCK_Steel_Deep", c, seg=10))
    parts.append(cyl("Boiler_Gauge", (3.44, 1.80, 3.05), 0.19, 0.16,
                     "M_DOCK_Brass", c, axis=(1, 0, 0), seg=14))
    parts.append(cyl("Boiler_Gauge_Face", (3.54, 1.80, 3.05), 0.15, 0.03,
                     "M_DOCK_Light", c, axis=(1, 0, 0), seg=14))
    parts.append(rod("Boiler_Pipe_A", (2.10, 2.05, 3.55), (1.55, 2.05, 3.55),
                     0.11, "M_DOCK_Copper", c, seg=10))
    parts.append(rod("Boiler_Pipe_B", (1.55, 2.05, 3.55), (1.55, 1.25, 3.55),
                     0.11, "M_DOCK_Copper", c, seg=10))
    parts.append(rod("Boiler_Pipe_C", (1.55, 1.25, 3.55), (1.55, 1.25, 2.10),
                     0.11, "M_DOCK_Copper", c, seg=10))
    parts.append(torus("Boiler_Valve_Wheel", (1.55, 1.15, 2.55), 0.26, 0.045,
                       "M_DOCK_Brass", c, axis=(0, 1, 0), major_seg=14, minor_seg=5))
    parts.append(rod("Boiler_Valve_Stem", (1.55, 1.20, 2.55), (1.55, 1.52, 2.55),
                     0.05, "M_DOCK_Brass", c, seg=8))

    # Toolbox and deck extras
    parts.append(box("Toolbox", (1.05, -2.55, 1.95), (1.5, 0.8, 0.75),
                     "M_DOCK_Steel_Rust", c))
    parts.append(box("Toolbox_Lid", (1.05, -2.55, 2.36), (1.56, 0.86, 0.10),
                     "M_DOCK_Steel_Deep", c))
    for x in (-0.2, 2.3):
        parts.append(box("Step_%+d" % int(x * 10), (x, -3.05, 1.05),
                         (1.1, 0.55, 0.10), "M_DOCK_Deck", c))

    # Deck railing
    rail_points = [
        (-4.45, -3.55), (4.45, -3.55), (4.45, 3.55), (-4.45, 3.55),
    ]
    for i in range(len(rail_points)):
        a = Vector((rail_points[i][0], rail_points[i][1], 1.58))
        b = Vector((rail_points[(i + 1) % len(rail_points)][0],
                    rail_points[(i + 1) % len(rail_points)][1], 1.58))
        segments = max(2, int((b - a).length / 1.6))
        for k in range(segments + 1):
            p = a.lerp(b, k / float(segments))
            parts.append(rod("Rail_Post_%d_%d" % (i, k), p, p + Vector((0, 0, 0.95)),
                             0.045, "M_DOCK_Steel_Rust", c, seg=6))
        parts.append(rod("Rail_Top_%d" % i, a + Vector((0, 0, 0.95)),
                         b + Vector((0, 0, 0.95)), 0.035, "M_DOCK_Steel_Iron", c, seg=6))
        parts.append(rod("Rail_Mid_%d" % i, a + Vector((0, 0, 0.50)),
                         b + Vector((0, 0, 0.50)), 0.025, "M_DOCK_Steel_Iron", c, seg=6))

    # Ladder to the deck
    for k in range(7):
        z = 0.35 + k * 0.20
        parts.append(box("Ladder_Rung_%d" % k, (4.78, -1.8, z), (0.10, 0.62, 0.05),
                         "M_DOCK_Steel_Rust", c))
    for side in (-1.0, 1.0):
        parts.append(rod("Ladder_Rail_%+d" % int(side),
                         (4.78, -1.8 + side * 0.30, 0.15),
                         (4.78, -1.8 + side * 0.30, 1.55),
                         0.035, "M_DOCK_Steel_Deep", c, seg=6))

    # Warm work lamps
    for i, (x, y) in enumerate(((-4.35, -3.45), (4.35, 3.45))):
        parts.append(box("Worklamp_Bracket_%d" % i, (x, y, 3.05), (0.12, 0.12, 0.9),
                         "M_DOCK_Steel_Deep", c))
        parts.append(cyl("Worklamp_Shade_%d" % i, (x, y, 3.55), 0.22, 0.24,
                         "M_DOCK_Steel_Rust", c, radius_top=0.30, seg=10))
        parts.append(sphere("Worklamp_Bulb_%d" % i, (x, y, 3.47), 0.10,
                            "M_DOCK_Light", c, seg=8, rings=5))

    joined = join(parts, "DockCrane_Carriage")
    joined.location = (0, 0, 0)
    return joined


# ---------------------------------------------------------------------------
# Slew / superstructure
# ---------------------------------------------------------------------------

def build_slew():
    c = col("20_SLEW")
    parts = []

    parts.append(cyl("Slew_Bearing", (0, 0, 0.10), 2.62, 0.30,
                     "M_DOCK_Steel_Deep", c, seg=32))
    parts.append(torus("Slew_Gear_Ring", (0, 0, 0.02), 2.52, 0.13,
                       "M_DOCK_Brass", c, axis=(0, 0, 1), major_seg=32, minor_seg=6))
    parts.append(cyl("Slew_Plate", (0, 0, 0.33), 2.34, 0.18, "M_DOCK_Deck", c, seg=28))
    bolt_ring("Slew_Bolt", (0, 0, 0.43), 2.20, 28, 0.055, "M_DOCK_Brass", c)

    parts.append(box("House", (0, 0.85, 1.55), (3.0, 3.7, 2.1),
                     "M_DOCK_Steel_Iron", c))
    parts.append(box("House_Roof", (0, 0.85, 2.68), (3.2, 3.9, 0.16),
                     "M_DOCK_Steel_Deep", c))
    parts.append(box("House_Door", (0, -1.02, 1.55), (0.92, 0.12, 1.65),
                     "M_DOCK_Steel_Deep", c))
    parts.append(torus("House_Door_Wheel", (0, -1.12, 1.75), 0.20, 0.04,
                       "M_DOCK_Brass", c, axis=(0, 1, 0), major_seg=12, minor_seg=5))
    for side in (-1.0, 1.0):
        parts.append(box("House_Vent_%+d" % int(side),
                         (side * 1.53, 0.85, 1.85), (0.06, 1.2, 0.75),
                         "M_DOCK_Steel_Deep", c))
        for i in range(4):
            parts.append(box("House_Louver_%+d_%d" % (int(side), i),
                             (side * 1.57, 0.85, 1.58 + i * 0.19),
                             (0.04, 1.05, 0.07), "M_DOCK_Brass", c))
    rivet_line("House_Rivet", (-1.35, -1.03, 2.50), (1.35, -1.03, 2.50),
               0.34, 0.045, "M_DOCK_Brass", c, normal=(0, -0.05, 0))

    # Operator cab
    cab_cx, cab_cy = 2.15, -1.35
    parts.append(box("Cab_Floor", (cab_cx, cab_cy, 1.82), (2.30, 2.55, 0.16),
                     "M_DOCK_Deck", c))
    parts.append(box("Cab_Roof", (cab_cx, cab_cy, 3.28), (2.50, 2.75, 0.16),
                     "M_DOCK_Steel_Deep", c))
    for side in (-1.0, 1.0):
        parts.append(box("Cab_Side_%+d" % int(side),
                         (cab_cx + side * 1.13, cab_cy, 2.58),
                         (0.10, 2.55, 1.35), "M_DOCK_Steel_Iron", c))
        parts.append(box("Cab_Window_%+d" % int(side),
                         (cab_cx + side * 1.19, cab_cy, 2.74),
                         (0.04, 1.75, 0.80), "M_DOCK_Glass", c))
        parts.append(box("Cab_Window_Frame_A_%+d" % int(side),
                         (cab_cx + side * 1.21, cab_cy, 3.16),
                         (0.05, 1.85, 0.07), "M_DOCK_Brass", c))
        parts.append(box("Cab_Window_Frame_B_%+d" % int(side),
                         (cab_cx + side * 1.21, cab_cy, 2.32),
                         (0.05, 1.85, 0.07), "M_DOCK_Brass", c))
    parts.append(box("Cab_Back", (cab_cx, cab_cy + 1.24, 2.58), (2.30, 0.10, 1.35),
                     "M_DOCK_Steel_Iron", c))
    parts.append(box("Cab_Front_Glass", (cab_cx, cab_cy - 1.31, 2.62),
                     (2.20, 0.08, 1.18), "M_DOCK_Glass", c,
                     rot_x=math.radians(-10)))
    for z in (2.01, 3.22):
        parts.append(box("Cab_Front_Frame_%d" % int(z * 100),
                         (cab_cx, cab_cy - 1.37, z), (2.32, 0.10, 0.09),
                         "M_DOCK_Brass", c))
    for x in (cab_cx - 1.12, cab_cx, cab_cx + 1.12):
        parts.append(box("Cab_Front_Post_%d" % int(x * 10),
                         (x, cab_cy - 1.36, 2.62), (0.08, 0.10, 1.22),
                         "M_DOCK_Brass", c))
    parts.append(box("Cab_Seat", (cab_cx, cab_cy + 0.35, 2.18), (0.70, 0.62, 0.48),
                     "M_DOCK_Crate_Dark", c))
    parts.append(box("Cab_Console", (cab_cx, cab_cy - 0.85, 2.10), (1.25, 0.45, 0.42),
                     "M_DOCK_Steel_Deep", c))
    parts.append(cyl("Cab_Gauge_1", (cab_cx - 0.32, cab_cy - 1.08, 2.34), 0.11, 0.05,
                     "M_DOCK_Brass", c, axis=(0, 1, 0), seg=10))
    parts.append(cyl("Cab_Gauge_2", (cab_cx + 0.22, cab_cy - 1.08, 2.34), 0.09, 0.05,
                     "M_DOCK_Brass", c, axis=(0, 1, 0), seg=10))
    parts.append(rod("Cab_Lever", (cab_cx + 0.38, cab_cy - 0.82, 2.28),
                     (cab_cx + 0.48, cab_cy - 0.68, 2.62), 0.03,
                     "M_DOCK_Brass", c, seg=6))
    parts.append(box("Cab_Lamp", (cab_cx, cab_cy - 1.34, 3.10), (0.22, 0.10, 0.18),
                     "M_DOCK_Light", c))
    parts.append(cyl("Cab_Beacon", (cab_cx + 0.90, cab_cy + 1.05, 3.48), 0.12, 0.18,
                     "M_DOCK_Light", c, seg=10))
    parts.append(cyl("Cab_Beacon_Base", (cab_cx + 0.90, cab_cy + 1.05, 3.38),
                     0.15, 0.06, "M_DOCK_Brass", c, seg=10))

    # A-frame mast and boom hinge ears
    for side in (-1.0, 1.0):
        parts.append(beam("Mast_Leg_%+d" % int(side),
                          (side * 1.28, 2.35, 0.55), (side * 0.62, -0.45, 5.15),
                          0.28, 0.34, "M_DOCK_Steel_Iron", c))
        parts.append(beam("Mast_Brace_%+d" % int(side),
                          (side * 1.18, 1.35, 1.15), (side * 0.66, -0.20, 3.45),
                          0.16, 0.18, "M_DOCK_Steel_Deep", c))
        parts.append(box("Boom_Hinge_Ear_%+d" % int(side),
                         (side * 0.78, -1.12, 3.55), (0.22, 0.95, 1.10),
                         "M_DOCK_Steel_Deep", c))
    parts.append(beam("Mast_Cross_A", (-0.62, -0.45, 5.15), (0.62, -0.45, 5.15),
                      0.20, 0.22, "M_DOCK_Steel_Rust", c))
    parts.append(beam("Mast_Cross_B", (-1.05, 0.85, 3.20), (1.05, 0.85, 3.20),
                      0.18, 0.20, "M_DOCK_Steel_Rust", c))
    parts.append(cyl("Boom_Hinge_Pin", (0, -1.12, 3.55), 0.30, 1.70,
                     "M_DOCK_Brass", c, axis=(1, 0, 0), seg=16))
    for side in (-1.0, 1.0):
        parts.append(cyl("Boom_Hinge_Cap_%+d" % int(side),
                         (side * 0.86, -1.12, 3.55), 0.36, 0.10,
                         "M_DOCK_Steel_Rust", c, axis=(1, 0, 0), seg=16))
    parts.append(box("Mast_Crown", (0, -0.42, 5.32), (1.55, 0.42, 0.30),
                     "M_DOCK_Steel_Deep", c))
    for side in (-1.0, 1.0):
        parts.append(cyl("Mast_Sheave_%+d" % int(side),
                         (side * 0.42, -0.42, 5.55), 0.22, 0.12,
                         "M_DOCK_Brass", c, axis=(1, 0, 0), seg=12))

    # Counterweight
    parts.append(box("Counterweight", (0, 3.35, 1.52), (3.35, 1.75, 2.15),
                     "M_DOCK_Steel_Deep", c))
    parts.append(box("Counterweight_Cap", (0, 3.35, 2.66), (3.55, 1.95, 0.16),
                     "M_DOCK_Steel_Iron", c))
    parts.append(box("Counterweight_Plate", (0, 2.43, 1.55), (1.55, 0.08, 0.85),
                     "M_DOCK_Brass", c))
    for i in range(3):
        parts.append(box("Counterweight_Stripe_%d" % i, (-0.9 + i * 0.9, 4.24, 1.20),
                         (0.55, 0.04, 0.38), "M_DOCK_Safety", c,
                         rot_z=math.radians(45)))
    rivet_line("Counterweight_Rivet", (-1.45, 4.23, 2.45), (1.45, 4.23, 2.45),
               0.30, 0.05, "M_DOCK_Brass", c, normal=(0, 0.05, 0))

    # Platform railings
    rail_a = Vector((2.15, -2.72, 0.42))
    rail_b = Vector((2.15, 0.10, 0.42))
    for i in range(4):
        p = rail_a.lerp(rail_b, i / 3.0)
        parts.append(rod("Platform_Post_%d" % i, p, p + Vector((0, 0, 0.95)),
                         0.040, "M_DOCK_Steel_Rust", c, seg=6))
    parts.append(rod("Platform_Rail", rail_a + Vector((0, 0, 0.95)),
                     rail_b + Vector((0, 0, 0.95)), 0.032,
                     "M_DOCK_Steel_Iron", c, seg=6))

    # Steam whistle and pipes on the house
    parts.append(cyl("Whistle", (1.05, 2.10, 3.05), 0.13, 0.55,
                     "M_DOCK_Brass", c, seg=10))
    parts.append(cyl("Whistle_Cap", (1.05, 2.10, 3.36), 0.18, 0.10,
                     "M_DOCK_Copper", c, seg=10))
    parts.append(rod("House_Pipe", (-1.20, 2.30, 2.60), (-1.20, 2.30, 3.55),
                     0.09, "M_DOCK_Copper", c, seg=8))
    parts.append(rod("House_Pipe_Elbow", (-1.20, 2.30, 3.55), (-0.10, 2.30, 3.55),
                     0.09, "M_DOCK_Copper", c, seg=8))
    parts.append(torus("House_Pipe_Band", (-1.20, 2.30, 3.00), 0.10, 0.03,
                       "M_DOCK_Brass", c, axis=(0, 0, 1), major_seg=10, minor_seg=4))

    joined = join(parts, "DockCrane_Slew")
    joined.location = (0, 0, 2.05)
    return joined


# ---------------------------------------------------------------------------
# Boom, telescopic jib
# ---------------------------------------------------------------------------

def build_boom():
    c = col("30_BOOM")
    parts = []

    # Heavy yoke around the hinge
    parts.append(box("Boom_Yoke", bp(0.47, 0, 0.0), (1.75, 1.15, 1.30),
                     "M_DOCK_Steel_Deep", c, rot_x=-BOOM_ANGLE))
    parts.append(cyl("Boom_Yoke_Hub", bp(0.15, 0, 0), 0.36, 1.55,
                     "M_DOCK_Brass", c, axis=(1, 0, 0), seg=16))
    parts.append(box("Boom_Warning", bp(1.18, 0, 0.58), (1.3, 1.0, 0.06),
                     "M_DOCK_Safety", c, rot_x=-BOOM_ANGLE))

    # Main box girder chords
    for sx in (-0.62, 0.62):
        for hz in (-0.52, 0.52):
            parts.append(beam("Boom_Chord_%d_%d" % (int(sx > 0), int(hz > 0)),
                              bp(0.35, sx, hz), bp(6.55, sx * 0.82, hz * 0.84),
                              0.17, 0.17, "M_DOCK_Steel_Iron", c))

    # Side lattice
    nodes = [0.45, 1.55, 2.65, 3.75, 4.85, 5.95, 6.55]
    for side in (-1.0, 1.0):
        for i in range(len(nodes) - 1):
            s0, s1 = nodes[i], nodes[i + 1]
            w0 = 0.58 - s0 * 0.026
            w1 = 0.58 - s1 * 0.026
            parts.append(rod("Boom_Diag_%+d_%d" % (int(side), i),
                             bp(s0, side * w0, -0.42), bp(s1, side * w1, 0.42),
                             0.050, "M_DOCK_Brass", c, seg=6))
            parts.append(rod("Boom_Post_%+d_%d" % (int(side), i),
                             bp(s0, side * w0, -0.46), bp(s0, side * w0, 0.46),
                             0.045, "M_DOCK_Steel_Deep", c, seg=6))
            parts.append(beam("Boom_Cross_%d" % i,
                              bp(s0, -w0, -0.46), bp(s0, w0, -0.46),
                              0.10, 0.10, "M_DOCK_Steel_Deep", c))

    # Top walkway with handrail
    parts.append(box("Boom_Walkway", (bp(3.25, 0, 0.62)), (0.72, 6.0, 0.06),
                     "M_DOCK_Deck", c, rot_x=-BOOM_ANGLE))
    for i in range(5):
        s = 0.9 + i * 1.3
        for sx in (-0.32, 0.32):
            p = bp(s, sx, 0.64)
            parts.append(rod("Boom_Rail_Post_%d_%d" % (i, int(sx > 0)),
                             p, bp(s, sx, 1.18), 0.028,
                             "M_DOCK_Steel_Rust", c, seg=6))
    for sx in (-0.32, 0.32):
        parts.append(rod("Boom_Rail_Top_%+d" % int(sx > 0),
                         bp(0.9, sx, 1.18), bp(6.0, sx, 1.18), 0.025,
                         "M_DOCK_Steel_Iron", c, seg=6))

    # Hydraulic cylinder
    parts.append(cyl("Boom_Hydraulic_Barrel", bp(2.35, 0, 0.92),
                     0.17, 3.1, "M_DOCK_Brass", c, axis=BOOM_FWD, seg=14))
    parts.append(rod("Boom_Hydraulic_Rod", bp(0.75, 0, 0.92),
                     bp(4.15, 0, 0.92), 0.085, "M_DOCK_Steel_Deep", c, seg=10))
    parts.append(torus("Boom_Hydraulic_Collar", bp(1.0, 0, 0.92), 0.19, 0.04,
                       "M_DOCK_Copper", c, axis=BOOM_FWD, major_seg=14, minor_seg=5))

    # Brass pressure pipes along the top
    for sx in (-0.22, 0.22):
        parts.append(rod("Boom_Pipe_%+d" % int(sx > 0), bp(0.5, sx, 0.82),
                         bp(6.0, sx, 0.82), 0.040, "M_DOCK_Copper", c, seg=6))

    rivet_line("Boom_Rivet", bp(0.55, -0.55, 0.58), bp(6.2, -0.45, 0.58),
               0.42, 0.035, "M_DOCK_Steel_Deep", c,
               normal=tuple(BOOM_UP))

    joined = join(parts, "DockCrane_Boom")
    joined.data.transform(Matrix.Translation(-BOOM_PIVOT))
    joined.location = BOOM_PIVOT
    return joined


def build_telescope():
    c = col("30_BOOM")
    parts = []
    length = 7.0
    tail = 3.4

    def lp(s, x=0.0, h=0.0):
        return BOOM_FWD * s + Vector((x, 0.0, 0.0)) + BOOM_UP * h

    # Rear tail stays inside the boom root at full extension, so the jib never
    # visually separates from the boom.
    for sx in (-0.40, 0.40):
        for hz in (-0.34, 0.34):
            parts.append(beam("Jib_TailChord_%d_%d" % (int(sx > 0), int(hz > 0)),
                              lp(-tail, sx * 0.92, hz * 0.92), lp(0.0, sx, hz),
                              0.11, 0.11, "M_DOCK_Steel_Iron", c))
    for side in (-1.0, 1.0):
        for i in range(3):
            s0 = -tail + i * 1.12
            s1 = s0 + 1.12
            parts.append(rod("Jib_TailDiag_%+d_%d" % (int(side), i),
                             lp(s0, side * 0.34, -0.26),
                             lp(s1, side * 0.34, 0.26), 0.032,
                             "M_DOCK_Steel_Deep", c, seg=6))
    for k, s in enumerate((-tail, -2.25, -1.10)):
        parts.append(box("Jib_TailRing_%d" % k, tuple(lp(s, 0, 0)),
                         (0.92, 0.14, 0.82), "M_DOCK_Brass", c,
                         rot_x=-BOOM_ANGLE))
    parts.append(box("Jib_TailCap", tuple(lp(-tail - 0.10, 0, 0)),
                     (0.82, 0.16, 0.72), "M_DOCK_Steel_Deep", c,
                     rot_x=-BOOM_ANGLE))
    parts.append(box("Jib_TailStripe", tuple(lp(-tail + 0.45, 0, 0.44)),
                     (0.62, 0.10, 0.12), "M_DOCK_Safety", c,
                     rot_x=-BOOM_ANGLE))

    # Sleeve collar
    parts.append(box("Jib_Collar", (0, -0.12, 0.0), (1.14, 0.42, 1.02),
                     "M_DOCK_Steel_Deep", c, rot_x=-BOOM_ANGLE))
    for sx in (-0.62, 0.62):
        parts.append(cyl("Jib_Roller_%+d" % int(sx > 0), (sx, -0.12, 0.0),
                         0.15, 0.18, "M_DOCK_Brass", c, axis=(1, 0, 0), seg=10))
    for k in range(3):
        parts.append(box("Jib_Band_%d" % k, tuple(lp(1.6 + k * 2.15, 0, 0)),
                         (0.92, 0.12, 0.82), "M_DOCK_Brass", c,
                         rot_x=-BOOM_ANGLE))

    for sx in (-0.40, 0.40):
        for hz in (-0.34, 0.34):
            parts.append(beam("Jib_Chord_%d_%d" % (int(sx > 0), int(hz > 0)),
                              lp(0.0, sx, hz), lp(length, sx * 0.72, hz * 0.76),
                              0.12, 0.12, "M_DOCK_Steel_Iron", c))

    nodes = [0.35, 1.55, 2.75, 3.95, 5.15, 6.25, 6.95]
    for side in (-1.0, 1.0):
        for i in range(len(nodes) - 1):
            s0, s1 = nodes[i], nodes[i + 1]
            w0 = 0.38 - s0 * 0.010
            w1 = 0.38 - s1 * 0.010
            parts.append(rod("Jib_Diag_%+d_%d" % (int(side), i),
                             lp(s0, side * w0, -0.28),
                             lp(s1, side * w1, 0.28), 0.038,
                             "M_DOCK_Steel_Deep", c, seg=6))
            parts.append(beam("Jib_Cross_%d" % i,
                              lp(s0, -w0, -0.30), lp(s0, w0, -0.30),
                              0.08, 0.08, "M_DOCK_Steel_Deep", c))

    # Tip head, pulley and light
    tip_center = lp(6.85, 0, 0.02)
    parts.append(box("Jib_Tip_Head", tip_center, (1.30, 0.95, 1.02),
                     "M_DOCK_Steel_Deep", c, rot_x=-BOOM_ANGLE))
    pulley = lp(6.98, 0, -0.12)
    parts.append(cyl("Jib_Pulley", pulley, 0.46, 0.18, "M_DOCK_Brass", c,
                     axis=(1, 0, 0), seg=18))
    parts.append(cyl("Jib_Pulley_Hub", pulley, 0.16, 0.34, "M_DOCK_Steel_Deep", c,
                     axis=(1, 0, 0), seg=10))
    for sx in (-0.56, 0.56):
        parts.append(box("Jib_Pulley_Guard_%+d" % int(sx > 0),
                         tuple(pulley + Vector((sx, 0, 0))), (0.08, 0.72, 1.0),
                         "M_DOCK_Steel_Iron", c, rot_x=-BOOM_ANGLE))
    light_p = pulley + BOOM_UP * 0.66 + Vector((0, 0.32, 0))
    parts.append(cyl("Jib_Tip_Light", tuple(light_p),
                     0.13, 0.20, "M_DOCK_Light", c, seg=10))
    parts.append(cyl("Jib_Tip_Light_Base", tuple(light_p - BOOM_UP * 0.12),
                     0.17, 0.06, "M_DOCK_Brass", c, seg=10))
    crate_hook = lp(7.0, 0, -0.55)
    parts.append(box("Jib_Tip_HookPlate", crate_hook, (0.55, 0.16, 0.75),
                     "M_DOCK_Safety", c, rot_x=-BOOM_ANGLE))

    joined = join(parts, "DockCrane_Telescope")
    joined.location = EXT_PIVOT
    return joined


# ---------------------------------------------------------------------------
# Trolley, cable, hook and cargo
# ---------------------------------------------------------------------------

def build_trolley():
    c = col("40_TROLLEY")
    parts = []

    parts.append(box("Trolley_Frame", (0, 0, 0.0), (1.35, 1.05, 0.62),
                     "M_DOCK_Steel_Iron", c))
    parts.append(box("Trolley_Roof", (0, 0, 0.34), (1.48, 1.18, 0.10),
                     "M_DOCK_Steel_Deep", c))
    for sx in (-0.50, 0.50):
        for sy in (-0.42, 0.42):
            parts.append(rod("Trolley_Axle_%d_%d" % (int(sx > 0), int(sy > 0)),
                             (sx, sy - 0.22, 0.0), (sx, sy + 0.22, 0.0),
                             0.09, "M_DOCK_Steel_Deep", c, seg=8))
            parts.append(cyl("Trolley_Roller_%d_%d" % (int(sx > 0), int(sy > 0)),
                             (sx, sy, -0.30), 0.18, 0.30, "M_DOCK_Brass", c,
                             axis=(1, 0, 0), seg=12))
    parts.append(cyl("Trolley_Sheave", (0, 0, -0.42), 0.34, 0.16,
                     "M_DOCK_Brass", c, axis=(1, 0, 0), seg=16))
    parts.append(box("Trolley_Stripe", (0, -0.56, 0.12), (1.0, 0.05, 0.16),
                     "M_DOCK_Safety", c))
    parts.append(cyl("Trolley_Beacon", (0, 0.58, 0.52), 0.10, 0.16,
                     "M_DOCK_Light", c, seg=8))
    parts.append(cyl("Trolley_Beacon_Base", (0, 0.58, 0.42), 0.13, 0.05,
                     "M_DOCK_Brass", c, seg=8))

    joined = join(parts, "DockCrane_Trolley")
    joined.location = TROLLEY_POS
    return joined


def build_cable():
    c = col("40_TROLLEY")
    parts = []
    for sx in (-0.11, 0.11):
        parts.append(cyl("Hoist_Cable_%+d" % int(sx > 0), (sx, 0, -CABLE_LENGTH * 0.5),
                         0.030, CABLE_LENGTH, "M_DOCK_Rope", c, seg=6))
    parts.append(box("Hoist_Cable_Collar", (0, 0, -0.15), (0.38, 0.38, 0.10),
                     "M_DOCK_Brass", c))
    joined = join(parts, "DockCrane_HoistLine")
    joined.location = CABLE_TOP
    return joined


def build_hook():
    c = col("40_TROLLEY")
    parts = []
    parts.append(box("Hook_Block", (0, 0, -0.32), (0.48, 0.34, 0.62),
                     "M_DOCK_Steel_Iron", c))
    parts.append(cyl("Hook_Pulley", (0, 0, -0.36), 0.17, 0.38, "M_DOCK_Brass", c,
                     axis=(1, 0, 0), seg=12))
    parts.append(box("Hook_Stripe", (0, -0.18, -0.12), (0.42, 0.03, 0.14),
                     "M_DOCK_Safety", c))
    parts.append(rod("Hook_Shank", (0, 0, -0.62), (0, 0, -0.95), 0.075,
                     "M_DOCK_Steel_Deep", c, seg=8))
    parts.append(torus("Hook_Ring", (0, -0.02, -1.12), 0.20, 0.07,
                       "M_DOCK_Brass", c, axis=(1, 0, 0), major_seg=14, minor_seg=6))
    parts.append(rod("Hook_Tip", (0, 0.15, -1.12), (0, 0.30, -0.96), 0.055,
                     "M_DOCK_Brass", c, seg=8))
    joined = join(parts, "DockCrane_HookBlock")
    joined.location = HOOK_TOP
    return joined


def build_cargo():
    c = col("50_CARGO")

    crate("DockCrane_Crate_DockBase", (DOCK_STACK.x, DOCK_STACK.y, 0.75),
          (1.6, 1.6, 1.5), c)
    for i in range(4):
        box("DockCrane_Pallet_%d" % i, (DOCK_STACK.x, DOCK_STACK.y - 0.6 + i * 0.4, 0.06),
            (2.0, 0.22, 0.12), "M_DOCK_Crate_Dark", c)
    box("DockCrane_Stack_Plate", (DOCK_STACK.x + 2.6, DOCK_STACK.y, 0.08),
        (2.2, 2.0, 0.16), "M_DOCK_Deck", c)
    crate("DockCrane_Crate_DockSpare", (DOCK_STACK.x + 2.6, DOCK_STACK.y, 0.98),
          (1.4, 1.4, 1.3), c)

    top = crate("DockCrane_Crate_DockTop", (DOCK_STACK.x, DOCK_STACK.y, 2.25),
                (1.6, 1.6, 1.5), c)

    carry = crate("DockCrane_Crate_Carry", (DOCK_STACK.x, DOCK_STACK.y, 2.25),
                  (1.6, 1.6, 1.5), c, hang=True)
    return top, carry


# ---------------------------------------------------------------------------
# Join / export
# ---------------------------------------------------------------------------

def join(objects, name):
    objects = [o for o in objects if o is not None]
    if not objects:
        raise RuntimeError("empty join: " + name)
    if len(objects) == 1:
        objects[0].name = name
        objects[0].data.name = name
        return objects[0]

    verts = []
    faces = []
    smooth = []
    face_mats = []
    materials = []
    material_index = {}

    for obj in objects:
        mesh = obj.data
        matrix = obj.matrix_world.copy()
        base = len(verts)
        for vert in mesh.vertices:
            verts.append(matrix @ vert.co)

        slot_map = []
        for slot in obj.material_slots:
            mat = slot.material
            key = mat.name if mat is not None else "__none__"
            if key not in material_index:
                material_index[key] = len(materials)
                materials.append(mat)
            slot_map.append(material_index[key])

        for poly in mesh.polygons:
            faces.append(tuple(base + i for i in poly.vertices))
            smooth.append(poly.use_smooth)
            idx = poly.material_index
            face_mats.append(slot_map[idx] if idx < len(slot_map) else 0)

    new_mesh = bpy.data.meshes.new(name)
    new_mesh.from_pydata([tuple(v) for v in verts], [], faces)
    new_mesh.update(calc_edges=True)
    for mat in materials:
        new_mesh.materials.append(mat)
    for i, poly in enumerate(new_mesh.polygons):
        poly.use_smooth = smooth[i]
        poly.material_index = face_mats[i]

    target_collection = objects[0].users_collection[0]
    merged = bpy.data.objects.new(name, new_mesh)
    target_collection.objects.link(merged)

    for obj in objects:
        bpy.data.objects.remove(obj, do_unlink=True)

    return merged


def world_bounds(objects):
    points = []
    for obj in objects:
        if obj.type != "MESH":
            continue
        for corner in obj.bound_box:
            points.append(obj.matrix_world @ Vector(corner))
    if not points:
        return None
    mn = Vector((min(p.x for p in points), min(p.y for p in points), min(p.z for p in points)))
    mx = Vector((max(p.x for p in points), max(p.y for p in points), max(p.z for p in points)))
    return mn, mx


def main():
    reset_scene()
    make_materials()

    build_rails()
    carriage = build_carriage()
    slew = build_slew()
    boom = build_boom()
    telescope = build_telescope()
    trolley = build_trolley()
    cable = build_cable()
    hook = build_hook()
    top_crate, carry_crate = build_cargo()

    marker("PIVOT_Slew", (0, 0, 2.05))
    marker("PIVOT_Carriage", (0, 0, 0.0))
    marker("PIVOT_Boom", BOOM_PIVOT)
    marker("PIVOT_Telescope", EXT_PIVOT)
    marker("PIVOT_Trolley", TROLLEY_POS)
    marker("PIVOT_CableTop", CABLE_TOP)
    marker("PIVOT_Hook", HOOK_TOP)
    marker("MARK_DockStack", DOCK_STACK + Vector((0, 0, 3.0)))
    marker("MARK_DockSpare", DOCK_STACK + Vector((2.6, 0, 1.6)))
    marker("MARK_RailEnd", (15.9, 0, 0.55))

    movers = [carriage, slew, boom, telescope, trolley, cable, hook, top_crate, carry_crate]
    mover_set = set(movers)
    body_parts = [o for o in bpy.data.objects if o.type == "MESH" and o not in mover_set]
    body = join(body_parts, "DockCrane_Static")

    # Carried crate is part of the loading loop; keep it out of the static preview.
    carry_crate.hide_render = True

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.view_settings.look = "None"

    bpy.context.view_layer.update()
    bounds = world_bounds([body] + movers)
    print("BODY_POLYS", len(body.data.polygons))
    print("BODY_MATERIALS", [s.material.name for s in body.material_slots if s.material])
    for mover in movers:
        print("MOVER", mover.name, "loc", tuple(round(v, 2) for v in mover.location),
              "polys", len(mover.data.polygons),
              "mats", [s.material.name for s in mover.material_slots if s.material])
    if bounds:
        mn, mx = bounds
        print("BOUNDS_MIN", tuple(round(v, 2) for v in mn))
        print("BOUNDS_MAX", tuple(round(v, 2) for v in mx))
        print("SIZE", tuple(round(mx[i] - mn[i], 2) for i in range(3)))
    print("MESH_OBJECTS_LEFT", [o.name for o in bpy.data.objects if o.type == "MESH"])

    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)

    bpy.ops.object.select_all(action="DESELECT")
    keep = [body] + movers + [o for o in bpy.data.objects if o.type == "EMPTY"]
    for obj in keep:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = body

    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH,
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        axis_forward="-Z",
        axis_up="Y",
        apply_scale_options="FBX_SCALE_NONE",
        global_scale=1.0,
        apply_unit_scale=False,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        bake_anim=False,
        add_leaf_bones=False,
        path_mode="AUTO",
        embed_textures=False,
    )
    print("SAVED", BLEND_PATH)
    print("SAVED", FBX_PATH, os.path.getsize(FBX_PATH))


main()
