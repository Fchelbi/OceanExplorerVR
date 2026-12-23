using UnityEngine;

/// <summary>
/// Moves a jellyfish back and forth along its own direction, in pushes timed with its bell pulse.
/// The path starts innerRadius away from the object's starting position and is distance long.
/// The bell leans toward the direction of travel and straightens up when it turns around.
/// </summary>
public class JellyfishDrift : MonoBehaviour
{
    [Tooltip("World direction this jellyfish swims in (normalized at runtime).")]
    public Vector3 direction = Vector3.forward;

    [Tooltip("Distance from the starting position to the near end of the path.")]
    public float innerRadius = 700f;

    [Tooltip("Length of the path between its two ends.")]
    public float distance = 800f;

    [Tooltip("Average swimming speed, in units per second.")]
    public float speed = 60f;

    [Tooltip("How much the speed rises and falls with each pulse.")]
    [Range(0f, 1f)] public float pulseStrength = 0.7f;

    [Tooltip("Seconds per pulse (length of the pulse animation clip).")]
    public float pulsePeriod = 4.17f;

    [Tooltip("Where on the back-and-forth cycle it starts (0..1).")]
    [Range(0f, 1f)] public float startFraction = 0f;

    [Tooltip("Where in the pulse animation it starts (0..1), so jellyfish do not pulse in sync.")]
    [Range(0f, 1f)] public float animationOffset = 0f;

    [Tooltip("Maximum lean of the bell toward the direction of travel, in degrees.")]
    public float maxTilt = 25f;

    Vector3 anchor;
    Quaternion baseRotation;
    bool initialized;

    void OnEnable()
    {
        if (!initialized)
        {
            anchor = transform.position;
            baseRotation = transform.rotation;
            initialized = true;
        }
    }

    void Start()
    {
        var animator = GetComponent<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
            animator.Play(animator.GetCurrentAnimatorStateInfo(0).fullPathHash, 0, animationOffset);
    }

    void Update()
    {
        transform.SetPositionAndRotation(PositionAt(Time.time), RotationAt(Time.time));
    }

    Vector3 Anchor => initialized ? anchor : transform.position;
    Quaternion BaseRotation => initialized ? baseRotation : transform.rotation;

    // Distance swum since the start: the integral of speed * (1 + pulseStrength * sin(pulse phase)).
    float Progress(float time)
    {
        float w = 2f * Mathf.PI / Mathf.Max(pulsePeriod, 0.01f);
        float phase0 = 2f * Mathf.PI * animationOffset;
        float swum = speed * (time - pulseStrength / w * (Mathf.Cos(w * time + phase0) - Mathf.Cos(phase0)));
        return startFraction * 2f * distance + swum;
    }

    // u: 0 at the near end, 1 at the far end. forward: swimming outward.
    void Cycle(float time, out float u, out bool forward)
    {
        float p = Mathf.Repeat(Progress(time), 2f * distance);
        forward = p < distance;
        u = Mathf.PingPong(p, distance) / Mathf.Max(distance, 0.01f);
    }

    /// <summary>World position at the given time (seconds since Play started).</summary>
    public Vector3 PositionAt(float time)
    {
        Cycle(time, out float u, out _);
        float along = distance * (1f - Mathf.Cos(Mathf.PI * u)) * 0.5f;   // eases in and out at both ends
        return Anchor + direction.normalized * (innerRadius + along);
    }

    /// <summary>World rotation at the given time: the bell leans toward the direction of travel.</summary>
    public Quaternion RotationAt(float time)
    {
        Vector3 flat = new Vector3(direction.x, 0f, direction.z);
        if (flat.sqrMagnitude < 1e-6f)
            return BaseRotation;

        Cycle(time, out float u, out bool forward);
        float angle = maxTilt * Mathf.Sin(Mathf.PI * u) * (forward ? 1f : -1f);
        Vector3 axis = Vector3.Cross(Vector3.up, flat.normalized);
        return Quaternion.AngleAxis(angle, axis) * BaseRotation;
    }

    void OnDrawGizmosSelected()
    {
        Vector3 start = Anchor + direction.normalized * innerRadius;
        Gizmos.color = Color.magenta;
        Gizmos.DrawLine(start, start + direction.normalized * distance);
    }
}
