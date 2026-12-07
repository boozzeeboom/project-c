# T-COMP02 — 10 наземных компаньонов (origin на земле, z=0).

import math

from comp_lib import (TAU, DEG, make_palette, root, pivot, sphere, box, cyl,
                      cone, torus, rotor, wheel, limb, eye)


def build_gusenitsa(coll):
    pal = make_palette("gnd01", (0.42, 0.44, 0.40), (0.85, 0.55, 0.12), (0.3, 1.6, 1.0))
    r = root(coll, "Comp_Gnd_01_Gusenitsa")
    bob = pivot(coll, r, "BobRoot")
    box(coll, bob, "Hull", (0, 0, 0.24), (0.32, 0.52, 0.18), pal['hull'], bevel=0.03)
    box(coll, bob, "Deck", (0, 0.03, 0.35), (0.26, 0.40, 0.05), pal['accent'], bevel=0.012)
    box(coll, bob, "Nose", (0, -0.28, 0.22), (0.26, 0.10, 0.12), pal['accent'], rot=(DEG(-12), 0, 0), bevel=0.01)
    for i, sx in enumerate((-1, 1)):
        box(coll, bob, "Track" + str(i + 1), (sx * 0.22, 0, 0.11),
            (0.12, 0.55, 0.20), pal['rubber'], bevel=0.03)
        box(coll, bob, "Fender" + str(i + 1), (sx * 0.22, 0, 0.22),
            (0.15, 0.58, 0.03), pal['accent'], bevel=0.008)
        for j, sy in enumerate((-1, 1)):
            wheel(coll, r, "Wheel_AX_" + ("L" if sx < 0 else "R") + ("F" if sy < 0 else "B"),
                  (sx * 0.30, sy * 0.18, 0.11), 0.095, 0.045, pal)
    eye(coll, bob, "Eye", (0, -0.335, 0.28), 0.05, pal, scale=(1, 0.7, 1))
    sphere(coll, bob, "LightL", (-0.10, -0.335, 0.22), (0.03, 0.02, 0.03), pal['eye'], segments=10, rings=6)
    sphere(coll, bob, "LightR", (0.10, -0.335, 0.22), (0.03, 0.02, 0.03), pal['eye'], segments=10, rings=6)
    pivot(coll, bob, "Antenna_AX_1", (0.10, 0.20, 0.37))
    cyl(coll, bob, "Antenna", (0.12, 0.22, 0.47), 0.006, 0.18, pal['rubber'], verts=6)
    pivot(coll, bob, "Vent_L", (-0.09, 0.24, 0.30))
    pivot(coll, bob, "Vent_R", (0.09, 0.24, 0.30))
    return r


def build_rover(coll):
    pal = make_palette("gnd02", (0.58, 0.58, 0.54), (0.18, 0.42, 0.62), (0.3, 1.2, 2.2))
    r = root(coll, "Comp_Gnd_02_Rover")
    bob = pivot(coll, r, "BobRoot")
    box(coll, bob, "Chassis", (0, 0, 0.22), (0.30, 0.44, 0.10), pal['hull'], bevel=0.02)
    box(coll, bob, "Cargo", (0, 0.14, 0.30), (0.24, 0.16, 0.10), pal['accent'], bevel=0.012)
    box(coll, bob, "SensorMast", (0, -0.12, 0.36), (0.05, 0.05, 0.16), pal['rubber'], bevel=0.006)
    sphere(coll, bob, "SensorHead", (0, -0.14, 0.46), (0.09, 0.09, 0.075), pal['glass'], segments=18, rings=10)
    eye(coll, bob, "Eye", (0, -0.22, 0.46), 0.04, pal, scale=(1, 0.7, 1))
    for i, sx in enumerate((-1, 1)):
        for j, sy in enumerate((-1, 1)):
            wheel(coll, r, "Wheel_AX_" + ("L" if sx < 0 else "R") + ("F" if sy < 0 else "B"),
                  (sx * 0.20, sy * 0.22, 0.12), 0.12, 0.06, pal)
            box(coll, bob, "Arm" + str(i) + str(j), (sx * 0.17, sy * 0.22, 0.19),
                (0.08, 0.05, 0.05), pal['accent'], bevel=0.006)
    pivot(coll, bob, "Antenna_AX_1", (0.11, 0.18, 0.32))
    cyl(coll, bob, "Antenna", (0.12, 0.19, 0.42), 0.005, 0.16, pal['rubber'], verts=6)
    pivot(coll, bob, "Vent_L", (-0.08, 0.24, 0.22))
    pivot(coll, bob, "Vent_R", (0.08, 0.24, 0.22))
    return r


