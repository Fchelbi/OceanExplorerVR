# Blender (background) script: low-poly models of the guided scenario (Ocean Explorer VR, Pollution_Demo).
# Units = metres, Z up, pivot on the floor (the arrow: pivot at its tip). Front = -Y (Blender front view).
# Material slot names = the Unity material names (GD_...): Unity remaps them by name.
# Run: Blender -b --factory-startup --python make_guide.py -- <output folder>
#   MarkerArrow  : chunky arrow pointing DOWN (two crossed slabs = seen from every side), above the next target
#   MarkerRing   : flat ring on the ground, it grows and fades (pulse)
#   TeleportPad  : glowing circle + chevron showing where you will look after the teleport
#   FishingNet   : a lost fishing net (ghost net) with orange floats, draped over the trapped turtle
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix, Euler, noise

OUT = sys.argv[sys.argv.index('--') + 1]
os.makedirs(OUT, exist_ok=True)
random.seed(5)
TRIS = {}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def along(a, b):
    """Matrix for a cone made along Z (centred) that goes from point a to point b."""
    a, b = Vector(a), Vector(b)
    q = Vector((0, 0, 1)).rotation_difference((b - a).normalized())
    return Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()


class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.mi = 0

    def _tag(self, ret):
        faces = set()
        for v in ret['verts']:
            faces.update(v.link_faces)
        for f in faces:
            f.material_index = self.mi
        return ret['verts']

    def cone(self, m, r1, r2, depth, seg=6, caps=True):
        return self._tag(bmesh.ops.create_cone(self.bm, cap_ends=caps, cap_tris=False, segments=seg,
                                               radius1=r1, radius2=r2, depth=depth, matrix=m))

    def ico(self, m, r, sub=1):
        return self._tag(bmesh.ops.create_icosphere(self.bm, subdivisions=sub, radius=r, matrix=m))

    def slab(self, pts2d, thick, m=None):
        """A flat shape drawn in the XZ plane (x, z), extruded `thick` along Y, centred on Y = 0."""
        m = m or Matrix()
        front = [self.bm.verts.new(m @ Vector((x, -thick / 2, z))) for x, z in pts2d]
        back = [self.bm.verts.new(m @ Vector((x, thick / 2, z))) for x, z in pts2d]
        faces = [self.bm.faces.new(front), self.bm.faces.new(list(reversed(back)))]
        n = len(pts2d)
        for i in range(n):
            j = (i + 1) % n
            faces.append(self.bm.faces.new([front[j], front[i], back[i], back[j]]))
        for f in faces:
            f.material_index = self.mi
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)

    def ring(self, r_in, r_out, z, seg=32, double=False):
        """Flat ring on the ground, facing up (+Z)."""
        inner = [self.bm.verts.new((r_in * math.cos(2 * math.pi * i / seg), r_in * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)]
        outer = [self.bm.verts.new((r_out * math.cos(2 * math.pi * i / seg), r_out * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)]
        for i in range(seg):
            j = (i + 1) % seg
            self.bm.faces.new([inner[i], outer[i], outer[j], inner[j]]).material_index = self.mi
            if double:
                self.bm.faces.new([inner[j], outer[j], outer[i], inner[i]]).material_index = self.mi

    def flat(self, pts, z):
        """Flat polygon on the ground (x, y), facing up."""
        f = self.bm.faces.new([self.bm.verts.new((x, y, z)) for x, y in pts])
        f.material_index = self.mi
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()

    def obj(self, name, mats):
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:])
        me = bpy.data.meshes.new(name)
        self.bm.normal_update()
        self.bm.to_mesh(me)
        self.bm.free()
        for p in me.polygons:
            p.use_smooth = False
        for mt in mats:
            me.materials.append(bpy.data.materials.get(mt) or bpy.data.materials.new(mt))
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        return o


def export(name):
    TRIS[name] = sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == 'MESH' for p in o.data.polygons)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + '.fbx'), use_selection=False,
                             object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             add_leaf_bones=False, bake_anim=False)


