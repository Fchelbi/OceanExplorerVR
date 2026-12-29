# Blender (background) script: low-poly "polish" models for Ocean Explorer VR (no more Unity primitives).
# Units = metres, Z up, pivot on the floor, the FRONT of each model looks to -Y (Blender front view).
# Material slot names = the Unity material names (PL_..., RK_...): Unity remaps them by name.
# Run: Blender -b --factory-startup --python make_polish.py -- <output folder>
#   Trophy      : coral & shell trophy (success of the boat sorting)   -> replaces the green ball
#   DiveStation : diving helmet on a wooden stand + big red button      -> replaces the Dive cylinder
#   RecycleBin  : wheelie bin with a hinged Lid + recycling symbol       -> the 3 beach bins and 3 boat bins
#   Icon_Plastic / Icon_Glass / Icon_Metal : flat icons next to PLASTIQUE / VERRE / METAL
#   Trash_CrushedCan, Trash_Bag, Trash_Cup, Trash_Jar : more trash variety
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix, Euler, noise

OUT = sys.argv[sys.argv.index('--') + 1]
os.makedirs(OUT, exist_ok=True)
random.seed(7)
TRIS = {}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def M(loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    return Matrix.LocRotScale(Vector(loc), Euler(rot).to_quaternion(), Vector(scale))


def along(a, b):
    """Matrix for a cone made along Z (centred) that goes from point a to point b."""
    a, b = Vector(a), Vector(b)
    q = Vector((0, 0, 1)).rotation_difference((b - a).normalized())
    return Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()


class Builder:
    """Collects shapes in one bmesh; each shape uses material slot self.mi."""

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

    def cone(self, m, r1, r2, depth, seg=8, caps=True):
        return self._tag(bmesh.ops.create_cone(self.bm, cap_ends=caps, cap_tris=False, segments=seg,
                                               radius1=r1, radius2=r2, depth=depth, matrix=m))

    def ico(self, m, r, sub=1):
        return self._tag(bmesh.ops.create_icosphere(self.bm, subdivisions=sub, radius=r, matrix=m))

    def uv(self, m, r, u=10, v=6):
        return self._tag(bmesh.ops.create_uvsphere(self.bm, u_segments=u, v_segments=v, radius=r, matrix=m))

    def cube(self, m):
        return self._tag(bmesh.ops.create_cube(self.bm, size=1.0, matrix=m))

    def lathe(self, prof, seg=8, m=None, mats=None, rot0=0.0):
        """Turns a profile [(radius, z), ...] (bottom to top) around Z. Radius 0 = a pole (closed end).
        mats[k] = material slot of the band between point k and k+1 (else self.mi). Normals point outward."""
        m = m or Matrix()
        rings = []
        for r, z in prof:
            if r < 1e-6:
                rings.append([self.bm.verts.new(m @ Vector((0, 0, z)))])
            else:
                rings.append([self.bm.verts.new(m @ Vector((r * math.cos(rot0 + 2 * math.pi * i / seg),
                                                            r * math.sin(rot0 + 2 * math.pi * i / seg), z)))
                              for i in range(seg)])
        verts = [v for ring in rings for v in ring]
        for k in range(len(rings) - 1):
            A, B = rings[k], rings[k + 1]
            mi = mats[k] if mats else self.mi
            for i in range(seg):
                j = (i + 1) % seg
                if len(A) == 1:
                    f = self.bm.faces.new([A[0], B[j], B[i]])
                elif len(B) == 1:
                    f = self.bm.faces.new([A[i], A[j], B[0]])
                else:
                    f = self.bm.faces.new([A[i], A[j], B[j], B[i]])
                f.material_index = mi
        return verts

    def poly(self, pts, double=True):
        """A flat face; double = also the back face (thin shapes seen from both sides)."""
        pts = [Vector(p) for p in pts]
        f = self.bm.faces.new([self.bm.verts.new(p) for p in pts])
        f.material_index = self.mi
        if double:
            f2 = self.bm.faces.new([self.bm.verts.new(p) for p in reversed(pts)])
            f2.material_index = self.mi

    def slab(self, pts2d, thick, y=0.0, m=None):
        """A flat shape drawn in the XZ plane (x, z), counter-clockwise, extruded `thick` along Y (front = -Y)."""
        m = m or Matrix()
        front = [self.bm.verts.new(m @ Vector((x, y, z))) for x, z in pts2d]
        back = [self.bm.verts.new(m @ Vector((x, y + thick, z))) for x, z in pts2d]
        faces = [self.bm.faces.new(front), self.bm.faces.new(list(reversed(back)))]
        n = len(pts2d)
        for i in range(n):
            j = (i + 1) % n
            faces.append(self.bm.faces.new([front[j], front[i], back[i], back[j]]))
        for f in faces:
            f.material_index = self.mi
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        return front + back

    def obj(self, name, mats, parent=None, loc=(0, 0, 0)):
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:])   # concave shapes (icons, arrows) stay correct
        me = bpy.data.meshes.new(name)
        self.bm.normal_update()
        self.bm.to_mesh(me)
        self.bm.free()
        for p in me.polygons:
            p.use_smooth = False  # flat shading = low-poly look
        for mt in mats:
            me.materials.append(bpy.data.materials.get(mt) or bpy.data.materials.new(mt))
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        if parent:
            o.parent = parent
        o.location = loc
        return o


