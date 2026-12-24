using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One shark swimming freely and alone: it heads for destinations of its own inside the swim area,
/// turns smoothly, banks in the turns, glides up and down a little, and keeps away from the other
/// sharks. Usually added and configured by SharkSpread, in place of SharkOrbit.
/// </summary>
public class SharkWander : MonoBehaviour
{
    static readonly List<SharkWander> All = new List<SharkWander>();

    [Tooltip("World-space box this shark stays inside.")]
    public Bounds swimArea = new Bounds(Vector3.zero, new Vector3(4000f, 1000f, 4000f));

    [Tooltip("Swimming speed, in units per second.")]
    public float speed = 200f;

    [Tooltip("Maximum turning speed, in degrees per second.")]
    public float turnRate = 15f;

    [Tooltip("Maximum nose up or down angle, in degrees.")]
    public float maxPitch = 15f;

    [Tooltip("Maximum roll in turns, in degrees.")]
    public float maxBank = 25f;

    [Tooltip("Other sharks closer than this push this one away.")]
    public float personalSpace = 800f;

    [Tooltip("Extra rotation applied after facing the travel direction, to match the model's forward axis (as in SharkOrbit).")]
    public Vector3 modelRotationOffset = Vector3.zero;

    [Tooltip("Seed for this shark's random choices. 0 picks one at random.")]
    public int seed = 0;

    System.Random rng;
    Vector3 heading;
    Vector3 target;
    float yaw;
    float bank;
    float speedPhase;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    // Grille de voisinage, reconstruite une fois par image : chaque nageur ne regarde que les cases
    // voisines au lieu de tous les autres (400 nageurs : 160 000 tests par image -> quelques milliers).
    static readonly Dictionary<Vector3Int, List<SharkWander>> Grid = new Dictionary<Vector3Int, List<SharkWander>>();
    static readonly Stack<List<SharkWander>> FreeLists = new Stack<List<SharkWander>>();
    static int gridFrame = -1;
    static float gridCell = 800f;

    static Vector3Int Cell(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / gridCell), Mathf.FloorToInt(p.y / gridCell), Mathf.FloorToInt(p.z / gridCell));

    static void RebuildGrid()
    {
        gridFrame = Time.frameCount;
        foreach (var l in Grid.Values) { l.Clear(); FreeLists.Push(l); }
        Grid.Clear();
        float cell = 1f;
        foreach (var s in All) cell = Mathf.Max(cell, s.personalSpace);
        gridCell = cell;
        foreach (var s in All)
        {
            var c = Cell(s.transform.position);
            if (!Grid.TryGetValue(c, out var list)) { list = FreeLists.Count > 0 ? FreeLists.Pop() : new List<SharkWander>(); Grid[c] = list; }
            list.Add(s);
        }
    }

    void Start()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        heading = transform.rotation * Quaternion.Inverse(Quaternion.Euler(modelRotationOffset)) * Vector3.forward;
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-6f) heading = Vector3.forward;
        heading.Normalize();
        yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        speedPhase = Range(0f, 100f);
        PickTarget();
    }

    float Rand01() => (float)rng.NextDouble();
    float Range(float a, float b) => a + (b - a) * Rand01();

    void PickTarget()
    {
        Vector3 pos = transform.position;
        Vector3 ext = swimArea.extents * 0.85f;
        float minTravel = Mathf.Min(swimArea.size.x, swimArea.size.z) * 0.25f;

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
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 pos = transform.position;
        float arrive = Mathf.Max(speed * 3f, personalSpace * 0.3f);
        if ((target - pos).sqrMagnitude < arrive * arrive)
            PickTarget();

        Vector3 desired = (target - pos).normalized;
        Vector3 push = Vector3.zero;
        if (gridFrame != Time.frameCount) RebuildGrid();
        var cc = Cell(pos);
        float ps2 = personalSpace * personalSpace;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
        {
            if (!Grid.TryGetValue(new Vector3Int(cc.x + x, cc.y + y, cc.z + z), out var list)) continue;
            foreach (var other in list)
            {
                if (other == this || other == null) continue;
                Vector3 d = pos - other.transform.position;
                float d2 = d.sqrMagnitude;
                if (d2 > 1e-6f && d2 < ps2)
                {
                    float dist = Mathf.Sqrt(d2);
                    push += d / dist * (1f - dist / personalSpace);
                }
            }
        }
        desired += push * 2f;

        // Fast swimmers need room to turn: start turning back well before the edge, and turn
        // harder once past it.
        Vector3 local = pos - swimArea.center;
        Vector3 ext = swimArea.extents;
        bool outside = false;
        for (int a = 0; a < 3; a++)
        {
            float limit = ext[a] * 0.75f;
            float soft = Mathf.Max(ext[a] * 0.15f, 1e-3f);
            if (local[a] > limit) desired[a] -= (local[a] - limit) / soft;
            else if (local[a] < -limit) desired[a] += (-limit - local[a]) / soft;
            if (Mathf.Abs(local[a]) > ext[a]) outside = true;
        }

        float turn = turnRate * (outside ? 3f : 1f);
        desired = ClampPitch(desired.sqrMagnitude > 1e-6f ? desired.normalized : heading, maxPitch);
        heading = ClampPitch(Vector3.RotateTowards(heading, desired, turn * Mathf.Deg2Rad * dt, 0f), maxPitch);

        float newYaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        float yawRate = Mathf.DeltaAngle(yaw, newYaw) / dt;
        yaw = newYaw;
        bank = Mathf.Lerp(bank, Mathf.Clamp(yawRate * 1.5f, -maxBank, maxBank), 1f - Mathf.Exp(-2f * dt));

        // A slow surge so the sharks do not all glide at a constant speed.
        float surge = 1f + 0.15f * Mathf.Sin((Time.time + speedPhase) * 0.4f);
        pos += heading * (speed * surge * dt);

        transform.SetPositionAndRotation(pos,
            Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(0f, 0f, bank) * Quaternion.Euler(modelRotationOffset));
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

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
        if (Application.isPlaying)
            Gizmos.DrawLine(transform.position, target);
    }
}
