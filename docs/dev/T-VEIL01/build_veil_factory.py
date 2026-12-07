"""T-VEIL01 — VEIL factory (multi-tier industrial plant, Blender -> Unity FBX).

Blender axes: X right, Y back/front (front = -Y), Z up, 1 unit = 1 metre.
The plant is built as one static multi-material body plus separate moving
rotors whose origins sit on their rotation axes.  Smoke emitters are kept as
empties named FX_Smoke_* so the Unity prefab builder can attach lightweight
distance-culled particle systems.

Layout (metres):
  0..10      pipe yards, pump skids, tank farm, transformers
  1..54      main hall, 5 industrial stories, hollow interior with stairs
  0..38      two process towers with roof fans
  0..46.5    two hyperbolic cooling towers with roof fans
  54..65     turbine deck with three visible horizontal turbines
  18..48     six soot stacks + two low vents (smoke markers)
"""

import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector


OUT_DIR = "/work/VeilFactory"
BLEND_PATH = OUT_DIR + "/VeilFactory_Mega.blend"
FBX_PATH = OUT_DIR + "/VeilFactory_Mega.fbx"


# ---------------------------------------------------------------------------
# Materials (names are remapped to the project palette by the Unity builder)
# ---------------------------------------------------------------------------

MATERIALS = {
    "M_VEIL_Concrete": ((0.245, 0.238, 0.220, 1.0), 0.00, 0.88, None),
    "M_VEIL_Steel_Soot": ((0.052, 0.058, 0.060, 1.0), 0.74, 0.52, None),
    "M_VEIL_Steel_Teal": ((0.095, 0.180, 0.190, 1.0), 0.66, 0.42, None),
    "M_VEIL_Pipe_Rust": ((0.275, 0.150, 0.082, 1.0), 0.42, 0.73, None),
    "M_VEIL_Brass": ((0.360, 0.248, 0.105, 1.0), 0.86, 0.33, None),
    "M_VEIL_Deck": ((0.125, 0.148, 0.152, 1.0), 0.56, 0.58, None),
    "M_VEIL_Safety": ((0.720, 0.520, 0.055, 1.0), 0.15, 0.55, None),
    "M_VEIL_Glass": ((0.045, 0.180, 0.155, 1.0), 0.10, 0.12, None),
    "M_VEIL_Glow": ((0.120, 0.940, 0.640, 1.0), 0.00, 0.24, (0.12, 1.00, 0.62)),
    "M_VEIL_Black": ((0.012, 0.014, 0.014, 1.0), 0.22, 0.90, None),
}


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    root = bpy.data.collections.new("VEILFACTORY")
    scene.collection.children.link(root)
    for name in (
        "00_BASE", "10_PIPES", "20_PROCESS", "30_TOWERS", "40_HALL",
        "45_INTERIOR", "50_ROOF", "55_TURBINES", "60_STACKS", "70_MOVING",
        "90_MARKERS",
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
            bsdf.inputs["Emission Strength"].default_value = 4.0
        mat.diffuse_color = color


def col(name):
    return bpy.data.collections[name]


def material(name):
    return bpy.data.materials[name]


# ---------------------------------------------------------------------------
# Mesh helpers — geometry is baked in world space, objects stay at the origin
# ---------------------------------------------------------------------------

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


def box(name, center, size, mat_name, collection, rot_x=0.0, rot_z=0.0, rot_y=0.0):
    sx, sy, sz = (size[0] * 0.5, size[1] * 0.5, size[2] * 0.5)
    verts = [
        (-sx, -sy, -sz), (sx, -sy, -sz), (sx, sy, -sz), (-sx, sy, -sz),
        (-sx, -sy, sz), (sx, -sy, sz), (sx, sy, sz), (-sx, sy, sz),
    ]
    rot = (Matrix.Rotation(rot_z, 3, "Z") @ Matrix.Rotation(rot_y, 3, "Y")
           @ Matrix.Rotation(rot_x, 3, "X"))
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
        seg=12, radius_top=None, smooth=True):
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
    faces.append(tuple(reversed(range(seg))))
    smooth_mask.append(False)
    faces.append(tuple(range(seg, seg * 2)))
    smooth_mask.append(False)
    return _finish(name, verts, faces, mat_name, collection, smooth_mask)


def rod(name, p1, p2, radius, mat_name, collection, seg=10):
    a = Vector(p1)
    b = Vector(p2)
    d = b - a
    if d.length < 1e-5:
        return None
    return cyl(name, (a + b) * 0.5, radius, d.length, mat_name, collection,
               axis=d, seg=seg)


def sphere(name, center, radius, mat_name, collection, seg=10, rings=6):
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
          axis=(0, 0, 1), major_seg=24, minor_seg=5):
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


def ring_slab(name, center, inner_r, outer_r, thickness, mat_name, collection,
              seg=32):
    cx, cy, cz = center
    h = thickness * 0.5
    verts = []
    for z in (-h, h):
        for r in (inner_r, outer_r):
            for i in range(seg):
                a = 2.0 * math.pi * i / seg
                verts.append(Vector((cx + math.cos(a) * r, cy + math.sin(a) * r, cz + z)))
    faces = []
    smooth = []
    for i in range(seg):
        j = (i + 1) % seg
        faces.append((2 * seg + i, 2 * seg + j, 3 * seg + j, 3 * seg + i))
        smooth.append(False)
        faces.append((i, seg + i, seg + j, j))
        smooth.append(False)
        faces.append((i, j, 2 * seg + j, 2 * seg + i))
        smooth.append(True)
        faces.append((seg + i, 3 * seg + i, 3 * seg + j, seg + j))
        smooth.append(True)
    return _finish(name, verts, faces, mat_name, collection, smooth)


def lathe_shell(name, center, profile, thickness, mat_name, collection, seg=32):
    """Closed shell of revolution. profile = [(radius, z), ...] bottom->top."""
    cx, cy = center
    outer = []
    inner = []
    for radius, z in profile:
        ri = max(0.05, radius - thickness)
        for bucket, r in ((outer, radius), (inner, ri)):
            ring = []
            for i in range(seg):
                a = 2.0 * math.pi * i / seg
                ring.append(Vector((cx + math.cos(a) * r, cy + math.sin(a) * r, z)))
            bucket.append(ring)

    verts = []
    for ring in outer:
        verts.extend(ring)
    base_inner = len(verts)
    for ring in inner:
        verts.extend(ring)

    n = len(profile)
    faces = []
    smooth = []
    for k in range(n - 1):
        for i in range(seg):
            j = (i + 1) % seg
            a = k * seg + i
            b = k * seg + j
            c = (k + 1) * seg + j
            d = (k + 1) * seg + i
            faces.append((a, b, c, d))
            smooth.append(True)
            ai = base_inner + k * seg + i
            bi = base_inner + k * seg + j
            ci = base_inner + (k + 1) * seg + j
            di = base_inner + (k + 1) * seg + i
            faces.append((ai, di, ci, bi))
            smooth.append(True)

    for i in range(seg):
        j = (i + 1) % seg
        faces.append(((n - 1) * seg + i, (n - 1) * seg + j,
                      base_inner + (n - 1) * seg + j, base_inner + (n - 1) * seg + i))
        smooth.append(False)
        faces.append((i, base_inner + i, base_inner + j, j))
        smooth.append(False)

    return _finish(name, verts, faces, mat_name, collection, smooth)


