"""T-STEAM50: parametric steampunk/dieselpunk building kit for Project C.

Blender side of the pipeline. Every building is authored in metres, Z-up,
entrance on -Y (Unity +Z after FBX conversion). Static meshes are merged per
material, moving parts keep their pivot at the object origin, doors are separate
leaves. The script exports one FBX per building plus a JSON manifest consumed by
the Unity prefab builder.
"""

import bpy
import bmesh
import math
import os
import json
import random
import zipfile
from mathutils import Vector, Matrix, Euler


# ---------------------------------------------------------------------------
# Palette: exact names of the project's procedural Unity materials.
# ---------------------------------------------------------------------------

PALETTE = {
    "M_PC_Brick_Red":      ((0.54, 0.27, 0.21, 1), 0.0, 0.78),
    "M_PC_Brick_Yellow":   ((0.66, 0.52, 0.34, 1), 0.0, 0.80),
    "M_PC_Brick":          ((0.48, 0.31, 0.25, 1), 0.0, 0.80),
    "M_PC_Concrete":       ((0.62, 0.60, 0.56, 1), 0.0, 0.85),
    "M_PC_Concrete_Limewash": ((0.78, 0.74, 0.66, 1), 0.0, 0.80),
    "M_PC_Concrete_Rose":  ((0.70, 0.53, 0.49, 1), 0.0, 0.82),
    "M_PC_Steel_v2":       ((0.34, 0.36, 0.38, 1), 0.75, 0.42),
    "M_PC_Steel_v2_Dark":  ((0.20, 0.21, 0.22, 1), 0.75, 0.40),
    "M_PC_Steel_v2_Light": ((0.55, 0.57, 0.58, 1), 0.70, 0.45),
    "M_PC_Steel_v2_Safety":((0.55, 0.36, 0.10, 1), 0.55, 0.52),
    "M_PC_Steel_v2_Hull":  ((0.29, 0.31, 0.30, 1), 0.70, 0.46),
    "M_PC_IronRust":       ((0.33, 0.19, 0.11, 1), 0.60, 0.72),
    "M_PC_IronRust_Lead":  ((0.28, 0.27, 0.25, 1), 0.55, 0.70),
    "M_PC_Bronze":         ((0.55, 0.36, 0.16, 1), 0.85, 0.36),
    "M_PC_Bronze_Brass":   ((0.72, 0.54, 0.22, 1), 0.88, 0.30),
    "M_PC_Bronze_Dark":    ((0.30, 0.21, 0.12, 1), 0.80, 0.42),
    "M_LS_Copper":         ((0.58, 0.27, 0.13, 1), 0.88, 0.32),
    "M_PC_Wood":           ((0.42, 0.28, 0.16, 1), 0.0, 0.72),
    "M_PC_Wood_Dark":      ((0.20, 0.13, 0.08, 1), 0.0, 0.75),
    "M_PC_Wood_Ochre":     ((0.55, 0.38, 0.19, 1), 0.0, 0.72),
    "M_PC_Wood_Pine":      ((0.62, 0.47, 0.29, 1), 0.0, 0.70),
    "M_PC_Wood_Red":       ((0.44, 0.18, 0.13, 1), 0.0, 0.74),
    "M_PC_Wood_White":     ((0.70, 0.67, 0.60, 1), 0.0, 0.72),
    "M_PC_Tiles_Bordeaux": ((0.38, 0.15, 0.14, 1), 0.0, 0.55),
    "M_PC_Tiles_Copper":   ((0.36, 0.42, 0.34, 1), 0.15, 0.52),
    "M_PC_Tiles_Green":    ((0.25, 0.37, 0.28, 1), 0.0, 0.55),
    "M_PC_Tiles_Shingle":  ((0.32, 0.25, 0.17, 1), 0.0, 0.62),
    "M_PC_Tiles_Slate":    ((0.22, 0.24, 0.27, 1), 0.0, 0.50),
    "M_PC_Tiles_Steel":    ((0.30, 0.32, 0.33, 1), 0.70, 0.44),
    "M_PC_Glass":          ((0.55, 0.68, 0.70, 0.45), 0.0, 0.10),
    "M_PC_Glass_Amber":    ((0.72, 0.53, 0.22, 0.55), 0.0, 0.12),
    "M_PC_Glass_Green":    ((0.33, 0.52, 0.40, 0.50), 0.0, 0.12),
    "M_PC_Lantern":        ((1.00, 0.72, 0.32, 1), 0.0, 0.25),
    "M_PC_Lantern_Green":  ((0.45, 0.90, 0.55, 1), 0.0, 0.25),
    "M_PC_Fabric_Canvas":  ((0.62, 0.56, 0.42, 1), 0.0, 0.90),
    "M_PC_Fabric_Bordeaux":((0.38, 0.13, 0.12, 1), 0.0, 0.90),
    "M_PC_Fabric_Green":   ((0.26, 0.35, 0.22, 1), 0.0, 0.90),
    "M_WIND_Brick_Soot":   ((0.20, 0.14, 0.12, 1), 0.0, 0.88),
    "M_WIND_Wood_Tar":     ((0.12, 0.09, 0.06, 1), 0.0, 0.80),
    "M_WIND_Steel_Warm":   ((0.44, 0.40, 0.32, 1), 0.72, 0.45),
    "M_PC_Plate":          ((0.46, 0.47, 0.45, 1), 0.80, 0.38),
}


def get_material(name):
    m = bpy.data.materials.get(name)
    if m is not None:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    color, metallic, rough = PALETTE.get(name, ((0.5, 0.5, 0.5, 1), 0.0, 0.7))
    bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is not None:
        try:
            bsdf.inputs["Base Color"].default_value = color
            bsdf.inputs["Metallic"].default_value = metallic
            bsdf.inputs["Roughness"].default_value = rough
            if color[3] < 1.0:
                bsdf.inputs["Alpha"].default_value = color[3]
                m.blend_method = "BLEND"
        except Exception:
            pass
    m.diffuse_color = color
    return m


def _new_bm():
    return bmesh.new()


def _finish(name, bm, mat_name, coll, loc):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    coll.objects.link(ob)
    ob.data.materials.append(get_material(mat_name))
    ob.location = Vector(loc)
    return ob


def _apply_to_bm(bm, verts, faces, matrix):
    offset = len(bm.verts)
    bm.verts.ensure_lookup_table()
    new_verts = [bm.verts.new(matrix @ Vector(v)) for v in verts]
    bm.verts.ensure_lookup_table()
    for f in faces:
        try:
            bm.faces.new([new_verts[i] for i in f])
        except ValueError:
            pass
    return offset


BOX_VERTS = [(-.5, -.5, -.5), (.5, -.5, -.5), (.5, .5, -.5), (-.5, .5, -.5),
             (-.5, -.5, .5), (.5, -.5, .5), (.5, .5, .5), (-.5, .5, .5)]
BOX_FACES = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


def box(name, size, loc, mat_name, coll, rot=(0, 0, 0), pivot=None):
    """Axis-aligned (optionally rotated) box. Origin at pivot (default loc)."""
    pivot = Vector(loc if pivot is None else pivot)
    size = Vector(size)
    m = Matrix.Translation(Vector(loc) - pivot) @ Euler(rot, "XYZ").to_matrix().to_4x4() @ Matrix.Diagonal((size.x, size.y, size.z, 1))
    bm = _new_bm()
    _apply_to_bm(bm, BOX_VERTS, BOX_FACES, m)
    return _finish(name, bm, mat_name, coll, pivot)


def _bm_add_cylinder(bm, radius, depth, matrix, verts=12, radius2=None):
    src = _new_bm()
    bmesh.ops.create_cone(src, cap_ends=True, cap_tris=False, segments=verts,
                          radius1=radius, radius2=(radius if radius2 is None else radius2), depth=depth)
    src.verts.ensure_lookup_table()
    vs = [src.verts[i].co.copy() for i in range(len(src.verts))]
    fs = [tuple(v.index for v in f.verts) for f in src.faces]
    src.free()
    _apply_to_bm(bm, vs, fs, matrix)


def cyl(name, radius, depth, loc, mat_name, coll, axis="Z", verts=12, pivot=None, radius2=None):
    pivot = Vector(loc if pivot is None else pivot)
    rot = Matrix.Identity(4)
    if axis == "X":
        rot = Matrix.Rotation(math.radians(90), 4, "Y")
    elif axis == "Y":
        rot = Matrix.Rotation(math.radians(90), 4, "X")
    m = Matrix.Translation(Vector(loc) - pivot) @ rot
    bm = _new_bm()
    _bm_add_cylinder(bm, radius, depth, m, verts=verts, radius2=radius2)
    return _finish(name, bm, mat_name, coll, pivot)


def sphere(name, radius, loc, mat_name, coll, segments=12, rings=8, pivot=None):
    pivot = Vector(loc if pivot is None else pivot)
    bm = _new_bm()
    bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=radius)
    bm.transform(Matrix.Translation(Vector(loc) - pivot))
    return _finish(name, bm, mat_name, coll, pivot)


def prism(name, verts, faces, loc, mat_name, coll, pivot=None):
    pivot = Vector(loc if pivot is None else pivot)
    bm = _new_bm()
    _apply_to_bm(bm, verts, faces, Matrix.Translation(Vector(loc) - pivot))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return _finish(name, bm, mat_name, coll, pivot)


def gear(name, radius, thickness, teeth, tooth, loc, mat_name, coll, axis="Z", pivot=None):
    """Gear body + trapezoid teeth as one mesh; origin at pivot."""
    pivot = Vector(loc if pivot is None else pivot)
    rot = Matrix.Identity(4)
    if axis == "X":
        rot = Matrix.Rotation(math.radians(90), 4, "Y")
    elif axis == "Y":
        rot = Matrix.Rotation(math.radians(90), 4, "X")
    base = Matrix.Translation(Vector(loc) - pivot) @ rot
    bm = _new_bm()
    _bm_add_cylinder(bm, radius, thickness, base, verts=16)
    for i in range(teeth):
        a = (2 * math.pi * i) / teeth
        tm = (base @ Matrix.Rotation(a, 4, "Z") @
              Matrix.Translation((radius + tooth * 0.45, 0, 0)) @
              Matrix.Rotation(math.radians(45), 4, "X") @
              Matrix.Diagonal((tooth, tooth, thickness, 1)))
        _apply_to_bm(bm, BOX_VERTS, BOX_FACES, tm)
    return _finish(name, bm, mat_name, coll, pivot)


def join_objects(objs, name, coll):
    objs = [o for o in objs if o is not None and o.name in bpy.data.objects]
    if not objs:
        return None
    if len(objs) == 1:
        ob = objs[0]
        ob.name = name
        return ob
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    return ob


