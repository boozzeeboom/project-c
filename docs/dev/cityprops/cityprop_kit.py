# cityprop_kit.py (T-CITYPROP01)
# Генератор городского проп-пака: 100 пропсов (10 категорий x 10), Blender -> FBX.
# Запуск: exec(open(r"C:\Projects\ProjectC_client\docs\dev\cityprops\cityprop_kit.py",
#                  encoding="utf-8").read())   -- через blender-mcp execute_blender_code.
# .blend НЕ сохраняем (по задаче): источник правды -- этот файл + FBX в props/_src.
# Слоты материалов названы ровно именами Unity-ассетов M_PC_*; в Unity материалы
# назначает CityPropsPrefabBuilder по реестру путей (см. T-CITYPROP01.md).
# Координаты: Blender Z-up, фронт пропа -- -Y; низ в z=0, центр XZ в (0,0).
# После сборки каждый проп сдвигается в сетку 10x10 (шаг 4.5 м) для аудита и
# экспорта; в Unity билдер нормализует обратно (центр XZ -> 0, низ -> y=0).
import bpy, math, os
from mathutils import Vector

OUT_DIR = r"C:\Projects\ProjectC_client\Assets\_Project\Prefabs\City\props\_src"
GRID = 4.5

# ------------------------------------------------------------ материалы (превью)
_MATS = {}
def mat(name, rgb, rough=0.85, metal=0.0):
    if name in _MATS:
        return _MATS[name]
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    _MATS[name] = m
    return m

WOOD      = lambda n="M_PC_Wood": mat(n, (0.45, 0.30, 0.16))
CONC      = mat("M_PC_Concrete", (0.55, 0.54, 0.50))
CONC_LW   = mat("M_PC_Concrete_Limewash", (0.78, 0.74, 0.66))
STEEL     = mat("M_PC_Steel_v2", (0.42, 0.46, 0.50), 0.45, 0.85)
STEEL_D   = mat("M_PC_Steel_v2_Dark", (0.16, 0.17, 0.19), 0.5, 0.8)
STEEL_L   = mat("M_PC_Steel_v2_Light", (0.62, 0.65, 0.68), 0.4, 0.85)
SAFETY    = mat("M_PC_Steel_v2_Safety", (0.85, 0.55, 0.08), 0.55, 0.4)
RUST      = mat("M_PC_IronRust", (0.38, 0.22, 0.12), 0.9, 0.2)
BRONZE    = mat("M_PC_Bronze", (0.45, 0.30, 0.16), 0.45, 0.9)
BRASS     = mat("M_PC_Bronze_Brass", (0.62, 0.45, 0.20), 0.35, 0.95)
BRONZE_D  = mat("M_PC_Bronze_Dark", (0.25, 0.18, 0.11), 0.5, 0.85)
PLATE     = mat("M_PC_Plate", (0.50, 0.48, 0.44), 0.6, 0.6)
FAB_CAN   = mat("M_PC_Fabric_Canvas", (0.62, 0.55, 0.42))
FAB_CREAM = mat("M_PC_Fabric_Cream", (0.82, 0.76, 0.62))
FAB_BORD  = mat("M_PC_Fabric_Bordeaux", (0.45, 0.12, 0.16))
FAB_GREEN = mat("M_PC_Fabric_Green", (0.25, 0.38, 0.22))
FAB       = mat("M_PC_Fabric", (0.55, 0.48, 0.38))
PLAS_RED  = mat("M_PC_Plastic_Red", (0.72, 0.14, 0.10), 0.5)
RUBBER    = mat("M_PC_Plastic_Rubber", (0.08, 0.08, 0.09), 0.95)
GLASS_G   = mat("M_PC_Glass_Green", (0.35, 0.55, 0.42), 0.15, 0.1)
LANTERN   = mat("M_PC_Lantern", (0.95, 0.75, 0.45), 0.4)
FOLIAGE   = mat("M_PC_Foliage", (0.22, 0.42, 0.18))
BARK      = mat("M_PC_Bark", (0.32, 0.22, 0.14))
TERRAIN   = mat("M_PC_Terrain", (0.60, 0.50, 0.34))
TILES_SL  = mat("M_PC_Tiles_Slate", (0.30, 0.34, 0.40))
BRICK_R   = mat("M_PC_Brick_Red", (0.55, 0.25, 0.16))
WHITE_W   = mat("M_PC_Wood_White", (0.82, 0.78, 0.68))
OCHRE_W   = mat("M_PC_Wood_Ochre", (0.72, 0.48, 0.16))
GREEN_W   = mat("M_PC_Wood_Green", (0.28, 0.42, 0.24))
RED_W     = mat("M_PC_Wood_Red", (0.52, 0.20, 0.12))
PINE_W    = mat("M_PC_Wood_Pine", (0.72, 0.56, 0.34))
DARK_W    = mat("M_PC_Wood_Dark", (0.30, 0.19, 0.10))
PLAS_BLUE = mat("M_PC_Plastic_Blue", (0.16, 0.28, 0.55), 0.5)

def _finish(obj, material, col, smooth=False):
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    col.objects.link(obj)
    if material is not None:
        obj.data.materials.clear()
        obj.data.materials.append(material)
    if smooth:
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        try:
            bpy.ops.object.shade_smooth_by_angle(angle=math.radians(35))
        except Exception:
            bpy.ops.object.shade_smooth()
        obj.select_set(False)
    return obj

def _apply(obj):
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.select_set(False)

class Prop:
    """Контекст одного пропа: коллекция + хелперы примитивов (все размеры метры)."""
    def __init__(self, name, cat_col):
        self.name = name
        c = bpy.data.collections.new(name)
        cat_col.children.link(c)
        self.col = c
        self.objs = []
        self.n = 0

    def _nm(self, kind):
        self.n += 1
        return f"{self.name}_{kind}{self.n:02d}"

    def box(self, cx, cy, cz, dx, dy, dz, material, rot=(0, 0, 0), bevel=0.0):
        bpy.ops.mesh.primitive_cube_add(size=2.0, location=(cx, cy, cz),
                                        rotation=tuple(math.radians(a) for a in rot))
        o = bpy.context.active_object
        o.name = self._nm("box")
        o.scale = (dx / 2, dy / 2, dz / 2)
        if bevel > 0:
            mod = o.modifiers.new("bev", 'BEVEL')
            mod.width = bevel
            mod.segments = 1
            bpy.ops.object.modifier_apply(modifier=mod.name)
        _apply(o)
        self.objs.append(_finish(o, material, self.col))
        return o

    def cyl(self, cx, cy, cz, radius, depth, material, rot=(0, 0, 0), verts=14, r2=None):
        bpy.ops.mesh.primitive_cone_add(radius1=radius, radius2=radius if r2 is None else r2,
                                        depth=depth, vertices=verts,
                                        location=(cx, cy, cz),
                                        rotation=tuple(math.radians(a) for a in rot))
        o = bpy.context.active_object
        o.name = self._nm("cyl")
        _apply(o)
        self.objs.append(_finish(o, material, self.col, smooth=True))
        return o

    def sph(self, cx, cy, cz, sx, sy, sz, material, seg=12):
        bpy.ops.mesh.primitive_uv_sphere_add(radius=1.0, segments=seg, ring_count=max(6, seg // 2),
                                             location=(cx, cy, cz))
        o = bpy.context.active_object
        o.name = self._nm("sph")
        o.scale = (sx, sy, sz)
        _apply(o)
        self.objs.append(_finish(o, material, self.col, smooth=True))
        return o

    def torus(self, cx, cy, cz, major, minor, material, rot=(0, 0, 0), maj_seg=18, min_seg=8):
        bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor,
                                         major_segments=maj_seg, minor_segments=min_seg,
                                         location=(cx, cy, cz),
                                         rotation=tuple(math.radians(a) for a in rot))
        o = bpy.context.active_object
        o.name = self._nm("tor")
        _apply(o)
        self.objs.append(_finish(o, material, self.col, smooth=True))
        return o

    def tube(self, points, radius, material):
        cu = bpy.data.curves.new(self._nm("tube"), 'CURVE')
        cu.dimensions = '3D'
        cu.bevel_depth = radius
        cu.bevel_resolution = 2
        cu.fill_mode = 'FULL'
        sp = cu.splines.new('POLY')
        sp.points.add(len(points) - 1)
        for p, co in zip(sp.points, points):
            p.co = (*co, 1.0)
        o = bpy.data.objects.new(cu.name, cu)
        self.col.objects.link(o)
        bpy.ops.object.select_all(action='DESELECT')
        bpy.context.view_layer.objects.active = o
        o.select_set(True)
        bpy.ops.object.convert(target='MESH')
        o = bpy.context.active_object
        self.objs.append(_finish(o, material, self.col, smooth=True))
        return o

    def arc(self, cx, cy, cz, radius, material, tube_r=0.03, a0=0.0, a1=180.0, plane="XZ", n=9):
        pts = []
        for i in range(n):
            a = math.radians(a0 + (a1 - a0) * i / (n - 1))
            if plane == "XZ":
                pts.append((cx + radius * math.cos(a), cy, cz + radius * math.sin(a)))
            else:  # YZ
                pts.append((cx, cy + radius * math.cos(a), cz + radius * math.sin(a)))
        return self.tube(pts, tube_r, material)

    def sag(self, p0, p1, sag_amt, material, tube_r=0.025, n=11):
        pts = []
        for i in range(n):
            t = i / (n - 1)
            x = p0[0] + (p1[0] - p0[0]) * t
            y = p0[1] + (p1[1] - p0[1]) * t
            z = p0[2] + (p1[2] - p0[2]) * t - sag_amt * math.sin(math.pi * t)
            pts.append((x, y, z))
        return self.tube(pts, tube_r, material)

