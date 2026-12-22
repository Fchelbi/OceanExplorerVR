using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// One deep sea leviathan (bloop) swimming on its own, using the model's own animation clips:
/// it cruises (Nadar), slows down and floats (Flotando), sometimes bursts forward (Nadar_rapido),
/// and while floating sometimes roars, bites or slaps its tail (Rugido, Morder, Coletazo).
/// It heads for destinations of its own inside the swim area, banks in turns and keeps its
/// distance from the other leviathans. The clips are blended with a PlayableGraph, so the model
/// needs no Animator Controller. Put it on a pivot object whose child is the model, centred on the
/// pivot and facing +Z: LeviathanSwarm sets this up.
/// </summary>
public class LeviathanSwim : MonoBehaviour
{
    static readonly List<LeviathanSwim> All = new List<LeviathanSwim>();

    [Header("Swimming")]
    [Tooltip("World-space box this leviathan stays inside.")]
    public Bounds swimArea = new Bounds(Vector3.zero, new Vector3(4000f, 1000f, 4000f));

    [Tooltip("Cruising speed, in units per second.")]
    public float speed = 150f;

    [Tooltip("Speed multiplier during a burst (Nadar_rapido).")]
    public float burstMultiplier = 2.2f;

    [Tooltip("Speed multiplier while floating (Flotando).")]
    public float floatMultiplier = 0.25f;

    [Tooltip("Maximum turning speed while cruising, in degrees per second.")]
    public float turnRate = 10f;

    [Tooltip("Maximum nose up or down angle, in degrees.")]
    public float maxPitch = 15f;

    [Tooltip("Maximum roll in turns, in degrees.")]
    public float maxBank = 20f;

    [Tooltip("Other leviathans closer than this push this one away.")]
    public float personalSpace = 1500f;

    [Header("Animation")]
    [Tooltip("The model's animation clips. Matched by name: Nadar, Flotando, Nadar_rapido, Morder, Rugido, Coletazo.")]
    public AnimationClip[] clips;

    [Tooltip("Playback speed of the clips.")]
    public float animationSpeed = 1f;

    [Tooltip("Seed for this leviathan's random choices. 0 picks one at random.")]
    public int seed = 0;

    enum Mode { Cruise, Float, Burst, Action }

