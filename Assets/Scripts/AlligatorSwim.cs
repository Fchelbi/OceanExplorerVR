using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes a static (unrigged) alligator or crocodile model swim like the real animal.
///
/// In Play mode it builds a skeleton for the model on its own: it traces the spine from the snout
/// to the tip of the tail (the tail may be curled in the model's pose), finds the four legs, and
/// turns the model's meshes into skinned meshes driven by those bones (skinning runs on the GPU).
/// The animal then roams around where it was placed, alternating cruising, gliding, hovering and
/// short bursts: the tail drives a travelling wave that grows toward its tip, the body bends into
/// the turns, the head stays steady and looks around, and the legs fold back against the body when
/// swimming and paddle slowly when hovering.
///
/// Put it on the root of the alligator (the object the model was dropped in as). The model files
/// are never changed: the original renderers are put back when the component is disabled.
/// </summary>
[DisallowMultipleComponent]
public class AlligatorSwim : MonoBehaviour
{
    static readonly List<AlligatorSwim> All = new List<AlligatorSwim>();

    [Header("Area")]
    [Tooltip("How far from its starting point the alligator roams, in body lengths.")]
    public float roamRadius = 4f;
    [Tooltip("How far above and below its starting depth it roams, in body lengths.")]
    public float roamDepth = 0.8f;
    [Tooltip("Other alligators closer than this, in body lengths, push this one away.")]
    public float personalSpace = 2.5f;

    [Header("Swimming")]
    [Tooltip("Cruising speed, in body lengths per second.")]
    public float cruiseSpeed = 0.3f;
    [Tooltip("Maximum turning speed when cruising, in degrees per second.")]
    public float turnRate = 20f;
    [Tooltip("Maximum nose up or down angle, in degrees.")]
    public float maxPitch = 12f;
    [Tooltip("Maximum roll in turns, in degrees.")]
    public float maxBank = 8f;

    [Header("Tail")]
    [Tooltip("Tail beats per second when cruising.")]
    public float tailBeatFrequency = 0.7f;
    [Tooltip("Side movement of the tail tip when cruising, as a fraction of body length.")]
    [Range(0f, 0.35f)] public float tailAmplitude = 0.13f;
    [Tooltip("Number of waves along the body.")]
    public float wavesAlongBody = 0.85f;

    [Header("Legs")]
    [Tooltip("Largest angle a leg turns when it folds back against the body, in degrees.")]
    [Range(0f, 140f)] public float maxLegFold = 120f;
    [Tooltip("Leg paddling angle when hovering, in degrees.")]
    [Range(0f, 45f)] public float paddleAngle = 22f;

    [Header("Rig")]
    [Tooltip("Number of bones along the spine. More bend more smoothly.")]
    [Range(8, 40)] public int spineBones = 22;
    [Tooltip("Seed for this alligator's random choices. 0 picks one at random.")]
    public int seed = 0;

    // ---------------------------------------------------------------- rig data (shared per model)

    const int Samples = 48;          // points along the spine

    class Leg
    {
        public int parentBone;
        public Vector3 hip;          // root-local
        public Quaternion fold;      // in the parent bone's local frame (about its up axis)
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

    // ---------------------------------------------------------------- per instance

    enum State { Cruise, Glide, Hover, Burst }

    Rig rig;
    System.Threading.Tasks.Task<Rig> pending;
    Mesh[] sourceMeshes;
    MeshFilter[] pendingFilters;
    MeshRenderer[] pendingRenderers;
    MeshRenderer[] originalRenderers;
    GameObject rigRoot;
    readonly List<GameObject> skinnedObjects = new List<GameObject>();
    Transform[] bones;
    Vector3[] work, posed;

    System.Random rng;
    Bounds area;
    float bodyLength;            // world units
    Vector3 anchorWorld;
    Vector3 heading;
    float yaw, bank, bend, startTime;
    float speed, phase, freq, amp, fold, paddle, paddlePhase;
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