# ------------------------------------------------------------ общие детали
def slat_crate(p, w, d, h, material, batten, levels=3, open_top=False):
    t = 0.03
    for i in range(levels):
        z = 0.06 + i * (h - 0.12) / max(1, levels - 1)
        hh = (h - 0.12) / levels * 0.72
        p.box(0, -d/2 + t/2, z, w, t, hh, material)
        p.box(0,  d/2 - t/2, z, w, t, hh, material)
        p.box(-w/2 + t/2, 0, z, t, d, hh, material)
        p.box( w/2 - t/2, 0, z, t, d, hh, material)
    p.box(0, 0, t/2, w - 0.04, d - 0.04, 0.04, batten)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box(sx * (w/2 - 0.035), sy * (d/2 - 0.035), h/2, 0.07, 0.07, h, batten)
    if not open_top:
        p.box(0, 0, h - 0.015, w - 0.02, d - 0.02, 0.03, material)
    p.box(0, -d/2 - 0.005, h * 0.55, w * 0.5, 0.02, 0.09, batten)

def barrel(p, material, hoop, h=0.9, r=0.30, lid=True):
    p.cyl(0, 0, h/2, r, h, material, verts=18)
    for z in (0.18, 0.5, 0.82):
        p.torus(0, 0, z * h, r + 0.008, 0.016, hoop, maj_seg=24)
    if lid:
        p.cyl(0, 0, h + 0.02, r * 0.92, 0.04, material, verts=18)
        p.torus(0, 0, h + 0.045, 0.09, 0.015, hoop)

def post_pair(p, x0, x1, h, material, r=0.035, ball=False):
    for x in (x0, x1):
        p.cyl(x, 0, h/2, r, h, material, verts=12)
        p.cyl(x, 0, 0.03, r * 2.1, 0.06, material, verts=12)
        if ball:
            p.sph(x, 0, h + 0.05, 0.055, 0.055, 0.055, material, seg=10)

def wheel(p, cx, cy, cz, r, tire, hub, rot=(90, 0, 0)):
    # колесо плоскостью в XZ (ось вдоль Y после поворота X на 90)
    p.torus(cx, cy, cz, r * 0.82, r * 0.18, tire, rot=rot, maj_seg=20)
    p.cyl(cx, cy, cz, r * 0.22, 0.09, hub, rot=(90, 0, 0), verts=10)
    for a in (0, 60, 120):
        p.box(cx, cy, cz, r * 1.55, 0.035, 0.045, hub, rot=(0, 0, a))

# =================================================================== STREET
def bench_wood(p, back=True, seat_mat=None, leg_mat=None):
    seat_mat = seat_mat or WOOD()
    leg_mat = leg_mat or STEEL_D
    for i, y in enumerate((-0.19, -0.065, 0.06, 0.185)):
        p.box(0, y, 0.45, 1.9, 0.11, 0.04, seat_mat)
    for sx in (-0.8, 0.8):
        p.box(sx, 0, 0.225, 0.08, 0.5, 0.45, leg_mat)
        p.box(sx, -0.26, 0.27, 0.08, 0.06, 0.55, leg_mat, rot=(-18, 0, 0))
    if back:
        for sz in (0.68, 0.84, 1.0):
            p.box(0, 0.27, sz, 1.9, 0.04, 0.11, seat_mat, rot=(-12, 0, 0))

def bollard(p, material, band):
    p.cyl(0, 0, 0.05, 0.16, 0.10, material, verts=16)
    p.cyl(0, 0, 0.45, 0.085, 0.75, material, verts=16)
    p.cyl(0, 0, 0.74, 0.095, 0.07, band, verts=16)
    p.sph(0, 0, 0.845, 0.085, 0.085, 0.05, material, seg=12)

def planter(p, material, soil=True):
    p.box(0, 0, 0.28, 1.4, 0.55, 0.5, material, bevel=0.02)
    p.box(0, 0, 0.545, 1.24, 0.4, 0.03, BARK)
    if soil:
        for x in (-0.45, -0.15, 0.15, 0.45):
            p.sph(x, 0, 0.66, 0.15, 0.14, 0.12, FOLIAGE, seg=8)

BUILDERS = {}

def reg(cat, name):
    def deco(fn):
        BUILDERS.setdefault(cat, []).append((name, fn))
        return fn
    return deco

# ---------------------------------------------------------------- StreetFurniture
@reg("StreetFurniture", "PM_PROP_BENCH_WOOD_A")
def b(p): bench_wood(p, back=True)

@reg("StreetFurniture", "PM_PROP_BENCH_WOOD_B")
def b(p):
    bench_wood(p, back=False, seat_mat=DARK_W)
    p.box(0, 0, 0.47, 1.9, 0.55, 0.02, DARK_W)

@reg("StreetFurniture", "PM_PROP_BENCH_STONE_A")
def b(p):
    for sx in (-0.75, 0.75):
        p.box(sx, 0, 0.22, 0.22, 0.55, 0.44, CONC_LW)
    p.box(0, 0, 0.47, 1.9, 0.6, 0.08, CONC, bevel=0.015)
    p.box(0, 0, 0.04, 1.9, 0.66, 0.08, CONC)

@reg("StreetFurniture", "PM_PROP_BOLLARD_STEEL_A")
def b(p): bollard(p, STEEL_D, SAFETY)

@reg("StreetFurniture", "PM_PROP_BOLLARD_BRONZE_A")
def b(p): bollard(p, BRONZE_D, BRASS)

@reg("StreetFurniture", "PM_PROP_TRASH_BIN_STEEL_A")
def b(p):
    p.cyl(0, 0, 0.35, 0.26, 0.7, STEEL, verts=16)
    for z in (0.18, 0.38, 0.58):
        p.torus(0, 0, z, 0.265, 0.014, STEEL_D, maj_seg=20)
    p.cyl(0, 0, 0.725, 0.28, 0.05, STEEL_D, verts=16)
    p.cyl(0, 0, 0.06, 0.2, 0.12, STEEL_D, verts=16)
    p.box(0.1, -0.1, 0.77, 0.3, 0.3, 0.03, STEEL_D, rot=(0, 0, 8))

@reg("StreetFurniture", "PM_PROP_PLANTER_CONCRETE_A")
def b(p): planter(p, CONC)

@reg("StreetFurniture", "PM_PROP_PLANTER_WOOD_A")
def b(p):
    planter(p, OCHRE_W)
    p.box(0, 0, 0.1, 1.46, 0.6, 0.06, DARK_W)

@reg("StreetFurniture", "PM_PROP_BIKE_RACK_A")
def b(p):
    for x in (-0.5, 0.0, 0.5):
        p.arc(x, 0, 0.0, 0.42, STEEL, tube_r=0.028, a0=0, a1=180, plane="XZ", n=11)
        p.cyl(x - 0.42, 0, 0.06, 0.028, 0.12, STEEL, verts=10)
        p.cyl(x + 0.42, 0, 0.06, 0.028, 0.12, STEEL, verts=10)
    p.box(0, 0, 0.025, 1.9, 0.16, 0.05, STEEL_D)

@reg("StreetFurniture", "PM_PROP_FOUNTAIN_DRINKING_A")
def b(p):
    p.cyl(0, 0, 0.45, 0.16, 0.9, CONC, verts=14)
    p.cyl(0, 0, 0.93, 0.34, 0.08, CONC_LW, verts=18)
    p.cyl(0, 0, 0.985, 0.22, 0.03, STEEL_L, verts=18)
    p.cyl(0, -0.1, 1.02, 0.025, 0.14, BRASS, verts=10)
    p.sph(0, -0.1, 1.1, 0.035, 0.035, 0.03, BRASS, seg=8)
    p.cyl(0, 0, 0.05, 0.24, 0.1, CONC, verts=14)

# ---------------------------------------------------------------- Containers
@reg("Containers", "PM_PROP_CRATE_WOOD_A")
def b(p): slat_crate(p, 0.9, 0.6, 0.5, PINE_W, OCHRE_W)

@reg("Containers", "PM_PROP_CRATE_WOOD_B")
def b(p): slat_crate(p, 1.1, 0.7, 0.42, DARK_W, WOOD(), levels=2)

@reg("Containers", "PM_PROP_CRATE_STACK_A")
def b(p):
    slat_crate(p, 0.9, 0.6, 0.45, PINE_W, OCHRE_W)
    # верхние ящики стоят на крышке нижнего -- отдельные группы со сдвигом по z
    q = Prop.__new__(Prop)
    q.name = p.name; q.col = p.col; q.objs = p.objs; q.n = p.n
    slat_crate_shift(q, 0.45, 0.9, 0.6, 0.45, OCHRE_W, PINE_W)
    slat_crate_shift(q, 0.90, 0.7, 0.5, 0.4, WOOD(), DARK_W)
    p.n = q.n

def slat_crate_shift(p, cz0, w, d, h, material, batten, levels=3):
    # cz0 здесь -- верхняя граница нижнего ящика это база; вся группа выше базы
    base = cz0
    t = 0.03
    for i in range(levels):
        z = base + 0.06 + i * (h - 0.12) / max(1, levels - 1)
        hh = (h - 0.12) / levels * 0.72
        p.box(0, -d/2 + t/2, z, w, t, hh, material)
        p.box(0,  d/2 - t/2, z, w, t, hh, material)
        p.box(-w/2 + t/2, 0, z, t, d, hh, material)
        p.box( w/2 - t/2, 0, z, t, d, hh, material)
    p.box(0, 0, base + h - 0.015, w - 0.02, d - 0.02, 0.03, material)

@reg("Containers", "PM_PROP_BARREL_STEEL_A")
def b(p): barrel(p, STEEL, STEEL_D)

@reg("Containers", "PM_PROP_BARREL_WOOD_A")
def b(p):
    p.cyl(0, 0, 0.45, 0.27, 0.9, DARK_W, verts=14, r2=0.27)
    p.cyl(0, 0, 0.45, 0.30, 0.3, DARK_W, verts=14)  # выпирающий пояс середины
    for z in (0.15, 0.45, 0.78):
        p.torus(0, 0, z, 0.295 if z == 0.45 else 0.275, 0.018, RUST, maj_seg=22)
    p.cyl(0, 0, 0.915, 0.26, 0.03, WOOD(), verts=14)

@reg("Containers", "PM_PROP_BARREL_RUST_A")
def b(p): barrel(p, RUST, STEEL_D)

