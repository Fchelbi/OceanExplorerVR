using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Realistic post-harpoon reaction for rigged low-poly fish:
/// 1. Drives the actual spine/tail bones (Bone.001_5 -> Bone.002_4 -> Bone.003_3)
///    with a travelling S-curve panic wave that bursts, pauses, twitches, and calms down.
/// 2. Smoothly scales the fish down from its large "in-water visibility" scale to a
///    realistic handheld size (matching FishingController's 0.2f carry scale without double-shrinking).
/// 3. Gently drifts the caught fish to a comfortable water/bow sightline so it is easy to grab.
/// </summary>
[DisallowMultipleComponent]
public class CaughtFishReaction : MonoBehaviour
{
    [Header("Realistic Size Transition")]
    [Tooltip("Smoothly scales the fish from its huge underwater scale to a visible caught-in-water size while waiting to be grabbed.")]
    [SerializeField] private bool shrinkOnCatch = true;
    [SerializeField, Range(0.15f, 1.0f)] private float caughtScaleFactor = 0.55f;
    [SerializeField, Range(0.15f, 1.5f)] private float shrinkDuration = 0.55f;
    [Tooltip("Final handheld/bucket scale factor applied when grabbed (relative to original water scale).")]
    [SerializeField, Range(0.08f, 0.4f)] private float grabCarryScaleFactor = 0.12f;

    [Header("Skeletal Spine Thrash (Real Bones)")]
    [SerializeField, Range(1.0f, 8.0f)] private float thrashDuration = 4.2f;
    [SerializeField, Range(10f, 65f)] private float tailWhipAngleDegrees = 40f;
    [SerializeField, Range(8f, 28f)] private float thrashFrequency = 18.5f;
    [SerializeField, Range(0f, 28f)] private float bodyFollowRollDegrees = 16f;

    [Header("Impact Splash & Flop Hops")]
    [SerializeField, Range(0.1f, 0.7f)] private float joltDuration = 0.28f;
    [SerializeField, Range(0f, 1.5f)] private float joltDistance = 0.48f;
    [SerializeField, Range(0f, 1.2f)] private float joltHeight = 0.42f;
    [SerializeField, Range(0f, 0.6f)] private float flopHopHeight = 0.24f;
    [SerializeField, Range(0f, 0.5f)] private float flopDriftRadius = 0.22f;
    [SerializeField, Range(0f, 95f)] private float stunnedRollDegrees = 74f;

    [Header("Easy Pickup Sightline (Optional)")]
    [Tooltip("Disabled by default so the fish stays where you hit it and you move/aim toward it to grab it.")]
    [SerializeField] private bool pullCloserToBoat = false;
    [SerializeField, Range(1.8f, 8.0f)] private float easyGrabDistance = 3.2f;
    [Tooltip("Target offset below player eye level (only used if pullCloserToBoat is enabled).")]
    [SerializeField, Range(0.25f, 1.6f)] private float belowEyeOffset = 0.72f;
    [SerializeField, Range(1f, 10f)] private float pullSpeed = 3.6f;
    [SerializeField, Range(0f, 0.15f)] private float idleBobAmplitude = 0.055f;
    [SerializeField, Range(0.5f, 4.0f)] private float idleBobSpeed = 2.1f;

    private static readonly float[] BoneWeights = { 0.45f, 0.95f, 1.65f, 1.9f };

    private Transform[] spineBones;
    private Quaternion[] baseBoneRotations;
    private Vector3[] boneLocalBendAxes;

    private Vector3 basePosition;
    private Vector3 joltOffset;
    private Vector3 pullTargetPosition;
    private bool hasPullTarget;

    private Vector3 startScale;
    private Vector3 targetScale;
    private bool hasScaleTarget;

    private Quaternion baseRotation;
    private float elapsed;
    private float rollSign = 1f;
    private bool active;
    private XRGrabInteractable grabInteractable;

    public void Play(Vector3 impactDirection, Transform playerOrBoatReference)
    {
        basePosition = transform.position;
        baseRotation = transform.rotation;
        startScale = transform.localScale;
        rollSign = UnityEngine.Random.value > 0.5f ? 1f : -1f;
        grabInteractable = GetComponent<XRGrabInteractable>();

        ResolveSpineBones();

        // Use an intermediate caught-in-water size (0.45x) without locking out the smaller grab/bucket scale (0.2x).
        hasScaleTarget = false;
        if (shrinkOnCatch)
        {
            var fishAI = GetComponent<FishAI>();
            targetScale = fishAI != null
                ? fishAI.GetCaughtWaterScale(caughtScaleFactor)
                : startScale * caughtScaleFactor;
            hasScaleTarget = true;
        }

        Vector3 dir = impactDirection;
        if (dir.sqrMagnitude < 0.001f)
            dir = transform.forward;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f)
            dir = Vector3.forward;
        dir.Normalize();