def marker_arrow():
    reset()
    b = Builder()
    shape = [(0, 0), (0.14, 0.17), (0.055, 0.17), (0.055, 0.42), (-0.055, 0.42), (-0.055, 0.17), (-0.14, 0.17)]
    b.slab(shape, 0.06)
    b.slab(shape, 0.06, Matrix.Rotation(math.pi / 2, 4, 'Z'))   # crossed: an arrow from every side
    b.obj('Arrow', ['GD_Marker'])
    export('MarkerArrow')


def marker_ring():
    reset()
    b = Builder()
    b.ring(0.43, 0.5, 0.0, seg=32)
    b.obj('Ring', ['GD_MarkerRing'])
    export('MarkerRing')


def teleport_pad():
    reset()
    b = Builder()
    b.ring(0.44, 0.5, 0.012, seg=28)
    for k in range(8):                                     # small dots inside the ring
        a = 2 * math.pi * (k + 0.5) / 8
        c = Vector((math.cos(a) * 0.36, math.sin(a) * 0.36))
        b.flat([(c.x + math.cos(a + t) * 0.025, c.y + math.sin(a + t) * 0.025) for t in (0, 2.1, 4.2)], 0.012)
    # Chevron to the front (-Y): you will look this way after the teleport.
    b.flat([(0, -0.3), (0.16, -0.08), (0.1, -0.08), (0, -0.2), (-0.1, -0.08), (-0.16, -0.08)], 0.014)
    b.obj('Pad', ['GD_Teleport'])
    front = bpy.data.objects.new('Front', None)            # marker: Unity turns the chevron to the view direction
    bpy.context.scene.collection.objects.link(front)
    front.location = (0, -0.3, 0.014)
    export('TeleportPad')


def fishing_net():
    """Draped net over a turtle (about 0.5 x 0.7 m): rope grid on a low dome, floats, a loose rope end."""
    reset()
    b = Builder()
    A, B, H, step = 0.5, 0.58, 0.26, 0.085

    def surf(x, y):
        d = (x / A) ** 2 + (y / B) ** 2
        z = H * max(0.0, 1.0 - d) ** 0.6 + 0.012
        z += noise.noise(Vector((x * 6, y * 6, 2.0))) * 0.025 * (1.0 - min(d, 1.0))
        return Vector((x + noise.noise(Vector((x * 5, y * 5, 7.0))) * 0.02, y, max(z, 0.012)))

    def rope(points, r=0.006):
        for p, q in zip(points, points[1:]):
            if (q - p).length > 1e-4:
                b.cone(along(p, q), r, r, (q - p).length, seg=3, caps=False)

    n = 14
    x = -A * 1.15
    while x <= A * 1.15:                                  # ropes along Y
        rope([surf(x, -B * 1.15 + 2.3 * B * i / n) for i in range(n + 1)])
        x += step
    y = -B * 1.15
    while y <= B * 1.15:                                  # ropes along X
        rope([surf(-A * 1.15 + 2.3 * A * i / n, y) for i in range(n + 1)])
        y += step
    rope([surf(-A * 1.15, -B * 1.15), surf(A * 1.15, -B * 1.15), surf(A * 1.15, B * 1.15),
          surf(-A * 1.15, B * 1.15), surf(-A * 1.15, -B * 1.15)], r=0.012)   # thick edge rope
    tail = [surf(A * 1.15, B * 0.6)]                       # loose rope end on the sand
    for k in range(1, 7):
        tail.append(tail[0] + Vector((0.09 * k, 0.05 * math.sin(k * 1.3), 0)))
        tail[-1].z = 0.012
    rope(tail, r=0.01)
    b.mi = 1
    for x, y in ((-A * 1.15, -B * 0.4), (A * 1.15, -B * 0.5), (-A * 0.3, B * 1.15), (A * 0.5, B * 1.15)):
        p = surf(x, y)
        b.ico(Matrix.Translation(p + Vector((0, 0, 0.03))) @ Matrix.Diagonal((1, 1, 0.75, 1)), 0.045, 1)
    b.obj('Net', ['GD_Net', 'GD_Float'])
    export('FishingNet')


for make in (marker_arrow, marker_ring, teleport_pad, fishing_net):
    make()
print('TRIS', TRIS, 'total', sum(TRIS.values()))