def blade(name, root_r, tip_r, root_chord, tip_chord, thickness,
          root_pitch_deg, tip_pitch_deg, angle_deg, mat_name, collection):
    sections = (
        (root_r, root_chord, math.radians(root_pitch_deg)),
        (tip_r, tip_chord, math.radians(tip_pitch_deg)),
    )
    verts = []
    for x, chord, pitch in sections:
        for y in (-chord * 0.5, chord * 0.5):
            for z in (-thickness * 0.5, thickness * 0.5):
                yy = y * math.cos(pitch) - z * math.sin(pitch)
                zz = y * math.sin(pitch) + z * math.cos(pitch)
                verts.append(Vector((x, yy, zz)))

    ca, sa = math.cos(math.radians(angle_deg)), math.sin(math.radians(angle_deg))
    for v in verts:
        v.x, v.y = v.x * ca - v.y * sa, v.x * sa + v.y * ca

    faces = [
        (0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1),
        (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3),
    ]
    return _finish(name, verts, faces, mat_name, collection, [False] * len(faces))


def flange(name, center, axis, radius, mat_name, collection):
    return cyl(name, center, radius, 0.10, mat_name, collection, axis=axis, seg=12)


def valve(name, center, pipe_axis, stem_axis, collection, scale=1.0):
    c = Vector(center)
    pa = Vector(pipe_axis).normalized()
    sa = Vector(stem_axis).normalized()
    cyl(name + "_Body", c, 0.30 * scale, 0.50 * scale, "M_VEIL_Brass",
        collection, axis=pa, seg=10)
    for sign in (-1.0, 1.0):
        flange(name + "_Flange" + ("A" if sign < 0 else "B"),
               c + pa * sign * 0.28 * scale, pa, 0.40 * scale,
               "M_VEIL_Brass", collection)
    wheel_c = c + sa * 0.55 * scale
    rod(name + "_Stem", c, wheel_c, 0.045 * scale, "M_VEIL_Brass", collection, seg=6)
    torus(name + "_Wheel", wheel_c, 0.34 * scale, 0.045 * scale,
          "M_VEIL_Brass", collection, axis=sa, major_seg=14, minor_seg=4)


def railing(name, p0, p1, height, collection=None):
    c = collection or col("40_HALL")
    a = Vector(p0)
    b = Vector(p1)
    d = b - a
    length = d.length
    if length < 0.05:
        return
    steps = max(2, int(length / 2.2) + 1)
    for i in range(steps + 1):
        p = a.lerp(b, i / steps)
        rod(name + "_Post_%d" % i, p, p + Vector((0, 0, height)), 0.03,
            "M_VEIL_Safety", c, seg=4)
    rod(name + "_Top", a + Vector((0, 0, height)), b + Vector((0, 0, height)),
        0.032, "M_VEIL_Safety", c, seg=5)
    rod(name + "_Mid", a + Vector((0, 0, height * 0.55)),
        b + Vector((0, 0, height * 0.55)), 0.024, "M_VEIL_Safety", c, seg=4)


def marker(name, position):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = "PLAIN_AXES"
    empty.empty_display_size = 0.7
    empty.location = position
    col("90_MARKERS").objects.link(empty)
    return empty


def slab_between(name, p0, p1, width, thickness, mat_name, collection):
    """Rectangular slab whose long local X runs from p0 to p1."""
    a = Vector(p0)
    b = Vector(p1)
    d = b - a
    length = d.length
    if length < 0.01:
        return None
    mid = (a + b) * 0.5
    direction = d.normalized()
    up = Vector((0.0, 0.0, 1.0))
    if abs(direction.dot(up)) > 0.98:
        up = Vector((0.0, 1.0, 0.0))
    side = direction.cross(up).normalized()
    vertical = side.cross(direction).normalized()
    hw = width * 0.5
    ht = thickness * 0.5
    verts = []
    for sx, sv, st in ((-1, -1, -1), (1, -1, -1), (1, 1, -1), (-1, 1, -1),
                       (-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)):
        verts.append(mid + direction * (sx * length * 0.5) + side * (sv * hw)
                     + vertical * (st * ht))
    faces = [
        (0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4),
        (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7),
    ]
    return _finish(name, verts, faces, mat_name, collection, [False] * len(faces))


# ---------------------------------------------------------------------------
# Site, base and front yard
# ---------------------------------------------------------------------------

def build_base():
    c = col("00_BASE")
    box("BasePad", (0, 0, 0.35), (60.0, 44.0, 0.7), "M_VEIL_Concrete", c)
    box("BasePadTop", (0, 0, 0.74), (59.2, 43.2, 0.08), "M_VEIL_Deck", c)
    for name, pos, size in (
        ("CurbFront", (0, -21.75, 0.86), (59.4, 0.24, 0.24)),
        ("CurbBack", (0, 21.75, 0.86), (59.4, 0.24, 0.24)),
        ("CurbLeft", (-29.75, 0, 0.86), (0.24, 43.4, 0.24)),
        ("CurbRight", (29.75, 0, 0.86), (0.24, 43.4, 0.24)),
    ):
        box(name, pos, size, "M_VEIL_Steel_Soot", c)
    for i in range(10):
        x = -24.0 + i * 5.4
        box("HazardFront_%d" % i, (x, -21.55, 0.92), (3.4, 0.10, 0.16),
            "M_VEIL_Safety", c)
    for name, pos, size in (
        ("PuddleA", (-16.0, -17.0, 0.79), (8.0, 4.0, 0.06)),
        ("PuddleB", (16.0, -17.0, 0.79), (7.0, 4.0, 0.06)),
        ("PuddleC", (24.0, -8.0, 0.79), (4.0, 6.0, 0.06)),
    ):
        box(name, pos, size, "M_VEIL_Black", c)
    marker("FX_Veil_Core", (-6.0, 0.0, 28.0))


