# Blender (background) script: low-poly Reef Kit for Ocean Explorer VR. Units = metres, Z up, pivot on the floor.
# Run: Blender -b --factory-startup --python make_reefkit.py -- <output folder>
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix, Euler, noise

OUT = sys.argv[sys.argv.index('--') + 1]
os.makedirs(OUT, exist_ok=True)
random.seed(11)
TRIS = {}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def M(loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    return Matrix.LocRotScale(Vector(loc), Euler(rot).to_quaternion(), Vector(scale))


def aim(base, direction, length):
    """Matrix for a cone (made along Z, centred) that starts at base and points to direction."""
    q = Vector((0, 0, 1)).rotation_difference(Vector(direction).normalized())
    return Matrix.Translation(Vector(base)) @ q.to_matrix().to_4x4() @ Matrix.Translation((0, 0, length / 2))


class Builder:
    def __init__(self):
        self.bm = bmesh.new()
        self.mi = 0  # material slot of the next shapes

    def _tag(self, ret):
        faces = set()
        for v in ret['verts']:
            faces.update(v.link_faces)
        for f in faces:
            f.material_index = self.mi
        return ret['verts']

    def cone(self, m, r1, r2, depth, seg=5, caps=True):
        return self._tag(bmesh.ops.create_cone(self.bm, cap_ends=caps, cap_tris=False, segments=seg,
                                               radius1=r1, radius2=r2, depth=depth, matrix=m))

    def ico(self, m, r, sub=1):
        return self._tag(bmesh.ops.create_icosphere(self.bm, subdivisions=sub, radius=r, matrix=m))

    def uv(self, m, r, u=6, v=4):
        return self._tag(bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r, matrix=m))

    def cube(self, m):
        return self._tag(bmesh.ops.create_cube(self.bm, size=1.0, matrix=m))

    def poly(self, pts, double=True):
        """A flat face; double = also the back face (thin leaves, fins, petals are seen from both sides)."""
        pts = [Vector(p) for p in pts]
        f = self.bm.faces.new([self.bm.verts.new(p) for p in pts])
        f.material_index = self.mi
        if double:
            f2 = self.bm.faces.new([self.bm.verts.new(p) for p in reversed(pts)])
            f2.material_index = self.mi

    def obj(self, name, mats, parent=None, loc=(0, 0, 0)):
        me = bpy.data.meshes.new(name)
        self.bm.normal_update()
        self.bm.to_mesh(me)
        self.bm.free()
        for p in me.polygons:
            p.use_smooth = False  # flat shading = low-poly look
        for m in mats:
            me.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        if parent:
            o.parent = parent
        o.location = loc
        return o


def jitter(verts, amp, freq=6.0, seed=0.0):
    off = Vector((seed * 1.7, seed * 3.1, seed * 5.3))
    for v in verts:
        v.co += noise.noise_vector(v.co * freq + off) * amp


def export(name):
    TRIS[name] = sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == 'MESH' for p in o.data.polygons)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + '.fbx'), use_selection=False,
                             object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             add_leaf_bones=False, bake_anim=False)


# ------------------------------------------------------------------ corals
def coral_branch():
    reset(); b = Builder()

    def branch(base, d, L, r, depth):
        b.cone(aim(base, d, L), r, r * 0.72, L, seg=5, caps=False)
        tip = Vector(base) + Vector(d).normalized() * L
        if depth == 0:
            b.ico(Matrix.Translation(tip), r * 0.85, 1)  # round tip
            return
        n = 3
        for k in range(n):
            a = 2 * math.pi * k / n + random.uniform(-0.5, 0.5)
            nd = (Vector(d).normalized() + Vector((math.cos(a), math.sin(a), 0)) * random.uniform(0.5, 0.8)).normalized()
            branch(tip, nd, L * random.uniform(0.7, 0.85), r * 0.72, depth - 1)

    branch((0, 0, -0.02), (0, 0, 1), 0.2, 0.06, 2)
    b.obj('Coral_Branch', ['Main']); export('Coral_Branch')


