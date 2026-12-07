"""T-VEIL01 — стилевые варианты VEIL-завода (B/C/D).

Строится поверх build_veil_factory.py (импортируется как модуль), переиспользует
примитивы, роторы и экспорт. Каждый вариант: свои пропорции, набор труб,
градирни и башни; без каких-либо надписей/букв.

Запуск в Blender:
    import sys; sys.path.insert(0, "/work/docs/dev/T-VEIL01")
    import build_veil_variants as V
    V.run("B")   # затем "C", "D"
"""

import math
import os
import sys

import bpy
from mathutils import Matrix

sys.path.insert(0, "/work/docs/dev/T-VEIL01")
import build_veil_factory as B  # noqa: E402


OUT_DIR = "/work/VeilFactory"

CONCRETE = "M_VEIL_Concrete"
SOOT = "M_VEIL_Steel_Soot"
TEAL = "M_VEIL_Steel_Teal"
RUST = "M_VEIL_Pipe_Rust"
BRASS = "M_VEIL_Brass"
DECK = "M_VEIL_Deck"
SAFETY = "M_VEIL_Safety"
GLASS = "M_VEIL_Glass"
GLOW = "M_VEIL_Glow"
BLACK = "M_VEIL_Black"

ACCENTS = {
    "M_VEIL_Steel_Copper": ((0.400, 0.225, 0.125, 1.0), 0.72, 0.46, None),
    "M_VEIL_Steel_Cold": ((0.145, 0.200, 0.240, 1.0), 0.78, 0.34, None),
    "M_VEIL_Steel_Pale": ((0.360, 0.375, 0.345, 1.0), 0.52, 0.56, None),
}
B.MATERIALS.update(ACCENTS)

COLLIDERS = []

VARIANTS = {
    "B": {"steel": "M_VEIL_Steel_Copper", "name": "VeilFactory_B"},
    "C": {"steel": "M_VEIL_Steel_Cold", "name": "VeilFactory_C"},
    "D": {"steel": "M_VEIL_Steel_Pale", "name": "VeilFactory_D"},
}


def collider(name, center, size):
    COLLIDERS.append((
        name,
        tuple(round(float(v), 3) for v in center),
        tuple(round(float(v), 3) for v in size),
    ))


def col(name):
    return bpy.data.collections[name]


def box(name, center, size, mat, collection, rec=True):
    B.box(name, center, size, mat, collection)
    if rec:
        collider(name, center, size)


def slab_x(name, x0, x1, y0, y1, z, th, mat, collection):
    w = x1 - x0
    d = y1 - y0
    if w < 0.2 or d < 0.2:
        return
    box(name, ((x0 + x1) * 0.5, (y0 + y1) * 0.5, z), (w, d, th), mat, collection)


# ---------------------------------------------------------------------------
# Строительные блоки
# ---------------------------------------------------------------------------

def build_hall(prefix, cx, cy, hx, hy, floors, roof, door_w=6.0):
    """Пустой многоярусный корпус: стены со стеклянными лентами, перекрытия."""
    c = col("40_HALL")
    w, d = 2 * hx, 2 * hy
    box(prefix + "_GroundSlab", (cx, cy, 0.8), (w + 0.6, d + 0.6, 0.5), CONCRETE, c)
    box(prefix + "_GroundDeck", (cx, cy, 1.08), (w - 0.2, d - 0.2, 0.08), DECK, c, rec=False)

    stories = list(zip(floors, list(floors[1:]) + [roof]))
    for si, (z0, z1) in enumerate(stories):
        h = z1 - z0
        band = max(1.0, h * 0.44)
        glass_z = z0 + band + min(h * 0.20, 2.0)
        glass_h = max(1.2, min(h * 0.30, 5.4))

        for side in (-1, 1):
            y = cy + side * (hy + 0.25)
            if si == 0 and side < 0:
                part = (w - door_w) * 0.5
                for sx in (-1, 1):
                    x = cx + sx * (door_w * 0.5 + part * 0.5)
                    box(prefix + "_WallF_%d" % sx, (x, y, 1.0 + h * 0.5),
                        (part, 0.5, h), CONCRETE, c)
                    box(prefix + "_GlassF_%d" % sx, (x, y + 0.17, glass_z),
                        (part - 1.2, 0.14, glass_h), GLASS, c, rec=False)
                box(prefix + "_DoorHeader", (cx, y, 7.5 + (h - 6.5) * 0.5),
                    (door_w, 0.5, h - 6.5), CONCRETE, c)
                box(prefix + "_DoorLamp", (cx, y - 0.42, 7.95), (2.6, 0.18, 0.18),
                    GLOW, c, rec=False)
                for sx in (-1, 1):
                    box(prefix + "_DoorStripe_%d" % sx,
                        (cx + sx * (door_w * 0.5 + 0.22), y - 0.4, 3.6),
                        (0.34, 0.12, 4.6), SAFETY, c, rec=False)
            else:
                box(prefix + "_WallFB_%d_%d" % (si, side), (cx, y, z0 + band * 0.5),
                    (w, 0.5, band), CONCRETE, c)
                box(prefix + "_GlassFB_%d_%d" % (si, side), (cx, y - side * 0.17, glass_z),
                    (w - 1.0, 0.14, glass_h), GLASS, c, rec=False)
                for i in range(9):
                    x = cx - hx + 1.0 + i * (w - 2.0) / 8.0
                    box(prefix + "_Mullion_%d_%d_%d" % (si, side, i),
                        (x, y - side * 0.26, glass_z), (0.14, 0.22, glass_h + 0.2),
                        SOOT, c, rec=False)
            box(prefix + "_Spandrel_%d_%d" % (si, side), (cx, y, z1 - 0.45),
                (w + 0.1, 0.62, 0.9), SOOT, c)

        for side in (-1, 1):
            x = cx + side * (hx + 0.25)
            box(prefix + "_WallS_%d_%d" % (si, side), (x, cy, z0 + band * 0.5),
                (0.5, d, band), CONCRETE, c)
            box(prefix + "_GlassS_%d_%d" % (si, side), (x - side * 0.17, cy, glass_z),
                (0.14, d - 1.0, glass_h), GLASS, c, rec=False)
            box(prefix + "_SpandrelS_%d_%d" % (si, side), (x, cy, z1 - 0.45),
                (0.62, d + 0.1, 0.9), SOOT, c)
            for i in range(6):
                y = cy - hy + 1.0 + i * (d - 2.0) / 5.0
                box(prefix + "_MullionS_%d_%d_%d" % (si, side, i),
                    (x - side * 0.26, y, glass_z), (0.22, 0.14, glass_h + 0.2),
                    SOOT, c, rec=False)

    for sx in (-1, 1):
        for sy in (-1, 1):
            box(prefix + "_Corner_%d_%d" % (sx, sy),
                (cx + sx * hx, cy + sy * hy, roof * 0.5),
                (0.85, 0.85, roof), SOOT, c)

    box(prefix + "_Roof", (cx, cy, roof + 0.28), (w + 0.5, d + 0.5, 0.56), CONCRETE, c)
    box(prefix + "_RoofDeck", (cx, cy, roof + 0.60), (w - 0.3, d - 0.3, 0.08), DECK, c, rec=False)
    rail_z = roof + 0.64
    B.railing(prefix + "_RailF", (cx - hx, cy - hy, rail_z), (cx + hx, cy - hy, rail_z), 1.15, c)
    B.railing(prefix + "_RailB", (cx - hx, cy + hy, rail_z), (cx + hx, cy + hy, rail_z), 1.15, c)
    B.railing(prefix + "_RailL", (cx - hx, cy - hy, rail_z), (cx - hx, cy + hy, rail_z), 1.15, c)
    B.railing(prefix + "_RailR", (cx + hx, cy - hy, rail_z), (cx + hx, cy + hy, rail_z), 1.15, c)


