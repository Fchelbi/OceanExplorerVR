using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One seahorse on its own: it stays upright, drifts slowly toward destinations of its own with
/// pauses where it hovers, bobs up and down, leans a little when it moves, keeps away from the
/// other seahorses, curls its tail in a slow wave and nods its head.
/// Put it on a pivot object whose child is the seahorse model, centred on the pivot, snout facing +Z
/// and head up (+Y): SeahorseSwarm sets this up. The tail and head move in Play mode by turning the
/// static model into a skinned mesh at runtime; the model file is never modified.
/// </summary>
public class SeahorseSwim : MonoBehaviour
{
    static readonly List<SeahorseSwim> All = new List<SeahorseSwim>();

    [Header("Swimming")]
    [Tooltip("World-space box this seahorse stays inside.")]
    public Bounds swimArea = new Bounds(Vector3.zero, new Vector3(2000f, 600f, 2000f));

    [Tooltip("Swimming speed, in units per second.")]
    public float speed = 20f;

    [Tooltip("Maximum turning speed, in degrees per second.")]
    public float turnRate = 25f;

    [Tooltip("Other seahorses closer than this push this one away.")]
    public float personalSpace = 300f;

    [Tooltip("Seconds of swimming before a pause, chosen at random in this range.")]
    public Vector2 swimTime = new Vector2(6f, 14f);

    [Tooltip("Seconds of hovering in place, chosen at random in this range.")]
    public Vector2 hoverTime = new Vector2(3f, 8f);

    [Header("Body")]
    [Tooltip("Height of the up and down bobbing, in units.")]
    public float bobHeight = 5f;

    [Tooltip("Seconds per bob.")]
    public float bobPeriod = 4f;

    [Tooltip("Forward lean at full speed, in degrees.")]
    public float maxLean = 12f;

    [Tooltip("Tail curl wave, in degrees per tail segment.")]
    public float tailCurl = 12f;

    [Tooltip("Seconds per tail wave.")]
    public float tailPeriod = 3f;

    [Tooltip("Head nod, in degrees.")]
    public float headNod = 6f;

    [Tooltip("Seed for this seahorse's random choices. 0 picks one at random.")]
    public int seed = 0;

    System.Random rng;
    Vector3 target;
    float yaw;
    float throttle;          // 0 = hovering, 1 = swimming
    bool hovering;
    float phaseEnd;
    float lean;
    float roll;
    float timeOffset;
    float baseY;             // height without the bob

