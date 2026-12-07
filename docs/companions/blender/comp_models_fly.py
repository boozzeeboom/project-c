# T-COMP02 — 10 летающих компаньонов.

import math

from comp_lib import (TAU, DEG, make_palette, root, pivot, sphere, box, cyl,
                      cone, torus, rotor, wing, eye)


def build_sokol(coll):
    pal = make_palette("fly01", (0.62, 0.66, 0.72), (0.95, 0.42, 0.08), (0.25, 1.35, 2.4))
    r = root(coll, "Comp_Fly_01_Sokol")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Body", (0, 0, 0), (0.24, 0.21, 0.22), pal['hull'], segments=28, rings=16)
    cyl(coll, bob, "Belt", (0, 0, 0), 0.245, 0.05, pal['accent'], verts=28, smoothing='smooth')
    sphere(coll, bob, "Face", (0, -0.17, 0.02), (0.15, 0.10, 0.13), pal['glass'], segments=20, rings=12)
    eye(coll, bob, "Eye", (0, -0.235, 0.02), 0.062, pal)
    for i, (sx, sy) in enumerate(((1, 1), (1, -1), (-1, 1), (-1, -1))):
        ang = math.atan2(sy, sx)
        box(coll, bob, "Arm" + str(i + 1), (sx * 0.19, sy * 0.19, 0.015),
            (0.26, 0.055, 0.045), pal['accent'], rot=(0, 0, ang), bevel=0.008)
        rotor(coll, bob, "Rotor_AZ_" + str(i + 1),
              (sx * 0.34, sy * 0.34, 0.03), 0.115, pal, blades=2)
        torus(coll, bob, "Duct" + str(i + 1), (sx * 0.34, sy * 0.34, 0.02),
              0.125, 0.022, pal['rubber'], maj_seg=20, min_seg=6)
        box(coll, bob, "Skid" + str(i + 1), (sx * 0.13, sy * 0.13, -0.24),
            (0.025, 0.025, 0.12), pal['rubber'], bevel=0.004)
    sphere(coll, bob, "FootL", (-0.13, 0, -0.30), (0.06, 0.06, 0.025), pal['rubber'], segments=12, rings=8)
    sphere(coll, bob, "FootR", (0.13, 0, -0.30), (0.06, 0.06, 0.025), pal['rubber'], segments=12, rings=8)
    pivot(coll, bob, "Thruster_L", (-0.06, 0.03, -0.26))
    pivot(coll, bob, "Thruster_R", (0.06, 0.03, -0.26))
    cyl(coll, bob, "Antenna", (0, 0.14, 0.28), 0.008, 0.16, pal['hull'], verts=8)
    sphere(coll, bob, "AntennaTip", (0, 0.14, 0.37), (0.025, 0.025, 0.025), pal['eye'], segments=10, rings=6)
    return r


def build_osa(coll):
    pal = make_palette("fly02", (0.78, 0.64, 0.16), (0.12, 0.10, 0.08), (2.4, 1.25, 0.15))
    r = root(coll, "Comp_Fly_02_Osa")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Thorax", (0, 0.02, 0), (0.13, 0.26, 0.13), pal['hull'], segments=24, rings=14)
    sphere(coll, bob, "Abdomen", (0, 0.30, -0.01), (0.135, 0.22, 0.135), pal['accent'], segments=24, rings=14)
    sphere(coll, bob, "Head", (0, -0.28, 0.02), (0.11, 0.12, 0.10), pal['hull'], segments=20, rings=12)
    eye(coll, bob, "Eye_L", (-0.06, -0.36, 0.03), 0.045, pal)
    eye(coll, bob, "Eye_R", (0.06, -0.36, 0.03), 0.045, pal)
    for i, sx in enumerate((-1, 1)):
        name = ("Wing_AY_L" if sx < 0 else "Wing_AY_R") + str(i + 1)
        wing(coll, bob, name, (sx * 0.09, -0.10 + i * 0.14, 0.10),
             (0.30 - i * 0.05, 0.11, 0.012), pal,
             rot=(0, 0, DEG(8 * sx)))
    for i, sx in enumerate((-1, 1)):
        pivot(coll, bob, "Antenna_AX_" + str(i + 1), (sx * 0.045, -0.34, 0.10))
        cyl(coll, bob, "AntennaRod" + str(i + 1), (sx * 0.06, -0.40, 0.19), 0.006, 0.16,
            pal['rubber'], verts=6)
    for i, (sx, sy) in enumerate(((-1, -0.08), (1, -0.08), (-1, 0.16), (1, 0.16))):
        p = pivot(coll, bob, "Leg_AX_" + str(i + 1), (sx * 0.09, sy, -0.09))
        box(coll, p, "Leg" + str(i + 1), (sx * 0.03, 0, -0.09), (0.018, 0.018, 0.16),
            pal['rubber'], rot=(0, DEG(22 * sx), 0), bevel=0.003)
    cone(coll, bob, "Sting", (0, 0.53, -0.01), 0.035, 0.0, 0.10, pal['rubber'], rot=(DEG(-90), 0, 0))
    pivot(coll, bob, "Thruster_L", (-0.09, 0.10, -0.09))
    pivot(coll, bob, "Thruster_R", (0.09, 0.10, -0.09))
    return r