def build_geksa(coll):
    pal = make_palette("gnd03", (0.34, 0.40, 0.30), (0.80, 0.70, 0.20), (1.6, 1.8, 0.25))
    r = root(coll, "Comp_Gnd_03_Geksa")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Body", (0, 0.02, 0.30), (0.20, 0.26, 0.11), pal['hull'], segments=24, rings=14)
    box(coll, bob, "Spine", (0, 0.02, 0.36), (0.10, 0.30, 0.04), pal['accent'], bevel=0.012)
    sphere(coll, bob, "Head", (0, -0.26, 0.30), (0.10, 0.10, 0.08), pal['accent'], segments=18, rings=10)
    eye(coll, bob, "Eye", (0, -0.34, 0.31), 0.04, pal, scale=(1, 0.7, 1))
    for i, sx in enumerate((-1, 1)):
        pivot(coll, bob, "Antenna_AX_" + str(i + 1), (sx * 0.04, -0.30, 0.36))
        cyl(coll, bob, "AntennaRod" + str(i + 1), (sx * 0.05, -0.36, 0.45), 0.005, 0.14,
            pal['rubber'], verts=6)
        for j, sy in enumerate((-0.18, 0.0, 0.18)):
            limb(coll, r, "Leg_AX_" + str((i * 3) + j + 1),
                 (sx * 0.16, sy + 0.02, 0.28), 0.13, 0.14, 0.026, pal,
                 splay=28 * sx, bend=14)
    pivot(coll, bob, "Vent_L", (-0.08, 0.20, 0.26))
    pivot(coll, bob, "Vent_R", (0.08, 0.20, 0.26))
    return r


def build_pes(coll):
    pal = make_palette("gnd04", (0.50, 0.46, 0.40), (0.72, 0.24, 0.16), (0.4, 1.8, 1.2))
    r = root(coll, "Comp_Gnd_04_Pes")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Body", (0, 0.04, 0.34), (0.16, 0.30, 0.13), pal['hull'], segments=24, rings=14)
    box(coll, bob, "Back", (0, 0.04, 0.42), (0.18, 0.30, 0.05), pal['accent'], bevel=0.012)
    sphere(coll, bob, "Head", (0, -0.30, 0.38), (0.10, 0.11, 0.09), pal['hull'], segments=20, rings=12)
    box(coll, bob, "Muzzle", (0, -0.38, 0.34), (0.09, 0.09, 0.07), pal['accent'], bevel=0.01)
    eye(coll, bob, "Eye_L", (-0.045, -0.385, 0.40), 0.03, pal)
    eye(coll, bob, "Eye_R", (0.045, -0.385, 0.40), 0.03, pal)
    for i, sx in enumerate((-1, 1)):
        cone(coll, bob, "Ear" + str(i + 1), (sx * 0.06, -0.27, 0.47), 0.035, 0.005, 0.08,
             pal['accent'], rot=(DEG(-12), 0, DEG(18 * sx)))
    jaw = pivot(coll, bob, "Jaw_AX", (0, -0.34, 0.33))
    box(coll, jaw, "Jaw", (0, -0.04, -0.02), (0.08, 0.10, 0.03), pal['rubber'], bevel=0.006)
    for i, sx in enumerate((-1, 1)):
        for j, sy in enumerate((-1, 1)):
            limb(coll, r, "Leg_AX_" + ("L" if sx < 0 else "R") + ("F" if sy < 0 else "B"),
                 (sx * 0.11, sy * 0.20 + 0.02, 0.30), 0.12, 0.14, 0.028, pal,
                 splay=6 * sx, bend=10)
    p = pivot(coll, bob, "Tail_AY", (0, 0.30, 0.40), rot=(DEG(-35), 0, 0))
    box(coll, p, "Tail", (0, 0.08, 0.0), (0.03, 0.18, 0.03), pal['accent'], bevel=0.004)
    pivot(coll, bob, "Vent_L", (-0.06, 0.22, 0.34))
    pivot(coll, bob, "Vent_R", (0.06, 0.22, 0.34))
    return r


