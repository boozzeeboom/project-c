"""T-WTRP01 — multi-tier water purifier facility (Blender -> Unity FBX).
Archived under docs/dev/T-WTRP01 so the generator stays with the ticket.

Blender axes: X right, Y back/front (front = -Y), Z up, 1 unit = 1 metre.
Unity import keeps 1:1 scale with useFileScale=true, globalScale=1,
bakeAxisConversion=false. Blender +Z becomes Unity +Y, -Y becomes -Z.

Static geometry is joined into one multi-material body mesh. Moving parts
(main rotor, two auxiliary rotors, four dampers) are kept as separate meshes
with their origins on the rotation axis / hinge line.
"""

import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector


OUT_DIR = "/work/Assets/_Project/Art/Models/Stations/WaterPurifier"
BLEND_PATH = OUT_DIR + "/WaterPurifier_Mega.blend"
FBX_PATH = OUT_DIR + "/WaterPurifier_Mega.fbx"


# ---------------------------------------------------------------------------
# Materials (names are remapped to the M_PC_* palette by the Unity builder)
# ---------------------------------------------------------------------------

MATERIALS = {
    "M_WTRP_Steel_Teal": ((0.115, 0.215, 0.225, 1.0), 0.62, 0.42, None),
    "M_WTRP_Steel_Deep": ((0.070, 0.115, 0.125, 1.0), 0.70, 0.36, None),
    "M_WTRP_Concrete": ((0.290, 0.285, 0.265, 1.0), 0.00, 0.86, None),
    "M_WTRP_Pipe_Rust": ((0.285, 0.155, 0.090, 1.0), 0.45, 0.72, None),
    "M_WTRP_Brass": ((0.360, 0.245, 0.105, 1.0), 0.85, 0.34, None),
    "M_WTRP_Deck": ((0.145, 0.165, 0.170, 1.0), 0.55, 0.58, None),
    "M_WTRP_Safety": ((0.700, 0.500, 0.055, 1.0), 0.15, 0.55, None),
    "M_WTRP_Glass": ((0.075, 0.230, 0.190, 1.0), 0.10, 0.10, None),
    "M_WTRP_Light": ((0.700, 0.900, 0.860, 1.0), 0.00, 0.25, (0.45, 0.92, 0.80)),
    "M_WTRP_Filter": ((0.410, 0.370, 0.245, 1.0), 0.00, 0.92, None),
    "M_WTRP_Wet": ((0.030, 0.095, 0.085, 1.0), 0.00, 0.08, None),
}


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    root = bpy.data.collections.new("WATERPURIFIER")
    scene.collection.children.link(root)
    for name in (
        "00_BASE", "10_PIPES", "20_FILTERS", "30_TOWER",
        "40_DECK", "50_TURBINES", "60_MOVING", "90_MARKERS",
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
            bsdf.inputs["Emission Strength"].default_value = 3.0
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


def box(name, center, size, mat_name, collection, rot_x=0.0, rot_z=0.0):
    sx, sy, sz = (size[0] * 0.5, size[1] * 0.5, size[2] * 0.5)
    verts = [
        (-sx, -sy, -sz), (sx, -sy, -sz), (sx, sy, -sz), (-sx, sy, -sz),
        (-sx, -sy, sz), (sx, -sy, sz), (sx, sy, sz), (-sx, sy, sz),
    ]
    rot = Matrix.Rotation(rot_z, 3, "Z") @ Matrix.Rotation(rot_x, 3, "X")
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
        seg=16, radius_top=None, smooth=True):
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


def rod(name, p1, p2, radius, mat_name, collection, seg=12):
    a = Vector(p1)
    b = Vector(p2)
    d = b - a
    if d.length < 1e-5:
        return None
    return cyl(name, (a + b) * 0.5, radius, d.length, mat_name, collection,
               axis=d, seg=seg)


def sphere(name, center, radius, mat_name, collection, seg=12, rings=7):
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
          axis=(0, 0, 1), major_seg=24, minor_seg=6):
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
    # rings: 0 inner-bottom, 1 outer-bottom, 2 inner-top, 3 outer-top
    faces = []
    smooth = []
    for i in range(seg):
        j = (i + 1) % seg
        faces.append((2 * seg + i, 2 * seg + j, 3 * seg + j, 3 * seg + i))  # top
        smooth.append(False)
        faces.append((i, seg + i, seg + j, j))  # bottom
        smooth.append(False)
        faces.append((i, j, 2 * seg + j, 2 * seg + i))  # inner
        smooth.append(True)
        faces.append((seg + i, 3 * seg + i, 3 * seg + j, seg + j))  # outer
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
        # top rim
        faces.append(((n - 1) * seg + i, (n - 1) * seg + j,
                      base_inner + (n - 1) * seg + j, base_inner + (n - 1) * seg + i))
        smooth.append(False)
        # bottom rim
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
    return cyl(name, center, radius, 0.12, mat_name, collection, axis=axis, seg=14)


def valve(name, center, pipe_axis, stem_axis, collection, scale=1.0):
    c = Vector(center)
    pa = Vector(pipe_axis).normalized()
    sa = Vector(stem_axis).normalized()
    cyl(name + "_Body", c, 0.34 * scale, 0.55 * scale, "M_WTRP_Brass",
        collection, axis=pa, seg=12)
    for sign in (-1.0, 1.0):
        flange(name + "_Flange" + ("A" if sign < 0 else "B"),
               c + pa * sign * 0.30 * scale, pa, 0.44 * scale,
               "M_WTRP_Brass", collection)
    wheel_c = c + sa * 0.62 * scale
    rod(name + "_Stem", c, wheel_c, 0.055 * scale, "M_WTRP_Brass", collection, seg=8)
    torus(name + "_Wheel", wheel_c, 0.40 * scale, 0.055 * scale,
          "M_WTRP_Brass", collection, axis=sa, major_seg=18, minor_seg=5)
    # two perpendicular spokes in the wheel plane
    helper = pa if abs(pa.dot(sa)) < 0.9 else Vector((0, 0, 1))
    t1 = sa.cross(helper).normalized()
    t2 = sa.cross(t1).normalized()
    for k, t in enumerate((t1, t2)):
        rod(name + "_Spoke" + str(k), wheel_c - t * 0.34 * scale,
            wheel_c + t * 0.34 * scale, 0.035 * scale, "M_WTRP_Brass",
            collection, seg=6)