def build_koltso(coll):
    pal = make_palette("fly03", (0.30, 0.52, 0.62), (0.90, 0.72, 0.22), (0.35, 1.5, 2.2))
    r = root(coll, "Comp_Fly_03_Koltso")
    bob = pivot(coll, r, "BobRoot")
    torus(coll, bob, "Ring", (0, 0, 0), 0.32, 0.035, pal['hull'], rot=(DEG(90), 0, 0), maj_seg=28, min_seg=8)
    torus(coll, bob, "RingInner", (0, 0, 0), 0.27, 0.015, pal['accent'], rot=(DEG(90), 0, 0), maj_seg=28, min_seg=6)
    sphere(coll, bob, "Core", (0, 0, 0), (0.135, 0.135, 0.135), pal['glass'], segments=24, rings=14)
    sphere(coll, bob, "CoreGlow", (0, 0, 0), (0.075, 0.075, 0.075), pal['eye'], segments=16, rings=10)
    for i in range(3):
        a = i * TAU / 3.0
        rotor(coll, bob, "Rotor_AZ_" + str(i + 1),
              (math.cos(a) * 0.31, 0, math.sin(a) * 0.31), 0.075, pal, blades=2)
    eye(coll, bob, "Eye", (0, -0.33, 0), 0.06, pal, scale=(1, 0.7, 1))
    for i in range(3):
        a = i * TAU / 3.0 + math.pi / 3.0
        box(coll, bob, "Fin" + str(i + 1), (math.cos(a) * 0.40, 0, math.sin(a) * 0.40),
            (0.09, 0.02, 0.05), pal['accent'], rot=(0, -a, 0), bevel=0.004)
    pivot(coll, bob, "Thruster_L", (-0.06, 0.02, -0.05))
    pivot(coll, bob, "Thruster_R", (0.06, 0.02, -0.05))
    return r


def build_fonar(coll):
    pal = make_palette("fly04", (0.24, 0.26, 0.24), (0.92, 0.68, 0.18), (2.6, 1.7, 0.35))
    r = root(coll, "Comp_Fly_04_Fonar")
    bob = pivot(coll, r, "BobRoot")
    cyl(coll, bob, "TopCap", (0, 0, 0.24), 0.14, 0.05, pal['hull'], verts=20, bevel=0.008)
    cyl(coll, bob, "LampCore", (0, 0, 0.10), 0.105, 0.24, pal['eye'], verts=20, smoothing='smooth')
    for i in range(4):
        a = i * math.pi / 2 + math.pi / 4
        box(coll, bob, "Cage" + str(i + 1),
            (math.cos(a) * 0.135, math.sin(a) * 0.135, 0.10),
            (0.018, 0.018, 0.30), pal['accent'], rot=(0, 0, a), bevel=0.003)
    cyl(coll, bob, "BottomRing", (0, 0, -0.025), 0.135, 0.04, pal['hull'], verts=20, bevel=0.006)
    cone(coll, bob, "Finial", (0, 0, -0.075), 0.09, 0.03, 0.08, pal['accent'], verts=12)
    torus(coll, bob, "Handle", (0, 0, 0.30), 0.06, 0.012, pal['accent'], rot=(DEG(90), 0, 0), maj_seg=16, min_seg=6)
    for i, sx in enumerate((-1, 1)):
        p = pivot(coll, bob, "Rotor_AZ_" + str(i + 1), (sx * 0.20, 0, 0.16))
        cyl(coll, p, "Pod", (0, 0, 0), 0.055, 0.16, pal['accent'], rot=(DEG(90), 0, 0), verts=16)
        rotor(coll, p, "Fan" + str(i + 1), (0, 0, 0.10), 0.048, pal, blades=3)
        pivot(coll, bob, "Thruster_" + ("L" if sx < 0 else "R"), (sx * 0.20, 0.0, 0.05))
    eye(coll, bob, "Eye", (0, -0.145, 0.10), 0.05, pal, scale=(1, 0.6, 1))
    cyl(coll, bob, "Antenna", (0, 0.10, 0.33), 0.006, 0.14, pal['hull'], verts=6)
    sphere(coll, bob, "AntennaTip", (0, 0.10, 0.41), (0.02, 0.02, 0.02), pal['eye'], segments=10, rings=6)
    return r