def build_zmey(coll):
    pal = make_palette("gnd05", (0.26, 0.34, 0.30), (0.85, 0.62, 0.18), (0.4, 2.0, 0.6))
    r = root(coll, "Comp_Gnd_05_Zmey")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Head", (0, -0.36, 0.16), (0.11, 0.13, 0.08), pal['hull'], segments=20, rings=12)
    eye(coll, bob, "Eye_L", (-0.05, -0.45, 0.19), 0.028, pal)
    eye(coll, bob, "Eye_R", (0.05, -0.45, 0.19), 0.028, pal)
    jaw = pivot(coll, bob, "Jaw_AX", (0, -0.40, 0.13))
    box(coll, jaw, "Jaw", (0, -0.03, -0.02), (0.08, 0.09, 0.025), pal['rubber'], bevel=0.005)
    for i in range(4):
        p = pivot(coll, bob, "Tendril_AX_" + str(i + 1),
                  (0, -0.22 + i * 0.14, 0.14), rot=(0, 0, DEG(6 * (i + 1))))
        sphere(coll, p, "Seg" + str(i + 1), (0, 0.07, 0), (0.105 - i * 0.012, 0.09 - i * 0.008, 0.075 - i * 0.006),
               pal['hull'] if i % 2 == 0 else pal['accent'], segments=18, rings=10)
        box(coll, p, "Rib" + str(i + 1), (0, 0.07, 0.06), (0.03, 0.10, 0.02), pal['accent'], bevel=0.004)
    cone(coll, bob, "Tail", (0, 0.38, 0.12), 0.05, 0.005, 0.18, pal['accent'], rot=(DEG(90), 0, 0))
    for i, sx in enumerate((-1, 1)):
        pivot(coll, bob, "Antenna_AX_" + str(i + 1), (sx * 0.04, -0.42, 0.20))
        cyl(coll, bob, "AntennaRod" + str(i + 1), (sx * 0.05, -0.48, 0.26), 0.004, 0.12,
            pal['rubber'], verts=6)
    pivot(coll, bob, "Vent_L", (-0.06, 0.10, 0.16))
    pivot(coll, bob, "Vent_R", (0.06, 0.10, 0.16))
    return r


def build_tank(coll):
    pal = make_palette("gnd06", (0.36, 0.38, 0.32), (0.78, 0.50, 0.12), (2.0, 1.4, 0.2))
    r = root(coll, "Comp_Gnd_06_Tank")
    bob = pivot(coll, r, "BobRoot")
    box(coll, bob, "Hull", (0, 0, 0.22), (0.32, 0.48, 0.13), pal['hull'], bevel=0.025)
    box(coll, bob, "Glacis", (0, -0.26, 0.22), (0.30, 0.12, 0.11), pal['accent'], rot=(DEG(-18), 0, 0), bevel=0.01)
    for i, sx in enumerate((-1, 1)):
        box(coll, bob, "Track" + str(i + 1), (sx * 0.25, 0, 0.11),
            (0.14, 0.54, 0.19), pal['rubber'], bevel=0.03)
        box(coll, bob, "Fender" + str(i + 1), (sx * 0.25, 0, 0.21),
            (0.17, 0.57, 0.03), pal['accent'], bevel=0.008)
        for j, sy in enumerate((-0.18, 0.0, 0.18)):
            wheel(coll, r, "Wheel_AX_" + ("L" if sx < 0 else "R") + str(j + 1),
                  (sx * 0.33, sy, 0.10), 0.085, 0.04, pal)
    turret = pivot(coll, bob, "Turret_AZ", (0, 0.02, 0.30))
    sphere(coll, turret, "Turret", (0, 0, 0.05), (0.14, 0.16, 0.10), pal['hull'], segments=24, rings=14)
    cyl(coll, turret, "Barrel", (0, -0.20, 0.06), 0.022, 0.28, pal['rubber'],
        rot=(DEG(90), 0, 0), verts=12, smoothing='smooth')
    box(coll, turret, "Muzzle", (0, -0.35, 0.06), (0.05, 0.06, 0.05), pal['accent'], bevel=0.006)
    eye(coll, turret, "Eye", (0, -0.10, 0.10), 0.035, pal, scale=(1, 0.7, 1))
    pivot(coll, turret, "Antenna_AX_1", (0.10, 0.08, 0.12))
    cyl(coll, turret, "Antenna", (0.11, 0.09, 0.22), 0.005, 0.18, pal['rubber'], verts=6)
    pivot(coll, bob, "Vent_L", (-0.08, 0.22, 0.24))
    pivot(coll, bob, "Vent_R", (0.08, 0.22, 0.24))
    return r