        joltOffset = dir * joltDistance + Vector3.up * joltHeight;

        hasPullTarget = false;
        if (pullCloserToBoat && playerOrBoatReference != null)
        {
            Vector3 refPos = playerOrBoatReference.position;
            Vector3 fromRef = basePosition - refPos;
            Vector3 flatFromRef = new Vector3(fromRef.x, 0f, fromRef.z);
            float currentDist = flatFromRef.magnitude;

            if (currentDist > easyGrabDistance)
            {
                Vector3 approachDir = flatFromRef / currentDist;
                pullTargetPosition = refPos + approachDir * easyGrabDistance;
                pullTargetPosition.y = Mathf.Min(basePosition.y, refPos.y - belowEyeOffset);
                hasPullTarget = true;
            }
            else if (basePosition.y > refPos.y - belowEyeOffset)
            {
                pullTargetPosition = new Vector3(basePosition.x, refPos.y - belowEyeOffset, basePosition.z);
                hasPullTarget = true;
            }
        }

        elapsed = 0f;
        active = true;
        enabled = true;
    }

    public void StopReaction()
    {
        if (!active && !hasScaleTarget)
            return;

        active = false;
        enabled = false;
        hasScaleTarget = false;

        // Relax spine bones smoothly back to neutral pose so the fish lies cleanly in the bucket.
        if (spineBones != null && baseBoneRotations != null)
        {
            for (int i = 0; i < spineBones.Length; i++)
            {
                if (spineBones[i] != null)
                    spineBones[i].localRotation = baseBoneRotations[i];
            }
        }
    }

    private void Update()
    {
        // Strictly zero allocations per frame.
        if (!active)
            return;

        if (grabInteractable != null && grabInteractable.isSelected)
        {
            var fishAI = GetComponent<FishAI>();
            if (fishAI != null)
                fishAI.ScaleForCarrying(grabCarryScaleFactor);
            else
                StopReaction();
            return;
        }

        float dt = Time.deltaTime;
        elapsed += dt;

        // 1. Smoothly transition from large underwater visibility scale -> realistic handheld size.
        if (hasScaleTarget)
        {
            float sT = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, shrinkDuration));
            if (sT >= 1f)
            {
                transform.localScale = targetScale;
                hasScaleTarget = false;
            }
            else
            {
                float smoothST = sT * sT * (3f - 2f * sT);
                transform.localScale = Vector3.LerpUnclamped(startScale, targetScale, smoothST);
            }
        }

        // 2. Multi-burst organic panic envelope (strong hit spasm -> brief pause -> second flop -> calm drift).
        float energy = ComputePanicEnergy(elapsed);

        // 3. Impact recoil hop + energetic in-place flop hops + gentle buoyancy bob (stays where hit by default).
        Vector3 position;
        if (elapsed <= joltDuration)
        {
            float jt = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, joltDuration));
            float splashArc = Mathf.Sin(jt * Mathf.PI);
            position = basePosition + joltOffset * splashArc;
        }
        else
        {
            if (pullCloserToBoat && hasPullTarget)
            {
                basePosition = Vector3.MoveTowards(basePosition, pullTargetPosition, pullSpeed * dt);
                if ((basePosition - pullTargetPosition).sqrMagnitude < 0.0004f)
                    hasPullTarget = false;
            }

            float bobPhase = (elapsed - joltDuration) * idleBobSpeed;
            float bob = Mathf.Sin(bobPhase) * idleBobAmplitude + Mathf.Sin(bobPhase * 0.47f) * (idleBobAmplitude * 0.35f);

            // Lively splash hops and small lateral wiggle around the impact spot during strong thrash bursts.
            float flopHop = Mathf.Abs(Mathf.Sin(elapsed * (thrashFrequency * 0.36f))) * flopHopHeight * energy;
            float driftX = Mathf.Sin(elapsed * 4.3f) * flopDriftRadius * energy;
            float driftZ = Mathf.Cos(elapsed * 3.7f) * (flopDriftRadius * 0.75f) * energy;

            position = basePosition;
            position.x += driftX;
            position.y += bob + flopHop;
            position.z += driftZ;
        }

        // 4. Stunned roll onto side + strong body flop/arch synchronized with the tail thrash.
        float rollT = Mathf.Clamp01(elapsed / 1.35f);
        float smoothRoll = rollT * rollT * (3f - 2f * rollT);
        float rollAngle = stunnedRollDegrees * rollSign * smoothRoll;

        float phase = elapsed * thrashFrequency;
        float rootTwist = Mathf.Sin(phase) * bodyFollowRollDegrees * energy;
        float rootYaw = Mathf.Sin(phase * 0.5f + 0.4f) * (bodyFollowRollDegrees * 0.85f) * energy;
        float rootPitch = Mathf.Sin(phase * 0.5f) * 11f * energy - (1f - smoothRoll) * 8f * Mathf.Clamp01(elapsed * 4f);

        transform.SetPositionAndRotation(
            position,
            baseRotation * Quaternion.Euler(rootPitch, rootYaw, rollAngle + rootTwist));

        // 5. Real skeletal S-curve travelling wave along the fish's actual spine bones!
        if (spineBones != null)
        {
            for (int i = 0; i < spineBones.Length; i++)
            {
                Transform bone = spineBones[i];
                if (bone == null)
                    continue;

                float weight = i < BoneWeights.Length ? BoneWeights[i] : BoneWeights[BoneWeights.Length - 1];
                float wave = Mathf.Sin(phase - i * 0.92f);
                float angle = wave * tailWhipAngleDegrees * weight * energy;

                // Subtle living twitch / water sway even after the main struggle settles.
                if (energy < 0.08f)
                    angle += Mathf.Sin(elapsed * 2.2f - i * 0.8f) * (4.0f * weight);

                bone.localRotation = Quaternion.AngleAxis(angle, boneLocalBendAxes[i]) * baseBoneRotations[i];
            }
        }
    }

    private float ComputePanicEnergy(float t)
    {
        if (t >= thrashDuration)
            return 0f;

        // Burst 1: Intense impact struggle.
        float burst1 = Mathf.Exp(-t * 1.9f);

        // Burst 2: Strong second thrash ~0.95s later.
        float dt2 = t - 0.95f;
        float burst2 = dt2 > 0f ? 0.92f * Mathf.Exp(-dt2 * 2.5f) * Mathf.Clamp01(dt2 * 10f) : 0f;

        // Burst 3: Third flop burst ~2.05s later.
        float dt3 = t - 2.05f;
        float burst3 = dt3 > 0f ? 0.68f * Mathf.Exp(-dt3 * 3.0f) * Mathf.Clamp01(dt3 * 10f) : 0f;

        // Burst 4: Final twitch shudder ~3.10s later.
        float dt4 = t - 3.10f;
        float burst4 = dt4 > 0f ? 0.42f * Mathf.Exp(-dt4 * 3.8f) * Mathf.Clamp01(dt4 * 10f) : 0f;

        float envelope = Mathf.Clamp01(burst1 + burst2 + burst3 + burst4);

        // Fade cleanly to 0 at end of thrashDuration.
        float tailFade = 1f - Mathf.Clamp01((t - (thrashDuration - 0.55f)) / 0.55f);
        return envelope * tailFade;
    }

    private void ResolveSpineBones()
    {
        var allTransforms = GetComponentsInChildren<Transform>(true);
        var found = new List<Transform>(4);

        // Prefer the exact rigged spine chain from Poisson_Agent.prefab in head -> tail order.
        string[] orderedNames = { "Bone.001_5", "Bone.002_4", "Bone.003_3" };
        for (int n = 0; n < orderedNames.Length; n++)
        {
            for (int i = 0; i < allTransforms.Length; i++)
            {
                if (allTransforms[i].name == orderedNames[n])
                {
                    found.Add(allTransforms[i]);
                    break;
                }
            }
        }

        // Generic fallback for any other rigged fish prefab.
        if (found.Count == 0)
        {
            for (int i = 0; i < allTransforms.Length; i++)
            {
                string n = allTransforms[i].name;
                if (n.IndexOf("Bone", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    n.IndexOf("root", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    found.Add(allTransforms[i]);
                }
            }
            found.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        }

        if (found.Count == 0)
        {
            spineBones = null;
            baseBoneRotations = null;
            boneLocalBendAxes = null;
            return;
        }

        spineBones = found.ToArray();
        baseBoneRotations = new Quaternion[spineBones.Length];
        boneLocalBendAxes = new Vector3[spineBones.Length];

        // Map the fish root's UP axis into each bone's parent local space so every bone bends
        // sideways (real fish S-curve) regardless of GLTF/Blender armature axis orientation.
        Vector3 worldBendAxis = transform.up;
        for (int i = 0; i < spineBones.Length; i++)
        {
            Transform bone = spineBones[i];
            baseBoneRotations[i] = bone.localRotation;

            Vector3 localAxis = bone.parent != null
                ? bone.parent.InverseTransformDirection(worldBendAxis)
                : Vector3.up;

            boneLocalBendAxes[i] = localAxis.sqrMagnitude > 0.0001f ? localAxis.normalized : Vector3.up;
        }
    }
}
