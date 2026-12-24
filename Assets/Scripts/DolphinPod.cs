using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// In Play mode, brings the dolphins up to targetCount (10 by default) and makes them swim together
/// as one pod under the water surface (PlaneShape_0 + PlaneShape_1, mapped from their real triangles, and kept
/// away from PlaneShape_2): an invisible leader wanders inside that water, every dolphin keeps its own
/// place in a loose formation around it, avoids its neighbours, and now and then leaps out of the water and dives back, like real
/// dolphins. Each body is animated: the model's own animation if it has one (Animator), otherwise an
/// up-and-down tail beat (BakedUndulation with a vertical axis, as dolphins swim).
/// Dolphins already in the scene (objects whose name starts with dolphinName) are used first; the rest
/// are copies of the first one, or of Dolphin Prefab. In the Editor, if there is neither,
/// Assets/AssetsItaf/dolphin.glb is used. The scene itself is not changed.
/// If the scene has no DolphinPod, one is created automatically.
/// </summary>
public class DolphinPod : MonoBehaviour
{
    const string DefaultName = "dolphin";
    const string EditorModelPath = "Assets/AssetsItaf/dolphin.glb";

    [Tooltip("Number of dolphins in the pod.")]
    public int targetCount = 10;

    [Tooltip("Objects whose name starts with this are dolphins already in the scene.")]
    public string dolphinName = DefaultName;

    [Tooltip("Model to copy when the scene has no dolphin. Needed in a build if the scene has none.")]
    public GameObject dolphinPrefab;

    [Tooltip("Head to tail length, in units, for every dolphin. 0 = about the size of a typical shark.")]
    public float dolphinLength = 0f;

    [Tooltip("Extra size for every dolphin, as a multiple of Dolphin Length (or of the shark size when it is 0).")]
    public float sizeMultiplier = 2f;

    [Tooltip("Extra turn, in degrees, so the head faces forward. 180 fits dolphin.glb (otherwise it swims tail first); set 0 if it swims backwards.")]
    public float modelYawOffset = 180f;

    [Tooltip("The water surface: the dolphins swim under it, inside its outline, and leap above it. Found by Zone Name if empty.")]
    public Transform zoneObject;

    [Tooltip("Name of the object that marks the dolphins' area, used when Zone Object is empty.")]
    public string zoneName = "PlaneShape_1";

    [Tooltip("Water pieces the dolphins swim in: they stay over the real surface of these meshes (their triangles, not their bounding box). Empty = use Zone Object / Zone Name.")]
    public string[] zoneNames = { "PlaneShape_0", "PlaneShape_1" };

    [Tooltip("Water pieces the dolphins must never touch: they keep Avoid Margin away from them.")]
    public string[] avoidNames = { "PlaneShape_2" };

    [Tooltip("Distance kept from the Avoid Names pieces, in body lengths.")]
    public float avoidMargin = 0.5f;

    [Tooltip("Number of cells along the longest side of the grid that maps the water area.")]
    public int gridResolution = 256;

    [Tooltip("How deep under the surface the dolphins may go, in body lengths.")]
    public float zoneBelow = 4f;

    [Tooltip("How deep under the surface the pod swims between leaps, in body lengths.")]
    public float swimDepth = 1.5f;

    [Tooltip("How high above the surface a leap goes (top of the arc), in body lengths.")]
    public float leapHeight = 1.2f;

    [Tooltip("Time a whole leap takes, from leaving cruising depth to coming back to it, in seconds.")]
    public float leapDuration = 2.4f;

    [Tooltip("Time between two leaps of the same dolphin, in seconds (random in this range).")]
    public Vector2 leapInterval = new Vector2(5f, 10f);

    [Tooltip("Use the shared underwater space (OceanSwimArea) as the swim area when there is no zone object.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the pod swims in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 0f), new Vector3(14000f, 4000f, 14000f));

    [Tooltip("Pod speed, in body lengths per second.")]
    public float podSpeed = 1.6f;

    [Tooltip("How fast the pod turns, in degrees per second.")]
    public float podTurnRate = 18f;

    [Tooltip("Size of the formation, in body lengths (distance from the centre to the outer dolphins).")]
    public float podRadius = 3f;

    [Tooltip("Height of the gentle up-and-down waves under water, between leaps, in body lengths.")]
    public float arcHeight = 0.3f;

    [Tooltip("Size range, as a multiple of the base size.")]
    public Vector2 sizeRange = new Vector2(0.85f, 1.15f);

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    class Member
    {
        public Transform t;
        public Vector3 slot;       // place in the formation, in the leader's local space (body lengths)
        public Vector3 velocity;
        public float length, phase, arcFreq, drift;
        public float leapStart = -1f, nextLeap;   // time the current leap started (-1: none), and of the next one
        public DolphinSwim swim;                  // smooth body animation (null if the model has its own)
        public Quaternion heading = Quaternion.identity;   // facing without the leap spin
        public float spin;                        // degrees of roll in the current leap (0: none)
        public bool above;                        // above the surface last frame (for splashes)
    }

    [Tooltip("Chance that a leap includes a spin (a full roll in the air).")]
    [Range(0f, 1f)] public float spinChance = 0.25f;

    [Tooltip("Splash of spray when a dolphin leaves or enters the water.")]
    public bool splashes = true;

    ParticleSystem splash;

    readonly List<Member> members = new List<Member>();
    readonly List<Vector3> prevForward = new List<Vector3>();
    Vector3 leaderPos, leaderTarget;
    Quaternion leaderRot = Quaternion.identity;
    float baseLength = 300f, radius, arc;
    float surfaceY;   // height of the water surface in the zone's own coordinates
    System.Random rng;

    // The area the pod stays in: a box, possibly rotated, given by its centre, its three unit axes
    // (axis 1 is the plane's normal, pointing up) and its half sizes along them, in world units.
    Vector3 zoneCenter;
    readonly Vector3[] zoneAxes = { Vector3.right, Vector3.up, Vector3.forward };
    Vector3 zoneHalf;

    // Water area map (when zoneNames are found): a flat world-space grid over X/Z. A cell is allowed when it is
    // covered by a zone piece and far enough from every avoided piece.
    bool useGrid;
    float gx0, gz0, cell, maxEdge;
    int nx, nz;
    bool[] allowedCells;
    float[] edgeDist;   // distance from the cell to the nearest cell that is not allowed, in world units
    readonly Dictionary<int, int[]> safeNearest = new Dictionary<int, int[]>();
    readonly Dictionary<int, List<int>> safeLists = new Dictionary<int, List<int>>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<DolphinPod>() != null)
            return;
        // Pas de dauphins dans une scène qui contient le marqueur SansDauphins (retirer le marqueur pour les remettre).
        if (FindAnyObjectByType<SansDauphins>() != null)
            return;
        // Always created: it turns itself off, with a warning, when there is no dolphin model.
        new GameObject("DolphinPod").AddComponent<DolphinPod>();
    }