    System.Random rng;
    Vector3 heading;
    Vector3 target;
    float yaw;
    float bank;
    float speedFactor = 1f;
    Mode mode = Mode.Cruise;
    float modeEnd;

    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    readonly List<AnimationClipPlayable> playables = new List<AnimationClipPlayable>();
    readonly List<float> weights = new List<float>();
    int swimClip = -1, floatClip = -1, burstClip = -1;
    readonly List<int> actionClips = new List<int>();
    int activeClip = -1;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        heading = transform.forward;
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-6f) heading = Vector3.forward;
        heading.Normalize();
        yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        BuildGraph();
        EnterMode(Rand01() < 0.25f ? Mode.Float : Mode.Cruise);
    }

    void OnDestroy()
    {
        if (graph.IsValid())
            graph.Destroy();
    }

    float Rand01() => (float)rng.NextDouble();
    float Range(float a, float b) => a + (b - a) * Rand01();

    // ---------------------------------------------------------------- animation

    void BuildGraph()
    {
        var animator = GetComponentInChildren<Animator>();
        if (animator == null || clips == null || clips.Length == 0)
            return;
        animator.applyRootMotion = false;

        graph = PlayableGraph.Create(name + " Leviathan");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        mixer = AnimationMixerPlayable.Create(graph, clips.Length);
        var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
        output.SetSourcePlayable(mixer);

        for (int i = 0; i < clips.Length; i++)
        {
            var clip = clips[i];
            var p = AnimationClipPlayable.Create(graph, clip);
            p.SetSpeed(animationSpeed);
            p.SetTime(Range(0f, clip.length));
            graph.Connect(p, 0, mixer, i);
            mixer.SetInputWeight(i, 0f);
            playables.Add(p);
            weights.Add(0f);

            string n = clip.name.ToLowerInvariant();
            if (n.Contains("rapido")) burstClip = i;
            else if (n.Contains("nadar")) swimClip = i;
            else if (n.Contains("flotando")) floatClip = i;
            else actionClips.Add(i);
        }
        if (swimClip < 0) swimClip = 0;
        if (floatClip < 0) floatClip = swimClip;
        if (burstClip < 0) burstClip = swimClip;
        graph.Play();
    }

    void EnterMode(Mode m)
    {
        mode = m;
        switch (m)
        {
            case Mode.Cruise:
                PickTarget();
                activeClip = swimClip;
                modeEnd = Time.time + Range(10f, 25f);
                break;
            case Mode.Float:
                activeClip = floatClip;
                modeEnd = Time.time + Range(5f, 10f);
                break;
            case Mode.Burst:
                PickTarget();
                activeClip = burstClip;
                modeEnd = Time.time + Range(3f, 6f);
                break;
            case Mode.Action:
                activeClip = actionClips[rng.Next(actionClips.Count)];
                var p = playables[activeClip];
                p.SetTime(0f);
                float length = clips[activeClip].length / Mathf.Max(animationSpeed, 0.01f);
                modeEnd = Time.time + Mathf.Max(length - 0.3f, 0.5f);
                break;
        }
    }

    Mode NextMode()
    {
        float r = Rand01();
        switch (mode)
        {
            case Mode.Cruise: return r < 0.35f ? Mode.Float : r < 0.55f ? Mode.Burst : Mode.Cruise;
            case Mode.Float: return actionClips.Count > 0 && r < 0.4f ? Mode.Action : Mode.Cruise;
            default: return Mode.Cruise;
        }
    }

    void UpdateWeights(float dt)
    {
        if (!graph.IsValid()) return;
        float k = 1f - Mathf.Exp(-dt / 0.35f);   // about 0.7 s crossfades
        float sum = 0f;
        for (int i = 0; i < weights.Count; i++)
        {
            weights[i] = Mathf.Lerp(weights[i], i == activeClip ? 1f : 0f, k);
            sum += weights[i];
        }
        for (int i = 0; i < weights.Count; i++)
            mixer.SetInputWeight(i, sum > 1e-4f ? weights[i] / sum : (i == activeClip ? 1f : 0f));
    }

    // ---------------------------------------------------------------- swimming

    void PickTarget()
    {
        Vector3 pos = transform.position;
        Vector3 ext = swimArea.extents * 0.8f;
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

        if (Time.time > modeEnd)
            EnterMode(NextMode());
        UpdateWeights(dt);

        float wantedFactor = mode == Mode.Burst ? burstMultiplier
                           : mode == Mode.Cruise ? 1f
                           : floatMultiplier;
        speedFactor = Mathf.MoveTowards(speedFactor, wantedFactor, dt * 0.6f);

        Vector3 pos = transform.position;
        float arrive = Mathf.Max(speed * 4f, personalSpace * 0.3f);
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

        // Big and fast: start turning back well before the edge, and turn harder once past it.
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

        float turn = turnRate * (mode == Mode.Burst ? 1.6f : 1f) * (outside ? 3f : 1f);
        desired = ClampPitch(desired.sqrMagnitude > 1e-6f ? desired.normalized : heading, maxPitch);
        heading = ClampPitch(Vector3.RotateTowards(heading, desired, turn * Mathf.Deg2Rad * dt, 0f), maxPitch);

        float newYaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
        float yawRate = Mathf.DeltaAngle(yaw, newYaw) / dt;
        yaw = newYaw;
        bank = Mathf.Lerp(bank, Mathf.Clamp(yawRate * 1.5f, -maxBank, maxBank), 1f - Mathf.Exp(-1.5f * dt));

        pos += heading * (speed * speedFactor * dt);
        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(0f, 0f, bank));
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
        Gizmos.color = new Color(1f, 0.4f, 0.1f);
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
        if (Application.isPlaying)
            Gizmos.DrawLine(transform.position, target);
    }
}