def build_interior(prefix, cx, cy, hx, hy, floors):
    c = col("45_INTERIOR")
    th = 0.36
    ox0 = cx + hx * 0.02
    ox1 = ox0 + 6.5
    oy0 = cy - 2.9
    oy1 = cy + 2.9
    for z in floors[1:]:
        slab_x(prefix + "_FloorL_%d" % int(z), cx - hx + 0.5, ox0, cy - hy + 0.5,
               cy + hy - 0.5, z, th, CONCRETE, c)
        slab_x(prefix + "_FloorR_%d" % int(z), ox1, cx + hx - 0.5, cy - hy + 0.5,
               cy + hy - 0.5, z, th, CONCRETE, c)
        slab_x(prefix + "_FloorF_%d" % int(z), ox0, ox1, cy - hy + 0.5, oy0, z, th,
               CONCRETE, c)
        slab_x(prefix + "_FloorB_%d" % int(z), ox0, ox1, oy1, cy + hy - 0.5, z, th,
               CONCRETE, c)
        slab_x(prefix + "_FloorStripL_%d" % int(z), cx - hx + 0.5, ox0, cy - hy + 0.5,
               cy + hy - 0.5, z + 0.22, 0.06, DECK, c)

    cols_x = [cx - hx + 1.4 + i * (2 * hx - 2.8) / 4.0 for i in range(5)]
    cols_y = [cy - hy + 1.4 + i * (2 * hy - 2.8) / 2.0 for i in range(3)]
    for x in cols_x:
        for y in cols_y:
            if ox0 - 0.4 <= x <= ox1 + 0.4 and oy0 - 0.4 <= y <= oy1 + 0.4:
                continue
            B.box(prefix + "_Column_%.0f_%.0f" % (x, y), (x, y, (1.0 + floors[-1]) * 0.5),
                  (0.52, 0.52, floors[-1] - 1.0), CONCRETE, c)

    for i in range(len(floors) - 2):
        z0 = floors[i + 1]
        z1 = floors[i + 2]
        mid = (z0 + z1) * 0.5
        B.slab_between(prefix + "_StairA_%d" % i, (ox0 + 1.0, oy0 + 1.1, z0 + 0.35),
                       (ox1 - 1.0, oy0 + 1.1, mid), 1.2, 0.22, DECK, c)
        B.slab_between(prefix + "_StairB_%d" % i, (ox1 - 1.0, oy1 - 1.1, mid),
                       (ox0 + 1.0, oy1 - 1.1, z1 - 0.30), 1.2, 0.22, DECK, c)


def build_veil_core(prefix, cx, y, z_top, rings=6):
    """Светящаяся колонна «завесы» на внешней стене корпуса."""
    c = col("20_PROCESS")
    z0 = 1.0
    B.cyl(prefix + "_VeilCore", (cx, y, (z0 + z_top) * 0.5), 1.15, z_top - z0,
          GLOW, c, seg=20)
    for i in range(rings):
        z = z0 + (z_top - z0) * (i + 0.5) / rings
        B.torus(prefix + "_VeilRing_%d" % i, (cx, y, z), 1.55, 0.10, BRASS, c,
                major_seg=20, minor_seg=4)
        for k in range(4):
            a = math.pi * 0.5 * k
            B.rod(prefix + "_VeilStay_%d_%d" % (i, k),
                  (cx + math.cos(a) * 1.15, y + math.sin(a) * 1.15, z),
                  (cx + math.cos(a) * 1.55, y + math.sin(a) * 1.55, z),
                  0.06, SOOT, c, seg=4)
    B.marker("FX_Veil_Core", (cx, y, z_top * 0.5))