    Transform head;
    Transform[] tail;
    readonly List<MeshRenderer> hiddenRenderers = new List<MeshRenderer>();
    readonly List<GameObject> created = new List<GameObject>();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        timeOffset = Range(0f, 100f);
        yaw = transform.eulerAngles.y;
        baseY = transform.position.y;
        hovering = Rand01() < 0.4f;
        throttle = hovering ? 0f : 1f;
        phaseEnd = Time.time + (hovering ? Range(hoverTime.x, hoverTime.y) : Range(swimTime.x, swimTime.y));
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
        float minTravel = Mathf.Min(swimArea.size.x, swimArea.size.z) * 0.15f;
        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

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
            score += Vector3.Dot(forward, to.normalized) * minTravel * 0.5f;
            if (score > bestScore) { bestScore = score; best = p; }
        }
        target = best;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float t = Time.time + timeOffset;

        // Alternate swimming and hovering.
        if (Time.time > phaseEnd)
        {
            hovering = !hovering;
            phaseEnd = Time.time + (hovering ? Range(hoverTime.x, hoverTime.y) : Range(swimTime.x, swimTime.y));
            if (!hovering) PickTarget();
        }
        throttle = Mathf.MoveTowards(throttle, hovering ? 0.08f : 1f, dt * 0.5f);

        Vector3 pos = transform.position;
        pos.y = baseY;
        float arrive = Mathf.Max(speed * 3f, personalSpace * 0.3f);
        if ((target - pos).sqrMagnitude < arrive * arrive)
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
            float limit = ext[a] * 0.9f;
            float soft = Mathf.Max(ext[a] * 0.1f, 1e-3f);
            if (local[a] > limit) desired[a] -= (local[a] - limit) / soft;
            else if (local[a] < -limit) desired[a] += (-limit - local[a]) / soft;
        }

        // Turn on the spot toward the horizontal direction; climb and sink separately, slowly.
        Vector3 flat = new Vector3(desired.x, 0f, desired.z);
        float yawRate = 0f;
        if (flat.sqrMagnitude > 1e-6f)
        {
            float wantedYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            float newYaw = Mathf.MoveTowardsAngle(yaw, wantedYaw, turnRate * dt);
            yawRate = Mathf.DeltaAngle(yaw, newYaw) / dt;
            yaw = newYaw;
        }
        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        float facing = Mathf.Clamp01(Vector3.Dot(forward, flat.sqrMagnitude > 1e-6f ? flat.normalized : forward));
        float horizontalSpeed = speed * throttle * (0.3f + 0.7f * facing);
        float verticalSpeed = Mathf.Clamp(desired.y, -1f, 1f) * speed * 0.4f * Mathf.Max(throttle, 0.3f);

        pos += forward * (horizontalSpeed * dt) + Vector3.up * (verticalSpeed * dt);
        baseY = pos.y;
        pos.y += bobHeight * Mathf.Sin(2f * Mathf.PI * t / Mathf.Max(bobPeriod, 0.1f));

        lean = Mathf.Lerp(lean, maxLean * horizontalSpeed / Mathf.Max(speed, 0.01f), 1f - Mathf.Exp(-dt));
        float sway = 3f * Mathf.Sin(2f * Mathf.PI * t / (bobPeriod * 1.7f));
        roll = Mathf.Lerp(roll, Mathf.Clamp(yawRate * 0.3f, -10f, 10f), 1f - Mathf.Exp(-2f * dt));

        transform.SetPositionAndRotation(pos, Quaternion.Euler(lean, yaw, roll + sway));

        AnimateBody(t);
    }

    void AnimateBody(float t)
    {
        if (tail == null) return;
        float w = 2f * Mathf.PI / Mathf.Max(tailPeriod, 0.1f);
        for (int k = 0; k < tail.Length; k++)
        {
            // Curl forward (toward the belly) in a wave running down the tail.
            float angle = -(0.6f + 0.4f * Mathf.Sin(w * t - k * 0.7f)) * tailCurl;
            tail[k].localRotation = Quaternion.AngleAxis(angle, Vector3.right);
        }
        head.localRotation = Quaternion.AngleAxis(headNod * Mathf.Sin(w * 0.5f * t + 1f), Vector3.right);
    }

    // ---------------------------------------------------------------- tail and head rig

    class RigData
    {
        public Vector3[] restPositions;      // bone rest positions in pivot space: body, head, tail0..3
        public readonly Dictionary<Mesh, Mesh> skinned = new Dictionary<Mesh, Mesh>();
        public readonly Dictionary<Mesh, Bounds> bounds = new Dictionary<Mesh, Bounds>();
    }

    static readonly Dictionary<string, RigData> RigCache = new Dictionary<string, RigData>();
    const int TailBones = 4;

    void BuildRig()
    {
        var parts = new List<MeshFilter>();
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (mf.sharedMesh != null && mr != null && mr.enabled && mf.sharedMesh.isReadable)
                parts.Add(mf);
        }
        if (parts.Count == 0) return;   // not readable: it still swims, without tail motion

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

        // Bones: body at the pivot, head above it, tail as a chain going down.
        var bones = new Transform[2 + TailBones];
        var body = NewBone("SeahorseBone_Body", transform, rig.restPositions[0]);
        head = NewBone("SeahorseBone_Head", body, rig.restPositions[1] - rig.restPositions[0]);
        bones[0] = body;
        bones[1] = head;
        tail = new Transform[TailBones];
        Transform parent = body;
        Vector3 parentPos = rig.restPositions[0];
        for (int k = 0; k < TailBones; k++)
        {
            Vector3 p = rig.restPositions[2 + k];
            tail[k] = NewBone("SeahorseBone_Tail" + k, parent, p - parentPos);
            bones[2 + k] = tail[k];
            parent = tail[k];
            parentPos = p;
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
            smr.rootBone = body;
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
        Vector3 sum = Vector3.zero;
        int count = 0;
        for (int p = 0; p < parts.Count; p++)
        {
            var v = parts[p].sharedMesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = partToRoot[p].MultiplyPoint3x4(v[i]);
                minY = Mathf.Min(minY, v[i].y);
                maxY = Mathf.Max(maxY, v[i].y);
                sum += v[i];
                count++;
            }
            verts[p] = v;
        }
        float h = maxY - minY;
        Vector3 axis = count > 0 ? sum / count : Vector3.zero;   // body axis passes through here

        float neckY = minY + 0.72f * h;
        float tailTop = minY + 0.5f * h;
        float segment = (tailTop - minY) / TailBones;

        var rig = new RigData { restPositions = new Vector3[2 + TailBones] };
        rig.restPositions[0] = new Vector3(axis.x, tailTop + 0.1f * h, axis.z);
        rig.restPositions[1] = new Vector3(axis.x, neckY, axis.z);
        for (int k = 0; k < TailBones; k++)
            rig.restPositions[2 + k] = new Vector3(axis.x, tailTop - k * segment, axis.z);

        for (int p = 0; p < parts.Count; p++)
        {
            var original = parts[p].sharedMesh;
            if (rig.skinned.ContainsKey(original)) continue;

            var v = verts[p];
            var weights = new BoneWeight[v.Length];
            var bounds = new Bounds(v.Length > 0 ? v[0] : Vector3.zero, Vector3.zero);
            for (int i = 0; i < v.Length; i++)
            {
                float y = v[i].y;
                BoneWeight bw;
                if (y >= neckY - 0.05f * h)
                {
                    float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(neckY - 0.05f * h, neckY + 0.05f * h, y));
                    bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f - w, boneIndex1 = 1, weight1 = w };
                }
                else if (y >= tailTop)
                {
                    bw = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                }
                else
                {
                    float u = (tailTop - y) / Mathf.Max(segment, 1e-5f);
                    int k = Mathf.Clamp(Mathf.FloorToInt(u), 0, TailBones - 1);
                    float f = k == TailBones - 1 ? 0f : Mathf.Clamp01(u - k);
                    bw = new BoneWeight { boneIndex0 = 2 + k, weight0 = 1f - f, boneIndex1 = 2 + Mathf.Min(k + 1, TailBones - 1), weight1 = f };
                }
                weights[i] = bw;
                bounds.Encapsulate(v[i]);
            }
            bounds.Expand(h * 0.3f);

            // Rest pose of each bone in pivot space: a translation only.
            var bindposes = new Matrix4x4[2 + TailBones];
            for (int b = 0; b < bindposes.Length; b++)
                bindposes[b] = Matrix4x4.Translate(-rig.restPositions[b]) * partToRoot[p];

            var mesh = Object.Instantiate(original);
            mesh.name = original.name + " (seahorse skinned)";
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.UploadMeshData(false);
            rig.skinned[original] = mesh;
            rig.bounds[original] = new Bounds(bounds.center - rig.restPositions[0], bounds.size);
        }
        return rig;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
        if (Application.isPlaying)
            Gizmos.DrawLine(transform.position, target);
    }
}