def build_pipe_yard():
    c = col("10_PIPES")
    rack_x = (-26.0, -20.0, -14.0, -8.0, -2.0, 4.0, 10.0, 16.0, 22.0, 28.0)
    rack_y = (-15.0, -18.6)
    for x in rack_x:
        for y in rack_y:
            for z in (5.0, 9.0, 13.0):
                box("RackPost", (x, y, z), (0.34, 0.34, 8.0),
                    "M_VEIL_Steel_Teal", c)
        for y in rack_y:
            box("RackCross", (x, y, 4.0), (0.42, 3.2, 0.34),
                "M_VEIL_Steel_Teal", c)
            box("RackCrossTop", (x, y, 12.6), (0.42, 3.2, 0.30),
                "M_VEIL_Deck", c)
    for z in (5.4, 7.2, 9.3, 11.1, 13.3):
        box("PipeRackBeam", (0, -16.8, z - 0.55), (58.0, 0.30, 0.30),
            "M_VEIL_Steel_Soot", c)

    pipes = (
        (-16.8, 5.9, 0.34), (-16.1, 6.0, 0.24), (-16.1, 7.8, 0.30),
        (-17.4, 8.0, 0.22), (-16.8, 9.8, 0.38), (-16.0, 10.0, 0.20),
        (-17.5, 10.0, 0.26), (-16.3, 11.8, 0.30), (-17.3, 12.0, 0.18),
    )
    for idx, (y, z, r) in enumerate(pipes):
        rod("YardPipe_%02d" % idx, (-29.0, y, z), (29.0, y, z), r,
            "M_VEIL_Pipe_Rust", c, seg=10)
        for x in (-20.0, -8.0, 4.0, 16.0):
            flange("YardFlange_%02d_%d" % (idx, int(x)), (x, y, z),
                   (1, 0, 0), r + 0.09, "M_VEIL_Pipe_Rust", c)
    for x in (-9.0, 9.0):
        valve("YardValve_%d" % int(x), (x, -16.8, 9.8), (1, 0, 0), (0, 0, 1), c, 1.0)

    # pump skids
    for idx, x in enumerate((-20.0, -15.0, -10.0, 10.0, 15.0, 20.0)):
        y = -20.7
        box("PumpBase_%d" % idx, (x, y, 0.95), (2.8, 1.8, 0.30),
            "M_VEIL_Steel_Soot", c)
        cyl("PumpBody_%d" % idx, (x, y, 1.85), 0.72, 1.8,
            "M_VEIL_Steel_Teal", c, axis=(1, 0, 0), seg=14)
        cyl("PumpMotor_%d" % idx, (x + 1.25, y, 1.85), 0.55, 0.9,
            "M_VEIL_Steel_Soot", c, axis=(1, 0, 0), seg=12)
        torus("PumpRing_%d" % idx, (x - 0.45, y, 1.85), 0.76, 0.08,
              "M_VEIL_Brass", c, axis=(1, 0, 0), major_seg=16)
        rod("PumpRiser_%d" % idx, (x, y, 2.35), (x, y, 5.9), 0.22,
            "M_VEIL_Pipe_Rust", c, seg=8)
        sphere("PumpJoint_%d" % idx, (x, y, 5.9), 0.28,
               "M_VEIL_Pipe_Rust", c)

    # risers into the hall front wall
    for idx, x in enumerate((-6.0, 0.0, 6.0)):
        rod("HallRiserA_%d" % idx, (x, -12.6, 6.0), (x, -10.0, 9.0), 0.42,
            "M_VEIL_Pipe_Rust", c, seg=10)
        sphere("HallRiserJoint_%d" % idx, (x, -10.0, 9.0), 0.50,
               "M_VEIL_Pipe_Rust", c)
        rod("HallRiserB_%d" % idx, (x, -10.0, 9.0), (x, -9.0, 9.0), 0.42,
            "M_VEIL_Pipe_Rust", c, seg=10)
        flange("HallRiserFlange_%d" % idx, (x, -9.25, 9.0), (0, 1, 0), 0.56,
               "M_VEIL_Brass", c)

    # side racks
    for side in (-1, 1):
        x0 = side * 15.5
        for y in (-5.0, -1.0, 3.0, 5.0):
            for z in (4.0, 8.0):
                box("SideRackPost", (x0, y, z), (0.28, 0.28, 7.0),
                    "M_VEIL_Steel_Teal", c)
        for z in (4.4, 6.2, 8.3):
            rod("SidePipe_%d_%.1f" % (side, z), (x0, -5.7, z), (x0, 5.7, z),
                0.22, "M_VEIL_Pipe_Rust", c, seg=8)
        for y in (-3.0, 2.0):
            valve("SideValve", (x0, y, 6.2), (0, 1, 0), (side, 0, 0), c, 0.85)

    # low vents with smoke markers at the yard
    for idx, (x, y) in enumerate(((-8.0, -14.0), (8.0, -14.0))):
        rod("VentRiser_%d" % idx, (x, y, 1.0), (x, y, 12.0), 0.55,
            "M_VEIL_Steel_Soot", c, seg=12)
        torus("VentCap_%d" % idx, (x, y, 12.1), 0.72, 0.10,
              "M_VEIL_Steel_Soot", c, major_seg=16)
        marker("FX_Smoke_Vent_%02d" % (idx + 1), (x, y, 12.25))


def build_tanks_and_yard():
    c = col("10_PIPES")
    for idx, y in enumerate((-6.0, -1.0, 4.0)):
        x = -24.5
        cyl("Tank_%d" % idx, (x, y, 4.2), 2.2, 6.4, "M_VEIL_Concrete",
            c, seg=24)
        cyl("TankDome_%d" % idx, (x, y, 7.7), 2.2, 0.7, "M_VEIL_Steel_Soot",
            c, seg=24, radius_top=0.55)
        for sign in (-1, 1):
            for sy in (-1, 1):
                box("TankLeg_%d" % idx, (x + sign * 1.5, y + sy * 1.5, 1.0),
                    (0.24, 0.24, 1.4), "M_VEIL_Steel_Teal", c)
        for z in (3.0, 6.0):
            torus("TankBand_%d_%d" % (idx, int(z)), (x, y, z), 2.23, 0.06,
                  "M_VEIL_Steel_Soot", c, major_seg=24)
        rod("TankPipe_%d" % idx, (x, y, 7.9), (x, y, 9.8), 0.30,
            "M_VEIL_Pipe_Rust", c, seg=8)
        sphere("TankPipeJoint_%d" % idx, (x, y, 9.8), 0.36,
               "M_VEIL_Pipe_Rust", c)
        box("TankLadder_%d" % idx, (x + 2.3, y, 4.0), (0.12, 0.5, 6.0),
            "M_VEIL_Safety", c)

    # transformer yard
    for idx, y in enumerate((-6.0, -1.0)):
        x = 24.5
        box("Transformer_%d" % idx, (x, y, 2.3), (3.6, 2.4, 3.2),
            "M_VEIL_Steel_Soot", c)
        for sx in (-1.1, -0.35, 0.35, 1.1):
            cyl("Insulator_%d_%.1f" % (idx, sx), (x + sx, y, 4.35), 0.10, 1.2,
                "M_VEIL_Concrete", c, seg=8)
            cyl("InsulatorCap_%d_%.1f" % (idx, sx), (x + sx, y, 5.0), 0.16, 0.16,
                "M_VEIL_Brass", c, seg=8)
        for sy in (-1.0, 1.0):
            rod("TransformerCable_%d" % idx, (x, y + sy * 1.1, 4.9),
                (x - 3.5, y + sy * 1.1, 4.9), 0.06, "M_VEIL_Black", c, seg=5)
        box("TransformerFence_%d" % idx, (x, y, 1.0), (4.6, 3.2, 0.08),
            "M_VEIL_Safety", c)

    # front gate frame
    for x in (-3.0, 3.0):
        box("GatePost", (x, -21.4, 3.0), (0.45, 0.45, 6.0),
            "M_VEIL_Steel_Soot", c)
    box("GateHeader", (0, -21.4, 6.1), (6.6, 0.45, 0.45),
        "M_VEIL_Steel_Soot", c)
    box("GateSign", (0, -21.7, 6.1), (4.4, 0.08, 0.7), "M_VEIL_Glow", c)