def build_shar(coll):
    pal = make_palette("gnd07", (0.30, 0.34, 0.42), (0.88, 0.30, 0.22), (0.5, 1.6, 2.4))
    r = root(coll, "Comp_Gnd_07_Shar")
    bob = pivot(coll, r, "BobRoot")
    torus(coll, bob, "Orbit_AZ_1", (0, 0, 0.30), 0.30, 0.022, pal['accent'], rot=(0, 0, 0), maj_seg=28, min_seg=6)
    torus(coll, bob, "Orbit_AZ_2", (0, 0, 0.30), 0.30, 0.022, pal['accent'], rot=(DEG(90), 0, 0), maj_seg=28, min_seg=6)
    torus(coll, bob, "Orbit_AZ_3", (0, 0, 0.30), 0.30, 0.018, pal['hull'], rot=(0, DEG(90), 0), maj_seg=28, min_seg=6)
    core = pivot(coll, bob, "Core_AX", (0, 0, 0.30))
    sphere(coll, core, "Core", (0, 0, 0), (0.20, 0.20, 0.20), pal['glass'], segments=26, rings=14)
    sphere(coll, core, "Pupil", (0, -0.18, 0), (0.10, 0.06, 0.10), pal['eye'], segments=18, rings=10)
    for i, sx in enumerate((-1, 1)):
        box(coll, bob, "Pod" + str(i + 1), (sx * 0.30, 0, 0.30), (0.05, 0.10, 0.14),
            pal['hull'], bevel=0.008)
        pivot(coll, bob, "Vent_" + ("L" if sx < 0 else "R"), (sx * 0.31, 0.05, 0.24))
    return r


def build_skid(coll):
    pal = make_palette("gnd08", (0.46, 0.48, 0.50), (0.22, 0.55, 0.66), (0.4, 1.9, 2.0))
    r = root(coll, "Comp_Gnd_08_Skid")
    bob = pivot(coll, r, "BobRoot")
    box(coll, bob, "Hull", (0, 0, 0.22), (0.32, 0.48, 0.10), pal['hull'], bevel=0.02)
    box(coll, bob, "Skirt", (0, 0, 0.11), (0.36, 0.52, 0.10), pal['rubber'], bevel=0.025)
    box(coll, bob, "Nose", (0, -0.28, 0.22), (0.24, 0.10, 0.07), pal['accent'], rot=(DEG(-10), 0, 0), bevel=0.008)
    sphere(coll, bob, "Sensor", (0, -0.22, 0.30), (0.08, 0.08, 0.07), pal['glass'], segments=18, rings=10)
    eye(coll, bob, "Eye", (0, -0.29, 0.30), 0.035, pal, scale=(1, 0.7, 1))
    for i, sx in enumerate((-1, 1)):
        p = pivot(coll, bob, "Rotor_AZ_" + str(i + 1), (sx * 0.16, 0.06, 0.29))
        torus(coll, p, "Duct", (0, 0, 0.01), 0.10, 0.018, pal['accent'], maj_seg=18, min_seg=6)
        rotor(coll, p, "Fan", (0, 0, 0.012), 0.085, pal, blades=3)
        box(coll, bob, "Arm_AX_" + str(i + 1), (sx * 0.16, 0.26, 0.28),
            (0.02, 0.12, 0.09), pal['accent'], rot=(DEG(18), 0, 0), bevel=0.004)
        pivot(coll, bob, "Vent_" + ("L" if sx < 0 else "R"), (sx * 0.12, 0.16, 0.13))
    return r


