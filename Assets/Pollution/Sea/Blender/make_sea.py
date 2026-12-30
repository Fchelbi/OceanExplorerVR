# Blender (background) script: low-poly models of the sea part (Ocean Explorer VR, Pollution_Demo).
# Units = metres, Z up, pivot on the bottom. Front = -Y (Blender front view).
# Material slot names = the Unity material names (SE_... made by SeaAssets, GD_... of the Guide): Unity remaps them by name.
# Run: Blender -b --factory-startup --python make_sea.py -- <output folder>
#   RowBoat  : small rowing boat (3 m): painted hull with a white stripe, floor boards, 2 benches, 2 oars,
#              and a sorting crate with 3 colored compartments (yellow plastic, green glass, blue metal).
#              Empties for Unity: Front (bow), Seat (where the player stands), Slot_Plastic / Slot_Glass / Slot_Metal
#              (top center of each compartment), Floor (top of the floor boards).
#   TrashNet : a tangled piece of lost fishing net with 2 orange floats (sea trash, about 0.45 m).
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix

OUT = sys.argv[sys.argv.index('--') + 1]
os.makedirs(OUT, exist_ok=True)
random.seed(11)
TRIS = {}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def along(a, b):
    a, b = Vector(a), Vector(b)
    q = Vector((0, 0, 1)).rotation_difference((b - a).normalized())
    return Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()


class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.mi = 0

    def face(self, pts, mi=None):
        f = self.bm.faces.new([self.bm.verts.new(Vector(p)) for p in pts])
        f.material_index = self.mi if mi is None else mi
        return f

    def quad(self, a, b, c, d, mi=None):
        return self.face([a, b, c, d], mi)

    def box(self, lo, hi, mi=None):
        x0, y0, z0 = lo
        x1, y1, z1 = hi
        v = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        for i in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
            self.face([v[k] for k in i], mi)

    def open_box(self, c, size, t, mi):
        """Box without a lid (a bin): outside, inside (inset by t) and the top rim."""
        cx, cy, z0 = c
        sx, sy, sz = size
        o = [(cx - sx / 2, cy - sy / 2), (cx + sx / 2, cy - sy / 2), (cx + sx / 2, cy + sy / 2), (cx - sx / 2, cy + sy / 2)]
        i = [(cx - sx / 2 + t, cy - sy / 2 + t), (cx + sx / 2 - t, cy - sy / 2 + t), (cx + sx / 2 - t, cy + sy / 2 - t), (cx - sx / 2 + t, cy + sy / 2 - t)]
        z1, zi = z0 + sz, z0 + t
        self.face([(x, y, z0) for x, y in reversed(o)], mi)                     # bottom (outside)
        self.face([(x, y, zi) for x, y in i], mi)                               # bottom (inside)
        for k in range(4):
            j = (k + 1) % 4
            (ax, ay), (bx, by) = o[k], o[j]
            self.quad((ax, ay, z0), (bx, by, z0), (bx, by, z1), (ax, ay, z1), mi)       # outer wall
            (ax, ay), (bx, by) = i[k], i[j]
            self.quad((bx, by, zi), (ax, ay, zi), (ax, ay, z1), (bx, by, z1), mi)       # inner wall
            self.quad((o[k][0], o[k][1], z1), (o[j][0], o[j][1], z1), (i[j][0], i[j][1], z1), (i[k][0], i[k][1], z1), mi)  # rim

    def cone(self, m, r1, r2, depth, seg=6, caps=True, mi=None):
        ret = bmesh.ops.create_cone(self.bm, cap_ends=caps, cap_tris=False, segments=seg,
                                    radius1=r1, radius2=r2, depth=depth, matrix=m)
        faces = set()
        for v in ret['verts']:
            faces.update(v.link_faces)
        for f in faces:
            f.material_index = self.mi if mi is None else mi

    def ico(self, m, r, sub=1, mi=None):
        ret = bmesh.ops.create_icosphere(self.bm, subdivisions=sub, radius=r, matrix=m)
        faces = set()
        for v in ret['verts']:
            faces.update(v.link_faces)
        for f in faces:
            f.material_index = self.mi if mi is None else mi

    def obj(self, name, mats):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts[:], dist=1e-5)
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


def empty(name, loc):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.location = loc


def export(name):
    TRIS[name] = sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == 'MESH' for p in o.data.polygons)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + '.fbx'), use_selection=False,
                             object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             add_leaf_bones=False, bake_anim=False)


PAINT, STRIPE, WOOD, YEL, GRN, BLU = range(6)