# ---------------------------------------------------------------------------
# Main hall: shell, windows, hollow floors, stairs
# ---------------------------------------------------------------------------

HALL_HALF_X = 12.0
HALL_HALF_Y = 9.0
HALL_FLOORS = (1.0, 12.0, 23.0, 34.0, 45.0)
HALL_ROOF = 54.0


def build_hall_shell():
    c = col("40_HALL")
    # ground slab
    box("HallGroundSlab", (0, 0, 0.8), (24.6, 18.6, 0.5), "M_VEIL_Concrete", c)
    box("HallGroundDeck", (0, 0, 1.08), (23.8, 17.8, 0.08), "M_VEIL_Deck", c)

    stories = tuple(zip(HALL_FLOORS, HALL_FLOORS[1:] + (HALL_ROOF,)))
    for si, (z0, z1) in enumerate(stories):
        zc = (z0 + z1) * 0.5
        height = z1 - z0
        glass_z = z0 + height * 0.38
        glass_h = height * 0.42

        # front / back
        for side in (-1, 1):
            y = side * (HALL_HALF_Y + 0.25)
            if si == 0:
                if side < 0:
                    # door opening 5.6 wide, 6.5 tall
                    for sx in (-1, 1):
                        width = HALL_HALF_X - 2.8
                        box("HallWallF_%d_%d" % (si, sx), (sx * (2.8 + width * 0.5),
                            y, 1.0 + height * 0.5), (width, 0.5, height),
                            "M_VEIL_Concrete", c)
                    box("HallDoorHeader", (0, y, 7.5 + (height - 6.5) * 0.5),
                        (5.6, 0.5, height - 6.5), "M_VEIL_Concrete", c)
                else:
                    for sx in (-1, 1):
                        width = HALL_HALF_X - 2.0
                        box("HallWallB_%d_%d" % (si, sx), (sx * (2.0 + width * 0.5),
                            y, 1.0 + height * 0.5), (width, 0.5, height),
                            "M_VEIL_Concrete", c)
                    box("HallLoadingHeader", (0, y, 5.6 + (height - 4.6) * 0.5),
                        (4.0, 0.5, height - 4.6), "M_VEIL_Concrete", c)
            else:
                box("HallWallFB_%d_%d" % (si, side), (0, y, z0 + height * 0.19),
                    (24.5, 0.5, height * 0.38), "M_VEIL_Concrete", c)
            # spandrels and glass band
            box("HallSpandrel_%d_%d" % (si, side), (0, y, z1 - 0.45),
                (24.6, 0.62, 0.9), "M_VEIL_Steel_Soot", c)
            if si == 0:
                box("HallGlass_%d_%d" % (si, side), (0, y - side * 0.17,
                    glass_z), (22.8, 0.14, glass_h), "M_VEIL_Glass", c)
            else:
                box("HallGlass_%d_%d" % (si, side), (0, y - side * 0.17,
                    glass_z), (23.6, 0.14, glass_h), "M_VEIL_Glass", c)
            # mullions
            for i in range(9):
                x = -10.8 + i * 2.7
                box("HallMullion_%d_%d_%d" % (si, side, i),
                    (x, y - side * 0.25, glass_z), (0.14, 0.22, glass_h + 0.2),
                    "M_VEIL_Steel_Soot", c)

        # left / right
        for side in (-1, 1):
            x = side * (HALL_HALF_X + 0.25)
            if si == 0:
                for sy in (-1, 1):
                    width = HALL_HALF_Y - 1.5
                    box("HallWallS_%d_%d_%d" % (si, side, sy),
                        (x, sy * (1.5 + width * 0.5), 1.0 + height * 0.5),
                        (0.5, width, height), "M_VEIL_Concrete", c)
                box("HallSideHeader_%d_%d" % (si, side), (x, 0,
                    5.1 + (height - 4.1) * 0.5), (0.5, 3.0, height - 4.1),
                    "M_VEIL_Concrete", c)
            else:
                box("HallWallS_%d_%d" % (si, side), (x, 0, z0 + height * 0.19),
                    (0.5, 18.5, height * 0.38), "M_VEIL_Concrete", c)
            box("HallSpandrelS_%d_%d" % (si, side), (x, 0, z1 - 0.45),
                (0.62, 18.6, 0.9), "M_VEIL_Steel_Soot", c)
            box("HallGlassS_%d_%d" % (si, side), (x - side * 0.17, 0, glass_z),
                (0.14, 17.0, glass_h), "M_VEIL_Glass", c)
            for i in range(7):
                y = -7.2 + i * 2.4
                box("HallMullionS_%d_%d_%d" % (si, side, i),
                    (x - side * 0.25, y, glass_z), (0.22, 0.14, glass_h + 0.2),
                    "M_VEIL_Steel_Soot", c)

    # vertical corner piers and ribs
    for sx in (-1, 1):
        for sy in (-1, 1):
            box("HallCorner", (sx * HALL_HALF_X, sy * HALL_HALF_Y, 27.5),
                (0.85, 0.85, 53.0), "M_VEIL_Steel_Soot", c)
    for i in range(4):
        x = -9.0 + i * 6.0
        box("HallFrontRib_%d" % i, (x, -9.45, 29.0), (0.34, 0.30, 46.0),
            "M_VEIL_Steel_Teal", c)
    for i in range(3):
        y = -5.5 + i * 5.5
        for sx in (-1, 1):
            box("HallSideRib_%d" % i, (sx * 12.4, y, 29.0), (0.30, 0.34, 46.0),
                "M_VEIL_Steel_Teal", c)

    # roof slab + parapet
    box("HallRoof", (0, 0, HALL_ROOF + 0.25), (24.8, 18.8, 0.5),
        "M_VEIL_Concrete", c)
    box("HallRoofDeck", (0, 0, HALL_ROOF + 0.56), (23.8, 17.8, 0.10),
        "M_VEIL_Deck", c)
    railing("RoofRailF", (-12.0, -9.0, 54.7), (12.0, -9.0, 54.7), 1.15, c)
    railing("RoofRailB", (-12.0, 9.0, 54.7), (12.0, 9.0, 54.7), 1.15, c)
    railing("RoofRailL", (-12.0, -9.0, 54.7), (-12.0, 9.0, 54.7), 1.15, c)
    railing("RoofRailR", (12.0, -9.0, 54.7), (12.0, 9.0, 54.7), 1.15, c)

    # roof machinery blocks and vents
    for sq in ((-9.0, 7.0), (9.0, 7.0)):
        box("RoofDuct", (sq[0], sq[1], 55.6), (3.0, 2.6, 1.4),
            "M_VEIL_Steel_Teal", c)
        cyl("RoofDuctCap", (sq[0], sq[1], 56.5), 0.55, 1.2,
            "M_VEIL_Steel_Soot", c, seg=10)
    for i in range(4):
        box("RoofLamp_%d" % i, (-6.0 + i * 4.0, -8.3, 55.9), (0.22, 0.22, 0.16),
            "M_VEIL_Glow", c)

    # big VEIL sign on the front
    sign_y = -9.72
    sign_z = 50.0
    for name, x, w, h in (
        ("V", -5.4, 2.6, 3.8), ("E", -1.7, 2.4, 3.8),
        ("I", 1.9, 0.8, 3.8), ("L", 5.0, 2.2, 3.8),
    ):
        if name == "V":
            for sign in (-1, 1):
                slab_between("SignV", (x - 1.05 * sign, sign_y, sign_z + 1.6),
                             (x + 0.55 * sign, sign_y, sign_z - 1.9),
                             0.38, 0.28, "M_VEIL_Glow", c)
        elif name == "E":
            box("SignE_V", (x - 0.95, sign_y, sign_z), (0.38, 0.28, h),
                "M_VEIL_Glow", c)
            for z in (sign_z - 1.7, sign_z, sign_z + 1.7):
                box("SignE_H_%.1f" % z, (x, sign_y, z), (w, 0.28, 0.38),
                    "M_VEIL_Glow", c)
        elif name == "I":
            box("SignI", (x, sign_y, sign_z), (w, 0.28, h), "M_VEIL_Glow", c)
        else:
            box("SignL_V", (x - 0.85, sign_y, sign_z), (0.38, 0.28, h),
                "M_VEIL_Glow", c)
            box("SignL_H", (x, sign_y, sign_z - 1.7), (w, 0.28, 0.38),
                "M_VEIL_Glow", c)

    # entrance canopy, steps, hazard doors
    box("EntranceCanopy", (0, -10.4, 8.0), (7.0, 2.4, 0.30),
        "M_VEIL_Deck", c)
    for sx in (-3.0, 3.0):
        rod("CanopyPost", (sx, -11.2, 1.1), (sx, -11.2, 8.0), 0.14,
            "M_VEIL_Steel_Soot", c, seg=6)
    for i in range(3):
        box("EntranceStep_%d" % i, (0, -9.7 - i * 0.38, 1.0 - i * 0.08),
            (6.2, 0.38, 0.24), "M_VEIL_Concrete", c)
    for sx in (-2.9, 2.9):
        box("EntranceStripe", (sx, -9.55, 3.4), (0.35, 0.10, 3.2),
            "M_VEIL_Safety", c)
    box("EntranceLamp", (0, -10.6, 8.55), (2.4, 0.22, 0.16), "M_VEIL_Glow", c)

    # rear loading dock
    box("LoadingDock", (0, 10.1, 1.8), (4.6, 2.0, 1.4),
        "M_VEIL_Concrete", c)
    for sx in (-2.2, 2.2):
        box("DockLamp", (sx, 9.6, 5.5), (0.18, 0.18, 0.16), "M_VEIL_Glow", c)