def obj_aabb(ob):
    if ob.type != "MESH" or len(ob.data.vertices) == 0:
        return None
    pts = [ob.matrix_world @ v.co for v in ob.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def aabb_gap(a, b):
    d = 0.0
    for i in range(3):
        if a[1][i] < b[0][i]:
            d = max(d, b[0][i] - a[1][i])
        elif b[1][i] < a[0][i]:
            d = max(d, a[0][i] - b[1][i])
    return d


def aabb_intersect(a, b, eps=0.005):
    for i in range(3):
        if a[1][i] < b[0][i] - eps or b[1][i] < a[0][i] - eps:
            return False
    return True


# ---------------------------------------------------------------------------
# Building context
# ---------------------------------------------------------------------------

class Building:
    def __init__(self, spec, scene, coll_root):
        self.spec = spec
        self.scene = scene
        self.id = spec["id"]
        self.name = spec.get("name", self.id)
        self.kind = spec.get("kind", "house")
        self.w = float(spec["w"])
        self.d = float(spec["d"])
        self.floors = int(spec.get("floors", 1))
        self.t = 0.30
        self.floor_h = 3.20
        self.slab = 0.20
        self.base = 0.18
        self.x0 = -self.w * 0.5
        self.x1 = self.w * 0.5
        self.y0 = -self.d * 0.5
        self.y1 = self.d * 0.5
        self.z1 = self.base + self.floor_h
        self.z2 = self.z1 + self.slab
        self.z3 = self.z2 + self.floor_h
        self.wall_mat = spec.get("wall", "M_PC_Brick_Red")
        self.trim_mat = spec.get("trim", "M_PC_Steel_v2")
        self.roof_mat = spec.get("roof_mat", "M_PC_Tiles_Bordeaux")

        self.root = coll_root
        self.static_coll = bpy.data.collections.new(self.id + " - STATIC")
        self.mech_coll = bpy.data.collections.new(self.id + " - MECH")
        self.door_coll = bpy.data.collections.new(self.id + " - DOORS")
        self.marker_coll = bpy.data.collections.new(self.id + " - MARKERS")
        for c in (self.static_coll, self.mech_coll, self.door_coll, self.marker_coll):
            self.root.children.link(c)

        self.static_objects = []
        self.mech_objects = []
        self.door_objects = []
        self.markers = {}
        self.wall_specs = []
        self.window_jobs = []
        self.door_jobs = []
        self.door_records = []
        self.move_records = []
        self.audit_clearances = []
        self.stair_info = None
        self.seed = int(spec.get("seed", 1))
        self.rng = random.Random(self.seed * 7919 + 17)

    # -- object factories -------------------------------------------------

    def sbox(self, name, size, loc, mat=None, rot=(0, 0, 0), pivot=None):
        ob = box(name, size, loc, mat or self.wall_mat, self.static_coll, rot, pivot)
        self.static_objects.append(ob)
        return ob

    def scyl(self, name, radius, depth, loc, mat=None, axis="Z", verts=12, pivot=None, radius2=None):
        ob = cyl(name, radius, depth, loc, mat or self.trim_mat, self.static_coll, axis, verts, pivot, radius2)
        self.static_objects.append(ob)
        return ob

    def ssphere(self, name, radius, loc, mat=None, segments=10, rings=6, pivot=None):
        ob = sphere(name, radius, loc, mat or self.trim_mat, self.static_coll, segments, rings, pivot)
        self.static_objects.append(ob)
        return ob

    def sprism(self, name, verts, faces, loc, mat):
        ob = prism(name, verts, faces, loc, mat, self.static_coll)
        self.static_objects.append(ob)
        return ob

    def sbetween(self, name, p1, p2, width, thick, mat=None, coll=None):
        ob = box_between(name, p1, p2, width, thick, mat or self.trim_mat, coll or self.static_coll)
        self.static_objects.append(ob)
        return ob

    # -- markers ----------------------------------------------------------

    def marker(self, name, loc):
        e = bpy.data.objects.new(name, None)
        e.empty_display_type = "PLAIN_AXES"
        e.empty_display_size = 0.25
        e.location = Vector(loc)
        self.marker_coll.objects.link(e)
        self.markers[name] = e
        return e

    # -- walls ------------------------------------------------------------

    def add_wall(self, axis, fixed, start, end, z0, z1, mat, tag):
        self.wall_specs.append(dict(axis=axis, fixed=fixed, start=start, end=end,
                                    z0=z0, z1=z1, mat=mat, tag=tag, holes=[]))

    def find_wall(self, axis, fixed, z_sill, z_top):
        best = None
        best_d = 1e9
        for sp in self.wall_specs:
            if sp["axis"] != axis:
                continue
            if abs(sp["fixed"] - fixed) > 0.01:
                continue
            if sp["z0"] <= z_sill + 0.01 and sp["z1"] >= z_top - 0.01:
                d = abs(sp["z0"] - z_sill)
                if d < best_d:
                    best, best_d = sp, d
        return best

    def wall_outward(self, axis, fixed):
        if axis == "x":
            return Vector((0, -1 if fixed <= 0 else 1, 0))
        return Vector((-1 if fixed <= 0 else 1, 0, 0))

    def add_window(self, axis, fixed, center, z_sill, w, h, mat_frame=None,
                   mat_glass="M_PC_Glass", shutters=False, bars=True):
        sp = self.find_wall(axis, fixed, z_sill, z_sill + h)
        if sp is None:
            raise RuntimeError("window without wall: %s %.2f %.2f" % (axis, fixed, z_sill))
        sp["holes"].append(dict(a0=center - w * 0.5, a1=center + w * 0.5,
                                zb=z_sill, zt=z_sill + h, kind="window"))
        self.window_jobs.append(dict(axis=axis, fixed=fixed, center=center,
                                     z_sill=z_sill, w=w, h=h,
                                     mat_frame=mat_frame or self.trim_mat,
                                     mat_glass=mat_glass, shutters=shutters, bars=bars))

    def add_door(self, axis, fixed, center, width=1.30, height=2.35,
                 name="FRONT", mat_leaf=None, mat_frame=None, back=False):
        sp = self.find_wall(axis, fixed, self.base, self.base + height)
        if sp is None:
            raise RuntimeError("door without wall: %s %.2f" % (axis, fixed))
        sp["holes"].append(dict(a0=center - width * 0.5, a1=center + width * 0.5,
                                zb=self.base, zt=self.base + height, kind="door"))
        self.door_jobs.append(dict(axis=axis, fixed=fixed, center=center,
                                   width=width, height=height, name=name,
                                   mat_leaf=mat_leaf or "M_PC_Wood_Dark",
                                   mat_frame=mat_frame or self.trim_mat, back=back))
        out = self.wall_outward(axis, fixed)
        pos = self.wall_point(axis, fixed, center, self.base + height * 0.5)
        self.marker("MARK_DOOR_" + name, pos + out * 0.55)
        c = pos - out * 0.50
        if axis == "x":
            self.audit_clearances.append(dict(name="door_" + name, center=(c.x, c.y, c.z),
                                              size=(1.15, 3.4, 2.25)))
        else:
            self.audit_clearances.append(dict(name="door_" + name, center=(c.x, c.y, c.z),
                                              size=(3.4, 1.15, 2.25)))

    def wall_point(self, axis, fixed, along, z):
        if axis == "x":
            return Vector((along, fixed, z))
        return Vector((fixed, along, z))

    def build_walls(self):
        for sp in self.wall_specs:
            self._build_wall_spec(sp)
        for job in self.window_jobs:
            self._build_window(job)
        for job in self.door_jobs:
            self._build_door(job)

    def _build_wall_spec(self, sp):
        axis = sp["axis"]
        fixed = sp["fixed"]
        start, end = sp["start"], sp["end"]
        z0, z1 = sp["z0"], sp["z1"]
        t = self.t
        holes = sorted(sp["holes"], key=lambda h: h["a0"])
        cur = start
        idx = 0
        for h in holes:
            a0 = max(start + 0.02, min(end - 0.02, h["a0"]))
            a1 = max(start + 0.02, min(end - 0.02, h["a1"]))
            if a0 > cur + 0.005:
                self._wall_piece(sp, cur, a0, z0, z1, idx)
                idx += 1
            if h["zb"] > z0 + 0.005:
                self._wall_piece(sp, a0, a1, z0, h["zb"], idx)
                idx += 1
            if h["zt"] < z1 - 0.005:
                self._wall_piece(sp, a0, a1, h["zt"], z1, idx)
                idx += 1
            cur = max(cur, a1)
        if cur < end - 0.005:
            self._wall_piece(sp, cur, end, z0, z1, idx)

    def _wall_piece(self, sp, a0, a1, zb, zt, idx):
        if a1 - a0 < 0.01 or zt - zb < 0.01:
            return
        axis, fixed, t = sp["axis"], sp["fixed"], self.t
        if axis == "x":
            size = (a1 - a0, t, zt - zb)
            loc = ((a0 + a1) * 0.5, fixed, (zb + zt) * 0.5)
        else:
            size = (t, a1 - a0, zt - zb)
            loc = (fixed, (a0 + a1) * 0.5, (zb + zt) * 0.5)
        self.sbox("%s_WALL_%02d" % (sp["tag"], idx), size, loc, sp["mat"])

    def _build_window(self, j):
        axis, fixed, center = j["axis"], j["fixed"], j["center"]
        z_sill, w, h = j["z_sill"], j["w"], j["h"]
        t = self.t
        out = self.wall_outward(axis, fixed)
        frame = j["mat_frame"]
        zc = z_sill + h * 0.5
        # frame around the opening
        jam = 0.09
        depth = t + 0.05
        self._wall_box_at(axis, fixed, center - w * 0.5 + jam * 0.5, zc, jam, h, depth, frame, "JAMB_L")
        self._wall_box_at(axis, fixed, center + w * 0.5 - jam * 0.5, zc, jam, h, depth, frame, "JAMB_R")
        self._wall_box_at(axis, fixed, center, z_sill + jam * 0.5, w, jam, depth, frame, "SILL_FRAME")
        self._wall_box_at(axis, fixed, center, z_sill + h - jam * 0.5, w, jam, depth, frame, "HEAD_FRAME")
        # glass
        self._wall_box_at(axis, fixed, center, zc, w - 0.16, h - 0.16, 0.035, j["mat_glass"], "GLASS")
        # mullions / bars
        self._wall_box_at(axis, fixed, center, zc, 0.055, h - 0.16, 0.045, frame, "MULL_V")
        if j["bars"]:
            self._wall_box_at(axis, fixed, center, z_sill + h * 0.5, w - 0.16, 0.055, 0.045, frame, "MULL_H")
            for k in range(2):
                zz = z_sill + h * (0.28 + 0.44 * k)
                self._wall_box_at(axis, fixed, center, zz, w - 0.1, 0.035, 0.03, frame, "BAR_%d" % k)
        # outer sill
        if axis == "x":
            p = Vector((center, fixed, z_sill - 0.04)) + out * 0.07
            self.sbox("WIN_SILL", (w + 0.24, 0.20, 0.09), p, frame)
        else:
            p = Vector((fixed, center, z_sill - 0.04)) + out * 0.07
            self.sbox("WIN_SILL", (0.20, w + 0.24, 0.09), p, frame)
        if j["shutters"]:
            for s in (-1, 1):
                if axis == "x":
                    p = Vector((center + s * (w * 0.5 + 0.26), fixed + out.y * (self.t * 0.5 + 0.04), zc))
                    self.sbox("SHUTTER", (0.44, 0.06, h + 0.05), p, "M_PC_Wood_Dark")
                else:
                    p = Vector((fixed + out.x * (self.t * 0.5 + 0.04), center + s * (w * 0.5 + 0.26), zc))
                    self.sbox("SHUTTER", (0.06, 0.44, h + 0.05), p, "M_PC_Wood_Dark")

    def _wall_box_at(self, axis, fixed, along, z, size_along, size_h, depth, mat, name):
        if axis == "x":
            self.sbox(name, (size_along, depth, size_h), (along, fixed, z), mat)
        else:
            self.sbox(name, (depth, size_along, size_h), (fixed, along, z), mat)

    def _build_door(self, j):
        axis, fixed, center = j["axis"], j["fixed"], j["center"]
        width, height = j["width"], j["height"]
        out = self.wall_outward(axis, fixed)
        frame = j["mat_frame"]
        t = self.t
        zc = self.base + height * 0.5
        jam = 0.12
        depth = t + 0.06
        self._wall_box_at(axis, fixed, center - width * 0.5 + jam * 0.5, zc, jam, height, depth, frame, "DOOR_JAMB_L")
        self._wall_box_at(axis, fixed, center + width * 0.5 - jam * 0.5, zc, jam, height, depth, frame, "DOOR_JAMB_R")
        self._wall_box_at(axis, fixed, center, self.base + height - jam * 0.5, width, jam, depth, frame, "DOOR_HEAD")
        # threshold + outside step
        if axis == "x":
            self.sbox("DOOR_THRESHOLD", (width + 0.2, t + 0.2, 0.10), (center, fixed, self.base - 0.02), "M_PC_Concrete")
            self.sbox("DOOR_STEP", (width + 0.55, 0.65, 0.14),
                      (center, fixed + (out.y * 0.42), 0.07), "M_PC_Concrete")
        else:
            self.sbox("DOOR_THRESHOLD", (t + 0.2, width + 0.2, 0.10), (fixed, center, self.base - 0.02), "M_PC_Concrete")
            self.sbox("DOOR_STEP", (0.65, width + 0.55, 0.14),
                      (fixed + (out.x * 0.42), center, 0.07), "M_PC_Concrete")
        # leaf geometry, origin at hinge edge
        leaf_w = width - 0.10
        leaf_h = height - 0.08
        if axis == "x":
            hinge = Vector((center - leaf_w * 0.5, fixed, self.base))
            leaf_center = Vector((center, fixed + (out.y * 0.015), self.base + leaf_h * 0.5))
            leaf_size = (leaf_w, 0.075, leaf_h)
        else:
            hinge = Vector((fixed, center - leaf_w * 0.5, self.base))
            leaf_center = Vector((fixed + (out.x * 0.015), center, self.base + leaf_h * 0.5))
            leaf_size = (0.075, leaf_w, leaf_h)
        parts = []
        parts.append(box("LEAF_BASE", leaf_size, leaf_center, j["mat_leaf"], self.door_coll, pivot=hinge))
        # planks / braces
        if axis == "x":
            for k in range(1, 4):
                zw = self.base + leaf_h * (k / 4.0)
                parts.append(box("LEAF_BAND", (leaf_w + 0.04, 0.09, 0.07),
                                 (center, fixed + (out.y * 0.05), zw), "M_PC_Steel_v2_Dark",
                                 self.door_coll, pivot=hinge))
            parts.append(box("LEAF_BRACE", (0.09, 0.10, leaf_h * 0.92),
                             (center, fixed + (out.y * 0.055), self.base + leaf_h * 0.5),
                             "M_PC_Steel_v2_Dark", self.door_coll, pivot=hinge))
            parts.append(cyl("LEAF_HANDLE", 0.055, 0.18, (center + leaf_w * 0.32, fixed + out.y * 0.10,
                                                         self.base + leaf_h * 0.48),
                             "M_PC_Bronze_Brass", self.door_coll, axis="Y", verts=8, pivot=hinge))
        else:
            for k in range(1, 4):
                zw = self.base + leaf_h * (k / 4.0)
                parts.append(box("LEAF_BAND", (0.09, leaf_w + 0.04, 0.07),
                                 (fixed + (out.x * 0.05), center, zw), "M_PC_Steel_v2_Dark",
                                 self.door_coll, pivot=hinge))
            parts.append(box("LEAF_BRACE", (0.10, 0.09, leaf_h * 0.92),
                             (fixed + (out.x * 0.055), center, self.base + leaf_h * 0.5),
                             "M_PC_Steel_v2_Dark", self.door_coll, pivot=hinge))
            parts.append(cyl("LEAF_HANDLE", 0.055, 0.18, (fixed + out.x * 0.10, center + leaf_w * 0.32,
                                                         self.base + leaf_h * 0.48),
                             "M_PC_Bronze_Brass", self.door_coll, axis="X", verts=8, pivot=hinge))
        # hinges
        for zz in (self.base + 0.35, self.base + leaf_h - 0.35):
            if axis == "x":
                parts.append(cyl("LEAF_HINGE", 0.05, 0.22, (hinge.x, hinge.y + out.y * 0.07, zz),
                                 "M_PC_Steel_v2_Dark", self.door_coll, axis="Z", verts=8, pivot=hinge))
            else:
                parts.append(cyl("LEAF_HINGE", 0.05, 0.22, (hinge.x + out.x * 0.07, hinge.y, zz),
                                 "M_PC_Steel_v2_Dark", self.door_coll, axis="Z", verts=8, pivot=hinge))
        leaf = join_objects(parts, "DOORLEAF_" + j["name"], self.door_coll)
        self.door_objects.append(leaf)
        pos = self.wall_point(axis, fixed, center, self.base + height * 0.5)
        self.door_records.append(dict(
            name="DOORLEAF_" + j["name"], axis=axis, fixed=fixed, center=center,
            width=leaf_w, height=leaf_h, outward=[out.x, out.y, out.z],
            position=[pos.x, pos.y, pos.z], object=leaf.name,
        ))


def box_between(name, p1, p2, width, thick, mat_name, coll, pivot=None):
    p1, p2 = Vector(p1), Vector(p2)
    d = p2 - p1
    length = d.length
    if length < 1e-5:
        length = 1e-5
        d = Vector((0, 0, 1))
    d.normalize()
    right = d.cross(Vector((0, 0, 1)))
    if right.length < 1e-5:
        right = d.cross(Vector((0, 1, 0)))
    if right.length < 1e-5:
        right = Vector((1, 0, 0))
    right.normalize()
    normal = right.cross(d).normalized()
    pivot = Vector((p1 + p2) * 0.5 if pivot is None else pivot)
    m = Matrix.Translation((p1 + p2) * 0.5 - pivot)
    rot = Matrix((
        (right.x * width, d.x * length, normal.x * thick, 0),
        (right.y * width, d.y * length, normal.y * thick, 0),
        (right.z * width, d.z * length, normal.z * thick, 0),
        (0, 0, 0, 1),
    ))
    bm = _new_bm()
    _apply_to_bm(bm, BOX_VERTS, BOX_FACES, m @ rot)
    return _finish(name, bm, mat_name, coll, pivot)


# ---------------------------------------------------------------------------
# Floors, stairs, roofs
# ---------------------------------------------------------------------------

def build_ground_slab(b):
    b.sbox("GROUND_SLAB", (b.w + 0.55, b.d + 0.55, b.base), (0, 0, b.base * 0.5), "M_PC_Concrete")
    b.sbox("PLINTH_TRIM", (b.w + 0.62, b.d + 0.62, 0.08), (0, 0, b.base - 0.04), "M_PC_Concrete_Rose")


def build_upper_slab(b, hole):
    z0, z1 = b.z1, b.z1 + b.slab
    x0, x1 = b.x0 + b.t, b.x1 - b.t
    y0, y1 = b.y0 + b.t, b.y1 - b.t
    if hole is None:
        b.sbox("FLOOR2_SLAB", (x1 - x0, y1 - y0, b.slab), ((x0 + x1) * 0.5, (y0 + y1) * 0.5, z0 + b.slab * 0.5), "M_PC_Concrete")
        return
    hx0, hx1, hy0, hy1 = hole
    hx0 = max(x0 + 0.02, min(x1 - 0.02, hx0))
    hx1 = max(x0 + 0.02, min(x1 - 0.02, hx1))
    hy0 = max(y0 + 0.02, min(y1 - 0.02, hy0))
    hy1 = max(y0 + 0.02, min(y1 - 0.02, hy1))
    zc = z0 + b.slab * 0.5
    if hx0 > x0 + 0.02:
        b.sbox("FLOOR2_L", (hx0 - x0, y1 - y0, b.slab), ((x0 + hx0) * 0.5, (y0 + y1) * 0.5, zc), "M_PC_Concrete")
    if hx1 < x1 - 0.02:
        b.sbox("FLOOR2_R", (x1 - hx1, y1 - y0, b.slab), ((hx1 + x1) * 0.5, (y0 + y1) * 0.5, zc), "M_PC_Concrete")
    if hy0 > y0 + 0.02:
        b.sbox("FLOOR2_F", (hx1 - hx0, hy0 - y0, b.slab), ((hx0 + hx1) * 0.5, (y0 + hy0) * 0.5, zc), "M_PC_Concrete")
    if hy1 < y1 - 0.02:
        b.sbox("FLOOR2_B", (hx1 - hx0, y1 - hy1, b.slab), ((hx0 + hx1) * 0.5, (hy1 + y1) * 0.5, zc), "M_PC_Concrete")


def build_ceiling(b, z_top):
    t = b.t
    x0, x1 = b.x0 + t, b.x1 - t
    y0, y1 = b.y0 + t, b.y1 - t
    b.sbox("CEILING", (x1 - x0, y1 - y0, 0.12), ((x0 + x1) * 0.5, (y0 + y1) * 0.5, z_top - 0.06), "M_PC_Wood_White")
    # exposed ceiling beams
    n = 3 if b.d < 8 else 4
    for i in range(n):
        yy = y0 + (i + 0.5) * (y1 - y0) / n
        b.sbox("CEILING_BEAM", (x1 - x0, 0.16, 0.18), ((x0 + x1) * 0.5, yy, z_top - 0.24), "M_PC_Wood_Dark")
    # wall plate
    for sx, yy in ((b.x0 + 0.15, 0), (b.x1 - 0.15, 0)):
        b.sbox("WALL_PLATE", (0.30, y1 - y0, 0.14), (sx, (y0 + y1) * 0.5, z_top - 0.22), "M_PC_Wood_Dark")


def add_stairs(b, side="left"):
    z_bottom = b.base
    z_top = b.z2
    n = 17 if b.d >= 6.5 else 16
    rise = (z_top - z_bottom) / n
    inner_y0 = b.y0 + b.t
    inner_y1 = b.y1 - b.t
    avail = inner_y1 - inner_y0
    # Оставляем площадку перед первой ступенью и верхнюю площадку,
    # иначе лестница упирается в стену и наверху некуда сойти.
    bottom_approach = 0.95
    landing_depth = 0.95
    max_run = max(2.4, avail - bottom_approach - landing_depth)
    tread = max(0.19, min(0.26, max_run / n))
    run = n * tread
    stair_w = 1.05
    if side == "left":
        sx0 = b.x0 + b.t + 0.16
    else:
        sx0 = b.x1 - b.t - 0.16 - stair_w
    sx1 = sx0 + stair_w
    sy0 = inner_y0 + bottom_approach
    sy1 = sy0 + run
    if sy1 > inner_y1 - landing_depth + 0.05:
        sy1 = inner_y1 - landing_depth + 0.05
        sy0 = sy1 - run
    # solid stepped mass (height grows toward the back)
    for i in range(n):
        top = z_bottom + (i + 1) * rise
        yy = sy0 + (i + 0.5) * tread
        b.sbox("STAIR_STEP_%02d" % i, (stair_w, tread + 0.01, top - z_bottom),
               ((sx0 + sx1) * 0.5, yy, (z_bottom + top) * 0.5), "M_PC_Wood_Ochre")
    # stringers
    for xx in (sx0 + 0.04, sx1 - 0.04):
        b.sbetween("STAIR_STRINGER", (xx, sy0, z_bottom + 0.18), (xx, sy1, z_top - 0.18),
                   0.10, 0.24, "M_PC_Wood_Dark")
    # верхняя площадка на всю ширину проёма: с неё сходят в комнату
    land_y1 = min(inner_y1 - 0.02, sy1 + landing_depth)
    land_y0 = sy1 - 0.08
    b.sbox("STAIR_LANDING", (stair_w + 0.20, land_y1 - land_y0, 0.14),
           ((sx0 + sx1) * 0.5, (land_y0 + land_y1) * 0.5, z_top - 0.07), "M_PC_Steel_v2_Dark")
    # railing on room side
    rail_x = sx1 - 0.04 if side == "left" else sx0 + 0.04
    posts = max(3, n // 4)
    for i in range(posts + 1):
        tt = i / posts
        yy = sy0 + run * tt
        zz = z_bottom + (z_top - z_bottom) * tt
        b.scyl("STAIR_POST", 0.035, 0.95, (rail_x, yy, zz + 0.48), "M_PC_Steel_v2_Dark", verts=8)
    b.sbetween("STAIR_RAIL", (rail_x, sy0, z_bottom + 0.95), (rail_x, sy1, z_top + 0.95),
               0.07, 0.07, "M_PC_Bronze_Brass")
    # ограждение проёма: спереди и вдоль лестницы, но НЕ поверх верхней
    # площадки — иначе с лестницы некуда выйти
    hx0, hx1 = sx0 - 0.10, sx1 + 0.10
    hy0, hy1 = sy0 - 0.20, land_y1 + 0.02
    guard_end = sy1 - 0.15
    b.sbox("STAIR_GUARD", (hx1 - hx0, 0.08, 0.95), ((hx0 + hx1) * 0.5, hy0, z_top + 0.48), "M_PC_Steel_v2_Dark")
    b.sbox("STAIR_GUARD_SIDE", (0.08, guard_end - hy0, 0.95), (hx1, (hy0 + guard_end) * 0.5, z_top + 0.48), "M_PC_Steel_v2_Dark")
    b.marker("MARK_STAIR_TOP", (sx1 + 0.35, land_y0 + 0.3, z_top + 0.15))
    b.stair_info = dict(sx0=sx0, sx1=sx1, sy0=sy0, sy1=sy1, z_top=z_top,
                        land_y0=land_y0, land_y1=land_y1,
                        hole=(hx0, hx1, hy0, hy1), run=run, rise=rise, tread=tread)
    b.audit_clearances.append(dict(name="stair_path", center=((sx0 + sx1) * 0.5, (sy0 + sy1) * 0.5, z_bottom + 1.55),
                                   size=(stair_w - 0.12, run - 0.30, 2.9)))
    b.audit_clearances.append(dict(name="stair_entry", center=((sx0 + sx1) * 0.5, sy0 - 0.5, z_bottom + 1.0),
                                   size=(stair_w + 0.30, 1.0, 2.0)))


def roof_gable(b, z0, rh=2.4, ov=0.55, ridge_axis="x", mat=None):
    mat = mat or b.roof_mat
    x0, x1 = b.x0 - ov, b.x1 + ov
    y0, y1 = b.y0 - ov, b.y1 + ov
    if ridge_axis == "x":
        A = (x0, y0, z0); B = (x1, y0, z0); C = (x1, y1, z0); D = (x0, y1, z0)
        E = (x0, 0, z0 + rh); F = (x1, 0, z0 + rh)
    else:
        A = (x0, y0, z0); B = (x1, y0, z0); C = (x1, y1, z0); D = (x0, y1, z0)
        E = (0, y0, z0 + rh); F = (0, y1, z0 + rh)
    if ridge_axis == "x":
        verts = [A, B, C, D, E, F]
        faces = [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (0, 3, 4), (1, 2, 5)]
    else:
        verts = [A, B, C, D, E, F]
        faces = [(0, 1, 2, 3), (0, 4, 5, 3), (1, 2, 5, 4), (0, 1, 4), (3, 5, 2)]
    b.sprism("ROOF_GABLE", verts, faces, (0, 0, 0), mat)
    # gable end panels (wall material) just outside the roof volume
    if ridge_axis == "x":
        for x in (x0 - 0.055, x1 + 0.055):
            tri = [(x, y0, z0), (x, y1, z0), (x, 0, z0 + rh)]
            faces2 = [(0, 1, 2)]
            b.sprism("ROOF_GABLE_END", tri, faces2, (0, 0, 0), b.wall_mat)
        b.scyl("ROOF_RIDGE_CAP", 0.11, x1 - x0 + 0.2, ((x0 + x1) * 0.5, 0, z0 + rh + 0.03), "M_LS_Copper", axis="X", verts=8)
        # eaves fascia + gutter
        for yy in (y0, y1):
            b.sbox("ROOF_FASCIA", (x1 - x0, 0.06, 0.22), ((x0 + x1) * 0.5, yy, z0 - 0.02), "M_PC_Wood_Dark")
            b.scyl("ROOF_GUTTER", 0.09, x1 - x0, ((x0 + x1) * 0.5, yy + (0.12 if yy > 0 else -0.12), z0 - 0.10), "M_LS_Copper", axis="X", verts=8)
    else:
        for y in (y0 - 0.055, y1 + 0.055):
            tri = [(x0, y, z0), (x1, y, z0), (0, y, z0 + rh)]
            b.sprism("ROOF_GABLE_END", tri, [(0, 1, 2)], (0, 0, 0), b.wall_mat)
        b.scyl("ROOF_RIDGE_CAP", 0.11, y1 - y0 + 0.2, (0, (y0 + y1) * 0.5, z0 + rh + 0.03), "M_LS_Copper", axis="Y", verts=8)
        for xx in (x0, x1):
            b.sbox("ROOF_FASCIA", (0.06, y1 - y0, 0.22), (xx, (y0 + y1) * 0.5, z0 - 0.02), "M_PC_Wood_Dark")
            b.scyl("ROOF_GUTTER", 0.09, y1 - y0, (xx + (0.12 if xx > 0 else -0.12), (y0 + y1) * 0.5, z0 - 0.10), "M_LS_Copper", axis="Y", verts=8)
    return z0 + rh


def roof_hip(b, z0, rh=2.0, ov=0.55, mat=None):
    mat = mat or b.roof_mat
    x0, x1 = b.x0 - ov, b.x1 + ov
    y0, y1 = b.y0 - ov, b.y1 + ov
    inset = min(b.w * 0.24, b.d * 0.30)
    A = (x0, y0, z0); B = (x1, y0, z0); C = (x1, y1, z0); D = (x0, y1, z0)
    E = (x0 + inset, 0, z0 + rh); F = (x1 - inset, 0, z0 + rh)
    verts = [A, B, C, D, E, F]
    faces = [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (0, 3, 4), (1, 2, 5)]
    b.sprism("ROOF_HIP", verts, faces, (0, 0, 0), mat)
    b.scyl("ROOF_RIDGE_CAP", 0.10, max(0.2, F[0] - E[0]), ((E[0] + F[0]) * 0.5, 0, z0 + rh + 0.03), "M_LS_Copper", axis="X", verts=8)
    for yy in (y0, y1):
        b.sbox("ROOF_FASCIA", (x1 - x0, 0.06, 0.22), ((x0 + x1) * 0.5, yy, z0 - 0.02), "M_PC_Wood_Dark")
        b.scyl("ROOF_GUTTER", 0.09, x1 - x0, ((x0 + x1) * 0.5, yy + (0.12 if yy > 0 else -0.12), z0 - 0.10), "M_LS_Copper", axis="X", verts=8)
    return z0 + rh


def roof_flat(b, z0, ov=0.45, parapet=0.65, mat=None):
    mat = mat or b.roof_mat
    b.sbox("ROOF_FLAT_SLAB", (b.w + ov * 2, b.d + ov * 2, 0.24), (0, 0, z0 + 0.12), "M_PC_Concrete")
    t = 0.24
    for name, size, loc in (
        ("PARAPET_F", (b.w + ov * 2, t, parapet), (0, b.y1 + ov - t * 0.5, z0 + 0.24 + parapet * 0.5)),
        ("PARAPET_B", (b.w + ov * 2, t, parapet), (0, b.y0 - ov + t * 0.5, z0 + 0.24 + parapet * 0.5)),
        ("PARAPET_L", (t, b.d + ov * 2, parapet), (b.x0 - ov + t * 0.5, 0, z0 + 0.24 + parapet * 0.5)),
        ("PARAPET_R", (t, b.d + ov * 2, parapet), (b.x1 + ov - t * 0.5, 0, z0 + 0.24 + parapet * 0.5)),
    ):
        b.sbox(name, size, loc, b.wall_mat)
    # coping stones
    for name, size, loc in (
        ("COPING_F", (b.w + ov * 2 + 0.1, t + 0.12, 0.10), (0, b.y1 + ov - t * 0.5, z0 + 0.24 + parapet + 0.05)),
        ("COPING_B", (b.w + ov * 2 + 0.1, t + 0.12, 0.10), (0, b.y0 - ov + t * 0.5, z0 + 0.24 + parapet + 0.05)),
        ("COPING_L", (t + 0.12, b.d + ov * 2, 0.10), (b.x0 - ov + t * 0.5, 0, z0 + 0.24 + parapet + 0.05)),
        ("COPING_R", (t + 0.12, b.d + ov * 2, 0.10), (b.x1 + ov - t * 0.5, 0, z0 + 0.24 + parapet + 0.05)),
    ):
        b.sbox(name, size, loc, "M_PC_Concrete_Limewash")
    return z0 + 0.24 + parapet


def roof_mansard(b, z0, h1=1.6, h2=1.2, ov=0.55, mat=None):
    mat = mat or b.roof_mat
    x0, x1 = b.x0 - ov, b.x1 + ov
    y0, y1 = b.y0 - ov, b.y1 + ov
    ix, iy, ins2 = _mansard_insets(b)
    lx0, lx1 = x0 + ix, x1 - ix
    ly0, ly1 = y0 + iy, y1 - iy
    # Нижний ярус — одна усечённая пирамида: карниз → площадка.
    A = (x0, y0, z0); B = (x1, y0, z0); C = (x1, y1, z0); D = (x0, y1, z0)
    E = (lx0, ly0, z0 + h1); F = (lx1, ly0, z0 + h1)
    G = (lx1, ly1, z0 + h1); H = (lx0, ly1, z0 + h1)
    b.sprism("ROOF_MANSARD_LOW", [A, B, C, D, E, F, G, H],
             [(0, 1, 2, 3), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7),
              (4, 5, 6, 7)], (0, 0, 0), mat)
    # Медный воротник по кромке площадки.
    for p, q in ((E, F), (F, G), (G, H), (H, E)):
        b.sbetween("MANSARD_LEDGE", (p[0], p[1], p[2] + 0.03), (q[0], q[1], q[2] + 0.03),
                   0.14, 0.10, "M_LS_Copper")
    # Верхний ярус — вальма ровно на площадке, без зазора под основанием.
    cy = (ly0 + ly1) * 0.5
    E2 = (lx0 + ins2, cy, z0 + h1 + h2); F2 = (lx1 - ins2, cy, z0 + h1 + h2)
    b.sprism("ROOF_MANSARD_HIGH", [E, F, G, H, E2, F2],
             [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (0, 3, 4), (1, 2, 5)], (0, 0, 0), mat)
    b.scyl("ROOF_RIDGE_CAP", 0.10, max(0.2, F2[0] - E2[0]), ((E2[0] + F2[0]) * 0.5, cy, z0 + h1 + h2 + 0.03), "M_LS_Copper", axis="X", verts=8)
    return z0 + h1 + h2


def roof_sawtooth(b, z0, bays=4, rh=1.7, ov=0.45, mat=None):
    mat = mat or b.roof_mat
    bw = (b.w + ov * 2) / bays
    x_start = b.x0 - ov
    y0, y1 = b.y0 - ov, b.y1 + ov
    # flat slab under the teeth
    b.sbox("ROOF_SAW_BASE", (b.w + ov * 2, b.d + ov * 2, 0.18), (0, 0, z0 + 0.09), "M_PC_Concrete")
    for i in range(bays):
        xa = x_start + i * bw
        xb = xa + bw
        # sloped panel rising toward +X
        b.sbetween("ROOF_SAW_PANEL_%02d" % i, (xa, 0, z0 + 0.18), (xb, 0, z0 + 0.18 + rh),
                   b.d + ov * 2, 0.16, mat)
        # glazed vertical strip at the high edge
        b.sbox("ROOF_SAW_GLASS_%02d" % i, (0.10, b.d + ov * 2, rh), (xb, 0, z0 + 0.18 + rh * 0.5), "M_PC_Glass_Green")
        # steel frame around the strip
        for yy in (y0 + 0.1, y1 - 0.1):
            b.sbox("ROOF_SAW_TRIM", (0.16, 0.10, rh + 0.14), (xb, yy, z0 + 0.18 + rh * 0.5), "M_PC_Steel_v2_Dark")
    # end caps
    for yy in (y0, y1):
        b.sbox("ROOF_SAW_CAP", (b.w + ov * 2, 0.16, 0.30), (0, yy, z0 + 0.24), b.wall_mat)
    return z0 + 0.18 + rh


def roof_dome(b, z0, radius=None, drum_h=1.2, mat=None):
    mat = mat or b.roof_mat
    radius = radius or min(b.w, b.d) * 0.34
    cx, cy = 0.0, 0.0
    ov = 0.45
    base = z0 + 0.24
    # плоская кровля под барабаном — иначе углы здания остаются открытыми
    b.sbox("DOME_ROOF_SLAB", (b.w + ov * 2, b.d + ov * 2, 0.24), (0, 0, z0 + 0.12), "M_PC_Concrete")
    # drum
    b.scyl("DOME_DRUM", radius * 1.02, drum_h, (cx, cy, base + drum_h * 0.5), b.wall_mat, verts=16)
    for i in range(12):
        a = 2 * math.pi * i / 12
        x = cx + math.cos(a) * radius * 0.99
        y = cy + math.sin(a) * radius * 0.99
        b.sbox("DOME_DRUM_PILASTER", (0.18, 0.18, drum_h), (x, y, base + drum_h * 0.5), "M_PC_Concrete")
    b.scyl("DOME_DRUM_CAP", radius * 1.07, 0.14, (cx, cy, base + drum_h + 0.03), "M_LS_Copper", verts=16)
    b.ssphere("DOME_FINIAL", 0.18, (cx, cy, base + drum_h + radius + 0.16), "M_PC_Bronze_Brass", 10, 6)
    b.scyl("DOME_SPIKE", 0.035, 0.9, (cx, cy, base + drum_h + radius + 0.65), "M_PC_Bronze_Brass", verts=6)
    # сам купол — движимая часть MECH_DOME (см. add_standard_mechs)
    return base + drum_h + radius


def roof_frame(b):
    """Стиль крыши, высота карниза и подъём конька — единый расчёт для всех."""
    z0 = b.z3 if b.floors >= 2 else b.z1
    rh = b.spec.get("roof_h", min(2.8, max(1.4, b.d * 0.42)))
    return b.spec.get("roof", "gable_x"), z0, rh


def _mansard_insets(b):
    """Отступ площадки мансарды от карниза и запас верхнего конька."""
    ix = min(1.15, b.w * 0.15)
    iy = min(1.00, b.d * 0.16)
    lx = b.w * 0.5 + 0.55 - ix
    ins2 = min(0.75, max(0.25, lx * 0.16))
    return ix, iy, ins2


def roof_surface_z(b, x, y):
    """Высота кровли в точке (x, y) в координатах здания.

    Нужна, чтобы дымоходы, вентиляторы, флюгеры и краны стояли на скате,
    а не висели на высоте конька.
    """
    style, z0, rh = roof_frame(b)
    ex = b.w * 0.5 + 0.55
    ey = b.d * 0.5 + 0.55

    if style == "flat":
        return z0 + 0.24

    if style == "saw":
        ov, bays = 0.45, 4
        r = rh * 0.62
        bw = (b.w + ov * 2) / bays
        t = (x + b.w * 0.5 + ov) / bw
        t = max(0.0, min(bays - 1e-6, t))
        return z0 + 0.18 + 0.18 + r * (t - math.floor(t))

    if style == "dome":
        radius = min(b.w, b.d) * 0.34
        base = z0 + 0.24
        rr = math.hypot(x, y)
        if rr <= radius:
            return base + 1.2 + math.sqrt(max(0.0, radius * radius - rr * rr))
        return base

    if style == "hip":
        r = rh * 0.85
        inset = min(b.w * 0.24, b.d * 0.30)
        rx = ex - inset
        ty = abs(y) / ey
        tx = 0.0 if abs(x) <= rx else (abs(x) - rx) / max(0.01, ex - rx)
        return z0 + r * (1.0 - min(1.0, max(ty, tx)))

    if style == "mansard":
        h1, h2 = rh * 0.55, rh * 0.42
        ix, iy, ins2 = _mansard_insets(b)
        lx, ly = ex - ix, ey - iy
        fx = (ex - abs(x)) / max(0.01, ex - lx)
        fy = (ey - abs(y)) / max(0.01, ey - ly)
        t = min(1.0, fx, fy)
        if t < 1.0:
            return z0 + h1 * (1.0 - t)
        rx2 = lx - ins2
        cy = 0.0
        ty = abs(y - cy) / ly
        tx = 0.0 if abs(x) <= rx2 else (abs(x) - rx2) / max(0.01, lx - rx2)
        return z0 + h1 + h2 * (1.0 - min(1.0, max(ty, tx)))

    if style == "gable_y":
        return z0 + rh * max(0.0, 1.0 - abs(x) / ey)

    return z0 + rh * max(0.0, 1.0 - abs(y) / ey)


# ---------------------------------------------------------------------------
# Facade details
# ---------------------------------------------------------------------------

def add_iron_band(b, z, axis="x", fixed=None, start=None, end=None, mat="M_PC_Steel_v2_Dark", rivets=True):
    if fixed is None:
        fixed = b.y0 if axis == "x" else b.x0
    if start is None:
        start = b.x0 if axis == "x" else b.y0
    if end is None:
        end = b.x1 if axis == "x" else b.y1
    out = b.wall_outward(axis, fixed)
    length = end - start
    center = (start + end) * 0.5
    if axis == "x":
        b.sbox("IRON_BAND", (length, 0.055, 0.16), (center, fixed + out.y * (b.t * 0.5 + 0.03), z), mat)
    else:
        b.sbox("IRON_BAND", (0.055, length, 0.16), (fixed + out.x * (b.t * 0.5 + 0.03), center, z), mat)
    if rivets:
        n = max(2, int(length / 0.75))
        for i in range(n + 1):
            a = start + length * i / n
            if axis == "x":
                p = (a, fixed + out.y * (b.t * 0.5 + 0.07), z)
            else:
                p = (fixed + out.x * (b.t * 0.5 + 0.07), a, z)
            b.scyl("RIVET", 0.035, 0.05, p, "M_PC_Bronze_Brass", axis=("Y" if axis == "x" else "X"), verts=6)


def add_quoins(b, z0, z1, mat="M_PC_Concrete_Limewash", step=0.62):
    for x in (b.x0, b.x1):
        for y in (b.y0, b.y1):
            z = z0
            i = 0
            while z < z1 - 0.15:
                h = min(step * (0.75 if i % 2 else 1.0), z1 - z)
                sx = 1 if x == b.x0 else -1
                sy = 1 if y == b.y0 else -1
                b.sbox("QUOIN", (0.42, 0.42, h), (x + sx * 0.10, y + sy * 0.10, z + h * 0.5), mat)
                z += h + 0.02
                i += 1


def add_downpipe(b, x, y, z_top, z_bottom=0.18, out=None, mat="M_LS_Copper"):
    if out is None:
        out = Vector((0, -1, 0))
    ox = out.x * (b.t * 0.5 + 0.10)
    oy = out.y * (b.t * 0.5 + 0.10)
    pts = [(x + ox, y + oy, z_top), (x + ox, y + oy + out.y * 0.16, z_top - 0.20),
           (x + ox + out.x * 0.16, y + oy + out.y * 0.16, z_top - 0.20),
           (x + ox + out.x * 0.16, y + oy + out.y * 0.16, z_bottom + 0.22),
           (x + ox + out.x * 0.16, y + oy + out.y * 0.16, z_bottom)]
    for i in range(len(pts) - 1):
        p1, p2 = Vector(pts[i]), Vector(pts[i + 1])
        d = p2 - p1
        if d.length < 0.01:
            continue
        axis = "Z" if abs(d.z) > abs(d.x) and abs(d.z) > abs(d.y) else ("X" if abs(d.x) > abs(d.y) else "Y")
        b.scyl("DOWNPIPE", 0.065, d.length, (p1 + p2) * 0.5, mat, axis=axis, verts=8)
    for i in range(1, len(pts)):
        b.ssphere("DOWNPIPE_ELBOW", 0.085, pts[i], mat, 8, 5)
    # brackets
    z = z_bottom + 0.55
    while z < z_top - 0.4:
        p = (x + ox + out.x * 0.10, y + oy + out.y * 0.10, z)
        b.sbox("PIPE_BRACKET", (0.22, 0.22, 0.08), p, "M_PC_Steel_v2_Dark")
        z += 1.55


def add_chimney(b, x, y, z_roof, height=2.0, size=0.72, mat="M_WIND_Brick_Soot"):
    b.sbox("CHIMNEY_STACK", (size, size, height + 0.8), (x, y, z_roof + height * 0.5 - 0.2), mat)
    b.sbox("CHIMNEY_CAP", (size + 0.18, size + 0.18, 0.16), (x, y, z_roof + height + 0.25), "M_PC_Steel_v2_Dark")
    b.sbox("CHIMNEY_BASE", (size + 0.35, size + 0.35, 0.35), (x, y, z_roof + 0.02), "M_PC_Brick_Red")
    b.scyl("CHIMNEY_PIPE", 0.16, 0.55, (x, y, z_roof + height + 0.55), "M_PC_IronRust", verts=10)
    # braces down the roof
    for sx in (-1, 1):
        b.sbetween("CHIMNEY_BRACE", (x + sx * size * 0.55, y, z_roof - 0.85),
                   (x + sx * size * 0.55, y, z_roof + height * 0.72), 0.07, 0.07, "M_PC_Steel_v2_Dark")


def add_awning(b, axis, fixed, along, width=2.8, depth=1.35, z_base=2.75, mat="M_PC_Fabric_Canvas"):
    out = b.wall_outward(axis, fixed)
    tip = Vector((0, 0, -0.36))
    p_wall_l = b.wall_point(axis, fixed, along - width * 0.5, z_base) + out * (b.t * 0.5 + 0.04)
    p_wall_r = b.wall_point(axis, fixed, along + width * 0.5, z_base) + out * (b.t * 0.5 + 0.04)
    p_tip_l = p_wall_l + out * depth + tip
    p_tip_r = p_wall_r + out * depth + tip
    # fabric
    b.sbetween("AWNING_CLOTH", (p_wall_l + p_wall_r) * 0.5, (p_tip_l + p_tip_r) * 0.5,
               width, 0.07, mat)
    # support arms + brackets
    for p, q in ((p_wall_l, p_tip_l), (p_wall_r, p_tip_r)):
        b.sbetween("AWNING_ARM", p, q, 0.06, 0.06, "M_PC_Steel_v2_Dark")
        b.sbetween("AWNING_STRUT", p + Vector((0, 0, -1.0)), q, 0.05, 0.05, "M_PC_Steel_v2_Dark")
        b.sbox("AWNING_BRACKET", (0.10, 0.22, 0.42), p + out * 0.11 + Vector((0, 0, 0.10)), "M_PC_Steel_v2_Dark")
    # valance
    b.sbetween("AWNING_VALANCE", p_tip_l + Vector((0, 0, -0.12)), p_tip_r + Vector((0, 0, -0.12)),
               width, 0.035, mat)


def add_wall_lamp(b, axis, fixed, along, z, out=None):
    out = out or b.wall_outward(axis, fixed)
    p = b.wall_point(axis, fixed, along, z) + out * (b.t * 0.5 + 0.02)
    b.sbox("LAMP_BRACKET", (0.08 if axis == "x" else 0.36, 0.36 if axis == "x" else 0.08, 0.08),
           p + out * 0.16, "M_PC_Steel_v2_Dark")
    b.scyl("LAMP_ROD", 0.035, 0.44, p + out * 0.34 + Vector((0, 0, 0.06)), "M_PC_Steel_v2_Dark",
           axis=("Y" if axis == "x" else "X"), verts=6)
    lp = p + out * 0.50 + Vector((0, 0, -0.05))
    b.sbox("LAMP_GLASS", (0.22, 0.22, 0.32), lp, "M_PC_Lantern")
    b.sbox("LAMP_CAP", (0.28, 0.28, 0.08), lp + Vector((0, 0, 0.20)), "M_PC_Bronze_Dark")
    b.sbox("LAMP_BASE", (0.24, 0.24, 0.06), lp + Vector((0, 0, -0.19)), "M_PC_Bronze_Dark")


def add_vent_hood(b, axis, fixed, along, z, out=None, size=0.65):
    out = out or b.wall_outward(axis, fixed)
    p = b.wall_point(axis, fixed, along, z) + out * (b.t * 0.5 + 0.22)
    b.sbox("VENT_HOOD", (size, 0.40, size), p, "M_PC_Steel_v2_Dark")
    b.sbox("VENT_MOUTH", (size * 0.72, 0.06, size * 0.72), p + out * 0.23, "M_PC_IronRust")
    for i in range(3):
        b.sbox("VENT_LOUVER", (size * 0.68, 0.04, 0.045),
               p + out * 0.26 + Vector((0, 0, (i - 1) * size * 0.20)), "M_PC_Steel_v2")


def add_balcony(b, along=0.0, floor_top=None, width=2.6, depth=1.35, axis="x", fixed=None):
    fixed = b.y0 if fixed is None else fixed
    floor_top = b.z2 if floor_top is None else floor_top
    out = b.wall_outward(axis, fixed)
    center = b.wall_point(axis, fixed, along, floor_top) + out * depth * 0.5
    size = (width, depth, 0.16) if axis == "x" else (depth, width, 0.16)
    b.sbox("BALCONY_SLAB", size, center, "M_PC_Concrete")
    # brackets
    for s in (-1, 1):
        p = b.wall_point(axis, fixed, along + s * (width * 0.5 - 0.25), floor_top - 0.55)
        q = p + out * (depth * 0.75)
        b.sbetween("BALCONY_BRACKET", p, q, 0.10, 0.16, "M_PC_Steel_v2_Dark")
        b.sbetween("BALCONY_BRACE", p + Vector((0, 0, -0.55)), q, 0.08, 0.10, "M_PC_Steel_v2_Dark")
    # railing
    edge = center + out * (depth * 0.5 - 0.06)
    rail_y = edge
    if axis == "x":
        b.sbox("BALCONY_RAIL", (width, 0.06, 0.07), (center.x, rail_y.y, floor_top + 1.0), "M_PC_Bronze_Brass")
        for i in range(7):
            xx = along - width * 0.5 + width * i / 6
            b.scyl("BALCONY_POST", 0.025, 1.0, (xx, rail_y.y, floor_top + 0.5), "M_PC_Steel_v2_Dark", verts=6)
        for s in (-1, 1):
            xx = along + s * width * 0.5
            b.sbox("BALCONY_SIDE_RAIL", (0.06, depth, 0.07), (xx, center.y, floor_top + 1.0), "M_PC_Bronze_Brass")
    else:
        b.sbox("BALCONY_RAIL", (0.06, width, 0.07), (rail_y.x, center.y, floor_top + 1.0), "M_PC_Bronze_Brass")
        for i in range(7):
            yy = along - width * 0.5 + width * i / 6
            b.scyl("BALCONY_POST", 0.025, 1.0, (rail_y.x, yy, floor_top + 0.5), "M_PC_Steel_v2_Dark", verts=6)
        for s in (-1, 1):
            yy = along + s * width * 0.5
            b.sbox("BALCONY_SIDE_RAIL", (depth, 0.06, 0.07), (center.x, yy, floor_top + 1.0), "M_PC_Bronze_Brass")


def add_porch(b, width=3.2, depth=1.9, height=2.9):
    y_face = b.y0
    z_deck = b.base + 0.02
    b.sbox("PORCH_DECK", (width, depth, 0.16), (0, y_face - depth * 0.5, z_deck), "M_PC_Wood_Ochre")
    for s in (-1, 1):
        x = s * (width * 0.5 - 0.18)
        b.sbox("PORCH_POST", (0.18, 0.18, height), (x, y_face - depth + 0.18, z_deck + height * 0.5), "M_PC_Wood_Dark")
        b.sbox("PORCH_POST_BASE", (0.30, 0.30, 0.18), (x, y_face - depth + 0.18, z_deck + 0.09), "M_PC_Concrete")
    # porch roof
    b.sbetween("PORCH_ROOF", (0, y_face, z_deck + height), (0, y_face - depth - 0.25, z_deck + height - 0.28),
               width + 0.5, 0.14, b.roof_mat)
    b.sbox("PORCH_BEAM", (width, 0.14, 0.20), (0, y_face - 0.05, z_deck + height - 0.10), "M_PC_Wood_Dark")
    # steps
    for i in range(3):
        b.sbox("PORCH_STEP", (1.9, 0.34, 0.14), (0, y_face - depth - 0.17 - i * 0.30, 0.07 + (2 - i) * 0.14), "M_PC_Concrete")
    # rail
    for s in (-1, 1):
        x = s * width * 0.5
        b.sbox("PORCH_RAIL", (0.06, depth, 0.07), (x, y_face - depth * 0.5, z_deck + 1.0), "M_PC_Wood_Dark")
        for i in range(3):
            yy = y_face - 0.28 - i * (depth - 0.55) / 2.0
            b.scyl("PORCH_RAIL_POST", 0.025, 1.0, (x, yy, z_deck + 0.5), "M_PC_Wood_Dark", verts=6)


def add_bay_window(b, z_sill, w=2.2, h=1.8, out_depth=0.75, cx=0.0):
    y_face = b.y0
    zc = z_sill + h * 0.5
    b.sbox("BAY_BODY", (w, out_depth, h), (cx, y_face - out_depth * 0.5, zc), b.wall_mat)
    b.sbox("BAY_ROOF", (w + 0.25, out_depth + 0.25, 0.14), (cx, y_face - out_depth * 0.5, z_sill + h + 0.07), b.roof_mat)
    b.sbox("BAY_FLOOR", (w + 0.12, out_depth + 0.12, 0.14), (cx, y_face - out_depth * 0.5, z_sill - 0.07), "M_PC_Concrete")
    # corbels
    for s in (-1, 0, 1):
        b.sbox("BAY_CORBEL", (0.24, 0.55, 0.46), (cx + s * w * 0.34, y_face - out_depth * 0.55, z_sill - 0.24), "M_PC_Concrete")
    # front and side glass
    b.sbox("BAY_GLASS", (w - 0.28, 0.04, h - 0.28), (cx, y_face - out_depth - 0.01, zc), "M_PC_Glass")
    for s in (-1, 1):
        b.sbox("BAY_GLASS_SIDE", (0.04, out_depth - 0.24, h - 0.28), (cx + s * (w * 0.5 - 0.02), y_face - out_depth * 0.5, zc), "M_PC_Glass")
    # frame bars
    b.sbox("BAY_MULLION", (0.06, out_depth + 0.04, h), (cx, y_face - out_depth * 0.5, zc), "M_PC_Wood_Dark")
    b.sbox("BAY_TRANSOM", (w, out_depth + 0.04, 0.06), (cx, y_face - out_depth * 0.5, zc), "M_PC_Wood_Dark")


def add_dormer(b, x, z_roof, rh=1.2, w=1.5, d=1.4, z_base=0.0):
    # simple gabled dormer on the front slope
    y = b.y0 + b.d * 0.28
    zc = z_roof + z_base
    b.sbox("DORMER_BODY", (w, d, rh), (x, y, zc + rh * 0.5), b.wall_mat)
    A = (x - w * 0.5 - 0.15, y - d * 0.5 - 0.15, zc + rh)
    B = (x + w * 0.5 + 0.15, y - d * 0.5 - 0.15, zc + rh)
    C = (x + w * 0.5 + 0.15, y + d * 0.5 + 0.15, zc + rh)
    D = (x - w * 0.5 - 0.15, y + d * 0.5 + 0.15, zc + rh)
    E = (x - w * 0.5 - 0.15, y, zc + rh + 0.75)
    F = (x + w * 0.5 + 0.15, y, zc + rh + 0.75)
    b.sprism("DORMER_ROOF", [A, B, C, D, E, F],
             [(0, 1, 2, 3), (0, 1, 5, 4), (2, 3, 4, 5), (0, 3, 4), (1, 2, 5)], (0, 0, 0), b.roof_mat)
    b.sbox("DORMER_WINDOW", (w - 0.3, 0.05, rh - 0.3), (x, y - d * 0.5 - 0.02, zc + rh * 0.5), "M_PC_Glass")
    b.sbox("DORMER_FRAME", (w - 0.2, 0.06, 0.06), (x, y - d * 0.5 - 0.03, zc + rh * 0.78), "M_PC_Wood_Dark")


def add_ladder(b, x, y, z0, z1, out=None, mat="M_PC_Steel_v2_Dark"):
    out = out or Vector((0, -1, 0))
    for s in (-1, 1):
        p = Vector((x + s * 0.28, y, z0))
        q = Vector((x + s * 0.28, y, z1))
        b.sbetween("LADDER_RAIL", p, q, 0.06, 0.06, mat)
    z = z0 + 0.25
    while z < z1 - 0.1:
        b.scyl("LADDER_RUNG", 0.025, 0.56, (x, y, z), mat, axis="X", verts=6)
        z += 0.32
    for zz in (z0 + 0.6, (z0 + z1) * 0.5, z1 - 0.6):
        b.sbox("LADDER_BRACKET", (0.10, 0.22, 0.10), (x, y + out.y * 0.11, zz), mat)


# ---------------------------------------------------------------------------
# Interior furniture and machinery (static)
# ---------------------------------------------------------------------------

def prop_table(b, x, y, z, w=1.6, d=0.9, h=0.78, mat="M_PC_Wood_Ochre", chairs=0):
    b.sbox("TABLE_TOP", (w, d, 0.09), (x, y, z + h), mat)
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.sbox("TABLE_LEG", (0.08, 0.08, h), (x + sx * (w * 0.5 - 0.10), y + sy * (d * 0.5 - 0.10), z + h * 0.5), "M_PC_Wood_Dark")
    for i in range(chairs):
        cx = x - w * 0.5 - 0.45 if i % 2 == 0 else x + w * 0.5 + 0.45
        cy = y + (i // 2) * 0.65
        prop_chair(b, cx, cy, z, facing=1 if i % 2 == 0 else -1)


def prop_chair(b, x, y, z, facing=1):
    b.sbox("CHAIR_SEAT", (0.48, 0.48, 0.07), (x, y, z + 0.47), "M_PC_Wood_Dark")
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.sbox("CHAIR_LEG", (0.06, 0.06, 0.47), (x + sx * 0.19, y + sy * 0.19, z + 0.235), "M_PC_Wood_Dark")
    b.sbox("CHAIR_BACK", (0.48, 0.06, 0.55), (x, y + facing * 0.22, z + 0.78), "M_PC_Wood_Dark")


def prop_shelf(b, x, y, z, w=1.8, h=2.0, d=0.42, facing=1, mat="M_PC_Wood_Dark"):
    # facing +1: back against +Y wall, opens toward -Y
    back_y = y + facing * d * 0.5
    b.sbox("SHELF_BACK", (w, 0.06, h), (x, back_y, z + h * 0.5), mat)
    for sx in (-1, 1):
        b.sbox("SHELF_SIDE", (0.06, d, h), (x + sx * (w * 0.5 - 0.03), y, z + h * 0.5), mat)
    for i in range(4):
        b.sbox("SHELF_BOARD", (w - 0.10, d - 0.04, 0.06), (x, y, z + 0.28 + i * (h - 0.35) / 3.0), mat)
    # boxes on shelves
    for i in range(6):
        bx = x - w * 0.35 + (i % 3) * w * 0.30
        by = y + (i // 3) * 0.12
        b.sbox("SHELF_BOX", (0.34, 0.26, 0.28), (bx, by, z + 0.45 + (i % 3) * 0.02), "M_PC_Wood_Pine")


def prop_workbench(b, x, y, z, w=2.2, d=0.85, h=0.88):
    b.sbox("BENCH_TOP", (w, d, 0.12), (x, y, z + h), "M_PC_Wood_Ochre")
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.sbox("BENCH_LEG", (0.11, 0.11, h), (x + sx * (w * 0.5 - 0.14), y + sy * (d * 0.5 - 0.12), z + h * 0.5), "M_PC_Wood_Dark")
    b.sbox("BENCH_VISE", (0.28, 0.26, 0.30), (x + w * 0.32, y - d * 0.34, z + h + 0.15), "M_PC_Steel_v2_Dark")
    b.sbox("BENCH_TOOLBOX", (0.55, 0.30, 0.22), (x - w * 0.22, y + d * 0.10, z + h + 0.16), "M_PC_Steel_v2")
    b.scyl("BENCH_LAMP", 0.08, 0.32, (x + w * 0.05, y, z + h + 0.25), "M_PC_Lantern", verts=8)


def prop_anvil(b, x, y, z):
    b.sbox("ANVIL_BASE", (0.58, 0.44, 0.35), (x, y, z + 0.175), "M_PC_Wood_Dark")
    b.sbox("ANVIL_BODY", (0.82, 0.32, 0.28), (x, y, z + 0.49), "M_PC_Steel_v2_Dark")
    b.sbox("ANVIL_HORN", (0.42, 0.16, 0.16), (x + 0.52, y, z + 0.49), "M_PC_Steel_v2_Dark")
    b.sbox("ANVIL_HEEL", (0.28, 0.26, 0.14), (x - 0.43, y, z + 0.52), "M_PC_Steel_v2_Dark")


def prop_forge(b, x, y, z, w=1.5, d=1.0, h=1.0, facing=1):
    b.sbox("FORGE_HEARTH", (w, d, h), (x, y, z + h * 0.5), "M_WIND_Brick_Soot")
    b.sbox("FORGE_MOUTH", (w * 0.55, 0.10, h * 0.50), (x, y - facing * d * 0.52, z + h * 0.42), "M_PC_Lantern")
    b.sbox("FORGE_HOOD", (w + 0.30, d + 0.20, 0.38), (x, y, z + h + 0.19), "M_PC_Steel_v2_Dark")
    b.scyl("FORGE_FLUE", 0.20, 2.6, (x, y, z + h + 1.6), "M_PC_IronRust", verts=10)
    # tools
    b.sbox("FORGE_TOOL", (0.08, 0.55, 0.08), (x + w * 0.58, y, z + h + 0.10), "M_PC_IronRust")


def prop_bed(b, x, y, z, w=1.0, d=2.0, facing=1):
    b.sbox("BED_FRAME", (w, d, 0.18), (x, y, z + 0.42), "M_PC_Wood_Dark")
    b.sbox("BED_MATTRESS", (w - 0.10, d - 0.14, 0.22), (x, y, z + 0.62), "M_PC_Fabric_Cream")
    b.sbox("BED_HEAD", (w, 0.10, 0.95), (x, y + facing * (d * 0.5 - 0.05), z + 0.68), "M_PC_Wood_Dark")
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.sbox("BED_LEG", (0.10, 0.10, 0.42), (x + sx * (w * 0.5 - 0.08), y + sy * (d * 0.5 - 0.08), z + 0.21), "M_PC_Wood_Dark")
    b.sbox("BED_PILLOW", (w * 0.7, 0.38, 0.16), (x, y + facing * (d * 0.5 - 0.30), z + 0.80), "M_PC_Fabric_Cream")


def prop_desk(b, x, y, z, w=1.5, d=0.8, h=0.76):
    b.sbox("DESK_TOP", (w, d, 0.08), (x, y, z + h), "M_PC_Wood_Ochre")
    for sx in (-1, 1):
        b.sbox("DESK_PANEL", (0.08, d, h), (x + sx * (w * 0.5 - 0.06), y, z + h * 0.5), "M_PC_Wood_Dark")
    b.sbox("DESK_DRAWER", (0.55, 0.55, 0.22), (x + w * 0.22, y, z + h - 0.17), "M_PC_Wood_Dark")
    b.sbox("DESK_PAPER", (0.36, 0.28, 0.02), (x - w * 0.12, y, z + h + 0.05), "M_PC_Fabric_Cream")


def prop_bookshelf(b, x, y, z, w=2.2, h=2.4, d=0.45, facing=1):
    prop_shelf(b, x, y, z, w, h, d, facing, "M_PC_Wood_Dark")
    # colorful book rows
    colors = ["M_PC_Fabric_Bordeaux", "M_PC_Fabric_Green", "M_PC_Wood_Red", "M_PC_Wood_Blue"]
    for i in range(4):
        for k in range(7):
            bx = x - w * 0.38 + k * w * 0.11
            b.sbox("BOOK", (0.075, 0.30, 0.32), (bx, y - facing * 0.02, z + 0.55 + i * 0.50),
                   colors[(i + k) % len(colors)])


def prop_loom(b, x, y, z, w=1.7, d=1.1, h=1.9):
    for sx in (-1, 1):
        b.sbox("LOOM_SIDE", (0.12, d, h), (x + sx * w * 0.5, y, z + h * 0.5), "M_PC_Wood_Dark")
    b.sbox("LOOM_TOP", (w, 0.14, 0.14), (x, y, z + h), "M_PC_Wood_Dark")
    b.scyl("LOOM_ROLLER", 0.13, w + 0.15, (x, y - d * 0.30, z + h * 0.72), "M_PC_Wood_Ochre", axis="X", verts=10)
    b.scyl("LOOM_ROLLER", 0.13, w + 0.15, (x, y + d * 0.30, z + 0.55), "M_PC_Wood_Ochre", axis="X", verts=10)
    for i in range(9):
        xx = x - w * 0.38 + i * w * 0.095
        b.sbox("LOOM_WARP", (0.018, d * 0.58, 0.018), (xx, y, z + h * 0.66), "M_PC_Fabric_Cream")
    b.sbox("LOOM_CLOTH", (w * 0.82, d * 0.34, 0.04), (x, y + d * 0.10, z + h * 0.635), "M_PC_Fabric_Bordeaux")


def prop_vat(b, x, y, z, r=0.65, h=1.35, mat="M_LS_Copper"):
    b.scyl("VAT_BODY", r, h, (x, y, z + h * 0.5 + 0.35), mat, verts=14)
    b.scyl("VAT_RIM", r + 0.06, 0.10, (x, y, z + h + 0.36), "M_PC_Steel_v2_Dark", verts=14)
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.sbox("VAT_LEG", (0.10, 0.10, 0.35), (x + sx * r * 0.65, y + sy * r * 0.65, z + 0.175), "M_PC_Steel_v2_Dark")
    b.scyl("VAT_PIPE", 0.07, 1.5, (x + r + 0.11, y, z + 0.9), "M_LS_Copper", verts=8)


def prop_boiler(b, x, y, z, r=0.72, length=2.2, mat="M_LS_Boiler"):
    b.scyl("BOILER_BODY", r, length, (x, y, z + r + 0.42), mat, axis="X", verts=16)
    for s in (-1, 1):
        b.sbox("BOILER_SADDLE", (0.28, 0.90, 0.42), (x + s * length * 0.32, y, z + 0.21), "M_PC_Steel_v2_Dark")
    b.scyl("BOILER_DOME", 0.30, 0.30, (x, y, z + r * 1.85), mat, verts=12)
    b.scyl("BOILER_PIPE", 0.09, 2.6, (x - length * 0.55, y, z + r + 0.42), "M_LS_Copper", axis="X", verts=8)
    b.scyl("BOILER_GAUGE", 0.13, 0.10, (x + 0.5, y - r - 0.06, z + r + 0.55), "M_PC_Bronze_Brass", axis="Y", verts=10)


def prop_conveyor(b, x, y, z, length=3.2, w=0.8, h=0.8):
    b.sbox("CONV_FRAME", (length, w, 0.10), (x, y, z + h), "M_PC_Steel_v2_Dark")
    b.sbox("CONV_BELT", (length - 0.15, w - 0.10, 0.035), (x, y, z + h + 0.07), "M_PC_IronRust")
    for s in (-1, 1):
        b.sbox("CONV_SIDE", (length, 0.08, 0.18), (x, y + s * w * 0.5, z + h + 0.10), "M_PC_Steel_v2")
        for k in (-1, 1):
            b.sbox("CONV_LEG", (0.10, 0.10, h), (x + k * length * 0.42, y + s * w * 0.42, z + h * 0.5), "M_PC_Steel_v2_Dark")
    for i in range(5):
        b.scyl("CONV_ROLLER", 0.10, w - 0.10, (x - length * 0.38 + i * length * 0.19, y, z + h - 0.02),
               "M_PC_Steel_v2_Light", axis="Y", verts=10)
    b.sbox("CONV_CRATE", (0.55, 0.55, 0.50), (x + length * 0.12, y, z + h + 0.34), "M_PC_Wood_Pine")


def prop_crate(b, x, y, z, s=0.72):
    b.sbox("CRATE", (s, s, s), (x, y, z + s * 0.5), "M_PC_Wood_Pine")
    for k in (-1, 1):
        b.sbox("CRATE_BAND", (s + 0.04, 0.05, 0.06), (x, y, z + s * 0.5 + k * s * 0.28), "M_PC_Steel_v2_Dark")
        b.sbox("CRATE_BAND", (0.05, s + 0.04, 0.06), (x + k * s * 0.28, y, z + s * 0.5), "M_PC_Steel_v2_Dark")


def prop_barrel(b, x, y, z, r=0.34, h=0.92):
    b.scyl("BARREL", r, h, (x, y, z + h * 0.5), "M_PC_Wood_Ochre", verts=12)
    for k in (-1, 0, 1):
        b.scyl("BARREL_BAND", r + 0.025, 0.06, (x, y, z + h * 0.5 + k * h * 0.34), "M_PC_Steel_v2_Dark", verts=12)


def prop_kiln(b, x, y, z, r=0.9, h=1.8):
    b.scyl("KILN_BODY", r, h, (x, y, z + h * 0.5), "M_WIND_Brick_Soot", verts=14, radius2=r * 0.82)
    b.scyl("KILN_CAP", r * 0.9, 0.18, (x, y, z + h + 0.09), "M_PC_Steel_v2_Dark", verts=14)
    b.sbox("KILN_DOOR", (0.52, 0.12, 0.70), (x, y - r * 0.92, z + 0.45), "M_PC_IronRust")
    b.scyl("KILN_CHIMNEY", 0.16, 2.2, (x, y, z + h + 1.1), "M_PC_IronRust", verts=10)


def prop_press(b, x, y, z, w=1.4, d=1.2, h=2.3):
    for sx in (-1, 1):
        b.sbox("PRESS_FRAME", (0.16, d, h), (x + sx * w * 0.5, y, z + h * 0.5), "M_PC_Steel_v2_Dark")
    b.sbox("PRESS_TOP", (w + 0.2, d, 0.18), (x, y, z + h), "M_PC_Steel_v2_Dark")
    b.sbox("PRESS_BED", (w - 0.2, d - 0.1, 0.18), (x, y, z + 0.85), "M_PC_Steel_v2")
    b.sbox("PRESS_PLATEN", (w - 0.35, d - 0.25, 0.16), (x, y, z + 1.45), "M_PC_Steel_v2")
    b.scyl("PRESS_SCREW", 0.10, 0.9, (x, y, z + 1.95), "M_PC_Bronze_Brass", axis="Z", verts=10)


def prop_dynamo(b, x, y, z):
    b.sbox("DYNAMO_BASE", (1.6, 0.8, 0.45), (x, y, z + 0.225), "M_PC_Concrete")
    b.scyl("DYNAMO_BODY", 0.38, 1.1, (x, y, z + 0.80), "M_PC_Steel_v2", axis="X", verts=14)
    b.scyl("DYNAMO_COLLECTOR", 0.22, 0.25, (x + 0.65, y, z + 0.80), "M_PC_Bronze_Brass", axis="X", verts=12)
    b.sbox("DYNAMO_BELT", (0.05, 0.22, 1.1), (x - 0.55, y, z + 1.0), "M_PC_IronRust")


def prop_counter(b, x, y, z, w=2.2, d=0.6, h=1.05):
    b.sbox("COUNTER", (w, d, h), (x, y, z + h * 0.5), "M_PC_Wood_Ochre")
    b.sbox("COUNTER_TOP", (w + 0.1, d + 0.1, 0.09), (x, y, z + h + 0.04), "M_PC_Wood_Dark")
    b.sbox("COUNTER_SHELF", (w, d * 0.7, 0.06), (x, y + 0.12, z + h - 0.35), "M_PC_Wood_Dark")
    for i in range(5):
        b.sbox("COUNTER_GOOD", (0.22, 0.20, 0.24), (x - w * 0.36 + i * w * 0.18, y, z + h + 0.20),
               ["M_PC_Fabric_Canvas", "M_PC_Wood_Red", "M_PC_Fabric_Green"][i % 3])


def prop_stove(b, x, y, z):
    b.sbox("STOVE_BODY", (1.0, 0.8, 0.9), (x, y, z + 0.45), "M_PC_IronRust")
    b.sbox("STOVE_TOP", (1.1, 0.9, 0.08), (x, y, z + 0.94), "M_PC_Steel_v2_Dark")
    b.scyl("STOVE_PIPE", 0.12, 2.0, (x, y + 0.2, z + 1.8), "M_PC_IronRust", verts=10)
    b.scyl("STOVE_KETTLE", 0.22, 0.34, (x - 0.2, y, z + 1.10), "M_LS_Copper", axis="Z", verts=12)


def prop_crate_stack(b, x, y, z, n=3):
    for i in range(n):
        prop_crate(b, x + (i % 2) * 0.78, y + (i // 2) * 0.78, z + (i // 2) * 0.0, 0.70)


def prop_barrel_group(b, x, y, z, n=4):
    for i in range(n):
        prop_barrel(b, x + (i % 2) * 0.78, y + (i // 2) * 0.78, z)


# ---------------------------------------------------------------------------
# Mechanisms (separate moving objects, origin at the pivot)
# ---------------------------------------------------------------------------

def axis_vec(axis):
    return {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}[axis]


def axis_rotation(axis):
    if axis == "X":
        return Matrix.Rotation(math.radians(90), 4, "Y")
    if axis == "Y":
        return Matrix.Rotation(math.radians(90), 4, "X")
    return Matrix.Identity(4)


def mech_finish(b, parts, name, mode, axis, speed=0.0, amplitude=0.0, frequency=0.0, phase=0.0):
    ob = join_objects(parts, name, b.mech_coll)
    b.mech_objects.append(ob)
    b.move_records.append(dict(object=ob.name, mode=mode, axis=list(axis_vec(axis)),
                               speed=speed, amplitude=amplitude, frequency=frequency, phase=phase))
    return ob


def mech_fan(b, loc, axis="Z", radius=1.1, speed=120.0, name="MECH_FAN", duct=True, duct_len=0.8):
    loc = Vector(loc)
    R = axis_rotation(axis)
    parts = []
    parts.append(cyl(name + "_HUB", radius * 0.22, 0.28, loc, "M_PC_Steel_v2_Dark", b.mech_coll, axis=axis, verts=12, pivot=loc))
    parts.append(cyl(name + "_DISC", radius * 0.96, 0.06, loc + R @ Vector((0, 0, -0.10)),
                     "M_PC_Steel_v2", b.mech_coll, axis=axis, verts=18, pivot=loc))
    for i in range(5):
        a = 2 * math.pi * i / 5
        radial = R @ Vector((math.cos(a), math.sin(a), 0))
        p1 = loc + radial * radius * 0.18
        p2 = loc + radial * radius * 0.92 + R @ Vector((0, 0, 0.02))
        parts.append(box_between(name + "_BLADE", p1, p2, radius * 0.30, 0.055, "M_PC_Steel_v2", b.mech_coll, pivot=loc))
    # guard ring
    for i in range(10):
        a0 = 2 * math.pi * i / 10
        a1 = 2 * math.pi * (i + 1) / 10
        p1 = loc + R @ Vector((math.cos(a0) * radius, math.sin(a0) * radius, 0.12))
        p2 = loc + R @ Vector((math.cos(a1) * radius, math.sin(a1) * radius, 0.12))
        parts.append(box_between(name + "_GUARD", p1, p2, 0.05, 0.05, "M_PC_Steel_v2_Dark", b.mech_coll, pivot=loc))
    if duct:
        p = loc - axis_vec(axis) * (duct_len * 0.5)
        b.scyl(name + "_DUCT", radius * 1.02, duct_len, p, "M_PC_Steel_v2", axis=axis, verts=16)
    return mech_finish(b, parts, name, "spin", axis, speed=speed)


def mech_wheel(b, loc, axis="X", radius=1.5, width=0.30, speed=45.0, name="MECH_WHEEL",
               paddles=False, spokes=8, solid=False):
    loc = Vector(loc)
    R = axis_rotation(axis)
    parts = []
    if solid:
        parts.append(cyl(name + "_DISC", radius * 0.92, width * 0.55, loc, "M_PC_Steel_v2_Dark",
                         b.mech_coll, axis=axis, verts=20, pivot=loc))
    parts.append(cyl(name + "_HUB", radius * 0.16, width * 1.25, loc, "M_PC_Steel_v2_Dark",
                     b.mech_coll, axis=axis, verts=12, pivot=loc))
    for i in range(spokes):
        a = 2 * math.pi * i / spokes
        radial = R @ Vector((math.cos(a), math.sin(a), 0))
        p1 = loc + radial * radius * 0.12
        p2 = loc + radial * radius * 0.92
        parts.append(box_between(name + "_SPOKE", p1, p2, width * 0.22, width * 0.30,
                                 "M_PC_Wood_Dark", b.mech_coll, pivot=loc))
    # rim segments
    for i in range(16):
        a0 = 2 * math.pi * i / 16
        a1 = 2 * math.pi * (i + 1) / 16
        p1 = loc + R @ Vector((math.cos(a0) * radius, math.sin(a0) * radius, 0))
        p2 = loc + R @ Vector((math.cos(a1) * radius, math.sin(a1) * radius, 0))
        parts.append(box_between(name + "_RIM", p1, p2, width, 0.12, "M_PC_Wood_Dark", b.mech_coll, pivot=loc))
    if paddles:
        for i in range(12):
            a = 2 * math.pi * i / 12
            radial = R @ Vector((math.cos(a), math.sin(a), 0))
            p = loc + radial * radius
            parts.append(box(name + "_PADDLE", (width * 1.15, 0.10, 0.55), p + R @ Vector((0, 0, 0.0)),
                             "M_PC_Wood_Ochre", b.mech_coll, pivot=loc))
    return mech_finish(b, parts, name, "spin", axis, speed=speed)


def mech_gear_pair(b, loc, axis="X", radius=1.1, speed=40.0, name="MECH_GEARS"):
    loc = Vector(loc)
    a = gear(name + "_A", radius, 0.22, 16, radius * 0.16, loc,
             "M_PC_Steel_v2_Dark", b.mech_coll, axis=axis, pivot=loc)
    b.mech_objects.append(a)
    b.move_records.append(dict(object=a.name, mode="spin", axis=list(axis_vec(axis)),
                               speed=speed, amplitude=0.0, frequency=0.0, phase=0.0))
    off = axis_vec(axis).cross(Vector((0, 0, 1))) if axis != "Z" else Vector((1, 0, 0))
    if off.length < 0.1:
        off = Vector((1, 0, 0))
    off = off.normalized() * (radius * 1.55)
    loc2 = loc + off
    g = gear(name + "_B", radius * 0.82, 0.20, 13, radius * 0.14, loc2,
             "M_PC_Bronze_Brass", b.mech_coll, axis=axis, pivot=loc2)
    b.mech_objects.append(g)
    b.move_records.append(dict(object=g.name, mode="spin", axis=list(axis_vec(axis)),
                               speed=-speed, amplitude=0.0, frequency=0.0, phase=0.0))
    return a, g


def mech_sign(b, bracket, width=1.5, height=0.8, axis="X", name="MECH_SIGN"):
    bracket = Vector(bracket)
    parts = []
    board_center = bracket + Vector((0, 0, -0.95))
    parts.append(box(name + "_BOARD", (width, 0.10, height), board_center, "M_PC_Wood_Dark", b.mech_coll, pivot=bracket))
    parts.append(box(name + "_TRIM", (width + 0.12, 0.12, 0.07), board_center + Vector((0, 0, height * 0.5)),
                     "M_PC_Bronze_Brass", b.mech_coll, pivot=bracket))
    for sx in (-1, 1):
        p_top = bracket + Vector((sx * width * 0.35, 0, 0))
        p_board = board_center + Vector((sx * width * 0.35, 0, height * 0.45))
        parts.append(box_between(name + "_CHAIN", p_top, p_board, 0.035, 0.035,
                                 "M_PC_Steel_v2_Dark", b.mech_coll, pivot=bracket))
    return mech_finish(b, parts, name, "swing", axis, amplitude=7.0, frequency=0.28)


def mech_bell(b, yoke, radius=0.48, height=0.65, axis="X", name="MECH_BELL"):
    yoke = Vector(yoke)
    parts = []
    parts.append(cyl(name + "_BELL", radius, height, yoke + Vector((0, 0, -height * 0.5 - 0.15)),
                     "M_PC_Bronze_Brass", b.mech_coll, verts=14, pivot=yoke, radius2=radius * 0.55))
    parts.append(cyl(name + "_CROWN", radius * 0.42, 0.18, yoke + Vector((0, 0, -0.12)),
                     "M_PC_Bronze_Dark", b.mech_coll, verts=10, pivot=yoke))
    parts.append(cyl(name + "_CLAPPER", 0.05, 0.55, yoke + Vector((0, 0, -height - 0.20)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, verts=8, pivot=yoke))
    parts.append(sphere(name + "_CLAPPER_BALL", 0.09, yoke + Vector((0, 0, -height - 0.48)),
                        "M_PC_Steel_v2_Dark", b.mech_coll, 8, 5, pivot=yoke))
    return mech_finish(b, parts, name, "swing", axis, amplitude=24.0, frequency=0.35)


def mech_vane(b, mast_top, axis="Z", name="MECH_VANE"):
    mast_top = Vector(mast_top)
    parts = []
    parts.append(box(name + "_ARROW", (1.15, 0.06, 0.08), mast_top + Vector((0.15, 0, 0.18)),
                     "M_PC_Bronze_Brass", b.mech_coll, pivot=mast_top))
    parts.append(box(name + "_TAIL", (0.28, 0.05, 0.34), mast_top + Vector((-0.42, 0, 0.16)),
                     "M_PC_Bronze_Brass", b.mech_coll, pivot=mast_top))
    parts.append(box(name + "_FIN", (0.06, 0.34, 0.08), mast_top + Vector((0.72, 0, 0.18)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, pivot=mast_top))
    parts.append(box(name + "_NOSE", (0.18, 0.10, 0.10), mast_top + Vector((0.80, 0, 0.18)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, pivot=mast_top))
    parts.append(sphere(name + "_PIVOT", 0.07, mast_top + Vector((0, 0, 0.18)),
                        "M_PC_Steel_v2_Dark", b.mech_coll, 8, 5, pivot=mast_top))
    return mech_finish(b, parts, name, "spin", axis, speed=18.0)


def mech_piston(b, base, axis="Z", travel=0.42, name="MECH_PISTON"):
    base = Vector(base)
    parts = []
    parts.append(cyl(name + "_ROD", 0.10, 0.85, base + axis_vec(axis) * 0.42,
                     "M_PC_Steel_v2_Light", b.mech_coll, axis=axis, verts=10, pivot=base))
    parts.append(box(name + "_HEAD", (0.32, 0.32, 0.16), base + axis_vec(axis) * 0.88,
                     "M_PC_Steel_v2_Dark", b.mech_coll, pivot=base))
    return mech_finish(b, parts, name, "slide", axis, amplitude=travel, frequency=0.38)


def mech_bellows(b, hinge, axis="X", name="MECH_BELLOWS"):
    hinge = Vector(hinge)
    parts = []
    parts.append(box(name + "_BODY", (0.75, 0.55, 0.55), hinge + Vector((0.38, 0, -0.30)),
                     "M_PC_Wood_Dark", b.mech_coll, pivot=hinge))
    for i in range(4):
        parts.append(box(name + "_RIB", (0.06, 0.60, 0.06), hinge + Vector((0.12 + i * 0.18, 0, -0.14 - i * 0.08)),
                         "M_PC_Steel_v2_Dark", b.mech_coll, pivot=hinge))
    parts.append(box(name + "_NOZZLE", (0.18, 0.10, 0.10), hinge + Vector((0.82, 0, -0.48)),
                     "M_PC_IronRust", b.mech_coll, pivot=hinge))
    return mech_finish(b, parts, name, "swing", axis, amplitude=11.0, frequency=0.34)


def mech_grindstone(b, loc, axis="X", radius=0.55, name="MECH_GRINDSTONE"):
    loc = Vector(loc)
    parts = []
    parts.append(cyl(name + "_STONE", radius, 0.16, loc, "M_PC_Concrete",
                     b.mech_coll, axis=axis, verts=18, pivot=loc))
    parts.append(cyl(name + "_HUB", radius * 0.24, 0.30, loc, "M_PC_Steel_v2_Dark",
                     b.mech_coll, axis=axis, verts=10, pivot=loc))
    parts.append(cyl(name + "_HANDLE", 0.035, 0.55, loc + axis_vec(axis) * 0.18 + Vector((0, 0, radius * 0.65)),
                     "M_PC_Wood_Dark", b.mech_coll, axis="Z", verts=6, pivot=loc))
    return mech_finish(b, parts, name, "spin", axis, speed=95.0)


def mech_sawblade(b, loc, axis="X", radius=0.85, name="MECH_SAW"):
    loc = Vector(loc)
    parts = []
    parts.append(cyl(name + "_BLADE", radius, 0.05, loc, "M_PC_Steel_v2_Light",
                     b.mech_coll, axis=axis, verts=24, pivot=loc))
    for i in range(18):
        a = 2 * math.pi * i / 18
        R = axis_rotation(axis)
        p = loc + R @ Vector((math.cos(a) * radius * 1.02, math.sin(a) * radius * 1.02, 0))
        parts.append(box(name + "_TOOTH", (0.16, 0.08, 0.06), p, "M_PC_Steel_v2_Dark",
                         b.mech_coll, rot=(0, 0, a), pivot=loc))
    parts.append(cyl(name + "_HUB", 0.16, 0.18, loc, "M_PC_Bronze_Brass", b.mech_coll,
                     axis=axis, verts=10, pivot=loc))
    return mech_finish(b, parts, name, "spin", axis, speed=260.0)


def mech_pump_arm(b, pivot, axis="X", name="MECH_PUMP"):
    pivot = Vector(pivot)
    parts = []
    parts.append(box(name + "_BEAM", (2.6, 0.16, 0.18), pivot + Vector((0, 0, 0.0)),
                     "M_PC_Wood_Dark", b.mech_coll, pivot=pivot))
    parts.append(box(name + "_COUNTER", (0.55, 0.38, 0.55), pivot + Vector((-1.15, 0, -0.20)),
                     "M_PC_IronRust", b.mech_coll, pivot=pivot))
    parts.append(cyl(name + "_ROD", 0.06, 0.95, pivot + Vector((0.9, 0, -0.55)),
                     "M_PC_Steel_v2", b.mech_coll, axis="Z", verts=8, pivot=pivot))
    return mech_finish(b, parts, name, "swing", axis, amplitude=10.0, frequency=0.30)


def mech_waterwheel(b, loc, axis="X", radius=2.2, name="MECH_WATERWHEEL"):
    return mech_wheel(b, loc, axis, radius, width=0.42, speed=24.0, name=name, paddles=True, spokes=10)


def mech_crane(b, mast_top, arm_len=3.6, axis="Z", name="MECH_CRANE"):
    mast_top = Vector(mast_top)
    parts = []
    parts.append(box(name + "_JIB", (arm_len, 0.16, 0.16), mast_top + Vector((arm_len * 0.5, 0, 0)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, pivot=mast_top))
    parts.append(box(name + "_BRACE", (arm_len * 0.8, 0.10, 0.10), mast_top + Vector((arm_len * 0.42, 0, -0.65)),
                     "M_PC_Steel_v2", b.mech_coll, pivot=mast_top))
    parts.append(cyl(name + "_CABLE", 0.025, 2.0, mast_top + Vector((arm_len * 0.82, 0, -1.0)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, axis="Z", verts=6, pivot=mast_top))
    parts.append(box(name + "_HOOK", (0.22, 0.12, 0.30), mast_top + Vector((arm_len * 0.82, 0, -2.0)),
                     "M_PC_IronRust", b.mech_coll, pivot=mast_top))
    return mech_finish(b, parts, name, "swing", axis, amplitude=55.0, frequency=0.045)


def mech_roller(b, loc, axis="Y", radius=0.12, length=0.8, speed=180.0, name="MECH_ROLLER"):
    loc = Vector(loc)
    parts = [cyl(name + "_CYL", radius, length, loc, "M_PC_Steel_v2_Light",
                 b.mech_coll, axis=axis, verts=12, pivot=loc)]
    parts.append(cyl(name + "_AXLE", radius * 0.35, length * 1.5, loc, "M_PC_Steel_v2_Dark",
                     b.mech_coll, axis=axis, verts=8, pivot=loc))
    return mech_finish(b, parts, name, "spin", axis, speed=speed)


def mech_dome(b, center, radius=1.6, name="MECH_DOME"):
    center = Vector(center)
    seg, rings = 16, 5
    verts = [(center.x, center.y, center.z + radius)]
    for r in range(1, rings + 1):
        phi = (math.pi * 0.5) * (r / rings)
        rr = radius * math.sin(phi)
        zz = center.z + radius * math.cos(phi)
        for s in range(seg):
            a = 2 * math.pi * s / seg
            verts.append((center.x + math.cos(a) * rr, center.y + math.sin(a) * rr, zz))
    faces = []
    for s in range(seg):
        faces.append((0, 1 + s, 1 + (s + 1) % seg))
    for r in range(rings - 1):
        b0 = 1 + r * seg
        b1 = 1 + (r + 1) * seg
        for s in range(seg):
            s1 = (s + 1) % seg
            faces.append((b0 + s, b1 + s, b1 + s1, b0 + s1))
    shell = prism(name + "_SHELL", verts, faces, (0, 0, 0), b.roof_mat, b.mech_coll, pivot=center)
    # ribs and slit as separate objects joined into the shell
    parts = [shell]
    for s in range(8):
        a = 2 * math.pi * s / 8
        prev = Vector((center.x, center.y, center.z + radius))
        for r in range(1, rings + 1):
            phi = (math.pi * 0.5) * (r / rings)
            rr = radius * math.sin(phi) * 1.01
            zz = center.z + radius * math.cos(phi)
            p = Vector((center.x + math.cos(a) * rr, center.y + math.sin(a) * rr, zz))
            parts.append(box_between(name + "_RIB", prev, p, 0.06, 0.06, "M_LS_Copper", b.mech_coll, pivot=center))
            prev = p
    parts.append(box(name + "_SLIT", (0.46, 0.10, radius * 0.85), center + Vector((0, -radius * 0.60, radius * 0.42)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, pivot=center))
    return mech_finish(b, parts, name, "spin", "Z", speed=9.0)


def mech_armillary(b, pedestal_top, radius=0.55, name="MECH_ARMILLARY"):
    center = Vector(pedestal_top) + Vector((0, 0, radius + 0.10))
    parts = []
    for i, ax in enumerate(("X", "Y", "Z")):
        R = axis_rotation(ax)
        for k in range(18):
            a0 = 2 * math.pi * k / 18
            a1 = 2 * math.pi * (k + 1) / 18
            p1 = center + R @ Vector((math.cos(a0) * radius, math.sin(a0) * radius, 0))
            p2 = center + R @ Vector((math.cos(a1) * radius, math.sin(a1) * radius, 0))
            parts.append(box_between(name + "_RING", p1, p2, 0.035, 0.035, "M_PC_Bronze_Brass", b.mech_coll, pivot=center))
    parts.append(sphere(name + "_SUN", 0.09, center, "M_PC_Lantern", b.mech_coll, 8, 5, pivot=center))
    return mech_finish(b, parts, name, "spin", "Z", speed=12.0)


def mech_clock(b, face_center, radius=0.75, name="MECH_CLOCK"):
    face_center = Vector(face_center)
    parts = []
    # minute hand
    parts.append(box(name + "_MIN", (0.055, 0.03, radius * 0.78),
                     face_center + Vector((0, -0.02, radius * 0.34)), "M_PC_Steel_v2_Dark",
                     b.mech_coll, pivot=face_center))
    parts.append(box(name + "_MIN_TIP", (0.10, 0.03, 0.12),
                     face_center + Vector((0, -0.02, radius * 0.72)), "M_PC_Steel_v2_Dark",
                     b.mech_coll, pivot=face_center))
    ob1 = mech_finish(b, parts, name + "_MIN", "spin", "Y", speed=6.0)
    parts2 = []
    parts2.append(box(name + "_HOUR", (0.075, 0.03, radius * 0.52),
                      face_center + Vector((0, -0.05, radius * 0.22)), "M_PC_Bronze_Brass",
                      b.mech_coll, pivot=face_center))
    ob2 = mech_finish(b, parts2, name + "_HOUR", "spin", "Y", speed=0.5)
    return ob1, ob2


def mech_turbine(b, loc, axis="Z", radius=0.55, height=1.0, name="MECH_TURBINE"):
    loc = Vector(loc)
    parts = []
    parts.append(cyl(name + "_SHAFT", 0.07, height, loc, "M_PC_Steel_v2_Dark",
                     b.mech_coll, axis=axis, verts=8, pivot=loc))
    R = axis_rotation(axis)
    for i in range(8):
        a = 2 * math.pi * i / 8
        radial = R @ Vector((math.cos(a), math.sin(a), 0))
        p1 = loc + radial * radius * 0.22
        p2 = loc + radial * radius
        parts.append(box_between(name + "_BLADE", p1, p2, 0.10, 0.18, "M_PC_Steel_v2", b.mech_coll, pivot=loc))
    return mech_finish(b, parts, name, "spin", axis, speed=70.0)


def mech_hoist(b, jib_tip, drop=2.4, name="MECH_HOIST"):
    jib_tip = Vector(jib_tip)
    parts = []
    parts.append(cyl(name + "_CABLE", 0.03, drop, jib_tip + Vector((0, 0, -drop * 0.5)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, axis="Z", verts=6, pivot=jib_tip))
    parts.append(box(name + "_BLOCK", (0.30, 0.18, 0.38), jib_tip + Vector((0, 0, -drop)),
                     "M_PC_IronRust", b.mech_coll, pivot=jib_tip))
    parts.append(box(name + "_HOOK", (0.20, 0.10, 0.26), jib_tip + Vector((0, 0, -drop - 0.32)),
                     "M_PC_Steel_v2_Dark", b.mech_coll, pivot=jib_tip))
    return mech_finish(b, parts, name, "slide", "Z", amplitude=0.75, frequency=0.11)


# ---------------------------------------------------------------------------
# Standard assembly
# ---------------------------------------------------------------------------

def wall_centers(b):
    return (b.y0 + b.t * 0.5, b.y1 - b.t * 0.5,
            b.x0 + b.t * 0.5, b.x1 - b.t * 0.5)


def add_standard_walls(b):
    fy, by, lx, rx = wall_centers(b)
    floors = [(b.base, b.z1)]
    if b.floors >= 2:
        floors.append((b.z2, b.z3))
    for fi, (z0, z1) in enumerate(floors):
        tag = "F%d" % (fi + 1)
        b.add_wall("x", fy, b.x0, b.x1, z0, z1, b.wall_mat, tag + "_FRONT")
        b.add_wall("x", by, b.x0, b.x1, z0, z1, b.wall_mat, tag + "_BACK")
        b.add_wall("y", lx, b.y0, b.y1, z0, z1, b.wall_mat, tag + "_LEFT")
        b.add_wall("y", rx, b.y0, b.y1, z0, z1, b.wall_mat, tag + "_RIGHT")

    b.add_door("x", fy, 0.0, 1.30, 2.35, "FRONT")
    has_back_door = b.kind in ("factory", "warehouse", "trade", "workshop") or b.spec.get("back_door", False)
    if has_back_door:
        b.add_door("x", by, 0.0, 1.20, 2.30, "BACK")

    front_slots = [-b.w * 0.31, b.w * 0.31]
    if b.w >= 9.5:
        front_slots = [-b.w * 0.38, -b.w * 0.12, b.w * 0.12, b.w * 0.38]
    for x in front_slots:
        if abs(x) < 1.02:
            continue
        b.add_window("x", fy, x, b.base + 1.02, 0.98, 1.35,
                     shutters=b.spec.get("shutters", False), bars=True)
    back_slots = [-b.w * 0.28, b.w * 0.28] if b.w >= 8.0 else [0.0]
    for x in back_slots:
        if has_back_door and abs(x) < 1.0:
            continue
        b.add_window("x", by, x, b.base + 1.02, 0.92, 1.30, bars=False)
    side_slots = [-b.d * 0.24, b.d * 0.24] if b.d >= 8.5 else [0.0]
    for y in side_slots:
        b.add_window("y", lx, y, b.base + 1.02, 0.92, 1.30, bars=False)
        if b.w >= 7.0:
            b.add_window("y", rx, y, b.base + 1.02, 0.92, 1.30, bars=False)

    if b.floors >= 2:
        zs = b.z2 + 1.02
        upper_front = [-b.w * 0.32, 0.0, b.w * 0.32] if b.w >= 8.0 else [-b.w * 0.25, b.w * 0.25]
        for x in upper_front:
            if abs(x) < 0.95:
                continue
            b.add_window("x", fy, x, zs, 0.95, 1.32, shutters=b.spec.get("shutters", False), bars=True)
        for x in ([-b.w * 0.27, b.w * 0.27] if b.w >= 8.0 else [0.0]):
            if abs(x) >= 0.95:
                b.add_window("x", by, x, zs, 0.90, 1.28, bars=False)
        for y in ([-b.d * 0.23, b.d * 0.23] if b.d >= 7.5 else [0.0]):
            b.add_window("y", lx, y, zs, 0.90, 1.28, bars=False)
            if b.w >= 7.0:
                b.add_window("y", rx, y, zs, 0.90, 1.28, bars=False)


def add_exterior_details(b):
    fy, by, lx, rx = wall_centers(b)
    z_top = b.z3 if b.floors >= 2 else b.z1
    if b.spec.get("quoins", True):
        add_quoins(b, b.base, z_top)
    if b.spec.get("bands", True):
        add_iron_band(b, b.z1 - 0.22, "x", fy, b.x0, b.x1)
        add_iron_band(b, b.z1 - 0.22, "x", by, b.x0, b.x1, rivets=False)
        if b.floors >= 2:
            add_iron_band(b, b.z3 - 0.22, "x", fy, b.x0, b.x1)
    for x in (b.x0 + 0.34, b.x1 - 0.34):
        add_downpipe(b, x, fy - 0.05, z_top - 0.02, out=Vector((0, -1, 0)))
    if b.spec.get("awning", b.kind in ("trade", "workshop", "house")):
        add_awning(b, "x", fy, 0.0, width=min(3.4, b.w * 0.45), depth=1.25, z_base=b.base + 2.72)
    add_wall_lamp(b, "x", fy, 1.05, b.base + 2.45)
    add_wall_lamp(b, "x", fy, -1.05, b.base + 2.45)
    if b.spec.get("vents", True):
        add_vent_hood(b, "y", rx, b.d * 0.10, b.base + 2.15)
    if b.spec.get("porch", False):
        add_porch(b, width=min(3.6, b.w * 0.55), depth=1.95, height=2.9)
    if b.spec.get("bay", False):
        add_bay_window(b, b.base + 1.02, w=min(2.3, b.w * 0.30), h=1.8, out_depth=0.72, cx=b.w * 0.30)
    if b.spec.get("balcony", False) and b.floors >= 2:
        add_balcony(b, 0.0, b.z2, width=min(2.8, b.w * 0.38), depth=1.35)


def add_roof(b):
    style, z0, rh = roof_frame(b)
    if style == "gable_y":
        top = roof_gable(b, z0, rh, ridge_axis="y")
    elif style == "hip":
        top = roof_hip(b, z0, rh * 0.85)
    elif style == "flat":
        top = roof_flat(b, z0)
    elif style == "mansard":
        top = roof_mansard(b, z0, h1=rh * 0.55, h2=rh * 0.42)
    elif style == "saw":
        top = roof_sawtooth(b, z0, bays=4, rh=rh * 0.62)
    elif style == "dome":
        top = roof_dome(b, z0)
    else:
        top = roof_gable(b, z0, rh, ridge_axis="x")
    b.roof_top = top
    return top


def furnish_ground(b):
    z = b.base
    fy, by, lx, rx = wall_centers(b)
    back_y = b.y1 - b.t - 0.55
    kind = b.kind
    if kind == "house":
        prop_bed(b, rx - 0.90, back_y - 0.35, z, facing=1)
        prop_table(b, 0.30, back_y - 0.20, z, chairs=2)
        prop_stove(b, -1.20, back_y + 0.05, z)
        prop_shelf(b, rx - 0.55, fy + 1.35, z, w=1.6, h=1.9, d=0.40, facing=-1)
        prop_crate(b, 1.25, fy + 1.55, z)
    elif kind == "workshop":
        prop_workbench(b, lx + 1.7, back_y, z, w=2.2)
        prop_shelf(b, rx - 0.55, back_y, z, w=1.8, h=2.0, d=0.45, facing=1)
        prop_crate_stack(b, rx - 0.55, fy + 1.5, z)
        prop_barrel_group(b, 1.1, fy + 1.9, z, 2)
        prop_stove(b, lx + 2.2, back_y + 0.1, z)
    elif kind in ("forge", "metal"):
        prop_forge(b, lx + 1.0, back_y - 0.20, z, w=1.4, d=0.9, h=1.0, facing=1)
        prop_anvil(b, lx + 2.1, back_y - 0.55, z)
        prop_workbench(b, rx - 1.0, back_y, z, w=1.9)
        prop_barrel_group(b, rx - 0.55, fy + 1.5, z, 2)
        prop_crate(b, 1.30, fy + 1.80, z)
    elif kind == "factory":
        prop_conveyor(b, b.w * 0.28, back_y - 0.45, z, length=3.4)
        prop_boiler(b, lx + 1.25, back_y - 0.10, z)
        prop_workbench(b, rx - 1.2, back_y, z, w=2.0)
        prop_crate_stack(b, rx - 0.55, fy + 1.6, z, 3)
        prop_press(b, lx + 2.25, fy + 2.0, z)
    elif kind == "library":
        for x in (-b.w * 0.28, b.w * 0.28):
            prop_bookshelf(b, x, back_y, z, w=min(2.4, b.w * 0.30), h=2.35, d=0.44, facing=1)
        prop_desk(b, 0.0, back_y - 1.1, z, w=1.8)
        prop_table(b, b.w * 0.24, fy + 2.8, z, w=1.8, chairs=2)
        prop_bookshelf(b, rx - 0.55, back_y, z, w=1.5, h=2.0, d=0.42, facing=1)
    elif kind == "school":
        for i in range(4):
            prop_desk(b, -1.0 + (i % 2) * 1.7, back_y - 1.2 - (i // 2) * 1.5, z, w=1.25, d=0.65)
            prop_chair(b, -1.0 + (i % 2) * 1.7, back_y - 0.8 - (i // 2) * 1.5, z, facing=1)
        prop_bookshelf(b, rx - 0.55, back_y, z, w=1.8, h=2.2, d=0.44, facing=1)
        prop_table(b, b.w * 0.24, fy + 2.8, z, w=1.8)
    elif kind == "civic":
        prop_counter(b, 0.0, back_y - 0.15, z, w=min(3.0, b.w * 0.5))
        prop_desk(b, rx - 1.1, back_y - 0.8, z, w=1.5)
        prop_bookshelf(b, lx + 0.75, back_y, z, w=1.5, h=2.0, d=0.42, facing=1)
        prop_crate(b, rx - 0.55, fy + 1.5, z)
    elif kind == "utility":
        prop_boiler(b, 0.0, back_y - 0.25, z, r=0.78, length=2.4)
        prop_vat(b, lx + b.w * 0.22, fy + 2.1, z)
        prop_vat(b, rx - b.w * 0.22, fy + 2.1, z, mat="M_PC_IronRust")
        prop_workbench(b, rx - 1.0, back_y, z, w=1.8)
        prop_crate_stack(b, rx - 0.55, back_y - 1.6, z, 2)
    elif kind == "trade":
        prop_counter(b, -b.w * 0.28, back_y - 0.15, z, w=min(3.2, b.w * 0.55))
        prop_shelf(b, lx + 0.75, back_y, z, w=1.7, h=1.9, d=0.42, facing=1)
        prop_barrel_group(b, rx - 0.55, fy + 1.7, z, 2)
        prop_crate_stack(b, rx - 0.55, back_y - 1.5, z, 2)
        prop_table(b, b.w * 0.24, fy + 2.8, z, w=1.7, chairs=2)
    else:
        prop_table(b, b.w * 0.24, back_y - 0.8, z, w=1.6, chairs=2)
        prop_shelf(b, rx - 0.55, back_y, z, w=1.6, h=1.9, d=0.42, facing=1)
        prop_crate_stack(b, rx - 0.55, fy + 1.6, z, 2)


def furnish_upper(b):
    if b.floors < 2:
        return
    z = b.z2
    fy, by, lx, rx = wall_centers(b)
    back_y = b.y1 - b.t - 0.55
    kind = b.kind
    if kind == "house":
        prop_bed(b, rx - 0.85, back_y - 0.40, z, facing=1)
        prop_table(b, 0.4, back_y - 0.4, z, chairs=2)
        prop_shelf(b, lx + 1.55, back_y, z, w=1.5, h=1.9, d=0.40, facing=1)
        prop_crate(b, rx - 0.55, fy + 1.4, z)
    elif kind == "library":
        for x in (-b.w * 0.28, b.w * 0.28):
            prop_bookshelf(b, x, back_y, z, w=min(2.2, b.w * 0.28), h=2.2, d=0.42, facing=1)
        prop_desk(b, 0.0, back_y - 1.1, z, w=1.7)
        prop_table(b, b.w * 0.24, fy + 2.8, z, w=1.7, chairs=2)
    elif kind == "school":
        for i in range(3):
            prop_desk(b, -1.2 + (i % 2) * 1.8, back_y - 1.0 - (i // 2) * 1.4, z, w=1.2, d=0.62)
        prop_shelf(b, rx - 0.55, back_y, z, w=1.6, h=1.9, d=0.42, facing=1)
    elif kind in ("civic", "trade"):
        prop_desk(b, 0.0, back_y - 0.7, z, w=1.8)
        prop_shelf(b, rx - 0.55, back_y, z, w=1.7, h=1.9, d=0.42, facing=1)
        prop_table(b, b.w * 0.24, fy + 2.8, z, w=1.7, chairs=2)
    elif kind == "factory":
        prop_workbench(b, rx - 1.0, back_y, z, w=2.0)
        prop_loom(b, lx + 1.4, back_y - 0.45, z)
        prop_crate_stack(b, rx - 0.55, fy + 1.5, z, 2)
    else:
        prop_table(b, 0.0, back_y - 0.8, z, w=1.5, chairs=2)
        prop_shelf(b, rx - 0.55, back_y, z, w=1.5, h=1.8, d=0.40, facing=1)


def _prop_zone_hit(obj, zone):
    a = obj_aabb(obj)
    if a is None:
        return False
    lo, hi = a
    x0, x1, y0, y1, z0 = zone
    return not (hi.x < x0 or lo.x > x1 or hi.y < y0 or lo.y > y1 or hi.z < z0)


def clear_stair_zones(b, objects):
    """Убрать мебель из верхнего выхода лестницы и с подхода к первой ступени.

    Без этого лестница упирается в шкаф/стул, и наверху нет прохода.
    """
    removed = []
    info = getattr(b, "stair_info", None)
    if info is None:
        return removed
    # матрицы объектов обновляются только после апдейта вьюпорта — иначе
    # мебель меряется в локальных координатах и зона не находится
    bpy.context.view_layer.update()
    _hx0, hx1, _hy0, hy1 = info["hole"]
    zones = (
        # площадка наверху + шаг в комнату
        (hx1 - 0.05, hx1 + 1.80, info["land_y0"] - 0.25, hy1 + 0.45, info["z_top"] - 0.05),
        # подход к первой ступени снизу
        (info["sx0"] - 0.15, info["sx1"] + 0.15, info["sy0"] - 1.00, info["sy0"] + 0.05, b.base + 0.30),
    )
    # Собираем предметы в пространственные кластеры (стул = сиденье + ножки +
    # спинка) и убираем кластер целиком, иначе остаются ножки в воздухе.
    items = [o for o in objects if o is not None and o.name in bpy.data.objects and o.type == "MESH"]
    items = [o for o in items if obj_aabb(o) is not None]
    clusters = []
    for ob in items:
        a = obj_aabb(ob)
        target = None
        for cl in clusters:
            if any(aabb_gap(a, obj_aabb(o)) < 0.30 for o in cl):
                target = cl
                break
        if target is None:
            clusters.append([ob])
        else:
            target.append(ob)
    # транзитивное слияние, чтобы детали одного предмета не разъехались
    merged = True
    while merged:
        merged = False
        for i in range(len(clusters)):
            for j in range(i + 1, len(clusters)):
                if any(aabb_gap(obj_aabb(a), obj_aabb(b)) < 0.30
                       for a in clusters[i] for b in clusters[j]):
                    clusters[i].extend(clusters.pop(j))
                    merged = True
                    break
            if merged:
                break
    for items in clusters:
        if not any(_prop_zone_hit(o, z) for o in items for z in zones):
            continue
        for ob in items:
            name = ob.name
            try:
                b.static_objects.remove(ob)
            except ValueError:
                pass
            bpy.data.objects.remove(ob, do_unlink=True)
            removed.append(name)
    return removed


def add_standard_mechs(b):
    roof_top = b.roof_top
    style, z_wall, _rh = roof_frame(b)

    # Вентилятор и флюгер — только там, где есть ровная линия (конёк или
    # плита). На пилообразной и купольной кровле они стояли бы в воздухе.
    fan_spot = None
    vane_spot = None
    if style in ("gable_x", "hip", "mansard"):
        fan_spot, vane_spot = (-b.w * 0.24, 0.0), (b.w * 0.24, 0.0)
    elif style == "gable_y":
        fan_spot, vane_spot = (0.0, b.d * 0.24), (0.0, -b.d * 0.24)
    elif style == "flat":
        fan_spot, vane_spot = (-b.w * 0.24, 0.0), (b.w * 0.24, 0.0)

    equip_z = roof_surface_z(b, 0.0, 0.0)
    if fan_spot is not None:
        fx, fy = fan_spot
        fz = roof_surface_z(b, fx, fy)
        mech_fan(b, (fx, fy, fz + 0.55), axis="Z", radius=min(1.05, b.w * 0.10), speed=110.0,
                 name="MECH_ROOF_FAN", duct=True, duct_len=0.75)
        mx, my = vane_spot
        mz = roof_surface_z(b, mx, my)
        b.scyl("VANE_MAST", 0.07, 1.5, (mx, my, mz + 0.75), "M_PC_Steel_v2_Dark", verts=8)
        b.sbox("VANE_BASE", (0.28, 0.28, 0.12), (mx, my, mz + 0.02), "M_PC_Steel_v2_Dark")
        mech_vane(b, (mx, my, mz + 1.45), axis="Z", name="MECH_VANE")
    elif style == "dome":
        # вращающийся купол обсерватории — движимая часть на барабане
        radius = min(b.w, b.d) * 0.34
        mech_dome(b, (0.0, 0.0, z_wall + 0.24 + 1.2), radius=radius, name="MECH_DOME")

    kind = b.kind
    if kind in ("workshop", "factory", "metal", "forge"):
        gx, gy, gz = b.x1 - b.t - 1.0, b.y0 + 2.6, b.base + 1.05
        b.sbox("GEAR_STAND", (1.4, 0.40, 0.90), (gx, gy, b.base + 0.45), "M_PC_Steel_v2_Dark")
        b.scyl("GEAR_AXLE", 0.10, 1.0, (gx, gy, gz), "M_PC_Steel_v2_Light", axis="X", verts=10)
        mech_gear_pair(b, (gx, gy, gz), axis="X", radius=0.55, speed=48.0, name="MECH_GEARS")
        wx, wy, wz = b.x0 + b.t + 1.2, b.y1 - b.t - 1.0, b.base + 1.1
        b.sbox("FLYWHEEL_STAND", (0.50, 1.05, 0.70), (wx, wy, b.base + 0.35), "M_PC_Steel_v2_Dark")
        b.scyl("FLYWHEEL_AXLE", 0.08, 0.9, (wx, wy, wz), "M_PC_Steel_v2_Light", axis="X", verts=10)
        mech_wheel(b, (wx, wy, wz), axis="X", radius=0.75, width=0.22, speed=55.0,
                   name="MECH_FLYWHEEL", solid=True, spokes=8)
    if kind == "forge":
        hx, hy, hz = b.x0 + b.t + 1.9, b.y1 - b.t - 0.55, b.base + 1.05
        b.sbox("BELLOWS_FRAME", (0.95, 0.70, 1.05), (hx, hy, b.base + 0.52), "M_PC_Wood_Dark")
        mech_bellows(b, (hx - 0.35, hy, hz), axis="Y", name="MECH_BELLOWS")
        sx, sy, sz = b.x1 - b.t - 1.1, b.y1 - b.t - 0.80, b.base + 0.85
        b.sbox("GRIND_STAND", (0.55, 0.55, 0.85), (sx, sy, b.base + 0.42), "M_PC_Steel_v2_Dark")
        mech_grindstone(b, (sx, sy, sz), axis="X", radius=0.50, name="MECH_GRINDSTONE")
    if kind == "factory":
        cx, cy = b.w * 0.28, b.y1 - b.t - 0.55 - 0.45
        for i in range(3):
            mech_roller(b, (cx - 1.1 + i * 1.1, cy, b.base + 0.78), axis="Y",
                        radius=0.10, length=0.70, speed=150.0, name="MECH_CONV_ROLLER_%d" % i)
    if kind == "library":
        px, py = 0.0, b.y1 - b.t - 1.1
        b.sbox("ARMILLARY_PEDESTAL", (0.42, 0.42, 0.85), (px, py, b.base + 0.42), "M_PC_Bronze_Dark")
        b.scyl("ARMILLARY_ROD", 0.035, 0.78, (px, py, b.base + 1.20), "M_PC_Bronze_Brass", verts=8)
        mech_armillary(b, (px, py, b.base + 0.85), radius=0.58, name="MECH_ARMILLARY")
    if (kind == "school" or b.spec.get("bell", False)) and style not in ("saw", "dome"):
        bz = equip_z + 0.05
        b.sbox("BELL_YOKE_L", (0.16, 0.16, 1.2), (-0.55, 0.0, bz + 0.6), "M_PC_Steel_v2_Dark")
        b.sbox("BELL_YOKE_R", (0.16, 0.16, 1.2), (0.55, 0.0, bz + 0.6), "M_PC_Steel_v2_Dark")
        b.sbox("BELL_YOKE_TOP", (1.3, 0.16, 0.16), (0, 0.0, bz + 1.2), "M_PC_Steel_v2_Dark")
        mech_bell(b, (0, 0.0, bz + 1.18), radius=0.42, height=0.62, axis="X", name="MECH_BELL")
    if b.spec.get("clock", False):
        cx, cy = 0.0, b.y0 - 0.06
        cz = (b.z3 if b.floors >= 2 else b.z1) - 0.9
        b.scyl("CLOCK_FACE", 0.72, 0.10, (cx, cy, cz), "M_PC_Bronze_Dark", axis="Y", verts=20)
        b.scyl("CLOCK_RIM", 0.80, 0.06, (cx, cy - 0.03, cz), "M_PC_Bronze_Brass", axis="Y", verts=20)
        for i in range(12):
            a = 2 * math.pi * i / 12
            b.sbox("CLOCK_MARK", (0.05, 0.04, 0.10),
                   (cx + math.sin(a) * 0.62, cy - 0.08, cz + math.cos(a) * 0.62), "M_PC_Bronze_Brass")
        mech_clock(b, (cx, cy - 0.04, cz), radius=0.62, name="MECH_CLOCK")
    if kind == "utility":
        px, py = b.x0 + b.t + 1.7, b.y1 - b.t - 1.0
        b.sbox("PUMP_FRAME", (1.2, 0.70, 1.30), (px, py, b.base + 0.65), "M_PC_Steel_v2_Dark")
        b.scyl("PUMP_AXLE", 0.10, 1.2, (px, py, b.base + 1.30), "M_PC_Steel_v2_Light", axis="Y", verts=10)
        mech_pump_arm(b, (px, py, b.base + 1.30), axis="Y", name="MECH_PUMP_ARM")
    if b.spec.get("waterwheel", False):
        wy = 0.0
        wz = 2.3
        b.scyl("WATERWHEEL_AXLE", 0.12, 2.9, (b.x1 + 0.55, wy, wz), "M_PC_Steel_v2_Dark", axis="X", verts=10)
        b.sbox("WATERWHEEL_BRACKET", (1.2, 0.25, 0.25), (b.x1 + 0.55, wy, wz + 0.35), "M_PC_Steel_v2_Dark")
        mech_waterwheel(b, (b.x1 + 1.5, wy, wz), axis="X", radius=1.8, name="MECH_WATERWHEEL")
        b.sbox("WATER_TROUGH", (b.d * 0.7, 1.0, 0.40), (b.x1 + 1.5, 0, 0.20), "M_PC_Wood_Dark")
    if b.spec.get("crane", False):
        mx2 = None
        if style in ("gable_x", "hip", "mansard"):
            mx2, my2 = b.w * 0.24, 0.0
        elif style == "gable_y":
            mx2, my2 = 0.0, b.d * 0.24
        elif style == "flat":
            mx2, my2 = b.w * 0.24, b.d * 0.22
        if mx2 is not None:
            cz = roof_surface_z(b, mx2, my2)
            b.sbox("CRANE_PLATFORM", (1.8, 1.8, 0.18), (mx2, my2, cz + 0.09), "M_PC_Steel_v2_Dark")
            b.scyl("CRANE_MAST", 0.16, 3.2, (mx2, my2, cz + 0.18 + 1.6), "M_PC_Steel_v2_Dark", verts=10)
            b.sbox("CRANE_BASE", (0.8, 0.8, 0.22), (mx2, my2, cz + 0.18 + 0.11), "M_PC_Steel_v2_Dark")
            mech_crane(b, (mx2, my2, cz + 0.18 + 3.1), arm_len=3.2, axis="Z", name="MECH_CRANE")
        else:
            # пилообразная/купольная кровля не даёт площадки — кран ставим
            # во дворе у стены, как погрузочный
            gx, gy = b.x1 + 0.95, b.y1 - 1.5
            b.sbox("CRANE_YARD_BASE", (1.7, 1.7, 0.30), (gx, gy, b.base + 0.15), "M_PC_Concrete")
            b.scyl("CRANE_MAST", 0.16, 3.2, (gx, gy, b.base + 0.30 + 1.6), "M_PC_Steel_v2_Dark", verts=10)
            b.sbox("CRANE_BASE", (0.8, 0.8, 0.22), (gx, gy, b.base + 0.30 + 0.11), "M_PC_Steel_v2_Dark")
            mech_crane(b, (gx, gy, b.base + 0.30 + 3.1), arm_len=3.2, axis="Z", name="MECH_CRANE")
    if b.spec.get("hoist", False):
        z_wall = b.z3 if b.floors >= 2 else b.z1
        hz = z_wall - (0.6 if b.floors < 2 else 1.5)
        drop = 1.6 if b.floors < 2 else 2.4
        b.sbox("HOIST_BEAM", (0.16, 2.4, 0.20), (0, b.y0 - 1.2, hz), "M_PC_Steel_v2_Dark")
        b.sbetween("HOIST_BRACE", (0, b.y0 - 0.02, hz + 0.8), (0, b.y0 - 2.3, hz), 0.08, 0.08, "M_PC_Steel_v2_Dark")
        mech_hoist(b, (0, b.y0 - 2.3, hz - 0.05), drop=drop, name="MECH_HOIST")
    if b.spec.get("turbine", False):
        tx, ty = b.x0 + 1.2, b.y0 + 1.2
        b.sbox("TURBINE_FRAME", (0.8, 0.8, 0.9), (tx, ty, b.base + 0.45), "M_PC_Steel_v2_Dark")
        mech_turbine(b, (tx, ty, b.base + 1.35), axis="Z", radius=0.50, height=0.9, name="MECH_TURBINE")


def add_chimneys(b):
    if not b.spec.get("chimney", True):
        return
    style, _z0, _rh = roof_frame(b)
    if style == "dome":
        return
    if style == "gable_y":
        cx, cy = 0.0, b.d * 0.27
    elif style in ("flat", "saw"):
        cx, cy = b.w * 0.27, b.d * 0.20
    else:
        cx, cy = b.w * 0.27, 0.0
    z_roof = roof_surface_z(b, cx, cy)
    add_chimney(b, cx, cy, z_roof, height=b.spec.get("chimney_h", 2.2 if b.kind in ("factory", "utility") else 1.7))


def audit_building(b):
    bpy.context.view_layer.update()
    objs = [o for o in (b.static_objects + b.mech_objects + b.door_objects)
            if o is not None and o.name in bpy.data.objects and o.type == "MESH"]
    boxes = {}
    for o in objs:
        a = obj_aabb(o)
        if a is not None:
            boxes[o.name] = a
    issues = []
    # below-ground geometry
    for name, (lo, hi) in boxes.items():
        if lo.z < -0.035:
            issues.append("BELOW_GROUND %s z=%.3f" % (name, lo.z))
    # connectivity graph, rooted at objects that touch the ground slab
    names = list(boxes.keys())
    connected = set()
    for name in names:
        if boxes[name][0].z <= 0.08:
            connected.add(name)
    changed = True
    while changed:
        changed = False
        for name in names:
            if name in connected:
                continue
            for other in connected:
                if aabb_gap(boxes[name], boxes[other]) <= 0.065:
                    connected.add(name)
                    changed = True
                    break
    for name in names:
        if name not in connected:
            issues.append("ISOLATED %s" % name)
    # clearance checks (doors, stairs)
    prop_prefixes = ("TABLE", "CHAIR", "SHELF", "BENCH", "ANVIL", "FORGE", "BED", "DESK",
                     "BOOK", "LOOM", "VAT", "BOILER", "CONV_", "CRATE", "BARREL", "KILN",
                     "PRESS", "DYNAMO", "COUNTER", "STOVE", "KETTLE")
    for c in b.audit_clearances:
        center = Vector(c["center"])
        size = Vector(c["size"])
        cmin = center - size * 0.5
        cmax = center + size * 0.5
        box = (cmin, cmax)
        for name, a in boxes.items():
            if not name.startswith(prop_prefixes):
                continue
            if aabb_intersect(box, a, 0.01):
                issues.append("CLEARANCE %s blocked by %s" % (c["name"], name))
    # roof equipment must stand on the roof skin, not hover at ridge height
    roof_sit = {"CHIMNEY_BASE": 0.30, "VANE_BASE": 0.30, "MECH_ROOF_FAN_DUCT": 0.35,
                "CRANE_PLATFORM": 0.35, "BELL_YOKE_L": 0.30, "BELL_YOKE_R": 0.30}
    for name, (lo, hi) in boxes.items():
        base = name.split(".")[0]
        if base not in roof_sit:
            continue
        cx = (lo.x + hi.x) * 0.5
        cy = (lo.y + hi.y) * 0.5
        surf = roof_surface_z(b, cx, cy)
        if lo.z > surf + roof_sit[base]:
            issues.append("FLOATING_ROOF %s bottom=%.2f roof=%.2f" % (name, lo.z, surf))
    return issues


def parent_group(b, empty_name, objects, coll):
    empty = bpy.data.objects.new(empty_name, None)
    empty.empty_display_type = "PLAIN_AXES"
    empty.empty_display_size = 0.4
    coll.objects.link(empty)
    for ob in objects:
        if ob is None or ob.name not in bpy.data.objects:
            continue
        ob.parent = empty
        ob.matrix_parent_inverse = Matrix.Identity(4)
    return empty


def merge_static(b):
    groups = {}
    for ob in list(b.static_objects):
        if ob is None or ob.name not in bpy.data.objects:
            continue
        mat_name = ob.data.materials[0].name if ob.data.materials else "M_PC_Concrete"
        groups.setdefault(mat_name, []).append(ob)
    merged = []
    for mat_name, objs in groups.items():
        safe = mat_name.replace("M_", "").replace(" ", "_")
        ob = join_objects(objs, "STATIC_" + safe, b.static_coll)
        if ob is not None:
            merged.append(ob)
    return merged


def finalize_building(b):
    issues = audit_building(b)
    merged = merge_static(b)
    b.merged_static = merged
    root_empty = bpy.data.objects.new(b.id, None)
    root_empty.empty_display_type = "PLAIN_AXES"
    root_empty.empty_display_size = 1.0
    b.root.objects.link(root_empty)
    static_empty = parent_group(b, "STATIC", merged, b.static_coll)
    mech_empty = parent_group(b, "MECH", b.mech_objects, b.mech_coll)
    door_empty = parent_group(b, "DOORS", b.door_objects, b.door_coll)
    marker_empty = parent_group(b, "MARKERS", list(b.markers.values()), b.marker_coll)
    for e in (static_empty, mech_empty, door_empty, marker_empty):
        e.parent = root_empty
        e.matrix_parent_inverse = Matrix.Identity(4)
    b.root_empty = root_empty
    b.issues = issues
    return root_empty


def export_building(b, path):
    root = getattr(b, "root_empty", None)
    if root is None:
        finish = finalize_building(b)
    bpy.ops.object.select_all(action="DESELECT")
    stack = [root]
    while stack:
        ob = stack.pop()
        if ob.name in bpy.data.objects:
            ob.select_set(True)
            stack.extend(list(ob.children))
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=False,
        global_scale=1.0,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        path_mode="AUTO",
    )
    return path


def build(spec, scene, root_coll):
    b = Building(spec, scene, root_coll)
    build_ground_slab(b)
    add_standard_walls(b)
    b.build_walls()
    if b.floors >= 2:
        add_stairs(b)
        build_upper_slab(b, b.stair_info["hole"] if b.stair_info else None)
    z_top = b.z3 if b.floors >= 2 else b.z1
    build_ceiling(b, z_top)
    add_roof(b)
    add_exterior_details(b)
    add_chimneys(b)
    before_props = set(b.static_objects)
    furnish_ground(b)
    furnish_upper(b)
    if b.floors >= 2:
        clear_stair_zones(b, [o for o in b.static_objects if o not in before_props])
    add_standard_mechs(b)
    finalize_building(b)
    return b


def manifest_for(b):
    boxes = []
    for o in getattr(b, "merged_static", []) + b.mech_objects + b.door_objects:
        try:
            if o is None or o.name not in bpy.data.objects or o.type != "MESH":
                continue
            a = obj_aabb(o)
            if a is not None:
                boxes.append((a[0], a[1]))
        except ReferenceError:
            continue
    if boxes:
        lo = Vector((min(v[0].x for v in boxes), min(v[0].y for v in boxes), min(v[0].z for v in boxes)))
        hi = Vector((max(v[1].x for v in boxes), max(v[1].y for v in boxes), max(v[1].z for v in boxes)))
    else:
        lo = hi = Vector((0, 0, 0))
    return dict(
        id=b.id, name=b.name, kind=b.kind, w=b.w, d=b.d, floors=b.floors,
        roof=b.spec.get("roof", "gable_x"), roof_mat=b.roof_mat, wall_mat=b.wall_mat,
        bounds=[[lo.x, lo.y, lo.z], [hi.x, hi.y, hi.z]],
        doors=b.door_records, moves=b.move_records,
        markers={k: list(v.location) for k, v in b.markers.items()},
        audio=b.spec.get("audio", "boiler"),
        floor_height=b.floor_h, base_height=b.base,
        issues=list(getattr(b, "issues", [])),
    )
