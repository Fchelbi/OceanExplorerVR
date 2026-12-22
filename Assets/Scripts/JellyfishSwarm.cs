using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// In Play mode, brings the jellyfish up to targetCount by copying the ones already in the scene
/// (every object with a JellyfishDrift), spreads them out across the whole swim area, and swaps
/// their back-and-forth JellyfishDrift for a free-roaming JellyfishWander, each with its own
/// speed, pulse rhythm, size and route. The scene itself is not changed.
/// If the scene has jellyfish but no JellyfishSwarm, one is created automatically.
/// </summary>
public class JellyfishSwarm : MonoBehaviour
{
    [Tooltip("Number of jellyfish wanted. Copies of the existing ones are added up to this number.")]
    public int targetCount = 30;

    [Tooltip("Use the space the sharks, jellyfish and turtles already use as the swim area.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the jellyfish swim in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 2000f), new Vector3(6000f, 1200f, 4000f));

    [Tooltip("Smallest distance between two jellyfish at the start. 0 = worked out from the area size and count.")]
    public float minSpacing = 0f;

    [Tooltip("Swimming speed range, in units per second.")]
    public Vector2 speedRange = new Vector2(40f, 80f);

    [Tooltip("Pulse rhythm range, as a multiple of the pulse animation's length (1 = normal speed).")]
    public Vector2 pulsePeriodScale = new Vector2(0.85f, 1.25f);

    [Tooltip("Size range, as a multiple of the original size.")]
    public Vector2 sizeRange = new Vector2(0.8f, 1.2f);

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<JellyfishSwarm>() != null)
            return;
        if (FindObjectsByType<JellyfishDrift>().Length > 0)
            new GameObject("JellyfishSwarm").AddComponent<JellyfishSwarm>();
    }

    void Start()
    {
        var originals = new List<JellyfishDrift>(FindObjectsByType<JellyfishDrift>());
        originals.RemoveAll(j => !j.enabled);
        if (originals.Count == 0)
            return;
        originals.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        var rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();
        float Range(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        Bounds area = swimArea;
        if (autoSwimArea && OceanSwimArea.TryGet(out var shared))
            area = shared;
        swimArea = area;

        // Copies, up to targetCount.
        var jellies = new List<JellyfishDrift>(originals);
        for (int i = jellies.Count; i < targetCount; i++)
        {
            var source = originals[i % originals.Count];
            var copy = Instantiate(source.gameObject, source.transform.parent);
            copy.name = source.name + " (copy " + (i - originals.Count + 1) + ")";
            jellies.Add(copy.GetComponent<JellyfishDrift>());
        }

        float spacing = minSpacing > 0f ? minSpacing : OceanSwimArea.DefaultSpacing(area, jellies.Count);

        // Starting places spread over the whole area, far from each other.
        var starts = OceanSwimArea.SpreadPoints(jellies.Count, area, spacing, rng);
        for (int n = 0; n < jellies.Count; n++)
        {
            var drift = jellies[n];
            Vector3 p = starts[n];

            var t = drift.transform;
            t.SetPositionAndRotation(p, Quaternion.Euler(0f, Range(0f, 360f), 0f) * t.rotation);
            t.localScale *= Range(sizeRange.x, sizeRange.y);

            float periodScale = Range(pulsePeriodScale.x, pulsePeriodScale.y);
            float offset = Range(0f, 1f);
            var animator = drift.GetComponentInChildren<Animator>();
            if (animator != null)
                animator.speed = 1f / Mathf.Max(periodScale, 0.01f);

            var wander = drift.GetComponent<JellyfishWander>();
            if (wander == null) wander = drift.gameObject.AddComponent<JellyfishWander>();
            wander.swimArea = area;
            wander.speed = Range(speedRange.x, speedRange.y);
            wander.pulseStrength = drift.pulseStrength;
            wander.pulsePeriod = drift.pulsePeriod * periodScale;
            wander.animationOffset = offset;
            wander.maxTilt = drift.maxTilt;
            wander.turnRate = Range(8f, 16f);
            wander.personalSpace = spacing * 0.6f;
            wander.seed = rng.Next(1, int.MaxValue);

            drift.enabled = false;
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
    }
}