# ---------------------------------------------------------------------------
# Static facility
# ---------------------------------------------------------------------------

def build_base():
    c = col("00_BASE")
    box("BasePad", (0, 0, 0.25), (21.0, 17.0, 0.5), "M_WTRP_Concrete", c)
    box("BasePadTop", (0, 0, 0.52), (20.4, 16.4, 0.08), "M_WTRP_Deck", c)
    for name, pos, size in (
        ("CurbFront", (0, -8.42, 0.58), (20.6, 0.20, 0.18)),
        ("CurbBack", (0, 8.42, 0.58), (20.6, 0.20, 0.18)),
        ("CurbLeft", (-10.42, 0, 0.58), (0.20, 16.6, 0.18)),
        ("CurbRight", (10.42, 0, 0.58), (0.20, 16.6, 0.18)),
    ):
        box(name, pos, size, "M_WTRP_Steel_Deep", c)
    for i, (x, y) in enumerate(((-9.8, -7.8), (9.8, -7.8), (-9.8, 7.8), (9.8, 7.8))):
        box("HazardCorner_" + str(i + 1), (x, y, 0.68), (1.0, 0.10, 0.22),
            "M_WTRP_Safety", c)
    # wet stains where the dirty outlets discharge
    box("PuddleRight", (9.55, 0.0, 0.60), (1.9, 5.6, 0.06), "M_WTRP_Wet", c)
    box("PuddleLeft", (-9.75, -3.2, 0.60), (1.2, 3.0, 0.06), "M_WTRP_Wet", c)


def build_left_gallery():
    c = col("10_PIPES")
    x_posts = (-9.25, -5.15)
    frame_y = (-5.8, -2.9, 0.0, 2.9, 5.8)
    for fy in frame_y:
        for x in x_posts:
            box("RackPost", (x, fy, 2.55), (0.26, 0.26, 4.0),
                "M_WTRP_Steel_Teal", c)
        box("RackBeam", (-7.2, fy, 4.42), (4.4, 0.22, 0.22),
            "M_WTRP_Steel_Teal", c)
        for z in (1.05, 2.25, 3.45):
            box("RackTie", (-7.2, fy, z), (4.4, 0.14, 0.14),
                "M_WTRP_Steel_Teal", c)
    box("RackRoof", (-7.2, 0.0, 4.62), (4.5, 12.7, 0.12), "M_WTRP_Deck", c)

    levels = (
        (1.18, (-8.95, -8.30, -7.65, -7.00),
         (0.18, 0.24, 0.20, 0.30)),
        (2.38, (-9.00, -8.35, -7.70, -7.05),
         (0.22, 0.17, 0.26, 0.19)),
        (3.58, (-8.90, -8.30, -7.65, -7.05),
         (0.16, 0.21, 0.17, 0.24)),
    )
    for level, (z, xs, radii) in enumerate(levels):
        for idx, (x, r) in enumerate(zip(xs, radii)):
            rod("Pipe_L%d_%d" % (level, idx), (x, -6.25, z), (x, 6.25, z), r,
                "M_WTRP_Pipe_Rust", c)
            for fy in frame_y:
                flange("PipeFlange_L%d_%d" % (level, idx), (x, fy, z),
                       (0, 1, 0), r + 0.09, "M_WTRP_Pipe_Rust", c)

    # vertical connectors between pipe levels
    for idx, y in enumerate((-5.2, 0.0, 5.2)):
        rod("RiserA_L%d" % idx, (-8.30, y, 1.18), (-8.30, y, 2.38), 0.20,
            "M_WTRP_Pipe_Rust", c)
        rod("RiserB_L%d" % idx, (-8.35, y, 2.38), (-8.35, y, 3.58), 0.19,
            "M_WTRP_Pipe_Rust", c)
        sphere("RiserJoint_L%d_A" % idx, (-8.30, y, 1.18), 0.26,
               "M_WTRP_Pipe_Rust", c)
        sphere("RiserJoint_L%d_B" % idx, (-8.35, y, 2.38), 0.25,
               "M_WTRP_Pipe_Rust", c)

    for idx, (y, z) in enumerate(((-4.3, 2.38), (-1.0, 3.58), (2.2, 2.38), (4.9, 1.18))):
        valve("Valve_L%d" % idx, (-8.32, y, z), (0, 1, 0), (-1, 0, 0), c, 0.9)

    # pumps in front of the rack
    for idx, x in enumerate((-8.55, -6.25)):
        y = -7.25
        box("PumpBase_" + str(idx), (x, y, 0.62), (1.6, 1.3, 0.20),
            "M_WTRP_Steel_Deep", c)
        cyl("PumpBody_" + str(idx), (x, y + 0.15, 1.12), 0.52, 1.30,
            "M_WTRP_Steel_Deep", c, axis=(0, 1, 0), seg=16)
        torus("PumpRing_" + str(idx), (x, y + 0.72, 1.12), 0.55, 0.07,
              "M_WTRP_Brass", c, axis=(0, 1, 0))
        box("PumpMotor_" + str(idx), (x, y - 0.72, 1.12), (0.85, 0.75, 0.75),
            "M_WTRP_Steel_Teal", c)
        rod("PumpPipe_" + str(idx), (x, y + 0.75, 1.12), (x, -6.25, 1.18),
            0.24, "M_WTRP_Pipe_Rust", c)

    # left dirty-water outlet
    rod("DirtyLeft_A", (-9.25, -3.2, 1.70), (-9.75, -3.2, 1.70), 0.30,
        "M_WTRP_Pipe_Rust", c)
    sphere("DirtyLeft_Elbow", (-9.75, -3.2, 1.70), 0.36, "M_WTRP_Pipe_Rust", c)
    rod("DirtyLeft_Down", (-9.75, -3.2, 1.70), (-9.75, -3.2, 0.30), 0.30,
        "M_WTRP_Pipe_Rust", c)
    flange("DirtyLeft_Flange", (-9.75, -3.2, 0.36), (0, 0, 1), 0.44,
           "M_WTRP_Brass", c)
    valve("Valve_DirtyLeft", (-9.45, -3.2, 1.70), (1, 0, 0), (0, 0, 1), c, 0.85)
    marker("FX_Outlet_Dirty_04", (-9.75, -3.2, 0.24))

    # upper overflow spout with a ~2 m visible fall
    rod("OverflowLeft_A", (-9.20, 4.90, 4.78), (-9.85, 4.90, 4.78), 0.28,
        "M_WTRP_Pipe_Rust", c)
    sphere("OverflowLeft_Elbow", (-9.85, 4.90, 4.78), 0.34,
           "M_WTRP_Pipe_Rust", c)
    rod("OverflowLeft_B", (-9.85, 4.90, 4.78), (-9.85, 4.90, 2.80), 0.28,
        "M_WTRP_Pipe_Rust", c)
    flange("OverflowLeft_Mouth", (-9.85, 4.90, 2.84), (0, 0, 1), 0.40,
           "M_WTRP_Brass", c)
    cyl("OverflowLeft_Hole", (-9.85, 4.90, 2.785), 0.21, 0.02,
        "M_WTRP_Steel_Deep", c, seg=14)
    valve("Valve_OverflowLeft", (-9.45, 4.90, 4.78), (1, 0, 0), (0, 0, 1), c, 0.75)
    box("PuddleOverflowLeft", (-9.85, 4.90, 0.60), (1.4, 2.4, 0.06),
        "M_WTRP_Wet", c)
    marker("FX_Outlet_Dirty_05", (-9.85, 4.90, 2.78))

    railing("Rail_L_Outer", (-9.42, -6.35, 4.68), (-9.42, 6.35, 4.68), 1.10)
    railing("Rail_L_Front", (-9.42, -6.35, 4.68), (-5.05, -6.35, 4.68), 1.10)
    railing("Rail_L_Back", (-9.42, 6.35, 4.68), (-5.05, 6.35, 4.68), 1.10)


