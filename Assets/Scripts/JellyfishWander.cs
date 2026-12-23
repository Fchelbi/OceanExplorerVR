using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One jellyfish drifting freely through the swim area: it heads for a destination of its own,
/// moving in pushes timed with its bell pulse, keeps away from the other jellyfish, and leans its
/// bell toward where it is going. Usually added and configured by JellyfishSwarm.
/// </summary>
public class JellyfishWander : MonoBehaviour
{
    static readonly List<JellyfishWander> All = new List<JellyfishWander>();

    [Tooltip("World-space box this jellyfish stays inside.")]
    public Bounds swimArea = new Bounds(Vector3.zero, new Vector3(2000f, 600f, 2000f));

    [Tooltip("Average swimming speed, in units per second.")]
    public float speed = 60f;

    [Tooltip("How much the speed rises and falls with each pulse.")]
    [Range(0f, 1f)] public float pulseStrength = 0.7f;

    [Tooltip("Seconds per pulse (length of the pulse animation clip, divided by the Animator speed).")]
    public float pulsePeriod = 4.17f;

    [Tooltip("Where in the pulse it starts (0..1).")]
    [Range(0f, 1f)] public float animationOffset = 0f;

    [Tooltip("Maximum lean of the bell toward the direction of travel, in degrees.")]
    public float maxTilt = 25f;

    [Tooltip("Maximum turning speed, in degrees per second.")]
    public float turnRate = 12f;

    [Tooltip("Maximum up or down angle of the swimming direction, in degrees.")]
    public float maxClimb = 35f;

    [Tooltip("Other jellyfish closer than this push this one away.")]
    public float personalSpace = 300f;

    [Tooltip("Seed for this jellyfish's random choices. 0 picks one at random.")]
    public int seed = 0;

    System.Random rng;
    Quaternion baseRotation;
    Quaternion tilt = Quaternion.identity;
    Vector3 heading;
    Vector3 target;
    float retargetTime;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        baseRotation = transform.rotation;
        float yaw = Range(0f, 2f * Mathf.PI);
        heading = new Vector3(Mathf.Sin(yaw), Range(-0.3f, 0.3f), Mathf.Cos(yaw)).normalized;
        PickTarget();

        var animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null && animator.isActiveAndEnabled)
        {
            int state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (state != 0)
                animator.Play(state, 0, animationOffset);
        }
    }

    float Rand01() => (float)rng.NextDouble();
    float Range(float a, float b) => a + (b - a) * Rand01();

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
            float limit = ext[a] * 0.9f;
            float soft = Mathf.Max(ext[a] * 0.1f, 1e-3f);
            if (local[a] > limit) desired[a] -= (local[a] - limit) / soft;
            else if (local[a] < -limit) desired[a] += (-limit - local[a]) / soft;
        }

        desired = ClampClimb(desired.sqrMagnitude > 1e-6f ? desired.normalized : heading, maxClimb);
        heading = ClampClimb(Vector3.RotateTowards(heading, desired, turnRate * Mathf.Deg2Rad * dt, 0f), maxClimb);

        // Same pulse as JellyfishDrift: speed * (1 + pulseStrength * sin(pulse phase)).
        float w = 2f * Mathf.PI / Mathf.Max(pulsePeriod, 0.01f);
        float pulse = 1f + pulseStrength * Mathf.Sin(w * Time.time + 2f * Mathf.PI * animationOffset);
        pos += heading * (speed * Mathf.Max(pulse, 0f) * dt);

        // Lean the bell toward the horizontal direction of travel.
        Vector3 flat = new Vector3(heading.x, 0f, heading.z);
        Quaternion wanted = Quaternion.identity;
        if (flat.sqrMagnitude > 1e-6f)
            wanted = Quaternion.AngleAxis(maxTilt * flat.magnitude, Vector3.Cross(Vector3.up, flat.normalized));
        tilt = Quaternion.Slerp(tilt, wanted, 1f - Mathf.Exp(-1.5f * dt));

        transform.SetPositionAndRotation(pos, tilt * baseRotation);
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

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
        if (Application.isPlaying)
            Gizmos.DrawLine(transform.position, target);
    }
}