@reg("Containers", "PM_PROP_JERRYCAN_A")
def b(p):
    p.box(0, 0, 0.24, 0.34, 0.16, 0.46, SAFETY, bevel=0.03)
    p.box(0, 0, 0.36, 0.36, 0.18, 0.05, STEEL_D)
    p.torus(0, 0, 0.53, 0.07, 0.018, STEEL_D, rot=(0, 90, 0))
    p.cyl(0.12, 0, 0.5, 0.035, 0.06, STEEL_D, verts=10)

@reg("Containers", "PM_PROP_CHEST_METAL_A")
def b(p):
    p.box(0, 0, 0.22, 0.95, 0.5, 0.4, STEEL_D, bevel=0.02)
    p.cyl(0, 0, 0.42, 0.25, 0.95, STEEL, rot=(0, 90, 0), verts=14)
    for x in (-0.32, 0.32):
        p.box(x, 0, 0.32, 0.07, 0.54, 0.5, BRASS)
    p.box(0, -0.27, 0.36, 0.16, 0.03, 0.18, BRASS)
    p.torus(0, -0.28, 0.36, 0.045, 0.012, BRONZE_D, maj_seg=12)

@reg("Containers", "PM_PROP_SACK_PILE_A")
def b(p):
    for (x, y, z, rz) in ((-0.25, 0.1, 0.16, 20), (0.28, -0.05, 0.16, -35), (0, 0.02, 0.44, 70)):
        p.sph(x, y, z, 0.34, 0.24, 0.17, FAB_CAN, seg=10)
        p.torus(x, y, z + 0.13, 0.07, 0.025, FAB_BORD, rot=(0, 0, rz), maj_seg=10)

@reg("Containers", "PM_PROP_BOTTLE_GAS_A")
def b(p):
    p.cyl(0, 0, 0.55, 0.17, 1.0, STEEL, verts=16)
    p.sph(0, 0, 1.05, 0.17, 0.17, 0.12, STEEL, seg=12)
    p.cyl(0, 0, 1.18, 0.045, 0.12, BRASS, verts=10)
    p.torus(0, 0, 1.24, 0.06, 0.016, PLAS_RED, maj_seg=12)
    p.torus(0, 0, 0.75, 0.175, 0.014, SAFETY, maj_seg=18)
    p.cyl(0, 0, 0.05, 0.2, 0.1, STEEL_D, verts=14)

# ---------------------------------------------------------------- Market
@reg("Market", "PM_PROP_STALL_COUNTER_A")
def b(p):
    p.box(0, 0, 0.5, 2.2, 0.8, 0.08, DARK_W)
    p.box(0, 0, 0.28, 2.0, 0.65, 0.4, OCHRE_W)
    for sx in (-1.02, 1.02):
        for sy in (-0.32, 0.32):
            p.cyl(sx, sy, 0.25, 0.035, 0.5, STEEL_D, verts=10)
    p.box(-0.7, 0, 0.58, 0.5, 0.4, 0.08, PINE_W)
    p.box(0.65, 0.1, 0.57, 0.55, 0.35, 0.06, FAB_CREAM)

@reg("Market", "PM_PROP_STALL_CANOPY_A")
def b(p):
    for sx in (-1.1, 1.1):
        for sy in (-0.8, 0.8):
            p.cyl(sx, sy, 1.25, 0.035, 2.5, WOOD(), verts=10)
    p.box(0, 0, 2.62, 2.7, 2.1, 0.05, FAB_BORD, rot=(14, 0, 0))
    p.box(0, 0, 2.56, 2.7, 0.18, 0.04, FAB_CREAM, rot=(14, 0, 0))
    p.box(-1.3, 0, 2.45, 0.1, 2.0, 0.3, FAB_BORD, rot=(14, 0, 0))

@reg("Market", "PM_PROP_TABLE_MARKET_A")
def b(p):
    p.box(0, 0, 0.78, 1.8, 0.8, 0.05, PINE_W)
    for sx in (-0.78, 0.78):
        p.box(sx, -0.3, 0.38, 0.06, 0.06, 0.76, STEEL_D, rot=(10, 0, 0))
        p.box(sx, 0.3, 0.38, 0.06, 0.06, 0.76, STEEL_D, rot=(-10, 0, 0))
    p.box(0, 0, 0.2, 1.6, 0.05, 0.05, STEEL_D)

@reg("Market", "PM_PROP_BASKET_A")
def b(p):
    p.cyl(0, 0, 0.2, 0.34, 0.4, OCHRE_W, verts=12, r2=0.42)
    p.torus(0, 0, 0.4, 0.42, 0.025, DARK_W, maj_seg=16)
    for (x, y) in ((-0.15, 0.08), (0.1, -0.12), (0.18, 0.14), (-0.05, -0.05)):
        p.sph(x, y, 0.44, 0.09, 0.09, 0.085, PLAS_RED, seg=8)
    p.arc(0, 0, 0.4, 0.4, DARK_W, tube_r=0.02, plane="YZ", n=9)

@reg("Market", "PM_PROP_SCALE_STALL_A")
def b(p):
    p.box(0, 0, 0.45, 0.5, 0.4, 0.9, DARK_W)
    p.box(0, 0, 0.93, 0.06, 0.06, 0.12, BRASS)
    p.box(0, 0, 1.0, 1.1, 0.04, 0.04, BRASS)
    for sx in (-0.5, 0.5):
        p.tube([(sx, 0, 1.0), (sx, 0, 0.82)], 0.012, BRONZE_D)
        p.cyl(sx, 0, 0.8, 0.17, 0.03, BRASS, verts=14)
    p.sph(0, 0, 1.08, 0.05, 0.05, 0.07, BRASS, seg=8)

@reg("Market", "PM_PROP_AWNING_WALL_A")
def b(p):
    p.box(0, 0.28, 1.9, 2.4, 0.08, 0.5, CONC_LW)  # стена-основа
    p.box(0, -0.45, 1.72, 2.4, 1.5, 0.04, FAB_GREEN, rot=(28, 0, 0))
    for sx in (-1.05, 1.05):
        p.tube([(sx, 0.25, 1.95), (sx, -1.05, 1.35)], 0.02, STEEL_D)
        p.cyl(sx, -1.05, 0.68, 0.025, 1.36, STEEL_D, verts=8)

@reg("Market", "PM_PROP_SIGN_BOARD_AFRAME")
def b(p):
    for s in (-1, 1):
        p.box(0, s * 0.16, 0.42, 0.65, 0.04, 0.85, DARK_W, rot=(s * 16, 0, 0))
        p.cyl(0, 0, 0.86, 0.02, 0.7, IRON := STEEL_D, rot=(0, 90, 0), verts=8)
    p.box(0, -0.2, 0.42, 0.5, 0.02, 0.6, FAB_CREAM, rot=(-16, 0, 0))

@reg("Market", "PM_PROP_CART_HAND_A")
def b(p):
    p.box(0, 0, 0.62, 1.5, 0.9, 0.07, WOOD())
    for sy in (-0.4, 0.4):
        p.box(0, sy, 0.72, 1.5, 0.05, 0.14, OCHRE_W)
    wheel(p, -0.45, -0.52, 0.3, 0.3, RUBBER, STEEL_D)
    wheel(p, -0.45, 0.52, 0.3, 0.3, RUBBER, STEEL_D)
    p.tube([(0.6, -0.35, 0.65), (1.25, -0.4, 0.75)], 0.025, STEEL_D)
    p.tube([(0.6, 0.35, 0.65), (1.25, 0.4, 0.75)], 0.025, STEEL_D)
    p.box(0.68, -0.3, 0.18, 0.06, 0.06, 0.36, STEEL_D, rot=(0, 18, 0))
    p.box(0.68, 0.3, 0.18, 0.06, 0.06, 0.36, STEEL_D, rot=(0, 18, 0))
    slat_crate_at(p, -0.2, 0, 0.66, 0.8, 0.55, 0.35, PINE_W, DARK_W)

def slat_crate_at(p, cx, cy, base, w, d, h, material, batten, levels=2):
    t = 0.03
    for i in range(levels):
        z = base + 0.05 + i * (h - 0.1) / max(1, levels - 1)
        hh = (h - 0.1) / levels * 0.7
        p.box(cx, cy - d/2 + t/2, z, w, t, hh, material)
        p.box(cx, cy + d/2 - t/2, z, w, t, hh, material)
        p.box(cx - w/2 + t/2, cy, z, t, d, hh, material)
        p.box(cx + w/2 - t/2, cy, z, t, d, hh, material)

@reg("Market", "PM_PROP_CRATE_PRODUCE_A")
def b(p):
    slat_crate(p, 0.95, 0.65, 0.32, PINE_W, DARK_W, levels=2, open_top=True)
    for i, x in enumerate((-0.32, -0.11, 0.11, 0.32)):
        for y in (-0.15, 0.05):
            p.sph(x + (0.03 if i % 2 else -0.02), y, 0.36, 0.095, 0.095, 0.09,
                  OCHRE_W if (i % 2) else PLAS_RED, seg=8)

@reg("Market", "PM_PROP_UMBRELLA_MARKET_A")
def b(p):
    p.cyl(0, 0, 1.05, 0.03, 2.1, STEEL_D, verts=10)
    p.cyl(0, 0, 0.05, 0.2, 0.1, STEEL_D, verts=12)
    p.cyl(0, 0, 2.18, 0.02, 0.25, BRASS, verts=8)
    p.cyl(0, 0, 1.98, 0.95, 0.28, FAB_CREAM, verts=8, r2=0.06)
    p.cyl(0, 0, 1.9, 0.86, 0.05, FAB_GREEN, verts=8, r2=0.86)

# ---------------------------------------------------------------- Garden
@reg("Garden", "PM_PROP_FENCE_WOOD_A")
def b(p):
    for i in range(9):
        x = -1.0 + i * 0.25
        p.box(x, 0, 0.5, 0.09, 0.03, 1.0, PINE_W)
        p.cyl(x, 0, 1.03, 0.045, 0.06, PINE_W, verts=4, rot=(0, 0, 45))
    p.box(0, -0.035, 0.72, 2.2, 0.03, 0.1, OCHRE_W)
    p.box(0, -0.035, 0.3, 2.2, 0.03, 0.1, OCHRE_W)
    for x in (-0.95, 0.95):
        p.box(x, 0.03, 0.45, 0.09, 0.09, 0.9, DARK_W)