def build_skat(coll):
    pal = make_palette("fly05", (0.20, 0.30, 0.38), (0.85, 0.35, 0.30), (0.3, 1.1, 2.4))
    r = root(coll, "Comp_Fly_05_Skat")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "WingBody", (0, 0, 0), (0.52, 0.40, 0.055), pal['hull'], segments=32, rings=16)
    sphere(coll, bob, "Spine", (0, 0.02, 0.04), (0.09, 0.30, 0.07), pal['accent'], segments=20, rings=12)
    for i, sx in enumerate((-1, 1)):
        box(coll, bob, "TipFin" + str(i + 1), (sx * 0.47, 0.02, 0.015),
            (0.12, 0.20, 0.02), pal['accent'], rot=(0, 0, DEG(-18 * sx)), bevel=0.004)
        p = pivot(coll, bob, "Rotor_AZ_" + str(i + 1), (sx * 0.22, 0.03, 0.045))
        torus(coll, p, "Duct", (0, 0, 0.01), 0.10, 0.018, pal['rubber'], maj_seg=18, min_seg=6)
        rotor(coll, p, "Fan", (0, 0, 0.012), 0.085, pal, blades=2)
        pivot(coll, bob, "Thruster_" + ("L" if sx < 0 else "R"), (sx * 0.10, 0.12, -0.04))
    box(coll, bob, "EyeStrip", (0, -0.36, 0.02), (0.22, 0.05, 0.035), pal['eye'], bevel=0.006)
    for i, sx in enumerate((-1, 1)):
        box(coll, bob, "TailFin" + str(i + 1), (sx * 0.08, 0.34, 0.05),
            (0.02, 0.14, 0.10), pal['accent'], rot=(DEG(20), 0, DEG(12 * sx)), bevel=0.003)
    box(coll, bob, "Tail", (0, 0.46, 0.02), (0.03, 0.22, 0.012), pal['rubber'], bevel=0.003)
    return r


def build_oko(coll):
    pal = make_palette("fly06", (0.36, 0.30, 0.44), (0.92, 0.78, 0.30), (2.2, 0.35, 1.6))
    r = root(coll, "Comp_Fly_06_Oko")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "EyeBall", (0, 0, 0), (0.30, 0.28, 0.30), pal['glass'], segments=32, rings=16)
    cyl(coll, bob, "Iris", (0, -0.27, 0), 0.15, 0.03, pal['eye'], rot=(DEG(90), 0, 0), verts=24, smoothing='smooth')
    sphere(coll, bob, "Pupil", (0, -0.295, 0), (0.065, 0.02, 0.065), pal['rubber'], segments=20, rings=10)
    torus(coll, bob, "Socket", (0, 0, 0), 0.30, 0.03, pal['hull'], rot=(DEG(90), 0, 0), maj_seg=28, min_seg=8)
    for i in range(3):
        p = pivot(coll, bob, "Orbit_AZ_" + str(i + 1), (0, 0, 0), rot=(0, 0, i * TAU / 3.0))
        box(coll, p, "Shard" + str(i + 1), (0, -0.36, 0.06),
            (0.10, 0.05, 0.14), pal['accent'], rot=(DEG(18), 0, 0), bevel=0.008)
    for i in range(4):
        a = i * math.pi / 2 + math.pi / 4
        pivot(coll, bob, "Thruster_" + str(i + 1),
              (math.cos(a) * 0.20, math.sin(a) * 0.20, -0.20))
    return r


