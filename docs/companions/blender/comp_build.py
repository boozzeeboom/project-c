# T-COMP02 — сборка 20 компаньонов, экспорт FBX и контрольный лист.

import bpy
import json
import math
import os
import sys

from mathutils import Vector

OUT_DIR = globals().get("OUT_DIR", os.path.abspath("."))
HERE = globals().get("HERE", OUT_DIR)
FBX_DIR = os.path.join(OUT_DIR, "fbx")
os.makedirs(FBX_DIR, exist_ok=True)

if HERE not in sys.path:
    sys.path.insert(0, HERE)

import comp_lib
import comp_models_fly
import comp_models_ground

import importlib
importlib.reload(comp_lib)
importlib.reload(comp_models_fly)
importlib.reload(comp_models_ground)


def tri_count(coll):
    total = 0
    for ob in coll.all_objects:
        if ob.type == 'MESH':
            total += sum(len(p.vertices) - 2 for p in ob.data.polygons)
    return total


def world_bounds(coll):
    bpy.context.view_layer.update()
    mn = Vector((1e9, 1e9, 1e9))
    mx = Vector((-1e9, -1e9, -1e9))
    for ob in coll.all_objects:
        if ob.type != 'MESH':
            continue
        for corner in ob.bound_box:
            w = ob.matrix_world @ Vector(corner)
            for i in range(3):
                mn[i] = min(mn[i], w[i])
                mx[i] = max(mx[i], w[i])
    return [round(mx[i] - mn[i], 3) for i in range(3)], [round(mn[i], 3) for i in range(3)]


def export_model(root_obj, coll, path):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in coll.all_objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = root_obj
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={'EMPTY', 'MESH'},
        apply_scale_options='FBX_SCALE_ALL',
        global_scale=1.0,
        bake_space_transform=False,
        use_mesh_modifiers=True,
        mesh_smooth_type='SMOOTH_GROUP',
        add_leaf_bones=False,
        path_mode='AUTO',
        embed_textures=False,
    )


def add_label(text, loc, labels_coll):
    curve = bpy.data.curves.new(type='FONT', name="LBL_" + text)
    curve.body = text
    ob = bpy.data.objects.new("LBL_" + text, curve)
    ob.location = loc
    ob.rotation_euler = (math.radians(90), 0, 0)
    ob.scale = (0.12, 0.12, 0.12)
    labels_coll.objects.link(ob)
    return ob


def main():
    comp_lib.clean_scene()
    scene = bpy.context.scene

    builders = []
    for fn in comp_models_fly.BUILDERS:
        builders.append(fn)
    for fn in comp_models_ground.BUILDERS:
        builders.append(fn)

    built = []
    summary = []
    for fn in builders:
        coll = bpy.data.collections.new("COL_" + fn.__name__.replace("build_", ""))
        scene.collection.children.link(coll)
        layer = bpy.context.view_layer.layer_collection.children[coll.name]
        bpy.context.view_layer.active_layer_collection = layer
        r = fn(coll)
        size, origin = world_bounds(coll)
        tris = tri_count(coll)
        fbx_path = os.path.join(FBX_DIR, r.name + ".fbx")
        export_model(r, coll, fbx_path)
        built.append((coll, r))
        summary.append({
            "name": r.name,
            "fbx": fbx_path,
            "tris": tris,
            "size": size,
            "min": origin,
            "objects": len(coll.all_objects),
        })
        print("BUILT", r.name, "tris=", tris, "size=", size, flush=True)

    labels = bpy.data.collections.new("LABELS")
    scene.collection.children.link(labels)
    for idx, (coll, r) in enumerate(built):
        col = idx % 5
        row = idx // 5
        x = col * 1.7 - 3.4
        y = row * 1.8 - 2.7
        r.location = (x, y, 0.0)
        add_label(r.name.replace("Comp_", ""), (x - 0.55, y - 0.95, 0.02), labels)

    blend_path = os.path.join(OUT_DIR, "companions_roster.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print("SUMMARY_JSON " + json.dumps(summary), flush=True)
    print("BLEND " + blend_path, flush=True)


try:
    main()
except Exception:
    import traceback
    traceback.print_exc()
    raise

