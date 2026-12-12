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

SCRIPT_DIR = (os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals()
              else r"C:\Projects\ProjectC_client\docs\dev\FarmParts")
OUT_DIR = r"C:\Projects\ProjectC_client\Assets\_Project\Art\Models\FarmParts"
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
    "M_PC_Foliage":           ((0.16, 0.42, 0.14), 0.00, 0.90, 0.0),
    "M_PC_Bark":              ((0.30, 0.20, 0.12), 0.00, 0.90, 0.0),
    "M_PC_Fabric_Canvas":     ((0.62, 0.55, 0.38), 0.00, 0.85, 0.0),
    "M_PC_Fabric_Cream":      ((0.85, 0.80, 0.66), 0.00, 0.85, 0.0),
    "M_PC_Fabric_Bordeaux":   ((0.45, 0.12, 0.16), 0.00, 0.70, 0.0),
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

    def add_prism_x(self, points, x0, x1):
        """points = [(y, z), ...], экструзия вдоль X от x0 до x1."""
        n = len(points)
        base = len(self.verts)
        for x in (x0, x1):
            for y, z in points:
                self.verts.append((x, y, z))
        for i in range(1, n - 1):
            self.faces.append((base, base + i, base + i + 1))
            self.faces.append((base + n, base + n + i + 1, base + n + i))
        for i in range(n):
            j = (i + 1) % n
            self.faces.append((base + i, base + j, base + n + j, base + n + i))

    def add_cone(self, center, r_bottom, z_bottom, r_top, z_top, segments=12):
        """Усечённый конус вдоль Z: нижнее кольцо -> верхнее кольцо (капы)."""
        cx, cy = center[0], center[1]
        base = len(self.verts)
        for i in range(segments):
            a = TAU * i / segments
            self.verts.append((cx + r_bottom * math.cos(a), cy + r_bottom * math.sin(a), z_bottom))
        for i in range(segments):
            a = TAU * i / segments
            self.verts.append((cx + r_top * math.cos(a), cy + r_top * math.sin(a), z_top))
        for i in range(segments):
            j = (i + 1) % segments
            self.faces.append((base + i, base + j, base + segments + j, base + segments + i))
        self.faces.append(tuple(base + i for i in range(segments - 1, -1, -1)))
        self.faces.append(tuple(base + segments + i for i in range(segments)))

    def add_quad_panel(self, pts, thickness=0.04):
        """Толстая панель по 4 углам pts (по порядку обхода), выдавленная по нормали."""
        p = [Vector(q) for q in pts]
        n = (p[1] - p[0]).cross(p[3] - p[0])
        if n.length < 1e-9:
            return
        off = n.normalized() * (thickness * 0.5)
        base = len(self.verts)
        for q in p:
            self.verts.append(tuple(q + off))
        for q in p:
            self.verts.append(tuple(q - off))
        self.faces.append((base, base + 1, base + 2, base + 3))
        self.faces.append((base + 7, base + 6, base + 5, base + 4))
        for i in range(4):
            j = (i + 1) % 4
            self.faces.append((base + i, base + 4 + i, base + 4 + j, base + j))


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

    def prism_x(self, points, x0, x1, mat):
        self.group(mat).add_prism_x(points, x0, x1)

    def cone(self, center, r_bottom, z_bottom, r_top, z_top, mat, segments=12):
        self.group(mat).add_cone(center, r_bottom, z_bottom, r_top, z_top, segments)

    def quad_panel(self, pts, thickness, mat):
        self.group(mat).add_quad_panel(pts, thickness)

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
    try:
        sc.render.engine = "BLENDER_EEVEE_NEXT"
    except TypeError:
        sc.render.engine = "BLENDER_EEVEE"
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


# ================================================================ v2 helpers

TEAL = "M_FRMPT_Steel_Teal"
OCHRE_STEEL = "M_FRMPT_Steel_Ochre"
STEEL = "M_PC_Steel_v2"
SAFETY = "M_PC_Steel_v2_Safety"
DARK = "M_PC_Steel_v2_Dark"
RUST = "M_PC_IronRust"
PLATE = "M_PC_Plate"
WOOD = "M_PC_Wood_Ochre"
WOOD_D = "M_PC_Wood_Dark"
GLASS = "M_PC_Glass_Green"
LAMP = "M_PC_Lantern"
LAMP_G = "M_PC_Lantern_Green"
RUBBER = "M_PC_Plastic_Rubber"
CONCRETE = "M_PC_Concrete"
FOLIAGE = "M_PC_Foliage"
BARK = "M_PC_Bark"
CANVAS = "M_PC_Fabric_Canvas"
CREAM = "M_PC_Fabric_Cream"
BORDEAUX = "M_PC_Fabric_Bordeaux"

FLOOR_TOP = 0.14


def rot_x(deg):
    return Matrix.Rotation(math.radians(deg), 3, "X")


