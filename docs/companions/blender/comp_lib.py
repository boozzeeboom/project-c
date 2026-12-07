# T-COMP02 — общие хелперы Blender-генератора компаньонов.
# Конвенции:
#   * 1 unit = 1 m; origin в центре корпуса (летающие) или на земле (наземные);
#   * "перед" модели — Blender -Y (после FBX-конвертации Unity +Z);
#   * пивоты — empties: BobRoot, Rotor_AZ_*, Orbit_AZ_*, Wheel_AX_*, Leg_AX_*,
#     Wing_AY_*, Arm_AX_*, Tendril_AX_*, Antenna_AX_*, Jaw_AX, Tail_AY,
#     Turret_AZ, Core_AX, Eye, Thruster_*/Vent_* (якоря VFX);
#   * материалы: M_Hull_*, M_Accent_*, M_Rubber_*, M_Glass_*, M_Eye_*.

import bpy
import math

TAU = math.pi * 2.0
DEG = math.radians


def clean_scene():
    # Без read_factory_settings (перезагружает аддоны и рвёт MCP) и без прямого
    # удаления объектов: сначала сбрасываем активную коллекцию, потом delete.
    vl = bpy.context.view_layer
    vl.active_layer_collection = vl.layer_collection
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=True)
    for coll in list(bpy.data.collections):
        bpy.data.collections.remove(coll)
    bpy.data.orphans_purge(do_recursive=True)
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.scene.unit_settings.scale_length = 1.0


def material(name, color, metallic, roughness, emission=None, strength=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    if 'Base Color' in bsdf.inputs:
        bsdf.inputs['Base Color'].default_value = (*color, 1.0)
    if 'Metallic' in bsdf.inputs:
        bsdf.inputs['Metallic'].default_value = metallic
    if 'Roughness' in bsdf.inputs:
        bsdf.inputs['Roughness'].default_value = roughness
    if emission is not None:
        if 'Emission Color' in bsdf.inputs:
            bsdf.inputs['Emission Color'].default_value = (*emission, 1.0)
        if 'Emission Strength' in bsdf.inputs:
            bsdf.inputs['Emission Strength'].default_value = strength
    m.diffuse_color = (*color, 1.0)
    return m


def make_palette(key, hull, accent, glow):
    return {
        'hull': material("M_Hull_" + key, hull, 0.62, 0.34),
        'accent': material("M_Accent_" + key, accent, 0.45, 0.40),
        'rubber': material("M_Rubber_" + key, (0.035, 0.038, 0.042), 0.05, 0.82),
        'glass': material("M_Glass_" + key, (0.06, 0.11, 0.15), 0.20, 0.10),
        'eye': material("M_Eye_" + key, (0.05, 0.06, 0.07), 0.0, 0.25,
                        emission=glow, strength=6.0),
    }


def _link(ob, coll):
    for c in list(ob.users_collection):
        c.objects.unlink(ob)
    coll.objects.link(ob)


def _finish(ob, name, coll, parent, loc, mat, bevel, smoothing):
    ob.name = name
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    if bevel > 0.0:
        mod = ob.modifiers.new("bev", 'BEVEL')
        mod.width = bevel
        mod.segments = 2
        mod.limit_method = 'ANGLE'
        mod.angle_limit = DEG(40)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    if smoothing == 'smooth':
        bpy.ops.object.shade_smooth()
    elif smoothing == 'auto':
        bpy.ops.object.shade_auto_smooth(angle=DEG(40))
        for mod in list(ob.modifiers):
            bpy.ops.object.modifier_apply(modifier=mod.name)
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    _link(ob, coll)
    ob.parent = parent
    ob.location = loc
    return ob


def _apply_rs(ob):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)


def sphere(coll, parent, name, loc, scale, mat, rot=(0, 0, 0), segments=24,
           rings=12, smoothing='smooth'):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings,
                                         radius=1.0, location=(0, 0, 0))
    ob = bpy.context.object
    ob.scale = scale
    ob.rotation_euler = rot
    _apply_rs(ob)
    return _finish(ob, name, coll, parent, loc, mat, 0.0, smoothing)


def box(coll, parent, name, loc, size, mat, rot=(0, 0, 0), bevel=0.012,
        smoothing='auto'):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0, 0, 0))
    ob = bpy.context.object
    ob.scale = size
    ob.rotation_euler = rot
    _apply_rs(ob)
    return _finish(ob, name, coll, parent, loc, mat, bevel, smoothing)