    void Start()
    {
        var existing = FindDolphins(dolphinName);
        GameObject template = existing.Count > 0 ? existing[0].gameObject : dolphinPrefab;
#if UNITY_EDITOR
        if (template == null)
            template = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(EditorModelPath);
#endif
        if (template == null)
        {
            Debug.LogWarning("DolphinPod: no dolphin model found. Put a dolphin in the scene, set Dolphin Prefab, or add " + EditorModelPath + ".");
            enabled = false;
            return;
        }

        rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();

        if (autoSwimArea && OceanSwimArea.TryGet(out var shared))
            swimArea = shared;

        baseLength = (dolphinLength > 0f ? dolphinLength : DefaultLength()) * Mathf.Max(sizeMultiplier, 0.01f);
        SetupZone();
        radius = podRadius;
        arc = arcHeight;
        LimitToZone();

        var pivots = new List<Transform>();
        foreach (var d in existing)
            pivots.Add(Wrap(d, d.name, baseLength));
        for (int i = pivots.Count; i < targetCount; i++)
        {
            var model = Instantiate(template);
            model.name = template.name;
            pivots.Add(Wrap(model.transform, "Dolphin " + (i + 1), baseLength));
        }

        Vector3 startFlat = useGrid ? ToZone(NewTarget()) : Vector3.zero;
        leaderPos = FromZone(new Vector3(startFlat.x, surfaceY - swimDepth * baseLength, startFlat.z));
        leaderRot = Quaternion.Euler(0f, Range(0f, 360f), 0f);
        leaderTarget = NewTarget();

        var slots = FormationSlots(pivots.Count);
        for (int n = 0; n < pivots.Count; n++)
        {
            var pivot = pivots[n];
            pivot.localScale *= Range(sizeRange.x, sizeRange.y);
            float len = WorldBounds(pivot).size.z;   // measured while it still faces +Z

            var m = new Member
            {
                t = pivot,
                slot = slots[n],
                length = len,
                phase = Range(0f, Mathf.PI * 2f),
                arcFreq = Range(0.25f, 0.4f),
                drift = Range(0f, 100f),
                // Front dolphins leap first, the others follow one after another.
                nextLeap = Time.time + Range(1f, 3f) - slots[n].z * 0.4f + Range(0f, leapInterval.y),
            };
            pivot.SetPositionAndRotation(ClampToZone(leaderPos + leaderRot * (m.slot * baseLength), len * 0.5f), leaderRot);
            m.heading = leaderRot;
            prevForward.Add(leaderRot * Vector3.forward);
            m.velocity = leaderRot * Vector3.forward * podSpeed * baseLength;
            members.Add(m);

            m.swim = Animate(pivot, len);
        }
        if (splashes) splash = CreateSplash();

        Debug.Log("DolphinPod: " + members.Count + " dolphins, " + baseLength.ToString("0.#") + " long, around "
            + zoneCenter + (useGrid ? " in " + string.Join(" + ", zoneNames) : zoneObject != null ? " in '" + zoneObject.name + "'" : " (no zone object: whole swim area)")
            + ", zone size " + (zoneHalf * 2f) + ".");
    }

    float Range(float a, float b) => a + (b - a) * (float)rng.NextDouble();

    /// <summary>
    /// Uses the model's own animation if it has one; otherwise a smooth, realistic dolphin stroke (DolphinSwim),
    /// or, if the mesh cannot be read, the simple pose-based tail beat. Returns the DolphinSwim, if used.
    /// </summary>
    DolphinSwim Animate(Transform pivot, float len)
    {
        var animator = pivot.GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.speed = Range(0.85f, 1.15f);
            var state = animator.GetCurrentAnimatorStateInfo(0);
            animator.Play(state.fullPathHash, 0, Range(0f, 1f));   // not all in step
            return null;
        }
        var legacy = pivot.GetComponentInChildren<Animation>();
        if (legacy != null && legacy.clip != null)
        {
            legacy.wrapMode = WrapMode.Loop;
            legacy.Play();
            foreach (AnimationState s in legacy)
            {
                s.speed = Range(0.85f, 1.15f);
                s.normalizedTime = Range(0f, 1f);
            }
            return null;
        }