def rot_y(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Y")


def rot_z(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Z")


def wall_y(k, y, segs, mat, thick=0.14):
    """segs: (xa, xb, za, zb) — стена вдоль X на плоскости y=const."""
    for xa, xb, za, zb in segs:
        k.box(((xa + xb) * 0.5, y, (za + zb) * 0.5),
              (abs(xb - xa), thick, abs(zb - za)), mat)


def wall_x(k, x, segs, mat, thick=0.14):
    """segs: (ya, yb, za, zb) — стена вдоль Y на плоскости x=const."""
    for ya, yb, za, zb in segs:
        k.box((x, (ya + yb) * 0.5, (za + zb) * 0.5),
              (thick, abs(yb - ya), abs(zb - za)), mat)


def floor_plate(k, w, d, mat=PLATE):
    k.box((0, 0, 0.07), (w, d, 0.14), mat)


def concrete_feet(k, w, d):
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box((sx * (w * 0.5 - 0.3), sy * (d * 0.5 - 0.3), 0.09),
                  (1.0, 0.8, 0.18), CONCRETE)


def corner_posts(k, w, d, z0, z1, mat=DARK, size=0.18):
    for sx in (-1, 1):
        for sy in (-1, 1):
            k.box((sx * w * 0.5, sy * d * 0.5, (z0 + z1) * 0.5),
                  (size, size, z1 - z0), mat)


def lantern(k, x, y, z):
    """Фонарь у двери на фасаде -Y: y = плоскость стены."""
    k.box((x, y - 0.03, z), (0.10, 0.10, 0.24), DARK)
    k.box((x, y - 0.10, z - 0.02), (0.17, 0.09, 0.13), LAMP)


def door_leaf(coll, hinge, w, h, mat, dirx=1, glass=False, t=0.07):
    """Петля в точке hinge (левый косяк при dirx=+1), полотно в локальных координатах."""
    dk = Kit(coll)
    smid = dirx * w * 0.5
    dk.box((smid, 0, h * 0.5), (w, t, h), mat)
    dk.box((dirx * 0.07, 0, h * 0.5), (0.09, t + 0.03, h), DARK)
    dk.box((dirx * (w - 0.07), 0, h * 0.5), (0.09, t + 0.03, h), DARK)
    dk.box((smid, 0, h - 0.07), (w, t + 0.03, 0.09), DARK)
    dk.box((smid, 0, 0.09), (w, t + 0.03, 0.09), DARK)
    dk.tube((dirx * 0.14, -t * 0.75, 0.20), (dirx * (w - 0.14), -t * 0.75, h - 0.22),
            0.028, RUST, 5)
    dk.box((dirx * (w - 0.18), -t * 0.85, h * 0.48), (0.06, 0.08, 0.28), STEEL)
    dk.box((dirx * (w - 0.18), -t * 1.1, h * 0.48), (0.04, 0.05, 0.16), DARK)
    if glass:
        dk.box((smid, -t * 0.6, h * 0.64), (w - 0.32, 0.025, 0.42), GLASS)
    return dk.finish("DoorLeaf", location=hinge)


def gable_roof(k, w, d, wall_top, ridge_h, mat, ov=0.35, thick=0.08):
    """Двускатная крыша, конёк вдоль X. Возвращает (angle_deg, slope_len)."""
    eave_z = wall_top - 0.05
    run = d * 0.5 + ov
    rise = ridge_h - eave_z
    slope = math.hypot(run, rise)
    ang = math.degrees(math.atan2(rise, run))
    cz = (eave_z + ridge_h) * 0.5
    k.box((0, -run * 0.5, cz), (w + 2 * ov, slope, thick), mat, rot_x(ang))
    k.box((0, run * 0.5, cz), (w + 2 * ov, slope, thick), mat, rot_x(-ang))
    k.box((0, 0, ridge_h + 0.02), (w + 2 * ov + 0.08, 0.16, 0.10), DARK)
    return ang, slope


def gable_ends(k, w, d, wall_top, ridge_h, mat, thick=0.14):
    for sx in (-1, 1):
        cx = sx * w * 0.5
        k.prism_x([(-d * 0.5, wall_top), (d * 0.5, wall_top), (0, ridge_h - 0.04)],
                  cx - thick * 0.5, cx + thick * 0.5, mat)


def window_glass(k, y, x0, x1, z0, z1):
    """Тёмная рама + стекло в оконном проёме фасада y (фасад -Y)."""
    cx, cz = (x0 + x1) * 0.5, (z0 + z1) * 0.5
    k.box((cx, y - 0.02, cz), (x1 - x0 + 0.16, 0.07, z1 - z0 + 0.16), DARK)
    k.box((cx, y - 0.06, cz), (x1 - x0, 0.035, z1 - z0), GLASS)


# ---------------------------------------------------------------- WORKSHOP 8x6

def build_workshop():
    name = "PM_FRM_PT_WORKSHOP_8X6"
    coll = new_collection(name)
    k = Kit(coll)
    w, d = 8.0, 6.0
    wt, ridge = 2.74, 3.90          # верх стен / конёк
    yf, yb = -d * 0.5, d * 0.5
    concrete_feet(k, w, d)
    floor_plate(k, w, d)
    corner_posts(k, w, d, FLOOR_TOP, wt)
    # фасад: дверь x[-2,-1] z[.14,2.24], окна [0.5,1.9] и [2.3,3.7] z[1.3,2.3]
    wall_y(k, yf, [
        (-4.0, -2.0, FLOOR_TOP, wt),
        (-2.0, -1.0, 2.24, wt),
        (-1.0, 0.5, FLOOR_TOP, wt),
        (0.5, 1.9, FLOOR_TOP, 1.30),
        (0.5, 1.9, 2.30, wt),
        (1.9, 2.3, FLOOR_TOP, wt),
        (2.3, 3.7, FLOOR_TOP, 1.30),
        (2.3, 3.7, 2.30, wt),
        (3.7, 4.0, FLOOR_TOP, wt),
    ], TEAL)
    wall_y(k, yb, [( -4.0, 4.0, FLOOR_TOP, wt)], TEAL)
    wall_x(k, -w * 0.5, [(-3.0, 3.0, FLOOR_TOP, wt)], TEAL)
    wall_x(k, w * 0.5, [(-3.0, 3.0, FLOOR_TOP, wt)], TEAL)
    window_glass(k, yf, 0.5, 1.9, 1.30, 2.30)
    window_glass(k, yf, 2.3, 3.7, 1.30, 2.30)
    # рама двери + верхний/нижний рельсы
    k.box((-1.5, yf - 0.02, 2.32), (1.18, 0.12, 0.16), DARK)
    for sx in (-2.0, -1.0):
        k.box((sx, yf - 0.02, FLOOR_TOP + 1.05), (0.12, 0.12, 2.10), DARK)
    for yy in (yf, yb):
        k.box((0, yy, wt - 0.07), (w, 0.16, 0.14), DARK)
    lantern(k, -2.38, yf, 2.42)
    gable_ends(k, w, d, wt, ridge, TEAL)
    gable_roof(k, w, d, wt, ridge, DARK, ov=0.30)
    body = k.finish("Body")
    doors = door_leaf(coll, (-1.97, yf - 0.10, 0.16), 0.97, 2.07, TEAL)
    objs = body + doors
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- GREENHOUSE 12x8

def build_greenhouse():
    name = "PM_FRM_PT_GREENHOUSE_12X8"
    coll = new_collection(name)
    k = Kit(coll)
    w, d = 12.0, 8.0
    wt, ridge = 2.54, 3.70
    yf, yb = -d * 0.5, d * 0.5
    concrete_feet(k, w, d)
    floor_plate(k, w, d)
    # стеклянные стены на всю высоту (дверь по центру фасада x[-0.5,0.5] z[.14,2.24])
    wall_y(k, yf, [(-6.0, -0.5, FLOOR_TOP, wt), (0.5, 6.0, FLOOR_TOP, wt),
                   (-0.5, 0.5, 2.24, wt)], GLASS, thick=0.045)
    wall_y(k, yb, [(-6.0, 6.0, FLOOR_TOP, wt)], GLASS, thick=0.045)
    wall_x(k, -w * 0.5, [(-4.0, 4.0, FLOOR_TOP, wt)], GLASS, thick=0.045)
    wall_x(k, w * 0.5, [(-4.0, 4.0, FLOOR_TOP, wt)], GLASS, thick=0.045)
    # каркас: стойки + горизонтальные балки
    for x in (-6.0, -3.0, 0.0, 3.0, 6.0):
        for yy in (yf, yb):
            k.box((x, yy, (FLOOR_TOP + wt) * 0.5), (0.13, 0.13, wt - FLOOR_TOP), STEEL)
    for yy in (-2.0, 0.0, 2.0):
        for xx in (-w * 0.5, w * 0.5):
            k.box((xx, yy, (FLOOR_TOP + wt) * 0.5), (0.13, 0.13, wt - FLOOR_TOP), STEEL)
    for yy in (yf, yb):
        for zz in (1.34, wt - 0.07):
            k.box((0, yy, zz), (w, 0.10, 0.12), STEEL)
    for xx in (-w * 0.5, w * 0.5):
        for zz in (1.34, wt - 0.07):
            k.box((xx, 0, zz), (0.10, d, 0.12), STEEL)
    corner_posts(k, w, d, FLOOR_TOP, wt, mat=STEEL, size=0.15)
    # стропильная стеклянная крыша + рёбра
    gable_ends(k, w, d, wt, ridge, GLASS, thick=0.045)
    gable_roof(k, w, d, wt, ridge, GLASS, ov=0.25, thick=0.045)
    for x in (-4.0, 0.0, 4.0):
        k.tube((x, yf + 0.06, wt - 0.02), (x, 0, ridge - 0.03), 0.045, STEEL, 6)
        k.tube((x, yb - 0.06, wt - 0.02), (x, 0, ridge - 0.03), 0.045, STEEL, 6)
    # интерьер: 2 стола с рассадой + 2 грунтовые грядки у стен
    for tx in (-3.0, 3.0):
        k.box((tx, 0, 0.95), (3.6, 1.0, 0.08), PLATE)
        for sx in (-1.65, 1.65):
            for sy in (-0.38, 0.38):
                k.box((tx + sx, sy, 0.52), (0.09, 0.09, 0.82), STEEL)
        for i in range(5):
            k.cylinder((tx - 1.4 + i * 0.7, 0, 1.12), 0.16, 0.26, FOLIAGE, "Z", 8)
    for gy in (-3.15, 3.15):
        k.box((0, gy, 0.36), (10.0, 1.0, 0.44), WOOD_D)
        k.box((0, gy, 0.60), (10.0, 1.06, 0.06), WOOD)
        for i in range(6):
            k.cylinder((-4.2 + i * 1.68, gy, 0.78), 0.30, 0.30, FOLIAGE, "Z", 8)
    lantern(k, -0.85, yf, 2.35)
    body = k.finish("Body")
    doors = door_leaf(coll, (-0.48, yf - 0.08, 0.16), 0.96, 2.07, STEEL, glass=True)
    objs = body + doors
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- SAWMILL 12x8 (открытый)

def build_sawmill():
    name = "PM_FRM_PT_SAWMILL_12X8"
    coll = new_collection(name)
    k = Kit(coll)
    w, d = 12.0, 8.0
    wt, ridge = 2.74, 3.80
    yf, yb = -d * 0.5, d * 0.5
    concrete_feet(k, w, d)
    floor_plate(k, w, d)
    wall_y(k, yb, [(-6.0, 6.0, FLOOR_TOP, wt)], TEAL)
    wall_x(k, -w * 0.5, [(-4.0, 4.0, FLOOR_TOP, 1.34)], TEAL)
    wall_x(k, w * 0.5, [(-4.0, 4.0, FLOOR_TOP, 1.34)], TEAL)
    for px in (-6.0, -2.0, 2.0, 6.0):
        k.box((px, yf, FLOOR_TOP + 1.30), (0.17, 0.17, 2.60), DARK)
    corner_posts(k, w, d, FLOOR_TOP, wt, size=0.17)
    k.box((0, yf, wt - 0.12), (w, 0.15, 0.18), DARK)      # передняя балка
    k.box((0, yb, wt - 0.12), (w, 0.15, 0.18), DARK)
    for sx in (-1, 1):                                     # торцевые стропила
        k.tube((sx * 6.0, yf, wt - 0.05), (sx * 6.0, 0, ridge - 0.02), 0.06, DARK, 6)
        k.tube((sx * 6.0, yb, wt - 0.05), (sx * 6.0, 0, ridge - 0.02), 0.06, DARK, 6)
    gable_roof(k, w, d, wt, ridge, DARK, ov=0.40)
    body = k.finish("Body")
    export_fbx(name, body)
    return body


# ---------------------------------------------------------------- ORCHARD_DOME Ø9

def build_orchard_dome():
    name = "PM_FRM_PT_ORCHARD_DOME"
    coll = new_collection(name)
    k = Kit(coll)
    r_base, z_wall0, z_wall1 = 4.5, FLOOR_TOP, 1.04
    z_hub, r_hub = 4.20, 0.60

    def prof(theta, t):
        r = r_base + (r_hub - r_base) * t + math.sin(t * PI) * 0.35
        return (r * math.cos(theta), r * math.sin(theta),
                z_wall1 + (z_hub - z_wall1) * t)

    floor_disk = k.disk((0, 0), 4.5, 0.0, FLOOR_TOP, PLATE, 24)
    # кольцевая стена: хордовые панели (22.5°; у двери 7.5°), пропуск сектора двери (-Y)
    breaks = set(i * 22.5 for i in range(16))
    for j in range(7):
        breaks.add(247.5 + j * 7.5)
    breaks = sorted(breaks)
    for i in range(len(breaks)):
        d0 = breaks[i]
        d1 = breaks[(i + 1) % len(breaks)] + (360.0 if i == len(breaks) - 1 else 0.0)
        if d0 >= 262.5 and d1 <= 277.5 + 0.01:
            continue
        a0, a1 = math.radians(d0), math.radians(d1)
        p0 = (r_base * math.cos(a0), r_base * math.sin(a0))
        p1 = (r_base * math.cos(a1), r_base * math.sin(a1))
        k.panel(p0, p1, z_wall0, z_wall1 - z_wall0, 0.14, TEAL)
    k.ring((0, 0), r_base - 0.10, r_base + 0.10, z_wall1 - 0.03, z_wall1 + 0.09, STEEL, 24)
    # 12 рёбер + 3 яруса стеклянных хордовых панелей + ступица и вент. колпак
    bands = [(0.02, 0.35), (0.37, 0.68), (0.70, 0.98)]
    for i in range(12):
        th = TAU * i / 12
        pts = [prof(th, t) for t in (0.0, 0.34, 0.67, 1.0)]
        for a, b in zip(pts, pts[1:]):
            k.tube(a, b, 0.060, STEEL, 6)
    for i in range(12):
        th0, th1 = TAU * i / 12, TAU * (i + 1) / 12
        for t0, t1 in bands:
            k.quad_panel((prof(th0, t0), prof(th1, t0), prof(th1, t1), prof(th0, t1)),
                         0.04, GLASS)
    k.ring((0, 0), r_hub - 0.18, r_hub + 0.18, z_hub - 0.14, z_hub + 0.06, STEEL, 12)
    k.cylinder((0, 0, z_hub + 0.32), 0.62, 0.38, DARK, "Z", 12)
    k.disk((0, 0), 0.82, z_hub + 0.50, z_hub + 0.58, DARK, 12)
    # интерьер: почвенный диск + оросительное кольцо на стойках
    k.disk((0, 0), 4.2, FLOOR_TOP, FLOOR_TOP + 0.15, WOOD_D, 24)
    k.ring((0, 0), 2.42, 2.58, 0.44, 0.56, STEEL, 24)
    for i in range(6):
        a = TAU * i / 6 + 0.26
        px, py = 2.5 * math.cos(a), 2.5 * math.sin(a)
        k.box((px, py, 0.40), (0.08, 0.08, 0.22), STEEL)
    k.tube((0, 0, FLOOR_TOP + 0.15), (0, 0, 0.50), 0.05, STEEL, 6)
    k.tube((0, 0, 0.50), (2.5, 0, 0.50), 0.045, STEEL, 6)
    body = k.finish("Body")
    doors = door_leaf(coll, (-0.50, -4.46, FLOOR_TOP + 0.02), 0.98, 1.98, TEAL)
    objs = body + doors
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- BARN 12x8

def build_barn():
    name = "PM_FRM_PT_BARN_12X8"
    coll = new_collection(name)
    k = Kit(coll)
    w, d = 12.0, 8.0
    wt, ridge = 2.74, 4.10
    yf, yb = -d * 0.5, d * 0.5
    concrete_feet(k, w, d)
    floor_plate(k, w, d)
    corner_posts(k, w, d, FLOOR_TOP, wt, mat=WOOD_D, size=0.20)
    # фасад: большие ворота x[-2.4,0] z[.14,2.54], персонал x[2.525,3.475] z[.14,2.24]
    wall_y(k, yf, [
        (-6.0, -2.4, FLOOR_TOP, wt),
        (-2.4, 0.0, 2.54, wt),
        (0.0, 2.525, FLOOR_TOP, wt),
        (2.525, 3.475, 2.24, wt),
        (3.475, 6.0, FLOOR_TOP, wt),
    ], WOOD)
    wall_y(k, yb, [(-6.0, 6.0, FLOOR_TOP, wt)], WOOD)
    # боковые стены с окнами y[-0.8,0.8] z[1.3,2.3]
    side_segs = [(-4.0, -0.8, FLOOR_TOP, wt), (0.8, 4.0, FLOOR_TOP, wt),
                 (-0.8, 0.8, FLOOR_TOP, 1.30), (-0.8, 0.8, 2.30, wt)]
    wall_x(k, -w * 0.5, side_segs, WOOD)
    wall_x(k, w * 0.5, side_segs, WOOD)
    for sx in (-1, 1):
        k.box((sx * w * 0.5 + sx * 0.06, 0, 1.80), (0.04, 1.76, 1.16), DARK)
        k.box((sx * w * 0.5 + sx * 0.10, 0, 1.80), (0.035, 1.60, 1.00), GLASS)
    # дощатые планки (баттены) на фасаде/задней стене вне проёмов
    for bx_i in range(15):
        bx = -5.7 + bx_i * 0.8
        if -2.5 < bx < 0.1 or 2.4 < bx < 3.6:
            continue
        k.box((bx, yf - 0.09, (FLOOR_TOP + wt) * 0.5), (0.09, 0.05, wt - FLOOR_TOP), WOOD_D)
    for bx_i in range(15):
        bx = -5.7 + bx_i * 0.8
        k.box((bx, yb + 0.09, (FLOOR_TOP + wt) * 0.5), (0.09, 0.05, wt - FLOOR_TOP), WOOD_D)
    lantern(k, 3.85, yf, 2.35)
    gable_ends(k, w, d, wt, ridge, WOOD)
    gable_roof(k, w, d, wt, ridge, DARK, ov=0.35)
    # интерьер: сеновал (мезонин) задней половины + балки + стойки
    k.box((0, 2.4, 2.60), (11.7, 3.2, 0.12), PLATE)
    for bx in (-4.0, 0.0, 4.0):
        k.box((bx, 2.4, 2.44), (0.18, 3.2, 0.20), WOOD_D)
    for px in (-5.0, 0.0, 5.0):
        k.box((px, 0.85, FLOOR_TOP + 1.20), (0.14, 0.14, 2.40), WOOD_D)
    # лестница к сеновалу вдоль правой стены: 7 ступеней снизу y=-1.9 кверху y=+0.9
    for i in range(7):
        sz = FLOOR_TOP + (i + 0.5) * (2.46 / 7.0)
        k.box((5.35, -1.9 + i * 0.44, sz - 0.06), (1.0, 0.46, 0.12), WOOD)
    k.beam((5.35, -2.15, 0.25), (5.35, 0.95, 2.45), 0.10, 0.24, WOOD_D, up=(1, 0, 0))
    # стойла у задней стены: 3 перегородки + перила
    for px in (-4.0, -1.3, 1.3, 4.0):
        k.box((px, 3.35, FLOOR_TOP + 0.75), (0.08, 1.3, 1.50), WOOD_D)
    k.box((-0.0, 2.72, 1.05), (10.5, 0.08, 0.12), WOOD_D)
    k.box((-0.0, 2.72, 0.62), (10.5, 0.06, 0.09), WOOD)
    body = k.finish("Body")
    leaf_big_l = door_leaf(coll, (-2.38, yf - 0.10, 0.16), 1.17, 2.37, WOOD)
    leaf_big_r = door_leaf(coll, (-0.02, yf - 0.10, 0.16), 1.17, 2.37, WOOD, dirx=-1)
    leaf_pers = door_leaf(coll, (2.55, yf - 0.10, 0.16), 0.92, 2.07, WOOD)
    objs = body + leaf_big_l + leaf_big_r + leaf_pers
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- COOP 6x4

def build_coop():
    name = "PM_FRM_PT_COOP_6X4"
    coll = new_collection(name)
    k = Kit(coll)
    w, d = 6.0, 4.0
    yf, yb = -d * 0.5, d * 0.5
    front_top, back_top = 2.88, 2.38
    floor_plate(k, w, d)
    concrete_feet(k, w, d)
    # фасад: низкая дверь x[-0.4,0.4] z[.14,1.74]
    wall_y(k, yf, [
        (-3.0, -0.4, FLOOR_TOP, front_top),
        (0.4, 3.0, FLOOR_TOP, front_top),
        (-0.4, 0.4, 1.74, front_top),
    ], WOOD)
    wall_y(k, yb, [(-3.0, 3.0, FLOOR_TOP, back_top)], WOOD)
    for sx in (-1, 1):
        k.prism_x([(yf, FLOOR_TOP), (yb, FLOOR_TOP), (yb, back_top), (yf, front_top)],
                  sx * w * 0.5 - 0.07, sx * w * 0.5 + 0.07, WOOD)
    corner_posts(k, w, d, FLOOR_TOP, back_top, mat=WOOD_D, size=0.16)
    # односкатная крыша: передний край выше
    slope_len = math.hypot(d + 0.70, 0.60)
    k.box((0, 0, 2.65), (w + 0.70, slope_len, 0.08), DARK, rot_x(-7.3))
    k.box((0, yf - 0.30, 2.86), (w + 0.70, 0.10, 0.16), WOOD_D)
    k.box((0, yb + 0.30, 2.32), (w + 0.70, 0.10, 0.16), WOOD_D)
    # пандус к двери
    k.box((0, yf - 0.62, 0.10), (1.0, 1.30, 0.08), PLATE, rot_x(5.7))
    # боковое стеклянное окно (накладная панель на правой стене)
    k.box((w * 0.5 + 0.05, 0, 1.80), (0.05, 1.20, 0.80), DARK)
    k.box((w * 0.5 + 0.09, 0, 1.80), (0.035, 1.05, 0.68), GLASS)
    # интерьер: 2 насеста + ряд гнёзд у задней стены
    for ry in (-0.9, 0.9):
        k.tube((-2.5, ry, 1.30), (2.5, ry, 1.30), 0.045, WOOD_D, 6)
        for sx in (-2.5, 2.5):
            k.box((sx, ry, 0.72), (0.08, 0.08, 1.16), WOOD_D)
    for i in range(4):
        nx = -1.8 + i * 1.2
        k.box((nx, 1.62, FLOOR_TOP + 0.28), (0.55, 0.55, 0.55), WOOD)
        k.box((nx, 1.32, FLOOR_TOP + 0.30), (0.34, 0.04, 0.30), RUBBER)
    lantern(k, 0.72, yf, 2.05)
    body = k.finish("Body")
    doors = door_leaf(coll, (-0.38, yf - 0.10, 0.16), 0.76, 1.56, WOOD, t=0.06)
    objs = body + doors
    export_fbx(name, objs)
    return objs


# ---------------------------------------------------------------- APIARY_SHED 6x4 (павильон)

def build_apiary():
    name = "PM_FRM_PT_APIARY_SHED_6X4"
    coll = new_collection(name)
    k = Kit(coll)
    w, d = 6.0, 4.0
    wt, ridge = 2.34, 3.00
    yf, yb = -d * 0.5, d * 0.5
    floor_plate(k, w, d)
    concrete_feet(k, w, d)
    wall_y(k, yb, [(-3.0, 3.0, FLOOR_TOP, wt)], TEAL)
    wall_x(k, -w * 0.5, [(-2.0, 2.0, FLOOR_TOP, wt)], TEAL)
    wall_x(k, w * 0.5, [(-2.0, 2.0, FLOOR_TOP, wt)], TEAL)
    for px in (-3.0, -1.0, 1.0, 3.0):
        k.box((px, yf, FLOOR_TOP + 1.10), (0.15, 0.15, 2.20), DARK)
    k.box((0, yf, wt - 0.08), (w, 0.14, 0.16), DARK)
    k.box((0, yb, wt - 0.08), (w, 0.14, 0.16), DARK)
    gable_roof(k, w, d, wt, ridge, DARK, ov=0.30, thick=0.07)
    # интерьер: верстак + полка с банками на задней стене
    k.box((0, 1.45, 0.94), (2.4, 0.70, 0.08), WOOD)
    for sx in (-1.05, 1.05):
        for sy in (1.18, 1.72):
            k.box((sx, sy, 0.52), (0.09, 0.09, 0.76), DARK)
    k.box((0, 1.80, 1.70), (3.0, 0.28, 0.05), STEEL)
    for bx in (-1.3, 0.0, 1.3):
        k.box((bx, 1.88, 1.56), (0.06, 0.12, 0.24), DARK)
    for i in range(5):
        jx = -1.0 + i * 0.5
        k.cylinder((jx, 1.80, 1.815), 0.09, 0.18, GLASS, "Z", 10)
        k.cylinder((jx, 1.80, 1.925), 0.097, 0.04, SAFETY, "Z", 10)
    body = k.finish("Body")
    export_fbx(name, body)
    return body


# ---------------------------------------------------------------- COOPERAGE 8x6 (навес)

def build_cooperage():
    name = "PM_FRM_PT_COOPERAGE_8X6"
    coll = new_collection(name)
    k = Kit(coll)
    w, d = 8.0, 6.0
    wt, ridge = 2.74, 3.90
    yf, yb = -d * 0.5, d * 0.5
    floor_plate(k, w, d)
    concrete_feet(k, w, d)
    corner_posts(k, w, d, FLOOR_TOP, wt, size=0.18)
    wall_y(k, yb, [(-4.0, 4.0, FLOOR_TOP, 1.24)], TEAL)
    k.box((0, yf, wt - 0.09), (w, 0.15, 0.18), DARK)
    k.box((0, yb, wt - 0.09), (w, 0.15, 0.18), DARK)
    for sx in (-1, 1):
        k.box((sx * w * 0.5, 0, wt - 0.09), (0.15, d, 0.18), DARK)
    gable_roof(k, w, d, wt, ridge, DARK, ov=0.35)
    body = k.finish("Body")
    export_fbx(name, body)
    return body


# ================================================================ PROPS

def _finish_export(coll, k, name):
    body = k.finish("Body")
    export_fbx(name, body)
    return body


def build_fence():
    name = "PM_FRM_PROP_FENCE_4M"
    coll = new_collection(name)
    k = Kit(coll)
    for px in (-2.0, 0.0, 2.0):
        k.box((px, 0, 0.55), (0.12, 0.12, 1.10), WOOD)
        k.box((px, 0, 1.13), (0.18, 0.18, 0.06), WOOD_D)
    for rz in (0.85, 0.45):
        k.box((0, 0, rz), (4.0, 0.06, 0.14), WOOD)
    k.beam((-1.85, 0.07, 0.18), (-0.15, 0.07, 0.98), 0.11, 0.05, WOOD_D, up=(0, 1, 0))
    return _finish_export(coll, k, name)


def build_gate():
    name = "PM_FRM_PROP_GATE_4M"
    coll = new_collection(name)
    k = Kit(coll)
    for px in (-2.0, 2.0):
        k.box((px, 0, 0.625), (0.20, 0.20, 1.25), WOOD_D)
        k.box((px, 0, 1.29), (0.28, 0.28, 0.07), DARK)
    for sx in (-1, 1):  # боковые секции к воротам (проём 2 м по центру)
        cx = sx * 1.5
        for rz in (0.85, 0.45):
            k.box((cx, 0, rz), (1.0, 0.06, 0.14), WOOD)
        k.box((sx * 1.0, 0, 0.55), (0.12, 0.12, 1.10), WOOD)
    # створка: рама + диагональ
    for rz in (1.05, 0.20):
        k.box((0, 0, rz), (2.0, 0.06, 0.12), WOOD)
    for px in (-0.95, 0.95):
        k.box((px, 0, 0.625), (0.10, 0.08, 0.97), WOOD_D)
    k.beam((-0.90, 0.06, 0.24), (0.90, 0.06, 1.01), 0.10, 0.05, WOOD_D, up=(0, 1, 0))
    k.box((0.82, -0.08, 0.65), (0.16, 0.06, 0.08), DARK)
    return _finish_export(coll, k, name)


def _bed(k, flowers=False):
    k.box((0, 0, 0.20), (5.76, 1.76, 0.40), WOOD_D)            # грунт/корпус
    for sy in (-0.97, 0.97):
        k.box((0, sy, 0.24), (6.0, 0.12, 0.48), WOOD)
    for sx in (-2.97, 2.97):
        k.box((sx, 0, 0.24), (0.12, 2.0, 0.48), WOOD)
    for i in range(6):
        mx = -2.5 + i * 1.0
        k.cylinder((mx, 0, 0.55), 0.38, 0.35, FOLIAGE, "Z", 8)
        if flowers:
            for j, (ox, oy) in enumerate(((-0.16, 0.10), (0.12, -0.12), (0.0, 0.20))):
                fm = SAFETY if (i + j) % 2 == 0 else BORDEAUX
                k.cylinder((mx + ox, oy, 0.78), 0.06, 0.12, fm, "Z", 6)


def build_cropbed():
    name = "PM_FRM_PROP_CROPBED_2X6"
    coll = new_collection(name)
    k = Kit(coll)
    _bed(k)
    return _finish_export(coll, k, name)


def build_flowerbed():
    name = "PM_FRM_PROP_FLOWERBED_2X6"
    coll = new_collection(name)
    k = Kit(coll)
    _bed(k, flowers=True)
    return _finish_export(coll, k, name)


def build_tree_pine():
    name = "PM_FRM_PROP_TREE_PINE"
    coll = new_collection(name)
    k = Kit(coll)
    k.tube((0, 0, 0), (0, 0, 2.0), 0.17, BARK, 8)
    k.cone((0, 0), 1.60, 1.10, 0.50, 2.60, FOLIAGE, 10)
    k.cone((0, 0), 1.20, 2.20, 0.38, 3.60, FOLIAGE, 10)
    k.cone((0, 0), 0.80, 3.20, 0.04, 5.40, FOLIAGE, 10)
    return _finish_export(coll, k, name)


def build_tree_oak():
    name = "PM_FRM_PROP_TREE_OAK"
    coll = new_collection(name)
    k = Kit(coll)
    k.tube((0, 0, 0), (0, 0, 2.2), 0.28, BARK, 10)
    k.tube((0, 0, 2.0), (1.15, 0.45, 3.25), 0.12, BARK, 8)
    k.tube((0, 0, 2.05), (-1.05, -0.55, 3.20), 0.12, BARK, 8)
    k.tube((0, 0, 2.10), (0.15, -1.15, 3.30), 0.11, BARK, 8)
    k.cylinder((0.85, 0.45, 3.75), 1.35, 1.0, FOLIAGE, "Z", 10)
    k.cylinder((-0.85, -0.45, 3.70), 1.25, 1.0, FOLIAGE, "Z", 10)
    k.cylinder((0.10, -0.95, 3.90), 1.15, 0.9, FOLIAGE, "Z", 10)
    k.cylinder((0.0, 0.55, 4.15), 1.45, 1.0, FOLIAGE, "Z", 10)
    return _finish_export(coll, k, name)


def build_tree_fruit():
    name = "PM_FRM_PROP_TREE_FRUIT"
    coll = new_collection(name)
    k = Kit(coll)
    k.tube((0, 0, 0), (0, 0, 1.6), 0.14, BARK, 8)
    k.tube((0, 0, 1.45), (0.55, 0.30, 2.25), 0.07, BARK, 6)
    k.tube((0, 0, 1.45), (-0.50, -0.30, 2.20), 0.07, BARK, 6)
    k.cylinder((0, 0, 2.90), 1.30, 1.40, FOLIAGE, "Z", 10)
    for i in range(8):
        a = TAU * i / 8 + 0.2
        k.cylinder((1.18 * math.cos(a), 1.18 * math.sin(a), 2.48), 0.07, 0.12, SAFETY, "Z", 6)
    return _finish_export(coll, k, name)


def build_hive():
    name = "PM_FRM_PROP_HIVE"
    coll = new_collection(name)
    k = Kit(coll)
    for sx in (-0.25, 0.25):
        for sy in (-0.19, 0.19):
            k.box((sx, sy, 0.15), (0.08, 0.08, 0.30), WOOD_D)
    k.box((0, 0, 0.575), (0.62, 0.52, 0.55), WOOD)
    k.box((0, 0, 0.42), (0.64, 0.54, 0.05), WOOD_D)
    k.box((0, 0, 0.895), (0.74, 0.64, 0.08), DARK)
    k.box((0, -0.27, 0.40), (0.30, 0.03, 0.08), RUBBER)
    return _finish_export(coll, k, name)


def build_logpile():
    name = "PM_FRM_PROP_LOGPILE"
    coll = new_collection(name)
    k = Kit(coll)
    for ly in (-0.44, 0.0, 0.44):
        k.cylinder((0, ly, 0.22), 0.22, 2.6, BARK, "X", 10)
    for ly in (-0.22, 0.22):
        k.cylinder((0, ly, 0.60), 0.22, 2.6, BARK, "X", 10)
    k.cylinder((0, 0, 0.98), 0.22, 2.6, BARK, "X", 10)
    for sx in (-0.85, 0.85):
        k.box((sx, 0, 1.24), (0.08, 1.40, 0.05), DARK)
        for sy in (-0.68, 0.68):
            k.box((sx, sy, 0.62), (0.08, 0.05, 1.24), DARK)
    return _finish_export(coll, k, name)


def build_haybale():
    name = "PM_FRM_PROP_HAYBALE"
    coll = new_collection(name)
    k = Kit(coll)
    k.cylinder((0, 0, 0.575), 0.55, 1.2, CANVAS, "X", 12)
    for sx in (-0.35, 0.35):
        k.cylinder((sx, 0, 0.575), 0.575, 0.08, DARK, "X", 12)
    return _finish_export(coll, k, name)


def build_sawmill_frame():
    name = "PM_FRM_PROP_SAWMILL_FRAME"
    coll = new_collection(name)
    k = Kit(coll)
    for sx in (-1.0, 1.0):
        for sy in (-0.40, 0.40):
            k.box((sx, sy, 0.405), (0.12, 0.12, 0.81), DARK)
    k.box((0, 0, 0.85), (2.2, 1.0, 0.08), PLATE)
    for sx in (-1.0, 1.0):  # стойки портала пилы
        k.box((sx, -0.42, 0.75), (0.10, 0.10, 1.50), DARK)
    k.box((0, -0.42, 1.48), (2.2, 0.12, 0.12), DARK)
    k.cylinder((0.35, -0.10, 1.12), 0.45, 0.04, STEEL, "Y", 16)   # диск-пила
    k.box((0.35, -0.10, 1.12), (0.14, 0.10, 0.14), RUST)
    k.box((-1.45, 0, 0.35), (0.60, 0.60, 0.70), RUST)             # мотор
    k.box((-1.45, 0, 0.78), (0.44, 0.44, 0.16), DARK)
    k.beam((-1.70, 0.48, 1.42), (1.70, 0.48, 1.42), 0.10, 0.10, WOOD, up=(0, 0, 1))
    for sx in (-1.65, 1.65):
        k.box((sx, 0.48, 0.71), (0.10, 0.10, 1.42), WOOD_D)
    return _finish_export(coll, k, name)


def build_loom():
    name = "PM_FRM_PROP_LOOM"
    coll = new_collection(name)
    k = Kit(coll)
    for sx in (-1.1, 1.1):
        k.box((sx, 0, 0.85), (0.12, 0.12, 1.70), WOOD)
        k.box((sx, 0, 0.05), (0.14, 0.75, 0.10), WOOD_D)
    k.box((0, 0, 1.63), (2.32, 0.13, 0.15), WOOD)
    k.box((0, 0, 0.25), (2.32, 0.11, 0.16), WOOD)
    k.cylinder((0, 0, 1.50), 0.06, 2.2, WOOD_D, "X", 8)
    k.box((0, 0, 0.95), (2.0, 0.035, 1.12), CANVAS)
    for ty in (-0.26, 0.26):
        k.box((0, ty, 0.12), (1.8, 0.18, 0.06), DARK)
    return _finish_export(coll, k, name)


def build_bakery_oven():
    name = "PM_FRM_PROP_BAKERY_OVEN"
    coll = new_collection(name)
    k = Kit(coll)
    k.box((0, 0, 1.10), (2.4, 1.6, 2.2), CONCRETE)
    k.box((0, 0, 2.22), (2.55, 1.75, 0.08), PLATE)
    k.box((0, -0.83, 0.72), (0.92, 0.06, 1.05), RUBBER)          # топка (прямоугольник)
    k.cylinder((0, -0.83, 1.245), 0.46, 0.06, RUBBER, "Y", 12)  # арка (полудиск визуально)
    k.box((0, -1.02, 0.20), (1.4, 0.45, 0.10), PLATE)            # hearth
    k.cylinder((0.62, 0.32, 2.60), 0.28, 0.80, CONCRETE, "Z", 10)
    k.box((0.62, 0.32, 3.04), (0.82, 0.82, 0.08), RUST)
    k.box((0.92, -0.86, 0.42), (0.62, 0.22, 0.84), WOOD_D)       # ниша дров спереди
    k.box((0.92, -0.99, 0.42), (0.46, 0.04, 0.62), RUBBER)
    for lx in (-0.75, 0.75):
        k.tube((lx, -0.85, 0.30), (lx, -0.85, 1.55), 0.030, STEEL, 6)
    return _finish_export(coll, k, name)


def build_dairy_boxes():
    name = "PM_FRM_PROP_DAIRY_BOXES"
    coll = new_collection(name)
    k = Kit(coll)
    k.box((0, 0, 0.05), (2.7, 0.85, 0.10), PLATE)
    for bx in (-0.87, 0.0, 0.87):
        k.box((bx, 0, 0.55), (0.80, 0.70, 0.90), STEEL)
        k.box((bx, 0, 1.035), (0.86, 0.76, 0.07), DARK)
        k.box((bx, -0.38, 0.82), (0.34, 0.05, 0.07), DARK)
    return _finish_export(coll, k, name)


def build_workbench():
    name = "PM_FRM_PROP_WORKBENCH"
    coll = new_collection(name)
    k = Kit(coll)
    k.box((0, 0, 0.945), (2.4, 0.80, 0.09), WOOD)
    for sx in (-1.05, 1.05):
        for sy in (-0.30, 0.30):
            k.box((sx, sy, 0.45), (0.10, 0.10, 0.90), DARK)
    k.box((0, 0, 0.30), (2.2, 0.68, 0.05), PLATE)
    k.box((-0.92, -0.24, 1.115), (0.30, 0.26, 0.25), RUST)       # тиски
    k.box((-0.92, -0.42, 1.05), (0.20, 0.10, 0.08), DARK)
    k.tube((-1.10, -0.48, 1.05), (-0.74, -0.48, 1.05), 0.022, STEEL, 6)
    k.box((0.55, 0.10, 1.03), (0.5, 0.3, 0.08), WOOD_D)
    return _finish_export(coll, k, name)


def build_drying_rack():
    name = "PM_FRM_PROP_DRYING_RACK"
    coll = new_collection(name)
    k = Kit(coll)
    k.box((0, -0.375, 0.67), (3.0, 1.50, 0.045), CANVAS, rot_x(60))
    k.box((0, 0.375, 0.67), (3.0, 1.50, 0.045), CANVAS, rot_x(-60))
    k.tube((-1.55, 0, 1.28), (1.55, 0, 1.28), 0.04, WOOD_D, 6)
    for sx in (-1.40, 1.40):
        k.box((sx, 0, 0.05), (0.09, 1.65, 0.09), WOOD_D)
        k.tube((sx, -0.75, 0.05), (sx, 0, 1.30), 0.035, WOOD_D, 6)
        k.tube((sx, 0.75, 0.05), (sx, 0, 1.30), 0.035, WOOD_D, 6)
    for i in range(5):
        k.cylinder((-1.2 + i * 0.6, 0, 1.06), 0.09, 0.36, FOLIAGE, "Z", 8)
    return _finish_export(coll, k, name)


def _crate(k, w=0.85, d=0.55, h=0.40):
    k.box((0, 0, 0.025), (w, d, 0.05), WOOD)
    for sy in (-1, 1):
        k.box((0, sy * (d * 0.5 - 0.025), 0.05 + h * 0.5), (w, 0.05, h), WOOD)
    for sx in (-1, 1):
        k.box((sx * (w * 0.5 - 0.025), 0, 0.05 + h * 0.5), (0.05, d - 0.10, h), WOOD)
    rim_z = 0.05 + h + 0.01
    for sy in (-1, 1):
        k.box((0, sy * (d * 0.5 - 0.02), rim_z), (w + 0.04, 0.10, 0.04), WOOD_D)
    for sx in (-1, 1):
        k.box((sx * (w * 0.5 - 0.02), 0, rim_z), (0.10, d + 0.04, 0.04), WOOD_D)


def build_honey_crate():
    name = "PM_FRM_PROP_HONEY_CRATE"
    coll = new_collection(name)
    k = Kit(coll)
    _crate(k)
    for jx in (-0.28, 0.0, 0.28):
        for jy in (-0.12, 0.12):
            k.cylinder((jx, jy, 0.14), 0.09, 0.18, GLASS, "Z", 10)
            k.cylinder((jx, jy, 0.248), 0.097, 0.035, SAFETY, "Z", 10)
    return _finish_export(coll, k, name)


def build_wool_bale():
    name = "PM_FRM_PROP_WOOL_BALE"
    coll = new_collection(name)
    k = Kit(coll)
    k.box((0, 0, 0.30), (1.05, 0.60, 0.60), CREAM)
    for sx in (-0.30, 0.30):
        k.box((sx, 0, 0.325), (0.07, 0.65, 0.65), DARK)
    return _finish_export(coll, k, name)


def build_fruit_crate():
    name = "PM_FRM_PROP_FRUIT_CRATE"
    coll = new_collection(name)
    k = Kit(coll)
    _crate(k)
    for jx in (-0.28, 0.0, 0.28):
        for jy in (-0.12, 0.12):
            k.cylinder((jx, jy, 0.44), 0.11, 0.16, FOLIAGE, "Z", 8)
            k.cylinder((jx + 0.04, jy - 0.03, 0.545), 0.05, 0.05, SAFETY, "Z", 6)
    return _finish_export(coll, k, name)


def build_trough():
    name = "PM_FRM_PROP_TROUGH"
    coll = new_collection(name)
    k = Kit(coll)
    k.box((0, 0, 0.03), (2.0, 0.50, 0.06), WOOD)
    for sy in (-1, 1):
        k.box((0, sy * 0.22, 0.23), (2.0, 0.06, 0.40), WOOD)
    for sx in (-1, 1):
        k.box((sx * 0.97, 0, 0.23), (0.06, 0.50, 0.40), WOOD)
        k.box((sx * 0.90, 0.18, 0.20), (0.09, 0.09, 0.40), WOOD_D)
        k.box((sx * 0.90, -0.18, 0.20), (0.09, 0.09, 0.40), WOOD_D)
    k.box((0, 0, 0.365), (1.86, 0.38, 0.03), PLATE)
    return _finish_export(coll, k, name)


def build_smoker():
    name = "PM_FRM_PROP_SMOKER"
    coll = new_collection(name)
    k = Kit(coll)
    k.box((0, 0, 1.00), (1.2, 1.2, 2.0), WOOD_D)
    k.box((0, -0.63, 0.95), (0.90, 0.05, 1.40), RUBBER)
    k.box((0.28, -0.70, 1.10), (0.26, 0.06, 0.07), STEEL)
    k.box((0, 0, 2.04), (1.42, 1.42, 0.08), DARK)
    k.cylinder((0.30, 0.30, 2.38), 0.18, 0.60, STEEL, "Z", 10)
    k.box((0.30, 0.30, 2.72), (0.50, 0.50, 0.06), RUST)
    for sx in (-0.45, 0.45):
        k.box((sx, -0.63, 0.32), (0.08, 0.05, 0.35), STEEL)
    return _finish_export(coll, k, name)


# ================================================================ colliders (Blender coords)

import json


def _bx(name, center, size, rot=(0, 0, 0)):
    return {"name": name, "center": [round(float(v), 3) for v in center],
            "size": [round(float(v), 3) for v in size],
            "rot_deg": [round(float(v), 2) for v in rot]}


def _door(center, width, height):
    return {"center": [round(float(v), 3) for v in center],
            "width": width, "height": height}


def build_colliders():
    parts = []

    # --- WORKSHOP 8x6 (стены z .14..2.74, конёк 3.9, свес 0.3)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (8, 6, 0.14)),
        _bx("WALL_FRONT_L", (-3.0, -3, 1.44), (2.0, 0.14, 2.6)),
        _bx("WALL_FRONT_LINTEL", (-1.5, -3, 2.49), (1.0, 0.14, 0.5)),
        _bx("WALL_FRONT_MID1", (-0.25, -3, 1.44), (1.5, 0.14, 2.6)),
        _bx("WALL_FRONT_WIN1_SILL", (1.2, -3, 0.72), (1.4, 0.14, 1.16)),
        _bx("WALL_FRONT_WIN1_HEAD", (1.2, -3, 2.52), (1.4, 0.14, 0.44)),
        _bx("WALL_FRONT_MID2", (2.1, -3, 1.44), (0.4, 0.14, 2.6)),
        _bx("WALL_FRONT_WIN2_SILL", (3.0, -3, 0.72), (1.4, 0.14, 1.16)),
        _bx("WALL_FRONT_WIN2_HEAD", (3.0, -3, 2.52), (1.4, 0.14, 0.44)),
        _bx("WALL_FRONT_R", (3.85, -3, 1.44), (0.3, 0.14, 2.6)),
        _bx("WALL_BACK", (0, 3, 1.44), (8, 0.14, 2.6)),
        _bx("WALL_LEFT", (-4, 0, 1.44), (0.14, 6, 2.6)),
        _bx("WALL_RIGHT", (4, 0, 1.44), (0.14, 6, 2.6)),
        _bx("ROOF_FRONT", (0, -1.65, 3.295), (8.6, 3.52, 0.08), (20.14, 0, 0)),
        _bx("ROOF_BACK", (0, 1.65, 3.295), (8.6, 3.52, 0.08), (-20.14, 0, 0)),
        _bx("GABLE_L_LO", (-4, 0, 3.03), (0.14, 4.5, 0.58)),
        _bx("GABLE_L_HI", (-4, 0, 3.61), (0.14, 1.5, 0.58)),
        _bx("GABLE_R_LO", (4, 0, 3.03), (0.14, 4.5, 0.58)),
        _bx("GABLE_R_HI", (4, 0, 3.61), (0.14, 1.5, 0.58)),
    ]
    parts.append({"part": "PM_FRM_PT_WORKSHOP_8X6", "boxes": boxes,
                  "doors": [_door((-1.5, -3, 1.19), 1.0, 2.1)]})

    # --- GREENHOUSE 12x8 (стекло z .14..2.54, конёк 3.7, свес 0.25)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (12, 8, 0.14)),
        _bx("WALL_FRONT_L", (-3.25, -4, 1.34), (5.5, 0.08, 2.4)),
        _bx("WALL_FRONT_R", (3.25, -4, 1.34), (5.5, 0.08, 2.4)),
        _bx("WALL_FRONT_LINTEL", (0, -4, 2.39), (1.0, 0.08, 0.3)),
        _bx("WALL_BACK", (0, 4, 1.34), (12, 0.08, 2.4)),
        _bx("WALL_LEFT", (-6, 0, 1.34), (0.08, 8, 2.4)),
        _bx("WALL_RIGHT", (6, 0, 1.34), (0.08, 8, 2.4)),
        _bx("ROOF_FRONT", (0, -2.125, 3.095), (12.5, 4.42, 0.06), (15.87, 0, 0)),
        _bx("ROOF_BACK", (0, 2.125, 3.095), (12.5, 4.42, 0.06), (-15.87, 0, 0)),
    ]
    parts.append({"part": "PM_FRM_PT_GREENHOUSE_12X8", "boxes": boxes,
                  "doors": [_door((0, -4, 1.19), 1.0, 2.1)]})

    # --- SAWMILL 12x8 (задняя стена 2.6, боковые полустены 1.2, навес)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (12, 8, 0.14)),
        _bx("WALL_BACK", (0, 4, 1.44), (12, 0.14, 2.6)),
        _bx("WALL_LEFT_HALF", (-6, 0, 0.74), (0.14, 8, 1.2)),
        _bx("WALL_RIGHT_HALF", (6, 0, 0.74), (0.14, 8, 1.2)),
        _bx("ROOF_FRONT", (0, -2.2, 3.245), (12.8, 4.54, 0.08), (14.17, 0, 0)),
        _bx("ROOF_BACK", (0, 2.2, 3.245), (12.8, 4.54, 0.08), (-14.17, 0, 0)),
    ]
    for i, px in enumerate((-6, -2, 2, 6)):
        boxes.append(_bx("POST_FRONT_%d" % i, (px, -4, 1.44), (0.17, 0.17, 2.6)))
    parts.append({"part": "PM_FRM_PT_SAWMILL_12X8", "boxes": boxes, "doors": []})

    # --- ORCHARD_DOME Ø9 (кольцо r4.5 z .14..1.04, ступица r0.6 z4.2)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (9, 9, 0.14)),
        _bx("SOIL", (0, 0, 0.215), (8.4, 8.4, 0.15)),
        _bx("HUB", (0, 0, 4.13), (1.56, 1.56, 0.2)),
        _bx("DOME_GLASS_FRONT", (0, -2.4, 2.5), (6.5, 4.0, 0.08), (38, 0, 0)),
        _bx("DOME_GLASS_BACK", (0, 2.4, 2.5), (6.5, 4.0, 0.08), (-38, 0, 0)),
        _bx("DOME_GLASS_LEFT", (-2.4, 0, 2.5), (4.0, 6.5, 0.08), (0, -38, 0)),
        _bx("DOME_GLASS_RIGHT", (2.4, 0, 2.5), (4.0, 6.5, 0.08), (0, 38, 0)),
    ]
    chord_mid_r = 4.5 * math.cos(math.radians(22.5))
    chord_len = 2 * 4.5 * math.sin(math.radians(22.5))
    for kseg, adeg in enumerate((-135, -45, 0, 45, 90, 135, 180)):
        a = math.radians(adeg)
        boxes.append(_bx("WALL_RING_SEG_%d" % kseg,
                         (chord_mid_r * math.cos(a), chord_mid_r * math.sin(a), 0.59),
                         (chord_len, 0.14, 0.9), (0, 0, adeg + 90)))
    parts.append({"part": "PM_FRM_PT_ORCHARD_DOME", "boxes": boxes,
                  "doors": [_door((0, -4.5, 1.14), 1.0, 2.0)]})

    # --- BARN 12x8 (стены z .14..2.74, конёк 4.1, ворота 2.4x2.4 + дверь 0.95x2.1)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (12, 8, 0.14)),
        _bx("WALL_FRONT_L", (-4.2, -4, 1.44), (3.6, 0.14, 2.6)),
        _bx("WALL_FRONT_BIG_LINTEL", (-1.2, -4, 2.64), (2.4, 0.14, 0.2)),
        _bx("WALL_FRONT_MID", (1.2625, -4, 1.44), (2.525, 0.14, 2.6)),
        _bx("WALL_FRONT_PERS_LINTEL", (3.0, -4, 2.49), (0.95, 0.14, 0.5)),
        _bx("WALL_FRONT_R", (4.7375, -4, 1.44), (2.525, 0.14, 2.6)),
        _bx("WALL_BACK", (0, 4, 1.44), (12, 0.14, 2.6)),
        _bx("WALL_LEFT_FRONT", (-6, -2.4, 1.44), (0.14, 3.2, 2.6)),
        _bx("WALL_LEFT_BACK", (-6, 2.4, 1.44), (0.14, 3.2, 2.6)),
        _bx("WALL_LEFT_WIN_SILL", (-6, 0, 0.72), (0.14, 1.6, 1.16)),
        _bx("WALL_LEFT_WIN_HEAD", (-6, 0, 2.52), (0.14, 1.6, 0.44)),
        _bx("WALL_RIGHT_FRONT", (6, -2.4, 1.44), (0.14, 3.2, 2.6)),
        _bx("WALL_RIGHT_BACK", (6, 2.4, 1.44), (0.14, 3.2, 2.6)),
        _bx("WALL_RIGHT_WIN_SILL", (6, 0, 0.72), (0.14, 1.6, 1.16)),
        _bx("WALL_RIGHT_WIN_HEAD", (6, 0, 2.52), (0.14, 1.6, 0.44)),
        _bx("ROOF_FRONT", (0, -2.175, 3.395), (12.7, 4.57, 0.08), (17.95, 0, 0)),
        _bx("ROOF_BACK", (0, 2.175, 3.395), (12.7, 4.57, 0.08), (-17.95, 0, 0)),
        _bx("GABLE_L_LO", (-6, 0, 3.08), (0.14, 6.0, 0.68)),
        _bx("GABLE_L_HI", (-6, 0, 3.76), (0.14, 2.0, 0.68)),
        _bx("GABLE_R_LO", (6, 0, 3.08), (0.14, 6.0, 0.68)),
        _bx("GABLE_R_HI", (6, 0, 3.76), (0.14, 2.0, 0.68)),
        _bx("LOFT", (0, 2.4, 2.60), (11.7, 3.2, 0.12)),
        _bx("STAIR", (5.35, -0.6, 1.35), (1.0, 3.96, 0.12), (38.4, 0, 0)),
    ]
    parts.append({"part": "PM_FRM_PT_BARN_12X8", "boxes": boxes,
                  "doors": [_door((-1.2, -4, 1.34), 2.4, 2.4),
                            _door((3.0, -4, 1.19), 0.95, 2.1)]})

    # --- COOP 6x4 (фасад до 2.88, задняя стена до 2.38, односкатная крыша)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (6, 4, 0.14)),
        _bx("WALL_FRONT_L", (-1.7, -2, 1.51), (2.6, 0.14, 2.74)),
        _bx("WALL_FRONT_R", (1.7, -2, 1.51), (2.6, 0.14, 2.74)),
        _bx("WALL_FRONT_LINTEL", (0, -2, 2.31), (0.8, 0.14, 1.14)),
        _bx("WALL_BACK", (0, 2, 1.26), (6, 0.14, 2.24)),
        _bx("WALL_LEFT", (-3, 0, 1.26), (0.14, 4, 2.24)),
        _bx("WALL_RIGHT", (3, 0, 1.26), (0.14, 4, 2.24)),
        _bx("ROOF", (0, 0, 2.65), (6.7, 4.74, 0.08), (-7.3, 0, 0)),
        _bx("RAMP", (0, -2.62, 0.10), (1.0, 1.3, 0.08), (5.7, 0, 0)),
    ]
    parts.append({"part": "PM_FRM_PT_COOP_6X4", "boxes": boxes,
                  "doors": [_door((0, -2, 0.94), 0.8, 1.6)]})

    # --- APIARY_SHED 6x4 (павильон: задняя+боковые стены 2.2, навес)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (6, 4, 0.14)),
        _bx("WALL_BACK", (0, 2, 1.24), (6, 0.14, 2.2)),
        _bx("WALL_LEFT", (-3, 0, 1.24), (0.14, 4, 2.2)),
        _bx("WALL_RIGHT", (3, 0, 1.24), (0.14, 4, 2.2)),
        _bx("ROOF_FRONT", (0, -1.15, 2.645), (6.6, 2.41, 0.07), (17.15, 0, 0)),
        _bx("ROOF_BACK", (0, 1.15, 2.645), (6.6, 2.41, 0.07), (-17.15, 0, 0)),
    ]
    for i, px in enumerate((-3, -1, 1, 3)):
        boxes.append(_bx("POST_FRONT_%d" % i, (px, -2, 1.24), (0.15, 0.15, 2.2)))
    parts.append({"part": "PM_FRM_PT_APIARY_SHED_6X4", "boxes": boxes, "doors": []})

    # --- COOPERAGE 8x6 (навес: 4 стойки, низкая задняя стена 1.1)
    boxes = [
        _bx("FLOOR", (0, 0, 0.07), (8, 6, 0.14)),
        _bx("WALL_BACK_LOW", (0, 3, 0.69), (8, 0.14, 1.1)),
        _bx("ROOF_FRONT", (0, -1.675, 3.295), (8.7, 3.56, 0.08), (19.87, 0, 0)),
        _bx("ROOF_BACK", (0, 1.675, 3.295), (8.7, 3.56, 0.08), (-19.87, 0, 0)),
    ]
    for i, (px, py) in enumerate(((-4, -3), (4, -3), (-4, 3), (4, 3))):
        boxes.append(_bx("POST_%d" % i, (px, py, 1.44), (0.18, 0.18, 2.6)))
    parts.append({"part": "PM_FRM_PT_COOPERAGE_8X6", "boxes": boxes, "doors": []})

    return parts


