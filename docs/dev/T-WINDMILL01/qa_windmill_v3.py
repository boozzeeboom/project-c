"""QA for T-WINDMILL01 v3: loose islands, rotor clearance, proportions.

Run inside Blender after build_windmill_v3.py:
    exec(compile(open('/work/windmill_v3/qa_windmill_v3.py').read(), 'qa', 'exec'))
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


def bbox_hit(a, b, tol=0.002):
    for i in range(3):
        if a["max"][i] < b["min"][i] - tol or b["max"][i] < a["min"][i] - tol:
            return False
    return True


def body_bvh(obj):
    verts = [obj.matrix_world @ v.co for v in obj.data.vertices]
    polys = [[v for v in p.vertices] for p in obj.data.polygons]
    return BVHTree.FromPolygons(verts, polys, all_triangles=False)


def moving_bvh(obj, axis, pivot, angle):
    rot = Matrix.Rotation(angle, 4, axis)
    verts = [pivot + rot @ (obj.matrix_world @ v.co - pivot) for v in obj.data.vertices]
    polys = [[v for v in p.vertices] for p in obj.data.polygons]
    return BVHTree.FromPolygons(verts, polys, all_triangles=False), verts, polys


body = bpy.data.objects.get("WindMill_Tower_Body")
rotor = bpy.data.objects.get("WindMill_Rotor")
anemo = bpy.data.objects.get("WindMill_Anemometer")
if body is None:
    raise RuntimeError("WindMill_Tower_Body not found")

islands = mesh_islands(body)
print("ISLANDS", len(islands))

adj = [[] for _ in islands]
for i in range(len(islands)):
    for j in range(i + 1, len(islands)):
        if not bbox_hit(islands[i], islands[j]):
            continue
        if islands[i]["bvh"].overlap(islands[j]["bvh"]):
            adj[i].append(j)
            adj[j].append(i)

seen = [False] * len(islands)
components = []
for start in range(len(islands)):
    if seen[start]:
        continue
    stack = [start]
    seen[start] = True
    comp = []
    while stack:
        k = stack.pop()
        comp.append(k)
        for nb in adj[k]:
            if not seen[nb]:
                seen[nb] = True
                stack.append(nb)
    components.append(comp)

components.sort(key=lambda c: -sum(len(islands[k]["faces"]) for k in c))
print("COMPONENTS", len(components))
for ci, comp in enumerate(components):
    mn = Vector((min(islands[k]["min"][i] for k in comp) for i in range(3)))
    mx = Vector((max(islands[k]["max"][i] for k in comp) for i in range(3)))
    nf = sum(len(islands[k]["faces"]) for k in comp)
    print("  comp %d: islands=%d faces=%d bounds=%s..%s" % (
        ci, len(comp), nf,
        tuple(round(v, 2) for v in mn), tuple(round(v, 2) for v in mx)))
    if ci > 0:
        for k in sorted(comp, key=lambda q: -islands[q]["size"].length)[:25]:
            isl = islands[k]
            print("    loose center=%s size=%s faces=%d" % (
                tuple(round(v, 2) for v in isl["center"]),
                tuple(round(v, 2) for v in isl["size"]), len(isl["faces"])))

# topology health
bm = bmesh.new()
bm.from_mesh(body.data)
nonman = sum(1 for e in bm.edges if not e.is_manifold)
boundary = sum(1 for e in bm.edges if e.is_boundary)
loose = sum(1 for v in bm.verts if not v.link_faces)
bm.free()
tris = 0
for obj in (body, rotor, anemo):
    obj.data.calc_loop_triangles()
    tris += len(obj.data.loop_triangles)
print("TOPOLOGY nonmanifold=%d boundary=%d loose_verts=%d tris=%d" % (
    nonman, boundary, loose, tris))

bvh_body = body_bvh(body)


def clearance(obj, axis_local, allowed):
    pivot = obj.matrix_world.translation
    axis = (obj.matrix_world.to_3x3() @ Vector(axis_local)).normalized()
    world_verts = [obj.matrix_world @ v.co for v in obj.data.vertices]
    tip_r = max((p - pivot).length for p in world_verts)
    bad = []
    hits = []
    for deg in range(0, 360, 5):
        bvh, verts, polys = moving_bvh(obj, axis, pivot, math.radians(deg))
        pairs = bvh.overlap(bvh_body)
        for (ia, ib) in pairs:
            pa = polys[ia]
            center = sum((verts[idx] for idx in pa), Vector()) / len(pa)
            rel = center - pivot
            radial = (rel - axis * rel.dot(axis)).length
            axial = abs(rel.dot(axis))
            if allowed(radial, axial):
                continue
            bad.append((deg, tuple(round(v, 2) for v in center),
                        round(radial, 2), round(axial, 2)))
            break
        if pairs:
            hits.append(deg)
    return tip_r, bad, hits


rotor_tip = 0.0
if rotor is not None:
    # allowed: the shaft/hub passes through the static bearing, nothing else
    rotor_tip, bad, hits = clearance(rotor, (0.0, 1.0, 0.0),
                                     lambda radial, axial: radial < 1.30 and axial < 3.60)
    print("ROTOR pivot=%s tipRadius=%.2f diameter=%.2f" % (
        tuple(round(v, 2) for v in rotor.matrix_world.translation), rotor_tip, rotor_tip * 2.0))
    print("ROTOR angles_with_contact", len(hits), "unexpected", len(bad))
    for item in bad[:20]:
        print("  ROTOR_CLEARANCE", item)

if anemo is not None:
    tip_r, bad, hits = clearance(anemo, (0.0, 0.0, 1.0),
                                 lambda radial, axial: radial < 0.20 and axial < 0.45)
    print("ANEMO pivot=%s tipRadius=%.2f contacts=%d unexpected=%d" % (
        tuple(round(v, 2) for v in anemo.matrix_world.translation), tip_r, len(hits), len(bad)))
    for item in bad[:10]:
        print("  ANEMO_CLEARANCE", item)

bbox_min = Vector((min((body.matrix_world @ Vector(c))[i] for c in body.bound_box) for i in range(3)))
bbox_max = Vector((max((body.matrix_world @ Vector(c))[i] for c in body.bound_box) for i in range(3)))
print("BODY height=%.2f width=%.2f depth=%.2f" % (
    bbox_max.z - bbox_min.z, bbox_max.x - bbox_min.x, bbox_max.y - bbox_min.y))
if rotor is not None:
    print("RATIO rotor_diameter/body_height=%.2f" % ((rotor_tip * 2.0) / (bbox_max.z - bbox_min.z)))