def row_boat():
    reset()
    b = Builder()
    # Sections from the stern (+Y) to the bow (-Y): (y, half width at the rim, keel z, rim z).
    S = [(1.45, 0.50, 0.08, 0.55), (1.0, 0.60, 0.02, 0.52), (0.3, 0.63, 0.0, 0.50), (-0.4, 0.60, 0.0, 0.52),
         (-1.0, 0.43, 0.05, 0.58), (-1.32, 0.20, 0.14, 0.64), (-1.5, 0.03, 0.30, 0.68)]
    U = [-1, -0.75, -0.45, -0.15, 0.15, 0.45, 0.75, 1]

    def prof(sec, inner):
        y, hw, keel, rim = sec
        if inner:
            hw, keel = hw - 0.035, keel + 0.035
        return [Vector((hw * u, y, keel + (rim - keel) * abs(u) ** 3)) for u in U]

    outer = [prof(s, False) for s in S]
    inner = [prof(s, True) for s in S]
    for k in range(len(S) - 1):
        for i in range(len(U) - 1):
            a, bb, c, d = outer[k][i], outer[k][i + 1], outer[k + 1][i + 1], outer[k + 1][i]
            top = max(a.z, bb.z, c.z, d.z) > S[k][3] - 0.09
            b.quad(a, bb, c, d, STRIPE if top else PAINT)                     # outside (seen from the sea)
            a, bb, c, d = inner[k][i], inner[k][i + 1], inner[k + 1][i + 1], inner[k + 1][i]
            b.quad(d, c, bb, a, WOOD)                                         # inside (seen from the boat)
        for side in (0, -1):                                                  # gunwale (top of the side)
            o1, o2, i1, i2 = outer[k][side], outer[k + 1][side], inner[k][side], inner[k + 1][side]
            if side == 0:
                b.quad(o1, i1, i2, o2, WOOD)
            else:
                b.quad(o2, i2, i1, o1, WOOD)
    # Transom (flat back of the boat).
    b.face(list(reversed(outer[0])) , PAINT)
    b.face(inner[0], WOOD)
    b.quad(outer[0][0], outer[0][-1], inner[0][-1], inner[0][0], WOOD)
    # Floor boards, benches, oars.
    b.box((-0.36, -0.75, 0.17), (0.36, 1.15, 0.22), WOOD)
    b.box((-0.49, 1.0, 0.36), (0.49, 1.28, 0.40), WOOD)                       # stern bench
    b.box((-0.40, -0.98, 0.40), (0.40, -0.78, 0.44), WOOD)                    # bow bench
    for x in (-0.44, 0.44):
        b.cone(along((x, 1.15, 0.43), (x, -0.55, 0.45)), 0.022, 0.022, 1.7, seg=6, mi=WOOD)
        b.box((x - 0.012, 1.15, 0.38), (x + 0.012, 1.55, 0.48), WOOD)        # blade
    # Sorting crate: 3 colored compartments in front of the player.
    slots = (('Plastic', -0.22, YEL), ('Glass', 0.0, GRN), ('Metal', 0.22, BLU))
    for name, x, mi in slots:
        b.open_box((x, -0.37, 0.22), (0.21, 0.40, 0.30), 0.012, mi)
        empty('Slot_' + name, (x, -0.37, 0.52))
    b.obj('Boat', ['SE_BoatPaint', 'SE_BoatStripe', 'SE_Wood', 'SE_CrateYellow', 'SE_CrateGreen', 'SE_CrateBlue'])
    empty('Front', (0, -1.5, 0.5))
    empty('Seat', (0, 0.55, 0.22))
    empty('Floor', (0, 0.2, 0.22))
    export('RowBoat')


def trash_net():
    """Tangled lost net: rope loops on a flat blob (0.45 x 0.35 x 0.12 m) + 2 floats."""
    reset()
    b = Builder()
    for k in range(8):
        a0 = random.uniform(0, 2 * math.pi)
        pts = []
        for i in range(11):
            t = a0 + i * 0.62
            r = random.uniform(0.08, 0.2)
            pts.append(Vector((math.cos(t) * r * 1.2, math.sin(t * 1.3) * r, 0.02 + random.uniform(0, 0.1))))
        for p, q in zip(pts, pts[1:]):
            b.cone(along(p, q), 0.008, 0.008, (q - p).length, seg=3, caps=False, mi=0)
    for p in ((0.2, 0.05, 0.05), (-0.17, -0.1, 0.06)):
        b.ico(Matrix.Translation(p) @ Matrix.Diagonal((1, 1, 0.75, 1)), 0.04, 1, mi=1)
    b.obj('Net', ['GD_Net', 'GD_Float'])
    export('TrashNet')


for make in (row_boat, trash_net):
    make()
print('TRIS', TRIS)
