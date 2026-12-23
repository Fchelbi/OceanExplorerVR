using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Flies a flock of flamingos, its children, in a loose V formation.
///
/// The first child leads: it wanders through the flight area, turning smoothly, climbing and
/// descending, and now and then glides on still wings. The others hold their places in the V
/// behind it, each drifting a little around its place, speeding up on the outside of turns and
/// catching up when they fall behind. Every bird banks into its turns, pitches with its climb, and
/// plays the model's wingbeat clip at a rate set by its effort: faster to climb or catch up,
/// slower when it eases off. To glide, a bird finishes its stroke and holds its wings out level;
/// gliding starts down the V a moment after the leader. The body rises a little on each
/// downstroke. Wingbeats are not in step from bird to bird.
///
/// Put it on an empty object with the flamingos as children. Each flamingo needs an Animator
/// (no controller needed) and the wingbeat clip is set in Flap Clip.
/// </summary>
public class FlamingoFlock : MonoBehaviour
{
    [Header("Flight area")]
    [Tooltip("Middle of the area the flock flies in (world).")]
    public Vector3 areaCenter = new Vector3(-1500f, 0f, 0f);
    [Tooltip("Radius of the area, seen from above (world units).")]
    public float areaRadius = 5000f;
    [Tooltip("Lowest and highest flight altitudes (world Y).")]
    public float minAltitude = 9300f, maxAltitude = 10700f;

    [Header("Flight")]
    [Tooltip("Cruising speed, in body lengths per second.")]
    public float cruiseSpeed = 1.7f;
    [Tooltip("Fastest turn of the leader, in degrees per second.")]
    public float turnRate = 28f;
    [Tooltip("Steepest bank in turns, in degrees.")]
    public float maxBank = 35f;
    [Tooltip("Steepest climb or descent, in degrees.")]
    public float maxPitch = 12f;
    [Tooltip("Share of the time the flock spends gliding.")]
    [Range(0f, 0.6f)] public float glideShare = 0.25f;

    [Header("Wings")]
    [Tooltip("The model's wingbeat clip (one full wingbeat, looping).")]
    public AnimationClip flapClip;
    [Tooltip("Wingbeats per second when cruising.")]
    public float flapFrequency = 2.1f;
    [Tooltip("Time in the clip where the wings are spread level: held when gliding.")]
    public float glideTime = 0.5f;
    [Tooltip("How far the body rises and falls with each wingbeat, in body lengths.")]
    public float bodyBob = 0.025f;

    [Header("Formation")]
    [Tooltip("Distance from one bird to the next along the V, behind, in body lengths.")]
    public float spacingBack = 0.9f;
    [Tooltip("Distance from one bird to the next along the V, to the side, in body lengths.")]
    public float spacingSide = 1.0f;
    [Tooltip("How far each bird drifts around its place, in body lengths.")]
    public float drift = 0.3f;
    [Tooltip("Seed for the flock's random choices. 0 picks one at random.")]
    public int seed = 0;

    class Bird
    {
        public Transform t;
        public PlayableGraph graph;
        public AnimationClipPlayable clip;
        public Vector3 pos, vel, slot;
        public float yaw, pitch, bank, yawRate;
        public float phase, rate = 1f, flapping = 1f, effort = 1f;
        public bool gliding, held;
        public float glideDelay, noise;
    }

    readonly List<Bird> birds = new List<Bird>();
    System.Random rng;
    float L;                  // body length, world units
    Vector3 target;
    float retargetAt, glideStart = -1f, glideEnd = -1f, nextGlide;
    bool leaderGlides;

    float Rand01() => (float)rng.NextDouble();
    float Range(float a, float b) => a + (b - a) * Rand01();

    static float Ease(float current, float goal, float timeConstant, float dt) =>
        Mathf.Lerp(current, goal, 1f - Mathf.Exp(-dt / Mathf.Max(timeConstant, 1e-4f)));