def build_mnogonozhka(coll):
    pal = make_palette("gnd09", (0.40, 0.34, 0.28), (0.82, 0.68, 0.24), (1.8, 1.5, 0.3))
    r = root(coll, "Comp_Gnd_09_Mnogonozhka")
    bob = pivot(coll, r, "BobRoot")
    sphere(coll, bob, "Head", (0, -0.34, 0.20), (0.10, 0.11, 0.08), pal['hull'], segments=20, rings=12)
    eye(coll, bob, "Eye_L", (-0.045, -0.42, 0.22), 0.026, pal)
    eye(coll, bob, "Eye_R", (0.045, -0.42, 0.22), 0.026, pal)
    for i in range(3):
        p = pivot(coll, bob, "Tendril_AX_" + str(i + 1), (0, -0.16 + i * 0.16, 0.20))
        sphere(coll, p, "Seg" + str(i + 1), (0, 0.08, 0), (0.10 - i * 0.008, 0.10, 0.07),
               pal['hull'] if i % 2 == 0 else pal['accent'], segments=18, rings=10)
        box(coll, p, "Plate" + str(i + 1), (0, 0.08, 0.055), (0.06, 0.14, 0.02), pal['accent'], bevel=0.006)
    for i, sx in enumerate((-1, 1)):
        for j in range(4):
            limb(coll, r, "Leg_AX_" + str((i * 4) + j + 1),
                 (sx * 0.13, -0.22 + j * 0.13, 0.18), 0.09, 0.10, 0.018, pal,
                 splay=38 * sx, bend=12)
        pivot(coll, bob, "Antenna_AX_" + str(i + 1), (sx * 0.04, -0.40, 0.24))
        cyl(coll, bob, "AntennaRod" + str(i + 1), (sx * 0.05, -0.47, 0.30), 0.004, 0.12,
            pal['rubber'], verts=6)
    cone(coll, bob, "Tail", (0, 0.40, 0.18), 0.05, 0.005, 0.14, pal['accent'], rot=(DEG(90), 0, 0))
    pivot(coll, bob, "Vent_L", (-0.06, 0.14, 0.18))
    pivot(coll, bob, "Vent_R", (0.06, 0.14, 0.18))
    return r


def build_pogruzhchik(coll):
    pal = make_palette("gnd10", (0.72, 0.58, 0.14), (0.18, 0.18, 0.16), (2.2, 1.2, 0.15))
    r = root(coll, "Comp_Gnd_10_Pogruzhchik")
    bob = pivot(coll, r, "BobRoot")
    box(coll, bob, "Chassis", (0, 0, 0.22), (0.30, 0.46, 0.12), pal['hull'], bevel=0.025)
    box(coll, bob, "Cabin", (0, 0.02, 0.34), (0.24, 0.22, 0.16), pal['accent'], bevel=0.015)
    box(coll, bob, "Glass", (0, -0.10, 0.36), (0.20, 0.04, 0.10), pal['glass'], bevel=0.006)
    for i, sx in enumerate((-1, 1)):
        box(coll, bob, "Track" + str(i + 1), (sx * 0.24, 0, 0.11),
            (0.12, 0.52, 0.18), pal['rubber'], bevel=0.03)
        wheel(coll, r, "Wheel_AX_" + ("L" if sx < 0 else "R") + "F",
              (sx * 0.31, -0.16, 0.10), 0.085, 0.04, pal)
        wheel(coll, r, "Wheel_AX_" + ("L" if sx < 0 else "R") + "B",
              (sx * 0.31, 0.16, 0.10), 0.085, 0.04, pal)
        arm = pivot(coll, bob, "Arm_AX_" + ("L" if sx < 0 else "R"),
                    (sx * 0.18, -0.24, 0.24))
        box(coll, arm, "Arm", (0, -0.06, 0.0), (0.035, 0.16, 0.04), pal['accent'], bevel=0.005)
        box(coll, arm, "Fork", (0, -0.14, -0.04), (0.035, 0.10, 0.03), pal['hull'], bevel=0.005)
        box(coll, arm, "Tine" + str(i + 1), (0, -0.22, -0.03), (0.025, 0.10, 0.025), pal['hull'], bevel=0.004)
    eye(coll, bob, "Eye", (0, -0.245, 0.33), 0.04, pal, scale=(1, 0.7, 1))
    sphere(coll, bob, "Beacon", (0, 0.10, 0.45), (0.035, 0.035, 0.03), pal['eye'], segments=12, rings=8)
    pivot(coll, bob, "Vent_L", (-0.08, 0.20, 0.26))
    pivot(coll, bob, "Vent_R", (0.08, 0.20, 0.26))
    return r


BUILDERS = [
    build_gusenitsa, build_rover, build_geksa, build_pes, build_zmey,
    build_tank, build_shar, build_skid, build_mnogonozhka, build_pogruzhchik,
]

