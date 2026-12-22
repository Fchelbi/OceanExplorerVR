using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// In Play mode, brings the octopuses (alien_in_the_water_-_octopus_sculpt) up to targetCount,
/// spreads them across the whole swim area, far from each other, and gives each one its own
/// OctopusSwim with its own speed, rhythm, size and route.
/// Octopuses already in the scene (objects whose name starts with octopusName) are used first;
/// the rest are copies of the first one, or of Octopus Prefab. In the Editor, if there is neither,
/// the model is loaded from Assets/AssetsItaf. The scene itself is not changed.
/// If the scene has sea animals but no OctopusSwarm, one is created automatically.
/// </summary>
public class OctopusSwarm : MonoBehaviour
{
    const string DefaultName = "alien_in_the_water_-_octopus_sculpt";
    const string EditorModelPath = "Assets/AssetsItaf/alien_in_the_water_-_octopus_sculpt.glb";

    [Tooltip("Number of octopuses wanted.")]
    public int targetCount = 30;

    [Tooltip("Objects whose name starts with this are octopuses already in the scene.")]
    public string octopusName = DefaultName;

    [Tooltip("Model to copy when the scene has no octopus. Needed in a build if the scene has none.")]
    public GameObject octopusPrefab;

    [Tooltip("Height of an octopus (head to tentacle tips), in units, for every octopus. 0 = about the size of the jellyfish.")]
    public float octopusHeight = 0f;

    [Tooltip("Use the shared underwater space (OceanSwimArea) as the swim area.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the octopuses swim in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 0f), new Vector3(14000f, 4000f, 14000f));

    [Tooltip("Smallest distance between two octopuses at the start. 0 = worked out from the area size and count.")]
    public float minSpacing = 0f;

    [Tooltip("Swimming speed range, in octopus heights per second.")]
    public Vector2 speedRange = new Vector2(0.15f, 0.3f);

    [Tooltip("Size range, as a multiple of the base size.")]
    public Vector2 sizeRange = new Vector2(0.8f, 1.2f);

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<OctopusSwarm>() != null)
            return;
        if (FindOctopuses(DefaultName).Count > 0 || OceanSwimArea.TryGet(out _))
            new GameObject("OctopusSwarm").AddComponent<OctopusSwarm>();
    }

    void Start()
    {
        var existing = FindOctopuses(octopusName);
        GameObject template = existing.Count > 0 ? existing[0].gameObject : octopusPrefab;
#if UNITY_EDITOR
        if (template == null)
            template = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(EditorModelPath);
#endif
        if (template == null)
            return;

        var rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();
        float Range(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        Bounds area = swimArea;
        if (autoSwimArea && OceanSwimArea.TryGet(out var shared))
            area = shared;
        swimArea = area;

        // Every octopus, the ones already in the scene included, gets the same base size.
        float height = octopusHeight > 0f ? octopusHeight : DefaultHeight();
        var pivots = new List<Transform>();
        foreach (var o in existing)
            pivots.Add(Wrap(o, o.name, height));
        for (int i = pivots.Count; i < targetCount; i++)
        {
            var model = Instantiate(template);
            model.name = template.name;
            pivots.Add(Wrap(model.transform, "Octopus " + (i + 1), height));
        }

        float spacing = minSpacing > 0f ? minSpacing : OceanSwimArea.DefaultSpacing(area, pivots.Count);

        // Starting places spread over the whole area, far from each other.
        var starts = OceanSwimArea.SpreadPoints(pivots.Count, area, spacing, rng);
        for (int n = 0; n < pivots.Count; n++)
        {
            var pivot = pivots[n];
            pivot.localScale *= Range(sizeRange.x, sizeRange.y);
            float h = Size(pivot).y;
            pivot.SetPositionAndRotation(starts[n], Quaternion.Euler(0f, Range(0f, 360f), 0f));

            var swim = pivot.gameObject.AddComponent<OctopusSwim>();
            swim.swimArea = area;
            swim.speed = Range(speedRange.x, speedRange.y) * h;
            swim.pulsePeriod = Range(2.8f, 4.5f);
            swim.turnRate = Range(10f, 20f);
            swim.personalSpace = Mathf.Max(spacing * 0.6f, h * 3f);
            swim.tentacleSwing = Range(11f, 17f);
            swim.seed = rng.Next(1, int.MaxValue);
        }
    }

    /// <summary>
    /// Puts the model under a new pivot object at the centre of its mesh. If height is above 0, the
    /// pivot is scaled so the octopus is that tall.
    /// </summary>
    static Transform Wrap(Transform model, string name, float height)
    {
        var pivot = new GameObject(name).transform;
        pivot.SetParent(model.parent, false);
        Bounds b = WorldBounds(model);
        pivot.SetPositionAndRotation(b.center, Quaternion.identity);
        model.SetParent(pivot, true);
        if (height > 0f && b.size.y > 1e-5f)
            pivot.localScale = Vector3.one * (height / b.size.y);
        return pivot;
    }

    static Bounds WorldBounds(Transform t)
    {
        bool any = false;
        Bounds b = new Bounds(t.position, Vector3.zero);
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    static Vector3 Size(Transform t) => WorldBounds(t).size;

    /// <summary>About the size of the jellyfish (or twice a turtle), so the octopuses fit the scene.</summary>
    static float DefaultHeight()
    {
        var sizes = new List<float>();
        foreach (var j in FindObjectsByType<JellyfishDrift>())
        {
            Vector3 s = Size(j.transform);
            sizes.Add(Mathf.Max(s.x, s.y, s.z));
        }
        if (sizes.Count == 0)
            foreach (var t in SeaTurtleManager.FindTurtles("seaturtle3dmodel"))
            {
                Vector3 s = Size(t);
                sizes.Add(2f * Mathf.Max(s.x, s.y, s.z));
            }
        sizes.RemoveAll(s => s <= 0f);
        if (sizes.Count == 0)
            return 300f;
        sizes.Sort();
        return sizes[sizes.Count / 2];
    }

    /// <summary>Octopus roots in the scene: objects named namePrefix..., not nested in another one.</summary>
    public static List<Transform> FindOctopuses(string namePrefix)
    {
        var result = new List<Transform>();
        if (string.IsNullOrEmpty(namePrefix))
            return result;
        foreach (var t in FindObjectsByType<Transform>())
        {
            if (!Is(t, namePrefix) || t.GetComponent<OctopusSwarm>() != null
                || t.GetComponentInParent<OctopusSwim>() != null
                || t.GetComponentInChildren<Renderer>() == null) continue;
            bool nested = false;
            for (var p = t.parent; p != null; p = p.parent)
                if (Is(p, namePrefix)) { nested = true; break; }
            if (!nested) result.Add(t);
        }
        result.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return result;
    }

    static bool Is(Transform t, string prefix) =>
        t.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase);

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.8f, 0.3f, 1f);
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
    }
}