@reg("Garden", "PM_PROP_FENCE_IRON_A")
def b(p):
    for sx in (-1.05, 1.05):
        p.cyl(sx, 0, 0.55, 0.045, 1.1, STEEL_D, verts=10)
        p.sph(sx, 0, 1.13, 0.06, 0.06, 0.06, STEEL_D, seg=8)
    for i in range(11):
        x = -0.9 + i * 0.18
        p.cyl(x, 0, 0.5, 0.014, 1.0, STEEL_D, verts=6)
    p.box(0, 0, 0.95, 2.2, 0.035, 0.05, STEEL_D)
    p.box(0, 0, 0.25, 2.2, 0.035, 0.05, STEEL_D)

@reg("Garden", "PM_PROP_GATE_WOOD_A")
def b(p):
    for sx in (-0.65, 0.65):
        p.box(sx, 0, 0.55, 0.12, 0.12, 1.1, DARK_W)
        p.sph(sx, 0, 1.15, 0.08, 0.08, 0.08, DARK_W, seg=8)
    for z in (0.25, 0.55, 0.85):
        p.box(0, 0, z, 1.25, 0.035, 0.13, PINE_W)
    p.box(0, -0.03, 0.55, 1.35, 0.03, 0.1, OCHRE_W, rot=(0, 0, 32))

@reg("Garden", "PM_PROP_TRELLIS_A")
def b(p):
    for sx in (-0.7, 0.7):
        p.box(sx, 0, 0.85, 0.07, 0.07, 1.7, OCHRE_W)
    p.box(0, 0, 0.06, 1.5, 0.3, 0.12, CONC)
    for i in range(7):
        x = -0.6 + i * 0.2
        p.box(x, 0, 0.9, 0.035, 0.035, 1.6, PINE_W, rot=(0, 0, 0))
    for zz in (0.35, 0.8, 1.25, 1.62):
        p.box(0, 0, zz, 1.45, 0.035, 0.035, PINE_W)
    p.sph(-0.3, 0, 1.1, 0.3, 0.12, 0.35, FOLIAGE, seg=8)

@reg("Garden", "PM_PROP_BENCH_GARDEN_IRON_A")
def b(p):
    bench_wood(p, back=True, seat_mat=GREEN_W, leg_mat=STEEL_D)
    for sx in (-0.85, 0.85):
        p.arc(sx, 0, 0.45, 0.28, STEEL_D, tube_r=0.022, plane="YZ", n=9)

@reg("Garden", "PM_PROP_BIRD_BATH_A")
def b(p):
    p.cyl(0, 0, 0.05, 0.3, 0.1, CONC_LW, verts=14)
    p.cyl(0, 0, 0.45, 0.11, 0.7, CONC_LW, verts=12)
    p.cyl(0, 0, 0.82, 0.38, 0.1, CONC, verts=18)
    p.cyl(0, 0, 0.875, 0.3, 0.02, GLASS_G, verts=18)
    p.sph(0.15, 0.1, 0.9, 0.05, 0.04, 0.035, BRONZE, seg=8)

@reg("Garden", "PM_PROP_FLOWER_POT_A")
def b(p):
    p.cyl(0, 0, 0.2, 0.24, 0.4, BRICK_R, verts=12, r2=0.32)
    p.torus(0, 0, 0.42, 0.33, 0.03, BRICK_R, maj_seg=14)
    p.cyl(0, 0, 0.42, 0.29, 0.04, BARK, verts=12)
    p.sph(0, 0, 0.62, 0.3, 0.3, 0.24, FOLIAGE, seg=8)
    for (x, y, z) in ((-0.15, 0.1, 0.78), (0.12, -0.08, 0.82), (0.05, 0.16, 0.7)):
        p.sph(x, y, z, 0.05, 0.05, 0.05, PLAS_RED, seg=6)

@reg("Garden", "PM_PROP_WATERING_CAN_A")
def b(p):
    p.cyl(0, 0, 0.14, 0.16, 0.28, STEEL, verts=14)
    p.tube([(0.12, 0, 0.2), (0.38, 0, 0.3)], 0.028, STEEL)
    p.cyl(0.42, 0, 0.3, 0.07, 0.05, STEEL_D, rot=(0, 65, 0), verts=10)
    p.arc(0, 0, 0.28, 0.14, STEEL_D, tube_r=0.016, plane="XZ", n=9)
    p.torus(0, 0, 0.29, 0.05, 0.014, BRASS, maj_seg=10)

@reg("Garden", "PM_PROP_TOOL_BOX_A")
def b(p):
    p.box(0, 0, 0.16, 0.55, 0.28, 0.28, RED_W, bevel=0.02)
    p.box(0, 0, 0.32, 0.57, 0.3, 0.04, DARK_W)
    p.torus(0, 0, 0.4, 0.12, 0.02, STEEL_D, rot=(0, 90, 0), maj_seg=12)
    p.box(-0.15, 0.05, 0.42, 0.04, 0.04, 0.3, PINE_W, rot=(0, 25, 0))
    p.box(0.18, -0.04, 0.44, 0.05, 0.05, 0.26, STEEL_L, rot=(0, -20, 0))

@reg("Garden", "PM_PROP_LANTERN_GARDEN_A")
def b(p):
    p.cyl(0, 0, 0.5, 0.04, 1.0, BRONZE_D, verts=10)
    p.cyl(0, 0, 0.04, 0.14, 0.08, BRONZE_D, verts=12)
    p.box(0, 0, 1.12, 0.26, 0.26, 0.3, LANTERN)
    p.box(0, 0, 1.3, 0.34, 0.34, 0.05, BRONZE_D)
    p.cyl(0, 0, 1.38, 0.12, 0.1, BRONZE_D, verts=4, r2=0.02)
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.box(sx * 0.13, sy * 0.13, 1.12, 0.03, 0.03, 0.32, BRONZE_D)

# ---------------------------------------------------------------- InfraPipes
@reg("InfraPipes", "PM_PROP_PIPE_VALVE_A")
def b(p):
    p.cyl(0, 0, 0.55, 0.11, 1.1, STEEL, verts=14)
    p.cyl(0, 0, 0.12, 0.2, 0.24, STEEL_D, verts=12)
    p.cyl(0, 0, 0.72, 0.17, 0.07, RUST, verts=14)
    p.cyl(0, 0, 1.16, 0.035, 0.14, BRASS, verts=8)
    p.torus(0, 0, 1.24, 0.16, 0.022, SAFETY, rot=(90, 0, 0), maj_seg=16)
    for a in (0, 60, 120):
        p.box(0, 0, 1.19, 0.3, 0.03, 0.03, SAFETY, rot=(0, 0, a))
    p.cyl(0, -0.14, 0.55, 0.06, 0.2, STEEL, rot=(90, 0, 0), verts=10)
    p.cyl(0, -0.24, 0.55, 0.1, 0.05, RUST, rot=(90, 0, 0), verts=12)

@reg("InfraPipes", "PM_PROP_PIPE_ELBOW_A")
def b(p):
    p.arc(0, 0, 0.45, 0.45, STEEL, tube_r=0.09, a0=0, a1=90, plane="XZ", n=9)
    p.cyl(-0.45, 0, 0.45, 0.09, 0.5, STEEL, rot=(0, 90, 0), verts=12)
    p.cyl(0, 0, 0.72, 0.09, 0.5, STEEL, rot=(0, 0, 0), verts=12)
    p.cyl(-0.68, 0, 0.45, 0.14, 0.06, RUST, rot=(0, 90, 0), verts=12)
    p.cyl(0, 0, 0.98, 0.14, 0.06, RUST, verts=12)
    p.box(0, 0, 0.05, 0.3, 0.3, 0.1, CONC)

@reg("InfraPipes", "PM_PROP_PIPE_STACK_A")
def b(p):
    for sy in (-0.35, 0.35):
        p.box(0, sy, 0.07, 2.0, 0.14, 0.14, DARK_W)
    for (y, z) in ((-0.3, 0.3), (0, 0.3), (0.3, 0.3), (-0.15, 0.52), (0.15, 0.52)):
        p.cyl(0, y, z, 0.11, 2.0, STEEL if z < 0.4 else RUST, rot=(0, 90, 0), verts=12)
        p.cyl(-1.02, y, z, 0.13, 0.05, STEEL_D, rot=(0, 90, 0), verts=12)

@reg("InfraPipes", "PM_PROP_MANHOLE_A")
def b(p):
    p.cyl(0, 0, 0.025, 0.45, 0.05, CONC, verts=18)
    p.cyl(0, 0, 0.06, 0.36, 0.03, RUST, verts=18)
    p.tube([(0, -0.18, 0.085), (0, 0.18, 0.085)], 0.018, STEEL_D)
    p.box(0.2, 0.15, 0.08, 0.16, 0.05, 0.02, STEEL_D, rot=(0, 0, 30))

@reg("InfraPipes", "PM_PROP_DRAIN_GRATE_A")
def b(p):
    p.box(0, 0, 0.03, 1.0, 0.5, 0.06, STEEL_D)
    for i in range(7):
        x = -0.39 + i * 0.13
        p.box(x, 0, 0.065, 0.05, 0.42, 0.015, RUST)
    p.box(0, -0.22, 0.065, 0.9, 0.05, 0.015, STEEL)

@reg("InfraPipes", "PM_PROP_FIRE_HYDRANT_A")
def b(p):
    p.cyl(0, 0, 0.35, 0.14, 0.7, SAFETY, verts=12)
    p.cyl(0, 0, 0.74, 0.17, 0.08, STEEL_D, verts=12)
    p.sph(0, 0, 0.82, 0.12, 0.12, 0.09, SAFETY, seg=10)
    p.cyl(0, 0, 0.92, 0.04, 0.08, BRASS, verts=6)
    for (x, y) in ((0.16, 0), (-0.16, 0), (0, -0.16)):
        p.cyl(x, y, 0.45, 0.055, 0.14, BRASS, rot=(90, 0, 0) if y else (0, 90, 0), verts=10)
    p.cyl(0, 0, 0.04, 0.2, 0.08, STEEL_D, verts=12)

