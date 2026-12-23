using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes a static (unrigged) alligator or crocodile model walk on the ground like the real animal.
///
/// In Play mode it builds a skeleton for the model on its own: it traces the spine from the snout
/// to the tip of the tail (the tail may be curled in the model's pose), finds the four legs, and
/// turns the model's meshes into skinned meshes driven by those bones (skinning runs on the GPU).
///
/// The animal walks only on the ground it is given (a mesh such as PlaneShape_2), never where the
/// water covers it, nor on ground that is too steep, and it walks around obstacles (trees, rocks).
/// It alternates walking and resting. Walking is a sprawling lateral-sequence gait (left hind, left
/// fore, right hind, right fore) timed to its speed so the feet do not slide; the body sways and
/// rolls a little with each step, the tail swings behind it, the whole body lies along the slope and
/// follows the bumps of the ground. Resting, it breathes and looks around.
///
/// Put it on the root of the alligator (the object the model was dropped in as). The model files
/// are never changed: the original renderers are put back when the component is disabled.
/// </summary>
[DisallowMultipleComponent]
public class AlligatorWalk : MonoBehaviour
{
    static readonly List<AlligatorWalk> All = new List<AlligatorWalk>();

    [Header("Zone")]
    [Tooltip("The ground the alligator walks on and never leaves (PlaneShape_2).")]
    public Renderer ground;
    [Tooltip("Water surfaces: ground they cover (at the top of their waves) is not walked on.")]
    public Renderer[] water;
    [Tooltip("Objects to walk around: every renderer under them that stands on the ground (trees, rocks, the dome).")]
    public Transform[] obstacles;
    [Tooltip("How close the alligator comes to the edge of the ground, the water and obstacles, in body lengths.")]
    public float edgeMargin = 0.45f;
    [Tooltip("Steepest ground it walks on, in degrees.")]
    [Range(5f, 45f)] public float maxSlope = 28f;
    [Tooltip("Other alligators closer than this, in body lengths, push this one away.")]
    public float personalSpace = 2f;

    [Header("Walking")]
    [Tooltip("Walking speed, in body lengths per second.")]
    public float walkSpeed = 0.11f;
    [Tooltip("Maximum turning speed, in degrees per second.")]
    public float turnRate = 30f;
    [Tooltip("How far a leg swings forward and back from its neutral position, in degrees.")]
    [Range(5f, 40f)] public float strideAngle = 24f;
    [Tooltip("How high a foot lifts when it steps, in degrees.")]
    [Range(0f, 40f)] public float stepLift = 16f;
    [Tooltip("Share of the step cycle each foot is on the ground.")]
    [Range(0.5f, 0.85f)] public float dutyFactor = 0.68f;
    [Tooltip("Side to side sway of the tail tip when walking, as a fraction of body length.")]
    [Range(0f, 0.15f)] public float tailSway = 0.05f;
    [Tooltip("Chance of resting when it reaches where it was going.")]
    [Range(0f, 1f)] public float restChance = 0.4f;