def empty(name, loc, parent=None):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.location = loc
    if parent:
        e.parent = parent
    return e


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


# ------------------------------------------------------------------ trophy (success)
def trophy():
    reset()
    # Base: navy octagonal stone with a gold plate on top.
    b = Builder()
    b.lathe([(0, 0), (0.2, 0), (0.2, 0.05), (0.16, 0.11), (0, 0.11)], seg=8, rot0=math.pi / 8)
    b.mi = 1
    b.lathe([(0, 0.105), (0.172, 0.105), (0.172, 0.125), (0, 0.125)], seg=8, rot0=math.pi / 8)
    b.lathe([(0, 0.045), (0.205, 0.045), (0.205, 0.06), (0, 0.06)], seg=8, rot0=math.pi / 8)
    base = b.obj('Base', ['PL_Stone', 'PL_Gold'])

    # Scallop shell standing up (gold), ribs = folded fan. Hinge at the bottom.
    s = Builder()
    hinge = Vector((0, 0.02, 0.14))
    R, n = 0.27, 9
    a0, a1 = math.radians(18), math.radians(162)
    for i in range(n):
        ta, tb = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
        tm = (ta + tb) / 2
        pa = hinge + Vector((math.cos(ta) * R, 0, math.sin(ta) * R))
        pb = hinge + Vector((math.cos(tb) * R, 0, math.sin(tb) * R))
        pm = hinge + Vector((math.cos(tm) * R * 1.04, -0.045, math.sin(tm) * R * 1.04))   # rib crest, to the front
        mid = hinge + Vector((math.cos(tm) * R * 0.45, -0.03, math.sin(tm) * R * 0.45))
        s.poly([hinge, pa, mid])
        s.poly([pa, pm, mid])
        s.poly([mid, pm, pb])
        s.poly([hinge, mid, pb])
    # Ears of the scallop at the hinge.
    s.poly([hinge + Vector((-0.09, -0.01, -0.0)), hinge + Vector((0.09, -0.01, 0.0)),
            hinge + Vector((0.05, -0.012, 0.06)), hinge + Vector((-0.05, -0.012, 0.06))])
    s.cone(M(hinge + Vector((0, 0, -0.01))), 0.03, 0.02, 0.04, seg=6)   # foot on the base
    b2 = s.obj('Shell', ['PL_Gold'])

    # Two pink coral branches on the sides.
    c = Builder()

    def branch(base_p, d, L, r, depth):
        c.cone(along(base_p, Vector(base_p) + Vector(d).normalized() * L), r, r * 0.7, L, seg=5, caps=False)
        tip = Vector(base_p) + Vector(d).normalized() * L
        if depth == 0:
            c.ico(Matrix.Translation(tip), r * 0.8, 1)
            return
        for k in (-1, 1):
            nd = (Vector(d).normalized() + Vector((k * 0.6, random.uniform(-0.2, 0.2), 0))).normalized()
            branch(tip, nd, L * 0.75, r * 0.72, depth - 1)

    for side in (-1, 1):
        branch((side * 0.13, 0.03, 0.12), (side * 0.35, 0, 1), 0.08, 0.016, 2)
    c.obj('Corals', ['RK_CoralPink'])

    # The pearl, in front of the shell (separate: it floats and glows).
    p = Builder()
    p.ico(M(), 0.05, 2)
    p.obj('Pearl', ['PL_Pearl'], loc=(0, -0.09, 0.27))
    export('Trophy')