def build_right_gallery():
    c = col("20_FILTERS")
    # filter vessels
    for idx, y in enumerate((-3.4, 0.0, 3.4)):
        x = 7.2
        cyl("FilterVessel_%d" % idx, (x, y, 3.28), 1.02, 4.10,
            "M_WTRP_Steel_Deep", c, seg=20)
        cyl("FilterDome_%d" % idx, (x, y, 5.45), 1.02, 0.45,
            "M_WTRP_Steel_Deep", c, seg=20, radius_top=0.55)
        cyl("FilterFoot_%d" % idx, (x, y, 1.22), 0.95, 0.14,
            "M_WTRP_Steel_Teal", c, seg=20)
        for sign in (-1.0, 1.0):
            for sx in (-0.55, 0.55):
                box("FilterLeg_%d" % idx, (x + sx, y + sign * 0.55, 0.85),
                    (0.18, 0.18, 0.55), "M_WTRP_Steel_Teal", c)
        for z in (2.10, 4.55):
            torus("FilterHoop_%d_%d" % (idx, int(z * 10)), (x, y, z), 1.07, 0.07,
                  "M_WTRP_Steel_Teal", c, axis=(0, 0, 1), major_seg=20)
        box("FilterGlass_%d" % idx, (x, y - 1.04, 3.45), (0.52, 0.06, 2.05),
            "M_WTRP_Glass", c)
        for gz in (2.55, 4.35):
            box("FilterGlassRim_%d_%d" % (idx, int(gz * 10)),
                (x, y - 1.08, gz), (0.62, 0.05, 0.08),
                "M_WTRP_Brass", c)
        rod("FilterTopPipe_%d" % idx, (x, y, 5.75), (x, y, 6.55), 0.34,
            "M_WTRP_Pipe_Rust", c)
        sphere("FilterTopJoint_%d" % idx, (x, y, 6.55), 0.40,
               "M_WTRP_Pipe_Rust", c)

    # rack frame and perimeter walkways
    for fy in (-6.0, -3.0, 0.0, 3.0, 6.0):
        for x in (5.15, 9.25):
            box("FilterPost", (x, fy, 2.55), (0.24, 0.24, 4.0),
                "M_WTRP_Steel_Teal", c)
        box("FilterBeam", (7.2, fy, 4.45), (4.1, 0.20, 0.20),
            "M_WTRP_Steel_Teal", c)
    for x in (5.72, 8.68):
        box("FilterWalk", (x, 0.0, 4.62), (1.12, 12.4, 0.12), "M_WTRP_Deck", c)
    for y in (-6.15, 6.15):
        box("FilterWalkEnd", (7.2, y, 4.62), (4.3, 1.05, 0.12), "M_WTRP_Deck", c)
    railing("Rail_R_Outer", (9.38, -6.2, 4.68), (9.38, 6.2, 4.68), 1.10)
    railing("Rail_R_Front", (5.15, -6.2, 4.68), (9.38, -6.2, 4.68), 1.10)
    railing("Rail_R_Back", (5.15, 6.2, 4.68), (9.38, 6.2, 4.68), 1.10)
    railing("Rail_R_Inner", (5.10, -6.2, 4.68), (5.10, 6.2, 4.68), 1.10)

    # control cabinet
    box("FilterControl", (9.22, -5.05, 3.10), (0.36, 1.15, 1.55),
        "M_WTRP_Steel_Teal", c)
    box("FilterControlGlass", (9.02, -5.05, 3.28), (0.06, 0.80, 0.62),
        "M_WTRP_Glass", c)
    box("FilterControlLamp", (9.01, -5.05, 3.75), (0.05, 0.18, 0.18),
        "M_WTRP_Light", c)

    # dirty-water outlets on +X
    rod("FilterManifold", (8.20, -3.4, 2.05), (8.20, 3.4, 2.05), 0.42,
        "M_WTRP_Pipe_Rust", c)
    for idx, y in enumerate((-3.4, 0.0, 3.4)):
        rod("FilterDrop_A_%d" % idx, (7.2, y, 1.20), (8.20, y, 1.20), 0.26,
            "M_WTRP_Pipe_Rust", c)
        sphere("FilterDrop_Elbow_%d" % idx, (8.20, y, 1.20), 0.32,
               "M_WTRP_Pipe_Rust", c)
        rod("FilterDrop_B_%d" % idx, (8.20, y, 1.20), (8.20, y, 2.05), 0.26,
            "M_WTRP_Pipe_Rust", c)
        sphere("FilterDrop_Tee_%d" % idx, (8.20, y, 2.05), 0.34,
               "M_WTRP_Pipe_Rust", c)

    for idx, y in enumerate((-2.6, 0.0, 2.6)):
        rod("DirtyOut_A_%d" % idx, (8.20, y, 2.05), (9.55, y, 2.05), 0.34,
            "M_WTRP_Pipe_Rust", c)
        sphere("DirtyOut_Elbow_%d" % idx, (9.55, y, 2.05), 0.40,
               "M_WTRP_Pipe_Rust", c)
        rod("DirtyOut_Down_%d" % idx, (9.55, y, 2.05), (9.55, y, 0.28), 0.34,
            "M_WTRP_Pipe_Rust", c)
        flange("DirtyOut_Flange_%d" % idx, (9.55, y, 0.38), (0, 0, 1), 0.48,
               "M_WTRP_Brass", c)
        valve("Valve_Dirty_%d" % idx, (8.65, y, 2.05), (1, 0, 0), (0, 0, 1),
              c, 0.85)
        rod("DirtyOut_Leg_%d" % idx, (9.20, y, 1.10), (9.20, y, 0.55), 0.11,
            "M_WTRP_Steel_Teal", c)
        marker("FX_Outlet_Dirty_%02d" % (idx + 1), (9.55, y, 0.24))

    marker("FX_Splash_Basin", (9.62, 0.0, 0.10))

    # upper overflow spout on the filter wing
    rod("OverflowRight_A", (8.55, -5.90, 4.78), (9.85, -5.90, 4.78), 0.28,
        "M_WTRP_Pipe_Rust", c)
    sphere("OverflowRight_Elbow", (9.85, -5.90, 4.78), 0.34,
           "M_WTRP_Pipe_Rust", c)
    rod("OverflowRight_B", (9.85, -5.90, 4.78), (9.85, -5.90, 2.80), 0.28,
        "M_WTRP_Pipe_Rust", c)
    flange("OverflowRight_Mouth", (9.85, -5.90, 2.84), (0, 0, 1), 0.40,
           "M_WTRP_Brass", c)
    cyl("OverflowRight_Hole", (9.85, -5.90, 2.785), 0.21, 0.02,
        "M_WTRP_Steel_Deep", c, seg=14)
    valve("Valve_OverflowRight", (8.95, -5.90, 4.78), (1, 0, 0), (0, 0, 1), c, 0.75)
    box("PuddleOverflowRight", (9.85, -5.90, 0.60), (1.4, 2.4, 0.06),
        "M_WTRP_Wet", c)
    marker("FX_Outlet_Dirty_06", (9.85, -5.90, 2.78))