def build_blyudtse(coll):
    pal = make_palette("fly07", (0.60, 0.62, 0.66), (0.15, 0.55, 0.62), (0.4, 1.8, 1.2))
    r = root(coll, "Comp_Fly_07_Blyudtse")
    bob = pivot(coll, r, "BobRoot")
    cyl(coll, bob, "Disc", (0, 0, 0), 0.36, 0.06, pal['hull'], verts=32, bevel=0.012)
    sphere(coll, bob, "Dome", (0, 0, 0.07), (0.18, 0.18, 0.11), pal['glass'], segments=24, rings=14)
    cone(coll, bob, "Under", (0, 0, -0.06), 0.20, 0.10, 0.06, pal['accent'], verts=24)
    torus(coll, bob, "Rim", (0, 0, 0), 0.345, 0.022, pal['accent'], maj_seg=32, min_seg=8)
    for i in range(3):
        a = i * TAU / 3.0
        sphere(coll, bob, "Light" + str(i + 1),
               (math.cos(a) * 0.31, math.sin(a) * 0.31, -0.005),
               (0.035, 0.035, 0.03), pal['eye'], segments=12, rings=8)
        leg = pivot(coll, bob, "Leg_AX_" + str(i + 1),
                    (math.cos(a) * 0.22, math.sin(a) * 0.22, -0.07))
        box(coll, leg, "Leg", (0, 0, -0.09), (0.025, 0.025, 0.18), pal['rubber'], bevel=0.004)
        sphere(coll, leg, "Pad", (0, 0, -0.19), (0.045, 0.045, 0.018), pal['rubber'], segments=10, rings=6)
        pivot(coll, bob, "Thruster_" + str(i + 1),
              (math.cos(a) * 0.14, math.sin(a) * 0.14, -0.085))
    cyl(coll, bob, "Antenna", (0, 0, 0.19), 0.006, 0.10, pal['hull'], verts=6)
    sphere(coll, bob, "AntennaTip", (0, 0, 0.25), (0.02, 0.02, 0.02), pal['eye'], segments=10, rings=6)
    eye(coll, bob, "Eye", (0, -0.20, 0.015), 0.05, pal, scale=(1, 0.65, 1))
    return r


def build_meduza(coll):
    pal = make_palette("fly08", (0.28, 0.36, 0.52), (0.55, 0.30, 0.72), (1.6, 0.5, 2.4))
    r = root(coll, "Comp_Fly_08_Meduza")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Bell", (0, 0, 0.02), (0.30, 0.30, 0.18), pal['glass'], segments=28, rings=16)
    sphere(coll, bob, "Core", (0, 0, -0.01), (0.13, 0.13, 0.09), pal['eye'], segments=20, rings=12)
    torus(coll, bob, "Collar", (0, 0, -0.08), 0.24, 0.018, pal['accent'], maj_seg=24, min_seg=6)
    for i in range(6):
        a = i * TAU / 6.0
        p = pivot(coll, bob, "Tendril_AX_" + str(i + 1),
                  (math.cos(a) * 0.20, math.sin(a) * 0.20, -0.10))
        for j in range(3):
            cyl(coll, p, "Seg" + str(i + 1) + "_" + str(j + 1),
                (0, 0, -0.05 - j * 0.09), 0.012 - j * 0.002, 0.09,
                pal['accent'] if j % 2 == 0 else pal['hull'], verts=8,
                smoothing='smooth')
    for i in range(3):
        a = i * TAU / 3.0
        pivot(coll, bob, "Thruster_" + str(i + 1),
              (math.cos(a) * 0.10, math.sin(a) * 0.10, -0.06))
    cyl(coll, bob, "Antenna", (0, 0, 0.20), 0.005, 0.10, pal['hull'], verts=6)
    sphere(coll, bob, "AntennaTip", (0, 0, 0.26), (0.018, 0.018, 0.018), pal['eye'], segments=10, rings=6)
    return r


