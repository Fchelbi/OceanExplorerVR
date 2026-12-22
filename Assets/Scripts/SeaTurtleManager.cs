using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Finds every sea turtle in the scene (objects whose name starts with turtleName), spreads them
/// out across the swim area, far from each other, and gives each one its own SeaTurtleSwim with
/// its own speed, rhythm and route, so they swim alone and not as a group.
/// If the scene has turtles but no SeaTurtleManager, one is created automatically in Play mode.
/// </summary>
public class SeaTurtleManager : MonoBehaviour
{
    [Tooltip("Objects whose name starts with this (for example \"seaturtle3dmodel (12)\") are turtles.")]
    public string turtleName = "seaturtle3dmodel";

    [Tooltip("Size the swim area from the space the sharks and jellyfish already use, plus where the turtles are now.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the turtles swim in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 2000f), new Vector3(6000f, 1200f, 4000f));

    [Tooltip("Move each turtle to its own random starting place when Play starts.")]
    public bool spreadOnStart = true;

    [Tooltip("Smallest distance between two turtles at the start. 0 = worked out from the area size and turtle count.")]
    public float minSpacing = 0f;

    [Tooltip("Size of every turtle, as a multiple of its size in the scene.")]
    public float sizeMultiplier = 2.5f;

    [Tooltip("Swimming speed range, in turtle body lengths per second.")]
    public Vector2 speedRange = new Vector2(0.35f, 0.7f);

    [Tooltip("Seconds per flipper stroke, chosen at random in this range for each turtle.")]
    public Vector2 strokePeriodRange = new Vector2(2.4f, 3.8f);

    [Tooltip("Turning speed range, in degrees per second.")]
    public Vector2 turnRateRange = new Vector2(12f, 25f);

    [Tooltip("Up and down angle of the front flippers, in degrees.")]
    public float frontFlapAngle = 35f;

    [Tooltip("Paddle angle of the rear flippers, in degrees.")]
    public float rearFlapAngle = 15f;

    [Tooltip("Rotation that turns the model so its head faces forward (+Z). (0, 90, 0) fits seaturtle3dmodel.")]
    public Vector3 modelRotationOffset = new Vector3(0f, 90f, 0f);

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<SeaTurtleManager>() != null)
            return;
        if (FindTurtles("seaturtle3dmodel").Count > 0)
            new GameObject("SeaTurtleManager").AddComponent<SeaTurtleManager>();
    }

    void Start()
    {
        var turtles = FindTurtles(turtleName);
        if (turtles.Count == 0)
            return;

        var rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();
        float Range(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        if (sizeMultiplier > 0f && !Mathf.Approximately(sizeMultiplier, 1f))
            foreach (var t in turtles)
                t.localScale *= sizeMultiplier;

        float bodyLength = 0f;
        foreach (var t in turtles)
            bodyLength = Mathf.Max(bodyLength, BodyLength(t));
        if (bodyLength <= 0f) bodyLength = 1f;

        Bounds area = autoSwimArea ? AutoArea(turtles, bodyLength) : swimArea;
        swimArea = area;

        float spacing = minSpacing > 0f ? minSpacing : OceanSwimArea.DefaultSpacing(area, turtles.Count);

        // Starting places spread over the whole area, far from each other.
        var starts = OceanSwimArea.SpreadPoints(turtles.Count, area, spacing, rng);
        for (int i = 0; i < turtles.Count; i++)
        {
            var t = turtles[i];
            Vector3 p = spreadOnStart ? starts[i] : t.position;

            float yaw = Range(0f, 360f);
            t.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(modelRotationOffset));

            var swim = t.GetComponent<SeaTurtleSwim>();
            if (swim == null) swim = t.gameObject.AddComponent<SeaTurtleSwim>();
            float length = BodyLength(t);
            if (length <= 0f) length = bodyLength;
            swim.swimArea = area;
            swim.speed = Range(speedRange.x, speedRange.y) * length;
            swim.turnRate = Range(turnRateRange.x, turnRateRange.y);
            swim.strokePeriod = Range(strokePeriodRange.x, strokePeriodRange.y);
            swim.personalSpace = Mathf.Max(spacing * 0.6f, length * 4f);
            swim.frontFlapAngle = frontFlapAngle * Range(0.85f, 1.15f);
            swim.rearFlapAngle = rearFlapAngle * Range(0.85f, 1.15f);
            swim.modelRotationOffset = modelRotationOffset;
            swim.seed = rng.Next(1, int.MaxValue);
        }
    }

    /// <summary>Turtle roots in the scene: objects named turtleName..., not nested in another turtle.</summary>
    public static List<Transform> FindTurtles(string namePrefix)
    {
        var result = new List<Transform>();
        if (string.IsNullOrEmpty(namePrefix))
            return result;

        foreach (var t in FindObjectsByType<Transform>())
        {
            if (!IsTurtle(t, namePrefix)) continue;
            bool nested = false;
            for (var p = t.parent; p != null; p = p.parent)
                if (IsTurtle(p, namePrefix)) { nested = true; break; }
            if (!nested) result.Add(t);
        }
        result.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return result;
    }

    static bool IsTurtle(Transform t, string prefix) =>
        t.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase);

    static float BodyLength(Transform t)
    {
        bool any = false;
        Bounds b = default;
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any ? Mathf.Max(b.size.x, b.size.z) : 0f;
    }

    Bounds AutoArea(List<Transform> turtles, float bodyLength)
    {
        if (!OceanSwimArea.TryGet(out var b))
            return swimArea;

        // Never smaller than a comfortable space for this many turtles.
        float minSize = bodyLength * 12f;
        Vector3 size = b.size;
        size.x = Mathf.Max(size.x, minSize * 2f);
        size.y = Mathf.Max(size.y, minSize * 0.5f);
        size.z = Mathf.Max(size.z, minSize * 2f);
        return new Bounds(b.center, size);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.6f);
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
    }
}