def build_hall_interior():
    c = col("45_INTERIOR")
    # suspended floors with a stair opening at x 3..10, y -2.5..2.5
    for fi, z in enumerate(HALL_FLOORS[1:]):
        th = 0.36
        box("FloorL_%d" % fi, (-4.5, 0, z), (15.0, 18.0, th), "M_VEIL_Concrete", c)
        box("FloorR_%d" % fi, (11.0, 0, z), (2.0, 18.0, th), "M_VEIL_Concrete", c)
        box("FloorF_%d" % fi, (6.5, -5.75, z), (7.0, 6.5, th), "M_VEIL_Concrete", c)
        box("FloorB_%d" % fi, (6.5, 5.75, z), (7.0, 6.5, th), "M_VEIL_Concrete", c)
        box("FloorStrip_%d" % fi, (-4.5, 0, z + 0.22), (15.0, 18.0, 0.06),
            "M_VEIL_Deck", c)

    # columns
    for x in (-8.0, -4.0, 0.0, 4.0, 8.0):
        for y in (-5.0, 0.0, 5.0):
            if 3.0 <= x <= 10.0 and -2.5 <= y <= 2.5:
                continue
            box("Column_%.0f_%.0f" % (x, y), (x, y, 27.0), (0.52, 0.52, 52.0),
                "M_VEIL_Concrete", c)

    # switchback stairs inside the opening
    for fi in range(5):
        z0 = HALL_FLOORS[fi]
        z1 = HALL_FLOORS[fi + 1] if fi + 1 < len(HALL_FLOORS) else HALL_ROOF
        mid = (z0 + z1) * 0.5
        slab_between("StairA_%d" % fi, (3.6, -1.7, z0 + 0.3),
                     (9.4, -1.7, mid), 1.7, 0.22, "M_VEIL_Deck", c)
        slab_between("StairB_%d" % fi, (9.4, 1.7, mid),
                     (3.6, 1.7, z1), 1.7, 0.22, "M_VEIL_Deck", c)
        box("StairLandingA_%d" % fi, (9.5, 0.0, mid), (1.8, 4.2, 0.22),
            "M_VEIL_Deck", c)
        box("StairLandingB_%d" % fi, (3.4, 0.0, z1), (1.8, 4.2, 0.22),
            "M_VEIL_Deck", c)
        railing("StairRailA_%d" % fi, (3.6, -2.55, z0 + 0.3),
                (9.4, -2.55, mid), 1.0, c)
        railing("StairRailB_%d" % fi, (3.6, 2.55, z1),
                (9.4, 2.55, mid), 1.0, c)

    # veil core: glowing column and rings through the atrium side
    cyl("VeilCore", (-6.0, 0.0, 28.0), 1.35, 33.0, "M_VEIL_Glow", c, seg=20)
    for i in range(9):
        z = 12.5 + i * 3.9
        torus("VeilCoreRing_%d" % i, (-6.0, 0.0, z), 1.85, 0.10,
              "M_VEIL_Brass", c, major_seg=20, minor_seg=4)
        for k in range(4):
            a = math.pi * 0.5 * k
            rod("VeilCoreStay_%d_%d" % (i, k),
                (-6.0 + math.cos(a) * 1.5, math.sin(a) * 1.5, z),
                (-6.0 + math.cos(a) * 3.4, math.sin(a) * 3.4, z),
                0.06, "M_VEIL_Steel_Soot", c, seg=4)
    for fi, z in enumerate(HALL_FLOORS[1:]):
        for sx in (-1, 1):
            box("CeilingStrip_%d_%d" % (fi, sx), (sx * 7.5, 0, z - 0.55),
                (14.0, 0.22, 0.10), "M_VEIL_Glow", c)
        for sy in (-1, 1):
            rod("InteriorPipe_%d_%d" % (fi, sy), (-11.0, sy * 4.2, z - 1.1),
                (11.0, sy * 4.2, z - 1.1), 0.16, "M_VEIL_Pipe_Rust", c, seg=8)

    # ground-floor machine islands and control room
    box("ControlRoom", (-8.5, 5.5, 4.0), (6.0, 5.0, 6.0), "M_VEIL_Concrete", c)
    box("ControlGlass", (-8.5, 2.98, 4.4), (4.6, 0.10, 2.0), "M_VEIL_Glass", c)
    box("ControlLamp", (-8.5, 2.92, 6.1), (2.0, 0.10, 0.18), "M_VEIL_Glow", c)
    for idx, x in enumerate((-1.0, 4.0)):
        box("MachineBase_%d" % idx, (x, -6.0, 1.6), (4.0, 2.6, 1.0),
            "M_VEIL_Steel_Soot", c)
        cyl("MachineDrum_%d" % idx, (x, -6.0, 2.6), 1.0, 3.4,
            "M_VEIL_Steel_Teal", c, axis=(1, 0, 0), seg=16)
        torus("MachineRing_%d" % idx, (x - 0.4, -6.0, 2.6), 1.04, 0.07,
              "M_VEIL_Brass", c, axis=(1, 0, 0), major_seg=16)