@reg("InfraPipes", "PM_PROP_PUMP_MANUAL_A")
def b(p):
    p.box(0, 0.15, 0.3, 0.45, 0.3, 0.6, STEEL_D)
    p.cyl(0, 0.05, 0.72, 0.09, 0.3, STEEL, rot=(55, 0, 0), verts=12)
    p.tube([(0.35, 0, 0.78), (0.75, 0, 0.95)], 0.03, WOOD())
    p.cyl(0.78, 0, 0.99, 0.035, 0.14, DARK_W, rot=(90, 0, 0), verts=8)
    p.cyl(0, -0.25, 0.45, 0.05, 0.5, STEEL, rot=(90, 0, 0), verts=10)
    p.cyl(0, -0.5, 0.42, 0.08, 0.04, RUST, rot=(90, 0, 0), verts=10)
    p.box(0, 0, 0.03, 0.7, 0.8, 0.06, CONC)

@reg("InfraPipes", "PM_PROP_TANK_SMALL_A")
def b(p):
    p.cyl(0, 0, 0.62, 0.42, 1.5, STEEL, rot=(0, 90, 0), verts=18)
    for sx in (-0.55, 0.55):
        p.box(sx, 0, 0.22, 0.12, 0.7, 0.44, STEEL_D)
        p.torus(sx, 0, 0.62, 0.43, 0.02, STEEL_D, rot=(0, 90, 0), maj_seg=20)
    p.cyl(0, 0, 1.08, 0.14, 0.16, STEEL_D, verts=12)
    p.torus(0, 0, 1.18, 0.09, 0.018, BRASS, maj_seg=12)
    p.cyl(0.8, 0, 0.5, 0.05, 0.35, BRONZE, rot=(0, 55, 0), verts=10)

@reg("InfraPipes", "PM_PROP_METER_BOX_A")
def b(p):
    p.box(0, 0, 0.75, 0.7, 0.35, 1.3, STEEL_D, bevel=0.02)
    p.box(0, -0.185, 0.8, 0.55, 0.02, 1.0, STEEL)
    p.cyl(0, -0.2, 1.05, 0.09, 0.03, GLASS_G, rot=(90, 0, 0), verts=12)
    p.box(0.15, -0.21, 0.55, 0.12, 0.03, 0.18, BRASS)
    p.box(0, 0, 1.43, 0.76, 0.4, 0.06, STEEL_D)
    p.cyl(-0.2, 0, 0.05, 0.06, 0.1, CONC, verts=8)
    p.cyl(0.2, 0, 0.05, 0.06, 0.1, CONC, verts=8)

@reg("InfraPipes", "PM_PROP_CABLE_SPOOL_A")
def b(p):
    for sx in (-0.42, 0.42):
        p.cyl(sx, 0, 0.55, 0.55, 0.06, DARK_W, rot=(0, 90, 0), verts=18)
    p.cyl(0, 0, 0.55, 0.2, 0.8, WOOD(), rot=(0, 90, 0), verts=14)
    for i in range(5):
        p.torus(-0.24 + i * 0.12, 0, 0.55, 0.3, 0.045, RUBBER, rot=(0, 90, 0), maj_seg=18)
    p.box(0, -0.45, 0.08, 0.9, 0.25, 0.16, DARK_W)

# ---------------------------------------------------------------- Signs
@reg("Signs", "PM_PROP_SIGN_POST_A")
def b(p):
    p.cyl(0, 0, 1.3, 0.04, 2.6, STEEL_D, verts=10)
    p.cyl(0, 0, 0.05, 0.16, 0.1, STEEL_D, verts=12)
    p.box(0, -0.03, 2.2, 0.95, 0.04, 0.5, PLATE, bevel=0.01)
    p.box(0, -0.055, 2.2, 0.85, 0.01, 0.4, FAB_CREAM)
    p.sph(0, 0, 2.66, 0.07, 0.07, 0.07, BRASS, seg=8)

@reg("Signs", "PM_PROP_SIGN_POST_DUAL_A")
def b(p):
    p.cyl(0, 0, 1.25, 0.045, 2.5, WOOD(), verts=10)
    p.box(0, 0, 2.15, 1.0, 0.04, 0.42, DARK_W)
    p.box(0.51, 0, 2.15, 0.04, 0.9, 0.42, DARK_W)
    p.box(0, -0.025, 2.15, 0.88, 0.01, 0.32, FAB_CAN)
    p.box(0.53, 0, 2.15, 0.01, 0.78, 0.32, FAB_CAN)
    p.box(0, 0, 2.42, 0.1, 0.1, 0.12, BRONZE)

@reg("Signs", "PM_PROP_SIGN_HANGING_A")
def b(p):
    p.cyl(-0.55, 0, 1.2, 0.045, 2.4, STEEL_D, verts=10)
    p.tube([(-0.55, 0, 2.35), (0.45, 0, 2.35)], 0.025, STEEL_D)
    p.tube([(-0.55, 0, 2.35), (-0.3, 0, 2.05)], 0.02, STEEL_D)
    for x in (-0.25, 0.25):
        p.tube([(x, 0, 2.35), (x, 0, 2.1)], 0.012, BRONZE_D)
    p.box(0, 0, 1.78, 0.85, 0.04, 0.6, BRONZE, bevel=0.015)
    p.box(0, 0, 1.78, 0.7, 0.045, 0.45, BRASS)

@reg("Signs", "PM_PROP_PLAQUE_LECTERN_A")
def b(p):
    p.box(0, 0.1, 0.5, 0.08, 0.08, 1.0, STEEL_D, rot=(18, 0, 0))
    p.box(0, -0.08, 1.02, 0.95, 0.65, 0.05, BRONZE, rot=(32, 0, 0))
    p.box(0, -0.11, 1.04, 0.82, 0.52, 0.015, BRASS, rot=(32, 0, 0))
    p.box(0, 0.3, 0.05, 0.5, 0.4, 0.1, CONC)

@reg("Signs", "PM_PROP_MILE_MARKER_A")
def b(p):
    p.cyl(0, 0, 0.5, 0.22, 1.0, CONC_LW, verts=4, rot=(0, 0, 45), r2=0.14)
    p.box(0, 0, 1.06, 0.3, 0.3, 0.12, CONC)
    p.box(0, -0.16, 0.72, 0.2, 0.02, 0.28, STEEL_D)
    p.box(0, 0, 0.05, 0.55, 0.55, 0.1, CONC)

@reg("Signs", "PM_PROP_DIRECTION_POST_A")
def b(p):
    p.cyl(0, 0, 1.15, 0.05, 2.3, DARK_W, verts=10)
    p.sph(0, 0, 2.36, 0.08, 0.08, 0.08, DARK_W, seg=8)
    for (z, rz, mat_) in ((2.05, 25, PINE_W), (1.75, -140, OCHRE_W), (1.45, 80, RED_W)):
        p.box(0.32, 0, z, 0.85, 0.035, 0.17, mat_, rot=(0, 0, rz))
        p.cyl(0.32 * math.cos(math.radians(rz)), 0.32 * math.sin(math.radians(rz)) * -1, z,
              0.1, 0.17, mat_, verts=3, rot=(0, 0, rz))

@reg("Signs", "PM_PROP_NOTICE_BOARD_A")
def b(p):
    for sx in (-0.75, 0.75):
        p.box(sx, 0, 0.75, 0.09, 0.09, 1.5, STEEL_D)
    p.box(0, 0, 1.45, 1.8, 0.05, 1.0, DARK_W)
    p.box(0, -0.035, 1.45, 1.6, 0.015, 0.85, FAB_CAN)
    p.box(-0.4, -0.045, 1.55, 0.5, 0.01, 0.6, FAB_CREAM, rot=(0, 0, 3))
    p.box(0.35, -0.045, 1.35, 0.45, 0.01, 0.5, FAB_GREEN)
    p.box(0, 0, 2.08, 2.05, 0.55, 0.06, TILES_SL, rot=(25, 0, 0))

@reg("Signs", "PM_PROP_STREET_NAME_A")
def b(p):
    p.cyl(0, 0, 1.35, 0.04, 2.7, STEEL_D, verts=10)
    p.sph(0, 0, 2.74, 0.065, 0.065, 0.065, STEEL_D, seg=8)
    p.box(0, 0, 2.3, 1.5, 0.04, 0.3, STEEL_L, bevel=0.01)
    p.box(0, 0, 1.9, 1.15, 0.04, 0.26, STEEL_L)
    p.box(0, -0.03, 2.3, 1.35, 0.01, 0.18, STEEL_D)
    p.box(0, -0.03, 1.9, 1.0, 0.01, 0.15, STEEL_D)

@reg("Signs", "PM_PROP_WARNING_SIGN_A")
def b(p):
    for a in (-25, 0, 25):
        x = math.sin(math.radians(a)) * 0.3
        p.box(x, 0, 0.45, 0.04, 0.04, 0.95, STEEL_D, rot=(0, a, 0))
    p.box(0, -0.05, 1.05, 0.7, 0.04, 0.7, SAFETY, rot=(-10, 0, 0))
    p.box(0, -0.075, 1.05, 0.45, 0.01, 0.45, STEEL_D, rot=(-10, 0, 0))

@reg("Signs", "PM_PROP_CLOCK_POST_A")
def b(p):
    p.cyl(0, 0, 1.25, 0.055, 2.5, STEEL_D, verts=12)
    p.cyl(0, 0, 0.06, 0.22, 0.12, STEEL_D, verts=12)
    p.cyl(0, 0, 2.55, 0.42, 0.1, BRONZE, rot=(90, 0, 0), verts=20)
    p.cyl(0, -0.06, 2.55, 0.36, 0.02, FAB_CREAM, rot=(90, 0, 0), verts=20)
    p.box(0, -0.08, 2.66, 0.04, 0.015, 0.22, BRONZE_D)
    p.box(0.1, -0.08, 2.48, 0.2, 0.015, 0.035, BRONZE_D)
    p.sph(0, 0, 3.05, 0.07, 0.07, 0.07, BRASS, seg=8)

