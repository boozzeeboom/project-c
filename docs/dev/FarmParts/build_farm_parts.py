# -*- coding: utf-8 -*-
"""
Farm_parts kit builder (T-FARMPARTS01).

Blender -> FBX по канону проекта:
  axis_forward='-Z', axis_up='Y', FBX_SCALE_NONE, global_scale=1.0,
  apply_unit_scale=False, object_types={'MESH','EMPTY'}.

Blender: +Z вверх, фасад = -Y (в Unity это +Z).
Origin каждого ассета = низ по центру (палуба/земля).
"""

import bpy
import bmesh
import math
import os
from mathutils import Vector, Matrix

PI = math.pi
TAU = PI * 2.0

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.join(SCRIPT_DIR, "farmparts_fbx")
os.makedirs(OUT_DIR, exist_ok=True)

# ---------------------------------------------------------------- materials

MATERIAL_DEFS = {
    "M_PC_Steel_v2":          ((0.42, 0.45, 0.48), 0.85, 0.42, 0.0),
    "M_PC_Steel_v2_Dark":     ((0.16, 0.17, 0.19), 0.85, 0.46, 0.0),
    "M_PC_Steel_v2_Safety":   ((0.85, 0.56, 0.06), 0.30, 0.52, 0.0),
    "M_PC_IronRust":          ((0.36, 0.15, 0.06), 0.45, 0.78, 0.0),
    "M_PC_Plate":             ((0.33, 0.34, 0.35), 0.90, 0.34, 0.0),
    "M_PC_Wood_Dark":         ((0.16, 0.10, 0.06), 0.00, 0.70, 0.0),
    "M_PC_Wood_Ochre":        ((0.55, 0.38, 0.16), 0.00, 0.65, 0.0),
    "M_PC_Lantern":           ((1.00, 0.82, 0.50), 0.00, 0.35, 4.0),
    "M_PC_Lantern_Green":     ((0.25, 1.00, 0.55), 0.00, 0.35, 5.0),
    "M_PC_Glass_Green":       ((0.18, 0.34, 0.30), 0.20, 0.14, 0.0),
    "M_PC_Plastic_Rubber":    ((0.045, 0.045, 0.05), 0.00, 0.86, 0.0),
    "M_PC_Concrete":          ((0.60, 0.58, 0.54), 0.00, 0.86, 0.0),
    "M_FRMPT_Steel_Teal":     ((0.10, 0.30, 0.31), 0.65, 0.50, 0.0),
    "M_FRMPT_Steel_Ochre":    ((0.56, 0.38, 0.10), 0.65, 0.50, 0.0),
}

MATS = {}


def build_materials():
    for name, (color, metallic, rough, emission) in MATERIAL_DEFS.items():
        mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        mat.use_nodes = True
        nt = mat.node_tree
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is not None:
            bsdf.inputs["Base Color"].default_value = (*color, 1.0)
            bsdf.inputs["Metallic"].default_value = metallic
            bsdf.inputs["Roughness"].default_value = rough
            if emission > 0.0:
                if "Emission Color" in bsdf.inputs:
                    bsdf.inputs["Emission Color"].default_value = (*color, 1.0)
                if "Emission Strength" in bsdf.inputs:
                    bsdf.inputs["Emission Strength"].default_value = emission
        mat.diffuse_color = (*color, 1.0)
        MATS[name] = mat


def short_mat(name):
    s = name.replace("M_FRMPT_", "").replace("M_PC_", "")
    return "".join(ch if ch.isalnum() else "_" for ch in s).strip("_")


# ---------------------------------------------------------------- mesh kit

class MeshGroup:
    def __init__(self):
        self.verts = []
        self.faces = []

    def add_box(self, center, size, rot=None):
        c = Vector(center)
        sx, sy, sz = size
        signs = [
            (-1, -1, -1), (1, -1, -1), (1, 1, -1), (-1, 1, -1),
            (-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1),
        ]
        base = len(self.verts)
        for s in signs:
            local = Vector((s[0] * sx * 0.5, s[1] * sy * 0.5, s[2] * sz * 0.5))
            p = c + (rot @ local if rot is not None else local)
            self.verts.append((p.x, p.y, p.z))
        for f in [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4),
                  (2, 3, 7, 6), (3, 0, 4, 7), (1, 2, 6, 5)]:
            self.faces.append(tuple(base + i for i in f))

    def add_tube(self, p1, p2, radius, sides=6):
        a = Vector(p1)
        b = Vector(p2)
        d = b - a
        length = d.length
        if length < 1e-6:
            return
        z = d / length
        up = Vector((0, 0, 1)) if abs(z.z) < 0.92 else Vector((0, 1, 0))
        x = up.cross(z).normalized()
        y = z.cross(x)
        base = len(self.verts)
        for p in (a, b):
            for i in range(sides):
                ang = TAU * i / sides
                q = p + x * (radius * math.cos(ang)) + y * (radius * math.sin(ang))
                self.verts.append((q.x, q.y, q.z))
        for i in range(sides):
            j = (i + 1) % sides
            self.faces.append((base + i, base + j, base + sides + j, base + sides + i))
        self.faces.append(tuple(base + i for i in range(sides - 1, -1, -1)))
        self.faces.append(tuple(base + sides + i for i in range(sides)))

    def add_disk(self, center, radius, z0, z1, segments=32):
        cx, cy = center[0], center[1]
        base = len(self.verts)
        self.verts.append((cx, cy, z0))
        self.verts.append((cx, cy, z1))
        for i in range(segments):
            a = TAU * i / segments
            x = cx + radius * math.cos(a)
            y = cy + radius * math.sin(a)
            self.verts.append((x, y, z0))
            self.verts.append((x, y, z1))
        for i in range(segments):
            j = (i + 1) % segments
            b0 = base + 2 + i * 2
            b1 = base + 2 + j * 2
            self.faces.append((base, b1, b0))              # bottom
            self.faces.append((base + 1, b0 + 1, b1 + 1))  # top
            self.faces.append((b0, b1, b1 + 1, b0 + 1))    # rim

    def add_ring(self, center, r_inner, r_outer, z0, z1, segments=32):
        cx, cy = center[0], center[1]
        base = len(self.verts)
        for i in range(segments):
            a = TAU * i / segments
            c, s = math.cos(a), math.sin(a)
            self.verts.append((cx + r_inner * c, cy + r_inner * s, z0))
            self.verts.append((cx + r_outer * c, cy + r_outer * s, z0))
            self.verts.append((cx + r_inner * c, cy + r_inner * s, z1))
            self.verts.append((cx + r_outer * c, cy + r_outer * s, z1))
        for i in range(segments):
            j = (i + 1) % segments
            a0 = base + i * 4
            a1 = base + j * 4
            self.faces.append((a0 + 1, a1 + 1, a1 + 3, a0 + 3))  # top
            self.faces.append((a0, a0 + 2, a1 + 2, a1))          # bottom
            self.faces.append((a0 + 2, a0 + 3, a1 + 3, a1 + 2))  # inner
            self.faces.append((a0, a1, a1 + 1, a0 + 1))          # outer

    def add_prism(self, points, z0, z1):
        n = len(points)
        base = len(self.verts)
        for z in (z0, z1):
            for x, y in points:
                self.verts.append((x, y, z))
        for i in range(1, n - 1):
            self.faces.append((base, base + i + 1, base + i))
            self.faces.append((base + n, base + n + i, base + n + i + 1))
        for i in range(n):
            j = (i + 1) % n
            self.faces.append((base + i, base + j, base + n + j, base + n + i))


class Kit:
    def __init__(self, collection):
        self.coll = collection
        self.groups = {}

    def group(self, mat_name):
        if mat_name not in self.groups:
            self.groups[mat_name] = MeshGroup()
        return self.groups[mat_name]

    # ---- primitives
    def box(self, center, size, mat, rot=None):
        self.group(mat).add_box(center, size, rot)

    def tube(self, p1, p2, radius, mat, sides=6):
        self.group(mat).add_tube(p1, p2, radius, sides)

    def disk(self, center, radius, z0, z1, mat, segments=32):
        self.group(mat).add_disk(center, radius, z0, z1, segments)

    def ring(self, center, r_inner, r_outer, z0, z1, mat, segments=32):
        self.group(mat).add_ring(center, r_inner, r_outer, z0, z1, segments)

    def prism(self, points, z0, z1, mat):
        self.group(mat).add_prism(points, z0, z1)

    def beam(self, p1, p2, width, height, mat, up=None):
        a = Vector(p1)
        b = Vector(p2)
        d = b - a
        length = d.length
        if length < 1e-6:
            return
        z = d / length
        if up is None:
            upv = Vector((0, 0, 1)) if abs(z.z) < 0.95 else Vector((0, 1, 0))
        else:
            upv = Vector(up)
        x = upv.cross(z)
        if x.length < 1e-5:
            upv = Vector((1, 0, 0)) if abs(z.x) < 0.9 else Vector((0, 1, 0))
            x = upv.cross(z)
        x.normalize()
        y = z.cross(x)
        rot = Matrix((x, y, z)).transposed()
        self.box((a + b) * 0.5, (width, height, length), mat, rot)

    def panel(self, p1, p2, bottom, height, thickness, mat, tilt_deg=0.0, outward=None):
        a = Vector((p1[0], p1[1], bottom))
        b = Vector((p2[0], p2[1], bottom))
        d = b - a
        length = d.length
        if length < 1e-6:
            return
        x = d / length
        if outward is None:
            outward = Vector((x.y, -x.x, 0.0))
        y = Vector((outward[0], outward[1], 0.0)).normalized()
        z = Vector((0, 0, 1))
        basis = Matrix((x, y, z)).transposed()
        tilt = Matrix.Rotation(math.radians(tilt_deg), 3, "X")
        rot = basis @ tilt
        center = (a + b) * 0.5 + Vector((0, 0, height * 0.5))
        self.box(center, (length, thickness, height), mat, rot)

    def cylinder(self, center, radius, height, mat, axis="Z", sides=10):
        c = Vector(center)
        if axis == "Z":
            p1 = c - Vector((0, 0, height * 0.5))
            p2 = c + Vector((0, 0, height * 0.5))
        elif axis == "X":
            p1 = c - Vector((height * 0.5, 0, 0))
            p2 = c + Vector((height * 0.5, 0, 0))
        else:
            p1 = c - Vector((0, height * 0.5, 0))
            p2 = c + Vector((0, height * 0.5, 0))
        self.tube(p1, p2, radius, mat, sides)

    def railing(self, points, height, mat, post_mat=None, spacing=1.6, base_z=0.0):
        post_mat = post_mat or mat
        for p in points:
            self.tube((p[0], p[1], base_z), (p[0], p[1], base_z + height), 0.045, post_mat, 6)
            self.box((p[0], p[1], base_z + 0.02), (0.22, 0.22, 0.04), post_mat)
        for i in range(len(points) - 1):
            a = Vector((points[i][0], points[i][1], 0.0))
            b = Vector((points[i + 1][0], points[i + 1][1], 0.0))
            d = b - a
            length = d.length
            if length < 1e-6:
                continue
            z0 = base_z
            for h in (height, height * 0.52):
                self.beam((a.x, a.y, z0 + h), (b.x, b.y, z0 + h), 0.055, 0.055, mat)
            # kick plate
            self.beam((a.x, a.y, z0 + 0.10), (b.x, b.y, z0 + 0.10), 0.018, 0.16, mat)

    def truss(self, p1, p2, offset, segments, chord_w, chord_h, diag_r, mat):
        a = Vector(p1)
        b = Vector(p2)
        off = Vector(offset)
        self.beam(a, b, chord_w, chord_h, mat)
        self.beam(a + off, b + off, chord_w, chord_h, mat)
        for i in range(segments):
            t0 = i / segments
            t1 = (i + 1) / segments
            q0 = a.lerp(b, t0)
            q1 = a.lerp(b, t1)
            if i % 2 == 0:
                self.tube(q0 + off, q1, diag_r, mat, 5)
            else:
                self.tube(q0, q1 + off, diag_r, mat, 5)
            self.tube(q0, q0 + off, diag_r * 0.8, mat, 5)
        self.tube(b, b + off, diag_r * 0.8, mat, 5)

    # ---- finalize
    def finish(self, prefix, location=(0, 0, 0), smooth=False):
        objs = []
        loc = Vector(location)
        for mat_name, group in self.groups.items():
            if not group.faces:
                continue
            name = prefix + "_" + short_mat(mat_name) if prefix else short_mat(mat_name)
            mesh = bpy.data.meshes.new(name + "_mesh")
            mesh.from_pydata(group.verts, [], group.faces)
            mesh.validate()
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            bm.to_mesh(mesh)
            bm.free()
            if smooth:
                for poly in mesh.polygons:
                    poly.use_smooth = True
            mesh.materials.append(MATS[mat_name])
            obj = bpy.data.objects.new(name, mesh)
            self.coll.objects.link(obj)
            obj.location = loc
            objs.append(obj)
        return objs