        // Dolphins beat their tail up and down, not side to side.
        var mf = pivot.GetComponentInChildren<MeshFilter>();
        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable)
        {
            var swim = pivot.gameObject.AddComponent<DolphinSwim>();
            swim.beatRate *= Range(0.92f, 1.08f);   // not all in step
            return swim;
        }
        var body = pivot.gameObject.AddComponent<BakedUndulation>();
        body.headAxis = Vector3.forward;
        body.sideAxis = Vector3.up;
        body.amplitude = 0.07f;
        body.wavesAlongBody = 0.8f;
        body.headWeight = 0.05f;
        body.frequency = Mathf.Clamp(podSpeed * 1.2f, 1f, 2.5f) * Range(0.9f, 1.1f);
        body.timeOffset = Range(0f, 10f);
        body.enabled = false;   // it reads its settings when enabled: restart it with the values above
        body.enabled = true;
        return null;
    }

    /// <summary>One shared particle system for every splash: white spray drops that rise, fall and fade.</summary>
    ParticleSystem CreateSplash()
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) return null;

        var go = new GameObject("DolphinSplashes");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
        main.startColor = new Color(0.92f, 0.97f, 1f, 0.85f);
        main.maxParticles = 4000;
        main.gravityModifier = 0f;   // gravity is added per splash, scaled to the dolphins' size

        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.3f));

        var r = go.GetComponent<ParticleSystemRenderer>();
        var mat = new Material(shader);
        mat.SetFloat("_Surface", 1f);   // transparent
        mat.SetFloat("_Blend", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.color = Color.white;
        r.sharedMaterial = mat;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        return ps;
    }

    /// <summary>A burst of spray at the surface: a tall plume when leaving the water, a wider one on re-entry.</summary>
    void Splash(Vector3 at, float len, bool leaving)
    {
        int count = leaving ? 70 : 110;
        float g = 9.81f * len / 2.5f;   // gravity scaled to the size of the dolphins (a real one is about 2.5 m)
        Vector3 up = zoneAxes[1];
        var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        for (int k = 0; k < count; k++)
        {
            Vector2 d = Random.insideUnitCircle;
            Vector3 flat = (zoneAxes[0] * d.x + zoneAxes[2] * d.y);
            float rise = Random.Range(0.6f, 1f) * Mathf.Sqrt(2f * g * len * (leaving ? 0.5f : 0.35f));
            float spread = (leaving ? 0.25f : 0.45f) * len;
            p.position = at + flat * len * 0.25f;
            p.velocity = up * rise + flat * spread * Random.Range(0.5f, 1.5f);
            p.startSize = len * Random.Range(0.03f, 0.08f);
            p.startLifetime = 2f * rise / g * Random.Range(0.8f, 1.1f);
            splash.Emit(p, 1);
        }
        // Gravity for the whole system, in world units (set each time: every dolphin has nearly the same size).
        var main = splash.main;
        main.gravityModifier = g / 9.81f;
        if (!splash.isPlaying) splash.Play();
    }

    /// <summary>A loose arrowhead: one in front, then rows that widen toward the back, slightly staggered in height.</summary>
    List<Vector3> FormationSlots(int count)
    {
        var slots = new List<Vector3>();
        int row = 0;
        while (slots.Count < count)
        {
            int inRow = row + 1;
            for (int k = 0; k < inRow && slots.Count < count; k++)
            {
                float x = inRow == 1 ? 0f : Mathf.Lerp(-1f, 1f, k / (float)(inRow - 1)) * row * 0.9f;
                float z = -row * 1.3f;
                float y = Range(-0.5f, 0.5f);
                slots.Add(new Vector3(x + Range(-0.3f, 0.3f), y, z + Range(-0.3f, 0.3f)));
            }
            row++;
        }
        // Scale so the outermost dolphin sits at podRadius.
        float max = 1e-3f;
        foreach (var s in slots) max = Mathf.Max(max, s.magnitude);
        float k2 = radius / max;
        for (int i = 0; i < slots.Count; i++)
            slots[i] = new Vector3(slots[i].x * k2, slots[i].y, slots[i].z * k2);
        // Centre the formation on the leader.
        Vector3 c = Vector3.zero;
        foreach (var s in slots) c += s;
        c /= slots.Count;
        for (int i = 0; i < slots.Count; i++)
            slots[i] -= c;
        return slots;
    }

    /// <summary>Uses zoneObject (or the object named zoneName) as the area; otherwise the swim area box.</summary>
    void SetupZone()
    {
        if (zoneNames != null && zoneNames.Length > 0 && BuildGrid())
            return;

        if (zoneObject == null && !string.IsNullOrEmpty(zoneName))
        {
            var go = GameObject.Find(zoneName);
            if (go != null) zoneObject = go.transform;
        }

        if (zoneObject != null)
        {
            // The shape in the object's own space: its mesh bounds, else its renderer bounds.
            var mf = zoneObject.GetComponent<MeshFilter>();
            Bounds local;
            if (mf != null && mf.sharedMesh != null)
                local = mf.sharedMesh.bounds;
            else
            {
                var r = zoneObject.GetComponentInChildren<Renderer>();
                if (r == null)
                {
                    Debug.LogWarning("DolphinPod: '" + zoneObject.name + "' has no mesh; using the swim area instead.");
                    zoneObject = null;
                }
                else
                {
                    zoneCenter = r.bounds.center;
                    zoneHalf = r.bounds.extents;
                    zoneAxes[0] = Vector3.right; zoneAxes[1] = Vector3.up; zoneAxes[2] = Vector3.forward;
                    zoneHalf.y = 0f;
                    FinishZone();
                    return;
                }
                local = default;
            }

            if (zoneObject != null)
            {
                // World axes and sizes of the shape; its thinnest axis is the plane's normal.
                var axes = new Vector3[3];
                var sizes = new float[3];
                for (int i = 0; i < 3; i++)
                {
                    Vector3 unit = Vector3.zero; unit[i] = 1f;
                    Vector3 w = zoneObject.TransformVector(unit);
                    axes[i] = w.normalized;
                    sizes[i] = w.magnitude * local.size[i];
                }
                int normal = 0;
                for (int i = 1; i < 3; i++)
                {
                    bool thinner = sizes[i] < sizes[normal] - 1e-4f;
                    bool tieMoreVertical = Mathf.Abs(sizes[i] - sizes[normal]) <= 1e-4f
                        && Mathf.Abs(axes[i].y) > Mathf.Abs(axes[normal].y);
                    if (thinner || tieMoreVertical) normal = i;
                }
                int a = (normal + 1) % 3, b = (normal + 2) % 3;
                Vector3 up = axes[normal];
                if (Vector3.Dot(up, Vector3.up) < 0f) up = -up;
                zoneAxes[0] = axes[a];
                zoneAxes[1] = up;
                zoneAxes[2] = axes[b];
                zoneHalf = new Vector3(sizes[a] * 0.5f, 0f, sizes[b] * 0.5f);
                zoneCenter = zoneObject.TransformPoint(local.center);
                FinishZone();
                return;
            }
        }

        else if (!string.IsNullOrEmpty(zoneName))
            Debug.LogWarning("DolphinPod: no object named '" + zoneName + "' found; the dolphins use the whole swim area.");
        zoneCenter = swimArea.center;
        zoneAxes[0] = Vector3.right; zoneAxes[1] = Vector3.up; zoneAxes[2] = Vector3.forward;
        zoneHalf = swimArea.extents;
        surfaceY = zoneHalf.y - (leapHeight + 0.6f) * baseLength;
    }

    /// <summary>Gives the flat zone its height: zoneBelow under the surface, and just enough above it for the leaps.</summary>
    void FinishZone()
    {
        float below = Mathf.Max(zoneBelow, swimDepth + arcHeight + 0.6f) * baseLength;
        float above = (leapHeight + 0.6f) * baseLength;
        zoneCenter += zoneAxes[1] * (above - below) * 0.5f;
        zoneHalf.y = (above + below) * 0.5f;
        surfaceY = -(above - below) * 0.5f;
    }

    /// <summary>Shrinks the dolphins, the formation and the arcs if the zone is too small for them. False if anything was shrunk.</summary>
    bool LimitToZone()
    {
        float flat = FlatSize();
        bool fits = true;
        float maxLen = flat / (useGrid ? 2.2f : 3f);
        if (baseLength > maxLen && flat > 0f)
        {
            Debug.LogWarning("DolphinPod: the zone is small for dolphins " + baseLength + " long; they are made " + maxLen + " long.");
            baseLength = maxLen;
            fits = false;
        }
        float maxRadius = flat * 0.45f / baseLength;
        if (radius > maxRadius) { radius = maxRadius; fits = false; }
        float maxArc = Mathf.Max(swimDepth - 0.5f, 0f);   // gentle waves stay under the surface
        if (arc > maxArc) { arc = maxArc; fits = false; }
        return fits;
    }

    Vector3 ToZone(Vector3 p)
    {
        Vector3 d = p - zoneCenter;
        return new Vector3(Vector3.Dot(d, zoneAxes[0]), Vector3.Dot(d, zoneAxes[1]), Vector3.Dot(d, zoneAxes[2]));
    }

    Vector3 FromZone(Vector3 l) => zoneCenter + zoneAxes[0] * l.x + zoneAxes[1] * l.y + zoneAxes[2] * l.z;

    /// <summary>The nearest point inside the zone, keeping margin away from its sides.</summary>
    Vector3 ClampToZone(Vector3 p, float margin)
    {
        if (useGrid)
        {
            Vector3 g = ToZone(ClampFlat(p, margin));
            float h = Mathf.Max(zoneHalf.y - margin, 0f);
            g.y = Mathf.Clamp(g.y, -h, h);
            return FromZone(g);
        }
        Vector3 l = ToZone(p);
        for (int i = 0; i < 3; i++)
        {
            float h = Mathf.Max(zoneHalf[i] - margin, 0f);
            l[i] = Mathf.Clamp(l[i], -h, h);
        }
        return FromZone(l);
    }

    /// <summary>A random point the leader can head for, far enough inside that the whole pod fits.</summary>
    Vector3 NewTarget()
    {
        float keep = (radius + 1f) * baseLength;
        float y = Mathf.Max(zoneHalf.y - (arc + 1f) * baseLength, 0f) * 0.6f;
        if (useGrid)
        {
            var list = SafeList(keep);
            int c = list[rng.Next(list.Count)];
            var w = new Vector3(gx0 + (c % nx + Range(0f, 1f)) * cell, 0f, gz0 + (c / nx + Range(0f, 1f)) * cell);
            Vector3 l = ToZone(w);
            l.y = Range(-y, y);
            return FromZone(l);
        }
        float x = Mathf.Max(zoneHalf.x - keep, 0f), z = Mathf.Max(zoneHalf.z - keep, 0f);
        return FromZone(new Vector3(Range(-x, x), Range(-y, y), Range(-z, z)));
    }

    /// <summary>Half the width of the area: of the box, or of the widest open water of the grid.</summary>
    float FlatSize() => useGrid ? maxEdge : Mathf.Min(zoneHalf.x, zoneHalf.z);

    // ---------------------------------------------------------------- water area grid

    /// <summary>
    /// Maps the water the dolphins may use: the X/Z footprint of the triangles of the zoneNames pieces,
    /// minus everything within avoidMargin of the avoidNames pieces. False (nothing changed) if no zone piece
    /// is found or nothing is left.
    /// </summary>
    bool BuildGrid()
    {
        var zone = CollectMeshes(zoneNames);
        if (zone.Count == 0)
        {
            Debug.LogWarning("DolphinPod: none of the zone pieces (" + string.Join(", ", zoneNames) + ") found or readable; using Zone Name instead.");
            return false;
        }
        var avoid = CollectMeshes(avoidNames);

        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (var (v, _) in zone)
            foreach (var p in v)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
        int res = Mathf.Clamp(gridResolution, 16, 1024);
        cell = Mathf.Max(maxX - minX, maxZ - minZ, 1e-3f) / res;
        gx0 = minX - cell; gz0 = minZ - cell;   // one empty cell all around: outside is never allowed
        nx = Mathf.CeilToInt((maxX - minX) / cell) + 3;
        nz = Mathf.CeilToInt((maxZ - minZ) / cell) + 3;

        var cover = new bool[nx * nz];
        var zoneArea = new float[nx * nz];
        foreach (var (v, t) in zone) Rasterize(v, t, cover, zoneArea);
        var avoidAll = new bool[nx * nz];
        var avoidArea = new float[nx * nz];
        foreach (var (v, t) in avoid) Rasterize(v, t, avoidAll, avoidArea);

        // An avoided piece counts only where it is the main water (more of its surface than of the zone pieces):
        // small bits of it scattered over the zone's own water are ignored, and so are isolated cells.
        var avoidDom = new bool[nx * nz];
        for (int i = 0; i < avoidDom.Length; i++)
            avoidDom[i] = avoidAll[i] && (!cover[i] || avoidArea[i] > zoneArea[i]);
        var avoidCover = new bool[nx * nz];
        for (int i = 0; i < avoidCover.Length; i++)
        {
            if (!avoidDom[i]) continue;
            int ix = i % nx, iz = i / nx, around = 0;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = ix + dx, z = iz + dz;
                    if ((dx != 0 || dz != 0) && x >= 0 && z >= 0 && x < nx && z < nz && avoidDom[z * nx + x]) around++;
                }
            avoidCover[i] = around >= 3;
        }

        float avoidDist = Mathf.Max(avoidMargin, 0f) * baseLength + cell * 0.5f;
        int[] nearAvoid = avoid.Count > 0 ? NearestSeed(avoidCover) : null;

        allowedCells = new bool[nx * nz];
        int allowedCount = 0;
        for (int i = 0; i < allowedCells.Length; i++)
        {
            int ix = i % nx, iz = i / nx;
            if (!cover[i] || ix == 0 || iz == 0 || ix == nx - 1 || iz == nz - 1) continue;
            if (nearAvoid != null && nearAvoid[i] >= 0 && Mathf.Sqrt(Dist2(i, nearAvoid[i])) * cell < avoidDist) continue;
            allowedCells[i] = true;
            allowedCount++;
        }
        if (allowedCount == 0)
        {
            Debug.LogWarning("DolphinPod: no water left in " + string.Join(", ", zoneNames) + " once " + string.Join(", ", avoidNames)
                + " is avoided; using Zone Name instead. Try a smaller Avoid Margin.");
            allowedCells = null;
            return false;
        }

        var blocked = new bool[nx * nz];
        for (int i = 0; i < blocked.Length; i++) blocked[i] = !allowedCells[i];
        int[] nearBlocked = NearestSeed(blocked);
        edgeDist = new float[nx * nz];
        maxEdge = 0f;
        for (int i = 0; i < edgeDist.Length; i++)
        {
            if (!allowedCells[i]) continue;
            edgeDist[i] = (Mathf.Sqrt(Dist2(i, nearBlocked[i])) - 0.5f) * cell;
            maxEdge = Mathf.Max(maxEdge, edgeDist[i]);
        }

        // Height of the surface: average of the zone vertices over allowed water.
        double sumY = 0; int nY = 0;
        foreach (var (v, _) in zone)
            foreach (var p in v)
            {
                int c = CellOf(p.x, p.z);
                if (c >= 0 && allowedCells[c]) { sumY += p.y; nY++; }
            }
        float surface = nY > 0 ? (float)(sumY / nY) : 0f;

        useGrid = true;
        zoneAxes[0] = Vector3.right; zoneAxes[1] = Vector3.up; zoneAxes[2] = Vector3.forward;
        zoneCenter = new Vector3(gx0 + nx * cell * 0.5f, surface, gz0 + nz * cell * 0.5f);
        zoneHalf = new Vector3(nx * cell * 0.5f, 0f, nz * cell * 0.5f);
        FinishZone();
        Debug.Log("DolphinPod: water area = " + string.Join(" + ", zoneNames)
            + (avoid.Count > 0 ? ", keeping " + (avoidDist - cell * 0.5f).ToString("0") + " away from " + string.Join(", ", avoidNames) : "")
            + ": " + allowedCount + " cells of " + cell.ToString("0") + " units, widest open water " + (maxEdge * 2f).ToString("0") + " across.");
        return true;
    }

    /// <summary>World vertices and triangles of the named objects' meshes (rest pose, without blend shapes).</summary>
    static List<(Vector3[], int[])> CollectMeshes(string[] names)
    {
        var list = new List<(Vector3[], int[])>();
        if (names == null) return list;
        foreach (var n in names)
        {
            if (string.IsNullOrEmpty(n)) continue;
            var go = GameObject.Find(n);
            if (go == null) { Debug.LogWarning("DolphinPod: no active object named '" + n + "'."); continue; }
            Mesh mesh = null;
            if (go.TryGetComponent<SkinnedMeshRenderer>(out var smr)) mesh = smr.sharedMesh;
            else if (go.TryGetComponent<MeshFilter>(out var mf)) mesh = mf.sharedMesh;
            if (mesh == null) { Debug.LogWarning("DolphinPod: '" + n + "' has no mesh."); continue; }
            if (!mesh.isReadable) { Debug.LogWarning("DolphinPod: mesh of '" + n + "' is not readable (turn on Read/Write in its import settings)."); continue; }
            var v = mesh.vertices;
            Matrix4x4 m = go.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
            list.Add((v, mesh.triangles));
        }
        return list;
    }

    int CellOf(float x, float z)
    {
        int ix = Mathf.FloorToInt((x - gx0) / cell), iz = Mathf.FloorToInt((z - gz0) / cell);
        if (ix < 0 || iz < 0 || ix >= nx || iz >= nz) return -1;
        return iz * nx + ix;
    }

    /// <summary>Marks the cells covered by the triangles, seen from above.</summary>
    void Rasterize(Vector3[] v, int[] tris, bool[] cover, float[] area)
    {
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            Vector3 a = v[tris[t]], b = v[tris[t + 1]], c = v[tris[t + 2]];
            int ca = CellOf(a.x, a.z), cb = CellOf(b.x, b.z), cc = CellOf(c.x, c.z);
            int centre = CellOf((a.x + b.x + c.x) / 3f, (a.z + b.z + c.z) / 3f);
            if (centre >= 0) area[centre] += Mathf.Abs((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z)) * 0.5f;
            if (ca >= 0) cover[ca] = true;
            if (cb >= 0) cover[cb] = true;
            if (cc >= 0) cover[cc] = true;

            int ix0 = Mathf.Max(Mathf.FloorToInt((Mathf.Min(a.x, b.x, c.x) - gx0) / cell), 0);
            int ix1 = Mathf.Min(Mathf.FloorToInt((Mathf.Max(a.x, b.x, c.x) - gx0) / cell), nx - 1);
            int iz0 = Mathf.Max(Mathf.FloorToInt((Mathf.Min(a.z, b.z, c.z) - gz0) / cell), 0);
            int iz1 = Mathf.Min(Mathf.FloorToInt((Mathf.Max(a.z, b.z, c.z) - gz0) / cell), nz - 1);
            if (ix1 <= ix0 && iz1 <= iz0) continue;
            float tri = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(tri) < 1e-6f) continue;
            for (int iz = iz0; iz <= iz1; iz++)
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    float px = gx0 + (ix + 0.5f) * cell, pz = gz0 + (iz + 0.5f) * cell;
                    float w0 = ((b.x - px) * (c.z - pz) - (c.x - px) * (b.z - pz)) / tri;
                    float w1 = ((c.x - px) * (a.z - pz) - (a.x - px) * (c.z - pz)) / tri;
                    float w2 = 1f - w0 - w1;
                    if (w0 >= 0f && w1 >= 0f && w2 >= 0f) cover[iz * nx + ix] = true;
                }
        }
    }

    float Dist2(int i, int j)
    {
        float dx = i % nx - j % nx, dz = i / nx - j / nx;
        return dx * dx + dz * dz;
    }

    /// <summary>For every cell, the nearest seed cell (-1 if there is none), in two sweeps over the grid.</summary>
    int[] NearestSeed(bool[] seed)
    {
        var near = new int[nx * nz];
        for (int i = 0; i < near.Length; i++) near[i] = seed[i] ? i : -1;
        void Try(int i, int x, int z)
        {
            if (x < 0 || z < 0 || x >= nx || z >= nz) return;
            int s = near[z * nx + x];
            if (s >= 0 && (near[i] < 0 || Dist2(i, s) < Dist2(i, near[i]))) near[i] = s;
        }
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int i = z * nx + x;
                Try(i, x - 1, z); Try(i, x - 1, z - 1); Try(i, x, z - 1); Try(i, x + 1, z - 1);
            }
        for (int z = nz - 1; z >= 0; z--)
            for (int x = nx - 1; x >= 0; x--)
            {
                int i = z * nx + x;
                Try(i, x + 1, z); Try(i, x + 1, z + 1); Try(i, x, z + 1); Try(i, x - 1, z + 1);
            }
        return near;
    }

    /// <summary>Margin in whole cells, lowered if the water is nowhere that wide.</summary>
    int MarginKey(float margin) =>
        Mathf.Clamp(Mathf.CeilToInt(margin / cell), 0, Mathf.Max(Mathf.FloorToInt(maxEdge / cell), 0));

    /// <summary>For each cell, the nearest cell at least margin away from the edge of the allowed water.</summary>
    int[] SafeNearest(float margin)
    {
        int key = MarginKey(margin);
        if (safeNearest.TryGetValue(key, out var near)) return near;
        var seed = new bool[nx * nz];
        var list = new List<int>();
        for (int i = 0; i < seed.Length; i++)
            if (allowedCells[i] && edgeDist[i] >= key * cell - 1e-3f) { seed[i] = true; list.Add(i); }
        if (list.Count == 0)   // cannot happen with MarginKey, but never leave it empty
            for (int i = 0; i < seed.Length; i++)
                if (allowedCells[i]) { seed[i] = true; list.Add(i); }
        near = NearestSeed(seed);
        safeNearest[key] = near;
        safeLists[key] = list;
        return near;
    }

    List<int> SafeList(float margin)
    {
        SafeNearest(margin);
        return safeLists[MarginKey(margin)];
    }

    /// <summary>The same point, moved inside the zone's outline (keeping margin from its sides); its height is not changed.</summary>
    Vector3 ClampFlat(Vector3 p, float margin)
    {
        if (useGrid)
        {
            var near = SafeNearest(margin);
            int ix = Mathf.Clamp(Mathf.FloorToInt((p.x - gx0) / cell), 0, nx - 1);
            int iz = Mathf.Clamp(Mathf.FloorToInt((p.z - gz0) / cell), 0, nz - 1);
            int i = iz * nx + ix, j = near[i];
            if (j == i || j < 0) return p;
            float cx = gx0 + (j % nx) * cell, cz = gz0 + (j / nx) * cell;
            p.x = Mathf.Clamp(p.x, cx, cx + cell);
            p.z = Mathf.Clamp(p.z, cz, cz + cell);
            return p;
        }
        Vector3 l = ToZone(p);
        float hx = Mathf.Max(zoneHalf.x - margin, 0f), hz = Mathf.Max(zoneHalf.z - margin, 0f);
        l.x = Mathf.Clamp(l.x, -hx, hx);
        l.z = Mathf.Clamp(l.z, -hz, hz);
        return FromZone(l);
    }

    Vector3 Flatten(Vector3 v) => v - Vector3.Project(v, zoneAxes[1]);

    /// <summary>
    /// Height of a dolphin compared with the surface, in body lengths: below 0 under water.
    /// Between leaps it cruises at swimDepth with gentle waves; a leap rises from there to leapHeight
    /// above the surface and dives back, in one smooth arc.
    /// </summary>
    float Height(Member m, float time)
    {
        float cruise = -swimDepth + Mathf.Sin(time * m.arcFreq * Mathf.PI * 2f + m.phase) * arc;
        if (m.leapStart < 0f)
            return cruise;
        float u = (time - m.leapStart) / Mathf.Max(leapDuration, 0.1f);
        float s = Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
        return Mathf.Lerp(cruise, leapHeight, s);
    }

    void Update()
    {
        if (members.Count == 0 || Time.deltaTime <= 0f)
            return;
        float dt = Time.deltaTime;
        float speed = podSpeed * baseLength;
        Vector3 up = zoneAxes[1];

        // Leader: swims level under the surface toward a wandering target, picks a new one when close.
        Vector3 toTarget = Flatten(leaderTarget - leaderPos);
        float near = Mathf.Min(baseLength * 6f, FlatSize() * 0.3f);
        if (toTarget.magnitude < near)
        {
            leaderTarget = NewTarget();
            toTarget = Flatten(leaderTarget - leaderPos);
        }
        if (toTarget.sqrMagnitude > 1e-6f)
        {
            Quaternion want = Quaternion.LookRotation(toTarget.normalized, up);
            // Turn harder when the target is behind, so the pod does not run into the zone's side.
            float behind = Mathf.Clamp01(-Vector3.Dot(leaderRot * Vector3.forward, toTarget.normalized) + 0.3f);
            leaderRot = Quaternion.RotateTowards(leaderRot, want, podTurnRate * (1f + 2f * behind) * dt);
        }
        Vector3 nextLeader = ClampFlat(leaderPos + leaderRot * Vector3.forward * speed * dt, radius * baseLength);
        Vector3 ll = ToZone(nextLeader);
        ll.y = surfaceY - swimDepth * baseLength;
        nextLeader = FromZone(ll);
        if ((nextLeader - leaderPos).sqrMagnitude < (speed * dt * 0.5f) * (speed * dt * 0.5f))
            leaderTarget = NewTarget();   // stuck on a side: head somewhere else
        leaderPos = nextLeader;

        float time = Time.time;
        for (int i = 0; i < members.Count; i++)
        {
            var m = members[i];
            Vector3 oldPos = m.t.position;

            // Start or end a leap.
            if (m.leapStart < 0f && time >= m.nextLeap)
            {
                m.leapStart = time;
                m.spin = rng.NextDouble() < spinChance ? (rng.NextDouble() < 0.5 ? 360f : -360f) : 0f;
            }
            else if (m.leapStart >= 0f && time - m.leapStart >= leapDuration)
            {
                m.leapStart = -1f;
                m.nextLeap = time + Range(leapInterval.x, leapInterval.y);
            }

            // Own place in the formation, drifting a little (flat: the height is set below).
            Vector3 wobble = new Vector3(
                Mathf.PerlinNoise(m.drift, time * 0.1f) - 0.5f,
                0f,
                Mathf.PerlinNoise(time * 0.1f, m.drift) - 0.5f) * 0.8f;
            Vector3 slot = new Vector3(m.slot.x + wobble.x, 0f, m.slot.z + wobble.z) * baseLength;
            Vector3 target = ClampFlat(leaderPos + leaderRot * slot, m.length * 0.5f);

            // Steer across the water: go to the slot at the pod's speed, faster if far behind.
            Vector3 desired = Flatten(target - oldPos);
            float catchUp = Mathf.Clamp(desired.magnitude / baseLength, 0f, 1.5f);
            Vector3 wantVel = Flatten(leaderRot * Vector3.forward) * speed
                + (desired.sqrMagnitude > 1e-6f ? desired.normalized : Vector3.zero) * speed * catchUp * 0.6f;

            // Keep away from neighbours.
            for (int j = 0; j < members.Count; j++)
            {
                if (j == i) continue;
                Vector3 away = Flatten(oldPos - members[j].t.position);
                float d = away.magnitude;
                float min = baseLength * 1.2f;
                if (d < min && d > 1e-3f)
                    wantVel += away / d * speed * (1f - d / min) * 1.5f;
            }

            m.velocity = Vector3.Lerp(Flatten(m.velocity), wantVel, 1f - Mathf.Exp(-2f * dt));
            Vector3 pos = ClampFlat(oldPos + m.velocity * dt, m.length * 0.5f);

            // Height: under water, or the leap arc out of the water and back.
            Vector3 l = ToZone(pos);
            l.y = Mathf.Clamp(surfaceY + Height(m, time) * baseLength, -zoneHalf.y, zoneHalf.y);
            pos = FromZone(l);
            m.t.position = pos;

            // Face the way it actually moves: nose up when it leaves the water, down when it dives back.
            Vector3 moved = pos - oldPos;
            if (moved.sqrMagnitude > 1e-8f)
            {
                Quaternion look = Quaternion.LookRotation(moved.normalized, up);
                float bank = Vector3.Dot(m.heading * Vector3.right, wantVel - m.velocity) / Mathf.Max(speed, 1e-3f);
                look *= Quaternion.Euler(0f, 0f, Mathf.Clamp(-bank * 30f, -25f, 25f));
                m.heading = Quaternion.Slerp(m.heading, look, 1f - Mathf.Exp(-6f * dt));
            }

            // A spin during some leaps: a full roll while in the air, eased in and out.
            float roll = 0f;
            if (m.leapStart >= 0f && m.spin != 0f)
            {
                float lu = (time - m.leapStart) / Mathf.Max(leapDuration, 0.1f);
                roll = m.spin * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.75f, lu));
            }
            m.t.rotation = m.heading * Quaternion.Euler(0f, 0f, roll);

            // Body: beat rate from the real speed, bend into turns, glide in the air, strong strokes before a leap.
            bool above = l.y > surfaceY;
            if (m.swim != null)
            {
                Vector3 oldFwd = Flatten(m.swim.transform.forward);
                m.swim.Speed01 = Mathf.Clamp01(moved.magnitude / dt / Mathf.Max(speed * 1.4f, 1e-3f));
                float yawRate = Vector3.SignedAngle(Flatten(prevForward[i]), oldFwd, up) / dt;
                m.swim.Turn = Mathf.Lerp(m.swim.Turn, Mathf.Clamp(yawRate / 90f, -1f, 1f), 1f - Mathf.Exp(-2f * dt));
                m.swim.Airborne = above;
                float lu = m.leapStart >= 0f ? (time - m.leapStart) / Mathf.Max(leapDuration, 0.1f) : 1f;
                m.swim.Boost = m.leapStart >= 0f && lu < 0.35f ? 1f : 0f;
                prevForward[i] = oldFwd;
            }

            // Spray where it breaks the surface, on the way out and on the way back in.
            if (above != m.above && splash != null)
            {
                Vector3 sl = ToZone(pos); sl.y = surfaceY;
                Splash(FromZone(sl), m.length, above);
            }
            m.above = above;
        }
    }

    /// <summary>
    /// Puts the model under a new pivot object at the centre of its mesh, head toward the pivot's +Z.
    /// If length is above 0, the pivot is scaled so the dolphin is that long.
    /// </summary>
    Transform Wrap(Transform model, string name, float length)
    {
        var pivot = new GameObject(name).transform;
        pivot.SetParent(model.parent, false);
        Bounds b = WorldBounds(model);
        pivot.SetPositionAndRotation(b.center, Quaternion.identity);
        model.SetParent(pivot, true);
        FishAxis.AlignHeadToZ(model, pivot);
        if (modelYawOffset != 0f)
            model.RotateAround(pivot.position, Vector3.up, modelYawOffset);

        b = WorldBounds(model);
        model.position -= b.center - pivot.position;
        if (length > 0f && b.size.z > 1e-5f)
            pivot.localScale = Vector3.one * (length / b.size.z);
        return pivot;
    }

    static Bounds WorldBounds(Transform t)
    {
        bool any = false;
        Bounds b = new Bounds(t.position, Vector3.zero);
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    /// <summary>About the size of a typical shark, so the dolphins fit the scene.</summary>
    static float DefaultLength()
    {
        var sizes = new List<float>();
        foreach (var s in FindObjectsByType<SharkOrbit>())
        {
            Vector3 v = WorldBounds(s.transform).size;
            sizes.Add(Mathf.Max(v.x, v.y, v.z));
        }
        sizes.RemoveAll(s => s <= 0f);
        if (sizes.Count == 0)
            return 300f;
        sizes.Sort();
        return sizes[sizes.Count / 2];
    }

    /// <summary>Dolphin roots in the scene: objects named namePrefix..., not nested in another one.</summary>
    public static List<Transform> FindDolphins(string namePrefix)
    {
        var result = new List<Transform>();
        if (string.IsNullOrEmpty(namePrefix))
            return result;
        foreach (var t in FindObjectsByType<Transform>())
        {
            if (!Is(t, namePrefix) || t.GetComponent<DolphinPod>() != null
                || t.GetComponentInChildren<Renderer>() == null) continue;
            bool nested = false;
            for (var p = t.parent; p != null; p = p.parent)
                if (Is(p, namePrefix)) { nested = true; break; }
            if (!nested) result.Add(t);
        }
        result.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return result;
    }

    static bool Is(Transform t, string prefix) =>
        t.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase);

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.9f, 1f);
        if (Application.isPlaying)
        {
            Gizmos.matrix = Matrix4x4.TRS(zoneCenter, Quaternion.LookRotation(zoneAxes[2], zoneAxes[1]), Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, zoneHalf * 2f);
            Gizmos.matrix = Matrix4x4.identity;
        }
        else
            Gizmos.DrawWireCube(swimArea.center, swimArea.size);
        if (Application.isPlaying)
            Gizmos.DrawWireSphere(leaderPos, podRadius * baseLength);

        // The water the dolphins may use: outline of the allowed cells, at the surface.
        if (Application.isPlaying && useGrid && allowedCells != null)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f);
            float y = FromZone(new Vector3(0f, surfaceY, 0f)).y;
            for (int i = 0; i < allowedCells.Length; i++)
            {
                if (!allowedCells[i]) continue;
                int ix = i % nx, iz = i / nx;
                bool edge = !allowedCells[i - 1] || !allowedCells[i + 1] || !allowedCells[i - nx] || !allowedCells[i + nx];
                if (edge)
                    Gizmos.DrawCube(new Vector3(gx0 + (ix + 0.5f) * cell, y, gz0 + (iz + 0.5f) * cell), new Vector3(cell, cell * 0.2f, cell));
            }
        }
    }
}