        var filters = new List<MeshFilter>();
        var renderers = new List<MeshRenderer>();
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh == null || mr == null || !mr.enabled) continue;
            if (!mf.sharedMesh.isReadable)
            {
                Debug.LogWarning($"AlligatorSwim: mesh '{mf.sharedMesh.name}' on {name} is not readable, it is left out.", this);
                continue;
            }
            filters.Add(mf);
            renderers.Add(mr);
        }
        if (filters.Count == 0)
        {
            Debug.LogWarning($"AlligatorSwim: {name} has no readable mesh to animate.", this);
            enabled = false;
            return;
        }

        var meshes = new Mesh[filters.Count];
        var partToRoot = new Matrix4x4[filters.Count];
        Vector3 up = transform.InverseTransformDirection(Vector3.up).normalized;
        var key = new System.Text.StringBuilder();
        key.Append(spineBones).Append('|').Append(maxLegFold).Append('|')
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
            float foldWanted = maxLegFold;
            pending = System.Threading.Tasks.Task.Run(() => BuildRig(data, partToRoot, up, bonesWanted, foldWanted));
            Cache[key.ToString()] = pending;
        }
        sourceMeshes = meshes;
        pendingFilters = filters.ToArray();
        pendingRenderers = renderers.ToArray();
    }

    /// <summary>Second half of the setup, once the rig is built: bones, skinned renderers, swimming state.</summary>
    void FinishSetup()
    {
        var task = pending;
        pending = null;
        if (task.IsFaulted || task.Result == null)
        {
            if (task.IsFaulted) Debug.LogException(task.Exception, this);
            Debug.LogWarning($"AlligatorSwim: could not find the body shape of {name}.", this);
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

        // Swimming state.
        startTime = Mathf.Max(Time.time, 1e-4f);
        bodyLength = rig.length * Mathf.Abs(transform.lossyScale.x);
        Vector3 anchorLocal = SpinePoint(rig, rig.anchor);
        anchorWorld = transform.TransformPoint(anchorLocal);
        area = new Bounds(anchorWorld, new Vector3(2f * roamRadius * bodyLength, 2f * roamDepth * bodyLength, 2f * roamRadius * bodyLength));
        heading = transform.TransformDirection(rig.forward);
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-6f) heading = Vector3.forward;
        heading.Normalize();
        yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        speed = 0f;
        phase = Range(0f, 2f * Mathf.PI);
        paddlePhase = Range(0f, 2f * Mathf.PI);
        freq = tailBeatFrequency * 0.5f;
        amp = 0f;
        fold = 0f;
        paddle = 0f;
        bend = 0f;
        bank = 0f;
        EnterState(State.Cruise);
        PickTarget();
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
        float d = next switch
        {
            State.Cruise => Range(6f, 14f),
            State.Glide => Range(3f, 6f),
            State.Hover => Range(4f, 9f),
            _ => Range(1.5f, 2.8f),
        };
        stateEnd = Time.time + d;
    }

    State NextState()
    {
        float r = Rand01();
        switch (state)
        {
            case State.Cruise: return r < 0.45f ? State.Glide : r < 0.7f ? State.Hover : r < 0.85f ? State.Burst : State.Cruise;
            case State.Glide: return r < 0.6f ? State.Cruise : State.Hover;
            case State.Hover: return r < 0.7f ? State.Cruise : State.Burst;
            default: return r < 0.7f ? State.Glide : State.Cruise;
        }
    }

    void PickTarget()
    {
        Vector3 pos = anchorWorld;
        Vector3 ext = area.extents * 0.85f;
        float minTravel = Mathf.Min(area.size.x, area.size.z) * 0.25f;
        Vector3 best = area.center;
        float bestScore = float.MinValue;
        for (int i = 0; i < 12; i++)
        {
            Vector3 p = area.center + new Vector3(Range(-ext.x, ext.x), Range(-ext.y, ext.y), Range(-ext.z, ext.z));
            Vector3 to = p - pos;
            float score = 0f;
            foreach (var other in All)
            {
                if (other == this || other.rig == null) continue;
                score = Mathf.Min(score == 0f ? float.MaxValue : score, Vector3.Distance(p, other.anchorWorld));
            }
            if (score == float.MaxValue) score = 0f;
            if (to.magnitude < minTravel) score -= minTravel * 2f;
            score += Vector3.Dot(heading, to.normalized) * minTravel;   // prefer gentle turns
            if (score > bestScore) { bestScore = score; best = p; }
        }
        target = best;
    }

    static float Ease(float current, float goal, float timeConstant, float dt) =>
        Mathf.Lerp(current, goal, 1f - Mathf.Exp(-dt / Mathf.Max(timeConstant, 1e-4f)));

    void Update()
    {
        if (pending != null && pending.IsCompleted) FinishSetup();
        if (rig == null) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (Time.time >= stateEnd) EnterState(NextState());

        // What each behaviour asks of the speed, the tail and the legs.
        float goalSpeed, goalFreq, goalAmp, goalFold, goalPaddle;
        switch (state)
        {
            case State.Cruise: goalSpeed = 1f; goalFreq = 1f; goalAmp = 1f; goalFold = 1f; goalPaddle = 0f; break;
            case State.Glide: goalSpeed = 0.35f; goalFreq = 0.3f; goalAmp = 0.18f; goalFold = 0.9f; goalPaddle = 0f; break;
            case State.Hover: goalSpeed = 0.05f; goalFreq = 0.25f; goalAmp = 0.22f; goalFold = 0.2f; goalPaddle = 1f; break;
            default: goalSpeed = 2.2f; goalFreq = 2f; goalAmp = 1.15f; goalFold = 1f; goalPaddle = 0f; break;
        }
        goalSpeed *= cruiseSpeed;
        goalFreq *= tailBeatFrequency;
        goalAmp *= tailAmplitude;

        // Water: quick to push, slow to coast to a stop.
        speed = Ease(speed, goalSpeed, goalSpeed > speed ? 1.2f : 3f, dt);
        freq = Ease(freq, goalFreq, 1f, dt);
        amp = Ease(amp, goalAmp, 0.7f, dt);
        fold = Ease(fold, goalFold, 0.6f, dt);
        paddle = Ease(paddle, goalPaddle, 0.8f, dt);
        phase = Mathf.Repeat(phase + 2f * Mathf.PI * freq * dt, 2f * Mathf.PI);
        paddlePhase = Mathf.Repeat(paddlePhase + 2f * Mathf.PI * 0.45f * dt, 2f * Mathf.PI);

        Steer(dt);
        PoseBody();
    }

    void Steer(float dt)
    {
        float lw = bodyLength;
        Vector3 pos = anchorWorld;
        if ((target - pos).sqrMagnitude < (lw * 1.5f) * (lw * 1.5f))
            PickTarget();

        Vector3 desired = (target - pos).normalized;
        float space = personalSpace * lw;
        foreach (var other in All)
        {
            if (other == this || other.rig == null) continue;
            Vector3 d = pos - other.anchorWorld;
            float dist = d.magnitude;
            if (dist > 1e-3f && dist < space)
                desired += d / dist * (1f - dist / space) * 2f;
        }
        Vector3 local = pos - area.center;
        Vector3 ext = area.extents;
        for (int a = 0; a < 3; a++)
        {
            float limit = ext[a] * 0.8f;
            float soft = Mathf.Max(ext[a] * 0.2f, 1e-3f);
            if (local[a] > limit) desired[a] -= (local[a] - limit) / soft;
            else if (local[a] < -limit) desired[a] += (-limit - local[a]) / soft;
        }

        // Turning needs speed (the tail steers), though the legs turn it slowly when hovering.
        float speedShare = Mathf.Clamp01(speed / Mathf.Max(cruiseSpeed, 1e-3f));
        float turn = turnRate * Mathf.Lerp(0.35f, 1.2f, speedShare);
        desired = ClampPitch(desired.sqrMagnitude > 1e-6f ? desired.normalized : heading, maxPitch * speedShare);
        heading = ClampPitch(Vector3.RotateTowards(heading, desired, turn * Mathf.Deg2Rad * dt, 0f), maxPitch);

        float newYaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        float yawRate = Mathf.DeltaAngle(yaw, newYaw) / dt;   // degrees per second, + = right
        yaw = newYaw;

        // Body curve along the path (curvature = turn rate / speed), and a slight roll into the turn.
        float curvature = yawRate * Mathf.Deg2Rad / (Mathf.Max(speed, 0.12f) * rig.length);
        curvature = Mathf.Clamp(curvature, -1.4f / rig.length, 1.4f / rig.length);
        bend = Ease(bend, curvature, 0.35f, dt);
        float roll = Mathf.Clamp(-yawRate * 0.6f, -maxBank, maxBank)
                     + 1.5f * (amp / Mathf.Max(tailAmplitude, 1e-3f)) * Mathf.Sin(phase + 0.6f);
        bank = Ease(bank, roll, 0.5f, dt);

        float surge = 1f + 0.12f * (amp / Mathf.Max(tailAmplitude, 1e-3f)) * Mathf.Sin(2f * phase);
        anchorWorld += heading * (speed * surge * lw * dt);
        float bob = 0.012f * lw * Mathf.Sin((Time.time + noiseSeed) * 2f * Mathf.PI * 0.18f);

        Quaternion modelToTravel = Quaternion.Inverse(Quaternion.LookRotation(rig.forward, rig.up));
        Quaternion rot = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(0f, 0f, bank) * modelToTravel;
        transform.rotation = rot;
        Vector3 anchorOffset = transform.TransformPoint(SpinePoint(rig, rig.anchor)) - transform.position;
        transform.position = anchorWorld + Vector3.up * bob - anchorOffset;
    }

    void PoseBody()
    {
        float L = rig.length;
        float ds = L / (Samples - 1);
        float sa = rig.anchor * ds;
        float t = Time.time + noiseSeed;

        // Head slowly looks around, less when swimming hard.
        float look = (Mathf.PerlinNoise(t * 0.12f, 0.3f) - 0.5f) * 2f * 10f * Mathf.Deg2Rad
                     * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(amp / Mathf.Max(tailAmplitude, 1e-3f)));
        float lookTan = Mathf.Tan(look);

        // Lateral offsets wanted along the body (+ = right), on a straight body along forward.
        for (int j = 0; j < Samples; j++)
        {
            float s = j * ds;
            float u = s / L;
            float tail = Mathf.Clamp01((u - 0.22f) / 0.78f);
            float env = 0.04f + 0.96f * Mathf.Pow(tail, 1.6f);
            float y = amp * L * env * Mathf.Sin(2f * Mathf.PI * wavesAlongBody * u - phase);
            float d = s - sa;
            y += 0.5f * bend * d * d;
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
        float blend = Mathf.SmoothStep(0f, 1f, (Time.time - startTime) / 2f);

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
            Vector3 pos = anchorFlat + rig.forward * p.x + rig.right * p.y + rig.up * h;
            Vector3 fwd = rig.forward * tan.x + rig.right * tan.y;
            Quaternion rot = Quaternion.LookRotation(fwd.sqrMagnitude > 1e-12f ? fwd : rig.forward, rig.up);
            bones[b].SetLocalPositionAndRotation(Vector3.Lerp(rig.restPos[b], pos, blend),
                                                 Quaternion.Slerp(rig.restRot[b], rot, blend));
        }

        for (int i = 0; i < rig.legs.Length; i++)
        {
            var leg = rig.legs[i];
            var parent = bones[leg.parentBone];
            Quaternion restRot = rig.restRot[leg.parentBone];
            Vector3 offset = Quaternion.Inverse(restRot) * (leg.hip - rig.restPos[leg.parentBone]);
            // Hind legs push, front legs mostly steer; left and right alternate.
            float stroke = Mathf.Sin(paddlePhase + (leg.side > 0f ? 0f : Mathf.PI) + (leg.hind ? 0f : Mathf.PI * 0.5f));
            float paddleDeg = paddle * paddleAngle * (leg.hind ? 1f : 0.45f) * stroke * leg.side;
            Quaternion legRot = Quaternion.Slerp(Quaternion.identity, leg.fold, fold * blend)
                                * Quaternion.AngleAxis(paddleDeg * blend, Vector3.up);
            bones[rig.boneS.Length + i].SetLocalPositionAndRotation(
                parent.localPosition + parent.localRotation * offset, parent.localRotation * legRot);
        }
    }

    static Vector3 SpinePoint(Rig r, int j) => r.a1 * r.plane[j].x + r.a2 * r.plane[j].y + r.up * r.height[j];

    static Vector3 ClampPitch(Vector3 dir, float maxDeg)
    {
        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
        flat.Normalize();
        float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -maxDeg, maxDeg);
        float r = pitch * Mathf.Deg2Rad;
        return flat * Mathf.Cos(r) + Vector3.up * Mathf.Sin(r);
    }

    // ---------------------------------------------------------------- building the rig

    static Rig BuildRig(MeshData[] meshes, Matrix4x4[] partToRoot, Vector3 up, int spineBones, float maxLegFold)
    {
        var rig = new Rig { up = up };
        rig.a1 = Vector3.Cross(up, Mathf.Abs(up.x) < 0.9f ? Vector3.right : Vector3.forward).normalized;
        rig.a2 = Vector3.Cross(up, rig.a1).normalized;
        Vector3 a1 = rig.a1, a2 = rig.a2;

        // Every vertex in root space.
        var verts = new Vector3[meshes.Length][];
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int p = 0; p < meshes.Length; p++)
        {
            var v = (Vector3[])meshes[p].vertices.Clone();
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = partToRoot[p].MultiplyPoint3x4(v[i]);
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

            Vector3 restDir = Vector3.ProjectOnPlane(tip - hip, up);
            Vector3 back = -TangentAt(s);
            Vector3 outward = Vector3.Cross(up, -back).normalized * side;   // right of forward, times side
            Vector3 tuck = (back * Mathf.Cos(18f * Mathf.Deg2Rad) + outward * Mathf.Sin(18f * Mathf.Deg2Rad)).normalized;
            float angle = restDir.sqrMagnitude > 1e-12f ? Vector3.SignedAngle(restDir, tuck, up) : 0f;
            angle = Mathf.Clamp(angle, -maxLegFold, maxLegFold);
            int parent = Mathf.Clamp(Mathf.RoundToInt(s / L * (nb - 1)), 0, nb - 1);
            Quaternion pr = rig.restRot[parent];
            int index = legs.Count;
            legs.Add(new Leg
            {
                parentBone = parent,
                hip = hip,
                fold = Quaternion.Inverse(pr) * Quaternion.AngleAxis(angle, up) * pr,
                side = side,
            });
            hipS.Add(s);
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
            Gizmos.DrawWireCube(area.center, area.size);
            Gizmos.DrawLine(anchorWorld, target);
            if (bones != null)
                for (int b = 1; b < rig.boneS.Length; b++)
                    Gizmos.DrawLine(bones[b - 1].position, bones[b].position);
        }
    }
}