# ---------------------------------------------------------------- Barriers
@reg("Barriers", "PM_PROP_BARRIER_CHAIN_A")
def b(p):
    post_pair(p, -1.1, 1.1, 0.95, STEEL_D, ball=True)
    p.sag((-1.1, 0, 0.9), (1.1, 0, 0.9), 0.22, STEEL, tube_r=0.02)

@reg("Barriers", "PM_PROP_BARRIER_ROPE_A")
def b(p):
    post_pair(p, -1.1, 1.1, 0.9, BRONZE_D, ball=True)
    p.sag((-1.1, 0, 0.85), (1.1, 0, 0.85), 0.18, FAB_BORD, tube_r=0.032)

@reg("Barriers", "PM_PROP_BARRIER_WOOD_A")
def b(p):
    p.box(-1.1, 0, 0.5, 0.14, 0.14, 1.0, DARK_W)
    p.box(1.15, 0, 0.32, 0.12, 0.12, 0.64, DARK_W)
    p.box(0, 0, 0.92, 2.5, 0.05, 0.16, OCHRE_W)
    p.box(-0.7, -0.03, 0.92, 0.4, 0.01, 0.17, PLAS_RED)
    p.box(0.6, -0.03, 0.92, 0.4, 0.01, 0.17, PLAS_RED)
    p.cyl(-1.1, 0, 0.92, 0.05, 0.2, STEEL_D, rot=(90, 0, 0), verts=8)

@reg("Barriers", "PM_PROP_CONE_TRAFFIC_A")
def b(p):
    p.box(0, 0, 0.03, 0.42, 0.42, 0.06, PLAS_RED)
    p.cyl(0, 0, 0.36, 0.17, 0.66, PLAS_RED, verts=14, r2=0.045)
    p.cyl(0, 0, 0.42, 0.125, 0.16, FAB_CREAM, verts=14, r2=0.10)

@reg("Barriers", "PM_PROP_CONE_STACK_A")
def b(p):
    for i in range(3):
        z = 0.16 + i * 0.3
        p.box(0, 0, z - 0.13, 0.42, 0.42, 0.06, PLAS_RED)
        p.cyl(0, 0, z, 0.17, 0.55, PLAS_RED, verts=14, r2=0.05)

@reg("Barriers", "PM_PROP_SAWBUCK_BARRIER_A")
def b(p):
    for sx in (-0.85, 0.85):
        p.box(sx, -0.22, 0.5, 0.07, 0.05, 1.1, DARK_W, rot=(28, 0, 0))
        p.box(sx, 0.22, 0.5, 0.07, 0.05, 1.1, DARK_W, rot=(-28, 0, 0))
        p.box(sx, 0, 0.32, 0.05, 0.55, 0.05, DARK_W)
    p.box(0, 0, 0.78, 2.1, 0.04, 0.14, PINE_W)
    p.box(-0.4, -0.025, 0.78, 0.5, 0.01, 0.15, STEEL)
    p.box(0.5, -0.025, 0.78, 0.5, 0.01, 0.15, STEEL)

@reg("Barriers", "PM_PROP_METAL_GATE_A")
def b(p):
    for sx in (-1.55, 1.55):
        p.box(sx, 0, 0.6, 0.12, 0.12, 1.2, STEEL_D)
        p.sph(sx, 0, 1.24, 0.075, 0.075, 0.075, STEEL_D, seg=8)
    for i in range(11):
        x = -1.35 + i * 0.27
        p.cyl(x, 0, 0.55, 0.016, 1.1, STEEL, verts=8)
    p.box(0, 0, 1.02, 3.0, 0.04, 0.07, STEEL)
    p.box(0, 0, 0.35, 3.0, 0.04, 0.07, STEEL)
    p.box(0, 0, 0.68, 3.0, 0.03, 0.05, STEEL)

@reg("Barriers", "PM_PROP_KERB_STONE_A")
def b(p):
    p.box(0, 0, 0.09, 2.4, 0.22, 0.18, CONC_LW, bevel=0.02)
    p.box(0, 0.13, 0.03, 2.4, 0.1, 0.06, CONC)

@reg("Barriers", "PM_PROP_RAMP_PLATE_A")
def b(p):
    p.box(0, 0, 0.22, 1.6, 2.2, 0.06, STEEL, rot=(0, 24, 0))
    for sx in (-0.78, 0.78):
        p.box(sx, 0, 0.3, 0.05, 2.2, 0.16, STEEL_D, rot=(0, 24, 0))
    p.box(0, 0.95, 0.04, 1.6, 0.3, 0.08, STEEL_D)

@reg("Barriers", "PM_PROP_CHAIN_POSTS_BRONZE_A")
def b(p):
    post_pair(p, -1.0, 1.0, 0.85, BRONZE, ball=True)
    p.sag((-1.0, 0, 0.78), (1.0, 0, 0.78), 0.2, BRASS, tube_r=0.018)

# ---------------------------------------------------------------- DepotWorkshop
@reg("DepotWorkshop", "PM_PROP_WORKBENCH_A")
def b(p):
    p.box(0, 0, 0.88, 2.0, 0.75, 0.08, DARK_W)
    for sx in (-0.9, 0.9):
        for sy in (-0.3, 0.3):
            p.box(sx, sy, 0.42, 0.09, 0.09, 0.84, STEEL_D)
    p.box(0, 0, 0.25, 1.85, 0.6, 0.04, PINE_W)
    p.box(-0.55, 0.15, 0.98, 0.3, 0.22, 0.14, RUST)
    p.box(-0.55, 0.28, 0.98, 0.3, 0.06, 0.16, STEEL)
    p.tube([(0.5, 0.2, 0.95), (0.5, 0.2, 1.1)], 0.02, BRASS)
    p.box(0.45, -0.1, 0.95, 0.45, 0.28, 0.05, OCHRE_W)

@reg("DepotWorkshop", "PM_PROP_TOOL_CABINET_A")
def b(p):
    p.box(0, 0, 0.62, 1.0, 0.5, 1.15, STEEL_D, bevel=0.015)
    for i in range(4):
        z = 0.32 + i * 0.26
        p.box(0, -0.26, z, 0.88, 0.015, 0.2, STEEL)
        p.cyl(0, -0.28, z, 0.015, 0.4, BRASS, rot=(0, 90, 0), verts=8)
    for sx in (-0.42, 0.42):
        p.cyl(sx, -0.15, 0.07, 0.06, 0.07, RUBBER, rot=(90, 0, 0), verts=10)
        p.cyl(sx, 0.15, 0.07, 0.06, 0.07, RUBBER, rot=(90, 0, 0), verts=10)

@reg("DepotWorkshop", "PM_PROP_STEP_LADDER_WOOD_A")
def b(p):
    for sx in (-0.26, 0.26):
        p.box(sx, -0.18, 0.62, 0.05, 0.09, 1.3, PINE_W, rot=(16, 0, 0))
        p.box(sx, 0.2, 0.6, 0.05, 0.09, 1.25, PINE_W, rot=(-12, 0, 0))
    for i in range(4):
        p.box(0, -0.34 + i * 0.09, 0.3 + i * 0.28, 0.55, 0.16, 0.035, OCHRE_W, rot=(16, 0, 0))
    p.box(0, 0, 1.28, 0.58, 0.3, 0.04, DARK_W)

@reg("DepotWorkshop", "PM_PROP_STEP_LADDER_STEEL_A")
def b(p):
    for sx in (-0.24, 0.24):
        p.box(sx, -0.22, 0.68, 0.045, 0.08, 1.45, STEEL, rot=(18, 0, 0))
        p.box(sx, 0.22, 0.66, 0.045, 0.08, 1.4, STEEL, rot=(-14, 0, 0))
    for i in range(5):
        p.box(0, -0.38 + i * 0.1, 0.32 + i * 0.27, 0.52, 0.15, 0.03, STEEL_D, rot=(18, 0, 0))
    p.box(0, 0, 1.42, 0.54, 0.34, 0.04, SAFETY)

@reg("DepotWorkshop", "PM_PROP_SCAFFOLD_SMALL_A")
def b(p):
    for sx in (-0.8, 0.8):
        for sy in (-0.4, 0.4):
            p.cyl(sx, sy, 1.0, 0.03, 2.0, STEEL, verts=8)
            p.cyl(sx, sy, 0.08, 0.055, 0.06, RUBBER, rot=(90, 0, 0), verts=10)
    for z in (0.6, 1.2, 1.95):
        p.tube([(-0.8, -0.4, z), (0.8, -0.4, z)], 0.022, STEEL)
        p.tube([(-0.8, 0.4, z), (0.8, 0.4, z)], 0.022, STEEL)
    p.tube([(-0.8, -0.4, 0.6), (0.8, -0.4, 1.9)], 0.018, SAFETY)
    p.box(0, 0, 2.02, 1.8, 0.95, 0.05, PINE_W)

@reg("DepotWorkshop", "PM_PROP_ANVIL_STUMP_A")
def b(p):
    p.cyl(0, 0, 0.25, 0.26, 0.5, BARK, verts=14)
    p.cyl(0, 0, 0.505, 0.24, 0.02, PINE_W, verts=14)
    p.box(0, 0, 0.62, 0.3, 0.26, 0.22, STEEL_D)
    p.box(0.18, 0, 0.68, 0.62, 0.16, 0.1, STEEL)
    p.cyl(0.55, 0, 0.68, 0.055, 0.22, STEEL, rot=(0, 90, 0), verts=10, r2=0.015)
    p.box(-0.28, 0, 0.68, 0.2, 0.18, 0.11, STEEL)