def build_cooling(prefix, cx, cy, index, scale=1.0, hf=1.0):
    c = col("30_TOWERS")
    r0 = 7.45 * scale
    profile = (
        (7.45, 3.8), (7.30, 7.0), (6.80, 12.0), (6.05, 18.0), (5.20, 25.0),
        (4.55, 31.0), (4.10, 36.0), (3.95, 40.0), (4.10, 43.0), (4.55, 46.0),
    )
    prof = [(r * scale, z * hf) for r, z in profile]
    for i in range(18):
        a = 2.0 * math.pi * i / 18.0
        p0 = (cx + math.cos(a) * 6.9 * scale, cy + math.sin(a) * 6.9 * scale, 0.9)
        p1 = (cx + math.cos(a) * 7.4 * scale, cy + math.sin(a) * 7.4 * scale, 4.0 * hf)
        B.rod(prefix + "_CoolLeg_%d_%d" % (index, i), p0, p1, 0.20 * scale,
              CONCRETE, c, seg=6)
    B.torus(prefix + "_CoolBaseRing_%d" % index, (cx, cy, 3.8 * hf), 7.45 * scale,
            0.22 * scale, CONCRETE, c, major_seg=36)
    B.lathe_shell(prefix + "_CoolShell_%d" % index, (cx, cy), prof, 0.34 * scale,
                  CONCRETE, c, seg=40)
    for i in range(12):
        a = 2.0 * math.pi * i / 12.0
        for k in range(len(prof) - 1):
            r_a, z_a = prof[k]
            r_b, z_b = prof[k + 1]
            B.rod(prefix + "_CoolRib_%d_%d_%d" % (index, i, k),
                  (cx + math.cos(a) * (r_a + 0.05), cy + math.sin(a) * (r_a + 0.05), z_a),
                  (cx + math.cos(a) * (r_b + 0.05), cy + math.sin(a) * (r_b + 0.05), z_b),
                  0.055, SOOT, c, seg=4)
    for z, r in ((12.0, 6.80), (25.0, 5.20), (40.0, 3.95), (46.0, 4.55)):
        B.torus(prefix + "_CoolBand_%d_%d" % (index, int(z)), (cx, cy, z * hf),
                r * scale + 0.06, 0.07, SOOT, c, major_seg=40)
        if z in (25.0, 40.0):
            B.torus(prefix + "_CoolGlow_%d_%d" % (index, int(z)), (cx, cy, z * hf + 0.35),
                    r * scale + 0.10, 0.045, GLOW, c, major_seg=40)
    B.rod(prefix + "_CoolLadderA_%d" % index, (cx + 7.55 * scale, cy, 1.0),
          (cx + 4.55 * scale, cy, 45.8 * hf), 0.055, SAFETY, c, seg=4)
    B.rod(prefix + "_CoolLadderB_%d" % index, (cx + 8.05 * scale, cy, 1.0),
          (cx + 5.05 * scale, cy, 45.8 * hf), 0.055, SAFETY, c, seg=4)
    B.ring_slab(prefix + "_CoolFanDeck_%d" % index, (cx, cy, 46.25 * hf),
                3.15 * scale, 4.55 * scale, 0.20, SOOT, c, seg=32)
    B.torus(prefix + "_CoolFanRim_%d" % index, (cx, cy, 46.55 * hf), 3.25 * scale,
            0.14, SOOT, c, major_seg=32)
    for i in range(8):
        a = math.pi * 2.0 * i / 8.0
        B.rod(prefix + "_CoolStrut_%d_%d" % (index, i),
              (cx + math.cos(a) * 3.2 * scale, cy + math.sin(a) * 3.2 * scale, 46.5 * hf),
              (cx + math.cos(a) * 4.3 * scale, cy + math.sin(a) * 4.3 * scale, 46.2 * hf),
              0.055, SOOT, c, seg=4)
    collider(prefix + "_Cool_%d" % index, (cx, cy, 23.3 * hf),
             (2 * r0, 2 * r0, 46.6 * hf))
    B.marker("FX_Smoke_Cool_%d" % index, (cx, cy, 47.0 * hf))
    return 46.45 * hf


def build_stack(prefix, x, y, z0, z1, radius, index):
    c = col("60_STACKS")
    B.cyl(prefix + "_Stack_%d" % index, (x, y, (z0 + z1) * 0.5), radius, z1 - z0,
          SOOT, c, seg=14)
    B.cyl(prefix + "_StackCap_%d" % index, (x, y, z1 + 0.25), radius * 1.35, 0.5,
          SOOT, c, seg=14)
    B.cyl(prefix + "_StackMouth_%d" % index, (x, y, z1 + 0.22), radius * 0.98, 0.14,
          BLACK, c, seg=14)
    for z in (z0 + 3.0, z1 - 4.0):
        mat = SAFETY if z > z1 - 5.0 else TEAL
        B.torus(prefix + "_StackBand_%d_%d" % (index, int(z)), (x, y, z), radius + 0.08,
                0.10, mat, c, major_seg=16)
    for i in range(4):
        a = math.pi * 0.5 * i + math.pi * 0.25
        B.rod(prefix + "_StackBrace_%d_%d" % (index, i),
              (x + math.cos(a) * radius, y + math.sin(a) * radius, max(z0 + 1.0, 1.2)),
              (x + math.cos(a) * (radius + 1.6), y + math.sin(a) * (radius + 1.6),
               max(z0 - 2.0, 0.9)),
              0.08, SOOT, c, seg=4)
    collider(prefix + "_Stack_%d" % index, (x, y, (z0 + z1) * 0.5),
             (2 * radius + 0.5, 2 * radius + 0.5, z1 - z0))
    B.marker("FX_Smoke_Stack_%02d" % index, (x, y, z1 + 0.55))