# ---------------------------------------------------------------------------
# Process towers and cooling towers
# ---------------------------------------------------------------------------

def build_process_tower(cx, cy, side):
    c = col("20_PROCESS")
    # concrete core
    box("ProcessCore", (cx, cy, 17.5), (7.6, 7.6, 33.0), "M_VEIL_Concrete", c)
    box("ProcessBeltLow", (cx, cy, 8.0), (8.1, 8.1, 0.7), "M_VEIL_Steel_Soot", c)
    box("ProcessBeltMid", (cx, cy, 19.0), (8.1, 8.1, 0.7), "M_VEIL_Steel_Soot", c)
    box("ProcessBeltHigh", (cx, cy, 30.0), (8.1, 8.1, 0.7), "M_VEIL_Steel_Soot", c)
    # window slots
    for fi in range(3):
        z = 11.5 + fi * 9.0
        for sy in (-1, 1):
            box("ProcessWindowF_%d" % fi, (cx, cy + sy * 3.86, z),
                (4.8, 0.12, 3.2), "M_VEIL_Glass", c)
        for sx in (-1, 1):
            box("ProcessWindowS_%d_%d" % (fi, sx), (cx + sx * 3.86, cy, z),
                (0.12, 4.8, 3.2), "M_VEIL_Glass", c)
    # corner ribs
    for sx in (-1, 1):
        for sy in (-1, 1):
            box("ProcessRib", (cx + sx * 3.95, cy + sy * 3.95, 18.0),
                (0.55, 0.55, 34.0), "M_VEIL_Steel_Soot", c)
    # external pipes and valves
    for idx, (dx, dy) in enumerate(((-4.2, -2.0), (4.2, 2.0))):
        rod("ProcessPipeA_%d" % idx, (cx + dx, cy + dy, 1.0),
            (cx + dx, cy + dy, 34.0), 0.40, "M_VEIL_Pipe_Rust", c, seg=10)
        for z in (7.0, 17.0, 27.0):
            flange("ProcessPipeFlange_%d_%d" % (idx, int(z)),
                   (cx + dx, cy + dy, z), (0, 0, 1), 0.55,
                   "M_VEIL_Pipe_Rust", c)
        valve("ProcessValve_%d" % idx, (cx + dx, cy + dy, 13.0), (0, 0, 1),
              (1, 0, 0), c, 1.05)
    # top deck, cowl and fan
    box("ProcessTopDeck", (cx, cy, 34.3), (9.0, 9.0, 0.4), "M_VEIL_Deck", c)
    railing("ProcessRailF", (cx - 4.4, cy - 4.4, 34.6),
            (cx + 4.4, cy - 4.4, 34.6), 1.1, c)
    railing("ProcessRailB", (cx - 4.4, cy + 4.4, 34.6),
            (cx + 4.4, cy + 4.4, 34.6), 1.1, c)
    railing("ProcessRailL", (cx - 4.4, cy - 4.4, 34.6),
            (cx - 4.4, cy + 4.4, 34.6), 1.1, c)
    railing("ProcessRailR", (cx + 4.4, cy - 4.4, 34.6),
            (cx + 4.4, cy + 4.4, 34.6), 1.1, c)
    ring_slab("ProcessFanDeck", (cx, cy, 35.0), 1.9, 3.6, 0.18,
              "M_VEIL_Steel_Soot", c, seg=28)
    torus("ProcessFanRim", (cx, cy, 35.2), 2.0, 0.12,
          "M_VEIL_Steel_Soot", c, major_seg=28)
    for i in range(6):
        a = math.pi * 2.0 * i / 6.0
        rod("ProcessFanStrut_%d" % i,
            (cx + math.cos(a) * 2.0, cy + math.sin(a) * 2.0, 35.1),
            (cx + math.cos(a) * 3.5, cy + math.sin(a) * 3.5, 34.75),
            0.06, "M_VEIL_Steel_Soot", c, seg=4)
    marker("FX_Smoke_Process_%d" % (1 if side < 0 else 2), (cx, cy, 35.4))