def build_hall():
    c = col("40_DECK")
    # shell
    box("HallFront", (0.0, -8.05, 7.30), (9.6, 0.40, 5.40),
        "M_WTRP_Concrete", c)
    for sign in (-1.0, 1.0):
        box("HallSide", (sign * 4.60, -5.72, 7.30), (0.40, 4.85, 5.40),
            "M_WTRP_Concrete", c)
    box("HallRoof", (0.0, -5.72, 10.0), (9.8, 5.2, 0.30),
        "M_WTRP_Concrete", c)
    box("HallFloorEdge", (0.0, -7.95, 4.68), (9.6, 0.55, 0.16),
        "M_WTRP_Deck", c)

    # front ribs and trim
    for i in range(7):
        x = -4.55 + i * (9.1 / 6.0)
        box("HallRib_%d" % i, (x, -8.28, 7.30), (0.16, 0.10, 5.40),
            "M_WTRP_Steel_Teal", c)
    box("HallBeltLow", (0.0, -8.29, 4.92), (9.6, 0.10, 0.28),
        "M_WTRP_Steel_Teal", c)
    box("HallBeltHigh", (0.0, -8.29, 9.86), (9.6, 0.10, 0.28),
        "M_WTRP_Steel_Teal", c)

    # door, steps, hazard
    box("HallDoor", (0.0, -8.30, 5.52), (2.05, 0.14, 1.82),
        "M_WTRP_Steel_Deep", c)
    for i in range(3):
        box("HallStep_%d" % i, (0.0, -8.66 - i * 0.30, 0.62 + i * 0.24),
            (2.35, 0.30, 0.24), "M_WTRP_Concrete", c)
    for sx in (-1.25, 1.25):
        box("DoorStripe", (sx, -8.36, 6.30), (0.20, 0.06, 0.60),
            "M_WTRP_Safety", c)
    for sx in (-1.42, 1.42):
        box("DoorLamp", (sx, -8.34, 6.62), (0.16, 0.08, 0.34),
            "M_WTRP_Light", c)

    # portholes and vents
    for i in range(5):
        x = -3.2 + i * 1.6
        cyl("Porthole_%d" % i, (x, -8.28, 9.48), 0.27, 0.12,
            "M_WTRP_Glass", c, axis=(0, 1, 0), seg=18)
        torus("PortholeRim_%d" % i, (x, -8.30, 9.48), 0.31, 0.05,
              "M_WTRP_Brass", c, axis=(0, 1, 0), major_seg=18)
    for sx in (-4.05, 4.05):
        for row in range(3):
            box("HallVent", (sx, -8.31, 5.55 + row * 0.22),
                (0.72, 0.06, 0.10), "M_WTRP_Steel_Deep", c)

    # vertical risers with valves
    for sx in (-4.15, 4.15):
        rod("HallRiser_A", (sx, -8.52, 0.58), (sx, -8.52, 10.10), 0.34,
            "M_WTRP_Pipe_Rust", c)
        sphere("HallRiserJoint", (sx, -8.52, 10.10), 0.42,
               "M_WTRP_Pipe_Rust", c)
        rod("HallRiser_B", (sx, -8.52, 10.10), (sx, -7.55, 10.10), 0.34,
            "M_WTRP_Pipe_Rust", c)
        for z in (2.4, 5.0, 7.6):
            flange("HallRiserFlange", (sx, -8.52, z), (0, 0, 1), 0.46,
                   "M_WTRP_Pipe_Rust", c)
        valve("Valve_Riser", (sx, -8.52, 2.9), (0, 0, 1), (-1 if sx < 0 else 1, 0, 0),
              c, 0.8)

    # roof equipment
    for sx in (-1.55, 1.55):
        box("RoofDuctBox", (sx, -6.05, 10.38), (1.45, 2.0, 0.70),
            "M_WTRP_Steel_Teal", c)
        rod("RoofDuctUp", (sx, -7.8, 10.38), (sx, -7.8, 11.2), 0.42,
            "M_WTRP_Steel_Teal", c)
        sphere("RoofDuctJoint", (sx, -7.8, 11.2), 0.48,
               "M_WTRP_Steel_Teal", c)
    cyl("RoofStack", (0.0, -6.95, 11.15), 0.50, 2.0, "M_WTRP_Steel_Deep",
        c, seg=16)
    cyl("RoofStackCap", (0.0, -6.95, 12.18), 0.72, 0.16, "M_WTRP_Steel_Deep",
        c, seg=16)

    # ducts from hall roof into the cooling tower
    for sx in (-2.05, 2.05):
        rod("TowerDuct_A", (sx, -4.05, 10.55), (sx, -0.60, 10.55), 0.55,
            "M_WTRP_Steel_Teal", c)
        sphere("TowerDuctJoint", (sx, -0.60, 10.55), 0.62,
               "M_WTRP_Steel_Teal", c)
        rod("TowerDuct_B", (sx, -0.60, 10.55), (sx, 0.10, 12.10), 0.55,
            "M_WTRP_Steel_Teal", c)
        flange("TowerDuctFlange", (sx, -2.4, 10.55), (0, 1, 0), 0.66,
               "M_WTRP_Steel_Deep", c)

    # auxiliary turbine housings (static part)
    for sx in (-3.55, 3.55):
        for dx, dy in ((-0.62, -0.62), (0.62, -0.62), (-0.62, 0.62), (0.62, 0.62)):
            box("AuxTurbineLeg", (sx + dx, -6.75 + dy, 10.30),
                (0.16, 0.16, 0.60), "M_WTRP_Steel_Teal", c)
        cyl("AuxTurbineHousing", (sx, -6.75, 10.90), 1.02, 0.95,
            "M_WTRP_Steel_Deep", c, seg=20)
        torus("AuxTurbineRim", (sx, -6.75, 11.34), 1.02, 0.08,
              "M_WTRP_Brass", c, major_seg=20)
        cyl("AuxTurbineShaft", (sx, -6.75, 11.45), 0.22, 0.40,
            "M_WTRP_Brass", c, seg=12)

    # front catwalk + ladder
    box("HallCatwalk", (0.0, -8.72, 4.62), (10.4, 1.25, 0.12),
        "M_WTRP_Deck", c)
    railing("Rail_Hall_Front", (-5.1, -9.30, 4.68), (5.1, -9.30, 4.68), 1.10)
    railing("Rail_Hall_L", (-5.1, -9.30, 4.68), (-5.1, -8.10, 4.68), 1.10)
    railing("Rail_Hall_R", (5.1, -9.30, 4.68), (5.1, -8.10, 4.68), 1.10)
    for sx in (-5.55, -4.95):
        rod("LadderRail", (sx, -8.48, 0.55), (sx, -8.48, 4.60), 0.05,
            "M_WTRP_Safety", c, seg=6)
    for i in range(12):
        z = 0.75 + i * 0.32
        box("LadderRung_%d" % i, (-5.25, -8.48, z), (0.62, 0.06, 0.05),
            "M_WTRP_Safety", c)

    # lanterns on the hall corners
    for sx in (-4.18, 4.18):
        box("HallLantern", (sx, -8.36, 4.98), (0.18, 0.06, 0.20),
            "M_WTRP_Light", c)