def build_turbine(prefix, x, y, z, base_z, index, steel):
    c = col("55_TURBINES")
    for sx in (-1, 1):
        box(prefix + "_Pylon_%d_%d" % (index, sx), (x + sx * 2.0, y, (base_z + z) * 0.5),
            (0.7, 1.6, max(0.6, z - base_z)), steel, c)
        box(prefix + "_PylonFoot_%d_%d" % (index, sx), (x + sx * 2.0, y, base_z + 0.25),
            (1.4, 2.4, 0.5), SOOT, c)
    B.cyl(prefix + "_Nacelle_%d" % index, (x, y, z), 2.75, 7.4, SOOT, c,
          axis=(0, 1, 0), seg=20)
    B.cyl(prefix + "_NacelleBack_%d" % index, (x, y + 3.9, z), 2.75, 0.9, steel, c,
          axis=(0, 1, 0), seg=20, radius_top=1.9)
    for yy in (-2.8, 0.0, 2.8):
        B.torus(prefix + "_NacelleBand_%d_%d" % (index, int(yy * 10)), (x, y + yy, z),
                2.80, 0.08, BRASS, c, axis=(0, 1, 0), major_seg=20)
    B.torus(prefix + "_Duct_%d" % index, (x, y - 3.95, z), 4.85, 0.42, steel, c,
            axis=(0, 1, 0), major_seg=28)
    for i in range(4):
        a = math.pi * 0.5 * i + math.pi * 0.25
        B.rod(prefix + "_DuctStay_%d_%d" % (index, i),
              (x + math.cos(a) * 2.7, y - 3.55, z + math.sin(a) * 2.7),
              (x + math.cos(a) * 4.75, y - 3.95, z + math.sin(a) * 4.75),
              0.09, SOOT, c, seg=4)
    B.cyl(prefix + "_Exhaust_%d" % index, (x, y + 4.4, z + 2.1), 0.85, 4.6, SOOT, c, seg=12)
    B.torus(prefix + "_ExhaustRim_%d" % index, (x, y + 4.4, z + 4.4), 0.95, 0.10,
            SAFETY, c, major_seg=12)
    box(prefix + "_Beacon_%d" % index, (x, y + 4.4, z + 4.72), (0.22, 0.22, 0.22),
        GLOW, c, rec=False)
    collider(prefix + "_Nacelle_%d" % index, (x, y, z), (5.5, 7.4, 5.5))


def build_pipe_rack(prefix, x0, x1, y, tiers, steel, max_pipes=3):
    c = col("10_PIPES")
    n = max(2, int(round(abs(x1 - x0) / 7.0)) + 1)
    top = max(tiers)
    for i in range(n):
        x = x0 + (x1 - x0) * i / (n - 1)
        B.box(prefix + "_RackPost_%d" % i, (x, y, top * 0.55), (0.32, 0.32, top * 1.1),
              steel, c)
    for k, tz in enumerate(tiers):
        B.box(prefix + "_RackBeam_%d" % k, ((x0 + x1) * 0.5, y, tz),
              (abs(x1 - x0), 3.2, 0.28), steel, c)
        collider(prefix + "_Rack_%d" % k, ((x0 + x1) * 0.5, y, tz),
                 (abs(x1 - x0), 3.4, 0.5))
        for j in range(max_pipes):
            zz = tz + 0.28 + j * 0.52
            yy = y - 1.0 + j * 0.62
            B.rod(prefix + "_RackPipe_%d_%d" % (k, j), (x0, yy, zz), (x1, yy, zz),
                  0.16 + 0.04 * j, RUST, c, seg=8)
            if j == 0:
                B.valve(prefix + "_RackValve_%d" % k,
                        (x0 + (x1 - x0) * 0.32, yy, zz), (1, 0, 0), (0, 0, 1), c, 0.9)