def build_cooling_tower(cx, cy, index):
    c = col("30_TOWERS")
    zs = 1.2
    # base legs
    for i in range(18):
        a = 2.0 * math.pi * i / 18.0
        p0 = (cx + math.cos(a) * 6.9, cy + math.sin(a) * 6.9, 0.9 * zs)
        p1 = (cx + math.cos(a) * 7.4, cy + math.sin(a) * 7.4, 4.0 * zs)
        rod("CoolLeg_%d_%d" % (index, i), p0, p1, 0.20,
            "M_VEIL_Concrete", c, seg=6)
    torus("CoolBaseRing_%d" % index, (cx, cy, 3.8 * zs), 7.45, 0.22,
          "M_VEIL_Concrete", c, major_seg=36)
    profile = (
        (7.45, 3.8 * zs), (7.30, 7.0 * zs), (6.80, 12.0 * zs), (6.05, 18.0 * zs),
        (5.20, 25.0 * zs), (4.55, 31.0 * zs), (4.10, 36.0 * zs), (3.95, 40.0 * zs),
        (4.10, 43.0 * zs), (4.55, 46.0 * zs),
    )
    lathe_shell("CoolShell_%d" % index, (cx, cy), profile, 0.34,
                "M_VEIL_Concrete", c, seg=40)
    # vertical ribs
    for i in range(12):
        a = 2.0 * math.pi * i / 12.0
        for k in range(len(profile) - 1):
            r0, z0 = profile[k]
            r1, z1 = profile[k + 1]
            rod("CoolRib_%d_%d_%d" % (index, i, k),
                (cx + math.cos(a) * (r0 + 0.05), cy + math.sin(a) * (r0 + 0.05), z0),
                (cx + math.cos(a) * (r1 + 0.05), cy + math.sin(a) * (r1 + 0.05), z1),
                0.055, "M_VEIL_Steel_Soot", c, seg=4)
    for z, r in ((12.0 * zs, 6.80), (25.0 * zs, 5.20), (40.0 * zs, 3.95), (46.0 * zs, 4.55)):
        torus("CoolBand_%d_%d" % (index, int(z)), (cx, cy, z), r + 0.06, 0.07,
              "M_VEIL_Steel_Soot", c, major_seg=40)
        if z in (25.0 * zs, 40.0 * zs):
            torus("CoolVeilGlow_%d_%d" % (index, int(z)), (cx, cy, z + 0.35),
                  r + 0.10, 0.045, "M_VEIL_Glow", c, major_seg=40)
    # ladder
    rod("CoolLadderA_%d" % index, (cx + 7.55, cy, 1.0), (cx + 4.55, cy, 45.8 * zs),
        0.055, "M_VEIL_Safety", c, seg=4)
    rod("CoolLadderB_%d" % index, (cx + 8.05, cy, 1.0), (cx + 5.05, cy, 45.8 * zs),
        0.055, "M_VEIL_Safety", c, seg=4)
    # top fan deck and rotor
    ring_slab("CoolFanDeck_%d" % index, (cx, cy, 46.25 * zs), 3.15, 4.55, 0.20,
              "M_VEIL_Steel_Soot", c, seg=32)
    torus("CoolFanRim_%d" % index, (cx, cy, 46.55 * zs), 3.25, 0.14,
          "M_VEIL_Steel_Soot", c, major_seg=32)
    for i in range(8):
        a = math.pi * 2.0 * i / 8.0
        rod("CoolFanStrut_%d_%d" % (index, i),
            (cx + math.cos(a) * 3.2, cy + math.sin(a) * 3.2, 46.5 * zs),
            (cx + math.cos(a) * 4.3, cy + math.sin(a) * 4.3, 46.2 * zs),
            0.055, "M_VEIL_Steel_Soot", c, seg=4)
    marker("FX_Smoke_Cool_%d" % (index + 1), (cx, cy, 47.0 * zs))


# ---------------------------------------------------------------------------
# Stacks and roof turbines
# ---------------------------------------------------------------------------

def build_stack(x, y, z0, z1, radius, index):
    c = col("60_STACKS")
    cyl("Stack_%d" % index, (x, y, (z0 + z1) * 0.5), radius, z1 - z0,
        "M_VEIL_Steel_Soot", c, seg=14)
    cyl("StackCap_%d" % index, (x, y, z1 + 0.25), radius * 1.35, 0.5,
        "M_VEIL_Steel_Soot", c, seg=14)
    cyl("StackMouth_%d" % index, (x, y, z1 + 0.22), radius * 0.98, 0.14,
        "M_VEIL_Black", c, seg=14)
    for z in (z0 + 3.0, z1 - 4.0):
        torus("StackBand_%d_%d" % (index, int(z)), (x, y, z), radius + 0.08, 0.10,
              "M_VEIL_Safety" if z > z1 - 5.0 else "M_VEIL_Steel_Teal",
              c, major_seg=16)
    for i in range(4):
        a = math.pi * 0.5 * i + math.pi * 0.25
        rod("StackBrace_%d_%d" % (index, i),
            (x + math.cos(a) * radius, y + math.sin(a) * radius, z0 + 1.0),
            (x + math.cos(a) * (radius + 1.6), y + math.sin(a) * (radius + 1.6), z0 - 2.0),
            0.08, "M_VEIL_Steel_Soot", c, seg=4)
    marker("FX_Smoke_Stack_%02d" % index, (x, y, z1 + 0.55))


def build_stacks():
    for idx, (x, y, z0, z1, r) in enumerate((
        (-9.0, 11.2, 16.0, 47.0, 1.05),
        (9.0, 11.2, 16.0, 47.0, 1.05),
        (-27.0, -2.0, 1.0, 35.0, 0.90),
        (27.0, -2.0, 1.0, 35.0, 0.90),
    )):
        build_stack(x, y, z0, z1, r, idx + 1)
    # supports from hall roof for the tall pair
    for x in (-9.0, 9.0):
        rod("StackSupportA_%d" % int(x), (x, 9.6, 18.0), (x, 11.2, 18.0),
            0.12, "M_VEIL_Steel_Soot", col("60_STACKS"), seg=5)
        rod("StackSupportB_%d" % int(x), (x, 9.6, 34.0), (x, 11.2, 34.0),
            0.12, "M_VEIL_Steel_Soot", col("60_STACKS"), seg=5)


def build_turbine(x, y, z, index):
    c = col("55_TURBINES")
    # pylon and nacelle
    for sx in (-1, 1):
        box("TurbinePylon_%d_%d" % (index, sx), (x + sx * 2.0, y, 56.9),
            (0.7, 1.6, 5.8), "M_VEIL_Steel_Teal", c)
        box("TurbinePylonFoot_%d_%d" % (index, sx), (x + sx * 2.0, y, 54.7),
            (1.4, 2.4, 0.5), "M_VEIL_Steel_Soot", c)
    cyl("TurbineNacelle_%d" % index, (x, y, z), 2.75, 7.4,
        "M_VEIL_Steel_Soot", c, axis=(0, 1, 0), seg=20)
    cyl("TurbineNacelleBack_%d" % index, (x, y + 3.9, z), 2.75, 0.9,
        "M_VEIL_Steel_Teal", c, axis=(0, 1, 0), seg=20, radius_top=1.9)
    for yy in (-2.8, 0.0, 2.8):
        torus("TurbineNacelleBand_%d_%d" % (index, int(yy * 10)), (x, y + yy, z),
              2.80, 0.08, "M_VEIL_Brass", c, axis=(0, 1, 0), major_seg=20)
    # static duct ring at the rotor plane
    torus("TurbineDuct_%d" % index, (x, y - 3.95, z), 4.85, 0.42,
          "M_VEIL_Steel_Teal", c, axis=(0, 1, 0), major_seg=28)
    for i in range(4):
        a = math.pi * 0.5 * i + math.pi * 0.25
        rod("TurbineDuctStay_%d_%d" % (index, i),
            (x + math.cos(a) * 2.7, y - 3.55, z + math.sin(a) * 2.7),
            (x + math.cos(a) * 4.75, y - 3.95, z + math.sin(a) * 4.75),
            0.09, "M_VEIL_Steel_Soot", c, seg=4)
    # exhaust stack behind the nacelle
    cyl("TurbineExhaust_%d" % index, (x, y + 4.4, z + 2.1), 0.85, 4.6,
        "M_VEIL_Steel_Soot", c, seg=12)
    torus("TurbineExhaustRim_%d" % index, (x, y + 4.4, z + 4.4), 0.95, 0.10,
          "M_VEIL_Safety", c, major_seg=12)
    # warning light
    box("TurbineBeacon_%d" % index, (x, y + 4.4, z + 4.7), (0.22, 0.22, 0.22),
        "M_VEIL_Glow", c)