def build_kait(coll):
    pal = make_palette("fly09", (0.66, 0.30, 0.24), (0.92, 0.86, 0.72), (0.3, 1.2, 2.6))
    r = root(coll, "Comp_Fly_09_Kait")
    bob = pivot(coll, r, "BobRoot")
    box(coll, bob, "Body", (0, 0, 0), (0.30, 0.38, 0.035), pal['hull'],
        rot=(0, DEG(45), 0), bevel=0.008)
    box(coll, bob, "Spine", (0, 0, 0.03), (0.035, 0.40, 0.03), pal['accent'], bevel=0.005)
    for i, sx in enumerate((-1, 1)):
        rotor(coll, bob, "Rotor_AZ_" + str(i + 1), (sx * 0.24, 0.02, 0.03), 0.09, pal, blades=2)
        pivot(coll, bob, "Thruster_" + ("L" if sx < 0 else "R"), (sx * 0.08, 0.10, -0.03))
        box(coll, bob, "TailFin" + str(i + 1), (sx * 0.10, 0.30, -0.01),
            (0.02, 0.16, 0.10), pal['accent'], rot=(DEG(24), 0, DEG(10 * sx)), bevel=0.003)
    cyl(coll, bob, "Core_AZ_1", (0, 0.16, -0.06), 0.06, 0.05, pal['rubber'], verts=16)
    box(coll, bob, "Tether", (0, 0.29, -0.06), (0.008, 0.20, 0.008), pal['rubber'], bevel=0.002)
    eye(coll, bob, "Eye", (0, -0.205, 0.02), 0.05, pal, scale=(1, 0.6, 1))
    return r


def build_zhuk(coll):
    pal = make_palette("fly10", (0.22, 0.30, 0.20), (0.85, 0.62, 0.12), (2.0, 1.4, 0.2))
    r = root(coll, "Comp_Fly_10_Zhuk")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Carapace", (0, 0.02, 0.02), (0.28, 0.34, 0.15), pal['hull'], segments=28, rings=14)
    box(coll, bob, "Belly", (0, 0.02, -0.10), (0.34, 0.46, 0.08), pal['rubber'], bevel=0.02)
    sphere(coll, bob, "Head", (0, -0.30, 0.01), (0.13, 0.12, 0.10), pal['accent'], segments=20, rings=12)
    eye(coll, bob, "Eye_L", (-0.07, -0.39, 0.03), 0.042, pal)
    eye(coll, bob, "Eye_R", (0.07, -0.39, 0.03), 0.042, pal)
    for i, sx in enumerate((-1, 1)):
        cone(coll, bob, "Mandible" + str(i + 1), (sx * 0.05, -0.43, -0.03), 0.02, 0.005, 0.09,
             pal['rubber'], rot=(DEG(100), 0, DEG(25 * sx)))
        pivot(coll, bob, "Antenna_AX_" + str(i + 1), (sx * 0.05, -0.36, 0.09))
        cyl(coll, bob, "AntennaRod" + str(i + 1), (sx * 0.07, -0.43, 0.17), 0.006, 0.16,
            pal['rubber'], verts=6)
    for i, (sx, sy) in enumerate(((1, 1), (1, -1), (-1, 1), (-1, -1))):
        rotor(coll, bob, "Rotor_AZ_" + str(i + 1), (sx * 0.21, sy * 0.20, 0.17), 0.085, pal, blades=2)
        torus(coll, bob, "Pod" + str(i + 1), (sx * 0.21, sy * 0.20, 0.16),
              0.095, 0.016, pal['accent'], maj_seg=18, min_seg=6)
    for i, sx in enumerate((-1, 1)):
        for j in range(3):
            p = pivot(coll, bob, "Leg_AX_" + str((i * 3) + j + 1),
                      (sx * 0.16, -0.12 + j * 0.14, -0.06))
            box(coll, p, "Leg", (sx * 0.05, 0, -0.07), (0.018, 0.018, 0.14),
                pal['rubber'], rot=(0, DEG(26 * sx), 0), bevel=0.003)
    pivot(coll, bob, "Thruster_L", (-0.08, 0.08, -0.15))
    pivot(coll, bob, "Thruster_R", (0.08, 0.08, -0.15))
    return r


BUILDERS = [
    build_sokol, build_osa, build_koltso, build_fonar, build_skat,
    build_oko, build_blyudtse, build_meduza, build_kait, build_zhuk,
]