def build_pipe_risers(prefix, xs, y, z_top, radius, style):
    c = col("10_PIPES")
    for i, x in enumerate(xs):
        B.rod(prefix + "_Riser_%d" % i, (x, y, 1.0), (x, y, z_top), radius, RUST, c, seg=10)
        for z in (4.0, z_top * 0.45, z_top * 0.8):
            B.flange(prefix + "_RiserFlange_%d_%d" % (i, int(z)), (x, y, z), (0, 0, 1),
                     radius + 0.16, RUST, c)
        B.torus(prefix + "_RiserRing_%d" % i, (x, y, z_top * 0.62), radius + 0.10, 0.07,
                BRASS, c, major_seg=14)
        collider(prefix + "_Riser_%d" % i, (x, y, z_top * 0.5),
                 (2 * radius + 0.4, 2 * radius + 0.4, z_top))
    for k, z in enumerate((z_top * 0.28, z_top * 0.55, z_top * 0.82)):
        B.rod(prefix + "_Cross_%d" % k, (xs[0] - 0.5, y, z), (xs[-1] + 0.5, y, z),
              0.24, RUST, c, seg=10)
        for i, x in enumerate(xs):
            B.torus(prefix + "_CrossRing_%d_%d" % (k, i), (x, y, z), radius + 0.20, 0.06,
                    BRASS, c, axis=(0, 1, 0), major_seg=12)
    B.valve(prefix + "_RiserValveA", (xs[len(xs) // 2], y - 0.9, z_top * 0.55),
            (1, 0, 0), (1, 0, 0), c, 1.1)
    B.marker("FX_Smoke_Vent_01", (xs[0], y, z_top + 0.4))


def build_skybridge(prefix, x0, x1, y, z, width, steel):
    c = col("50_ROOF")
    B.box(prefix + "_Bridge_%.0f" % z, ((x0 + x1) * 0.5, y, z), (abs(x1 - x0), width, 0.55),
          DECK, c)
    B.box(prefix + "_BridgeBeamF_%.0f" % z, ((x0 + x1) * 0.5, y - width * 0.5, z - 0.5),
          (abs(x1 - x0), 0.30, 0.7), steel, c)
    B.box(prefix + "_BridgeBeamB_%.0f" % z, ((x0 + x1) * 0.5, y + width * 0.5, z - 0.5),
          (abs(x1 - x0), 0.30, 0.7), steel, c)
    B.railing(prefix + "_BridgeRailF_%.0f" % z, (x0, y - width * 0.5, z + 0.28),
              (x1, y - width * 0.5, z + 0.28), 1.1, c)
    B.railing(prefix + "_BridgeRailB_%.0f" % z, (x0, y + width * 0.5, z + 0.28),
              (x1, y + width * 0.5, z + 0.28), 1.1, c)


def build_spire(prefix, cx, cy, half, height, steel, index):
    c = col("30_TOWERS")
    box(prefix + "_Spire_%d" % index, (cx, cy, height * 0.5), (half * 2, half * 2, height),
        CONCRETE, c)
    for k in range(9):
        z = height * (k + 0.5) / 9.0
        box(prefix + "_SpireBand_%d_%d" % (index, k), (cx, cy, z),
            (half * 2 + 0.22, half * 2 + 0.22, 0.45), SOOT, c, rec=False)
        box(prefix + "_SpireGlow_%d_%d" % (index, k), (cx, cy - half - 0.06, z),
            (half * 0.9, 0.10, 0.18), GLOW, c, rec=False)
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(prefix + "_SpireRib_%d_%d_%d" % (index, sx, sy),
                (cx + sx * (half + 0.12), cy + sy * (half + 0.12), height * 0.5),
                (0.42, 0.42, height), steel, c, rec=False)
    box(prefix + "_SpireCap_%d" % index, (cx, cy, height + 0.3),
        (half * 2 + 0.7, half * 2 + 0.7, 0.6), SOOT, c)
    box(prefix + "_SpireBeacon_%d" % index, (cx, cy, height + 0.75), (0.5, 0.5, 0.35),
        GLOW, c, rec=False)
    # остеклённые щели, лестница и трубы на фасаде шпиля
    for k in range(10):
        z = 6.0 + k * (height - 12.0) / 9.0
        box(prefix + "_SpireSlot_%d_%d" % (index, k), (cx, cy - half - 0.06, z),
            (half * 1.3, 0.12, 1.5), GLASS, c, rec=False)
        box(prefix + "_SpireSlotS_%d_%d" % (index, k), (cx - half - 0.06, cy, z),
            (0.12, half * 1.3, 1.5), GLASS, c, rec=False)
    for k in range(int(height / 4.0)):
        B.box(prefix + "_SpireLadder_%d_%d" % (index, k),
              (cx + half - 0.45, cy - half - 0.16, 3.0 + k * 4.0),
              (0.9, 0.10, 0.10), SAFETY, c)
    B.rod(prefix + "_SpireLadderL_%d" % index, (cx + half - 0.85, cy - half - 0.16, 1.0),
          (cx + half - 0.85, cy - half - 0.16, height - 1.0), 0.05, SAFETY, c, seg=4)
    B.rod(prefix + "_SpireLadderR_%d" % index, (cx + half - 0.05, cy - half - 0.16, 1.0),
          (cx + half - 0.05, cy - half - 0.16, height - 1.0), 0.05, SAFETY, c, seg=4)
    for sx in (-1, 1):
        B.rod(prefix + "_SpirePipe_%d_%d" % (index, sx),
              (cx + sx * (half + 0.30), cy + half + 0.20, 1.0),
              (cx + sx * (half + 0.30), cy + half + 0.20, height - 2.0), 0.16, RUST, c,
              seg=6)
    B.rod(prefix + "_SpireMast_%d" % index, (cx + half * 0.6, cy + half * 0.6, height + 0.6),
          (cx + half * 0.6, cy + half * 0.6, height + 9.0), 0.09, SOOT, c, seg=4)
    box(prefix + "_SpireMastBeacon_%d" % index,
        (cx + half * 0.6, cy + half * 0.6, height + 9.1), (0.22, 0.22, 0.22), GLOW, c,
        rec=False)
    return height + 0.3


# ---------------------------------------------------------------------------
# Движимые части
# ---------------------------------------------------------------------------

def rotor_x(name, blade_count, hub_r, tip_r, rc, tc, th, hub_h, loc, segments=14):
    r = B.build_rotor_z(name, blade_count, hub_r, tip_r, rc, tc, th, hub_h, (0, 0, 0),
                        segments=segments, rim=True)
    r.data.transform(Matrix.Rotation(math.radians(90.0), 4, "Y"))
    r.location = loc
    return r


def rotor_y(name, blade_count, hub_r, tip_r, rc, tc, th, hub_h, loc, segments=16):
    return B.build_rotor_y(name, blade_count, hub_r, tip_r, rc, tc, th, hub_h, loc,
                           segments=segments)


def rotor_z(name, blade_count, hub_r, tip_r, rc, tc, th, hub_h, loc, segments=14):
    return B.build_rotor_z(name, blade_count, hub_r, tip_r, rc, tc, th, hub_h, loc,
                           segments=segments, rim=True)


# ---------------------------------------------------------------------------
# Вариант B — «Трубный собор»: узкий высокий корпус, лес труб, 3 турбины
# ---------------------------------------------------------------------------

def variant_b():
    p = "VeilFactory_B"
    steel = VARIANTS["B"]["steel"]
    c0 = col("00_BASE")
    box(p + "_Pad", (0, 0, 0.35), (36.0, 34.0, 0.7), CONCRETE, c0)
    box(p + "_PadTop", (0, 0, 0.74), (35.2, 33.2, 0.08), DECK, c0, rec=False)
    for nm, pos, size in (
        ("CurbF", (0, -16.8, 0.86), (35.4, 0.24, 0.24)),
        ("CurbB", (0, 16.8, 0.86), (35.4, 0.24, 0.24)),
        ("CurbL", (-17.8, 0, 0.86), (0.24, 33.4, 0.24)),
        ("CurbR", (17.8, 0, 0.86), (0.24, 33.4, 0.24)),
    ):
        box(p + "_" + nm, pos, size, SOOT, c0, rec=False)

    build_hall(p + "_Hall", 0, 6.5, 8.5, 7.0, (1.0, 13.0, 25.0, 37.0, 49.0), 62.0)
    build_interior(p + "_Hall", 0, 6.5, 8.5, 7.0, (1.0, 13.0, 25.0, 37.0, 49.0))
    build_veil_core(p + "_Hall", 0, 6.5 + 7.0 + 1.55, 51.0, rings=7)
    build_pipe_risers(p + "_Yard", (1.0, 2.9, 4.8, 6.7, 8.6, 10.5, 12.4, 14.3), -5.0,
                      30.0, 0.42, steel)

    pipes = col("10_PIPES")
    B.rod(p + "_Manifold", (-0.4, -1.7, 30.5), (15.2, -1.7, 30.5), 0.62, RUST, pipes, seg=12)
    box(p + "_ManifoldBlock", (7.4, -1.7, 30.5), (15.0, 1.4, 1.4), SOOT, pipes)
    for i, x in enumerate((1.0, 2.9, 4.8, 6.7, 8.6, 10.5, 12.4, 14.3)):
        B.rod(p + "_RiserElbow_%d" % i, (x, -5.0, 30.0), (x, -1.7, 30.5), 0.42, RUST,
              pipes, seg=10)
        B.torus(p + "_RiserElbowRing_%d" % i, (x, -1.7, 30.5), 0.56, 0.08, BRASS,
                pipes, axis=(0, 1, 0), major_seg=14)
    for i in range(10):
        x = 0.6 + i * 1.15
        B.rod(p + "_ThinPipe_%d" % i, (x, -10.5, 1.0), (x, -10.5, 15.0), 0.14, RUST,
              pipes, seg=6)
        B.torus(p + "_ThinRing_%d" % i, (x, -10.5, 9.0), 0.19, 0.05, BRASS,
                pipes, major_seg=8, minor_seg=4)
    for i in range(4):
        box(p + "_ThinRack_%d" % i, (6.4, -10.5 + (i % 2) * 0.9, 3.0 + i * 3.4),
            (12.6, 0.24, 0.24), steel, pipes, rec=False)

    fan_z = build_cooling(p + "_Yard", -8.0, -9.5, 1, scale=0.85, hf=1.06)

    for i, (x, z1) in enumerate(((-6.5, 80.0), (-2.2, 76.0), (2.2, 82.0), (6.5, 78.0))):
        build_stack(p + "_Roof", x, 10.0, 62.5, z1, 0.95, i + 1)
    build_stack(p + "_Yard", -14.0, 10.5, 1.0, 44.0, 0.85, 5)
    build_stack(p + "_Yard", 14.0, 10.5, 1.0, 40.0, 0.85, 6)
    build_stack(p + "_Yard", -14.5, -8.0, 1.0, 26.0, 0.55, 7)

    rotors = []
    for idx, x in enumerate((-5.2, 0.0, 5.2)):
        build_turbine(p + "_Roof", x, 6.5, 72.0, 62.6, idx + 1, steel)
        rotors.append(rotor_y(p + "_Turbine_Rotor_%s" % "ABC"[idx], 4, 1.05, 4.55,
                              1.45, 0.85, 0.24, 1.5, (x, 6.5 - 3.98, 72.0), segments=18))
    rotors.append(rotor_z(p + "_CoolFan_Rotor_A", 10, 0.75, 3.05 * 0.85, 0.62, 0.34,
                          0.10, 0.65, (-8.0, -9.5, fan_z), segments=14))
    for idx, (sx, sy) in enumerate(((-1, -4.0), (1, 4.0))):
        rotors.append(rotor_x(p + "_ProcessFan_Rotor_%s" % "AB"[idx], 8, 0.42, 1.75,
                              0.40, 0.22, 0.06, 0.40, (sx * 8.75, 6.5 + sy, 30.0),
                              segments=12))
        B.torus(p + "_ProcessFanRim_%s" % "AB"[idx], (sx * 8.85, 6.5 + sy, 30.0),
                1.82, 0.16, SOOT, col("55_TURBINES"), axis=(1, 0, 0), major_seg=20)
    rotors.append(rotor_y(p + "_PipeFan_Rotor_A", 6, 0.55, 1.55, 0.55, 0.30, 0.08, 0.7,
                          (7.4, -2.45, 30.5), segments=12))
    B.torus(p + "_PipeFanRim", (7.4, -2.6, 30.5), 1.62, 0.14, SOOT, col("55_TURBINES"),
            axis=(0, 1, 0), major_seg=20)
    return rotors


# ---------------------------------------------------------------------------
# Вариант C — «Широкая рафинерия»: низкий длинный корпус, ряд труб, 2 градирни
# ---------------------------------------------------------------------------

def variant_c():
    p = "VeilFactory_C"
    steel = VARIANTS["C"]["steel"]
    c0 = col("00_BASE")
    box(p + "_Pad", (0, 0, 0.35), (64.0, 52.0, 0.7), CONCRETE, c0)
    box(p + "_PadTop", (0, 0, 0.74), (63.2, 51.2, 0.08), DECK, c0, rec=False)

    build_hall(p + "_Hall", 0, 0, 20.0, 8.5, (1.0, 10.0, 19.0, 28.0), 38.0, door_w=8.0)
    build_interior(p + "_Hall", 0, 0, 20.0, 8.5, (1.0, 10.0, 19.0, 28.0))
    build_veil_core(p + "_Hall", -14.0, 8.5 + 1.55, 34.0, rings=5)

    # ряд дымовых труб — за корпусом, между градирнями; фасад остаётся чистым
    for idx, (x, z1, r) in enumerate((
        (-12.6, 52.0, 0.90), (-7.56, 46.0, 0.72), (-2.52, 50.0, 0.82),
        (2.52, 44.0, 0.75), (7.56, 48.0, 0.88), (12.6, 54.0, 0.78),
    )):
        build_stack(p + "_Row", x, 12.5, 1.0, z1, r, idx + 1)
    build_stack(p + "_Yard", -27.0, -6.0, 1.0, 34.0, 0.70, 7)
    build_stack(p + "_Yard", 27.0, -6.0, 1.0, 30.0, 0.70, 8)
    build_pipe_rack(p + "_Front", -26.0, 26.0, -18.5, (5.0, 9.0, 13.0), steel, max_pipes=3)

    pipes = col("10_PIPES")
    for side in (-1, 1):
        x = side * 23.0
        for i in range(6):
            y = -15.0 + i * 5.0
            B.box(p + "_SidePost_%d_%d" % (side, i), (x, y, 6.8), (0.34, 0.34, 13.6),
                  steel, pipes)
        for tz in (5.0, 9.0, 13.0):
            B.box(p + "_SideBeam_%d_%d" % (side, int(tz)), (x, -1.0, tz), (0.4, 24.0, 0.28),
                  steel, pipes)
            for j in range(2):
                B.rod(p + "_SidePipe_%d_%d_%d" % (side, int(tz), j),
                      (x, -13.0 + j * 1.1, tz + 0.3), (x, 11.0 + j * 1.1, tz + 0.3),
                      0.24, RUST, pipes, seg=8)

    fans = []
    for idx, x in enumerate((-21.0, 21.0)):
        fans.append(build_cooling(p + "_Yard", x, 18.5, idx + 1, scale=0.90, hf=1.0))
    for i in range(3):
        B.rod(p + "_CoolBridge_%d" % i, (-17.0, 18.5, 30.0 + i * 6.0),
              (17.0, 18.5, 30.0 + i * 6.0), 0.22, steel, col("30_TOWERS"), seg=8)

    rotors = []
    for idx, x in enumerate((-14.0, 0.0, 14.0)):
        build_turbine(p + "_Roof", x, 0.0, 44.0, 38.6, idx + 1, steel)
        rotors.append(rotor_y(p + "_Turbine_Rotor_%s" % "ABC"[idx], 4, 1.05, 4.55,
                              1.45, 0.85, 0.24, 1.5, (x, -3.98, 44.0), segments=18))
    for idx, x in enumerate((-21.0, 21.0)):
        rotors.append(rotor_z(p + "_CoolFan_Rotor_%s" % "LR"[idx], 10, 0.75, 3.05 * 0.9,
                              0.62, 0.34, 0.10, 0.65, (x, 18.5, fans[idx]), segments=14))
    for idx, sx in enumerate((-1, 1)):
        rotors.append(rotor_x(p + "_ProcessFan_Rotor_%s" % "LR"[idx], 8, 0.42, 1.75,
                              0.40, 0.22, 0.06, 0.40, (sx * 20.25, 0.0, 24.0), segments=12))
        B.torus(p + "_ProcessFanRim_%s" % "LR"[idx], (sx * 20.35, 0.0, 24.0), 1.82, 0.16,
                SOOT, col("55_TURBINES"), axis=(1, 0, 0), major_seg=20)
    rotors.append(rotor_y(p + "_PipeFan_Rotor_A", 8, 0.55, 1.85, 0.60, 0.32, 0.08, 0.8,
                          (0.0, -20.4, 9.3), segments=12))
    B.torus(p + "_PipeFanRim", (0.0, -20.2, 9.3), 1.92, 0.16, SOOT, col("55_TURBINES"),
            axis=(0, 1, 0), major_seg=22)
    build_pipe_risers(p + "_Yard", (-9.0, -6.0, -3.0, 0.0, 3.0, 6.0, 9.0), -23.0, 18.0,
                      0.30, steel)
    return rotors


# ---------------------------------------------------------------------------
# Вариант D — «Двойной шпиль»: два шпиля, мосты, турбины на перекладине
# ---------------------------------------------------------------------------

def variant_d():
    p = "VeilFactory_D"
    steel = VARIANTS["D"]["steel"]
    c0 = col("00_BASE")
    box(p + "_Pad", (0, 0, 0.35), (38.0, 44.0, 0.7), CONCRETE, c0)
    box(p + "_PadTop", (0, 0, 0.74), (37.2, 43.2, 0.08), DECK, c0, rec=False)

    build_hall(p + "_Hall", 0, 1.0, 9.5, 8.0, (1.0, 12.0, 23.0, 34.0, 45.0), 56.0)
    build_interior(p + "_Hall", 0, 1.0, 9.5, 8.0, (1.0, 12.0, 23.0, 34.0, 45.0))
    build_veil_core(p + "_Hall", 0, 1.0 + 8.0 + 1.55, 44.0, rings=6)

    h_left = build_spire(p + "_Spire", -13.0, -4.0, 2.6, 86.0, steel, 1)
    h_right = build_spire(p + "_Spire", 13.0, -4.0, 2.6, 82.0, steel, 2)
    build_skybridge(p + "_LinkLow", -13.0, 13.0, -4.0, 70.0, 3.4, steel)
    build_skybridge(p + "_LinkHigh", -13.0, 13.0, -4.0, 78.0, 2.6, steel)

    build_cooling(p + "_Yard", 0.0, 15.5, 1, scale=0.85, hf=1.08)
    build_stack(p + "_Yard", -10.5, 15.5, 1.0, 50.0, 0.75, 1)
    build_stack(p + "_Yard", 10.5, 15.5, 1.0, 46.0, 0.75, 2)
    build_stack(p + "_Yard", -16.5, 3.0, 1.0, 30.0, 0.55, 3)
    for idx, x in enumerate((-16.5, 16.5)):
        B.rod(p + "_Vent_%d" % idx, (x, -17.5, 1.0), (x, -17.5, 16.0), 0.45, SOOT,
              col("10_PIPES"), seg=10)
        B.torus(p + "_VentCap_%d" % idx, (x, -17.5, 16.1), 0.62, 0.10, SOOT,
                col("10_PIPES"), major_seg=14)
        collider(p + "_Vent_%d" % idx, (x, -17.5, 8.0), (1.2, 1.2, 16.0))
        B.marker("FX_Smoke_Vent_%02d" % (idx + 1), (x, -17.5, 16.3))
    for i in range(3):
        build_pipe_rack(p + "_Yard", -17.0, 17.0, -10.5 - i * 1.8, (4.0 + i * 3.0,),
                        steel, max_pipes=2)
    B.marker("FX_Smoke_Process_3", (0.0, 0.4, 68.9))

    rotors = []
    for idx, x in enumerate((-8.0, 0.0, 8.0)):
        build_turbine(p + "_Roof", x, -4.0, 64.0, 56.6, idx + 1, steel)
        rotors.append(rotor_y(p + "_Turbine_Rotor_%s" % "ABC"[idx], 4, 1.05, 4.55,
                              1.45, 0.85, 0.24, 1.5, (x, -4.0 - 3.98, 64.0), segments=18))
    for idx, (x, top) in enumerate(((-13.0, h_left), (13.0, h_right))):
        B.ring_slab(p + "_SpireFanDeck_%d" % idx, (x, -4.0, top), 2.2, 3.2, 0.2, SOOT,
                    col("55_TURBINES"), seg=28)
        B.torus(p + "_SpireFanRim_%d" % idx, (x, -4.0, top + 0.25), 2.3, 0.12, SOOT,
                col("55_TURBINES"), major_seg=28)
        rotors.append(rotor_z(p + "_SpireFan_Rotor_%s" % "LR"[idx], 8, 0.55, 2.05,
                              0.50, 0.26, 0.08, 0.55, (x, -4.0, top + 0.35), segments=16))
    for idx, sx in enumerate((-1, 1)):
        rotors.append(rotor_x(p + "_ProcessFan_Rotor_%s" % "LR"[idx], 8, 0.42, 1.75,
                              0.40, 0.22, 0.06, 0.40, (sx * 9.75, 4.0, 30.0), segments=12))
        B.torus(p + "_ProcessFanRim_%s" % "LR"[idx], (sx * 9.85, 4.0, 30.0), 1.82, 0.16,
                SOOT, col("55_TURBINES"), axis=(1, 0, 0), major_seg=20)
    return rotors


BUILDERS = {"B": variant_b, "C": variant_c, "D": variant_d}


# ---------------------------------------------------------------------------
# Экспорт
# ---------------------------------------------------------------------------

def write_colliders(variant):
    path = OUT_DIR + "/VeilFactory_%s_Colliders.csv" % variant
    with open(path, "w") as fh:
        for name, center, size in COLLIDERS:
            fh.write("%s|%.3f|%.3f|%.3f|%.3f|%.3f|%.3f\n" % (
                name, center[0], center[1], center[2], size[0], size[1], size[2]))
    print("COLLIDERS", len(COLLIDERS), path)


def run(variant):
    try:
        prepare()
        body = build(variant)
        return finish(variant, body)
    except BaseException:
        import traceback
        with open(OUT_DIR + "/run_error.txt", "w") as fh:
            fh.write(traceback.format_exc())
        raise


def prepare():
    """Сброс сцены и материалов. Отдельный вызов: reset ломает контекст операторов."""
    del COLLIDERS[:]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    B.reset_scene()
    B.make_materials()
    print("PHASE materials", flush=True)


def build(variant):
    """Геометрия + слияние в корпус. Отдельный вызов от экспорта."""
    rotors = BUILDERS[variant]()
    print("PHASE geometry", len(bpy.data.objects), flush=True)

    mover_set = set(rotors)
    body_parts = [o for o in bpy.data.objects if o.type == "MESH" and o not in mover_set]
    print("PHASE join", len(body_parts), flush=True)
    body = B.join(body_parts, "VeilFactory_%s_Body" % variant)
    print("PHASE joined", flush=True)

    bpy.context.scene.render.engine = "BLENDER_WORKBENCH"
    bpy.context.scene.view_settings.look = "None"
    bpy.context.view_layer.update()
    print("PHASE updated", flush=True)
    return body


def finish(variant, body=None):
    """Статистика, CSV коллайдеров, FBX и .blend."""
    if body is None:
        body = bpy.data.objects.get("VeilFactory_%s_Body" % variant)
    if body is None:
        raise RuntimeError("нет корпуса VeilFactory_%s_Body" % variant)
    rotors = [o for o in bpy.data.objects if "_Rotor_" in o.name and o.type == "MESH"]
    markers = [o for o in bpy.data.objects if o.type == "EMPTY"]

    bounds = B.world_bounds([body] + rotors)
    print("PHASE bounds", flush=True)
    print("VARIANT", variant)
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

    os.makedirs(OUT_DIR, exist_ok=True)
    blend_path = OUT_DIR + "/VeilFactory_%s.blend" % variant
    fbx_path = OUT_DIR + "/VeilFactory_%s.fbx" % variant
    write_colliders(variant)
    print("PHASE colliders", flush=True)
    # В сцене только корпус, роторы и маркеры — экспортируем всё.
    # use_selection обнуляется после read_factory_settings (нет selected_objects).
    print("PHASE export", flush=True)
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=False,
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
    print("PHASE exported", os.path.getsize(fbx_path), flush=True)
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print("SAVED", blend_path)
    print("SAVED", fbx_path, os.path.getsize(fbx_path))
    return body


if __name__ == "__main__":
    run(os.environ.get("VEIL_VARIANT", "B"))
