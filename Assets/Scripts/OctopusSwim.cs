using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One octopus swimming on its own, by jets: on each pulse its mantle squeezes, its tentacles sweep
/// in and push it forward, then they spread out again while it glides. It leans head first toward
/// where it is going with its tentacles trailing, heads for destinations of its own and keeps away
/// from the other octopuses.
/// Put it on a pivot object whose child is the octopus model, centred on the pivot, head up (+Y):
/// OctopusSwarm sets this up. The mantle and the tentacles move in Play mode by turning the static
/// model into a skinned mesh at runtime (a mantle bone and eight tentacles of three segments);
/// the model file is never modified.
/// </summary>
public class OctopusSwim : MonoBehaviour
{
    static readonly List<OctopusSwim> All = new List<OctopusSwim>();

    [Header("Swimming")]
    [Tooltip("World-space box this octopus stays inside.")]
    public Bounds swimArea = new Bounds(Vector3.zero, new Vector3(2000f, 600f, 2000f));

    [Tooltip("Average swimming speed, in units per second.")]
    public float speed = 60f;

    [Tooltip("Seconds per jet pulse.")]
    public float pulsePeriod = 3.5f;

    [Tooltip("How much the speed rises and falls with each pulse.")]
    [Range(0f, 1f)] public float pulseStrength = 0.8f;

    [Tooltip("Maximum turning speed, in degrees per second.")]
    public float turnRate = 15f;

    [Tooltip("Maximum up or down angle of the swimming direction, in degrees.")]
    public float maxClimb = 35f;

    [Tooltip("Lean of the body toward the direction of travel (head first), in degrees.")]
    public float maxLean = 55f;

    [Tooltip("Other octopuses closer than this push this one away.")]
    public float personalSpace = 600f;

    [Header("Body")]
    [Tooltip("Tentacle sweep, in degrees per segment.")]
    public float tentacleSwing = 14f;

    [Tooltip("How much the mantle squeezes on each pulse (0..0.3).")]
    [Range(0f, 0.3f)] public float mantleSqueeze = 0.08f;

    [Tooltip("Seed for this octopus's random choices. 0 picks one at random.")]
    public int seed = 0;

    const int Tentacles = 8, Segments = 3;

    System.Random rng;
    Vector3 heading;
    Vector3 target;
    float retargetTime;
    float phase;
    float lean;
    float[] tentaclePhase;