def coral_brain():
    reset(); b = Builder()
    vs = b.ico(M(scale=(1, 1, 0.62)), 0.28, 3)
    for v in vs:  # winding grooves
        v.co += v.co.normalized() * (math.sin(v.co.x * 40 + math.sin(v.co.y * 25) * 2) * 0.012)
    bmesh.ops.delete(b.bm, geom=[v for v in b.bm.verts if v.co.z < -0.04], context='VERTS')
    for v in b.bm.verts:
        v.co.z += 0.04
    b.obj('Coral_Brain', ['Main']); export('Coral_Brain')


def coral_fan():
    reset(); b = Builder()
    b.cone(aim((0, 0, -0.02), (0, 0, 1), 0.14), 0.02, 0.015, 0.14, seg=4, caps=False)
    rings, n = [0.12, 0.26, 0.4], 8
    angs = [math.radians(-75 + 150 * i / (n - 1)) for i in range(n)]
    c = (0, 0, 0.12)
    pts = [[(r * math.sin(a) + random.uniform(-0.015, 0.015),
             random.uniform(-0.02, 0.02) + r * 0.15 * math.cos(3 * a),
             0.12 + r * math.cos(a)) for a in angs] for r in rings]
    for i in range(n - 1):
        b.poly([c, pts[0][i], pts[0][i + 1]])
        for k in range(len(rings) - 1):
            b.poly([pts[k][i], pts[k + 1][i], pts[k + 1][i + 1], pts[k][i + 1]])
    b.obj('Coral_Fan', ['Main']); export('Coral_Fan')


def coral_tube():
    reset(); b = Builder()
    for i in range(5):
        a = 2 * math.pi * i / 5 + random.uniform(-0.3, 0.3)
        d = random.uniform(0.04, 0.09) if i else 0.0
        h, r = random.uniform(0.2, 0.42), random.uniform(0.03, 0.045)
        tilt = (random.uniform(-0.15, 0.15), random.uniform(-0.15, 0.15), 0)
        b.cone(M((d * math.cos(a), d * math.sin(a), h / 2 - 0.02), tilt), r, r * 1.15, h, seg=6)
    b.obj('Coral_Tube', ['Main']); export('Coral_Tube')


def coral_table():
    reset(); b = Builder()
    b.cone(M((0, 0, 0.12)), 0.05, 0.035, 0.26, seg=5, caps=False)
    jitter(b.cone(M((0, 0, 0.27)), 0.28, 0.46, 0.05, seg=9), 0.03, 4)
    b.obj('Coral_Table', ['Main']); export('Coral_Table')


def anemone():
    reset(); b = Builder()
    b.cone(M((0, 0, 0.05)), 0.09, 0.075, 0.1, seg=7)
    for i in range(12):
        a = 2 * math.pi * i / 12
        rr = 0.06 if i % 2 else 0.035
        L = random.uniform(0.08, 0.13)
        b.cone(aim((rr * math.cos(a), rr * math.sin(a), 0.1), (math.cos(a) * 0.6, math.sin(a) * 0.6, 1), L),
               0.014, 0.004, L, seg=3, caps=False)
    b.obj('Anemone', ['Main']); export('Anemone')


def sea_urchin():
    reset(); b = Builder()
    vs = b.ico(M((0, 0, 0.05), scale=(1, 1, 0.8)), 0.075, 2)
    centre = Vector((0, 0, 0.05))
    for p in [v.co.copy() for v in vs]:
        if p.z < 0.02 or random.random() < 0.35:
            continue
        b.cone(aim(p, (p - centre).normalized(), 0.08), 0.007, 0.0005, 0.08, seg=3, caps=False)
    b.obj('SeaUrchin', ['Main']); export('SeaUrchin')


