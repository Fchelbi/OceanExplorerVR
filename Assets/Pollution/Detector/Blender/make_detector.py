# Blender (background) script: low-poly metal detector. Units = metres, Z up.
# In-hand pose: the grip is at the origin, the stick goes forward (-Y) and down at 37 degrees,
# the round head is flat (parallel to the ground when the detector is held).
# Run: Blender -b --factory-startup --python make_detector.py -- <output folder>
import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix, Euler

OUT = sys.argv[sys.argv.index('--') + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)

def M(loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    return Matrix.LocRotScale(Vector(loc), Euler(rot).to_quaternion(), Vector(scale))

def along(a, b):
    """Matrix for a cone made along Z (centred) going from point a to point b."""
    a, b = Vector(a), Vector(b)
    q = Vector((0, 0, 1)).rotation_difference((b - a).normalized())
    return Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()

def part(name, mat, build, parent=None):
    bm = bmesh.new(); build(bm); me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = False
    me.materials.append(bpy.data.materials.get(mat) or bpy.data.materials.new(mat))
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    if parent: o.parent = parent
    return o

d = Vector((0, -math.cos(math.radians(37)), -math.sin(math.radians(37))))   # stick direction
L = 0.95
end = d * L
cyl = lambda bm, a, b, r, seg=6: bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg,
                                                      radius1=r, radius2=r, depth=(Vector(b) - Vector(a)).length, matrix=along(a, b))

grip = part('Grip', 'DT_Grip', lambda bm: cyl(bm, -d * 0.07, d * 0.07, 0.019, 8))
part('Armrest', 'DT_Grip', lambda bm: bmesh.ops.create_cube(bm, size=1.0,
     matrix=along(-d * 0.16, -d * 0.24) @ M(scale=(0.07, 0.03, 0.08))), grip)
part('Stick', 'DT_Metal', lambda bm: cyl(bm, -d * 0.24, end, 0.011, 6), grip)
part('ControlBox', 'DT_Body', lambda bm: bmesh.ops.create_cube(bm, size=1.0,
     matrix=Matrix.Translation(d * 0.3 + Vector((0, 0, 0.035))) @ along(-d, d) @ M(scale=(0.06, 0.04, 0.1))), grip)
part('Screen', 'DT_Grip', lambda bm: bmesh.ops.create_cube(bm, size=1.0,
     matrix=Matrix.Translation(d * 0.3 + Vector((0, 0, 0.056))) @ along(-d, d) @ M(scale=(0.045, 0.004, 0.06))), grip)
head_c = end + Vector((0, -0.04, -0.03))
part('Neck', 'DT_Metal', lambda bm: cyl(bm, end, head_c + Vector((0, 0, 0.012)), 0.014, 5), grip)
head = part('Head', 'DT_Body', lambda bm: bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=12,
            radius1=0.12, radius2=0.11, depth=0.025, matrix=Matrix.Translation(head_c)), grip)
part('HeadRing', 'DT_Grip', lambda bm: bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=12,
     radius1=0.085, radius2=0.085, depth=0.028, matrix=Matrix.Translation(head_c)), grip)
part('Light', 'DT_Light', lambda bm: bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.02,
     matrix=Matrix.Translation(head_c + Vector((0, -0.05, 0.022)))), grip)

tris = sum(len(p.vertices) - 2 for o in bpy.data.objects for p in o.data.polygons)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, 'MetalDetector.fbx'), object_types={'MESH'},
                         apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)
print('TRIS', tris)
