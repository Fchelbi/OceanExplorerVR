using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One sea turtle swimming on its own: it picks a new destination inside its swim area, turns toward
/// it smoothly (banking in the turns), keeps its distance from the other turtles, and paddles with
/// its flippers. The flippers are animated in Play mode by turning the static model into a skinned
/// mesh at runtime (one body bone and four flipper bones). The model file is never modified.
/// Usually added and configured by SeaTurtleManager.
/// </summary>
public class SeaTurtleSwim : MonoBehaviour
{
    static readonly List<SeaTurtleSwim> All = new List<SeaTurtleSwim>();

    [Header("Swimming")]
    [Tooltip("World-space box this turtle stays inside.")]
    public Bounds swimArea = new Bounds(Vector3.zero, new Vector3(2000f, 600f, 2000f));

    [Tooltip("Average swimming speed, in units per second.")]
    public float speed = 60f;

    [Tooltip("Maximum turning speed, in degrees per second.")]
    public float turnRate = 20f;

    [Tooltip("Maximum nose up or down angle while swimming, in degrees.")]
    public float maxPitch = 20f;

    [Tooltip("Other turtles closer than this push this turtle away.")]
    public float personalSpace = 400f;

    [Tooltip("Maximum roll in turns, in degrees.")]
    public float maxBank = 25f;

    [Header("Flippers")]
    [Tooltip("Seconds per flipper stroke.")]
    public float strokePeriod = 3f;

    [Tooltip("Up and down angle of the front flippers, in degrees.")]
    public float frontFlapAngle = 35f;

    [Tooltip("Paddle angle of the rear flippers, in degrees.")]
    public float rearFlapAngle = 15f;

    [Tooltip("Rotation that turns the model so its head faces forward (+Z). (0, 90, 0) fits seaturtle3dmodel.")]
    public Vector3 modelRotationOffset = new Vector3(0f, 90f, 0f);

    [Tooltip("Seed for this turtle's random choices. 0 picks one at random.")]
    public int seed = 0;

    System.Random rng;
    Vector3 heading;
    Vector3 target;
    float retargetTime;
    float strokePhase;
    float bank;
    float yaw;

    // Flipper rig
    Transform[] flipperBones;           // FrontA, FrontB, RearA, RearB
    float[] flipperSide;                // +1 or -1 along the side axis
    readonly List<MeshRenderer> hiddenRenderers = new List<MeshRenderer>();
    readonly List<GameObject> skinnedObjects = new List<GameObject>();
    Vector3 axisForward, axisSide, axisUp;  // swim-frame axes in this object's local space

    /// <summary>Current world position of the destination this turtle is swimming to.</summary>
    public Vector3 Target => target;

    void OnEnable()
    {
        All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
    }

