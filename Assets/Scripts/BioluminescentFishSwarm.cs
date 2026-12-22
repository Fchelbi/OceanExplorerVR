using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// In Play mode, brings the futuristic bioluminescent fish up to targetCount, spreads them across the whole swim area,
/// far from each other, and makes each one swim freely and alone (SharkWander) while its body
/// undulates (BakedUndulation: shared precomputed poses, cheap enough for a hundred fish), each
/// with its own speed and rhythm.
/// Fish already in the scene (objects whose name starts with fishName) are used first; the rest
/// are copies of the first one, or of Fish Prefab. In the Editor, if there is neither,
/// Assets/AssetsItaf/futuristic_bioluminescent_fish.glb is used. The scene itself is not changed.
/// If the scene has sea animals but no BioluminescentFishSwarm, one is created automatically.
/// </summary>
public class BioluminescentFishSwarm : MonoBehaviour
{
    const string DefaultName = "futuristic_bioluminescent_fish";
    const string EditorModelPath = "Assets/AssetsItaf/futuristic_bioluminescent_fish.glb";

    [Tooltip("Number of fish wanted.")]
    public int targetCount = 100;

    [Tooltip("Objects whose name starts with this are fish already in the scene.")]
    public string fishName = DefaultName;

    [Tooltip("Model to copy when the scene has no such fish. Needed in a build if the scene has none.")]
    public GameObject fishPrefab;

    [Tooltip("Head to tail length, in units, for every fish. 0 = about half the size of a typical shark.")]
    public float fishLength = 0f;

    [Tooltip("Extra turn, in degrees, so the head faces forward. 0 fits futuristic_bioluminescent_fish.glb; applied after the head is found automatically; set 180 if it still swims tail first.")]
    public float modelYawOffset = 0f;

    [Tooltip("Use the shared underwater space (OceanSwimArea) as the swim area.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the fish swim in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 0f), new Vector3(14000f, 4000f, 14000f));

    [Tooltip("Smallest distance between two fish at the start. 0 = worked out from the area size and count.")]
    public float minSpacing = 0f;

    [Tooltip("Swimming speed range, in body lengths per second.")]
    public Vector2 speedRange = new Vector2(0.6f, 1.2f);

    [Tooltip("Size range, as a multiple of the base size.")]
    public Vector2 sizeRange = new Vector2(0.8f, 1.2f);

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<BioluminescentFishSwarm>() != null)
            return;
        if (FindFish(DefaultName).Count > 0 || OceanSwimArea.TryGet(out _))
            new GameObject("BioluminescentFishSwarm").AddComponent<BioluminescentFishSwarm>();
    }

    void Start()
    {
        var existing = FindFish(fishName);
        GameObject template = existing.Count > 0 ? existing[0].gameObject : fishPrefab;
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

        // Every fish, the ones already in the scene included, gets the same base length.
        float length = fishLength > 0f ? fishLength : DefaultLength();
        var pivots = new List<Transform>();
        foreach (var b in existing)
            pivots.Add(Wrap(b, b.name, length));
        for (int i = pivots.Count; i < targetCount; i++)
        {
            var model = Instantiate(template);
            model.name = template.name;
            pivots.Add(Wrap(model.transform, "Bioluminescent Fish " + (i + 1), length));
        }

        float spacing = minSpacing > 0f ? minSpacing : OceanSwimArea.DefaultSpacing(area, pivots.Count);

        // Starting places spread over the whole area, far from each other.
        var starts = OceanSwimArea.SpreadPoints(pivots.Count, area, spacing, rng);
        for (int n = 0; n < pivots.Count; n++)
        {
            var pivot = pivots[n];
            pivot.localScale *= Range(sizeRange.x, sizeRange.y);
            float len = WorldBounds(pivot).size.z;          // measured while it still faces +Z
            pivot.SetPositionAndRotation(starts[n], Quaternion.Euler(0f, Range(0f, 360f), 0f));

            float speed = Range(speedRange.x, speedRange.y) * len;
            var swim = pivot.gameObject.AddComponent<SharkWander>();
            swim.swimArea = area;
            swim.speed = speed;
            swim.turnRate = Range(20f, 35f);
            swim.maxPitch = 20f;
            swim.personalSpace = Mathf.Max(spacing * 0.6f, len * 4f);
            swim.seed = rng.Next(1, int.MaxValue);

            // Side to side swimming, faster for faster fish. The pivot's +Z is the head.
            var body = pivot.gameObject.AddComponent<BakedUndulation>();
            body.headAxis = Vector3.forward;
            body.sideAxis = Vector3.right;
            body.amplitude = 0.07f;
            body.wavesAlongBody = 1f;
            body.headWeight = 0.1f;
            body.frequency = Mathf.Clamp(speed / Mathf.Max(len, 1e-3f) * 1.8f, 1f, 3f);
            body.timeOffset = Range(0f, 10f);
            body.enabled = false;   // it reads its settings when enabled: restart it with the values above
            body.enabled = true;
        }
    }

    /// <summary>
    /// Puts the model under a new pivot object at the centre of its mesh, head toward the pivot's +Z.
    /// If length is above 0, the pivot is scaled so the fish is that long.
    /// </summary>
    Transform Wrap(Transform model, string name, float length)
    {
        var pivot = new GameObject(name).transform;
        pivot.SetParent(model.parent, false);
        Bounds b = WorldBounds(model);
        pivot.SetPositionAndRotation(b.center, Quaternion.identity);
        model.SetParent(pivot, true);
        FishAxis.AlignHeadToZ(model, pivot);   // whatever rotation it had in the scene
        if (modelYawOffset != 0f)
            model.RotateAround(pivot.position, Vector3.up, modelYawOffset);

        b = WorldBounds(model);
        model.position -= b.center - pivot.position;
        if (length > 0f && b.size.z > 1e-5f)
            pivot.localScale = Vector3.one * (length / b.size.z);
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

    /// <summary>About half the size of a typical shark (or one and a half turtles).</summary>
    static float DefaultLength()
    {
        var sizes = new List<float>();
        foreach (var s in FindObjectsByType<SharkOrbit>())
        {
            Vector3 v = WorldBounds(s.transform).size;
            sizes.Add(0.5f * Mathf.Max(v.x, v.y, v.z));
        }
        if (sizes.Count == 0)
            foreach (var t in SeaTurtleManager.FindTurtles("seaturtle3dmodel"))
            {
                Vector3 v = WorldBounds(t).size;
                sizes.Add(1.5f * Mathf.Max(v.x, v.y, v.z));
            }
        sizes.RemoveAll(s => s <= 0f);
        if (sizes.Count == 0)
            return 150f;
        sizes.Sort();
        return sizes[sizes.Count / 2];
    }

    /// <summary>Fish roots in the scene: objects named namePrefix..., not nested in another one.</summary>
    public static List<Transform> FindFish(string namePrefix)
    {
        var result = new List<Transform>();
        if (string.IsNullOrEmpty(namePrefix))
            return result;
        foreach (var t in FindObjectsByType<Transform>())
        {
            if (!Is(t, namePrefix) || t.GetComponent<BioluminescentFishSwarm>() != null
                || t.GetComponentInParent<SharkWander>() != null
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
        Gizmos.color = new Color(0.2f, 1f, 1f);
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
    }
}