# ------------------------------------------------------------------ dive station (diving helmet on a stand)
def dive_station():
    reset()
    st = Builder()
    st.mi = 1
    st.cube(M((0, 0, 0.03), scale=(0.46, 0.46, 0.06)))                   # foot plate
    st.mi = 0
    st.cube(M((0, 0, 0.53), scale=(0.11, 0.11, 0.96)))                   # wooden post
    st.cube(M((0, -0.13, 0.86), rot=(math.radians(30), 0, 0), scale=(0.34, 0.24, 0.035)))   # sloped panel
    st.cube(M((0, -0.07, 0.8), scale=(0.06, 0.12, 0.12)))                # panel support
    st.mi = 1
    n = Vector((0, -math.sin(math.radians(30)), math.cos(math.radians(30))))   # panel normal (to the front, up)
    ring_c = Vector((0, -0.13, 0.86)) + n * 0.02
    st.cone(Matrix.Translation(ring_c) @ Vector((0, 0, 1)).rotation_difference(n).to_matrix().to_4x4(),
            0.085, 0.085, 0.02, seg=12)                                  # dark ring around the button
    st.obj('Stand', ['PL_Wood', 'PL_Rim'])

    bt = Builder()
    btc = n * 0.045
    bt.cone(Vector((0, 0, 1)).rotation_difference(n).to_matrix().to_4x4(), 0.065, 0.058, 0.03, seg=12)
    bt.obj('Button', ['PL_Button'], loc=ring_c + btc - n * 0.03)

    # Diving helmet (brass) on top of the post.
    h = Builder()
    h.lathe([(0, 1.0), (0.25, 1.0), (0.24, 1.05), (0.18, 1.1), (0, 1.1)], seg=10)     # breastplate
    for k in range(6):                                                                   # bolts
        a = 2 * math.pi * k / 6 + 0.3
        h.ico(M((math.cos(a) * 0.215, math.sin(a) * 0.215, 1.045)), 0.014, 1)
    h.uv(M((0, 0, 1.27)), 0.2, u=12, v=8)                                                # dome
    h.cone(M((0, 0, 1.485)), 0.045, 0.035, 0.05, seg=8)                                  # air valve
    h.cone(M((0.0, 0.17, 1.42), rot=(math.radians(-50), 0, 0)), 0.03, 0.03, 0.08, seg=8)  # hose connector (back)
    h.mi = 1
    # Front porthole (to -Y) + two side portholes: brass ring, dark glass.
    ports = [((0, -1, 0), 0.105, 0.075), ((1, 0, 0), 0.07, 0.05), ((-1, 0, 0), 0.07, 0.05)]
    for d, rr, gr in ports:
        d = Vector(d)
        q = Vector((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4()
        c = Vector((0, 0, 1.27)) + d * 0.19
        h.mi = 0
        h.cone(Matrix.Translation(c) @ q, rr, rr, 0.05, seg=10)
        h.mi = 1
        h.cone(Matrix.Translation(c + d * 0.02) @ q, gr, gr, 0.03, seg=10)
        h.mi = 0
        for k in range(2):                                                               # grid bars
            off = Vector((0, 0, 0))
            bar = d.cross(Vector((0, 0, 1))) if abs(d.z) < 0.9 else Vector((1, 0, 0))
            bar = bar.normalized()
            off = Vector((0, 0, (k - 0.5) * gr * 0.9))
            h.cube(Matrix.Translation(c + d * 0.04 + off) @ bar.to_track_quat('X', 'Z').to_matrix().to_4x4()
                   @ Matrix.Diagonal((gr * 2.0, 0.008, 0.008, 1)))
    h.obj('Helmet', ['PL_Brass', 'PL_Glass'])
    export('DiveStation')


# ------------------------------------------------------------------ recycling bin with a lid
BIN_B, BIN_T, BIN_Z0, BIN_Z1 = 0.368, 0.424, 0.07, 0.84    # corner radius bottom/top (square, 45 deg), heights


def bin_half_side(z):
    r = BIN_B + (BIN_T - BIN_B) * (z - BIN_Z0) / (BIN_Z1 - BIN_Z0)
    return r / math.sqrt(2)


def recycle_arrows(b, center, R, w, y):
    """Three chasing arrows on a triangle (recycling symbol), as thin slabs facing -Y."""
    V = [Vector((math.cos(math.radians(90 + 120 * k)) * R, math.sin(math.radians(90 + 120 * k)) * R)) for k in range(3)]
    for k in range(3):
        A, B = V[k], V[(k + 1) % 3]
        side = B - A
        L = side.length
        d = side.normalized()
        p = Vector((-d.y, d.x))                     # +90 degrees: keeps counter-clockwise order
        L0, L1, L2 = 0.14 * L, 0.62 * L, 0.88 * L   # start, arrow head start, tip
        local = [(L0, -w / 2), (L1, -w / 2), (L1, -w * 1.25), (L2, 0), (L1, w * 1.25), (L1, w / 2), (L0, w / 2)]
        pts = []
        for u, v in local:
            q = A + d * u + p * v
            pts.append((center[0] + q.x, center[1] + q.y))
        b.slab(pts, 0.008, y=y)


def recycle_bin():
    reset()
    body = Builder()
    body.lathe([(0, BIN_Z0), (BIN_B, BIN_Z0), (BIN_T, BIN_Z1), (0.45, BIN_Z1), (0.45, 0.9), (0.40, 0.9), (0.38, 0.35), (0, 0.35)],
               seg=4, rot0=math.pi / 4, mats=[0, 0, 1, 1, 1, 1, 1])
    body.mi = 1
    for sx in (-1, 1):                                                   # wheels at the back
        body.cone(M((sx * 0.22, 0.27, 0.065), rot=(0, math.radians(90), 0)), 0.065, 0.065, 0.05, seg=10)
    body.cube(M((0, -0.2, 0.035), scale=(0.4, 0.08, 0.07)))              # front foot
    body.cube(M((0, 0.33, 0.8), scale=(0.5, 0.05, 0.05)))                # back handle bar
    for sx in (-1, 1):
        body.cube(M((sx * 0.22, 0.31, 0.78), scale=(0.04, 0.05, 0.08)))
    body.obj('Body', ['PL_BinMain', 'PL_Rim'])

    # Lid: origin = the hinge (back top edge), so Unity can turn it to open.
    hs = 0.45 / math.sqrt(2)
    hinge = (0, hs, 0.9)
    lid = Builder()
    lid.cube(M((0, -hs - 0.005, 0.025), scale=(2 * hs + 0.03, 2 * hs + 0.04, 0.05)))
    lid.cube(M((0, -hs * 2 - 0.02, 0.03), scale=(0.2, 0.04, 0.03)))      # front handle
    lid.cube(M((0, -hs, 0.055), scale=(2 * hs - 0.06, 2 * hs - 0.06, 0.012)))
    lid.mi = 1
    lid.cube(M((0, 0.005, 0.0), scale=(2 * hs, 0.03, 0.03)))             # hinge rod
    lid.obj('Lid', ['PL_BinMain', 'PL_Rim'], loc=hinge)

    sym = Builder()
    zc = 0.6
    recycle_arrows(sym, (0, zc), 0.12, 0.036, -(bin_half_side(zc + 0.12) + 0.006))
    sym.obj('Symbol', ['PL_White'])
    empty('LabelSpot', (0, -(bin_half_side(0.4) + 0.006), 0.4))         # where Unity puts the PLASTIQUE/VERRE/METAL text
    export('RecycleBin')


# ------------------------------------------------------------------ icons (flat, 0.18 m high, facing -Y)
def icon(name, outline):
    reset()
    b = Builder()
    b.slab(outline, 0.012, y=-0.006)
    b.obj('Icon', ['PL_White'])
    export(name)


def icons():
    icon('Icon_Plastic', [(-0.035, 0), (0.035, 0), (0.038, 0.05), (0.035, 0.1), (0.016, 0.135), (0.016, 0.16),
                          (0.02, 0.16), (0.02, 0.18), (-0.02, 0.18), (-0.02, 0.16), (-0.016, 0.16), (-0.016, 0.135),
                          (-0.035, 0.1), (-0.038, 0.05)])
    icon('Icon_Glass', [(-0.045, 0), (0.045, 0), (0.045, 0.012), (0.008, 0.022), (0.008, 0.08), (0.05, 0.105),
                        (0.054, 0.18), (-0.054, 0.18), (-0.05, 0.105), (-0.008, 0.08), (-0.008, 0.022), (-0.045, 0.012)])   # wine glass
    icon('Icon_Metal', [(-0.042, 0), (0.042, 0), (0.05, 0.015), (0.05, 0.16), (0.04, 0.175), (0.03, 0.18),
                        (-0.03, 0.18), (-0.04, 0.175), (-0.05, 0.16), (-0.05, 0.015)])


# ------------------------------------------------------------------ more trash
def crushed_can():
    """Stepped-on soda can: a flat, folded puck (lies flat)."""
    reset()
    b = Builder()
    prof = [(0, 0), (0.033, 0), (0.04, 0.006), (0.046, 0.012), (0.04, 0.018), (0.047, 0.024), (0.036, 0.03),
            (0.03, 0.034), (0, 0.034)]
    vs = b.lathe(prof, seg=12, mats=[0, 1, 1, 1, 1, 1, 0, 0])
    for v in vs:                                    # oval and squashed more on one side
        v.co.x *= 1.25
        v.co.y *= 0.85
        v.co.z *= 0.6 + 0.4 * (v.co.x + 0.06) / 0.12
    jitter(vs, 0.007, freq=28, seed=2)
    b.mi = 0
    b.cube(M((0.015, 0, 0.032), rot=(0, 0.2, 0.4), scale=(0.018, 0.01, 0.003)))   # pull tab
    b.obj('CrushedCan', ['PL_Metal', 'PL_CanRed'])
    export('Trash_CrushedCan')


def plastic_bag():
    """Crumpled plastic bag lying on the sand, with its two handles."""
    reset()
    b = Builder()
    nx, ny, W, H = 6, 8, 0.3, 0.38
    grid = []
    for j in range(ny + 1):
        row = []
        for i in range(nx + 1):
            x, y = (i / nx - 0.5) * W, (j / ny - 0.5) * H
            edge = min(i, nx - i, j, ny - j)
            z = 0.004 + (0.03 if edge > 0 else 0.0) * (0.5 + 0.5 * noise.noise(Vector((x * 14, y * 14, 1.3))))
            x += noise.noise(Vector((x * 9, y * 9, 4.0))) * 0.015
            row.append(b.bm.verts.new((x, y, z)))
        grid.append(row)
    for j in range(ny):
        for i in range(nx):
            f = b.bm.faces.new([grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]])
            f.material_index = 0
            back = [b.bm.verts.new(v.co - Vector((0, 0, 0.002))) for v in (grid[j + 1][i], grid[j + 1][i + 1], grid[j][i + 1], grid[j][i])]
            b.bm.faces.new(back).material_index = 0
    for sx in (-1, 1):                              # handles: flat loops past the top edge
        cx, cy = sx * 0.07, H / 2 + 0.035
        ring_o, ring_i = [], []
        for k in range(8):
            a = 2 * math.pi * k / 8
            ring_o.append(Vector((cx + math.cos(a) * 0.05, cy + math.sin(a) * 0.045, 0.006)))
            ring_i.append(Vector((cx + math.cos(a) * 0.033, cy + math.sin(a) * 0.028, 0.006)))
        for k in range(8):
            l = (k + 1) % 8
            b.poly([ring_o[k], ring_o[l], ring_i[l], ring_i[k]])
    b.obj('Bag', ['PL_Bag'])
    export('Trash_Bag')


def cup_straw():
    """Take-away cup with a lid and a straw (standing; the spawner lays it on its side)."""
    reset()
    b = Builder()
    b.lathe([(0, 0), (0.028, 0), (0.031, 0.03), (0.036, 0.07), (0.04, 0.105), (0.043, 0.11), (0.043, 0.118),
             (0.03, 0.124), (0, 0.124)], seg=10, mats=[0, 0, 1, 0, 0, 0, 0, 0])
    b.mi = 2
    b.cone(along((0.008, 0, 0.1), (0.026, 0.01, 0.2)), 0.0045, 0.0045, 0.105, seg=6)
    b.cone(along((0.026, 0.01, 0.2), (0.045, 0.012, 0.215)), 0.0045, 0.0045, 0.025, seg=6)   # bent tip
    b.obj('Cup', ['PL_Cup', 'PL_CupBand', 'PL_Straw'])
    export('Trash_Cup')


def glass_jar():
    """Green glass jar with a gold lid (standing; the spawner lays it on its side)."""
    reset()
    b = Builder()
    b.lathe([(0, 0), (0.036, 0), (0.041, 0.01), (0.041, 0.085), (0.031, 0.1), (0.031, 0.104), (0.034, 0.104),
             (0.034, 0.122), (0, 0.122)], seg=10, mats=[0, 0, 0, 0, 0, 1, 1, 1])
    b.obj('Jar', ['PL_GlassGreen', 'PL_Gold'])
    export('Trash_Jar')


for make in (trophy, dive_station, recycle_bin, icons, crushed_can, plastic_bag, cup_straw, glass_jar):
    make()
print('TRIS', TRIS, 'total', sum(TRIS.values()))
