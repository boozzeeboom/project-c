"""QA for the wind turbine mill: floating islands, clearances, rotor ratio.

Run inside Blender after build_windmill.py:
    exec(compile(open('/work/.../qa_windmill.py').read(), 'qa', 'exec'))
"""

import bpy
import bmesh
import math
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree


def mesh_islands(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    parent = list(range(len(bm.verts)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    def union(a, b):
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[rb] = ra

    for edge in bm.edges:
        union(edge.verts[0].index, edge.verts[1].index)

    groups = {}
    for vert in bm.verts:
        groups.setdefault(find(vert.index), []).append(vert)

    islands = []
    for verts in groups.values():
        idx = {v.index for v in verts}
        faces = [f for f in bm.faces if all(v.index in idx for v in f.verts)]
        if not faces:
            continue
        world = [obj.matrix_world @ v.co for v in verts]
        mn = Vector((min(p.x for p in world), min(p.y for p in world), min(p.z for p in world)))
        mx = Vector((max(p.x for p in world), max(p.y for p in world), max(p.z for p in world)))
        remap = {v.index: i for i, v in enumerate(verts)}
        polys = [[remap[v.index] for v in f.verts] for f in faces]
        bvh = BVHTree.FromPolygons(world, polys, all_triangles=False)
        islands.append({"verts": verts, "faces": faces, "min": mn, "max": mx,
                        "bvh": bvh, "center": (mn + mx) * 0.5, "size": mx - mn})
    bm.free()
    return islands


def body_bvh(obj):
    verts = [obj.matrix_world @ v.co for v in obj.data.vertices]
    polys = [[v for v in p.vertices] for p in obj.data.polygons]
    return BVHTree.FromPolygons(verts, polys, all_triangles=False)


def rotated_bvh(obj, axis, pivot, angle):
    rot = Matrix.Rotation(angle, 4, axis)
    verts = [pivot + rot @ (obj.matrix_world @ v.co - pivot) for v in obj.data.vertices]
    polys = [[v for v in p.vertices] for p in obj.data.polygons]
    return BVHTree.FromPolygons(verts, polys, all_triangles=False)


body = bpy.data.objects.get("WindMill_Tower_Body")
rotor = bpy.data.objects.get("WindMill_Rotor")
anemo = bpy.data.objects.get("WindMill_Anemometer")
if body is None:
    raise RuntimeError("WindMill_Tower_Body not found")

islands = mesh_islands(body)
print("ISLANDS", len(islands))
floating = []
for i, isl in enumerate(islands):
    attached = False
    for j, other in enumerate(islands):
        if i == j:
            continue
        if isl["bvh"].overlap(other["bvh"]):
            attached = True
            break
    if not attached:
        floating.append(isl)

print("FLOATING", len(floating))
for isl in sorted(floating, key=lambda s: -s["size"].length)[:40]:
    print("  float center=%s size=%s faces=%d" % (
        tuple(round(v, 2) for v in isl["center"]),
        tuple(round(v, 2) for v in isl["size"]),
        len(isl["faces"])))

bvh_body = body_bvh(body)
if rotor is not None:
    pivot = rotor.matrix_world.translation
    axis = (rotor.matrix_world.to_3x3() @ Vector((0.0, 1.0, 0.0))).normalized()
    overlaps = []
    for deg in range(0, 360, 15):
        bvh = rotated_bvh(rotor, axis, pivot, math.radians(deg))
        hit = bvh.overlap(bvh_body)
        if hit:
            overlaps.append((deg, len(hit)))
    max_radius = max((rotor.matrix_world @ v.co - pivot).length for v in rotor.data.vertices)
    print("ROTOR pivot=%s axis=%s tipRadius=%.2f diameter=%.2f" % (
        tuple(round(v, 2) for v in pivot), tuple(round(v, 2) for v in axis),
        max_radius, max_radius * 2.0))
    print("ROTOR_BODY_OVERLAPS", overlaps[:20])

if anemo is not None:
    pivot = anemo.matrix_world.translation
    axis = (anemo.matrix_world.to_3x3() @ Vector((0.0, 0.0, 1.0))).normalized()
    overlaps = []
    for deg in range(0, 360, 30):
        bvh = rotated_bvh(anemo, axis, pivot, math.radians(deg))
        hit = bvh.overlap(bvh_body)
        if hit:
            overlaps.append((deg, len(hit)))
    print("ANEMO pivot=%s axis=%s overlaps=%s" % (
        tuple(round(v, 2) for v in pivot), tuple(round(v, 2) for v in axis), overlaps[:20]))

bbox_min = Vector((min((body.matrix_world @ Vector(c))[i] for c in body.bound_box) for i in range(3)))
bbox_max = Vector((max((body.matrix_world @ Vector(c))[i] for c in body.bound_box) for i in range(3)))
print("BODY height=%.2f width=%.2f depth=%.2f" % (
    bbox_max.z - bbox_min.z, bbox_max.x - bbox_min.x, bbox_max.y - bbox_min.y))