    Transform mantle;
    Transform[,] segments;
    Vector3[] tangents;              // bend axis of each tentacle, in pivot space
    readonly List<MeshRenderer> hiddenRenderers = new List<MeshRenderer>();
    readonly List<GameObject> created = new List<GameObject>();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        phase = Range(0f, 1f);
        float yaw = transform.eulerAngles.y * Mathf.Deg2Rad;
        heading = new Vector3(Mathf.Sin(yaw), Range(-0.2f, 0.2f), Mathf.Cos(yaw)).normalized;
        tentaclePhase = new float[Tentacles];
        for (int s = 0; s < Tentacles; s++)
            tentaclePhase[s] = Range(-0.4f, 0.4f);
        PickTarget();
        BuildRig();
    }

    void OnDestroy()
    {
        foreach (var go in created)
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
        float minTravel = Mathf.Min(swimArea.size.x, swimArea.size.z) * 0.2f;

        Vector3 best = swimArea.center;
        float bestScore = float.MinValue;
        for (int i = 0; i < 12; i++)
        {
            Vector3 p = swimArea.center + new Vector3(Range(-ext.x, ext.x), Range(-ext.y, ext.y), Range(-ext.z, ext.z));
            Vector3 to = p - pos;
            float nearest = float.MaxValue;
            foreach (var other in All)
            {
                if (other == this) continue;
                nearest = Mathf.Min(nearest, Vector3.Distance(p, other.transform.position));
                nearest = Mathf.Min(nearest, Vector3.Distance(p, other.target));
            }
            float score = nearest < float.MaxValue ? nearest : 0f;
            if (to.magnitude < minTravel) score -= minTravel * 2f;
            score += Vector3.Dot(heading, to.normalized) * minTravel * 0.5f;
            if (score > bestScore) { bestScore = score; best = p; }
        }
        target = best;
        retargetTime = Time.time + Vector3.Distance(pos, target) / Mathf.Max(speed, 0.01f) * Range(1.2f, 1.8f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        phase += dt / Mathf.Max(pulsePeriod, 0.1f);
        float s = 2f * Mathf.PI * phase;
        float jet = Mathf.Max(0f, Mathf.Sin(s));     // the push: first half of each pulse

        Vector3 pos = transform.position;
        float arrive = Mathf.Max(speed * 3f, personalSpace * 0.3f);
        if ((target - pos).sqrMagnitude < arrive * arrive || Time.time > retargetTime)
            PickTarget();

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
            float limit = ext[a] * 0.85f;
            float soft = Mathf.Max(ext[a] * 0.15f, 1e-3f);
            if (local[a] > limit) desired[a] -= (local[a] - limit) / soft;
            else if (local[a] < -limit) desired[a] += (-limit - local[a]) / soft;
        }

        desired = ClampClimb(desired.sqrMagnitude > 1e-6f ? desired.normalized : heading, maxClimb);
        heading = ClampClimb(Vector3.RotateTowards(heading, desired, turnRate * Mathf.Deg2Rad * dt, 0f), maxClimb);

        // Mean of (1 - k + 2k * jet) over a pulse is about 1 - k + 2k/pi; close enough to 1 for k <= 1.
        float surge = 1f - pulseStrength * 0.5f + pulseStrength * 1.6f * jet;
        pos += heading * (speed * surge * dt);

        // Head first: lean the body toward the direction of travel, more while pushing.
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        if (flat.sqrMagnitude < 1e-6f) flat = transform.forward;
        float wantedLean = maxLean * (0.6f + 0.4f * jet) * Mathf.Clamp01(flat.magnitude);
        wantedLean -= Mathf.Asin(Mathf.Clamp(heading.y, -1f, 1f)) * Mathf.Rad2Deg;   // climbing: stand up
        lean = Mathf.Lerp(lean, Mathf.Clamp(wantedLean, 0f, 85f), 1f - Mathf.Exp(-1.5f * dt));

        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(flat.normalized, Vector3.up) * Quaternion.Euler(lean, 0f, 0f));

        AnimateBody(s);
    }

    static Vector3 ClampClimb(Vector3 dir, float maxDeg)
    {
        Vector3 flat = new Vector3(dir.x, 0f, dir.z);
        if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
        flat.Normalize();
        float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, -maxDeg, maxDeg);
        float r = pitch * Mathf.Deg2Rad;
        return flat * Mathf.Cos(r) + Vector3.up * Mathf.Sin(r);
    }

    void AnimateBody(float s)
    {
        if (segments == null) return;

        // Mantle: squeezes while pushing, swells while gliding.
        float squeeze = Mathf.Sin(s) * mantleSqueeze;
        mantle.localScale = new Vector3(1f - squeeze, 1f + squeeze * 0.6f, 1f - squeeze);

        // Tentacles: sweep in (positive) during the push, spread out while gliding, in a wave to the tips.
        for (int t = 0; t < Tentacles; t++)
            for (int k = 0; k < Segments; k++)
            {
                float wave = Mathf.Sin(s + tentaclePhase[t] - k * 0.9f);
                float angle = tentacleSwing * (0.35f + 0.65f * wave) * (1f + 0.3f * k);
                float sway = 4f * Mathf.Sin(0.7f * s + t * 1.3f + k);
                segments[t, k].localRotation = Quaternion.AngleAxis(angle, tangents[t]) * Quaternion.AngleAxis(sway, Vector3.up);
            }
    }

    // ---------------------------------------------------------------- rig

    class RigData
    {
        public Vector3 rootPos, mantlePos;
        public Vector3[,] pivots;                 // [tentacle, segment] rest positions in pivot space
        public Vector3[] tangents;
        public readonly Dictionary<Mesh, Mesh> skinned = new Dictionary<Mesh, Mesh>();
        public readonly Dictionary<Mesh, Bounds> bounds = new Dictionary<Mesh, Bounds>();
    }

    static readonly Dictionary<string, RigData> RigCache = new Dictionary<string, RigData>();

    static int BoneIndex(int tentacle, int segment) => 2 + tentacle * Segments + segment;

    void BuildRig()
    {
        var parts = new List<MeshFilter>();
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh != null && mr != null && mr.enabled && mf.sharedMesh.isReadable)
                parts.Add(mf);
        }
        if (parts.Count == 0) return;   // not readable: it still swims, without body motion

        var partToRoot = new Matrix4x4[parts.Count];
        var key = new System.Text.StringBuilder();
        for (int i = 0; i < parts.Count; i++)
        {
            partToRoot[i] = transform.worldToLocalMatrix * parts[i].transform.localToWorldMatrix;
            key.Append(parts[i].sharedMesh.GetHashCode()).Append('|');
            for (int c = 0; c < 16; c++)
                key.Append(Mathf.Round(partToRoot[i][c] * 1000f)).Append(',');
        }
        if (!RigCache.TryGetValue(key.ToString(), out var rig))
        {
            rig = CreateRig(parts, partToRoot);
            RigCache[key.ToString()] = rig;
        }

        var bones = new Transform[2 + Tentacles * Segments];
        var root = NewBone("OctopusBone_Root", transform, rig.rootPos);
        mantle = NewBone("OctopusBone_Mantle", root, rig.mantlePos - rig.rootPos);
        bones[0] = root;
        bones[1] = mantle;
        segments = new Transform[Tentacles, Segments];
        tangents = rig.tangents;
        for (int t = 0; t < Tentacles; t++)
        {
            Transform parent = root;
            Vector3 parentPos = rig.rootPos;
            for (int k = 0; k < Segments; k++)
            {
                Vector3 p = rig.pivots[t, k];
                segments[t, k] = NewBone($"OctopusBone_T{t}_{k}", parent, p - parentPos);
                bones[BoneIndex(t, k)] = segments[t, k];
                parent = segments[t, k];
                parentPos = p;
            }
        }

        foreach (var mf in parts)
        {
            var mr = mf.GetComponent<MeshRenderer>();
            var go = new GameObject(mf.name + "_Skinned");
            go.transform.SetParent(transform, false);
            go.layer = mf.gameObject.layer;
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = rig.skinned[mf.sharedMesh];
            smr.bones = bones;
            smr.rootBone = root;
            smr.sharedMaterials = mr.sharedMaterials;
            smr.shadowCastingMode = mr.shadowCastingMode;
            smr.receiveShadows = mr.receiveShadows;
            smr.localBounds = rig.bounds[mf.sharedMesh];
            smr.skinnedMotionVectors = false;
            mr.enabled = false;
            hiddenRenderers.Add(mr);
            created.Add(go);
        }
    }

    Transform NewBone(string name, Transform parent, Vector3 localPos)
    {
        var b = new GameObject(name).transform;
        b.SetParent(parent, false);
        b.localPosition = localPos;
        created.Add(b.gameObject);
        return b;
    }

    static RigData CreateRig(List<MeshFilter> parts, Matrix4x4[] partToRoot)
    {
        var verts = new Vector3[parts.Count][];
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int p = 0; p < parts.Count; p++)
        {
            var v = parts[p].sharedMesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = partToRoot[p].MultiplyPoint3x4(v[i]);
                minY = Mathf.Min(minY, v[i].y);
                maxY = Mathf.Max(maxY, v[i].y);
            }
            verts[p] = v;
        }
        float h = maxY - minY;
        float neckY = minY + 0.72f * h;          // the mantle is above, the tentacles below
        float band = 0.04f * h;

        // Body axis: centre of the slice at the neck.
        Vector3 axisSum = Vector3.zero; int axisCount = 0;
        Vector3 headSum = Vector3.zero; int headCount = 0;
        foreach (var v in verts)
            foreach (var p in v)
            {
                if (Mathf.Abs(p.y - neckY) < band) { axisSum += p; axisCount++; }
                if (p.y > neckY) { headSum += p; headCount++; }
            }
        Vector3 axis = axisCount > 0 ? axisSum / axisCount : Vector3.zero;
        axis.y = neckY;

        // Tentacle coordinate of a vertex below the neck: which tentacle (by direction around the
        // axis, blended between the two nearest) and how far along it (0 at the neck, 1 at the tip).
        float maxDist = 1e-5f;
        foreach (var v in verts)
            foreach (var p in v)
                if (p.y < neckY) maxDist = Mathf.Max(maxDist, Dist(p, axis));

        var rig = new RigData
        {
            rootPos = axis,
            mantlePos = headCount > 0 ? headSum / headCount : axis + Vector3.up * band,
            pivots = new Vector3[Tentacles, Segments],
            tangents = new Vector3[Tentacles]
        };

        // Pivots: where each segment of each tentacle starts.
        var sum = new Vector3[Tentacles, Segments];
        var count = new int[Tentacles, Segments];
        foreach (var v in verts)
            foreach (var p in v)
            {
                if (p.y >= neckY) continue;
                float u = Dist(p, axis) / maxDist;
                int t = Sector(p, axis, out int tn, out float tf);
                if (tf >= 0.5f) t = tn;                          // nearest tentacle
                for (int k = 0; k < Segments; k++)
                {
                    float start = (float)k / Segments;
                    if (u >= start && u < start + 0.06f) { sum[t, k] += p; count[t, k]++; }
                }
            }
        for (int t = 0; t < Tentacles; t++)
        {
            float ang = (t + 0.5f) * 2f * Mathf.PI / Tentacles;
            Vector3 radial = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
            rig.tangents[t] = Vector3.Cross(Vector3.up, radial).normalized;
            Vector3 prev = axis;
            for (int k = 0; k < Segments; k++)
            {
                Vector3 p = count[t, k] > 0 ? sum[t, k] / count[t, k]
                          : prev + (radial * 0.5f + Vector3.down) * (maxDist / Segments);
                rig.pivots[t, k] = p;
                prev = p;
            }
        }

        for (int p = 0; p < parts.Count; p++)
        {
            var original = parts[p].sharedMesh;
            if (rig.skinned.ContainsKey(original)) continue;

            var v = verts[p];
            var weights = new BoneWeight[v.Length];
            var bounds = new Bounds(v.Length > 0 ? v[0] : Vector3.zero, Vector3.zero);
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 q = v[i];
                bounds.Encapsulate(q);
                // 0 = mantle, 1 = tentacle, blended across a band at the neck.
                float b = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(neckY + band, neckY - band, q.y));
                if (b <= 0f)
                {
                    weights[i] = new BoneWeight { boneIndex0 = 1, weight0 = 1f };
                    continue;
                }
                float u = Mathf.Clamp01(Dist(q, axis) / maxDist);
                int k = Mathf.Min(Mathf.FloorToInt(u * Segments), Segments - 1);
                int t0 = Sector(q, axis, out int t1, out float f);
                weights[i] = new BoneWeight
                {
                    boneIndex0 = BoneIndex(t0, k), weight0 = b * (1f - f),
                    boneIndex1 = BoneIndex(t1, k), weight1 = b * f,
                    boneIndex2 = 1, weight2 = 1f - b
                };
            }
            bounds.Expand(h * 0.4f);

            var bindposes = new Matrix4x4[2 + Tentacles * Segments];
            bindposes[0] = Matrix4x4.Translate(-rig.rootPos) * partToRoot[p];
            bindposes[1] = Matrix4x4.Translate(-rig.mantlePos) * partToRoot[p];
            for (int t = 0; t < Tentacles; t++)
                for (int k = 0; k < Segments; k++)
                    bindposes[BoneIndex(t, k)] = Matrix4x4.Translate(-rig.pivots[t, k]) * partToRoot[p];

            var mesh = Object.Instantiate(original);
            mesh.name = original.name + " (octopus skinned)";
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.UploadMeshData(false);
            rig.skinned[original] = mesh;
            rig.bounds[original] = new Bounds(bounds.center - rig.rootPos, bounds.size);
        }
        return rig;
    }

    static float Dist(Vector3 p, Vector3 axis)
    {
        float dx = p.x - axis.x, dz = p.z - axis.z, dy = axis.y - p.y;
        return Mathf.Sqrt(dx * dx + dz * dz + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
    }

    /// <summary>Nearest tentacle around the axis, the next one, and the blend toward it.</summary>
    static int Sector(Vector3 p, Vector3 axis, out int next, out float blend)
    {
        float ang = Mathf.Atan2(p.x - axis.x, p.z - axis.z);
        if (ang < 0f) ang += 2f * Mathf.PI;
        float pos = ang / (2f * Mathf.PI) * Tentacles - 0.5f;   // sector centres at 0, 1, 2...
        if (pos < 0f) pos += Tentacles;
        int t0 = Mathf.FloorToInt(pos) % Tentacles;
        next = (t0 + 1) % Tentacles;
        blend = pos - Mathf.Floor(pos);
        return t0;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.8f, 0.3f, 1f);
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
        if (Application.isPlaying)
            Gizmos.DrawLine(transform.position, target);
    }
}