# ================================================================ main

def tri_count(objs):
    total = 0
    for o in objs:
        if o.type == "MESH":
            total += sum(max(0, len(p.vertices) - 2) for p in o.data.polygons)
    return total


def part_aabb(objs):
    bpy.context.view_layer.update()
    mn = [1e18] * 3
    mx = [-1e18] * 3
    for o in objs:
        if o.type != "MESH":
            continue
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            for i in range(3):
                mn[i] = min(mn[i], w[i])
                mx[i] = max(mx[i], w[i])
    dims = [mx[i] - mn[i] for i in range(3)]
    return mn, mx, dims


BUILDERS = [
    ("PM_FRM_PT_WORKSHOP_8X6", build_workshop),
    ("PM_FRM_PT_GREENHOUSE_12X8", build_greenhouse),
    ("PM_FRM_PT_SAWMILL_12X8", build_sawmill),
    ("PM_FRM_PT_ORCHARD_DOME", build_orchard_dome),
    ("PM_FRM_PT_BARN_12X8", build_barn),
    ("PM_FRM_PT_COOP_6X4", build_coop),
    ("PM_FRM_PT_APIARY_SHED_6X4", build_apiary),
    ("PM_FRM_PT_COOPERAGE_8X6", build_cooperage),
    ("PM_FRM_PROP_FENCE_4M", build_fence),
    ("PM_FRM_PROP_GATE_4M", build_gate),
    ("PM_FRM_PROP_CROPBED_2X6", build_cropbed),
    ("PM_FRM_PROP_FLOWERBED_2X6", build_flowerbed),
    ("PM_FRM_PROP_TREE_PINE", build_tree_pine),
    ("PM_FRM_PROP_TREE_OAK", build_tree_oak),
    ("PM_FRM_PROP_TREE_FRUIT", build_tree_fruit),
    ("PM_FRM_PROP_HIVE", build_hive),
    ("PM_FRM_PROP_LOGPILE", build_logpile),
    ("PM_FRM_PROP_HAYBALE", build_haybale),
    ("PM_FRM_PROP_SAWMILL_FRAME", build_sawmill_frame),
    ("PM_FRM_PROP_LOOM", build_loom),
    ("PM_FRM_PROP_BAKERY_OVEN", build_bakery_oven),
    ("PM_FRM_PROP_DAIRY_BOXES", build_dairy_boxes),
    ("PM_FRM_PROP_WORKBENCH", build_workbench),
    ("PM_FRM_PROP_DRYING_RACK", build_drying_rack),
    ("PM_FRM_PROP_HONEY_CRATE", build_honey_crate),
    ("PM_FRM_PROP_WOOL_BALE", build_wool_bale),
    ("PM_FRM_PROP_FRUIT_CRATE", build_fruit_crate),
    ("PM_FRM_PROP_TROUGH", build_trough),
    ("PM_FRM_PROP_SMOKER", build_smoker),
]


def main():
    reset_scene()
    build_materials()
    for name, fn in BUILDERS:
        objs = fn()
        mn, mx, dims = part_aabb(objs)
        print("PART %s tris=%d dims=[%.2f,%.2f,%.2f] min=[%.2f,%.2f,%.2f]" % (
            name, tri_count(objs), dims[0], dims[1], dims[2], mn[0], mn[1], mn[2]))
    colliders = build_colliders()
    cpath = os.path.join(SCRIPT_DIR, "farm_parts_v2_colliders.json")
    with open(cpath, "w", encoding="utf-8") as fh:
        json.dump(colliders, fh, indent=1, ensure_ascii=False)
    print("COLLIDERS_WRITTEN", cpath, len(colliders))
    print("ALL_DONE")


main()