    void Start()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        strokePhase = Rand01();
        heading = transform.rotation * Quaternion.Inverse(Quaternion.Euler(modelRotationOffset)) * Vector3.forward;
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-6f)
            heading = Vector3.forward;
        heading.Normalize();
        yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        PickTarget();
        BuildFlipperRig();
    }

    void OnDestroy()
    {
        foreach (var go in skinnedObjects)
            if (go != null) Destroy(go);
        foreach (var mr in hiddenRenderers)
            if (mr != null) mr.enabled = true;
    }

    float Rand01() => (float)rng.NextDouble();
    float Range(float a, float b) => a + (b - a) * Rand01();

    // ---------------------------------------------------------------- swimming

    void PickTarget()
    {
        Vector3 pos = transform.position;
        Vector3 ext = swimArea.extents * 0.85f;
        float minTravel = Mathf.Min(swimArea.size.x, swimArea.size.z) * 0.25f;

        Vector3 best = swimArea.center;
        float bestScore = float.MinValue;
        for (int i = 0; i < 16; i++)
        {
            Vector3 p = swimArea.center + new Vector3(Range(-ext.x, ext.x), Range(-ext.y, ext.y), Range(-ext.z, ext.z));
            Vector3 to = p - pos;
            float score = 0f;

            // Stay away from where the other turtles are and where they are going.
            float nearest = float.MaxValue;
            foreach (var other in All)
            {
                if (other == this) continue;
                nearest = Mathf.Min(nearest, Vector3.Distance(p, other.transform.position));
                nearest = Mathf.Min(nearest, Vector3.Distance(p, other.target));
            }
            if (nearest < float.MaxValue) score += nearest;

            // Avoid tiny hops and sharp U-turns.
            if (to.magnitude < minTravel) score -= minTravel * 2f;
            score += Vector3.Dot(heading, to.normalized) * minTravel * 0.5f;

            if (score > bestScore)
            {
                bestScore = score;
                best = p;
            }
        }

        target = best;
        float travelTime = Vector3.Distance(pos, target) / Mathf.Max(speed, 0.01f);
        retargetTime = Time.time + travelTime * Range(1.2f, 1.8f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        strokePhase += dt / Mathf.Max(strokePeriod, 0.1f);
        float s = strokePhase * 2f * Mathf.PI;
        float downstroke = -Mathf.Cos(s);              // +1 in the middle of the power stroke

        Vector3 pos = transform.position;
        float arrive = Mathf.Max(speed * 2f, personalSpace * 0.25f);
        if ((target - pos).sqrMagnitude < arrive * arrive || Time.time > retargetTime)
            PickTarget();

        // Steering: toward the target, away from neighbours, back inside the area.
        Vector3 desired = (target - pos).normalized;

        Vector3 push = Vector3.zero;
        foreach (var other in All)
        {
            if (other == this) continue;
            Vector3 d = pos - other.transform.position;
            float dist = d.magnitude;
            if (dist > 1e-3f && dist < personalSpace)
                push += d / dist * (1f - dist / personalSpace);
        }
        desired += push * 2f;

        Vector3 local = pos - swimArea.center;
        Vector3 ext = swimArea.extents;
        for (int a = 0; a < 3; a++)
        {
            float limit = ext[a] * 0.9f;
            if (local[a] > limit) desired[a] -= (local[a] - limit) / Mathf.Max(ext[a] * 0.1f, 1e-3f);
            else if (local[a] < -limit) desired[a] += (-limit - local[a]) / Mathf.Max(ext[a] * 0.1f, 1e-3f);
        }

        desired = ClampPitch(desired.sqrMagnitude > 1e-6f ? desired.normalized : heading, maxPitch);
        Vector3 newHeading = ClampPitch(Vector3.RotateTowards(heading, desired, turnRate * Mathf.Deg2Rad * dt, 0f), maxPitch);

        float newYaw = Mathf.Atan2(newHeading.x, newHeading.z) * Mathf.Rad2Deg;
        float yawRate = Mathf.DeltaAngle(yaw, newYaw) / dt;
        yaw = newYaw;
        heading = newHeading;

        bank = Mathf.Lerp(bank, Mathf.Clamp(yawRate * 1.5f, -maxBank, maxBank), 1f - Mathf.Exp(-2f * dt));

        float surge = 1f + 0.35f * downstroke;
        pos += heading * (speed * surge * dt);

        float pitchBob = -3f * downstroke;            // nose lifts a little on each power stroke
        Quaternion swim = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(pitchBob, 0f, bank);
        transform.SetPositionAndRotation(pos, swim * Quaternion.Euler(modelRotationOffset));

        AnimateFlippers(s);
    }

    static Vector3 ClampPitch(Vector3 dir, float maxDeg)
    {
        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
        flat.Normalize();
        float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -maxDeg, maxDeg);
        float r = pitch * Mathf.Deg2Rad;
        return flat * Mathf.Cos(r) + Vector3.up * Mathf.Sin(r);
    }

    // ---------------------------------------------------------------- flippers

    void AnimateFlippers(float s)
    {
        if (flipperBones == null) return;

        float flap = Mathf.Sin(s);                    // +1 tips up, -1 tips down
        float sweepBack = -Mathf.Cos(s);              // swept back during the downstroke
        float rear = Mathf.Sin(s + Mathf.PI * 0.5f);

        for (int i = 0; i < 4; i++)
        {
            float side = flipperSide[i];
            Quaternion r;
            if (i < 2)
                r = Quaternion.AngleAxis(sweepBack * frontFlapAngle * 0.45f * side, axisUp)
                  * Quaternion.AngleAxis(-side * flap * frontFlapAngle, axisForward);
            else
                r = Quaternion.AngleAxis(rear * rearFlapAngle * side, axisUp)
                  * Quaternion.AngleAxis(-side * rear * rearFlapAngle * 0.5f, axisForward);
            flipperBones[i].localRotation = r;
        }
    }

    class RigData
    {
        public Vector3[] pivots;                     // root-space positions of the 4 flipper bones
        public float[] sides;
        public readonly Dictionary<Mesh, Mesh> skinned = new Dictionary<Mesh, Mesh>();
        public readonly Dictionary<Mesh, Bounds> bounds = new Dictionary<Mesh, Bounds>();
    }

    static readonly Dictionary<string, RigData> RigCache = new Dictionary<string, RigData>();

    void BuildFlipperRig()
    {
        var parts = new List<MeshFilter>();
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh != null && mr != null && mr.enabled && mf.sharedMesh.isReadable)
                parts.Add(mf);
        }
        if (parts.Count == 0) return;   // not readable: the turtle still swims, without flipper motion

        Quaternion inv = Quaternion.Inverse(Quaternion.Euler(modelRotationOffset));
        axisForward = inv * Vector3.forward;
        axisSide = inv * Vector3.right;
        axisUp = inv * Vector3.up;

        var partToRoot = new Matrix4x4[parts.Count];
        var keyBuilder = new System.Text.StringBuilder();
        for (int i = 0; i < parts.Count; i++)
        {
            partToRoot[i] = transform.worldToLocalMatrix * parts[i].transform.localToWorldMatrix;
            keyBuilder.Append(parts[i].sharedMesh.GetHashCode()).Append('|');
        }
        keyBuilder.Append(modelRotationOffset);
        string key = keyBuilder.ToString();

        if (!RigCache.TryGetValue(key, out var rig))
        {
            rig = CreateRig(parts, partToRoot, axisForward, axisSide, axisUp);
            RigCache[key] = rig;
        }

        // Bones: one body bone at the root, four flipper bones at the shoulders.
        var body = new GameObject("TurtleBone_Body").transform;
        body.SetParent(transform, false);
        flipperBones = new Transform[4];
        flipperSide = rig.sides;
        var bones = new Transform[5];
        bones[0] = body;
        string[] names = { "TurtleBone_FrontA", "TurtleBone_FrontB", "TurtleBone_RearA", "TurtleBone_RearB" };
        for (int i = 0; i < 4; i++)
        {
            var b = new GameObject(names[i]).transform;
            b.SetParent(transform, false);
            b.localPosition = rig.pivots[i];
            flipperBones[i] = b;
            bones[i + 1] = b;
        }
        skinnedObjects.Add(body.gameObject);
        foreach (var b in flipperBones) skinnedObjects.Add(b.gameObject);

        // Niveaux de détail (LODGroup) : chaque niveau reçoit sa version animée, et le LODGroup est
        // redirigé vers ces versions animées (sinon les 3 niveaux s'afficheraient en même temps).
        var animes = new Dictionary<Renderer, Renderer>();
        for (int p = 0; p < parts.Count; p++)
        {
            var mf = parts[p];
            var mr = mf.GetComponent<MeshRenderer>();
            var go = new GameObject(mf.name + "_Skinned");
            bool dansLod = mf.GetComponentInParent<LODGroup>() != null;
            go.transform.SetParent(dansLod ? mf.transform.parent : transform, false);
            go.layer = mf.gameObject.layer;
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = rig.skinned[mf.sharedMesh];
            smr.bones = bones;
            smr.rootBone = body;
            smr.sharedMaterials = mr.sharedMaterials;
            smr.shadowCastingMode = mr.shadowCastingMode;
            smr.receiveShadows = mr.receiveShadows;
            smr.localBounds = rig.bounds[mf.sharedMesh];
            smr.skinnedMotionVectors = false;

            mr.enabled = false;
            hiddenRenderers.Add(mr);
            skinnedObjects.Add(go);
            animes[mr] = smr;
        }
        foreach (var lg in GetComponentsInChildren<LODGroup>())
        {
            var lods = lg.GetLODs();
            for (int l = 0; l < lods.Length; l++)
            {
                var rs = lods[l].renderers;
                for (int k = 0; k < rs.Length; k++)
                    if (rs[k] != null && animes.TryGetValue(rs[k], out var a)) rs[k] = a;
                lods[l].renderers = rs;
            }
            lg.SetLODs(lods);
            lg.RecalculateBounds();
        }
    }

    static RigData CreateRig(List<MeshFilter> parts, Matrix4x4[] partToRoot, Vector3 F, Vector3 S, Vector3 U)
    {

        var rootVerts = new Vector3[parts.Count][];
        float minF = float.MaxValue, maxF = float.MinValue, maxSide = 0f;
        for (int p = 0; p < parts.Count; p++)
        {
            var v = parts[p].sharedMesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 r = partToRoot[p].MultiplyPoint3x4(v[i]);
                v[i] = r;
                float f = Vector3.Dot(r, F);
                minF = Mathf.Min(minF, f);
                maxF = Mathf.Max(maxF, f);
                maxSide = Mathf.Max(maxSide, Mathf.Abs(Vector3.Dot(r, S)));
            }
            rootVerts[p] = v;
        }

        float length = maxF - minF;
        float split = (minF + maxF) * 0.5f - 0.05f * length;   // front flippers sit ahead of this
        float onset = 0.62f * maxSide;                          // where the shell ends and flippers begin

        float maxSideRear = onset;
        foreach (var v in rootVerts)
            foreach (var r in v)
                if (Vector3.Dot(r, F) <= split)
                    maxSideRear = Mathf.Max(maxSideRear, Mathf.Abs(Vector3.Dot(r, S)));
        maxSideRear = Mathf.Max(maxSideRear, onset + 0.05f * maxSide);
        float rearOnset = onset + 0.4f * (maxSideRear - onset);   // keeps the rear edge of the shell still

        // Bone index for a vertex (1..4) and its weight.
        int Region(Vector3 r, out float w)
        {
            float f = Vector3.Dot(r, F);
            float sd = Vector3.Dot(r, S);
            bool front = f > split;
            float inner = front ? onset : rearOnset;
            float outer = front ? maxSide : maxSideRear;
            w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, outer, Mathf.Abs(sd)));
            return (front ? 1 : 3) + (sd >= 0f ? 0 : 1);
        }

        // Pivots: at the flipper root, centred on where each flipper is along the body.
        var sumF = new float[5];
        var sumU = new float[5];
        var sumW = new float[5];
        foreach (var v in rootVerts)
            foreach (var r in v)
            {
                int b = Region(r, out float w);
                if (w <= 0f) continue;
                sumF[b] += Vector3.Dot(r, F) * w;
                sumU[b] += Vector3.Dot(r, U) * w;
                sumW[b] += w;
            }

        var rig = new RigData { pivots = new Vector3[4], sides = new float[] { 1f, -1f, 1f, -1f } };
        for (int i = 0; i < 4; i++)
        {
            int b = i + 1;
            float f = sumW[b] > 0f ? sumF[b] / sumW[b] : (i < 2 ? maxF : minF) * 0.5f;
            float u = sumW[b] > 0f ? sumU[b] / sumW[b] : 0f;
            rig.pivots[i] = F * f + U * u + S * (rig.sides[i] * (i < 2 ? onset : rearOnset));
        }

        for (int p = 0; p < parts.Count; p++)
        {
            var original = parts[p].sharedMesh;
            if (rig.skinned.ContainsKey(original)) continue;

            var v = rootVerts[p];
            var weights = new BoneWeight[v.Length];
            Bounds bounds = new Bounds(v.Length > 0 ? v[0] : Vector3.zero, Vector3.zero);
            for (int i = 0; i < v.Length; i++)
            {
                int b = Region(v[i], out float w);
                weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1f - w, boneIndex1 = b, weight1 = w };
                bounds.Encapsulate(v[i]);
            }
            bounds.Expand(maxSide);

            var bindposes = new Matrix4x4[5];
            bindposes[0] = partToRoot[p];
            for (int i = 0; i < 4; i++)
                bindposes[i + 1] = Matrix4x4.Translate(-rig.pivots[i]) * partToRoot[p];

            var mesh = Object.Instantiate(original);
            mesh.name = original.name + " (turtle skinned)";
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.UploadMeshData(false);
            rig.skinned[original] = mesh;
            rig.bounds[original] = bounds;
        }
        return rig;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.6f);
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
        if (Application.isPlaying)
            Gizmos.DrawLine(transform.position, target);
    }
}