    [Header("Rig")]
    [Tooltip("Number of bones along the spine. More bend more smoothly.")]
    [Range(8, 40)] public int spineBones = 22;
    [Tooltip("Seed for this alligator's random choices. 0 picks one at random.")]
    public int seed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        All.Clear();
        Cache.Clear();
        Zone.ClearCache();
    }

    // ---------------------------------------------------------------- rig data (shared per model)

    const int Samples = 48;          // points along the spine

    class Leg
    {
        public int parentBone;
        public Vector3 hip;          // root-local
        public Quaternion stand;     // in the parent bone's local frame (about its up axis): rest pose to neutral stance
        public float side;           // +1 right, -1 left
        public bool hind;
    }

    class Rig
    {
        public Vector3 up, forward, right;       // root-local
        public float length;
        public Vector2[] plane;                  // spine samples on the horizontal plane (a1, a2)
        public float[] height;                   // spine sample heights along up
        public Vector3 a1, a2;
        public float[] boneS;
        public Vector3[] restPos;
        public Quaternion[] restRot;
        public Leg[] legs;
        public float reach;                      // mean distance from hip to foot, seen from above
        public float minUp;                      // lowest point of the model along up
        public BoneWeight[][] weights;           // per part
        public Matrix4x4[][] bindposes;          // per part
        public Mesh[] skinned;                   // made from the above on the main thread
        public Bounds bounds;
        public int anchor;                       // sample index the body pivots around
    }

    /// <summary>What the rig is built from, copied out of the meshes on the main thread.</summary>
    class MeshData
    {
        public Vector3[] vertices;
        public int[] triangles;
    }

    // Rigs are built on a worker thread, once per model, and shared by every copy of it.
    static readonly Dictionary<string, System.Threading.Tasks.Task<Rig>> Cache = new Dictionary<string, System.Threading.Tasks.Task<Rig>>();

    // ---------------------------------------------------------------- the ground (shared per ground)

    /// <summary>
    /// The ground seen from above, on a grid: its height, and how far each cell is from the nearest
    /// place the alligator may not go (off the ground, under water, too steep, an obstacle).
    /// </summary>
    class Zone
    {
        public float x0, z0, cell;
        public int nx, nz;
        public float[] height;       // NaN off the ground
        public float[] clear;        // world units

        static readonly Dictionary<Renderer, Zone> Zones = new Dictionary<Renderer, Zone>();

        public static void ClearCache() => Zones.Clear();

        public static Zone Get(AlligatorWalk a, bool cached = true)
        {
            if (a.ground == null) return null;
            if (cached && Zones.TryGetValue(a.ground, out var z) && z != null) return z;
            z = Build(a);
            if (cached) Zones[a.ground] = z;
            return z;
        }

        /// <summary>World-space vertices and triangles of a renderer's mesh, as it is drawn now.
        /// With waves, each vertex is raised to the highest point the blend shapes take it to.</summary>
        static bool Surface(Renderer r, bool waves, out Vector3[] verts, out int[] tris)
        {
            verts = null; tris = null;
            Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) return false;
            if (!mesh.isReadable)
            {
                Debug.LogWarning($"AlligatorWalk: mesh '{mesh.name}' of {r.name} is not readable, it is left out.", r);
                return false;
            }
            Vector3[] v;
            if (r is SkinnedMeshRenderer s)
            {
                var baked = new Mesh();
                s.BakeMesh(baked, true);
                v = baked.vertices;
                if (Application.isPlaying) Destroy(baked); else DestroyImmediate(baked);
            }
            else v = mesh.vertices;
            var m = r.transform.localToWorldMatrix;
            verts = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) verts[i] = m.MultiplyPoint3x4(v[i]);
            if (waves && mesh.blendShapeCount > 0)
            {
                var b = mesh.vertices;
                var d = new Vector3[b.Length];
                var morph = r.GetComponentInParent<WaveMorphLoop>();
                float amp = morph != null ? Mathf.Max(morph.amplitude, 1f) : 1f;
                for (int sIdx = 0; sIdx < mesh.blendShapeCount; sIdx++)
                {
                    mesh.GetBlendShapeFrameVertices(sIdx, mesh.GetBlendShapeFrameCount(sIdx) - 1, d, null, null);
                    for (int i = 0; i < b.Length; i++)
                    {
                        float y = m.MultiplyPoint3x4(b[i] + d[i] * amp).y;
                        if (y > verts[i].y) verts[i].y = y;
                    }
                }
            }
            tris = mesh.triangles;
            return true;
        }

        /// <summary>Highest point of the triangles in each cell.</summary>
        void Rasterize(Vector3[] v, int[] tris, float[] into)
        {
            var gx = new float[v.Length];
            var gz = new float[v.Length];
            for (int i = 0; i < v.Length; i++) { gx[i] = (v[i].x - x0) / cell; gz[i] = (v[i].z - z0) / cell; }
            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                float ax = gx[i0], az = gz[i0], bx = gx[i1], bz = gz[i1], cx = gx[i2], cz = gz[i2];
                float area = (bx - ax) * (cz - az) - (cx - ax) * (bz - az);
                if (Mathf.Abs(area) < 1e-9f) continue;
                int xa = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ax, Mathf.Min(bx, cx))));
                int xb = Mathf.Min(nx - 1, Mathf.CeilToInt(Mathf.Max(ax, Mathf.Max(bx, cx))));
                int za = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(az, Mathf.Min(bz, cz))));
                int zb = Mathf.Min(nz - 1, Mathf.CeilToInt(Mathf.Max(az, Mathf.Max(bz, cz))));
                for (int z = za; z <= zb; z++)
                    for (int x = xa; x <= xb; x++)
                    {
                        float px = x, pz = z;   // grid points sit on the cell corners
                        float w0 = ((bx - px) * (cz - pz) - (cx - px) * (bz - pz)) / area;
                        float w1 = ((cx - px) * (az - pz) - (ax - px) * (cz - pz)) / area;
                        float w2 = 1f - w0 - w1;
                        const float E = -1e-4f;
                        if (w0 < E || w1 < E || w2 < E) continue;
                        float y = w0 * v[i0].y + w1 * v[i1].y + w2 * v[i2].y;
                        int c = z * nx + x;
                        if (float.IsNaN(into[c]) || y > into[c]) into[c] = y;
                    }
            }
        }

        static Zone Build(AlligatorWalk a)
        {
            if (!Surface(a.ground, false, out var gv, out var gt)) return null;
            var zone = new Zone();
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (var p in gv)
            {
                if (p.x < minX) minX = p.x; if (p.x > maxX) maxX = p.x;
                if (p.z < minZ) minZ = p.z; if (p.z > maxZ) maxZ = p.z;
            }
            float span = Mathf.Max(maxX - minX, maxZ - minZ, 1e-3f);
            zone.cell = span / 500f;
            zone.x0 = minX - zone.cell;
            zone.z0 = minZ - zone.cell;
            zone.nx = Mathf.CeilToInt((maxX - minX) / zone.cell) + 3;
            zone.nz = Mathf.CeilToInt((maxZ - minZ) / zone.cell) + 3;
            int n = zone.nx * zone.nz;
            zone.height = new float[n];
            var wet = new float[n];
            for (int i = 0; i < n; i++) { zone.height[i] = float.NaN; wet[i] = float.NaN; }
            zone.Rasterize(gv, gt, zone.height);
            if (a.water != null)
                foreach (var w in a.water)
                    if (w != null && Surface(w, true, out var wv, out var wt)) zone.Rasterize(wv, wt, wet);

            // Where it may go.
            int nx = zone.nx, nz = zone.nz;
            float cosMax = Mathf.Cos(a.maxSlope * Mathf.Deg2Rad);
            var ok = new bool[n];
            for (int z = 1; z < nz - 1; z++)
                for (int x = 1; x < nx - 1; x++)
                {
                    int c = z * nx + x;
                    float h = zone.height[c];
                    if (float.IsNaN(h)) continue;
                    float hl = zone.height[c - 1], hr = zone.height[c + 1], hd = zone.height[c - nx], hu = zone.height[c + nx];
                    if (float.IsNaN(hl) || float.IsNaN(hr) || float.IsNaN(hd) || float.IsNaN(hu)) continue;
                    if (!float.IsNaN(wet[c]) && wet[c] >= h) continue;
                    var normal = new Vector3(-(hr - hl) / (2f * zone.cell), 1f, -(hu - hd) / (2f * zone.cell)).normalized;
                    if (normal.y < cosMax) continue;
                    ok[c] = true;
                }

            // Obstacles standing on the ground.
            if (a.obstacles != null)
                foreach (var root in a.obstacles)
                {
                    if (root == null) continue;
                    foreach (var r in root.GetComponentsInChildren<Renderer>())
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy || r == a.ground) continue;
                        if (r.GetComponentInParent<AlligatorWalk>() != null) continue;
                        var b = r.bounds;
                        float radius = Mathf.Max(b.extents.x, b.extents.z);
                        if (radius > span * 0.2f) continue;                  // not a thing on the ground
                        float g = zone.Height(b.center);
                        if (float.IsNaN(g) || b.max.y < g || b.min.y > g + radius) continue;
                        radius *= 0.8f;                                     // bounds are generous
                        int cx = Mathf.RoundToInt((b.center.x - zone.x0) / zone.cell), cz = Mathf.RoundToInt((b.center.z - zone.z0) / zone.cell);
                        int rc = Mathf.CeilToInt(radius / zone.cell);
                        float rx = (b.extents.x * 0.8f) / zone.cell, rz = (b.extents.z * 0.8f) / zone.cell;
                        for (int z = Mathf.Max(0, cz - rc); z <= Mathf.Min(nz - 1, cz + rc); z++)
                            for (int x = Mathf.Max(0, cx - rc); x <= Mathf.Min(nx - 1, cx + rc); x++)
                            {
                                float ex = (x - cx) / Mathf.Max(rx, 0.5f), ez = (z - cz) / Mathf.Max(rz, 0.5f);
                                if (ex * ex + ez * ez <= 1f) ok[z * nx + x] = false;
                            }
                    }
                }

            // Distance to the nearest place it may not go (chamfer).
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = ok[i] ? 1e9f : 0f;
            const float Diag = 1.41421f;
            for (int z = 1; z < nz - 1; z++)
                for (int x = 1; x < nx - 1; x++)
                {
                    int i = z * nx + x;
                    if (d[i] == 0f) continue;
                    d[i] = Mathf.Min(d[i], Mathf.Min(Mathf.Min(d[i - 1] + 1f, d[i - nx] + 1f), Mathf.Min(d[i - nx - 1] + Diag, d[i - nx + 1] + Diag)));
                }
            for (int z = nz - 2; z >= 1; z--)
                for (int x = nx - 2; x >= 1; x--)
                {
                    int i = z * nx + x;
                    if (d[i] == 0f) continue;
                    d[i] = Mathf.Min(d[i], Mathf.Min(Mathf.Min(d[i + 1] + 1f, d[i + nx] + 1f), Mathf.Min(d[i + nx + 1] + Diag, d[i + nx - 1] + Diag)));
                }
            zone.clear = new float[n];
            for (int i = 0; i < n; i++) zone.clear[i] = d[i] * zone.cell;
            return zone;
        }

        float Sample(float[] f, Vector3 p, bool nanIsZero)
        {
            float gx = (p.x - x0) / cell, gz = (p.z - z0) / cell;
            int x = Mathf.FloorToInt(gx), z = Mathf.FloorToInt(gz);
            if (x < 0 || z < 0 || x >= nx - 1 || z >= nz - 1) return nanIsZero ? 0f : float.NaN;
            float fx = gx - x, fz = gz - z;
            int c = z * nx + x;
            float a = f[c], b = f[c + 1], cc = f[c + nx], dd = f[c + nx + 1];
            if (float.IsNaN(a) || float.IsNaN(b) || float.IsNaN(cc) || float.IsNaN(dd))
            {
                // Next to the edge: the nearest corner that has a value.
                float best = float.NaN, bestD = float.MaxValue;
                void Try(float v, float dx, float dz) { float dist = dx * dx + dz * dz; if (!float.IsNaN(v) && dist < bestD) { bestD = dist; best = v; } }
                Try(a, fx, fz); Try(b, 1f - fx, fz); Try(cc, fx, 1f - fz); Try(dd, 1f - fx, 1f - fz);
                return float.IsNaN(best) && nanIsZero ? 0f : best;
            }
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(cc, dd, fx), fz);
        }

        readonly Dictionary<int, bool[]> regions = new Dictionary<int, bool[]>();

        /// <summary>The biggest connected piece of ground at least minClear from any edge: an
        /// alligator kept to it can reach every place in it, never shut in a small pocket.</summary>
        public bool[] Region(float minClear)
        {
            int key = Mathf.RoundToInt(minClear / cell);
            if (regions.TryGetValue(key, out var mask)) return mask;
            int n = nx * nz;
            var label = new int[n];
            int next = 0, bestLabel = -1, bestSize = 0;
            var stack = new Stack<int>();
            for (int i = 0; i < n; i++)
            {
                if (label[i] != 0 || clear[i] < minClear) continue;
                next++;
                int size = 0;
                label[i] = next;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    size++;
                    int x = c % nx, z = c / nx;
                    if (x > 0) Visit(c - 1);
                    if (x < nx - 1) Visit(c + 1);
                    if (z > 0) Visit(c - nx);
                    if (z < nz - 1) Visit(c + nx);
                }
                if (size > bestSize) { bestSize = size; bestLabel = next; }
            }
            void Visit(int o) { if (label[o] == 0 && clear[o] >= minClear) { label[o] = next; stack.Push(o); } }
            mask = new bool[n];
            for (int i = 0; i < n; i++) mask[i] = label[i] == bestLabel;
            regions[key] = mask;
            return mask;
        }

        public bool InRegion(Vector3 p, float minClear)
        {
            int x = Mathf.RoundToInt((p.x - x0) / cell), z = Mathf.RoundToInt((p.z - z0) / cell);
            if (x < 0 || z < 0 || x >= nx || z >= nz) return false;
            return Region(minClear)[z * nx + x];
        }

        public float Height(Vector3 p) => Sample(height, p, false);
        public float Clear(Vector3 p) => Sample(clear, p, true);

        /// <summary>Horizontal direction away from the nearest place it may not go.</summary>
        public Vector3 Away(Vector3 p)
        {
            float s = cell * 1.5f;
            var g = new Vector3(Clear(p + new Vector3(s, 0f, 0f)) - Clear(p - new Vector3(s, 0f, 0f)), 0f,
                                Clear(p + new Vector3(0f, 0f, s)) - Clear(p - new Vector3(0f, 0f, s)));
            return g.sqrMagnitude > 1e-12f ? g.normalized : Vector3.zero;
        }

        public Vector3 Normal(Vector3 p, float span)
        {
            float h0 = Height(p);
            if (float.IsNaN(h0)) return Vector3.up;
            float H(Vector3 q) { float h = Height(q); return float.IsNaN(h) ? h0 : h; }
            float hl = H(p - new Vector3(span, 0f, 0f)), hr = H(p + new Vector3(span, 0f, 0f));
            float hd = H(p - new Vector3(0f, 0f, span)), hu = H(p + new Vector3(0f, 0f, span));
            return new Vector3(-(hr - hl) / (2f * span), 1f, -(hu - hd) / (2f * span)).normalized;
        }

        public bool RandomPoint(System.Func<float> rand01, float minClear, out Vector3 p)
        {
            var mask = Region(minClear);
            for (int i = 0; i < 400; i++)
            {
                int x = Mathf.Min((int)(rand01() * nx), nx - 1), z = Mathf.Min((int)(rand01() * nz), nz - 1);
                int c = z * nx + x;
                if (!mask[c]) continue;
                p = new Vector3(x0 + (x + rand01() - 0.5f) * cell, 0f, z0 + (z + rand01() - 0.5f) * cell);
                p.y = Height(p);
                if (float.IsNaN(p.y) || Clear(p) < minClear) continue;
                return true;
            }
            p = default;
            return false;
        }

        public bool PathClear(Vector3 a, Vector3 b, float minClear)
        {
            a.y = b.y = 0f;
            float len = Vector3.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (cell * 2f)));
            for (int i = 1; i <= steps; i++)
                if (Clear(Vector3.Lerp(a, b, (float)i / steps)) < minClear) return false;
            return true;
        }

        public bool Nearest(Vector3 p, float minClear, System.Func<Vector3, bool> accept, out Vector3 best)
        {
            best = p;
            float bestD = float.MaxValue;
            var mask = Region(minClear);
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    if (!mask[z * nx + x]) continue;
                    var q = new Vector3(x0 + x * cell, 0f, z0 + z * cell);
                    float dd = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z);
                    if (dd >= bestD || (accept != null && !accept(q))) continue;
                    bestD = dd;
                    best = q;
                }
            if (bestD == float.MaxValue) return false;
            best.y = Height(best);
            return true;
        }
    }

    // ---------------------------------------------------------------- per instance

    enum State { Walk, Rest }

    Rig rig;
    Zone zone;
    System.Threading.Tasks.Task<Rig> pending;
    Mesh[] sourceMeshes;
    MeshFilter[] pendingFilters;
    MeshRenderer[] pendingRenderers;
    MeshRenderer[] originalRenderers;
    GameObject rigRoot;
    readonly List<GameObject> skinnedObjects = new List<GameObject>();
    Transform[] bones;
    Vector3[] work, posed;
    float[] drape;

    System.Random rng;
    float bodyLength;            // world units
    Vector3 anchorWorld;         // on the ground, under the anchor
    Vector3 heading;
    Vector3 groundNormal = Vector3.up;
    float yaw, yawRate, startTime;
    float speed;                 // body lengths per second
    float gaitPhase, stride, swayAmp, swayPhase, bank, bob;
    State state;
    float stateEnd;
    Vector3 target;
    float noiseSeed;

    void OnEnable()
    {
        All.Add(this);
        if (Application.isPlaying && rig == null && pending == null && startTime > 0f)
            Setup();
    }

    void OnDisable()
    {
        All.Remove(this);
        Teardown();
    }

    void Start() => Setup();

    void Setup()
    {
        startTime = Mathf.Max(Time.time, 1e-4f);
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        noiseSeed = Range(0f, 1000f);

        zone = Zone.Get(this);
        if (zone == null)
        {
            Debug.LogWarning($"AlligatorWalk: {name} has no readable ground to walk on (set Ground).", this);
            enabled = false;
            return;
        }

        var filters = new List<MeshFilter>();
        var renderers = new List<MeshRenderer>();
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null || mr == null || !mr.enabled) continue;
            if (!mf.sharedMesh.isReadable)
            {
                Debug.LogWarning($"AlligatorWalk: mesh '{mf.sharedMesh.name}' on {name} is not readable, it is left out.", this);
                continue;
            }
            filters.Add(mf);
            renderers.Add(mr);
        }
        if (filters.Count == 0)
        {
            Debug.LogWarning($"AlligatorWalk: {name} has no readable mesh to animate.", this);
            enabled = false;
            return;
        }

        var meshes = new Mesh[filters.Count];
        var partToRoot = new Matrix4x4[filters.Count];
        Vector3 up = transform.InverseTransformDirection(Vector3.up).normalized;
        var key = new System.Text.StringBuilder();
        key.Append(spineBones).Append('|')
           .Append(Mathf.Round(up.x * 100f)).Append(',').Append(Mathf.Round(up.y * 100f)).Append(',').Append(Mathf.Round(up.z * 100f)).Append('|');
        for (int i = 0; i < filters.Count; i++)
        {
            meshes[i] = filters[i].sharedMesh;
            partToRoot[i] = transform.worldToLocalMatrix * filters[i].transform.localToWorldMatrix;
            key.Append(meshes[i].GetHashCode()).Append(':');
            for (int c = 0; c < 16; c++)
                key.Append(Mathf.Round(partToRoot[i][c] * 1000f)).Append(',');
        }

        if (!Cache.TryGetValue(key.ToString(), out pending) || pending.IsFaulted || pending.IsCanceled)
        {
            var data = new MeshData[meshes.Length];
            for (int i = 0; i < meshes.Length; i++)
                data[i] = new MeshData { vertices = meshes[i].vertices, triangles = meshes[i].triangles };
            int bonesWanted = spineBones;
            pending = System.Threading.Tasks.Task.Run(() => BuildRig(data, partToRoot, up, bonesWanted));
            Cache[key.ToString()] = pending;
        }
        sourceMeshes = meshes;
        pendingFilters = filters.ToArray();
        pendingRenderers = renderers.ToArray();
    }

    /// <summary>Second half of the setup, once the rig is built: bones, skinned renderers, walking state.</summary>
    void FinishSetup()
    {
        var task = pending;
        pending = null;
        if (task.IsFaulted || task.Result == null)
        {
            if (task.IsFaulted) Debug.LogException(task.Exception, this);
            Debug.LogWarning($"AlligatorWalk: could not find the body shape of {name}.", this);
            enabled = false;
            return;
        }
        rig = task.Result;
        var filters = pendingFilters;
        var renderers = pendingRenderers;
        pendingFilters = null;
        pendingRenderers = null;
        for (int i = 0; i < filters.Length; i++)
            if (filters[i] == null || renderers[i] == null) { rig = null; enabled = false; return; }

        lock (rig)
        {
            if (rig.skinned == null || System.Array.Exists(rig.skinned, m => m == null))
            {
                rig.skinned = new Mesh[sourceMeshes.Length];
                for (int p = 0; p < sourceMeshes.Length; p++)
                {
                    var mesh = Instantiate(sourceMeshes[p]);
                    mesh.name = sourceMeshes[p].name + " (alligator skin)";
                    mesh.boneWeights = rig.weights[p];
                    mesh.bindposes = rig.bindposes[p];
                    mesh.UploadMeshData(true);   // the GPU copy is all that is needed
                    rig.skinned[p] = mesh;
                }
            }
        }
        sourceMeshes = null;

        // Bones, all direct children of one rig object at the root's origin.
        rigRoot = new GameObject("AlligatorRig");
        rigRoot.hideFlags = HideFlags.DontSave;
        rigRoot.transform.SetParent(transform, false);
        int boneCount = rig.boneS.Length + rig.legs.Length;
        bones = new Transform[boneCount];
        for (int b = 0; b < boneCount; b++)
        {
            var t = new GameObject(b < rig.boneS.Length ? "Spine" + b : "Leg" + (b - rig.boneS.Length)).transform;
            t.SetParent(rigRoot.transform, false);
            if (b < rig.boneS.Length) t.SetLocalPositionAndRotation(rig.restPos[b], rig.restRot[b]);
            else
            {
                var leg = rig.legs[b - rig.boneS.Length];
                t.SetLocalPositionAndRotation(leg.hip, rig.restRot[leg.parentBone]);
            }
            bones[b] = t;
        }

        originalRenderers = renderers;
        for (int i = 0; i < filters.Length; i++)
        {
            var mr = renderers[i];
            var go = new GameObject(filters[i].name + " (skinned)");
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(filters[i].transform, false);
            go.layer = filters[i].gameObject.layer;
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = rig.skinned[i];
            smr.bones = bones;
            smr.rootBone = rigRoot.transform;
            smr.sharedMaterials = mr.sharedMaterials;
            smr.shadowCastingMode = mr.shadowCastingMode;
            smr.receiveShadows = mr.receiveShadows;
            smr.lightProbeUsage = mr.lightProbeUsage;
            smr.reflectionProbeUsage = mr.reflectionProbeUsage;
            smr.updateWhenOffscreen = false;
            smr.localBounds = rig.bounds;
            mr.enabled = false;
            skinnedObjects.Add(go);
        }

        work = new Vector3[Samples];
        posed = new Vector3[Samples];
        drape = new float[rig.boneS.Length];

        // Walking state.
        startTime = Mathf.Max(Time.time, 1e-4f);
        bodyLength = rig.length * Mathf.Abs(transform.lossyScale.x);
        heading = transform.TransformDirection(rig.forward);
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-6f) heading = Vector3.forward;
        heading.Normalize();
        yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;

        // On the ground, inside the zone, away from the others.
        anchorWorld = transform.TransformPoint(SpinePoint(rig, rig.anchor));
        float margin = edgeMargin * bodyLength;
        if (!zone.InRegion(anchorWorld, margin * 1.2f) || TooClose(anchorWorld, bodyLength * 1.5f))
            zone.Nearest(anchorWorld, margin * 1.2f, q => !TooClose(q, bodyLength * 1.5f), out anchorWorld);
        float h = zone.Height(anchorWorld);
        if (!float.IsNaN(h)) anchorWorld.y = h;
        groundNormal = zone.Normal(anchorWorld, bodyLength * 0.3f);

        speed = 0f;
        yawRate = 0f;
        gaitPhase = Rand01();
        swayPhase = Range(0f, 2f * Mathf.PI);
        stride = 0f;
        swayAmp = 0f;
        bank = 0f;
        bob = 0f;
        EnterState(Rand01() < 0.3f ? State.Rest : State.Walk);
        Place();
    }

    bool TooClose(Vector3 p, float dist)
    {
        foreach (var other in All)
        {
            if (other == this || other.rig == null) continue;
            var d = other.anchorWorld - p;
            d.y = 0f;
            if (d.sqrMagnitude < dist * dist) return true;
        }
        return false;
    }

    void Teardown()
    {
        pending = null;
        pendingFilters = null;
        pendingRenderers = null;
        sourceMeshes = null;
        if (originalRenderers != null)
            foreach (var mr in originalRenderers)
                if (mr != null) mr.enabled = true;
        originalRenderers = null;
        foreach (var go in skinnedObjects)
            if (go != null) Destroy(go);
        skinnedObjects.Clear();
        if (rigRoot != null) Destroy(rigRoot);
        rigRoot = null;
        rig = null;
    }

    float Rand01() => (float)rng.NextDouble();
    float Range(float a, float b) => a + (b - a) * Rand01();

    // ---------------------------------------------------------------- behaviour

    void EnterState(State next)
    {
        state = next;
        stateEnd = Time.time + (next == State.Walk ? Range(14f, 30f) : Range(5f, 12f));
        if (next == State.Walk) PickTarget();
    }

    void PickTarget()
    {
        float L = bodyLength;
        float margin = edgeMargin * L;
        Vector3 pos = anchorWorld;
        Vector3 best = pos;
        float bestScore = float.MinValue;
        bool found = false;
        for (int i = 0; i < 30; i++)
        {
            if (!zone.RandomPoint(Rand01, margin * 1.2f, out var p)) break;
            Vector3 to = p - pos;
            to.y = 0f;
            float dist = to.magnitude;
            float score = 0f;
            if (dist < 2f * L) score -= 4f * L;
            if (dist > 10f * L) score -= dist - 10f * L;
            if (!zone.PathClear(pos, p, margin)) score -= 8f * L;
            score += Vector3.Dot(heading, to / Mathf.Max(dist, 1e-3f)) * 1.5f * L;   // prefer gentle turns
            foreach (var other in All)
            {
                if (other == this || other.rig == null) continue;
                float od = Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(other.target.x, 0f, other.target.z));
                if (od < personalSpace * L) score -= (personalSpace * L - od) * 2f;
            }
            score += Range(0f, L);
            if (score > bestScore) { bestScore = score; best = p; found = true; }
        }
        target = found ? best : pos;
    }

    static float Ease(float current, float goal, float timeConstant, float dt) =>
        Mathf.Lerp(current, goal, 1f - Mathf.Exp(-dt / Mathf.Max(timeConstant, 1e-4f)));

    void Update()
    {
        if (pending != null && pending.IsCompleted) FinishSetup();
        if (rig == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        dt = Mathf.Min(dt, 0.1f);

        if (Time.time >= stateEnd) EnterState(state == State.Walk ? State.Rest : State.Walk);

        Steer(dt);
        Gait(dt);
        Place();
        PoseBody(dt);
    }

    void Steer(float dt)
    {
        float L = bodyLength;
        float margin = edgeMargin * L;
        Vector3 pos = anchorWorld;
        Vector3 to = target - pos;
        to.y = 0f;

        if (state == State.Walk && to.magnitude < 0.6f * L)
        {
            if (Rand01() < restChance) EnterState(State.Rest);
            else PickTarget();
            to = target - pos;
            to.y = 0f;
        }

        float goalSpeed = 0f, wantRate = 0f;
        if (state == State.Walk)
        {
            Vector3 desired = to.sqrMagnitude > 1e-6f ? to.normalized : heading;

            // Keep away from the others.
            float space = personalSpace * L;
            foreach (var other in All)
            {
                if (other == this || other.rig == null) continue;
                Vector3 d = pos - other.anchorWorld;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist > 1e-3f && dist < space) desired += d / dist * (1f - dist / space) * 2f;
            }

            // Keep away from the edges, the water and the obstacles, and look ahead for them.
            float c = zone.Clear(pos);
            if (c < margin * 2f) desired += zone.Away(pos) * (1f - c / (margin * 2f)) * 3f;
            Vector3 ahead = pos + heading * (0.9f * L);
            float ca = zone.Clear(ahead);
            if (ca < margin * 1.5f)
            {
                desired += zone.Away(ahead) * (1f - ca / (margin * 1.5f)) * 2.5f;
                if (!zone.PathClear(pos, target, margin)) PickTarget();
            }
            desired.y = 0f;
            if (desired.sqrMagnitude < 1e-6f) desired = heading;
            desired.Normalize();

            // Big turns are made slowly, almost on the spot, the way a crocodile pivots on its legs.
            float angle = Vector3.SignedAngle(heading, desired, Vector3.up);
            goalSpeed = walkSpeed * Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(1f - (Mathf.Abs(angle) - 30f) / 70f));
            wantRate = Mathf.Clamp(angle * 1.2f, -turnRate, turnRate);
        }

        // Quick to start, slow to settle, never a jolt.
        speed = Ease(speed, goalSpeed, goalSpeed > speed ? 0.9f : 0.5f, dt);
        yawRate = Ease(yawRate, wantRate, 0.45f, dt);
        yaw += yawRate * dt;
        heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

        Vector3 step = heading * (speed * L * dt);
        // Never step further out of the zone once at its edge.
        if (zone.Clear(pos + step) < margin * 0.5f)
        {
            Vector3 away = zone.Away(pos);
            float into = Vector3.Dot(step, away);
            if (into < 0f) step -= away * into;
        }
        anchorWorld += step;
    }

    void Gait(float dt)
    {
        float L = rig.length;
        // Travel that drives the legs: walking, and pivoting on the spot.
        float drive = speed * L + Mathf.Abs(yawRate) * Mathf.Deg2Rad * 0.3f * L;
        float reference = walkSpeed * L;
        float goalStride = Mathf.Sqrt(Mathf.Clamp01(drive / Mathf.Max(reference, 1e-5f)));
        stride = Ease(stride, goalStride, 0.25f, dt);
        // Body travel in one step cycle, for feet that stay put on the ground while they push.
        float travel = 2f * rig.reach * Mathf.Sin(strideAngle * stride * Mathf.Deg2Rad) / dutyFactor;
        float freq = travel > 1e-5f ? Mathf.Min(drive / travel, 1.6f) : 0f;
        gaitPhase = Mathf.Repeat(gaitPhase + freq * dt, 1f);

        // Body sway: with the steps when walking, slow and small when resting.
        float walking = Mathf.Clamp01(stride);
        swayAmp = Ease(swayAmp, Mathf.Lerp(0.012f, tailSway, walking), 0.8f, dt);
        swayPhase = Mathf.Repeat(swayPhase + 2f * Mathf.PI * Mathf.Lerp(0.12f, freq, walking) * dt, 2f * Mathf.PI);
        bank = Mathf.Clamp(-yawRate * 0.1f, -4f, 4f) + 2f * walking * Mathf.Sin(2f * Mathf.PI * gaitPhase);
        bob = 0.004f * walking * Mathf.Sin(4f * Mathf.PI * gaitPhase);
    }

    /// <summary>Puts the root on the ground, along its slope.</summary>
    void Place()
    {
        float L = bodyLength;
        float h = zone.Height(anchorWorld);
        if (!float.IsNaN(h)) anchorWorld.y = h;
        Vector3 n = zone.Normal(anchorWorld, L * 0.3f);
        groundNormal = Vector3.Slerp(groundNormal, n, 1f - Mathf.Exp(-Time.deltaTime / 0.3f)).normalized;

        Vector3 fwd = Vector3.ProjectOnPlane(heading, groundNormal);
        if (fwd.sqrMagnitude < 1e-6f) fwd = heading;
        Quaternion modelToTravel = Quaternion.Inverse(Quaternion.LookRotation(rig.forward, rig.up));
        transform.rotation = Quaternion.LookRotation(fwd.normalized, groundNormal) * Quaternion.Euler(0f, 0f, bank) * modelToTravel;

        float scale = Mathf.Abs(transform.lossyScale.x);
        float clearance = (rig.height[rig.anchor] - rig.minUp) * scale + bob * L;
        Vector3 anchorOffset = transform.TransformPoint(SpinePoint(rig, rig.anchor)) - transform.position;
        transform.position = anchorWorld + groundNormal * clearance - anchorOffset;
    }

    void PoseBody(float dt)
    {
        float L = rig.length;
        float ds = L / (Samples - 1);
        float sa = rig.anchor * ds;
        float t = Time.time + noiseSeed;
        float walking = Mathf.Clamp01(stride);

        // Head looks around, much more when resting.
        float lookDeg = Mathf.Lerp(18f, 5f, walking);
        float look = (Mathf.PerlinNoise(t * 0.1f, 0.3f) - 0.5f) * 2f * lookDeg * Mathf.Deg2Rad;
        float lookTan = Mathf.Tan(look);
        // Resting, it now and then raises its head a little.
        float headUp = (1f - walking) * Mathf.SmoothStep(0f, 1f, Mathf.PerlinNoise(t * 0.07f, 4.1f) * 1.6f - 0.6f) * 0.025f * L;

        // Path curve the body follows when turning.
        float curvature = Mathf.Abs(speed) > 1e-4f
            ? yawRate * Mathf.Deg2Rad / (Mathf.Max(speed, walkSpeed * 0.5f) * L)
            : 0f;
        curvature = Mathf.Clamp(curvature, -1.2f / L, 1.2f / L);

        // Lateral offsets wanted along the body (+ = right), on a straight body along forward.
        for (int j = 0; j < Samples; j++)
        {
            float s = j * ds;
            float u = s / L;
            float tail = Mathf.Clamp01((u - 0.2f) / 0.8f);
            float env = 0.12f + 0.88f * Mathf.Pow(tail, 1.5f);
            float y = swayAmp * L * env * Mathf.Sin(2f * Mathf.PI * 0.55f * u - swayPhase);
            float d = s - sa;
            if (d > 0f) y += 0.5f * curvature * d * d;           // the tail follows the path behind
            if (s < sa)
                y -= lookTan * (sa - s) * Mathf.SmoothStep(0f, 1f, (sa - s) / sa);
            work[j] = new Vector3(-d, y, 0f);         // x: ahead of the anchor, y: to the right
        }

        // Keep every segment its length, walking out from the anchor.
        int ja = rig.anchor;
        posed[ja] = work[ja];
        for (int j = ja + 1; j < Samples; j++)
            posed[j] = posed[j - 1] + (work[j] - posed[j - 1]).normalized * ds;
        for (int j = ja - 1; j >= 0; j--)
            posed[j] = posed[j + 1] + (work[j] - posed[j + 1]).normalized * ds;

        Vector3 anchorFlat = SpinePoint(rig, ja) - rig.up * rig.height[ja];
        float blend = Mathf.SmoothStep(0f, 1f, (Time.time - startTime) / 1.5f);
        float scale = Mathf.Abs(transform.lossyScale.x);

        // Breathing swells the chest a little.
        float breath = 1f + (Mathf.Lerp(0.018f, 0.008f, walking)) * Mathf.Sin(t * 2f * Mathf.PI * Mathf.Lerp(0.22f, 0.35f, walking));

        int nb = rig.boneS.Length;
        for (int b = 0; b < nb; b++)
        {
            float x = rig.boneS[b] / ds;
            int k = Mathf.Clamp((int)x, 0, Samples - 2);
            float f = x - k;
            Vector3 p = Vector3.Lerp(posed[k], posed[k + 1], f);
            int k0 = Mathf.Max(k - 1, 0), k1 = Mathf.Min(k + 2, Samples - 1);
            Vector3 tan = posed[k0] - posed[k1];      // toward the head
            float h = Mathf.Lerp(rig.height[k], rig.height[k + 1], f);
            float u = rig.boneS[b] / L;
            if (u < 0.2f) h += headUp * (1f - u / 0.2f);
            Vector3 pos = anchorFlat + rig.forward * p.x + rig.right * p.y + rig.up * h;

            // Follow the bumps of the ground under this part of the body.
            Vector3 wp = transform.TransformPoint(pos);
            float g = zone.Height(wp);
            float want = 0f;
            if (!float.IsNaN(g))
            {
                Vector3 n = groundNormal;
                float planeY = anchorWorld.y - (n.x * (wp.x - anchorWorld.x) + n.z * (wp.z - anchorWorld.z)) / Mathf.Max(n.y, 0.2f);
                want = Mathf.Clamp(g - planeY, -0.12f * bodyLength, 0.12f * bodyLength) * n.y;
            }
            drape[b] = Ease(drape[b], want, 0.12f, dt);
            pos += rig.up * (drape[b] / Mathf.Max(scale, 1e-6f));

            Vector3 fwd = rig.forward * tan.x + rig.right * tan.y;
            Quaternion rot = Quaternion.LookRotation(fwd.sqrMagnitude > 1e-12f ? fwd : rig.forward, rig.up);
            bones[b].SetLocalPositionAndRotation(Vector3.Lerp(rig.restPos[b], pos, blend),
                                                 Quaternion.Slerp(rig.restRot[b], rot, blend));
            float chest = Mathf.Clamp01(1f - Mathf.Abs(u - 0.38f) / 0.16f);
            float sw = Mathf.Lerp(1f, breath, chest * blend);
            bones[b].localScale = new Vector3(sw, sw, 1f);
        }

        // Legs: lateral-sequence walk, left hind, left fore, right hind, right fore.
        for (int i = 0; i < rig.legs.Length; i++)
        {
            var leg = rig.legs[i];
            var parent = bones[leg.parentBone];
            Quaternion restRot = rig.restRot[leg.parentBone];
            Vector3 offset = Quaternion.Inverse(restRot) * (leg.hip - rig.restPos[leg.parentBone]);

            float offsetPhase = (leg.side < 0f ? 0f : 0.5f) + (leg.hind ? 0f : 0.25f);
            float ph = Mathf.Repeat(gaitPhase + offsetPhase, 1f);
            float swing, lift;
            if (ph < dutyFactor)
            {
                swing = Mathf.Lerp(1f, -1f, ph / dutyFactor);                  // planted, pushing back
                lift = 0f;
            }
            else
            {
                float s = (ph - dutyFactor) / (1f - dutyFactor);
                swing = Mathf.Lerp(-1f, 1f, s * s * (3f - 2f * s));           // in the air, reaching forward
                lift = Mathf.Sin(Mathf.PI * s);
            }
            float swingDeg = swing * strideAngle * stride * (leg.hind ? 1.05f : 0.9f);
            float liftDeg = lift * stepLift * stride * (leg.hind ? 1f : 1.15f);
            Quaternion legRot = Quaternion.AngleAxis(-leg.side * swingDeg * blend, Vector3.up)
                                * Quaternion.AngleAxis(leg.side * liftDeg * blend, Vector3.forward)
                                * Quaternion.Slerp(Quaternion.identity, leg.stand, blend);
            bones[rig.boneS.Length + i].SetLocalPositionAndRotation(
                parent.localPosition + parent.localRotation * offset, parent.localRotation * legRot);
        }
    }

    static Vector3 SpinePoint(Rig r, int j) => r.a1 * r.plane[j].x + r.a2 * r.plane[j].y + r.up * r.height[j];

    // ---------------------------------------------------------------- placing in the Editor

    /// <summary>
    /// Puts this alligator on the ground, inside the zone, away from the edges, the obstacles and
    /// the other alligators. Works in the Editor (the right-click menu of the component).
    /// </summary>
    [ContextMenu("Place On Ground")]
    public void PlaceOnGround()
    {
        var z = Zone.Get(this, Application.isPlaying);
        if (z == null) { Debug.LogWarning("AlligatorWalk: set Ground first.", this); return; }
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        float L = Mathf.Max(b.size.x, b.size.z);
        float margin = edgeMargin * L;
        var others = new List<Vector3>();
        foreach (var o in FindObjectsByType<AlligatorWalk>())
        {
            if (o == this) continue;
            var ors = o.GetComponentsInChildren<Renderer>();
            if (ors.Length == 0) continue;
            Bounds ob = ors[0].bounds;
            foreach (var r in ors) ob.Encapsulate(r.bounds);
            others.Add(ob.center);
        }
        bool Free(Vector3 q)
        {
            foreach (var o in others)
                if (new Vector2(o.x - q.x, o.z - q.z).sqrMagnitude < (personalSpace * L) * (personalSpace * L)) return false;
            return true;
        }
        Vector3 c = b.center;
        if (!z.InRegion(c, margin * 1.2f) || !Free(c))
            if (!z.Nearest(c, margin * 1.5f, Free, out c)) return;
        float g = z.Height(c);
        if (float.IsNaN(g)) return;
        transform.position += new Vector3(c.x - b.center.x, g - b.min.y, c.z - b.center.z);
    }

    // ---------------------------------------------------------------- building the rig

    static Rig BuildRig(MeshData[] meshes, Matrix4x4[] partToRoot, Vector3 up, int spineBones)
    {
        var rig = new Rig { up = up };
        rig.a1 = Vector3.Cross(up, Mathf.Abs(up.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
        rig.a2 = Vector3.Cross(up, rig.a1).normalized;
        Vector3 a1 = rig.a1, a2 = rig.a2;

        // Every vertex in root space.
        var verts = new Vector3[meshes.Length][];
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        rig.minUp = float.MaxValue;
        for (int p = 0; p < meshes.Length; p++)
        {
            var v = (Vector3[])meshes[p].vertices.Clone();
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = partToRoot[p].MultiplyPoint3x4(v[i]);
                rig.minUp = Mathf.Min(rig.minUp, Vector3.Dot(v[i], up));
                float x = Vector3.Dot(v[i], a1), y = Vector3.Dot(v[i], a2);
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (y < minY) minY = y; if (y > maxY) maxY = y;
            }
            verts[p] = v;
        }

        // Silhouette seen from above, on a grid.
        const int G = 150, Pad = 4;
        float span = Mathf.Max(maxX - minX, maxY - minY, 1e-6f);
        float cell = span / (G - 2 * Pad);
        int nx = Mathf.CeilToInt((maxX - minX) / cell) + 2 * Pad + 1;
        int ny = Mathf.CeilToInt((maxY - minY) / cell) + 2 * Pad + 1;
        float ox = minX - Pad * cell, oy = minY - Pad * cell;
        int n = nx * ny;
        var occ = new bool[n];
        var hMin = new float[n];
        var hMax = new float[n];
        for (int i = 0; i < n; i++) { hMin[i] = float.MaxValue; hMax[i] = float.MinValue; }

        for (int p = 0; p < meshes.Length; p++)
        {
            var v = verts[p];
            var gx = new float[v.Length];
            var gy = new float[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                gx[i] = (Vector3.Dot(v[i], a1) - ox) / cell;
                gy[i] = (Vector3.Dot(v[i], a2) - oy) / cell;
                int c = (int)gy[i] * nx + (int)gx[i];
                occ[c] = true;
                float h = Vector3.Dot(v[i], up);
                if (h < hMin[c]) hMin[c] = h;
                if (h > hMax[c]) hMax[c] = h;
            }
            var tris = meshes[p].triangles;
            for (int t = 0; t < tris.Length; t += 3)
            {
                float x0 = gx[tris[t]], y0 = gy[tris[t]], x1 = gx[tris[t + 1]], y1 = gy[tris[t + 1]], x2 = gx[tris[t + 2]], y2 = gy[tris[t + 2]];
                float area2 = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                if (Mathf.Abs(area2) < 1e-9f) continue;
                int ix0 = (int)Mathf.Min(x0, Mathf.Min(x1, x2)), ix1 = (int)Mathf.Max(x0, Mathf.Max(x1, x2));
                int iy0 = (int)Mathf.Min(y0, Mathf.Min(y1, y2)), iy1 = (int)Mathf.Max(y0, Mathf.Max(y1, y2));
                for (int cy = iy0; cy <= iy1; cy++)
                    for (int cx = ix0; cx <= ix1; cx++)
                    {
                        float px = cx + 0.5f, py = cy + 0.5f;
                        float w0 = (x1 - px) * (y2 - py) - (x2 - px) * (y1 - py);
                        float w1 = (x2 - px) * (y0 - py) - (x0 - px) * (y2 - py);
                        float w2 = (x0 - px) * (y1 - py) - (x1 - px) * (y0 - py);
                        if ((w0 >= 0f && w1 >= 0f && w2 >= 0f) || (w0 <= 0f && w1 <= 0f && w2 <= 0f))
                            occ[cy * nx + cx] = true;
                    }
            }
        }

        // Close small gaps, then keep the biggest piece.
        occ = Morph(Morph(occ, nx, ny, true), nx, ny, false);
        KeepLargest(occ, nx, ny);

        // Distance to the outline (chamfer).
        var dist = new float[n];
        for (int i = 0; i < n; i++) dist[i] = occ[i] ? 1e9f : 0f;
        const float Diag = 1.41421f;
        for (int y = 1; y < ny - 1; y++)
            for (int x = 1; x < nx - 1; x++)
            {
                int i = y * nx + x;
                if (!occ[i]) continue;
                dist[i] = Mathf.Min(dist[i], Mathf.Min(Mathf.Min(dist[i - 1] + 1f, dist[i - nx] + 1f), Mathf.Min(dist[i - nx - 1] + Diag, dist[i - nx + 1] + Diag)));
            }
        for (int y = ny - 2; y >= 1; y--)
            for (int x = nx - 2; x >= 1; x--)
            {
                int i = y * nx + x;
                if (!occ[i]) continue;
                dist[i] = Mathf.Min(dist[i], Mathf.Min(Mathf.Min(dist[i + 1] + 1f, dist[i + nx] + 1f), Mathf.Min(dist[i + nx + 1] + Diag, dist[i + nx - 1] + Diag)));
            }

        int centre = 0;
        for (int i = 1; i < n; i++) if (dist[i] > dist[centre]) centre = i;
        if (dist[centre] < 1f) return null;

        // The two ends of the body: farthest from the centre, then farthest from that (snout and tail tip).
        int endA = ArgMax(Geodesic(occ, dist, nx, ny, centre, false, out _));
        var fromA = Geodesic(occ, dist, nx, ny, endA, false, out _);
        int endB = ArgMax(fromA);
        // Spine: the path between them that keeps to the middle of the body.
        Geodesic(occ, dist, nx, ny, endA, true, out var prev);
        var path = new List<Vector2>();
        var pathCells = new List<int>();
        for (int c = endB; c >= 0; c = prev[c])
        {
            pathCells.Add(c);
            path.Add(new Vector2(ox + (c % nx + 0.5f) * cell, oy + (c / nx + 0.5f) * cell));
            if (c == endA) break;
        }
        if (path.Count < 8) return null;

        // Head end: the wider of the two ends.
        float WidthNear(bool fromStart)
        {
            float sum = 0f; int cnt = 0;
            int a = Mathf.RoundToInt(pathCells.Count * 0.08f), b = Mathf.RoundToInt(pathCells.Count * 0.2f);
            for (int i = a; i <= b; i++) { sum += dist[pathCells[fromStart ? i : pathCells.Count - 1 - i]]; cnt++; }
            return sum / Mathf.Max(cnt, 1);
        }
        if (WidthNear(false) > WidthNear(true)) { path.Reverse(); pathCells.Reverse(); }

        // Smooth the stair steps of the grid, then resample evenly.
        int win = Mathf.Max(1, path.Count / 30);
        for (int pass = 0; pass < 3; pass++)
        {
            var sm = new Vector2[path.Count];
            for (int i = 0; i < path.Count; i++)
            {
                if (i == 0 || i == path.Count - 1) { sm[i] = path[i]; continue; }
                int w = Mathf.Min(win, Mathf.Min(i, path.Count - 1 - i));
                Vector2 s = Vector2.zero;
                for (int k = -w; k <= w; k++) s += path[i + k];
                sm[i] = s / (2 * w + 1);
            }
            path = new List<Vector2>(sm);
        }
        var cum = new float[path.Count];
        for (int i = 1; i < path.Count; i++) cum[i] = cum[i - 1] + Vector2.Distance(path[i], path[i - 1]);
        float L = cum[path.Count - 1];
        if (L <= cell * 4f) return null;
        rig.length = L;
        rig.plane = new Vector2[Samples];
        for (int j = 0, k = 0; j < Samples; j++)
        {
            float s = L * j / (Samples - 1);
            while (k < path.Count - 2 && cum[k + 1] < s) k++;
            float f = Mathf.Clamp01((s - cum[k]) / Mathf.Max(cum[k + 1] - cum[k], 1e-9f));
            rig.plane[j] = Vector2.Lerp(path[k], path[k + 1], f);
        }

        // Half width and height of the body along the spine.
        int Cell(Vector2 q) => Mathf.Clamp((int)((q.y - oy) / cell), 0, ny - 1) * nx + Mathf.Clamp((int)((q.x - ox) / cell), 0, nx - 1);
        var radius = new float[Samples];
        rig.height = new float[Samples];
        for (int j = 0; j < Samples; j++)
        {
            int c = Cell(rig.plane[j]);
            radius[j] = Mathf.Max(dist[c], 1f) * cell;
            int r = Mathf.Max(1, Mathf.RoundToInt(dist[c] * 0.6f));
            int cx = c % nx, cy = c / nx;
            float sum = 0f; int cnt = 0;
            for (int grow = 0; cnt == 0 && grow < 20; grow++, r++)
                for (int y = Mathf.Max(cy - r, 0); y <= Mathf.Min(cy + r, ny - 1); y++)
                    for (int x = Mathf.Max(cx - r, 0); x <= Mathf.Min(cx + r, nx - 1); x++)
                    {
                        int i = y * nx + x;
                        if (hMax[i] < hMin[i]) continue;
                        sum += 0.5f * (hMin[i] + hMax[i]); cnt++;
                    }
            rig.height[j] = cnt > 0 ? sum / cnt : 0f;
        }
        int rw = Mathf.Max(1, Mathf.RoundToInt(Samples * 0.04f));
        var rMin = new float[Samples];
        for (int j = 0; j < Samples; j++)
        {
            float sum = 0f; int cnt = 0;
            for (int k = Mathf.Max(0, j - rw); k <= Mathf.Min(Samples - 1, j + rw); k++) { sum += radius[k]; cnt++; }
            rMin[j] = sum / cnt;
        }
        radius = rMin;
        for (int pass = 0; pass < 3; pass++)
        {
            var h2 = (float[])rig.height.Clone();
            for (int j = 1; j < Samples - 1; j++) rig.height[j] = (h2[j - 1] + 2f * h2[j] + h2[j + 1]) * 0.25f;
        }

        // Directions in root space.
        Vector3 To3(Vector2 q) => a1 * q.x + a2 * q.y;
        rig.anchor = Mathf.RoundToInt((Samples - 1) * 0.3f);
        rig.forward = To3(rig.plane[0] - rig.plane[rig.anchor]).normalized;
        rig.right = Vector3.Cross(up, rig.forward).normalized;

        Vector3 TangentAt(float s)   // toward the head, horizontal
        {
            float x = Mathf.Clamp(s / L * (Samples - 1), 0f, Samples - 1);
            int k = Mathf.Clamp((int)x, 0, Samples - 2);
            int k0 = Mathf.Max(k - 1, 0), k1 = Mathf.Min(k + 2, Samples - 1);
            return To3(rig.plane[k0] - rig.plane[k1]).normalized;
        }
        Vector3 PointAt(float s)
        {
            float x = Mathf.Clamp(s / L * (Samples - 1), 0f, Samples - 1);
            int k = Mathf.Clamp((int)x, 0, Samples - 2);
            float f = x - k;
            return To3(Vector2.Lerp(rig.plane[k], rig.plane[k + 1], f)) + up * Mathf.Lerp(rig.height[k], rig.height[k + 1], f);
        }

        // Spine bones.
        int nb = Mathf.Max(spineBones, 4);
        rig.boneS = new float[nb];
        rig.restPos = new Vector3[nb];
        rig.restRot = new Quaternion[nb];
        for (int b = 0; b < nb; b++)
        {
            float s = L * b / (nb - 1);
            rig.boneS[b] = s;
            rig.restPos[b] = PointAt(s);
            rig.restRot[b] = Quaternion.LookRotation(TangentAt(s), up);
        }

        // Where each vertex sits along the spine, and how far to the side.
        var segDir = new Vector2[Samples - 1];
        var segLen = new float[Samples - 1];
        for (int k = 0; k < Samples - 1; k++)
        {
            Vector2 d = rig.plane[k + 1] - rig.plane[k];
            segLen[k] = d.magnitude;
            segDir[k] = segLen[k] > 1e-12f ? d / segLen[k] : Vector2.right;
        }
        float ds = L / (Samples - 1);
        // Right in plane coordinates: right = cross(up, forward), forward = -segDir.
        Vector2 RightOf(Vector2 dirToTail)
        {
            Vector3 r3 = Vector3.Cross(up, -To3(dirToTail));
            return new Vector2(Vector3.Dot(r3, a1), Vector3.Dot(r3, a2));
        }
        var segRight = new Vector2[Samples - 1];
        for (int k = 0; k < Samples - 1; k++) segRight[k] = RightOf(segDir[k]);

        float RadiusAt(float s) => radius[Mathf.Clamp(Mathf.RoundToInt(s / L * (Samples - 1)), 0, Samples - 1)];
        int SegAt(float s) => Mathf.Clamp((int)(s / ds), 0, Samples - 2);

        // The body: vertices within the body's half width of the spine (seen from above) take the
        // nearest spine point. The rest (legs, and anything else sticking out) take the spine point
        // where they join the body, found by walking over the mesh surface. Walking the surface,
        // rather than taking the nearest point in space, keeps neighbouring vertices together
        // even where a leg lies close to another part of the body (a curled tail, the head).
        var vs = new float[meshes.Length][];
        var vleg = new float[meshes.Length][];
        var vcore = new bool[meshes.Length][];
        var vdeep = new bool[meshes.Length][];
        for (int p = 0; p < meshes.Length; p++)
        {
            var v = verts[p];
            vs[p] = new float[v.Length];
            vleg[p] = new float[v.Length];
            vcore[p] = new bool[v.Length];
            vdeep[p] = new bool[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var q = new Vector2(Vector3.Dot(v[i], a1), Vector3.Dot(v[i], a2));
                float best = float.MaxValue, bestS = 0f;
                for (int k = 0; k < Samples - 1; k++)
                {
                    Vector2 rel = q - rig.plane[k];
                    float t = Mathf.Clamp(Vector2.Dot(rel, segDir[k]), 0f, segLen[k]);
                    Vector2 off = rel - segDir[k] * t;
                    float d2 = off.sqrMagnitude;
                    if (d2 < best) { best = d2; bestS = k * ds + t / Mathf.Max(segLen[k], 1e-12f) * ds; }
                }
                vs[p][i] = bestS;
                vcore[p][i] = Mathf.Sqrt(best) <= RadiusAt(bestS) * 1.2f;
                vdeep[p][i] = Mathf.Sqrt(best) <= RadiusAt(bestS) * 0.6f;
            }
        }

        // Weld vertices split at UV seams (and across parts), and link them by the triangles.
        float weldEps = L * 2e-4f;
        var weldIds = new Dictionary<Vector3Int, int>();
        var nodeOf = new int[meshes.Length][];
        var nodePos = new List<Vector3>();
        var nodeCore = new List<bool>();
        var nodeDeep = new List<bool>();
        var nodeS = new List<float>();
        for (int p = 0; p < meshes.Length; p++)
        {
            nodeOf[p] = new int[verts[p].Length];
            for (int i = 0; i < verts[p].Length; i++)
            {
                Vector3 v = verts[p][i];
                var k = new Vector3Int(Mathf.RoundToInt(v.x / weldEps), Mathf.RoundToInt(v.y / weldEps), Mathf.RoundToInt(v.z / weldEps));
                if (!weldIds.TryGetValue(k, out int id))
                {
                    id = nodePos.Count;
                    weldIds[k] = id;
                    nodePos.Add(v);
                    nodeCore.Add(false);
                    nodeDeep.Add(false);
                    nodeS.Add(vs[p][i]);
                }
                if (vcore[p][i] && !nodeCore[id]) { nodeCore[id] = true; nodeS[id] = vs[p][i]; }
                if (vdeep[p][i]) nodeDeep[id] = true;
                nodeOf[p][i] = id;
            }
        }
        int nodes = nodePos.Count;
        var degree = new int[nodes + 1];
        for (int p = 0; p < meshes.Length; p++)
        {
            var tris = meshes[p].triangles;
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int na = nodeOf[p][tris[t + e]], nb2 = nodeOf[p][tris[t + (e + 1) % 3]];
                    if (na == nb2) continue;
                    degree[na]++; degree[nb2]++;
                }
        }
        var first = new int[nodes + 1];
        for (int i = 0; i < nodes; i++) first[i + 1] = first[i] + degree[i];
        var adj = new int[first[nodes]];
        var fill = (int[])first.Clone();
        for (int p = 0; p < meshes.Length; p++)
        {
            var tris = meshes[p].triangles;
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int na = nodeOf[p][tris[t + e]], nb2 = nodeOf[p][tris[t + (e + 1) % 3]];
                    if (na == nb2) continue;
                    adj[fill[na]++] = nb2; adj[fill[nb2]++] = na;
                }
        }

        // Distance over the surface from the seeds, and the spine point it was reached from.
        var reach = new float[nodes];
        var inherit = new float[nodes];
        void Propagate(List<bool> seeds)
        {
            var queue = new Heap();
            for (int i = 0; i < nodes; i++)
            {
                reach[i] = float.MaxValue;
                if (seeds[i]) { reach[i] = 0f; inherit[i] = nodeS[i]; queue.Push(0f, i); }
            }
            while (queue.TryPop(out float key, out int c))
            {
                if (key > reach[c]) continue;
                for (int e = first[c]; e < first[c + 1]; e++)
                {
                    int o = adj[e];
                    float nd = reach[c] + Vector3.Distance(nodePos[c], nodePos[o]);
                    if (nd >= reach[o]) continue;
                    reach[o] = nd;
                    inherit[o] = inherit[c];
                    queue.Push(nd, o);
                }
            }
        }

        // A vertex close to the spine from above is not always body: in a curled pose a foot can lie
        // next to the tail. Walking the surface from the middle of the body tells them apart: a
        // real body vertex is reached from about the same place along the spine.
        Propagate(nodeDeep);
        for (int i = 0; i < nodes; i++)
            if (nodeCore[i] && !nodeDeep[i] && reach[i] < float.MaxValue && Mathf.Abs(inherit[i] - nodeS[i]) > 0.08f * L)
                nodeCore[i] = false;
        for (int p = 0; p < meshes.Length; p++)
            for (int i = 0; i < verts[p].Length; i++)
                vcore[p][i] = nodeCore[nodeOf[p][i]];
        Propagate(nodeCore);

        // Everything that is not body takes the spine point where it joins the body.
        for (int p = 0; p < meshes.Length; p++)
            for (int i = 0; i < verts[p].Length; i++)
            {
                int node = nodeOf[p][i];
                if (!vcore[p][i] && reach[node] < float.MaxValue) vs[p][i] = inherit[node];
            }

        // Pieces sticking out of the body: connected groups of non-body vertices. The legs are the
        // biggest ones along the trunk; smaller bumps (a wide jaw, a full belly) stay with the spine.
        var comp = new int[nodes];
        for (int i = 0; i < nodes; i++) comp[i] = -1;
        var pieces = new List<List<int>>();
        var stack = new Stack<int>();
        for (int i = 0; i < nodes; i++)
        {
            if (nodeCore[i] || reach[i] == float.MaxValue || comp[i] >= 0) continue;
            var list = new List<int>();
            int id = pieces.Count;
            comp[i] = id;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                list.Add(c);
                for (int e = first[c]; e < first[c + 1]; e++)
                {
                    int o = adj[e];
                    if (!nodeCore[o] && reach[o] < float.MaxValue && comp[o] < 0) { comp[o] = id; stack.Push(o); }
                }
            }
            pieces.Add(list);
        }

        bool IsLeg(List<int> piece)
        {
            if (piece.Count < 20) return false;
            float far = 0f, sSum = 0f;
            foreach (int nd in piece) { far = Mathf.Max(far, reach[nd]); sSum += inherit[nd]; }
            float sAvg = sSum / piece.Count;
            return far >= 0.012f * L && sAvg > 0.1f * L && sAvg < 0.65f * L;
        }

        // A piece holding two legs (joined along the flank) is split along the body.
        var legNodes = new List<List<int>>();
        foreach (var piece in pieces)
        {
            if (!IsLeg(piece)) continue;
            float minS = float.MaxValue, maxS = float.MinValue;
            foreach (int nd in piece) { minS = Mathf.Min(minS, inherit[nd]); maxS = Mathf.Max(maxS, inherit[nd]); }
            if (maxS - minS <= 0.18f * L) { legNodes.Add(piece); continue; }
            float c0 = minS, c1 = maxS;
            for (int iter = 0; iter < 12; iter++)
            {
                float s0 = 0f, s1 = 0f; int n0 = 0, n1 = 0;
                float mid = 0.5f * (c0 + c1);
                foreach (int nd in piece) { if (inherit[nd] < mid) { s0 += inherit[nd]; n0++; } else { s1 += inherit[nd]; n1++; } }
                if (n0 > 0) c0 = s0 / n0;
                if (n1 > 0) c1 = s1 / n1;
            }
            float split = 0.5f * (c0 + c1);
            var front = piece.FindAll(nd => inherit[nd] < split);
            var back = piece.FindAll(nd => inherit[nd] >= split);
            if (IsLeg(front)) legNodes.Add(front);
            if (IsLeg(back)) legNodes.Add(back);
        }
        legNodes.Sort((x, y) => y.Count.CompareTo(x.Count));
        if (legNodes.Count > 4) legNodes.RemoveRange(4, legNodes.Count - 4);

        // Each leg turns about its hip: the ring where it joins the body.
        var nodeLeg = new int[nodes];
        var nodeLegW = new float[nodes];
        for (int i = 0; i < nodes; i++) nodeLeg[i] = -1;
        var legs = new List<Leg>();
        var hipS = new List<float>();
        var restDirs = new List<Vector3>();
        foreach (var leg in legNodes)
        {
            float far = 0f;
            foreach (int nd in leg) far = Mathf.Max(far, reach[nd]);
            Vector3 ring = Vector3.zero, tip = Vector3.zero;
            float ringS = 0f;
            int ringN = 0, tipN = 0;
            foreach (int nd in leg)
            {
                if (reach[nd] <= far * 0.12f) { ring += nodePos[nd]; ringS += inherit[nd]; ringN++; }
                if (reach[nd] >= far * 0.7f) { tip += nodePos[nd]; tipN++; }
            }
            if (ringN == 0 || tipN == 0) continue;
            Vector3 hip = ring / ringN;
            float s = ringS / ringN;
            tip /= tipN;
            int k = SegAt(s);
            Vector2 onSpine = Vector2.Lerp(rig.plane[k], rig.plane[k + 1], Mathf.Clamp01(s / ds - k));
            var hip2 = new Vector2(Vector3.Dot(hip, a1), Vector3.Dot(hip, a2));
            float side = Vector2.Dot(hip2 - onSpine, segRight[k]) >= 0f ? 1f : -1f;

            int parent = Mathf.Clamp(Mathf.RoundToInt(s / L * (nb - 1)), 0, nb - 1);
            int index = legs.Count;
            legs.Add(new Leg { parentBone = parent, hip = hip, side = side, stand = Quaternion.identity });
            hipS.Add(s);
            restDirs.Add(Vector3.ProjectOnPlane(tip - hip, up));
            foreach (int nd in leg)
            {
                nodeLeg[nd] = index;
                nodeLegW[nd] = Smooth01(reach[nd] / (far * 0.35f));
            }
        }
        if (legs.Count > 1)
        {
            float mid = 0.5f * (Mathf.Min(hipS.ToArray()) + Mathf.Max(hipS.ToArray()));
            for (int l = 0; l < legs.Count; l++) legs[l].hind = hipS[l] > mid;
        }
        // Neutral stance: legs out to the side, the fore feet a little ahead of the shoulders.
        float reachSum = 0f;
        for (int l = 0; l < legs.Count; l++)
        {
            Vector3 fwd = TangentAt(hipS[l]);
            Vector3 outward = Vector3.Cross(up, fwd).normalized * legs[l].side;
            float ahead = (legs[l].hind ? -4f : 16f) * Mathf.Deg2Rad;
            Vector3 stance = (outward * Mathf.Cos(ahead) + fwd * Mathf.Sin(ahead)).normalized;
            Vector3 restDir = restDirs[l];
            float angle = restDir.sqrMagnitude > 1e-12f ? Vector3.SignedAngle(restDir, stance, up) : 0f;
            angle = Mathf.Clamp(angle, -150f, 150f);
            Quaternion pr = rig.restRot[legs[l].parentBone];
            legs[l].stand = Quaternion.Inverse(pr) * Quaternion.AngleAxis(angle, up) * pr;
            reachSum += restDir.magnitude;
        }
        rig.reach = legs.Count > 0 ? reachSum / legs.Count : L * 0.1f;
        if (rig.reach < L * 0.03f) rig.reach = L * 0.03f;
        rig.legs = legs.ToArray();
        var legOf = new int[meshes.Length][];
        for (int p = 0; p < meshes.Length; p++)
        {
            legOf[p] = new int[verts[p].Length];
            for (int i = 0; i < legOf[p].Length; i++)
            {
                int node = nodeOf[p][i];
                legOf[p][i] = vcore[p][i] ? -1 : nodeLeg[node];
                vleg[p][i] = legOf[p][i] >= 0 ? nodeLegW[node] : 0f;
            }
        }

        // Skinned copies of the meshes.
        int boneCount = nb + rig.legs.Length;
        var restMatrices = new Matrix4x4[boneCount];
        for (int b = 0; b < nb; b++) restMatrices[b] = Matrix4x4.TRS(rig.restPos[b], rig.restRot[b], Vector3.one);
        for (int l = 0; l < rig.legs.Length; l++)
            restMatrices[nb + l] = Matrix4x4.TRS(rig.legs[l].hip, rig.restRot[rig.legs[l].parentBone], Vector3.one);

        rig.weights = new BoneWeight[meshes.Length][];
        rig.bindposes = new Matrix4x4[meshes.Length][];
        for (int p = 0; p < meshes.Length; p++)
        {
            int count = verts[p].Length;
            var weights = new BoneWeight[count];
            var wb = new (int bone, float w)[3];
            for (int i = 0; i < count; i++)
            {
                float x = Mathf.Clamp(vs[p][i] / L * (nb - 1), 0f, nb - 1);
                int i0 = Mathf.Clamp((int)x, 0, nb - 2);
                float fr = Mathf.Clamp01(x - i0);
                float wl = legOf[p][i] >= 0 ? vleg[p][i] : 0f;
                wb[0] = (i0, (1f - fr) * (1f - wl));
                wb[1] = (i0 + 1, fr * (1f - wl));
                wb[2] = (legOf[p][i] >= 0 ? nb + legOf[p][i] : 0, wl);
                System.Array.Sort(wb, (a, b) => b.w.CompareTo(a.w));
                weights[i] = new BoneWeight
                {
                    boneIndex0 = wb[0].bone, weight0 = wb[0].w,
                    boneIndex1 = wb[1].bone, weight1 = wb[1].w,
                    boneIndex2 = wb[2].bone, weight2 = wb[2].w,
                };
            }
            var bind = new Matrix4x4[boneCount];
            for (int b = 0; b < boneCount; b++) bind[b] = restMatrices[b].inverse * partToRoot[p];
            rig.weights[p] = weights;
            rig.bindposes[p] = bind;
        }
        // Room for the straightened, swinging body in any direction.
        rig.bounds = new Bounds(PointAt(L * 0.3f), Vector3.one * (L * 2.2f));
        return rig;
    }

    /// <summary>Binary min-heap of (key, index), for the shortest path searches.</summary>
    class Heap
    {
        readonly List<(float key, int idx)> h = new List<(float key, int idx)>();

        public void Push(float key, int idx)
        {
            h.Add((key, idx));
            int j = h.Count - 1;
            while (j > 0)
            {
                int parent = (j - 1) / 2;
                if (h[parent].key <= h[j].key) break;
                (h[parent], h[j]) = (h[j], h[parent]);
                j = parent;
            }
        }

        public bool TryPop(out float key, out int idx)
        {
            if (h.Count == 0) { key = 0f; idx = -1; return false; }
            (key, idx) = h[0];
            var last = h[h.Count - 1];
            h.RemoveAt(h.Count - 1);
            if (h.Count == 0) return true;
            h[0] = last;
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < h.Count && h[l].key < h[m].key) m = l;
                if (r < h.Count && h[r].key < h[m].key) m = r;
                if (m == i) break;
                (h[i], h[m]) = (h[m], h[i]);
                i = m;
            }
            return true;
        }
    }

    static float Smooth01(float x){ x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    static int ArgMax(float[] a)
    {
        int best = -1;
        for (int i = 0; i < a.Length; i++)
            if (a[i] < float.MaxValue && (best < 0 || a[i] > a[best])) best = i;
        return best;
    }

    static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
    static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };

    /// <summary>Shortest paths inside the silhouette. Centred paths cost more near the outline.</summary>
    static float[] Geodesic(bool[] occ, float[] dist, int nx, int ny, int start, bool centred, out int[] prev)
    {
        int n = occ.Length;
        var d = new float[n];
        prev = new int[n];
        for (int i = 0; i < n; i++) { d[i] = float.MaxValue; prev[i] = -1; }
        d[start] = 0f;
        var heap = new List<(float key, int idx)> { (0f, start) };
        while (heap.Count > 0)
        {
            var (key, c) = heap[0];
            var last = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);
            if (heap.Count > 0)
            {
                int i = 0;
                heap[0] = last;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < heap.Count && heap[l].key < heap[m].key) m = l;
                    if (r < heap.Count && heap[r].key < heap[m].key) m = r;
                    if (m == i) break;
                    (heap[i], heap[m]) = (heap[m], heap[i]);
                    i = m;
                }
            }
            if (key > d[c]) continue;
            int cx = c % nx, cy = c / nx;
            for (int k = 0; k < 8; k++)
            {
                int x = cx + DX[k], y = cy + DY[k];
                if (x < 0 || y < 0 || x >= nx || y >= ny) continue;
                int o = y * nx + x;
                if (!occ[o]) continue;
                float step = k < 4 ? 1f : 1.41421f;
                if (centred) step /= Mathf.Max(dist[o] * dist[o], 0.25f);
                float nd = d[c] + step;
                if (nd >= d[o]) continue;
                d[o] = nd;
                prev[o] = c;
                heap.Add((nd, o));
                int j = heap.Count - 1;
                while (j > 0)
                {
                    int parent = (j - 1) / 2;
                    if (heap[parent].key <= heap[j].key) break;
                    (heap[parent], heap[j]) = (heap[j], heap[parent]);
                    j = parent;
                }
            }
        }
        return d;
    }

    static bool[] Morph(bool[] src, int nx, int ny, bool dilate)
    {
        var dst = new bool[src.Length];
        for (int y = 1; y < ny - 1; y++)
            for (int x = 1; x < nx - 1; x++)
            {
                bool v = !dilate;
                for (int k = 0; k < 8 && v == !dilate; k++)
                    if (src[(y + DY[k]) * nx + x + DX[k]] == dilate) v = dilate;
                dst[y * nx + x] = src[y * nx + x] == dilate ? dilate : v;
            }
        return dst;
    }

    static void KeepLargest(bool[] occ, int nx, int ny)
    {
        var label = new int[occ.Length];
        int bestLabel = 0, bestSize = 0, next = 0;
        var stack = new Stack<int>();
        for (int i = 0; i < occ.Length; i++)
        {
            if (!occ[i] || label[i] != 0) continue;
            next++;
            int size = 0;
            label[i] = next;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                size++;
                int cx = c % nx, cy = c / nx;
                for (int k = 0; k < 8; k++)
                {
                    int x = cx + DX[k], y = cy + DY[k];
                    if (x < 0 || y < 0 || x >= nx || y >= ny) continue;
                    int o = y * nx + x;
                    if (occ[o] && label[o] == 0) { label[o] = next; stack.Push(o); }
                }
            }
            if (size > bestSize) { bestSize = size; bestLabel = next; }
        }
        for (int i = 0; i < occ.Length; i++) occ[i] = occ[i] && label[i] == bestLabel;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.9f, 0.4f);
        if (Application.isPlaying && rig != null)
        {
            Gizmos.DrawLine(anchorWorld, target);
            Gizmos.DrawWireSphere(target, bodyLength * 0.2f);
            if (bones != null)
                for (int b = 1; b < rig.boneS.Length; b++)
                    Gizmos.DrawLine(bones[b - 1].position, bones[b].position);
        }
    }
}