def build_back_block():
    c = col("20_FILTERS")
    box("BackBlock", (0.0, 7.20, 3.05), (9.6, 2.0, 4.90),
        "M_WTRP_Concrete", c)
    for row in range(4):
        box("BackLouver", (0.0, 6.18, 1.55 + row * 0.55), (7.6, 0.08, 0.18),
            "M_WTRP_Steel_Deep", c)
    for sx in (-3.4, 3.4):
        cyl("BackChimney", (sx, 7.25, 6.05), 0.34, 2.0,
            "M_WTRP_Steel_Deep", c, seg=12)
        cyl("BackChimneyCap", (sx, 7.25, 7.08), 0.48, 0.12,
            "M_WTRP_Steel_Deep", c, seg=12)
    rod("BackManifold", (-4.2, 5.95, 4.55), (4.2, 5.95, 4.55), 0.30,
        "M_WTRP_Pipe_Rust", c)
    for sx in (-3.2, 0.0, 3.2):
        rod("BackManifoldDrop", (sx, 5.95, 4.55), (sx, 5.95, 1.0), 0.22,
            "M_WTRP_Pipe_Rust", c)
    box("BackLantern", (0.0, 6.18, 3.60), (0.30, 0.06, 0.18),
        "M_WTRP_Light", c)