@reg("DepotWorkshop", "PM_PROP_GRINDSTONE_A")
def b(p):
    for sx in (-0.3, 0.3):
        p.box(sx, 0, 0.35, 0.08, 0.3, 0.7, DARK_W, rot=(0, 12 if sx < 0 else -12, 0))
    p.cyl(0, 0, 0.72, 0.34, 0.09, CONC, rot=(90, 0, 0), verts=20)
    p.cyl(0, 0, 0.72, 0.06, 0.34, STEEL_D, rot=(90, 0, 0), verts=10)
    p.box(0, -0.28, 0.3, 0.55, 0.16, 0.6, RUST)
    p.tube([(0.3, 0.1, 0.85), (0.55, 0.1, 1.0)], 0.018, WOOD())

@reg("DepotWorkshop", "PM_PROP_BELLOWS_A")
def b(p):
    p.box(0, 0, 0.35, 0.14, 0.55, 0.7, DARK_W)
    p.box(0, 0, 0.35, 0.2, 0.48, 0.62, FAB_CAN, rot=(0, 0, 0))
    p.box(0, 0, 0.35, 0.26, 0.4, 0.52, FAB_BORD)
    p.cyl(0, -0.32, 0.35, 0.05, 0.3, BRONZE, rot=(90, 0, 0), verts=10, r2=0.02)
    p.box(0, 0.35, 0.35, 0.1, 0.2, 0.5, WOOD())
    p.torus(0, 0.48, 0.35, 0.07, 0.018, STEEL_D, rot=(0, 90, 0), maj_seg=10)

@reg("DepotWorkshop", "PM_PROP_HOIST_TRIPOD_A")
def b(p):
    top = Vector((0, 0, 1.9))
    for a in (90, 210, 330):
        foot = Vector((math.cos(math.radians(a)) * 0.85, math.sin(math.radians(a)) * 0.85, 0.05))
        mid = top.lerp(foot, 0.5)
        p.tube([tuple(top), tuple(mid), tuple(foot)], 0.032, STEEL)
    p.box(0, 0, 1.82, 0.18, 0.18, 0.18, STEEL_D)
    p.tube([(0, 0, 1.78), (0, 0, 0.85)], 0.014, RUST)
    p.box(0, 0, 0.78, 0.14, 0.1, 0.16, SAFETY)
    p.arc(0, 0, 0.62, 0.09, STEEL_D, tube_r=0.02, a0=180, a1=360, plane="YZ", n=9)

@reg("DepotWorkshop", "PM_PROP_WELDING_SCREEN_A")
def b(p):
    for sx in (-0.85, 0.85):
        p.box(sx, 0, 0.85, 0.06, 0.06, 1.7, STEEL_D)
        p.box(sx, 0, 0.04, 0.3, 0.45, 0.06, STEEL_D)
    p.box(0, 0, 0.95, 1.75, 0.03, 1.5, SAFETY)
    p.box(0, -0.02, 1.35, 1.2, 0.01, 0.3, GLASS_G)
    p.box(0, 0, 0.25, 1.75, 0.04, 0.08, STEEL_D)

# ---------------------------------------------------------------- UrbanTech
@reg("UrbanTech", "PM_PROP_VENT_SHAFT_A")
def b(p):
    p.box(0, 0, 0.5, 0.8, 0.8, 1.0, STEEL)
    p.cyl(0, 0, 1.25, 0.3, 0.5, STEEL_D, verts=14)
    p.cyl(0, 0, 1.62, 0.42, 0.18, STEEL_D, verts=14, r2=0.2)
    for i in range(4):
        p.box(0, -0.41, 0.35 + i * 0.2, 0.6, 0.02, 0.08, STEEL_D)
    p.box(0, 0, 0.06, 0.95, 0.95, 0.12, CONC)

@reg("UrbanTech", "PM_PROP_SPEAKER_POST_A")
def b(p):
    p.cyl(0, 0, 1.35, 0.05, 2.7, STEEL_D, verts=10)
    p.cyl(0, 0, 0.05, 0.2, 0.1, STEEL_D, verts=12)
    p.box(0, 0, 2.05, 0.07, 0.07, 0.35, STEEL_D, rot=(25, 0, 0))
    p.cyl(0, -0.28, 2.28, 0.28, 0.35, BRONZE, rot=(65, 0, 0), verts=14, r2=0.08)
    p.box(0, 0, 1.35, 0.3, 0.18, 0.45, STEEL)

@reg("UrbanTech", "PM_PROP_TELEGRAPH_POLE_A")
def b(p):
    p.cyl(0, 0, 2.9, 0.09, 5.8, BARK, verts=10, r2=0.06)
    p.cyl(0, 0, 0.1, 0.2, 0.2, CONC, verts=10)
    for (z, w) in ((5.1, 1.7), (4.55, 1.3)):
        p.box(0, 0, z, w, 0.07, 0.09, DARK_W)
        for i in range(4):
            x = -w/2 + 0.15 + i * (w - 0.3) / 3
            p.cyl(x, 0, z + 0.11, 0.035, 0.12, GLASS_G, verts=8)
    p.box(0, 0, 3.4, 0.22, 0.05, 0.3, STEEL_D)

@reg("UrbanTech", "PM_PROP_TRANSFORMER_BOX_A")
def b(p):
    p.box(0, 0, 0.65, 1.3, 0.7, 1.2, STEEL_D, bevel=0.02)
    for i in range(5):
        p.box(-0.52 + i * 0.26, 0, 1.32, 0.12, 0.6, 0.16, STEEL)
    for x in (-0.4, 0, 0.4):
        p.cyl(x, 0, 1.48, 0.05, 0.18, GLASS_G, verts=8)
    p.box(0, -0.36, 0.75, 0.6, 0.02, 0.45, SAFETY)
    p.box(0, 0, 0.03, 1.45, 0.85, 0.06, CONC)

@reg("UrbanTech", "PM_PROP_CHARGING_POST_A")
def b(p):
    p.box(0, 0, 0.65, 0.45, 0.3, 1.3, STEEL_L, bevel=0.03)
    p.box(0, -0.16, 1.05, 0.3, 0.02, 0.4, GLASS_G)
    p.torus(0.3, 0, 0.7, 0.2, 0.028, RUBBER, rot=(0, 90, 0), maj_seg=16)
    p.cyl(0.3, 0, 0.92, 0.035, 0.18, STEEL_D, verts=8)
    p.box(0.1, -0.16, 0.55, 0.14, 0.03, 0.2, BRASS)
    p.cyl(0, 0, 0.05, 0.3, 0.1, STEEL_D, verts=12)

@reg("UrbanTech", "PM_PROP_AIR_PUMP_A")
def b(p):
    p.box(0, 0, 0.55, 0.6, 0.45, 1.05, SAFETY, bevel=0.02)
    p.cyl(0, -0.24, 0.85, 0.13, 0.04, BRASS, rot=(90, 0, 0), verts=14)
    p.cyl(0, -0.27, 0.85, 0.1, 0.01, FAB_CREAM, rot=(90, 0, 0), verts=14)
    p.torus(0.3, 0, 0.62, 0.19, 0.026, RUBBER, rot=(0, 90, 0), maj_seg=16)
    p.tube([(0.25, 0.1, 1.05), (0.5, 0.1, 0.75), (0.42, 0.1, 0.35)], 0.018, STEEL_D)
    p.box(0, 0, 0.04, 0.7, 0.55, 0.08, STEEL_D)

@reg("UrbanTech", "PM_PROP_MAILBOX_A")
def b(p):
    for sx in (-0.22, 0.22):
        p.box(sx, 0, 0.4, 0.06, 0.3, 0.8, STEEL_D)
    p.box(0, 0, 1.05, 0.65, 0.45, 0.55, STEEL_L, bevel=0.02)
    p.cyl(0, 0, 1.33, 0.22, 0.65, STEEL_L, rot=(0, 90, 0), verts=12)
    p.box(0, -0.24, 1.2, 0.4, 0.02, 0.06, STEEL_D)
    p.box(0, -0.24, 0.95, 0.5, 0.02, 0.3, PLAS_BLUE)
    p.box(0.18, -0.25, 1.05, 0.08, 0.02, 0.12, BRASS)

@reg("UrbanTech", "PM_PROP_NEWSPAPER_STAND_A")
def b(p):
    p.box(0, 0, 0.95, 1.1, 0.5, 0.06, STEEL_D)
    for sx in (-0.45, 0.45):
        p.box(sx, 0, 0.48, 0.06, 0.4, 0.95, STEEL_D)
        p.cyl(sx, 0.2, 1.55, 0.025, 1.25, STEEL_D, verts=8)
    p.box(0, 0.15, 2.2, 1.3, 0.7, 0.04, FAB_GREEN, rot=(18, 0, 0))
    for i in range(3):
        p.box(-0.25 + i * 0.25, -0.05, 1.0, 0.22, 0.3, 0.05 + i * 0.015, FAB_CREAM, rot=(0, 0, i * 4 - 4))

@reg("UrbanTech", "PM_PROP_ICEBOX_STREET_A")
def b(p):
    p.box(0, 0, 0.45, 1.1, 0.65, 0.85, WHITE_W, bevel=0.02)
    p.box(0, 0, 0.92, 1.16, 0.7, 0.08, WOOD())
    for sx in (-0.5, 0.5):
        p.box(sx, -0.33, 0.45, 0.06, 0.02, 0.8, STEEL_D)
    p.torus(0, -0.36, 0.85, 0.07, 0.015, STEEL_D, rot=(90, 0, 0), maj_seg=10)
    p.box(0, -0.34, 0.5, 0.5, 0.015, 0.35, STEEL_L)

@reg("UrbanTech", "PM_PROP_WATER_TROUGH_A")
def b(p):
    p.box(0, 0, 0.32, 1.8, 0.55, 0.5, STEEL, bevel=0.02)
    p.box(0, 0, 0.56, 1.66, 0.42, 0.03, GLASS_G)
    for sx in (-0.75, 0.75):
        p.box(sx, -0.18, 0.1, 0.08, 0.08, 0.2, STEEL_D, rot=(15, 0, 0))
        p.box(sx, 0.18, 0.1, 0.08, 0.08, 0.2, STEEL_D, rot=(-15, 0, 0))
    p.cyl(0.95, 0, 0.6, 0.04, 1.1, BRONZE, verts=10)
    p.tube([(0.95, 0, 1.1), (0.75, 0, 1.05), (0.7, 0, 0.85)], 0.03, BRONZE)