# ---------------------------------------------------------------- scene helpers

def reset_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for coll in list(bpy.data.collections):
        if coll.name != "Collection":
            bpy.data.collections.remove(coll)
    for block in list(bpy.data.meshes):
        if block.users == 0:
            bpy.data.meshes.remove(block)
    for block in list(bpy.data.materials):
        if block.users == 0:
            bpy.data.materials.remove(block)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    sc.unit_settings.scale_length = 1.0
    sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.render.resolution_x = 1600
    sc.render.resolution_y = 900


def new_collection(name):
    coll = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(coll)
    return coll


def export_fbx(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    path = os.path.join(OUT_DIR, name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path,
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
    print("EXPORTED", name, os.path.getsize(path))
    return path


def translate(objs, delta):
    d = Vector(delta)
    for o in objs:
        o.location = o.location + d


# ---------------------------------------------------------------- 1F container house

def build_house_1f():
    coll = new_collection("PM_FRM_PT_HOUSE_CNT_1F")
    k = Kit(coll)
    teal = "M_FRMPT_Steel_Teal"
    dark = "M_PC_Steel_v2_Dark"
    steel = "M_PC_Steel_v2"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    wood = "M_PC_Wood_Ochre"
    wood_d = "M_PC_Wood_Dark"
    glass = "M_PC_Glass_Green"
    lamp = "M_PC_Lantern"

    x0, x1 = -4.5, 4.5
    y0, y1 = -1.5, 1.5
    z0, z1 = 0.25, 3.25

    # skids + concrete feet
    for sx in (-3.4, 0.0, 3.4):
        for sy in (-1.1, 1.1):
            k.box((sx, sy, 0.09), (0.9, 0.7, 0.18), "M_PC_Concrete")
    for sy in (-1.15, 1.15):
        k.box((0, sy, 0.17), (8.8, 0.22, 0.16), dark)
        k.box((0, sy, 0.17), (1.0, 0.28, 0.16), rust)

    # main shell
    k.box((0, 0, 0.18), (9.0, 3.0, 0.14), plate)
    k.box((0, 0, 3.31), (9.24, 3.24, 0.12), steel)
    k.box((0, 0, 3.38), (9.1, 3.1, 0.04), dark)

    # roof corrugation + vents
    for i in range(11):
        x = -4.3 + i * 0.86
        k.box((x, 0, 3.42), (0.08, 3.02, 0.10), dark)
    for x in (-2.9, 2.6):
        k.box((x, 0.55, 3.52), (0.7, 0.7, 0.22), rust)
        k.box((x, 0.55, 3.67), (0.9, 0.9, 0.06), dark)
        k.cylinder((x, 0.55, 3.72), 0.18, 0.1, dark, "Z", 10)
    k.tube((3.9, -1.0, 3.2), (3.9, -1.0, 4.2), 0.07, rust, 8)
    k.box((3.9, -1.0, 4.22), (0.24, 0.24, 0.12), dark)

    # walls with openings
    def wall_y(y, segs, mat=teal):
        for xa, xb, za, zb in segs:
            k.box(((xa + xb) * 0.5, y, (za + zb) * 0.5),
                  (abs(xb - xa), 0.10, abs(zb - za)), mat)

    def wall_x(x, ya, yb, za, zb, mat=teal):
        k.box((x, (ya + yb) * 0.5, (za + zb) * 0.5),
              (0.10, abs(yb - ya), abs(zb - za)), mat)

    door_x0, door_x1 = -3.05, -2.00
    door_h = 2.15
    win_x0, win_x1 = 1.05, 2.85
    win_z0, win_z1 = 1.55, 2.55
    # front (-Y)
    wall_y(y0, [
        (x0, door_x0, z0, z1),
        (door_x1, win_x0, z0, z1),
        (door_x0, door_x1, z0 + door_h, z1),
        (win_x0, win_x1, z0, win_z0),
        (win_x0, win_x1, win_z1, z1),
        (win_x1, x1, z0, z1),
    ])
    # back (+Y) with a porthole band
    wall_y(y1, [
        (x0, -1.3, z0, z1),
        (-1.3, 1.3, z0, 1.65),
        (-1.3, 1.3, 2.55, z1),
        (1.3, x1, z0, z1),
    ])
    # ends
    wall_x(x0, y0, y1, z0, z1)
    wall_x(x1, y0, y1, z0, z1)

    # container corrugation ribs (outside)
    for y, sign in ((y0 - 0.055, -1), (y1 + 0.055, 1)):
        x = x0 + 0.22
        while x < x1 - 0.1:
            blocked = (sign < 0 and ((door_x0 - 0.08 <= x <= door_x1 + 0.08) or
                                     (win_x0 - 0.08 <= x <= win_x1 + 0.08)))
            if not blocked:
                k.box((x, y, (z0 + z1) * 0.5), (0.075, 0.07, z1 - z0 - 0.12), dark)
            x += 0.38
    for x in (x0 - 0.055, x1 + 0.055):
        y = y0 + 0.35
        while y < y1 - 0.2:
            k.box((x, y, (z0 + z1) * 0.5), (0.07, 0.075, z1 - z0 - 0.12), dark)
            y += 0.4

    # corner castings + frame rails
    for cx in (x0, x1):
        for cy in (y0, y1):
            for cz in (z0 + 0.12, z1 - 0.12):
                k.box((cx, cy, cz), (0.28, 0.28, 0.26), dark)
    for z in (z0 + 0.06, z1 - 0.06):
        k.box((0, y0, z), (9.0, 0.14, 0.14), dark)
        k.box((0, y1, z), (9.0, 0.14, 0.14), dark)
        k.box((x0, 0, z), (0.14, 3.0, 0.14), dark)
        k.box((x1, 0, z), (0.14, 3.0, 0.14), dark)

    # window frames + glass
    k.box(((win_x0 + win_x1) * 0.5, y0 - 0.01, (win_z0 + win_z1) * 0.5),
          (win_x1 - win_x0 + 0.16, 0.07, win_z1 - win_z0 + 0.16), dark)
    k.box(((win_x0 + win_x1) * 0.5, y0 - 0.05, (win_z0 + win_z1) * 0.5),
          (win_x1 - win_x0, 0.03, win_z1 - win_z0), glass)
    for sx in (-1, 1):
        k.box(((win_x0 + win_x1) * 0.5 + sx * 0.55, y0 - 0.07, (win_z0 + win_z1) * 0.5),
              (0.05, 0.04, win_z1 - win_z0), dark)

    k.box((0, y1 + 0.01, 2.1), (2.7, 0.07, 1.05), dark)
    k.box((0, y1 + 0.05, 2.1), (2.55, 0.03, 0.9), glass)

    # door frame + step + lamp + grab rails
    k.box(((door_x0 + door_x1) * 0.5, y0 - 0.035, z0 + door_h + 0.08),
          (door_x1 - door_x0 + 0.18, 0.12, 0.16), dark)
    for sx in (door_x0, door_x1):
        k.box((sx, y0 - 0.035, z0 + door_h * 0.5), (0.12, 0.12, door_h), dark)
    k.box(((door_x0 + door_x1) * 0.5, y0 - 0.34, 0.10), (1.5, 0.72, 0.20), rust)
    k.box(((door_x0 + door_x1) * 0.5, y0 - 0.70, 0.02), (1.5, 0.12, 0.06), plate)
    # awning over the door
    dcx = (door_x0 + door_x1) * 0.5
    k.beam((dcx, y0 - 0.04, 2.62), (dcx, y0 - 0.74, 2.48), 1.65, 0.05, dark, up=(0, 0, 1))
    for sx in (-0.72, 0.72):
        k.tube((dcx + sx, y0 - 0.70, 2.48), (dcx + sx, y0 - 0.02, 2.86), 0.022, steel, 4)
    k.box((-2.55, y0 - 0.08, 2.72), (0.34, 0.12, 0.16), dark)
    k.box((-2.55, y0 - 0.12, 2.60), (0.22, 0.09, 0.06), lamp)
    for sx in (-3.35, -1.70):
        k.tube((sx, y0 - 0.10, 0.9), (sx, y0 - 0.10, 2.0), 0.035, steel, 6)
        k.box((sx, y0 - 0.16, 1.0), (0.05, 0.12, 0.05), steel)
        k.box((sx, y0 - 0.16, 1.8), (0.05, 0.12, 0.05), steel)

    # pipework on the right end + ladder
    k.tube((4.62, 0.6, 0.35), (4.62, 0.6, 3.25), 0.075, rust, 8)
    k.tube((4.62, 0.6, 3.25), (4.62, -0.6, 3.25), 0.075, rust, 8)
    k.tube((4.62, -0.6, 3.25), (4.62, -0.6, 2.4), 0.075, rust, 8)
    for z in (1.0, 2.2):
        k.box((4.55, 0.6, z), (0.16, 0.12, 0.08), dark)
    for sy in (-0.35, 0.35):
        k.tube((4.62, sy, 0.3), (4.62, sy, 3.9), 0.035, steel, 6)
    for i in range(11):
        z = 0.45 + i * 0.32
        k.tube((4.62, -0.35, z), (4.62, 0.35, z), 0.028, steel, 5)

    # interior floor, lining, furniture, light
    k.box((0, 0, z0 + 0.045), (8.66, 2.66, 0.06), wood)
    k.box((0, y1 - 0.075, 1.75), (8.4, 0.05, 2.55), wood_d)
    k.box((x0 + 0.08, 0, 1.75), (0.05, 2.5, 2.55), wood_d)
    k.box((-3.2, 1.05, 0.82), (2.0, 0.62, 0.10), wood)
    for sx in (-3.95, -2.45):
        k.box((sx, 1.05, 0.52), (0.08, 0.5, 0.5), dark)
    k.box((-3.2, 1.12, 1.08), (1.9, 0.08, 0.42), wood_d)
    k.box((2.6, 0.65, 0.78), (1.5, 0.7, 0.08), wood)
    for sx in (2.0, 3.2):
        k.box((sx, 0.65, 0.5), (0.07, 0.6, 0.5), dark)
    k.box((0, 0, 3.16), (1.4, 0.16, 0.05), lamp)
    k.box((0, 0, 3.19), (1.5, 0.24, 0.04), dark)
    k.box((3.7, -0.05, 1.0), (0.6, 0.5, 0.7), steel)
    k.box((3.7, -0.05, 1.36), (0.66, 0.56, 0.04), dark)

    body = k.finish("Body")

    # hinged door, origin on the left jamb
    hinge = Vector((door_x0, y0 - 0.09, z0 + 0.02))
    dk = Kit(coll)
    w, h, t = door_x1 - door_x0 - 0.03, door_h - 0.06, 0.075
    dk.box((w * 0.5, 0, h * 0.5), (w, t, h), teal)
    dk.box((w * 0.5, -t * 0.55, h * 0.5), (w - 0.12, 0.02, h - 0.12), dark)
    dk.box((0.07, 0, h * 0.5), (0.08, t + 0.04, h), dark)
    dk.box((w - 0.07, 0, h * 0.5), (0.08, t + 0.04, h), dark)
    dk.box((w * 0.5, 0, h - 0.08), (w, t + 0.04, 0.08), dark)
    dk.box((w * 0.5, 0, 0.10), (w, t + 0.04, 0.08), dark)
    dk.tube((0.12, -t * 0.7, 0.18), (w - 0.12, -t * 0.7, h - 0.20), 0.028, rust, 5)
    dk.box((w - 0.18, -t * 0.8, h * 0.48), (0.06, 0.07, 0.30), steel)
    dk.box((w - 0.18, -t * 1.05, h * 0.48), (0.04, 0.05, 0.18), dark)
    dk.box((w * 0.5, -t * 0.62, h * 0.62), (0.42, 0.02, 0.34), glass)
    door_objs = dk.finish("DoorLeaf", location=hinge)

    objs = body + door_objs
    export_fbx("PM_FRM_PT_HOUSE_CNT_1F", objs)
    return objs


# ---------------------------------------------------------------- 2F container house

def build_house_2f():
    coll = new_collection("PM_FRM_PT_HOUSE_CNT_2F")
    k = Kit(coll)
    teal = "M_FRMPT_Steel_Teal"
    ochre = "M_FRMPT_Steel_Ochre"
    dark = "M_PC_Steel_v2_Dark"
    steel = "M_PC_Steel_v2"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    wood = "M_PC_Wood_Ochre"
    wood_d = "M_PC_Wood_Dark"
    glass = "M_PC_Glass_Green"
    lamp = "M_PC_Lantern"
    safety = "M_PC_Steel_v2_Safety"

    x0, x1 = -4.5, 4.5
    y0, y1 = -1.5, 1.5
    lz0, lz1 = 0.25, 3.25
    uz0, uz1 = 3.45, 6.45
    ux0, ux1 = x0 + 0.8, x1 + 0.8

    # feet and skids
    for sx in (-3.4, 0.0, 3.4):
        for sy in (-1.1, 1.1):
            k.box((sx, sy, 0.09), (0.9, 0.7, 0.18), "M_PC_Concrete")
    for sy in (-1.15, 1.15):
        k.box((0, sy, 0.17), (8.8, 0.22, 0.16), dark)

    def container(ax0, ax1, az0, az1, paint, door_x, door_w):
        # floor, roof
        k.box(((ax0 + ax1) * 0.5, 0, az0 - 0.05), (ax1 - ax0, 3.0, 0.12), plate)
        k.box(((ax0 + ax1) * 0.5, 0, az1 + 0.06), (ax1 - ax0 + 0.2, 3.2, 0.12), steel)
        k.box(((ax0 + ax1) * 0.5, 0, az1 + 0.13), (ax1 - ax0 + 0.08, 3.08, 0.04), dark)
        # walls
        def wall_y(y, segs):
            for xa, xb, za, zb in segs:
                k.box(((xa + xb) * 0.5, y, (za + zb) * 0.5),
                      (abs(xb - xa), 0.10, abs(zb - za)), paint)
        dx0, dx1 = door_x - door_w * 0.5, door_x + door_w * 0.5
        dh = 2.10
        wall_y(y0, [
            (ax0, dx0, az0, az1),
            (dx1, ax1, az0, az1),
            (dx0, dx1, az0 + dh, az1),
        ])
        wall_y(y1, [(ax0, ax1, az0, az1)])
        for xx in (ax0, ax1):
            k.box((xx, 0, (az0 + az1) * 0.5), (0.10, 3.0, az1 - az0), paint)
        # ribs
        for yy, sign in ((y0 - 0.055, -1), (y1 + 0.055, 1)):
            x = ax0 + 0.2
            while x < ax1 - 0.1:
                blocked = sign < 0 and dx0 - 0.08 <= x <= dx1 + 0.08
                if not blocked:
                    k.box((x, yy, (az0 + az1) * 0.5), (0.075, 0.07, az1 - az0 - 0.12), dark)
                x += 0.38
        for xx in (ax0 - 0.055, ax1 + 0.055):
            y = y0 + 0.35
            while y < y1 - 0.2:
                k.box((xx, y, (az0 + az1) * 0.5), (0.07, 0.075, az1 - az0 - 0.12), dark)
                y += 0.4
        for cx in (ax0, ax1):
            for cy in (y0, y1):
                for cz in (az0 + 0.12, az1 - 0.12):
                    k.box((cx, cy, cz), (0.28, 0.28, 0.26), dark)
        # door frame
        k.box((door_x, y0 - 0.035, az0 + dh + 0.08), (door_w + 0.18, 0.12, 0.16), dark)
        for sx in (dx0, dx1):
            k.box((sx, y0 - 0.035, az0 + dh * 0.5), (0.12, 0.12, dh), dark)
        # windows
        for wx in (ax0 + 1.5, ax1 - 1.5):
            k.box((wx, y0 - 0.03, az0 + 1.75), (1.1, 0.08, 0.85), dark)
            k.box((wx, y0 - 0.07, az0 + 1.75), (0.96, 0.03, 0.7), glass)
        k.box((door_x, y0 - 0.09, az0 + 2.62), (0.34, 0.12, 0.15), dark)
        k.box((door_x, y0 - 0.13, az0 + 2.50), (0.22, 0.08, 0.06), lamp)

    # two stacked containers
    container(x0, x1, lz0, lz1, teal, -2.5, 1.05)
    container(ux0, ux1, uz0, uz1, ochre, 1.4, 1.05)
    for dcx, dz, paint in ((-2.5, lz0, teal), (1.4, uz0, ochre)):
        k.beam((dcx, y0 - 0.04, dz + 2.37), (dcx, y0 - 0.72, dz + 2.23),
               1.65, 0.05, dark, up=(0, 0, 1))
        for sx in (-0.72, 0.72):
            k.tube((dcx + sx, y0 - 0.69, dz + 2.23), (dcx + sx, y0 - 0.02, dz + 2.60),
                   0.022, steel, 4)

    # steel inter-deck frame + diagonal brackets for the overhang
    k.box((0.4, 0, lz1 + 0.10), (9.8, 3.15, 0.10), dark)
    for bx in (ux0 + 0.25, ux1 - 0.25):
        k.beam((bx, y0 + 0.15, lz1 - 0.05), (bx, y0 - 0.95, uz0 - 0.05), 0.10, 0.10, rust, up=(0, 0, 1))
        k.beam((bx, y1 - 0.15, lz1 - 0.05), (bx, y1 + 0.95, uz0 - 0.05), 0.10, 0.10, rust, up=(0, 0, 1))
    for bx in (ux0 + 0.1, ux1 - 0.1):
        k.tube((bx, 0, lz1), (bx, 0, uz0 - 0.02), 0.09, rust, 6)

    # interior floors / ceilings
    k.box((0, 0, lz0 + 0.03), (8.6, 2.65, 0.06), wood)
    k.box(((ux0 + ux1) * 0.5, 0, uz0 + 0.03), (8.6, 2.65, 0.06), wood_d)
    k.box(((ux0 + ux1) * 0.5, 0, uz1 - 0.09), (8.5, 2.6, 0.06), dark)
    k.box((0, 0, lz1 - 0.09), (8.5, 2.6, 0.05), dark)
    k.box((0, 0, lz0 + 0.10), (1.2, 0.15, 0.05), lamp)
    k.box(((ux0 + ux1) * 0.5, 0, uz0 + 0.10), (1.2, 0.15, 0.05), lamp)
    k.box((-2.6, 1.05, lz0 + 0.55), (1.8, 0.55, 0.08), wood)
    k.box((-3.35, 1.05, lz0 + 0.30), (0.08, 0.45, 0.5), dark)
    k.box((-1.85, 1.05, lz0 + 0.30), (0.08, 0.45, 0.5), dark)
    k.box((1.0, 0.9, uz0 + 0.52), (1.5, 0.6, 0.08), wood_d)
    for sx in (0.4, 1.6):
        k.box((sx, 0.9, uz0 + 0.27), (0.07, 0.5, 0.5), dark)

    # external staircase, front, runs x 5.9 -> 2.2, width 1.15
    st_x0, st_x1 = 2.2, 5.9
    st_y0, st_y1 = -2.65, -1.5
    steps = 12
    rise = (uz0 - lz0) / steps
    run = (st_x1 - st_x0) / steps
    for i in range(steps):
        sx = st_x0 + run * (i + 0.5)
        sz = lz0 + rise * (i + 0.5)
        k.box((sx, (st_y0 + st_y1) * 0.5, sz), (run + 0.06, st_y1 - st_y0, 0.055), plate)
        k.box((sx, st_y0 + 0.08, sz + 0.12), (run + 0.02, 0.04, 0.20), safety)
    for yy in (st_y0 + 0.06, st_y1 - 0.06):
        k.beam((st_x0, yy, lz0), (st_x1, yy, uz0), 0.11, 0.22, rust, up=(0, 0, 1))
    # landing
    k.box((1.35, (st_y0 + st_y1) * 0.5, uz0), (1.75, st_y1 - st_y0, 0.08), plate)
    k.box((0.5, (st_y0 + st_y1) * 0.5, uz0 - 0.40), (0.12, st_y1 - st_y0, 0.8), rust)
    k.box((2.2, (st_y0 + st_y1) * 0.5, uz0 - 0.40), (0.12, st_y1 - st_y0, 0.8), rust)
    # stair railings
    for yy in (st_y0 + 0.04, st_y1 - 0.04):
        for i in range(0, steps + 1, 2):
            t = i / steps
            px = st_x0 + (st_x1 - st_x0) * t
            pz = lz0 + (uz0 - lz0) * t
            k.tube((px, yy, pz), (px, yy, pz + 1.05), 0.04, safety, 6)
        k.beam((st_x0, yy, lz0 + 1.05), (st_x1, yy, uz0 + 1.05), 0.05, 0.05, safety, up=(0, 0, 1))
        k.beam((st_x0, yy, lz0 + 0.55), (st_x1, yy, uz0 + 0.55), 0.045, 0.045, steel, up=(0, 0, 1))
    # landing railing
    for yy in (st_y0 + 0.04, st_y1 - 0.04):
        k.tube((0.48, yy, uz0), (0.48, yy, uz0 + 1.05), 0.04, safety, 6)
        k.tube((2.2, yy, uz0), (2.2, yy, uz0 + 1.05), 0.04, safety, 6)
    for zz in (uz0 + 1.05, uz0 + 0.55):
        k.beam((0.48, st_y0 + 0.04, zz), (0.48, st_y1 - 0.04, zz), 0.05, 0.05, safety)
    k.beam((0.48, st_y0 + 0.04, uz0 + 1.05), (2.2, st_y0 + 0.04, uz0 + 1.05), 0.05, 0.05, safety)
    k.beam((0.48, st_y1 - 0.04, uz0 + 1.05), (2.2, st_y1 - 0.04, uz0 + 1.05), 0.05, 0.05, safety)

    # lower step and pipe on end
    k.box((-2.5, y0 - 0.36, 0.10), (1.5, 0.72, 0.20), rust)
    k.tube((x1 + 0.12, 0.8, 0.3), (x1 + 0.12, 0.8, 3.25), 0.07, rust, 8)
    k.tube((x1 + 0.12, 0.8, 3.25), (x1 + 0.12, 1.35, 3.25), 0.07, rust, 8)

    body = k.finish("Body")

    def hinged(xdoor, zfloor, paint, prefix):
        hinge = Vector((xdoor - 0.51, y0 - 0.09, zfloor + 0.02))
        dk = Kit(coll)
        w, h, t = 1.02, 2.06, 0.075
        dk.box((w * 0.5, 0, h * 0.5), (w, t, h), paint)
        dk.box((w * 0.5, -t * 0.55, h * 0.5), (w - 0.12, 0.02, h - 0.12), dark)
        dk.box((0.07, 0, h * 0.5), (0.08, t + 0.04, h), dark)
        dk.box((w - 0.07, 0, h * 0.5), (0.08, t + 0.04, h), dark)
        dk.box((w * 0.5, 0, h - 0.08), (w, t + 0.04, 0.08), dark)
        dk.box((w * 0.5, 0, 0.10), (w, t + 0.04, 0.08), dark)
        dk.tube((0.12, -t * 0.7, 0.18), (w - 0.12, -t * 0.7, h - 0.20), 0.026, rust, 5)
        dk.box((w - 0.18, -t * 0.8, h * 0.48), (0.06, 0.07, 0.28), steel)
        dk.box((w * 0.5, -t * 0.62, h * 0.62), (0.40, 0.02, 0.32), glass)
        return dk.finish(prefix, location=hinge)

    lower_door = hinged(-2.5, lz0, teal, "DoorLower")
    upper_door = hinged(1.4, uz0, ochre, "DoorUpper")

    objs = body + lower_door + upper_door
    export_fbx("PM_FRM_PT_HOUSE_CNT_2F", objs)
    return objs


# ---------------------------------------------------------------- platform

def build_platform():
    coll = new_collection("PM_FRM_PT_PLATFORM")
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    safety = "M_PC_Steel_v2_Safety"
    teal = "M_FRMPT_Steel_Teal"
    ochre = "M_FRMPT_Steel_Ochre"
    lamp = "M_PC_Lantern"
    R = 9.0
    seg = 48

    # deck disk (top at z=0)
    k.disk((0, 0), R, -0.32, 0.0, plate, seg)
    # edge ring / rubbing strake
    k.ring((0, 0), R - 0.30, R + 0.02, -0.40, 0.10, dark, seg)
    # radial beams under deck
    for i in range(16):
        a = TAU * i / 16
        p1 = Vector((math.cos(a) * 0.8, math.sin(a) * 0.8, -0.60))
        p2 = Vector((math.cos(a) * (R - 0.2), math.sin(a) * (R - 0.2), -0.60))
        k.beam(p1, p2, 0.24, 0.56, rust)
    # ring beams
    for rr in (3.2, 6.1, 8.55):
        k.ring((0, 0), rr - 0.12, rr + 0.12, -0.88, -0.32, dark, 40)
    # centre node
    k.cylinder((0, 0, -0.62), 1.2, 0.9, rust, "Z", 12)
    k.ring((0, 0), 1.15, 1.55, -0.95, -0.45, dark, 16)
    # 8 support pads
    for i in range(8):
        a = TAU * i / 8 + PI / 8
        x, y = math.cos(a) * 7.4, math.sin(a) * 7.4
        k.box((x, y, -0.44), (1.1, 1.1, 0.28), dark)
        k.box((x, y, -0.82), (0.8, 0.8, 0.4), rust)

    # windbreak fence: back arc 10..170 degrees, panels leaning outward
    fence_segments = 16
    a0, a1 = math.radians(10), math.radians(170)
    pts = []
    for i in range(fence_segments + 1):
        a = a0 + (a1 - a0) * i / fence_segments
        pts.append((math.cos(a) * (R - 0.12), math.sin(a) * (R - 0.12), a))
    for i in range(fence_segments):
        pa = pts[i]
        pb = pts[i + 1]
        mid = (pa[2] + pb[2]) * 0.5
        outward = Vector((math.cos(mid), math.sin(mid), 0))
        paint = teal if i % 3 else ochre
        k.panel(pa, pb, 0.0, 2.15, 0.055, paint, tilt_deg=14.0, outward=outward)
        # horizontal stiffeners on the outside
        for hz in (0.55, 1.35, 2.05):
            k.beam((pa[0], pa[1], hz), (pb[0], pb[1], hz), 0.05, 0.08, dark,
                   up=(0, 0, 1))
        # rib
        k.beam((pa[0], pa[1], 0.05), (pa[0], pa[1], 2.15), 0.09, 0.09, dark)
    for i, p in enumerate(pts):
        k.tube((p[0], p[1], 0.0), (p[0], p[1], 2.35), 0.075, rust, 6)
        k.box((p[0], p[1], 0.04), (0.26, 0.26, 0.06), dark)
        if i % 2 == 0:
            inner = (p[0] * 0.86, p[1] * 0.86, 0.0)
            k.tube((p[0], p[1], 1.95), (inner[0], inner[1], 0.02), 0.045, rust, 5)

    # leeward railings with two bridge gaps (215-235, 305-325 deg)
    def arc_points(deg0, deg1, step_deg=6.0):
        n = max(2, int(abs(deg1 - deg0) / step_deg) + 1)
        out = []
        for i in range(n):
            a = math.radians(deg0 + (deg1 - deg0) * i / (n - 1))
            out.append((math.cos(a) * (R - 0.20), math.sin(a) * (R - 0.20)))
        return out
    for ra, rb in ((170, 215), (235, 305), (325, 370)):
        k.railing(arc_points(ra, rb), 1.10, safety, dark)

    # lanterns on fence posts
    for deg in (30, 90, 150, 195, 270, 335):
        a = math.radians(deg)
        x, y = math.cos(a) * (R - 0.05), math.sin(a) * (R - 0.05)
        k.tube((x, y, 2.3), (x, y, 2.75), 0.05, dark, 6)
        k.box((x, y, 2.80), (0.24, 0.18, 0.16), dark)
        k.box((x, y, 2.78), (0.17, 0.12, 0.09), lamp)

    # deck hazard stripe at entrances
    for deg in (225, 315):
        a = math.radians(deg)
        x, y = math.cos(a) * (R - 0.55), math.sin(a) * (R - 0.55)
        for i in range(5):
            off = (i - 2) * 0.28
            k.box((x - math.sin(a) * off, y + math.cos(a) * off, 0.012),
                  (0.18, 0.62, 0.025), safety)

    # radial deck seams + four service hatches
    for i in range(8):
        a = TAU * i / 8 + PI / 8
        c = Vector((math.cos(a) * 5.6, math.sin(a) * 5.6, 0.006))
        k.box(c, (8.4, 0.035, 0.012), dark, Matrix.Rotation(a, 3, "Z"))
    for i in range(4):
        a = TAU * i / 4 + PI / 4
        c = Vector((math.cos(a) * 5.45, math.sin(a) * 5.45, 0.008))
        rot = Matrix.Rotation(a, 3, "Z")
        k.box(c, (2.1, 1.25, 0.020), plate, rot)
        k.box(c + Vector((0, 0, 0.012)), (2.26, 1.41, 0.014), safety, rot)
        k.box(c + Vector((0, 0, 0.020)), (1.7, 0.10, 0.012), dark, rot)

    # tie-down rings at the rim
    for i in range(12):
        a = TAU * i / 12 + 0.15
        x, y = math.cos(a) * (R - 0.45), math.sin(a) * (R - 0.45)
        k.box((x, y, 0.05), (0.30, 0.16, 0.10), dark)
        k.tube((x, y - 0.12, 0.16), (x, y + 0.12, 0.16), 0.035, steel, 6)

    objs = k.finish("Body")
    export_fbx("PM_FRM_PT_PLATFORM", objs)
    return objs


# ---------------------------------------------------------------- support tower

def build_support():
    coll = new_collection("PM_FRM_PT_PLATFORM_SUPPORT")
    k = Kit(coll)
    rust = "M_PC_IronRust"
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    plate = "M_PC_Plate"
    H = 12.0
    base = 2.35
    top = 1.55

    def lerp_half(h):
        return base + (top - base) * (h / H)

    # concrete feet
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box((sx * base, sy * base, 0.18), (1.2, 1.2, 0.36), "M_PC_Concrete")
            k.box((sx * base, sy * base, 0.40), (0.75, 0.75, 0.14), dark)

    # 4 legs with a slight taper
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for sx, sy in corners:
        k.tube((sx * base, sy * base, 0.45), (sx * top, sy * top, H - 0.2), 0.18, rust, 8)
        # welded rebar wrap
        for i in range(1, 8):
            t = i / 8.0
            z = 0.45 + (H - 0.65) * t
            hx = (base + (top - base) * t) * sx
            hy = (base + (top - base) * t) * sy
            k.box((hx, hy, z), (0.28, 0.28, 0.10), dark)

    # X bracing on each face, three tiers
    levels = [0.5, 4.1, 7.7, 11.4]
    for li in range(len(levels) - 1):
        z0 = levels[li]
        z1 = levels[li + 1]
        r0 = lerp_half(z0)
        r1 = lerp_half(z1)
        for fi in range(4):
            a = corners[fi]
            b = corners[(fi + 1) % 4]
            p0a = Vector((a[0] * r0, a[1] * r0, z0))
            p0b = Vector((b[0] * r0, b[1] * r0, z0))
            p1a = Vector((a[0] * r1, a[1] * r1, z1))
            p1b = Vector((b[0] * r1, b[1] * r1, z1))
            # horizontal ring beams
            k.beam(p0a, p0b, 0.16, 0.16, steel)
            k.beam(p1a, p1b, 0.16, 0.16, steel)
            # X braces
            k.tube(p0a, p1b, 0.075, rust, 5)
            k.tube(p0b, p1a, 0.075, rust, 5)
            # gusset plates
            k.box(((p0a + p0b) * 0.5)[:], (0.36, 0.36, 0.06), dark)

    # top cap and bearing plate
    k.box((0, 0, H - 0.18), (4.2, 4.2, 0.30), dark)
    k.box((0, 0, H + 0.02), (3.6, 3.6, 0.12), plate)
    k.ring((0, 0), 1.9, 3.2, H - 0.04, H + 0.10, steel, 20)
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box((sx * 1.55, sy * 1.55, H + 0.12), (0.34, 0.34, 0.10), steel)
            k.cylinder((sx * 1.55, sy * 1.55, H + 0.20), 0.10, 0.12, rust, "Z", 6)
    # cross head
    for i in range(4):
        a = TAU * i / 4 + PI / 4
        k.beam((0, 0, H - 0.35), (math.cos(a) * 2.7, math.sin(a) * 2.7, H - 0.35), 0.14, 0.20, rust)
    # ladder rungs on the -Y face
    for i in range(9):
        z = 0.8 + i * 1.25
        rr = lerp_half(z) + 0.22
        k.tube((-0.35, -rr, z), (0.35, -rr, z), 0.03, steel, 5)
    for sx in (-0.35, 0.35):
        k.tube((sx, -(base + 0.05), 0.5), (sx, -(top + 0.05), H - 0.4), 0.035, steel, 6)
    # base ring beam
    k.ring((0, 0), base - 0.22, base + 0.22, 0.40, 0.62, rust, 16)

    objs = k.finish("Body")
    export_fbx("PM_FRM_PT_PLATFORM_SUPPORT", objs)
    return objs


# ---------------------------------------------------------------- rectangular platforms

def build_rect_platform(L, W, name):
    coll = new_collection(name)
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    safety = "M_PC_Steel_v2_Safety"
    teal = "M_FRMPT_Steel_Teal"
    ochre = "M_FRMPT_Steel_Ochre"
    lamp = "M_PC_Lantern"

    hx, hy = L * 0.5, W * 0.5
    # deck
    k.box((0, 0, -0.175), (L, W, 0.35), plate)
    # perimeter band
    for sx in (-1, 1):
        k.beam((sx * (hx - 0.05), -hy + 0.2, -0.18), (sx * (hx - 0.05), hy - 0.2, -0.18),
               0.22, 0.34, dark, up=(0, 0, 1))
    for sy in (-1, 1):
        k.beam((-hx + 0.2, sy * (hy - 0.05), -0.18), (hx - 0.2, sy * (hy - 0.05), -0.18),
               0.22, 0.34, dark)
    # corner plates
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box((sx * (hx - 0.35), sy * (hy - 0.35), -0.17), (0.7, 0.7, 0.38), rust)
            k.box((sx * (hx - 0.35), sy * (hy - 0.35), 0.015), (0.62, 0.62, 0.03), dark)

    # underdeck frame
    xs = [-hx + 1.0]
    if L > 14:
        xs.append(0.0)
    xs.append(hx - 1.0)
    ys = [-hy + 1.0]
    if W > 10:
        ys.append(0.0)
    ys.append(hy - 1.0)
    for x in xs:
        k.beam((x, -hy + 0.4, -0.62), (x, hy - 0.4, -0.62), 0.24, 0.56, rust)
    for y in ys:
        k.beam((-hx + 0.4, y, -0.62), (hx - 0.4, y, -0.62), 0.24, 0.56, rust)
    # perimeter ring beam
    for sx in (-1, 1):
        k.beam((sx * (hx - 0.18), -hy + 0.18, -0.62), (sx * (hx - 0.18), hy - 0.18, -0.62),
               0.18, 0.45, dark, up=(0, 0, 1))
    for sy in (-1, 1):
        k.beam((-hx + 0.18, sy * (hy - 0.18), -0.62), (hx - 0.18, sy * (hy - 0.18), -0.62),
               0.18, 0.45, dark)

    # support pads (corners + midpoints)
    px = [-hx + 2.2, hx - 2.2]
    if L > 16:
        px.insert(1, 0.0)
    py = [-hy + 2.2, hy - 2.2]
    if W > 10:
        py.insert(1, 0.0)
    for x in px:
        for y in py:
            k.box((x, y, -0.44), (1.1, 1.1, 0.28), dark)
            k.box((x, y, -0.82), (0.8, 0.8, 0.40), rust)
    if L <= 16 and W <= 10:
        for y in (-hy + 2.2, hy - 2.2):
            k.box((0, y, -0.44), (1.1, 1.1, 0.28), dark)
            k.box((0, y, -0.82), (0.8, 0.8, 0.40), rust)

    # deck seams
    x = -hx + 3.0
    while x < hx - 0.5:
        k.box((x, 0, 0.006), (0.04, W - 0.4, 0.012), dark)
        x += 3.0
    y = -hy + 2.5
    while y < hy - 0.5:
        k.box((0, y, 0.006), (L - 0.4, 0.04, 0.012), dark)
        y += 3.0
    # service hatches
    for hx2, hy2 in ((L * 0.22, W * 0.18), (-L * 0.22, -W * 0.18)):
        k.box((hx2, hy2, 0.008), (2.1, 1.25, 0.02), plate)
        k.box((hx2, hy2, 0.018), (2.26, 1.41, 0.012), safety)
        k.box((hx2, hy2, 0.026), (1.7, 0.10, 0.010), dark)

    # windbreak fence: back + side returns
    fence_h = 2.15
    fence_seg = max(3, int(L / 1.6))
    back_y = hy - 0.14
    x0, x1 = -hx + 0.3, hx - 0.3
    back_pts = []
    for i in range(fence_seg + 1):
        back_pts.append((x0 + (x1 - x0) * i / fence_seg, back_y))
    for i in range(fence_seg):
        pa, pb = back_pts[i], back_pts[i + 1]
        paint = teal if i % 3 else ochre
        k.panel(pa, pb, 0.0, fence_h, 0.055, paint, tilt_deg=14.0, outward=(0, 1))
        for hz in (0.55, 1.35, 2.05):
            k.beam((pa[0], pa[1], hz), (pb[0], pb[1], hz), 0.05, 0.08, dark)
    for i, p in enumerate(back_pts):
        k.tube((p[0], p[1], 0.0), (p[0], p[1], 2.35), 0.075, rust, 6)
        k.box((p[0], p[1], 0.04), (0.26, 0.26, 0.06), dark)
        if i % 2 == 0:
            k.tube((p[0], p[1], 1.95), (p[0], p[1] - 1.0, 0.02), 0.045, rust, 5)
    # side returns
    for sx in (-1, 1):
        sx_edge = sx * (hx - 0.14)
        segs = max(2, int(2.2 / 1.1))
        side_pts = []
        for i in range(segs + 1):
            side_pts.append((sx_edge, hy - 0.3 - 2.2 * i / segs))
        for i in range(segs):
            pa, pb = side_pts[i], side_pts[i + 1]
            k.panel(pa, pb, 0.0, fence_h, 0.055, ochre if i % 2 else teal,
                    tilt_deg=14.0, outward=(sx, 0))
            for hz in (0.55, 1.35, 2.05):
                k.beam((pa[0], pa[1], hz), (pb[0], pb[1], hz), 0.05, 0.08, dark)
        for i, p in enumerate(side_pts):
            k.tube((p[0], p[1], 0.0), (p[0], p[1], 2.35), 0.075, rust, 6)
            k.box((p[0], p[1], 0.04), (0.26, 0.26, 0.06), dark)
            if i % 2 == 1:
                k.tube((p[0], p[1], 1.95), (p[0] - sx * 1.0, p[1], 0.02), 0.045, rust, 5)

    # railings with bridge gaps: front center + both short sides
    gap_front = min(4.2, L * 0.24)
    gap_side = min(3.6, W * 0.34)
    fy = -hy + 0.20
    k.railing([(-hx + 0.2, fy), (-gap_front * 0.5, fy)], 1.10, safety, dark)
    k.railing([(gap_front * 0.5, fy), (hx - 0.2, fy)], 1.10, safety, dark)
    for sx in (-1, 1):
        ex = sx * (hx - 0.20)
        y_front = -hy + 0.2
        y_back = hy - 2.55
        k.railing([(ex, y_front), (ex, -gap_side * 0.5)], 1.10, safety, dark)
        k.railing([(ex, gap_side * 0.5), (ex, y_back)], 1.10, safety, dark)

    # hazard stripes at the three accesses
    for i in range(6):
        off = (i - 2.5) * 0.42
        k.box((off, fy + 0.12, 0.018), (0.24, 0.62, 0.03), safety,
              Matrix.Rotation(math.radians(28), 3, "Z"))
    for sx in (-1, 1):
        ex = sx * (hx - 0.55)
        for i in range(5):
            off = (i - 2.0) * 0.42
            k.box((ex, off, 0.018), (0.62, 0.24, 0.03), safety,
                  Matrix.Rotation(math.radians(28), 3, "Z"))

    # lanterns on fence / railing posts
    for lx in (-L * 0.30, 0.0, L * 0.30):
        k.tube((lx, hy - 0.05, 2.30), (lx, hy - 0.05, 2.72), 0.05, dark, 6)
        k.box((lx, hy - 0.05, 2.77), (0.24, 0.18, 0.16), dark)
        k.box((lx, hy - 0.12, 2.74), (0.17, 0.09, 0.09), lamp)
    for lx in (-L * 0.25, L * 0.25):
        k.tube((lx, fy, 1.10), (lx, fy, 2.45), 0.04, dark, 5)
        k.box((lx, fy, 2.50), (0.24, 0.18, 0.16), dark)
        k.box((lx, fy + 0.07, 2.47), (0.17, 0.09, 0.09), lamp)

    # tie-downs along the perimeter
    count = max(6, int((2 * L + 2 * W) / 4.0))
    for i in range(count):
        t = i / count
        if t < 0.25:
            x, y = -hx + 2.0 + (L - 4.0) * (t / 0.25), fy + 0.05
        elif t < 0.5:
            x, y = hx - 0.35, -hy + 2.0 + (W - 4.0) * ((t - 0.25) / 0.25)
        elif t < 0.75:
            x, y = hx - 2.0 - (L - 4.0) * ((t - 0.5) / 0.25), hy - 0.35
        else:
            x, y = -hx + 0.35, hy - 2.0 - (W - 4.0) * ((t - 0.75) / 0.25)
        k.box((x, y, 0.05), (0.30, 0.16, 0.10), dark)
        k.tube((x, y - 0.12, 0.16), (x, y + 0.12, 0.16), 0.035, steel, 6)

    # front lamps
    for sx in (-1, 1):
        k.box((sx * (hx - 1.2), fy - 0.05, 0.55), (0.5, 0.3, 0.7), dark)
        k.box((sx * (hx - 1.2), fy - 0.21, 0.62), (0.34, 0.05, 0.42), "M_PC_Lantern")

    objs = k.finish("Body")
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- docking pad

def build_dock_pad():
    coll = new_collection("PM_FRM_PT_DOCKING_PAD")
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    safety = "M_PC_Steel_v2_Safety"
    green = "M_PC_Lantern_Green"
    lamp = "M_PC_Lantern"
    teal = "M_FRMPT_Steel_Teal"
    L, W = 18.0, 12.0
    ch = 1.25
    pts = [
        (-L * 0.5 + ch, -W * 0.5), (L * 0.5 - ch, -W * 0.5),
        (L * 0.5, -W * 0.5 + ch), (L * 0.5, W * 0.5 - ch),
        (L * 0.5 - ch, W * 0.5), (-L * 0.5 + ch, W * 0.5),
        (-L * 0.5, W * 0.5 - ch), (-L * 0.5, -W * 0.5 + ch),
    ]
    k.prism(pts, -0.38, 0.0, plate)
    # perimeter band and tie beams
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        k.beam((a[0], a[1], -0.22), (b[0], b[1], -0.22), 0.22, 0.30, dark)
    for x in (-6.0, 0.0, 6.0):
        k.beam((x, -5.4, -0.62), (x, 5.4, -0.62), 0.26, 0.52, rust)
    for y in (-4.0, 0.0, 4.0):
        k.beam((-8.4, y, -0.62), (8.4, y, -0.62), 0.26, 0.52, rust)
    # surface seams
    for x in (-6.0, -3.0, 0.0, 3.0, 6.0):
        k.box((x, 0, 0.006), (0.04, 10.6, 0.012), dark)
    for y in (-4.0, 0.0, 4.0):
        k.box((0, y, 0.006), (16.6, 0.04, 0.012), dark)
    # landing marking
    k.ring((0, 0), 4.15, 4.34, 0.004, 0.020, green, 48)
    k.ring((0, 0), 2.15, 2.26, 0.004, 0.018, safety, 32)
    for i in range(24):
        a = TAU * i / 24
        x, y = math.cos(a) * 5.05, math.sin(a) * 5.05
        k.box((x, y, 0.012), (0.38, 0.09, 0.015), green,
              Matrix.Rotation(a, 3, "Z"))
    # H mark
    for sx in (-1, 1):
        k.box((sx * 0.78, 0, 0.012), (0.26, 2.5, 0.018), safety)
    k.box((0, 0, 0.012), (1.30, 0.26, 0.018), safety)
    # railings, back gap 4 m for a bridge
    k.railing([(-9.0, 6.0), (-2.2, 6.0)], 1.10, safety, dark)
    k.railing([(2.2, 6.0), (9.0, 6.0)], 1.10, safety, dark)
    k.railing([(-9.0, 6.0), (-9.0, -6.0)], 1.10, safety, dark)
    k.railing([(9.0, 6.0), (9.0, -6.0)], 1.10, safety, dark)
    # bollards
    for sx in (-7.9, 7.9):
        for sy in (-5.1, 5.1):
            k.cylinder((sx, sy, 0.46), 0.26, 0.92, safety, "Z", 12)
            k.cylinder((sx, sy, 0.94), 0.31, 0.10, dark, "Z", 12)
            k.box((sx, sy, 0.70), (0.95, 0.16, 0.14), dark)
            k.box((sx, sy, 0.30), (0.22, 0.16, 0.12), rust)
    # front edge hazard stripes
    for i in range(11):
        x = -8.2 + i * 1.64
        k.box((x, -5.92, 0.018), (0.55, 0.24, 0.03), safety,
              Matrix.Rotation(math.radians(28), 3, "Z"))
    # docking gantry at the back
    for sx in (-5.6, 5.6):
        k.box((sx, 5.35, 2.10), (0.34, 0.34, 4.2), rust)
        k.box((sx, 5.35, 0.18), (0.7, 0.7, 0.36), dark)
        k.tube((sx, 5.35, 0.4), (sx - 1.0, 5.35, 3.4), 0.06, steel, 5)
    k.beam((-6.0, 5.35, 4.18), (6.0, 5.35, 4.18), 0.34, 0.34, dark)
    for sx in (-4.0, 0.0, 4.0):
        k.cylinder((sx, 5.35, 3.85), 0.34, 0.22, steel, "Y", 12)
        k.cylinder((sx, 5.35, 3.85), 0.16, 0.26, dark, "Y", 10)
    # hoses to deck
    for sx in (-4.0, 4.0):
        k.tube((sx + 0.2, 5.2, 3.7), (sx + 0.2, 4.6, 0.05), 0.075, "M_PC_Plastic_Rubber", 8)
        k.box((sx + 0.2, 4.55, 0.10), (0.34, 0.42, 0.18), dark)
    # control box + lamp
    k.box((7.2, 5.0, 0.75), (1.2, 0.7, 1.5), teal)
    k.box((7.2, 4.62, 1.10), (0.86, 0.06, 0.55), "M_PC_Glass_Green")
    k.box((7.2, 4.95, 1.60), (1.3, 0.82, 0.08), dark)
    k.box((7.2, 4.60, 1.72), (0.30, 0.10, 0.12), lamp)
    # clamp arms at the front corners
    for sx in (-1, 1):
        k.box((sx * 6.7, -4.9, 0.16), (1.4, 0.55, 0.32), dark)
        k.box((sx * 6.7, -5.35, 0.40), (1.1, 0.8, 0.38), rust)
        k.cylinder((sx * 6.7, -5.35, 0.62), 0.14, 0.5, safety, "Z", 8)
    # tie-downs
    for i in range(10):
        a = TAU * i / 10 + 0.2
        x, y = math.cos(a) * 7.6, math.sin(a) * 4.9
        k.box((x, y, 0.05), (0.30, 0.16, 0.10), dark)
        k.tube((x, y - 0.12, 0.16), (x, y + 0.12, 0.16), 0.035, steel, 6)
    # corner downlights
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.tube((sx * 8.6, sy * 5.5, 0.0), (sx * 8.6, sy * 5.5, 2.4), 0.04, dark, 5)
            k.box((sx * 8.6, sy * 5.5, 2.46), (0.24, 0.18, 0.12), lamp)

    objs = k.finish("Body")
    export_fbx("PM_FRM_PT_DOCKING_PAD", objs)
    return objs


# ---------------------------------------------------------------- warehouse 2F with hangar doors

def build_warehouse():
    coll = new_collection("PM_FRM_PT_WAREHOUSE_2F")
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    safety = "M_PC_Steel_v2_Safety"
    teal = "M_FRMPT_Steel_Teal"
    ochre = "M_FRMPT_Steel_Ochre"
    wood = "M_PC_Wood_Ochre"
    wood_d = "M_PC_Wood_Dark"
    glass = "M_PC_Glass_Green"
    lamp = "M_PC_Lantern"
    L, W = 20.0, 12.0
    zf = 0.25
    eave = 9.0
    ridge = 10.05

    # slab and apron
    k.box((0, 0, 0.125), (L + 0.5, W + 0.5, 0.25), "M_PC_Concrete")
    k.box((0, -6.9, 0.06), (L + 0.2, 1.4, 0.12), plate)
    # frame columns
    for x in (-9.8, -5.0, 0.0, 5.0, 9.8):
        for y in (-5.9, 5.9):
            k.box((x, y, eave * 0.5 + zf), (0.30, 0.30, eave - zf), dark)
    for y in (-2.0, 2.0):
        for x in (-9.8, 9.8):
            k.box((x, y, eave * 0.5 + zf), (0.30, 0.30, eave - zf), dark)
    # perimeter girts
    for z in (3.0, 6.0, 8.8):
        k.beam((-9.8, -5.9, z), (9.8, -5.9, z), 0.18, 0.24, rust)
        k.beam((-9.8, 5.9, z), (9.8, 5.9, z), 0.18, 0.24, rust)
        k.beam((-9.8, -5.9, z), (-9.8, 5.9, z), 0.18, 0.24, rust)
        k.beam((9.8, -5.9, z), (9.8, 5.9, z), 0.18, 0.24, rust)

    def wall_box(cx, cy, cz, sx, sy, sz, mat=steel):
        k.box((cx, cy, cz), (sx, sy, sz), mat)

    # back wall
    wall_box(0, 6.0, (zf + eave) * 0.5, L, 0.14, eave - zf)
    # side walls
    for sx in (-1, 1):
        wall_box(sx * 10.0, 0, (zf + eave) * 0.5, 0.14, W, eave - zf)
    # front wall: hangar 8 x 5.2 at x=-4..4, personnel 1 x 2.1 at x 6.5..7.5
    hx0, hx1 = -4.0, 4.0
    hz1 = zf + 5.2
    px0, px1 = 6.5, 7.5
    pz1 = zf + 2.1
    for xa, xb, za, zb in [
        (-10.0, hx0, zf, eave), (hx1, px0, zf, eave), (px1, 10.0, zf, eave),
        (hx0, hx1, hz1, eave), (px0, px1, pz1, eave),
    ]:
        wall_box((xa + xb) * 0.5, -6.0, (za + zb) * 0.5, xb - xa, 0.14, zb - za)
    # corrugation ribs (all four walls)
    x = -9.8
    while x <= 9.8:
        if not (hx0 - 0.1 <= x <= hx1 + 0.1):
            k.box((x, -6.09, (zf + eave) * 0.5), (0.07, 0.06, eave - zf - 0.2), dark)
        if not (px0 - 0.1 <= x <= px1 + 0.1):
            k.box((x, 6.09, (zf + eave) * 0.5), (0.07, 0.06, eave - zf - 0.2), dark)
        x += 0.42
    for sx in (-1, 1):
        y = -5.8
        while y <= 5.8:
            k.box((sx * 10.09, y, (zf + eave) * 0.5), (0.06, 0.07, eave - zf - 0.2), dark)
            y += 0.42
    # high windows
    for sx in (-1, 1):
        for yy in (-3.0, 0.0, 3.0):
            k.box((sx * 10.06, yy, 7.0), (0.06, 2.0, 0.95), dark)
            k.box((sx * 10.10, yy, 7.0), (0.03, 1.85, 0.8), glass)
    # roof gable
    half = W * 0.5 + 0.3
    k.beam((0, 0, ridge), (0, half, eave), L + 0.7, 0.16, steel)
    k.beam((0, 0, ridge), (0, -half, eave), L + 0.7, 0.16, steel)
    for i in range(1, 14):
        t = i / 14.0
        y = half * t
        z = ridge + (eave - ridge) * t
        k.beam((-10.2, y, z + 0.10), (10.2, y, z + 0.10), 0.08, 0.09, dark)
        k.beam((-10.2, -y, z + 0.10), (10.2, -y, z + 0.10), 0.08, 0.09, dark)
    k.beam((-10.35, 0, ridge + 0.05), (10.35, 0, ridge + 0.05), 0.30, 0.16, dark)
    # skylight bands
    for side in (-1, 1):
        for t in (0.18, 0.42):
            y = side * half * t
            z = ridge + (eave - ridge) * t
            k.beam((-8.2, y, z + 0.23), (8.2, y, z + 0.23), 0.65, 0.05, glass)
    # gutters
    for sy in (-1, 1):
        k.tube((-10.3, sy * half, eave - 0.1), (10.3, sy * half, eave - 0.1), 0.11, dark, 8)
    for sx in (-10.25, 10.25):
        k.tube((sx, -half, eave - 0.1), (sx, -half, 0), 0.09, dark, 8)
        k.tube((sx, half, eave - 0.1), (sx, half, 0), 0.09, dark, 8)

    # hangar track and guides
    k.beam((-7.4, -6.22, hz1 + 0.34), (7.4, -6.22, hz1 + 0.34), 0.22, 0.26, dark)
    for sx in (hx0 - 0.12, hx1 + 0.12):
        k.box((sx, -6.10, hz1 * 0.5 + 0.12), (0.10, 0.16, hz1 - 0.1), dark)
    k.box((0, -6.16, hz1 + 0.10), (hx1 - hx0 + 0.4, 0.18, 0.20), dark)
    # personnel frame + step + lamp
    k.box((6.5, -6.08, pz1 * 0.5 + 0.12), (0.12, 0.16, pz1 - 0.1), dark)
    k.box((7.5, -6.08, pz1 * 0.5 + 0.12), (0.12, 0.16, pz1 - 0.1), dark)
    k.box((7.0, -6.08, pz1 + 0.06), (1.22, 0.16, 0.14), dark)
    k.box((7.0, -6.62, 0.10), (1.4, 0.8, 0.20), rust)
    k.box((0, -6.18, hz1 + 0.55), (0.34, 0.14, 0.18), dark)
    k.box((0, -6.25, hz1 + 0.42), (0.22, 0.09, 0.06), lamp)
    # front wall: windows, signboard, vents, lamps
    for sx in (-1, 1):
        k.box((sx * 7.0, -6.08, 6.65), (1.8, 0.08, 1.0), dark)
        k.box((sx * 7.0, -6.12, 6.65), (1.62, 0.03, 0.84), glass)
        k.box((sx * 5.7, -6.08, 8.15), (1.0, 0.10, 0.62), dark)
        for i in range(4):
            k.box((sx * 5.7, -6.14, 7.92 + i * 0.14), (0.82, 0.04, 0.05), rust)
        k.box((sx * 4.6, -6.10, 6.10), (0.26, 0.12, 0.14), dark)
        k.box((sx * 4.6, -6.17, 5.98), (0.17, 0.08, 0.05), lamp)
    k.box((0, -6.09, 7.35), (7.2, 0.08, 1.25), teal)
    k.box((0, -6.14, 7.35), (7.4, 0.04, 1.45), dark)
    for i in range(5):
        k.box((-3.0 + i * 0.55, -6.16, 7.35), (0.32, 0.03, 0.72), dark)
    # loading ramps / bumpers
    k.beam((0, -9.4, 0.03), (0, -6.4, zf), 4.2, 0.14, plate)
    for sx in (-3.0, 0.0, 3.0):
        k.box((sx, -6.18, 0.62), (0.5, 0.30, 0.55), "M_PC_Plastic_Rubber")
        k.box((sx, -6.02, 0.62), (0.62, 0.10, 0.66), safety)

    # interior: mezzanine, stairs, racks, lights
    k.box((0, 3.15, 4.82), (19.2, 5.5, 0.16), plate)
    for x in (-7.0, -2.4, 2.4, 7.0):
        k.beam((x, 0.5, 4.62), (x, 5.8, 4.62), 0.24, 0.38, rust)
    k.beam((-9.5, 0.5, 4.55), (9.5, 0.5, 4.55), 0.22, 0.30, dark)
    # mezzanine railing with stair gap
    k.railing([(-9.4, 0.45), (7.5, 0.45)], 1.10, safety, dark)
    # stairs along the right wall, from y=5.4 (low) to y=1.2 (high)
    stx0, stx1 = 7.9, 9.2
    sty0, sty1 = 1.2, 5.4
    steps = 16
    rise = (4.82 - zf) / steps
    run = (sty1 - sty0) / steps
    for i in range(steps):
        yy = sty1 - run * (i + 0.5)
        zz = zf + rise * (i + 0.5)
        k.box(((stx0 + stx1) * 0.5, yy, zz), (stx1 - stx0, run + 0.05, 0.055), plate)
    for xx in (stx0 + 0.06, stx1 - 0.06):
        k.beam((xx, sty0, zf), (xx, sty1, 4.82), 0.10, 0.20, rust, up=(0, 0, 1))
    k.box(((stx0 + stx1) * 0.5, 0.85, 4.82), (1.5, 0.9, 0.08), plate)
    for i in range(0, steps + 1, 2):
        t = i / steps
        yy = sty0 + (sty1 - sty0) * t
        zz = zf + (4.82 - zf) * t
        k.tube((stx0 + 0.02, yy, zz), (stx0 + 0.02, yy, zz + 1.05), 0.04, safety, 5)
    k.beam((stx0 + 0.02, sty0, zf + 1.05), (stx0 + 0.02, sty1, 4.82 + 1.05), 0.05, 0.05, safety, up=(0, 0, 1))
    # shelving racks along back
    for rx in (-7.5, -3.0, 1.5):
        for dx in (0.0, 2.2):
            for sy in (5.0, 5.7):
                k.box((rx + dx, sy, 1.7), (0.10, 0.10, 3.2), dark)
        for z in (0.55, 1.55, 2.55):
            k.box((rx + 1.1, 5.35, z), (2.4, 1.0, 0.08), wood)
            for j in range(3):
                k.box((rx + 0.3 + j * 0.8, 5.35, z + 0.25), (0.55, 0.65, 0.42), wood_d)
    k.box((-2.0, 2.6, 0.85), (2.2, 1.4, 1.2), steel)
    k.box((-2.0, 2.6, 1.47), (2.3, 1.5, 0.08), dark)
    k.box((2.6, 3.1, 0.65), (1.5, 1.1, 0.8), ochre)
    for sx in (-5.2, 0.0, 5.2):
        k.box((sx, 3.2, 8.0), (1.4, 0.18, 0.05), lamp)
        k.box((sx, 3.2, 8.03), (1.5, 0.28, 0.04), dark)
    # ceiling fans / vents
    for sx in (-6.0, 6.0):
        k.cylinder((sx, 2.5, 8.5), 0.55, 0.10, dark, "Z", 12)
        k.cylinder((sx, 2.5, 8.35), 0.08, 0.5, rust, "Z", 6)
    # exterior clutter
    for sx in (-8.6, 8.6):
        k.box((sx, -6.55, 0.45), (0.7, 0.5, 0.9), rust)
        k.box((sx, -6.55, 0.92), (0.75, 0.55, 0.06), dark)
    k.box((8.8, -5.2, 0.55), (1.0, 0.8, 1.1), teal)
    k.box((8.8, -5.2, 1.12), (1.05, 0.85, 0.06), dark)

    body = k.finish("Body")

    # hangar leaves, origin at leaf center
    def hangar_leaf(cx, prefix):
        dk = Kit(coll)
        w, h, t = 4.0, 5.2, 0.10
        dk.box((0, 0, 0), (w, t, h), steel)
        for i in range(9):
            x = -w * 0.5 + 0.24 + i * 0.44
            dk.box((x, -t * 0.7, 0), (0.075, 0.07, h - 0.14), dark)
        for z in (-h * 0.5 + 0.16, h * 0.5 - 0.12, 0.0):
            dk.box((0, -t * 0.62, z), (w - 0.12, 0.07, 0.16), dark)
        dk.box((0, -t * 0.62, -h * 0.5 + 0.42), (w - 0.2, 0.06, 0.42), safety)
        dk.tube((-w * 0.42, -t * 0.8, -h * 0.42), (w * 0.42, -t * 0.8, h * 0.42), 0.035, rust, 5)
        dk.box((w * 0.5 - 0.25, -t * 0.85, 0.0), (0.08, 0.08, 0.42), safety)
        dk.box((-w * 0.5 + 0.25, -t * 0.85, 0.0), (0.08, 0.08, 0.42), safety)
        for hx in (-1.3, 1.3):
            dk.box((hx, 0, h * 0.5 - 0.12), (0.26, 0.14, 0.22), dark)
        return dk.finish(prefix, location=(cx, -6.16, zf + h * 0.5))

    h_left = hangar_leaf(-2.0, "HangarLeaf_L")
    h_right = hangar_leaf(2.0, "HangarLeaf_R")

    # personnel door, hinged
    dk = Kit(coll)
    hinge = Vector((px0, -6.14, zf + 0.02))
    w, h, t = px1 - px0 - 0.03, pz1 - zf - 0.06, 0.075
    dk.box((w * 0.5, 0, h * 0.5), (w, t, h), ochre)
    dk.box((w * 0.5, -t * 0.55, h * 0.5), (w - 0.12, 0.02, h - 0.12), dark)
    dk.box((w * 0.5, 0, h - 0.06), (w, t + 0.04, 0.06), dark)
    dk.box((w * 0.5, 0, 0.08), (w, t + 0.04, 0.06), dark)
    dk.tube((0.12, -t * 0.7, 0.14), (w - 0.12, -t * 0.7, h - 0.16), 0.026, rust, 5)
    dk.box((w - 0.16, -t * 0.82, h * 0.48), (0.06, 0.07, 0.26), steel)
    dk.box((w * 0.5, -t * 0.6, h * 0.62), (0.38, 0.02, 0.30), glass)
    person = dk.finish("PersonDoor", location=hinge)

    objs = body + h_left + h_right + person
    export_fbx("PM_FRM_PT_WAREHOUSE_2F", objs)
    return objs


# ---------------------------------------------------------------- production hall

def build_production():
    coll = new_collection("PM_FRM_PT_PRODUCTION")
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    safety = "M_PC_Steel_v2_Safety"
    teal = "M_FRMPT_Steel_Teal"
    ochre = "M_FRMPT_Steel_Ochre"
    wood = "M_PC_Wood_Ochre"
    wood_d = "M_PC_Wood_Dark"
    glass = "M_PC_Glass_Green"
    lamp = "M_PC_Lantern"
    L, W = 18.0, 13.0
    zf = 0.25
    eave = 8.4
    ridge = 9.6

    k.box((0, 0, 0.125), (L + 0.5, W + 0.5, 0.25), "M_PC_Concrete")
    # columns
    for x in (-8.8, -4.4, 0.0, 4.4, 8.8):
        for y in (-6.4, 6.4):
            k.box((x, y, eave * 0.5 + zf), (0.32, 0.32, eave - zf), dark)
    for y in (-2.2, 2.2):
        for x in (-8.8, 8.8):
            k.box((x, y, eave * 0.5 + zf), (0.32, 0.32, eave - zf), dark)
    # walls: front door 6 x 4.6 at x=-3..3, personnel at 5.5..6.5
    dx0, dx1 = -3.0, 3.0
    dz1 = zf + 4.6
    px0, px1 = 5.5, 6.5
    pz1 = zf + 2.1
    for xa, xb, za, zb in [
        (-9.0, dx0, zf, eave), (dx1, px0, zf, eave), (px1, 9.0, zf, eave),
        (dx0, dx1, dz1, eave), (px0, px1, pz1, eave),
    ]:
        k.box(((xa + xb) * 0.5, -6.5, (za + zb) * 0.5), (xb - xa, 0.14, zb - za), steel)
    k.box((0, 6.5, (zf + eave) * 0.5), (L, 0.14, eave - zf), steel)
    for sx in (-1, 1):
        k.box((sx * 9.0, 0, (zf + eave) * 0.5), (0.14, W, eave - zf), steel)
    # ribs
    x = -8.8
    while x <= 8.8:
        if not (dx0 - 0.1 <= x <= dx1 + 0.1) and not (px0 - 0.1 <= x <= px1 + 0.1):
            k.box((x, -6.59, (zf + eave) * 0.5), (0.07, 0.06, eave - zf - 0.2), dark)
        k.box((x, 6.59, (zf + eave) * 0.5), (0.07, 0.06, eave - zf - 0.2), dark)
        x += 0.44
    for sx in (-1, 1):
        y = -6.2
        while y <= 6.2:
            k.box((sx * 9.09, y, (zf + eave) * 0.5), (0.06, 0.07, eave - zf - 0.2), dark)
            y += 0.44
    # strip windows on the sides
    for sx in (-1, 1):
        for yy in (-4.2, -1.4, 1.4, 4.2):
            k.box((sx * 9.06, yy, 6.8), (0.06, 2.2, 0.9), dark)
            k.box((sx * 9.10, yy, 6.8), (0.03, 2.05, 0.76), glass)
    # sawtooth roof: three bays along Y
    bays = 3
    bw = W / bays
    for i in range(bays):
        y0 = -W * 0.5 + i * bw
        y1 = y0 + bw
        k.beam((0, y0, eave), (0, y1, ridge), L + 0.6, 0.14, steel)
        # vertical glazing at the high edge
        k.box((0, y1, (eave + ridge) * 0.5), (L - 0.6, 0.06, ridge - eave), glass)
        k.box((0, y1 - 0.06, (eave + ridge) * 0.5), (L - 0.4, 0.06, 0.12), dark)
        k.box((0, y1 - 0.06, eave + 0.08), (L - 0.4, 0.08, 0.12), dark)
        k.box((0, y1 - 0.06, ridge - 0.08), (L - 0.4, 0.08, 0.12), dark)
        for j in range(1, 8):
            t = j / 8.0
            yy = y0 + bw * t
            zz = eave + (ridge - eave) * t
            k.beam((-9.2, yy, zz + 0.09), (9.2, yy, zz + 0.09), 0.07, 0.08, dark)
        for sx in (-1, 1):
            k.box((sx * 9.1, y0 + bw * 0.5, eave + (ridge - eave) * 0.5), (0.12, bw, 0.7), dark)
    # door track
    k.beam((-8.0, -6.72, dz1 + 0.30), (8.0, -6.72, dz1 + 0.30), 0.22, 0.26, dark)
    for sx in (dx0 - 0.12, dx1 + 0.12):
        k.box((sx, -6.60, dz1 * 0.5 + 0.12), (0.10, 0.16, dz1 - 0.1), dark)
    k.box((0, -6.68, dz1 + 0.10), (6.4, 0.18, 0.20), dark)
    # front wall: high windows, signboard and pipe
    for sx in (-1, 1):
        k.box((sx * 6.5, -6.58, 6.55), (1.8, 0.08, 1.0), dark)
        k.box((sx * 6.5, -6.62, 6.55), (1.62, 0.03, 0.84), glass)
    k.box((0, -6.60, 6.25), (4.2, 0.08, 0.72), ochre)
    k.box((0, -6.65, 6.25), (4.4, 0.04, 0.86), dark)
    for i in range(4):
        k.box((-1.5 + i * 0.45, -6.67, 6.25), (0.28, 0.03, 0.42), dark)
    k.tube((-8.6, -6.18, 7.3), (8.6, -6.18, 7.3), 0.09, rust, 8)
    for sx in (-6.0, 0.0, 6.0):
        k.box((sx, -6.13, 7.3), (0.14, 0.18, 0.18), dark)
    # personnel frame
    k.box((px0, -6.58, pz1 * 0.5 + 0.12), (0.12, 0.16, pz1 - 0.1), dark)
    k.box((px1, -6.58, pz1 * 0.5 + 0.12), (0.12, 0.16, pz1 - 0.1), dark)
    k.box((6.0, -6.60, pz1 + 0.06), (1.22, 0.16, 0.14), dark)
    # chimneys
    for sx in (-6.0, 6.0):
        k.cylinder((sx, 5.6, 5.9), 0.48, 11.0, rust, "Z", 12)
        for z in (2.0, 5.0, 8.0, 10.8):
            k.cylinder((sx, 5.6, z), 0.56, 0.16, dark, "Z", 12)
        k.cylinder((sx, 5.6, 11.35), 0.62, 0.16, dark, "Z", 12)
        k.box((sx, 5.6, 11.5), (0.9, 0.9, 0.08), dark)
    # pipe bridge along back
    for sx in (-8.8, -3.0, 3.0, 8.8):
        k.box((sx, 6.75, 3.9), (0.20, 0.20, 7.4), dark)
    for z in (7.55, 7.95):
        k.tube((-8.8, 6.75, z), (8.8, 6.75, z), 0.12, rust, 8)
    for sx in (-6.0, 0.0, 6.0):
        k.box((sx, 6.75, 7.75), (0.5, 0.35, 0.5), dark)
    # interior machinery
    for tx, ty in ((-5.0, 3.6), (-5.0, 1.0)):
        k.cylinder((tx, ty, 2.55), 1.55, 4.6, steel, "Z", 16)
        k.cylinder((tx, ty, 4.9), 1.60, 0.18, dark, "Z", 16)
        k.cylinder((tx, ty, 0.30), 1.65, 0.20, dark, "Z", 16)
        for z in (0.9, 2.0, 3.1, 4.2):
            k.cylinder((tx, ty, z), 1.60, 0.10, rust, "Z", 16)
        k.tube((tx - 1.5, ty, 4.3), (tx - 3.3, ty, 5.4), 0.10, rust, 8)
    k.box((2.8, 3.9, 1.1), (3.2, 1.8, 2.2), dark)
    k.box((2.8, 3.9, 2.25), (3.4, 2.0, 0.10), steel)
    k.box((1.8, 3.9, 1.7), (0.6, 0.2, 0.7), "M_PC_Glass_Green")
    k.box((3.8, 3.9, 1.7), (0.6, 0.2, 0.7), "M_PC_Glass_Green")
    for i in range(5):
        k.box((-2.8 + i * 0.6, 1.2, 0.55), (0.4, 0.8, 0.7), rust)
    # overhead crane
    for sx in (-8.6, 8.6):
        k.box((sx, -1.5, 6.0), (0.18, 0.18, 3.2), dark)
    k.beam((-8.6, -1.5, 6.55), (8.6, -1.5, 6.55), 0.30, 0.34, safety)
    k.box((1.0, -1.5, 6.28), (1.2, 0.55, 0.45), dark)
    k.tube((1.0, -1.5, 6.06), (1.0, -1.5, 3.5), 0.03, steel, 5)
    k.box((1.0, -1.5, 3.4), (0.5, 0.2, 0.35), rust)
    # control room in the corner
    k.box((7.2, -4.7, 1.55), (3.0, 2.4, 3.1), steel)
    k.box((7.2, -4.7, 3.12), (3.2, 2.6, 0.10), dark)
    k.box((7.2, -3.52, 1.85), (2.4, 0.06, 1.1), glass)
    k.box((5.75, -4.7, 1.85), (0.06, 1.8, 1.1), glass)
    k.box((7.2, -4.7, 2.55), (3.1, 2.5, 0.08), dark)
    # interior lights
    for sx in (-4.0, 0.0, 4.0):
        k.box((sx, 1.7, 7.4), (1.5, 0.18, 0.05), lamp)
        k.box((sx, 1.7, 7.43), (1.6, 0.28, 0.04), dark)
    # exterior props
    for sx in (7.6, 8.3):
        k.cylinder((sx, -4.4, 0.55), 0.24, 1.1, ochre, "Z", 10)
        k.cylinder((sx, -4.4, 1.13), 0.16, 0.18, dark, "Z", 10)
    k.box((4.0, -5.6, 0.55), (1.2, 0.9, 1.1), teal)
    k.box((4.0, -5.6, 1.12), (1.25, 0.95, 0.06), dark)
    for sx in (-8.4, 8.4):
        k.tube((sx, -6.2, 0.0), (sx, -6.2, 0.9), 0.05, dark, 5)
        k.box((sx, -6.2, 0.96), (0.24, 0.18, 0.12), lamp)
    k.box((0, -6.62, dz1 + 0.55), (0.34, 0.14, 0.18), dark)
    k.box((0, -6.69, dz1 + 0.42), (0.22, 0.09, 0.06), lamp)
    # front apron
    k.beam((0, -9.2, 0.03), (0, -6.6, zf), 5.0, 0.14, plate)

    body = k.finish("Body")

    # big sliding door, origin at panel center
    dk = Kit(coll)
    w, h, t = 6.0, 4.6, 0.12
    dk.box((0, 0, 0), (w, t, h), teal)
    for i in range(13):
        x = -w * 0.5 + 0.24 + i * 0.46
        dk.box((x, -t * 0.7, 0), (0.075, 0.07, h - 0.14), dark)
    for z in (-h * 0.5 + 0.16, h * 0.5 - 0.12, 0.15, -0.9):
        dk.box((0, -t * 0.62, z), (w - 0.12, 0.07, 0.16), dark)
    dk.box((0, -t * 0.62, -h * 0.5 + 0.42), (w - 0.2, 0.06, 0.42), safety)
    dk.tube((-w * 0.42, -t * 0.8, -h * 0.42), (w * 0.42, -t * 0.8, h * 0.42), 0.04, rust, 5)
    dk.box((w * 0.5 - 0.28, -t * 0.85, 0.0), (0.09, 0.09, 0.5), safety)
    dk.box((-w * 0.5 + 0.28, -t * 0.85, 0.0), (0.09, 0.09, 0.5), safety)
    for hx in (-1.8, 1.8):
        dk.box((hx, 0, h * 0.5 - 0.14), (0.30, 0.16, 0.24), dark)
    prod = dk.finish("ProdDoor", location=(0, -6.72, zf + h * 0.5))

    # personnel door
    dk = Kit(coll)
    hinge = Vector((px0, -6.58, zf + 0.02))
    w, h, t = px1 - px0 - 0.03, pz1 - zf - 0.06, 0.075
    dk.box((w * 0.5, 0, h * 0.5), (w, t, h), ochre)
    dk.box((w * 0.5, -t * 0.55, h * 0.5), (w - 0.12, 0.02, h - 0.12), dark)
    dk.box((w * 0.5, 0, h - 0.06), (w, t + 0.04, 0.06), dark)
    dk.box((w * 0.5, 0, 0.08), (w, t + 0.04, 0.06), dark)
    dk.tube((0.12, -t * 0.7, 0.14), (w - 0.12, -t * 0.7, h - 0.16), 0.026, rust, 5)
    dk.box((w - 0.16, -t * 0.82, h * 0.48), (0.06, 0.07, 0.26), steel)
    person = dk.finish("ProdPersonDoor", location=hinge)

    objs = body + prod + person
    export_fbx("PM_FRM_PT_PRODUCTION", objs)
    return objs


# ---------------------------------------------------------------- bridges / stairs

def build_bridge(length, name):
    coll = new_collection(name)
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    safety = "M_PC_Steel_v2_Safety"
    half = length * 0.5
    width = 2.4

    k.box((0, 0, -0.06), (length, width, 0.12), plate)
    for i in range(int(length / 0.32) + 1):
        x = -half + i * 0.32
        k.box((x, 0, 0.01), (0.06, width - 0.12, 0.03), dark)
    # side trusses
    for sy in (-1, 1):
        y = sy * (width * 0.5 - 0.07)
        k.beam((-half, y, -0.60), (half, y, -0.60), 0.14, 0.16, rust)
        k.beam((-half, y, 1.36), (half, y, 1.36), 0.12, 0.14, dark)
        n = max(2, int(length / 1.5))
        for i in range(n):
            x0 = -half + length * i / n
            x1 = -half + length * (i + 1) / n
            k.tube((x0, y, -0.60), (x1, y, 1.36), 0.055, rust, 5)
            k.tube((x0, y, 1.36), (x1, y, -0.60), 0.055, rust, 5)
            k.tube((x0, y, -0.60), (x0, y, 1.36), 0.05, steel, 5)
        # handrails on the deck
        for hz in (1.10, 0.58):
            k.beam((-half, y, hz), (half, y, hz), 0.055, 0.055, safety)
        for i in range(max(2, int(length / 1.4)) + 1):
            x = -half + length * i / max(2, int(length / 1.4))
            k.tube((x, y, 0.0), (x, y, 1.10), 0.04, safety, 5)
        # kick plate
        k.beam((-half, y, 0.10), (half, y, 0.10), 0.02, 0.16, safety)
    # cross bracing under the deck
    for i in range(max(1, int(length / 3))):
        x0 = -half + length * i / max(1, int(length / 3))
        x1 = -half + length * (i + 1) / max(1, int(length / 3))
        k.tube((x0, -width * 0.5, -0.55), (x1, width * 0.5, -0.55), 0.045, rust, 5)
    # end connectors
    for sx in (-1, 1):
        x = sx * half
        k.box((x, 0, -0.20), (0.26, width + 0.3, 0.40), dark)
        k.box((x, 0, 0.02), (0.34, width, 0.06), plate)
        for sy in (-0.8, 0.8):
            k.cylinder((x, sy, 0.06), 0.09, 0.08, rust, "Z", 6)
            k.cylinder((x + sx * 0.15, sy, 0.16), 0.06, 0.12, steel, "Z", 6)
    # mid support ears
    if length > 8:
        for sx in (-1, 1):
            k.beam((sx * 2.4, -width * 0.5, -0.55), (sx * 2.4, width * 0.5, -0.55), 0.12, 0.14, rust)

    objs = k.finish("Body")
    export_fbx(name, objs)
    return objs


def build_stairs():
    name = "PM_FRM_PT_STAIRS_35"
    coll = new_collection(name)
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    safety = "M_PC_Steel_v2_Safety"
    rise, run, width = 3.5, 4.2, 2.4
    steps = 14
    for i in range(steps):
        x = run * (i + 0.5) / steps
        z = rise * (i + 0.5) / steps
        k.box((x, 0, z), (run / steps + 0.05, width, 0.055), plate)
        k.box((x, -width * 0.5 + 0.07, z + 0.12), (run / steps, 0.04, 0.2), safety)
        k.box((x, width * 0.5 - 0.07, z + 0.12), (run / steps, 0.04, 0.2), safety)
    for sy in (-1, 1):
        y = sy * (width * 0.5 - 0.08)
        k.beam((0, y, 0), (run, y, rise), 0.12, 0.24, rust, up=(0, 0, 1))
        for i in range(0, steps + 1, 2):
            t = i / steps
            k.tube((run * t, y, rise * t), (run * t, y, rise * t + 1.05), 0.04, safety, 5)
        k.beam((0, y, 1.05), (run, y, rise + 1.05), 0.05, 0.05, safety, up=(0, 0, 1))
        k.beam((0, y, 0.52), (run, y, rise + 0.52), 0.04, 0.04, steel, up=(0, 0, 1))
    k.box((run + 0.6, 0, rise + 0.04), (1.2, width, 0.08), plate)
    for sy in (-1, 1):
        y = sy * (width * 0.5 - 0.08)
        k.tube((run + 0.05, y, rise), (run + 0.05, y, rise + 1.05), 0.04, safety, 5)
        k.tube((run + 1.15, y, rise), (run + 1.15, y, rise + 1.05), 0.04, safety, 5)
        k.beam((run + 0.05, y, rise + 1.05), (run + 1.15, y, rise + 1.05), 0.05, 0.05, safety)
    for sx in (run + 0.1, run + 1.1):
        k.box((sx, 0, rise * 0.5), (0.12, 0.12, rise), rust)
    # small support legs
    for sx in (run * 0.55, run * 0.95):
        z = rise * (sx / run)
        k.box((sx, -width * 0.5 + 0.2, z * 0.5), (0.12, 0.12, z), rust)
        k.box((sx, width * 0.5 - 0.2, z * 0.5), (0.12, 0.12, z), rust)

    objs = k.finish("Body")
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- props

def build_crate(size, name, tall=1.0):
    coll = new_collection(name)
    k = Kit(coll)
    wood = "M_PC_Wood_Ochre"
    wood_d = "M_PC_Wood_Dark"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    w, d = size, size * 0.82
    h = size * tall
    k.box((0, 0, h * 0.5), (w, d, h), wood)
    # planks
    for i in range(4):
        z = h * (i + 0.5) / 4.0
        k.box((0, -d * 0.52, z), (w - 0.04, 0.03, h / 4.0 - 0.03), wood_d)
        k.box((0, d * 0.52, z), (w - 0.04, 0.03, h / 4.0 - 0.03), wood_d)
    # steel banding
    for sx in (-1, 1):
        k.box((sx * (w * 0.5 + 0.01), 0, h * 0.5), (0.05, d + 0.06, h + 0.02), dark)
    for z in (h * 0.22, h * 0.78):
        k.box((0, 0, z), (w + 0.04, d + 0.04, 0.05), dark)
    k.box((0, 0, h + 0.02), (w - 0.06, d - 0.06, 0.04), wood_d)
    # lid lip
    for sx in (-1, 1):
        k.box((sx * (w * 0.5 - 0.03), 0, h + 0.04), (0.06, d - 0.02, 0.05), dark)
    # corner plates
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box((sx * (w * 0.5 - 0.04), sy * (d * 0.5 - 0.04), h * 0.5),
                  (0.10, 0.10, h), rust)
    # label plate
    k.box((w * 0.5 + 0.03, 0, h * 0.55), (0.02, d * 0.55, h * 0.45), rust)
    objs = k.finish("Body")
    export_fbx(name, objs)
    return objs


def build_barrel():
    name = "PM_FRM_PROP_BARREL"
    coll = new_collection(name)
    k = Kit(coll)
    steel = "M_PC_Steel_v2"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    paint = "M_FRMPT_Steel_Teal"
    k.cylinder((0, 0, 0.47), 0.31, 0.94, paint, "Z", 16)
    k.cylinder((0, 0, 0.94), 0.33, 0.05, dark, "Z", 16)
    k.cylinder((0, 0, 0.02), 0.33, 0.04, rust, "Z", 16)
    for z in (0.22, 0.47, 0.72):
        k.cylinder((0, 0, z), 0.335, 0.055, rust, "Z", 16)
    k.cylinder((0.11, 0.08, 0.965), 0.06, 0.03, dark, "Z", 8)
    k.box((-0.04, 0.0, 0.965), (0.26, 0.10, 0.02), dark)
    objs = k.finish("Body")
    export_fbx(name, objs)
    return objs


def build_mini_container():
    name = "PM_FRM_PROP_CONTAINER_S"
    coll = new_collection(name)
    k = Kit(coll)
    teal = "M_FRMPT_Steel_Teal"
    dark = "M_PC_Steel_v2_Dark"
    steel = "M_PC_Steel_v2"
    rust = "M_PC_IronRust"
    plate = "M_PC_Plate"
    w, d, h = 2.4, 1.2, 1.2
    k.box((0, 0, 0.06), (w, d, 0.12), plate)
    k.box((0, 0, h), (w + 0.08, d + 0.08, 0.08), steel)
    for sx in (-1, 1):
        k.box((sx * w * 0.5, 0, h * 0.5), (0.07, d, h), teal)
    for sy in (-1, 1):
        k.box((0, sy * d * 0.5, h * 0.5), (w, 0.07, h), teal)
        for i in range(7):
            x = -w * 0.5 + 0.2 + i * 0.32
            k.box((x, sy * (d * 0.5 + 0.045), h * 0.5), (0.06, 0.05, h - 0.1), dark)
    for sx in (-1, 1):
        for sy in (-1, 1):
            for z in (0.12, h - 0.12):
                k.box((sx * w * 0.5, sy * d * 0.5, z), (0.14, 0.14, 0.14), dark)
    # doors on +X end
    for sy in (-1, 1):
        k.box((w * 0.5 + 0.07, sy * d * 0.25, h * 0.5), (0.06, d * 0.48, h - 0.16), teal)
        k.box((w * 0.5 + 0.11, sy * d * 0.25, h * 0.5), (0.03, 0.04, h - 0.24), dark)
        k.tube((w * 0.5 + 0.14, sy * d * 0.08, h * 0.5),
               (w * 0.5 + 0.14, sy * d * 0.08, h * 0.5 - 0.28), 0.03, steel, 5)
    for i in range(6):
        k.box((-w * 0.5 + 0.25 + i * 0.36, 0, h * 0.5), (0.05, 0.05, h - 0.12), rust)
    objs = k.finish("Body")
    export_fbx(name, objs)
    return objs


def build_pallet():
    name = "PM_FRM_PROP_PALLET"
    coll = new_collection(name)
    k = Kit(coll)
    wood = "M_PC_Wood_Ochre"
    wood_d = "M_PC_Wood_Dark"
    dark = "M_PC_Steel_v2_Dark"
    rust = "M_PC_IronRust"
    # pallet
    for sy in (-0.4, 0.0, 0.4):
        k.box((0, sy, 0.07), (1.2, 0.16, 0.10), wood_d)
    for sx in (-0.52, -0.17, 0.17, 0.52):
        k.box((sx, 0, 0.145), (0.18, 1.0, 0.05), wood)
    # crate stack
    k.box((0, 0, 0.55), (0.9, 0.8, 0.75), wood)
    k.box((0, 0, 0.94), (0.94, 0.84, 0.05), wood_d)
    for sx in (-1, 1):
        k.box((sx * 0.46, 0, 0.55), (0.04, 0.84, 0.76), dark)
    k.box((0, 0.42, 0.55), (0.86, 0.03, 0.68), wood_d)
    k.box((0.56, 0.1, 0.40), (0.55, 0.55, 0.45), wood_d)
    k.box((0.56, 0.1, 0.64), (0.58, 0.58, 0.04), rust)
    k.box((-0.55, 0.15, 0.30), (0.45, 0.50, 0.35), wood)
    for sx in (-0.7, 0.7):
        k.box((sx, -0.5, 0.16), (0.06, 0.08, 0.22), dark)
    objs = k.finish("Body")
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- main

def main():
    reset_scene()
    build_materials()
    all_sets = []
    all_sets.append(("HOUSE_1F", build_house_1f()))
    all_sets.append(("HOUSE_2F", build_house_2f()))
    all_sets.append(("PLATFORM", build_platform()))
    all_sets.append(("SUPPORT", build_support()))
    all_sets.append(("RECT_12X8", build_rect_platform(12.0, 8.0, "PM_FRM_PT_PLATFORM_RECT_12X8")))
    all_sets.append(("RECT_18X12", build_rect_platform(18.0, 12.0, "PM_FRM_PT_PLATFORM_RECT_18X12")))
    all_sets.append(("RECT_24X16", build_rect_platform(24.0, 16.0, "PM_FRM_PT_PLATFORM_RECT_24X16")))
    all_sets.append(("DOCK_PAD", build_dock_pad()))
    all_sets.append(("WAREHOUSE", build_warehouse()))
    all_sets.append(("PRODUCTION", build_production()))
    all_sets.append(("BRIDGE_6M", build_bridge(6.0, "PM_FRM_PT_BRIDGE_6M")))
    all_sets.append(("BRIDGE_12M", build_bridge(12.0, "PM_FRM_PT_BRIDGE_12M")))
    all_sets.append(("STAIRS", build_stairs()))
    all_sets.append(("CRATE_L", build_crate(1.4, "PM_FRM_PROP_CRATE_L")))
    all_sets.append(("CRATE_S", build_crate(0.8, "PM_FRM_PROP_CRATE_S", 0.8)))
    all_sets.append(("BARREL", build_barrel()))
    all_sets.append(("CONTAINER_S", build_mini_container()))
    all_sets.append(("PALLET", build_pallet()))

    # grid preview
    spacing_x = 26.0
    spacing_y = 30.0
    cols = 5
    for i, (name, objs) in enumerate(all_sets):
        translate(objs, Vector(((i % cols) * spacing_x, (i // cols) * spacing_y, 0)))

    # ground plane for preview
    bpy.ops.mesh.primitive_plane_add(size=200, location=(52, 30, -1.2))
    plane = bpy.context.active_object
    plane.name = "PREVIEW_GROUND"
    pm = bpy.data.materials.new("PREVIEW_GROUND")
    pm.use_nodes = True
    pb = next((n for n in pm.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if pb:
        pb.inputs["Base Color"].default_value = (0.18, 0.19, 0.20, 1)
        pb.inputs["Roughness"].default_value = 0.95
    plane.data.materials.append(pm)

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SCRIPT_DIR, "farm_parts_kit.blend"))
    print("DONE")


main()