def build_main_tower():
    c = col("30_TOWER")
    cx, cy = 0.0, 1.5
    # legs
    leg_count = 18
    for i in range(leg_count):
        a = 2.0 * math.pi * i / leg_count
        p0 = (cx + math.cos(a) * 4.32, cy + math.sin(a) * 4.32, 0.58)
        p1 = (cx + math.cos(a) * 4.55, cy + math.sin(a) * 4.55, 4.62)
        rod("TowerLeg_%d" % i, p0, p1, 0.17, "M_WTRP_Concrete", c, seg=8)
        a2 = 2.0 * math.pi * ((i + 1) % leg_count) / leg_count
        q0 = (cx + math.cos(a2) * 4.32, cy + math.sin(a2) * 4.32, 0.58)
        q1 = (cx + math.cos(a2) * 4.55, cy + math.sin(a2) * 4.55, 4.62)
        mid = (Vector(p0) + Vector(p1) + Vector(q0) + Vector(q1)) * 0.25
        if i % 2 == 0:
            rod("TowerBrace_%d" % i, (p0[0], p0[1], 1.55), (q1[0], q1[1], 3.45),
                0.075, "M_WTRP_Steel_Deep", c, seg=6)
    torus("TowerBaseRing", (cx, cy, 0.72), 4.60, 0.14,
          "M_WTRP_Concrete", c, major_seg=32)
    torus("TowerShellRing", (cx, cy, 4.58), 4.56, 0.16,
          "M_WTRP_Steel_Deep", c, major_seg=32)

    profile = (
        (4.55, 4.60), (4.45, 5.70), (4.02, 7.00), (3.58, 8.60),
        (3.24, 10.20), (3.05, 11.80), (2.99, 13.20), (3.08, 14.60),
        (3.30, 16.00), (3.52, 17.00),
    )
    lathe_shell("TowerShell", (cx, cy), profile, 0.26,
                "M_WTRP_Concrete", c, seg=36)

    # vertical stiffener ribs following the profile
    rib_points = (profile[1], profile[3], profile[5], profile[7], profile[9])
    for i in range(12):
        a = 2.0 * math.pi * i / 12
        for k in range(len(rib_points) - 1):
            r0, z0 = rib_points[k]
            r1, z1 = rib_points[k + 1]
            p0 = (cx + math.cos(a) * (r0 + 0.03), cy + math.sin(a) * (r0 + 0.03), z0)
            p1 = (cx + math.cos(a) * (r1 + 0.03), cy + math.sin(a) * (r1 + 0.03), z1)
            rod("TowerRib_%d_%d" % (i, k), p0, p1, 0.055,
                "M_WTRP_Steel_Deep", c, seg=6)
    for r, z in ((3.58, 8.60), (3.05, 11.80), (3.30, 16.00)):
        torus("TowerBand_%d" % int(z * 10), (cx, cy, z), r + 0.05, 0.055,
              "M_WTRP_Steel_Deep", c, major_seg=36)

    # mid-height maintenance ring
    ring_slab("TowerMidDeck", (cx, cy, 11.86), 3.08, 4.02, 0.12,
              "M_WTRP_Deck", c, seg=32)
    for i in range(16):
        a = 2.0 * math.pi * i / 16
        x = cx + math.cos(a) * 3.96
        y = cy + math.sin(a) * 3.96
        rod("TowerMidPost_%d" % i, (x, y, 11.92), (x, y, 12.92), 0.035,
            "M_WTRP_Safety", c, seg=5)
    torus("TowerMidRail", (cx, cy, 12.92), 3.96, 0.045,
          "M_WTRP_Safety", c, major_seg=36)
    for i in range(4):
        a = 2.0 * math.pi * i / 4 + math.pi / 4
        p0 = (cx + math.cos(a) * 3.02, cy + math.sin(a) * 3.02, 10.55)
        p1 = (cx + math.cos(a) * 3.96, cy + math.sin(a) * 3.96, 11.86)
        rod("TowerMidStrut_%d" % i, p0, p1, 0.055, "M_WTRP_Steel_Deep", c, seg=6)

    # exterior utility pipes following the shell on the back side
    pipe_profile = ((4.45, 5.70), (3.58, 8.60), (3.05, 11.80),
                    (3.08, 14.60), (3.52, 17.00))
    for idx, base_angle in enumerate((math.radians(212.0), math.radians(328.0))):
        for k in range(len(pipe_profile) - 1):
            r0, z0 = pipe_profile[k]
            r1, z1 = pipe_profile[k + 1]
            a0 = base_angle + (0.06 if k % 2 else 0.0)
            a1 = base_angle + (0.06 if (k + 1) % 2 else 0.0)
            p0 = (cx + math.cos(a0) * (r0 + 0.20), cy + math.sin(a0) * (r0 + 0.20), z0)
            p1 = (cx + math.cos(a1) * (r1 + 0.20), cy + math.sin(a1) * (r1 + 0.20), z1)
            rod("TowerUtilityPipe_%d_%d" % (idx, k), p0, p1, 0.115,
                "M_WTRP_Pipe_Rust", c, seg=8)
            if k > 0:
                sphere("TowerUtilityJoint_%d_%d" % (idx, k), p0, 0.15,
                       "M_WTRP_Pipe_Rust", c)

    # top deck
    ring_slab("TowerDeck", (cx, cy, 17.18), 3.25, 5.30, 0.16,
              "M_WTRP_Deck", c, seg=36)
    for i in range(8):
        a = 2.0 * math.pi * i / 8
        d = (math.cos(a), math.sin(a), 0.0)
        p0 = (cx + d[0] * 3.30, cy + d[1] * 3.30, 17.08)
        p1 = (cx + d[0] * 5.28, cy + d[1] * 5.28, 17.08)
        rod("TowerDeckBeam_%d" % i, p0, p1, 0.10,
            "M_WTRP_Steel_Deep", c, seg=6)
    for i in range(20):
        a = 2.0 * math.pi * i / 20
        x = cx + math.cos(a) * 5.25
        y = cy + math.sin(a) * 5.25
        rod("TowerRailPost_%d" % i, (x, y, 17.26), (x, y, 18.32), 0.045,
            "M_WTRP_Safety", c, seg=6)
    torus("TowerRailTop", (cx, cy, 18.32), 5.25, 0.055,
          "M_WTRP_Safety", c, major_seg=40)

    # turbine housing on the deck
    cyl("TowerTurbineBase", (cx, cy, 17.26), 3.42, 0.16,
        "M_WTRP_Steel_Deep", c, seg=28)
    cyl("TowerTurbineHousing", (cx, cy, 18.42), 2.45, 2.20,
        "M_WTRP_Steel_Deep", c, seg=28)
    torus("TowerTurbineRim", (cx, cy, 19.50), 2.45, 0.12,
          "M_WTRP_Steel_Deep", c, major_seg=28)
    cyl("TowerTurbineCap", (cx, cy, 19.78), 2.45, 0.42,
        "M_WTRP_Steel_Deep", c, seg=28, radius_top=1.15)
    cyl("TowerTurbineShaft", (cx, cy, 20.02), 0.34, 0.55,
        "M_WTRP_Brass", c, seg=14)
    for i in range(6):
        a = 2.0 * math.pi * i / 6
        x = cx + math.cos(a) * 2.48
        y = cy + math.sin(a) * 2.48
        box("TowerTurbineVent_%d" % i, (x, y, 18.35), (0.42, 0.10, 1.20),
            "M_WTRP_Steel_Teal", c, rot_z=a)
    for sx, sy in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        box("TowerTurbineFoot", (cx + sx * 1.75, cy + sy * 1.75, 17.55),
            (0.42, 0.42, 0.62), "M_WTRP_Steel_Teal", c)

    for sx in (-1.0, 1.0):
        box("TowerDeckLamp", (cx + sx * 4.9, cy, 17.72), (0.24, 0.24, 0.18),
            "M_WTRP_Light", c)

    marker("FX_Steam_MainTop", (cx, cy, 17.62))