# ------------------------------------------------------------------ small sea / beach things
def starfish():
    reset(); b = Builder()
    top, bot = b.bm.verts.new((0, 0, 0.03)), b.bm.verts.new((0, 0, 0))
    ring = []
    for i in range(10):
        a = 2 * math.pi * i / 10
        r, z = (0.1, 0.006) if i % 2 == 0 else (0.038, 0.012)
        ring.append(b.bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
    for i in range(10):
        b.bm.faces.new((top, ring[i], ring[(i + 1) % 10]))
        b.bm.faces.new((bot, ring[(i + 1) % 10], ring[i]))
    bmesh.ops.recalc_face_normals(b.bm, faces=b.bm.faces[:])
    b.obj('Starfish', ['Main']); export('Starfish')


def shell_scallop():
    reset(); b = Builder(); bm = b.bm
    ht, hb = bm.verts.new((0, -0.025, 0.012)), bm.verts.new((0, -0.025, 0))
    tv, bv, n = [], [], 9
    for i in range(n):
        a = math.radians(-65 + 130 * i / (n - 1))
        x, y = 0.06 * math.sin(a), -0.025 + 0.06 * math.cos(a)
        tv.append(bm.verts.new((x, y, 0.014 if i % 2 else 0.007)))  # ridges
        bv.append(bm.verts.new((x, y, 0)))
    for i in range(n - 1):
        bm.faces.new((ht, tv[i], tv[i + 1]))
        bm.faces.new((hb, bv[i + 1], bv[i]))
        bm.faces.new((tv[i], bv[i], bv[i + 1], tv[i + 1]))
    bm.faces.new((ht, hb, bv[0], tv[0]))
    bm.faces.new((ht, tv[-1], bv[-1], hb))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    b.obj('Shell_Scallop', ['Main']); export('Shell_Scallop')


def shell_conch():
    reset(); b = Builder()
    vs = b.cone(M((0, 0, 0.03), (0, math.pi / 2, 0)), 0.035, 0.002, 0.12, seg=6)
    for v in vs:  # spiral twist
        ang, y, z = v.co.x * 25, v.co.y, v.co.z - 0.03
        v.co.y, v.co.z = y * math.cos(ang) - z * math.sin(ang), 0.03 + y * math.sin(ang) + z * math.cos(ang)
    b.ico(M((-0.05, 0, 0.025), scale=(0.6, 1, 0.5)), 0.04, 1)  # lip
    b.obj('Shell_Conch', ['Main']); export('Shell_Conch')


def seaweed_blade():
    """4 segments, each a child of the previous one (pivot at its base) -> Unity bends them one by one."""
    reset()
    widths, L, parent = [0.045, 0.04, 0.032, 0.022, 0.003], 0.2, None
    for i in range(4):
        b = Builder()
        b.cone(M((0, 0, L / 2), scale=(1, 0.3, 1)), widths[i], widths[i + 1], L, seg=4, caps=False)
        parent = b.obj(f'Seg{i}', ['Main'], parent=parent, loc=(0, 0, L) if parent else (0, 0, 0))
    export('Seaweed_Blade')


def rock_moss():
    reset(); b = Builder()
    jitter(b.ico(M((0, 0, 0.06), scale=(1.2, 1, 0.6)), 0.25, 2), 0.05, 5)
    b.bm.normal_update()
    top = [f for f in b.bm.faces if f.normal.z > 0.6]
    ret = bmesh.ops.duplicate(b.bm, geom=top)
    for g in ret['geom']:
        if isinstance(g, bmesh.types.BMFace):
            g.material_index = 1  # moss
        elif isinstance(g, bmesh.types.BMVert):
            g.co.z += 0.012
    b.obj('Rock_Moss', ['RK_Rock', 'RK_Moss']); export('Rock_Moss')


# ------------------------------------------------------------------ animals
def fish():
    reset(); b = Builder()
    b.uv(M(scale=(0.022, 0.06, 0.032)), 1.0, 6, 4)
    body = b.obj('Fish', ['Main'])
    t = Builder(); t.poly([(0, 0, 0), (0, 0.045, 0.03), (0, 0.045, -0.03)])
    t.obj('Tail', ['Main'], parent=body, loc=(0, 0.055, 0))  # tail behind (+Y), head at -Y
    export('Fish')


def turtle():
    reset(); b = Builder()
    b.uv(M((0, 0, 0.09), scale=(0.24, 0.3, 0.1)), 1.0, 8, 5)
    body = b.obj('Turtle', ['RK_TurtleShell'])
    h = Builder(); h.uv(M((0, -0.05, 0), scale=(0.055, 0.075, 0.05)), 1.0, 6, 4)
    h.obj('Head', ['RK_TurtleSkin'], parent=body, loc=(0, -0.3, 0.09))
    for name, x, y, front in [('FlipperFL', -1, -0.14, True), ('FlipperFR', 1, -0.14, True),
                              ('FlipperBL', -1, 0.2, False), ('FlipperBR', 1, 0.2, False)]:
        L, W = (0.2, 0.08) if front else (0.11, 0.06)
        f = Builder(); f.cube(M((x * L / 2, 0.02 if front else 0, 0), (0, 0, x * 0.3), (L, W, 0.018)))
        f.obj(name, ['RK_TurtleSkin'], parent=body, loc=(x * 0.2, y, 0.07))
    export('Turtle')


def crab():
    reset(); b = Builder()
    b.ico(M((0, 0, 0.045), scale=(1, 0.75, 0.45)), 0.075, 1)
    b.mi = 1
    for s in (-1, 1):
        b.cone(M((s * 0.02, -0.045, 0.075)), 0.007, 0.007, 0.03, seg=3)  # eyes
    body = b.obj('Crab', ['Main', 'RK_Black'])
    for s, side in ((-1, 'L'), (1, 'R')):
        for k in range(3):
            g = Builder(); g.cube(M((s * 0.05, 0, -0.02), (0, s * 0.6, 0), (0.1, 0.012, 0.012)))
            g.obj(f'Leg{side}{k + 1}', ['Main'], parent=body, loc=(s * 0.06, -0.02 + 0.03 * k, 0.045))
        c = Builder(); c.ico(M((0, -0.03, 0), scale=(0.8, 1.2, 0.6)), 0.03, 1)
        c.obj('Claw' + side, ['Main'], parent=body, loc=(s * 0.05, -0.06, 0.05))
    export('Crab')


# ------------------------------------------------------------------ beach plants
def beach_plant():
    reset(); b = Builder()
    for i in range(7):
        a = 2 * math.pi * i / 7 + random.uniform(-0.3, 0.3)
        lean, h, w = random.uniform(0.2, 0.5), random.uniform(0.25, 0.42), 0.025
        out = Vector((math.cos(a), math.sin(a), 0))
        d = (out * lean + Vector((0, 0, 1))).normalized()
        side = Vector((-math.sin(a), math.cos(a), 0)) * w
        mid, tip = d * h * 0.55 + out * 0.03, d * h + out * 0.08
        b.poly([-side, side, mid + side * 0.7, mid - side * 0.7])
        b.poly([mid - side * 0.7, mid + side * 0.7, tip])
    b.obj('BeachPlant', ['Main']); export('BeachPlant')


def flower():
    reset(); b = Builder()
    b.cone(M((0, 0, 0.11)), 0.006, 0.004, 0.22, seg=4, caps=False)
    b.poly([(0, 0, 0.05), (0.06, 0.01, 0.09), (0.02, 0, 0.1)])
    b.poly([(0, 0, 0.07), (-0.055, -0.01, 0.11), (-0.015, 0, 0.12)])
    b.mi = 1
    top = Vector((0, 0, 0.22))
    for i in range(5):
        a = 2 * math.pi * i / 5
        c, s = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        b.poly([top, top + c * 0.03 + s * 0.025 + Vector((0, 0, 0.01)), top + c * 0.06 + Vector((0, 0, 0.02)),
                top + c * 0.03 - s * 0.025 + Vector((0, 0, 0.01))])
    b.mi = 2
    b.ico(M((0, 0, 0.225)), 0.014, 1)
    b.obj('Flower', ['RK_LeafGreen', 'Petal', 'RK_FlowerCenter']); export('Flower')


for make in (coral_branch, coral_brain, coral_fan, coral_tube, coral_table, anemone, sea_urchin, starfish,
             shell_scallop, shell_conch, seaweed_blade, rock_moss, fish, turtle, crab, beach_plant, flower):
    make()
print('TRIS', TRIS, 'total', sum(TRIS.values()))