    void OnEnable()
    {
        rng = seed != 0 ? new System.Random(seed) : new System.Random(GetHashCode() ^ System.Environment.TickCount);
        birds.Clear();
        L = 0f;
        int index = 0;
        foreach (Transform child in transform)
        {
            if (!child.gameObject.activeInHierarchy) continue;
            var b = new Bird { t = child, pos = child.position, noise = Range(0f, 100f) };
            b.slot = Slot(index);
            b.glideDelay = 0.18f * Mathf.Ceil(index / 2f) + Range(0f, 0.12f);
            Vector3 f = child.forward;
            b.yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            foreach (var r in child.GetComponentsInChildren<Renderer>())
            {
                L = Mathf.Max(L, Mathf.Max(r.bounds.size.x, r.bounds.size.z));
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;   // wings move past the mesh bounds
            }
            var animator = child.GetComponent<Animator>();
            if (animator != null && flapClip != null)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.applyRootMotion = false;
                b.graph = PlayableGraph.Create(child.name + " wings");
                b.graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                b.clip = AnimationClipPlayable.Create(b.graph, flapClip);
                b.clip.SetApplyFootIK(false);
                var output = AnimationPlayableOutput.Create(b.graph, "Wings", animator);
                output.SetSourcePlayable(b.clip);
                b.graph.Play();
                b.phase = Range(0f, flapClip.length);
            }
            else if (flapClip == null) Debug.LogWarning("FlamingoFlock: set Flap Clip to animate the wings.", this);
            birds.Add(b);
            index++;
        }
        if (L <= 0f) L = 500f;
        if (birds.Count == 0) return;