def build_aux_tower():
    c = col("30_TOWER")
    cx, cy = -7.20, 2.60
    for i in range(10):
        a = 2.0 * math.pi * i / 10
        p0 = (cx + math.cos(a) * 1.95, cy + math.sin(a) * 1.95, 4.62)
        p1 = (cx + math.cos(a) * 2.05, cy + math.sin(a) * 2.05, 5.35)
        rod("AuxTowerLeg_%d" % i, p0, p1, 0.10, "M_WTRP_Concrete", c, seg=6)
    torus("AuxTowerBaseRing", (cx, cy, 4.78), 2.05, 0.10,
          "M_WTRP_Concrete", c, major_seg=24)
    profile = (
        (2.05, 5.30), (1.96, 6.30), (1.72, 7.40), (1.48, 8.50),
        (1.38, 9.40), (1.44, 10.20), (1.56, 10.95),
    )
    lathe_shell("AuxTowerShell", (cx, cy), profile, 0.15,
                "M_WTRP_Concrete", c, seg=24)
    ring_slab("AuxTowerDeck", (cx, cy, 11.08), 1.32, 2.05, 0.10,
              "M_WTRP_Deck", c, seg=24)
    for i in range(10):
        a = 2.0 * math.pi * i / 10
        x = cx + math.cos(a) * 2.02
        y = cy + math.sin(a) * 2.02
        rod("AuxTowerRailPost_%d" % i, (x, y, 11.13), (x, y, 11.78), 0.035,
            "M_WTRP_Safety", c, seg=5)
    torus("AuxTowerRailTop", (cx, cy, 11.78), 2.02, 0.045,
          "M_WTRP_Safety", c, major_seg=26)
    marker("FX_Steam_AuxTop", (cx, cy, 11.18))


def railing(name, p0, p1, height):
    c = col("40_DECK")
    a = Vector(p0)
    b = Vector(p1)
    d = b - a
    length = d.length
    if length < 0.05:
        return
    steps = max(2, int(length / 1.4) + 1)
    for i in range(steps + 1):
        p = a.lerp(b, i / steps)
        rod(name + "_Post_%d" % i, p, p + Vector((0, 0, height)), 0.035,
            "M_WTRP_Safety", c, seg=5)
    rod(name + "_Top", a + Vector((0, 0, height)), b + Vector((0, 0, height)),
        0.038, "M_WTRP_Safety", c, seg=6)
    rod(name + "_Mid", a + Vector((0, 0, height * 0.55)),
        b + Vector((0, 0, height * 0.55)), 0.028, "M_WTRP_Safety", c, seg=5)