def build_roof_turbines():
    for idx, x in enumerate((-10.0, 0.0, 10.0)):
        build_turbine(x, 0.0, 60.0, idx + 1)


# ---------------------------------------------------------------------------
# Moving rotors
# ---------------------------------------------------------------------------

def join(objects, name):
    """Merge meshes without bpy.ops (MCP context has no reliable JOIN override)."""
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


def build_rotor_z(name, blade_count, hub_r, tip_r, root_chord, tip_chord,
                  thickness, hub_height, location, segments=16, rim=True):
    c = col("70_MOVING")
    parts = [
        cyl(name + "_Hub", (0, 0, 0), hub_r, hub_height, "M_VEIL_Brass",
            c, seg=segments),
        cyl(name + "_HubCap", (0, 0, hub_height * 0.52), hub_r * 0.62,
            hub_height * 0.5, "M_VEIL_Steel_Soot", c, seg=segments),
    ]
    for i in range(blade_count):
        parts.append(blade(name + "_Blade_%02d" % i, hub_r * 0.9, tip_r,
                           root_chord, tip_chord, thickness, 26.0, 12.0,
                           360.0 * i / blade_count, "M_VEIL_Steel_Soot", c))
    if rim:
        parts.append(torus(name + "_Rim", (0, 0, 0), tip_r + 0.02, 0.09,
                           "M_VEIL_Steel_Soot", c, major_seg=blade_count * 2,
                           minor_seg=4))
    parts.append(torus(name + "_HubRing", (0, 0, hub_height * 0.32),
                       hub_r * 1.08, 0.07, "M_VEIL_Brass", c,
                       major_seg=segments * 2, minor_seg=4))
    joined = join(parts, name)
    joined.location = location
    return joined


def build_rotor_y(name, blade_count, hub_r, tip_r, root_chord, tip_chord,
                  thickness, hub_height, location, segments=16):
    c = col("70_MOVING")
    parts = [
        cyl(name + "_Hub", (0, 0, 0), hub_r, hub_height, "M_VEIL_Brass",
            c, seg=segments, axis=(0, 1, 0)),
        cyl(name + "_Nose", (0, -hub_height * 0.62, 0), hub_r * 0.72,
            hub_height * 0.55, "M_VEIL_Steel_Soot", c, axis=(0, 1, 0),
            seg=segments, radius_top=0.20),
    ]
    for i in range(blade_count):
        parts.append(blade(name + "_Blade_%02d" % i, hub_r * 0.92, tip_r,
                           root_chord, tip_chord, thickness, 27.0, 13.0,
                           360.0 * i / blade_count, "M_VEIL_Steel_Soot", c))
    parts.append(torus(name + "_Rim", (0, 0, 0), tip_r + 0.02, 0.10,
                       "M_VEIL_Steel_Soot", c, major_seg=blade_count * 3,
                       minor_seg=4))
    joined = join(parts, name)
    # XY rotor -> XZ rotor (axis becomes Blender Y, i.e. Unity Z after import)
    joined.data.transform(Matrix.Rotation(math.radians(90.0), 4, "X"))
    joined.location = location
    return joined


def build_all_rotors():
    rotors = []
    for idx, x in enumerate((-10.0, 0.0, 10.0)):
        rotors.append(build_rotor_y(
            "VeilFactory_Mega_Turbine_Rotor_%s" % "ABC"[idx], 4, 1.05, 4.55,
            1.45, 0.85, 0.24, 1.5, (x, -3.98, 60.0), segments=18))
    for idx, x in enumerate((-20.0, 20.0)):
        rotors.append(build_rotor_z(
            "VeilFactory_Mega_CoolFan_Rotor_%s" % "LR"[idx], 10, 0.75, 3.05,
            0.62, 0.34, 0.10, 0.65, (x, 14.0, 46.65 * 1.2), segments=14))
    for idx, x in enumerate((-17.0, 17.0)):
        rotors.append(build_rotor_z(
            "VeilFactory_Mega_ProcessFan_Rotor_%s" % "LR"[idx], 8, 0.42, 1.75,
            0.40, 0.22, 0.06, 0.40, (x, -10.0, 35.2), segments=12))
    return rotors


# ---------------------------------------------------------------------------
# Export
# ---------------------------------------------------------------------------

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

    build_base()
    build_pipe_yard()
    build_tanks_and_yard()
    build_hall_shell()
    build_hall_interior()
    build_process_tower(-17.0, -10.0, -1)
    build_process_tower(17.0, -10.0, 1)
    build_cooling_tower(-20.0, 14.0, 0)
    build_cooling_tower(20.0, 14.0, 1)
    build_stacks()
    build_roof_turbines()

    rotors = build_all_rotors()
    mover_set = set(rotors)
    markers = [o for o in bpy.data.objects if o.type == "EMPTY"]

    body_parts = [o for o in bpy.data.objects if o.type == "MESH" and o not in mover_set]
    body = join(body_parts, "VeilFactory_Mega_Body")

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.view_settings.look = "None"
    bpy.context.view_layer.update()

    bounds = world_bounds([body] + rotors)
    print("BODY_POLYS", len(body.data.polygons))
    print("BODY_TRIS", sum(len(p.vertices) - 2 for p in body.data.polygons))
    print("BODY_MATERIALS", [s.material.name for s in body.material_slots if s.material])
    for mover in rotors:
        print("MOVER", mover.name, "loc", tuple(round(v, 2) for v in mover.location),
              "polys", len(mover.data.polygons))
    if bounds:
        mn, mx = bounds
        print("BOUNDS_MIN", tuple(round(v, 2) for v in mn))
        print("BOUNDS_MAX", tuple(round(v, 2) for v in mx))
        print("SIZE", tuple(round(mx[i] - mn[i], 2) for i in range(3)))
    print("MARKERS", [m.name for m in markers])
    print("MESH_OBJECTS_LEFT", [o.name for o in bpy.data.objects if o.type == "MESH"])
    print("COLLECTION_COUNTS", {c.name: len(c.objects) for c in bpy.data.collections})

    os.makedirs(OUT_DIR, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)

    if os.environ.get("VEIL_EXPORT", "1") != "1":
        print("SAVED", BLEND_PATH)
        print("EXPORT SKIPPED (VEIL_EXPORT=0)")
        return

    bpy.ops.object.select_all(action="DESELECT")
    keep = [body] + rotors + markers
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