        var lead = birds[0];
        Vector3 lf = lead.t.forward;
        lf.y = 0f;
        lf = lf.sqrMagnitude > 1e-6f ? lf.normalized : Vector3.forward;
        foreach (var b in birds) b.vel = lf * cruiseSpeed * L;
        PickTarget(lead.pos, lf);
        nextGlide = Time.time + Range(6f, 12f);
    }

    void OnDisable()
    {
        foreach (var b in birds)
            if (b.graph.IsValid()) b.graph.Destroy();
        birds.Clear();
    }

    /// <summary>Place of the bird in the V, relative to the leader (x right, z forward), in body lengths.</summary>
    Vector3 Slot(int index)
    {
        if (index == 0) return Vector3.zero;
        int rank = (index + 1) / 2;
        float side = index % 2 == 1 ? 1f : -1f;
        return new Vector3(side * rank * spacingSide, rank * 0.04f, -rank * spacingBack);
    }

    void PickTarget(Vector3 from, Vector3 heading)
    {
        Vector3 best = areaCenter;
        float bestScore = float.MinValue;
        for (int i = 0; i < 12; i++)
        {
            float a = Range(0f, 2f * Mathf.PI), r = areaRadius * Mathf.Sqrt(Range(0.05f, 0.85f));
            var p = new Vector3(areaCenter.x + Mathf.Cos(a) * r, Range(minAltitude, maxAltitude), areaCenter.z + Mathf.Sin(a) * r);
            Vector3 to = p - from;
            to.y = 0f;
            float d = to.magnitude;
            float score = Vector3.Dot(heading, to / Mathf.Max(d, 1e-3f)) * 2f;   // gentle turns
            if (d < areaRadius * 0.4f) score -= 2f;
            score += Range(0f, 1f);
            if (score > bestScore) { bestScore = score; best = p; }
        }
        target = best;
        retargetAt = Time.time + Range(10f, 18f);
    }

    void Update()
    {
        if (birds.Count == 0) return;
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        if (dt <= 0f) return;
        float t = Time.time;

        // Leader decides when the flock glides.
        if (!leaderGlides && t >= nextGlide && glideShare > 0f && birds[0].pitch < 4f)
        {
            leaderGlides = true;
            glideStart = t;
            glideEnd = t + Range(2.5f, 5f);
        }
        else if (leaderGlides && t >= glideEnd)
        {
            leaderGlides = false;
            float flap = (glideEnd - glideStart) * (1f - glideShare) / Mathf.Max(glideShare, 0.05f);
            nextGlide = t + flap * Range(0.6f, 1.4f);
        }

        FlyLeader(birds[0], dt);
        for (int i = 1; i < birds.Count; i++) FlyFollower(birds[i], dt, t);
        foreach (var b in birds) Animate(b, dt, t);
    }

    void FlyLeader(Bird b, float dt)
    {
        Vector3 heading = b.vel.sqrMagnitude > 1e-6f ? b.vel.normalized : b.t.forward;
        Vector3 flat = new Vector3(heading.x, 0f, heading.z).normalized;
        Vector3 to = target - b.pos;
        if (new Vector2(to.x, to.z).magnitude < 5f * L || Time.time > retargetAt) { PickTarget(b.pos, flat); to = target - b.pos; }

        // Curve back toward the middle well before the edge of the area, harder the closer it gets.
        Vector3 fromCenter = b.pos - areaCenter;
        fromCenter.y = 0f;
        Vector3 desired = new Vector3(to.x, 0f, to.z).normalized;
        float r = fromCenter.magnitude / Mathf.Max(areaRadius, 1f);
        float edge = Mathf.SmoothStep(0f, 1f, (r - 0.55f) / 0.4f) * 2.5f + Mathf.Max(0f, r - 1f) * 10f;
        if (edge > 0f && Vector3.Dot(flat, fromCenter) > 0f) desired -= fromCenter.normalized * edge;

        float wantYaw = Mathf.Atan2(desired.x, desired.z) * Mathf.Rad2Deg;
        float dYaw = Mathf.DeltaAngle(b.yaw, wantYaw);
        b.yawRate = Ease(b.yawRate, Mathf.Clamp(dYaw * 0.6f, -turnRate, turnRate), 0.8f, dt);
        b.yaw += b.yawRate * dt;

        float climb = target.y - b.pos.y;
        float wantPitch = Mathf.Clamp(Mathf.Atan2(climb, Mathf.Max(new Vector2(to.x, to.z).magnitude, L)) * Mathf.Rad2Deg, -maxPitch, maxPitch);
        if (b.gliding) wantPitch = Mathf.Min(wantPitch, -3.5f);              // gliding loses height
        if (b.pos.y < minAltitude) wantPitch = Mathf.Max(wantPitch, 6f);
        b.pitch = Ease(b.pitch, wantPitch, 1.2f, dt);

        // Faster diving and gliding, slower climbing.
        float speed = cruiseSpeed * L * (1f - b.pitch / maxPitch * 0.15f) * (1f + 0.06f * (Mathf.PerlinNoise(Time.time * 0.1f, b.noise) - 0.5f));
        Vector3 dir = Quaternion.Euler(-b.pitch, b.yaw, 0f) * Vector3.forward;
        b.vel = Vector3.Lerp(b.vel, dir * speed, 1f - Mathf.Exp(-dt / 0.5f));
        b.pos += b.vel * dt;

        b.gliding = leaderGlides;
        b.effort = Mathf.Clamp(1f + b.pitch / maxPitch * 0.35f, 0.75f, 1.4f);
        b.bank = Ease(b.bank, Mathf.Clamp(-b.yawRate * 1.4f, -maxBank, maxBank), 0.5f, dt);
    }

    void FlyFollower(Bird b, float dt, float t)
    {
        var lead = birds[0];
        Quaternion frame = Quaternion.Euler(0f, lead.yaw, 0f);
        Vector3 wobble = new Vector3(Mathf.PerlinNoise(t * 0.13f, b.noise) - 0.5f,
                                     (Mathf.PerlinNoise(t * 0.11f, b.noise + 7f) - 0.5f) * 0.5f,
                                     Mathf.PerlinNoise(t * 0.09f, b.noise + 13f) - 0.5f) * (2f * drift);
        Vector3 place = lead.pos + frame * ((b.slot + wobble) * L);
        Vector3 err = place - b.pos;

        Vector3 wantVel = lead.vel + err * 0.8f;
        float cruise = cruiseSpeed * L;
        float mag = wantVel.magnitude;
        wantVel = wantVel / Mathf.Max(mag, 1e-3f) * Mathf.Clamp(mag, cruise * 0.6f, cruise * 1.5f);
        Vector3 oldVel = b.vel;
        b.vel = Vector3.Lerp(b.vel, wantVel, 1f - Mathf.Exp(-dt / 0.45f));
        b.pos += b.vel * dt;

        float newYaw = Mathf.Atan2(b.vel.x, b.vel.z) * Mathf.Rad2Deg;
        b.yawRate = Ease(b.yawRate, Mathf.DeltaAngle(b.yaw, newYaw) / dt, 0.25f, dt);
        b.yaw = newYaw;
        float wantPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(b.vel.y / Mathf.Max(b.vel.magnitude, 1e-3f), -1f, 1f)) * Mathf.Rad2Deg, -maxPitch, maxPitch);
        b.pitch = Ease(b.pitch, wantPitch, 0.6f, dt);
        b.bank = Ease(b.bank, Mathf.Clamp(-b.yawRate * 1.4f, -maxBank, maxBank), 0.5f, dt);

        // Effort: catching up or climbing means harder, faster wingbeats.
        float along = Vector3.Dot(err, lead.vel.normalized) / L;
        float accel = Vector3.Dot(b.vel - oldVel, b.vel.normalized) / Mathf.Max(dt, 1e-4f) / Mathf.Max(cruise, 1e-3f);
        b.effort = Mathf.Clamp(1f + along * 0.25f + accel * 0.6f + b.pitch / maxPitch * 0.35f, 0.7f, 1.5f);

        // Glide a moment after the leader, unless far behind.
        bool wantGlide = leaderGlides && t >= glideStart + b.glideDelay && along < 0.8f;
        if (!leaderGlides && b.gliding && t < glideEnd + b.glideDelay) wantGlide = true;   // stop down the V, too
        b.gliding = wantGlide;
    }

    void Animate(Bird b, float dt, float t)
    {
        // Wings.
        if (b.graph.IsValid() && flapClip != null)
        {
            float len = flapClip.length;
            float baseRate = flapFrequency * len;             // clip seconds per second
            if (b.gliding)
            {
                float toGlide = Mathf.Repeat(glideTime - b.phase, len);
                if (b.held || toGlide < 0.012f * len) b.held = true;
                else
                {
                    // Finish the stroke and come to rest with the wings out.
                    b.rate = Ease(b.rate, baseRate * Mathf.Clamp(toGlide / (0.3f * len), 0.12f, 1f), 0.08f, dt);
                    b.phase = Mathf.Repeat(b.phase + b.rate * dt, len);
                    if (Mathf.Repeat(glideTime - b.phase, len) > toGlide) { b.phase = glideTime; b.held = true; }
                }
            }
            else
            {
                b.held = false;
                b.rate = Ease(b.rate, baseRate * b.effort, 0.35f, dt);
                b.phase = Mathf.Repeat(b.phase + b.rate * dt, len);
            }
            b.flapping = Ease(b.flapping, b.held ? 0f : 1f, 0.3f, dt);
            float shown = b.phase;
            if (b.held)
            {
                b.phase = glideTime;
                shown = glideTime + 0.02f * len * Mathf.Sin(t * 1.7f + b.noise);   // small corrections of the wings
                b.rate = 0f;
            }
            b.clip.SetTime(Mathf.Repeat(shown, len));
            b.graph.Evaluate(0f);
        }

        // Body: rises on the downstroke, a slight nod with each beat.
        float u = flapClip != null ? b.phase / flapClip.length : 0f;
        float beat = Mathf.Cos(2f * Mathf.PI * u) * b.flapping;
        Vector3 bob = Vector3.up * (bodyBob * L * beat);
        b.t.SetPositionAndRotation(b.pos + bob, Quaternion.Euler(-b.pitch + 1.5f * beat, b.yaw, b.bank));
    }

    /// <summary>Lays the flamingos out in their V, at the start of the flight area, facing along it.</summary>
    [ContextMenu("Arrange In Formation")]
    public void ArrangeInFormation()
    {
        float len = 0f;
        foreach (var r in GetComponentsInChildren<Renderer>()) len = Mathf.Max(len, Mathf.Max(r.bounds.size.x, r.bounds.size.z));
        if (len <= 0f) return;
        if (transform.childCount == 0) return;
        Transform lead = transform.GetChild(0);
        Vector3 f = lead.forward;
        f.y = 0f;
        f = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
        Quaternion frame = Quaternion.LookRotation(f, Vector3.up);
        Vector3 start = lead.position;
        int index = 0;
        foreach (Transform child in transform)
        {
            child.SetPositionAndRotation(start + frame * (Slot(index) * len), frame);
            index++;
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.5f, 0.7f);
        const int N = 48;
        for (int i = 0; i < N; i++)
        {
            float a0 = i * 2f * Mathf.PI / N, a1 = (i + 1) * 2f * Mathf.PI / N;
            foreach (float y in new[] { minAltitude, maxAltitude })
                Gizmos.DrawLine(new Vector3(areaCenter.x + Mathf.Cos(a0) * areaRadius, y, areaCenter.z + Mathf.Sin(a0) * areaRadius),
                                new Vector3(areaCenter.x + Mathf.Cos(a1) * areaRadius, y, areaCenter.z + Mathf.Sin(a1) * areaRadius));
        }
        if (Application.isPlaying) Gizmos.DrawWireSphere(target, 100f);
    }
}