def marker(name, position):
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_type = "PLAIN_AXES"
    empty.empty_display_size = 0.55
    empty.location = position
    col("90_MARKERS").objects.link(empty)
    return empty


# ---------------------------------------------------------------------------
# Moving parts
# ---------------------------------------------------------------------------

def build_rotor(name, blade_count, hub_r, tip_r, root_chord, tip_chord,
                thickness, rim_tube, hub_height, location, segments=16,
                inner_ring_r=None):
    c = col("60_MOVING")
    parts = [
        cyl(name + "_Hub", (0, 0, 0), hub_r, hub_height, "M_WTRP_Brass",
            c, seg=segments),
        cyl(name + "_HubCap", (0, 0, hub_height * 0.55), hub_r * 0.58,
            hub_height * 0.55, "M_WTRP_Steel_Deep", c, seg=segments),
    ]
    for i in range(blade_count):
        parts.append(blade(name + "_Blade_%02d" % i, hub_r * 0.92, tip_r,
                           root_chord, tip_chord, thickness, 24.0, 11.0,
                           360.0 * i / blade_count, "M_WTRP_Steel_Deep", c))
    parts.append(torus(name + "_Rim", (0, 0, 0), tip_r + 0.02, rim_tube,
                       "M_WTRP_Steel_Deep", c, major_seg=blade_count * 2,
                       minor_seg=5))
    if inner_ring_r is not None:
        parts.append(torus(name + "_InnerRing", (0, 0, 0), inner_ring_r, 0.07,
                           "M_WTRP_Steel_Deep", c, major_seg=blade_count * 2,
                           minor_seg=5))
    joined = join(parts, name)
    joined.location = location
    return joined


def build_damper(name, length, height, location, hinge_axis="X"):
    c = col("60_MOVING")
    parts = []
    parts.append(box(name + "_HingeBeam", (0, 0, 0.0), (length, 0.24, 0.24),
                     "M_WTRP_Steel_Teal", c))
    for sx in (-1.0, 1.0):
        parts.append(box(name + "_Stile", (sx * (length * 0.5 - 0.07), 0, -height * 0.5),
                         (0.14, 0.16, height), "M_WTRP_Steel_Teal", c))
    parts.append(box(name + "_BottomRail", (0, 0, -height + 0.07),
                     (length, 0.16, 0.14), "M_WTRP_Steel_Teal", c))
    slat_count = 5
    slat_h = (height - 0.30) / slat_count
    for i in range(slat_count):
        z = -0.20 - slat_h * (i + 0.5)
        parts.append(box(name + "_Slat_%d" % i, (0, 0, z),
                         (length - 0.22, 0.05, slat_h * 0.82),
                         "M_WTRP_Steel_Deep", c, rot_x=math.radians(32)))
    parts.append(box(name + "_StripeA", (-length * 0.5 + 0.42, -0.10, -0.30),
                     (0.55, 0.03, 0.28), "M_WTRP_Safety", c))
    parts.append(box(name + "_StripeB", (length * 0.5 - 0.42, -0.10, -0.30),
                     (0.55, 0.03, 0.28), "M_WTRP_Safety", c))
    if hinge_axis == "Y":
        rot = Matrix.Rotation(math.radians(90.0), 4, "Z")
        for part in parts:
            part.data.transform(rot)
    joined = join(parts, name)
    joined.location = location
    return joined


# ---------------------------------------------------------------------------
# Join / export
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
    build_left_gallery()
    build_right_gallery()
    build_hall()
    build_back_block()
    build_main_tower()
    build_aux_tower()

    main_rotor = build_rotor(
        "WaterPurifier_Mega_Rotor_Main", 16, 0.95, 4.70, 1.05, 0.62,
        0.16, 0.11, 0.90, (0.0, 1.5, 20.28), inner_ring_r=2.65)
    aux_left = build_rotor(
        "WaterPurifier_Mega_Rotor_Aux_L", 8, 0.30, 1.35, 0.34, 0.20,
        0.055, 0.045, 0.34, (-3.55, -6.75, 11.58), segments=12)
    aux_right = build_rotor(
        "WaterPurifier_Mega_Rotor_Aux_R", 8, 0.30, 1.35, 0.34, 0.20,
        0.055, 0.045, 0.34, (3.55, -6.75, 11.58), segments=12)

    dampers = [
        build_damper("WaterPurifier_Mega_Damper_Front_L", 2.65, 2.00,
                     (-2.70, -8.33, 8.82), "X"),
        build_damper("WaterPurifier_Mega_Damper_Front_R", 2.65, 2.00,
                     (2.70, -8.33, 8.82), "X"),
        build_damper("WaterPurifier_Mega_Damper_Side_L_Front", 2.65, 2.00,
                     (-9.56, -3.20, 3.92), "Y"),
        build_damper("WaterPurifier_Mega_Damper_Side_L_Back", 2.65, 2.00,
                     (-9.56, 1.60, 3.92), "Y"),
    ]

    movers = [main_rotor, aux_left, aux_right] + dampers
    mover_set = set(movers)
    markers = [o for o in bpy.data.objects if o.type == "EMPTY"]

    body_parts = [
        o for o in bpy.data.objects
        if o.type == "MESH" and o not in mover_set
    ]
    body = join(body_parts, "WaterPurifier_Mega_Body")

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
    print("MARKERS", [m.name for m in markers])
    print("MESH_OBJECTS_LEFT", [o.name for o in bpy.data.objects if o.type == "MESH"])

    os.makedirs(OUT_DIR, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)

    bpy.ops.object.select_all(action="DESELECT")
    keep = [body, main_rotor, aux_left, aux_right] + dampers + markers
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