def cyl(coll, parent, name, loc, radius, depth, mat, rot=(0, 0, 0), verts=20,
        bevel=0.0, smoothing='auto'):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=1.0, depth=1.0,
                                        end_fill_type='NGON', location=(0, 0, 0))
    ob = bpy.context.object
    ob.scale = (radius, radius, depth)
    ob.rotation_euler = rot
    _apply_rs(ob)
    return _finish(ob, name, coll, parent, loc, mat, bevel, smoothing)


def cone(coll, parent, name, loc, r1, r2, depth, mat, rot=(0, 0, 0), verts=16,
         smoothing='auto'):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2,
                                    depth=depth, location=(0, 0, 0))
    ob = bpy.context.object
    ob.rotation_euler = rot
    _apply_rs(ob)
    return _finish(ob, name, coll, parent, loc, mat, 0.0, smoothing)


def torus(coll, parent, name, loc, major, minor, mat, rot=(0, 0, 0),
          maj_seg=24, min_seg=8):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor,
                                     major_segments=maj_seg, minor_segments=min_seg,
                                     location=(0, 0, 0))
    ob = bpy.context.object
    ob.rotation_euler = rot
    _apply_rs(ob)
    return _finish(ob, name, coll, parent, loc, mat, 0.0, 'smooth')


def root(coll, name):
    ob = bpy.data.objects.new(name, None)
    ob.empty_display_type = 'PLAIN_AXES'
    ob.empty_display_size = 0.25
    coll.objects.link(ob)
    return ob


def pivot(coll, parent, name, loc=(0, 0, 0), rot=(0, 0, 0)):
    ob = bpy.data.objects.new(name, None)
    ob.empty_display_type = 'PLAIN_AXES'
    ob.empty_display_size = 0.06
    ob.location = loc
    ob.rotation_euler = rot
    coll.objects.link(ob)
    ob.parent = parent
    return ob


def rotor(coll, parent, name, loc, radius, pal, blades=2):
    p = pivot(coll, parent, name, loc)
    cyl(coll, p, name + "_Disc", (0, 0, 0), radius, 0.012, pal['rubber'],
        verts=24, smoothing='auto')
    for i in range(blades):
        box(coll, p, name + "_Blade" + str(i + 1), (0, 0, 0.006),
            (radius * 1.55, 0.032, 0.008), pal['accent'],
            rot=(0, 0, i * math.pi / blades), bevel=0.003)
    cyl(coll, p, name + "_Hub", (0, 0, 0.012), radius * 0.22, 0.03,
        pal['hull'], verts=12)
    return p


def wheel(coll, parent, name, loc, radius, width, pal):
    p = pivot(coll, parent, name, loc)
    cyl(coll, p, name + "_Tire", (0, 0, 0), radius, width, pal['rubber'],
        rot=(0, math.pi / 2, 0), verts=20, smoothing='smooth')
    cyl(coll, p, name + "_Hub", (0, 0, 0), radius * 0.42, width * 1.18,
        pal['accent'], rot=(0, math.pi / 2, 0), verts=12, smoothing='smooth')
    return p


def limb(coll, parent, name, hip, upper, lower, width, pal, splay=0.0, bend=0.0):
    p = pivot(coll, parent, name, hip)
    box(coll, p, name + "_Upper", (0, 0, -upper * 0.5), (width, width * 0.8, upper),
        pal['hull'], rot=(DEG(bend), 0, DEG(splay)), bevel=0.008)
    box(coll, p, name + "_Lower", (0, 0, -upper - lower * 0.5),
        (width * 0.78, width * 0.66, lower), pal['accent'],
        rot=(DEG(-bend * 0.4), 0, DEG(splay * 0.5)), bevel=0.006)
    sphere(coll, p, name + "_Foot", (0, 0, -upper - lower),
           (width * 0.85, width * 1.0, width * 0.42), pal['rubber'],
           segments=12, rings=8)
    return p


def wing(coll, parent, name, loc, size, pal, rot=(0, 0, 0)):
    p = pivot(coll, parent, name, loc, rot)
    box(coll, p, name + "_Panel", (size[0] * 0.5, 0, 0), size, pal['glass'],
        bevel=0.004, smoothing='auto')
    box(coll, p, name + "_Spar", (size[0] * 0.5, 0, 0),
        (size[0], size[1] * 0.18, size[2] * 1.25), pal['accent'],
        bevel=0.003)
    return p


def eye(coll, parent, name, loc, radius, pal, scale=(1, 0.55, 1)):
    return sphere(coll, parent, name, loc,
                  (radius * scale[0], radius * scale[1], radius * scale[2]),
                  pal['eye'], segments=20, rings=12)