# ---------------------------------------------------------------- LoadsClutter
@reg("LoadsClutter", "PM_PROP_PALLET_WOOD_A")
def b(p):
    for i in range(5):
        p.box(0, -0.44 + i * 0.22, 0.13, 1.15, 0.14, 0.025, PINE_W)
    for sx in (-0.5, 0, 0.5):
        p.box(sx, 0, 0.07, 0.12, 1.0, 0.09, DARK_W)
    for sy in (-0.42, 0.42):
        p.box(0, sy, 0.025, 1.15, 0.12, 0.025, OCHRE_W)

@reg("LoadsClutter", "PM_PROP_PALLET_LOAD_A")
def b(p):
    for i in range(5):
        p.box(0, -0.44 + i * 0.22, 0.13, 1.15, 0.14, 0.025, PINE_W)
    for sx in (-0.5, 0, 0.5):
        p.box(sx, 0, 0.07, 0.12, 1.0, 0.09, DARK_W)
    p.box(-0.28, 0, 0.38, 0.52, 0.9, 0.45, FAB_CAN, bevel=0.015)
    p.box(0.28, 0, 0.42, 0.52, 0.9, 0.53, FAB_CREAM, bevel=0.015)
    p.box(0, 0, 0.5, 0.06, 0.94, 0.75, STEEL_D)

@reg("LoadsClutter", "PM_PROP_TIRE_STACK_A")
def b(p):
    for i in range(3):
        p.torus(0.03 * (i - 1), 0, 0.16 + i * 0.26, 0.26, 0.13, RUBBER, rot=(0, 0, i * 20), maj_seg=18)

@reg("LoadsClutter", "PM_PROP_PIPE_LOAD_A")
def b(p):
    for sy in (-0.3, 0.3):
        p.box(0, sy, 0.09, 2.4, 0.16, 0.18, DARK_W)
    for (y, z) in ((-0.32, 0.3), (0, 0.3), (0.32, 0.3), (-0.16, 0.52), (0.16, 0.52)):
        p.cyl(0, y, z, 0.12, 2.4, STEEL, rot=(0, 90, 0), verts=12)

@reg("LoadsClutter", "PM_PROP_TIMBER_STACK_A")
def b(p):
    p.box(0, -0.4, 0.06, 2.2, 0.14, 0.12, DARK_W)
    p.box(0, 0.4, 0.06, 2.2, 0.14, 0.12, DARK_W)
    rows = ((-0.36, 0.26), (-0.12, 0.26), (0.12, 0.26), (0.36, 0.26),
            (-0.24, 0.48), (0, 0.48), (0.24, 0.48), (-0.12, 0.7), (0.12, 0.7))
    for (y, z) in rows:
        p.cyl(0, y, z, 0.11, 2.2, BARK, rot=(0, 90, 0), verts=10)
        p.cyl(1.11, y, z, 0.095, 0.015, PINE_W, rot=(0, 90, 0), verts=10)

@reg("LoadsClutter", "PM_PROP_COAL_PILE_A")
def b(p):
    p.cyl(0, 0, 0.22, 0.85, 0.44, RUBBER, verts=12, r2=0.18)
    for (x, y, z, s) in ((-0.4, 0.2, 0.3, 0.22), (0.3, -0.3, 0.26, 0.18), (0.1, 0.35, 0.34, 0.16)):
        p.sph(x, y, z, s, s, s * 0.7, RUBBER, seg=8)
    p.box(0.7, 0.35, 0.45, 0.05, 0.05, 0.6, PINE_W, rot=(0, 30, 20))
    p.box(0.82, 0.3, 0.68, 0.16, 0.05, 0.22, STEEL_D, rot=(0, 30, 20))

@reg("LoadsClutter", "PM_PROP_SAND_PILE_A")
def b(p):
    p.cyl(0, 0, 0.26, 0.95, 0.52, TERRAIN, verts=12, r2=0.12)
    p.sph(-0.5, 0.3, 0.12, 0.35, 0.3, 0.16, TERRAIN, seg=8)
    p.cyl(0.55, -0.25, 0.14, 0.3, 0.28, TERRAIN, verts=10, r2=0.05)

@reg("LoadsClutter", "PM_PROP_WHEELBARROW_A")
def b(p):
    p.cyl(0, 0, 0.52, 0.42, 0.35, STEEL, verts=4, rot=(0, 0, 45), r2=0.3)
    p.cyl(0, 0, 0.68, 0.36, 0.04, TERRAIN, verts=4, rot=(0, 0, 45), r2=0.36)
    wheel(p, 0, -0.62, 0.2, 0.2, RUBBER, STEEL_D)
    p.tube([(0.25, -0.55, 0.4), (0.35, -0.95, 0.5)], 0.025, WOOD())
    p.tube([(-0.25, -0.55, 0.4), (-0.35, -0.95, 0.5)], 0.025, WOOD())
    p.box(0.25, 0.25, 0.18, 0.05, 0.05, 0.36, STEEL_D, rot=(0, -12, 0))
    p.box(-0.25, 0.25, 0.18, 0.05, 0.05, 0.36, STEEL_D, rot=(0, -12, 0))

@reg("LoadsClutter", "PM_PROP_BUCKET_STEEL_A")
def b(p):
    p.cyl(0, 0, 0.16, 0.14, 0.32, STEEL_L, verts=14, r2=0.18)
    p.torus(0, 0, 0.33, 0.18, 0.014, STEEL_D, maj_seg=16)
    p.arc(0, 0, 0.33, 0.17, STEEL_D, tube_r=0.012, plane="YZ", n=9)
    p.cyl(0, 0, 0.3, 0.16, 0.02, GLASS_G, verts=14)

@reg("LoadsClutter", "PM_PROP_SHOVEL_CRATE_A")
def b(p):
    slat_crate_at(p, 0, 0, 0.0, 0.85, 0.55, 0.55, DARK_W, PINE_W, levels=3)
    p.box(0, 0, 0.01, 0.8, 0.5, 0.03, PINE_W)
    for (x, rz, blade_mat) in ((-0.25, 12, STEEL_L), (0.0, -6, STEEL_D), (0.25, 18, RUST)):
        p.tube([(x, 0, 0.4), (x + math.sin(math.radians(rz)) * 0.7, 0.1, 1.35)], 0.022, WOOD())
        p.box(x + math.sin(math.radians(rz)) * 0.85, 0.12, 1.5, 0.16, 0.04, 0.28, blade_mat, rot=(0, -rz, 0))
        p.tube([(x + math.sin(math.radians(rz)) * 0.7, 0.1, 1.35),
                (x + math.sin(math.radians(rz)) * 0.7 + 0.12, 0.1, 1.32)], 0.018, DARK_W)

# ------------------------------------------------------------ сборка сцены
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for coll in list(bpy.data.collections):
        if coll.name != "Collection":
            bpy.data.collections.remove(coll)
    for m in list(bpy.data.meshes):
        if m.users == 0:
            bpy.data.meshes.remove(m)
    # Материалы НЕ чистим: модульные константы STEEL/WOOD/... держат ссылки,
    # удалённая структура ломает _finish (StructRNA Material has been removed).

def tri_count(obj):
    if obj.type != 'MESH':
        return 0
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)

def main():
    clear_scene()
    root = bpy.data.collections.new("CITY_PROPS")
    bpy.context.scene.collection.children.link(root)
    order = []
    for cat, items in BUILDERS.items():
        cat_col = bpy.data.collections.new(cat)
        root.children.link(cat_col)
        for name, fn in items:
            order.append((cat, name))
    assert len(order) == 100, f"пропов {len(order)}, нужно 100"

    report = []
    for idx, (cat, name) in enumerate(order):
        cat_col = root.children[cat]
        p = Prop(name, cat_col)
        fn = dict(BUILDERS[cat])[name]
        fn(p)
        # сетка 10x10 для аудита/экспорта
        gx = (idx % 10 - 4.5) * GRID
        gy = (idx // 10 - 4.5) * GRID
        for o in p.objs:
            o.location.x += gx
            o.location.y += gy
        tris = sum(tri_count(o) for o in p.objs)
        report.append((cat, name, len(p.objs), tris))

    os.makedirs(OUT_DIR, exist_ok=True)
    exported = 0
    for cat, name in order:
        cat_col = root.children[cat]
        prop_col = cat_col.children[name]
        objs = [o for o in prop_col.objects if o.type == 'MESH']
        bpy.ops.object.select_all(action='DESELECT')
        for o in objs:
            o.select_set(True)
        out_dir = os.path.join(OUT_DIR, cat)
        os.makedirs(out_dir, exist_ok=True)
        path = os.path.join(out_dir, name + ".fbx")
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_UNITS',
            axis_forward='-Z', axis_up='Y', object_types={'MESH'},
            mesh_smooth_type='FACE', use_mesh_modifiers=True,
            add_leaf_bones=False, bake_anim=False)
        exported += 1
    bpy.ops.object.select_all(action='DESELECT')

    total_tris = sum(r[3] for r in report)
    print(f"CITYPROPS OK: {len(report)} пропов, экспортировано FBX: {exported}, "
          f"объектов-деталей: {sum(r[2] for r in report)}, треугольников суммарно: {total_tris}")
    for r in report:
        print(f"  {r[0]:15s} {r[1]:32s} parts={r[2]:3d} tris={r[3]}")
    # масштаб-аудит: ни одного вырожденного (нулевые габариты запрещены конструкцией)
    bad = 0
    for o in bpy.data.objects:
        if o.type == 'MESH':
            d = o.dimensions
            if min(d.x, d.y, d.z) <= 0.001:
                bad += 1
                print("  DEGENERATE:", o.name, tuple(round(v, 4) for v in d))
    print(f"DEGENERATE_COUNT={bad}")

main()
