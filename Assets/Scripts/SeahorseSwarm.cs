using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// In Play mode, brings the seahorses up to targetCount, spreads them across the whole swim area,
/// far from each other, and gives each one its own SeahorseSwim with its own speed and rhythm.
/// Seahorses already in the scene (objects whose name starts with seahorseName) are used first;
/// the rest are copies of the first one, or of Seahorse Prefab. In the Editor, if there is neither,
/// Assets/AssetsItaf/seahorse.glb is used. The scene itself is not changed.
/// If the scene has sea animals but no SeahorseSwarm, one is created automatically.
/// </summary>
public class SeahorseSwarm : MonoBehaviour
{
    const string EditorModelPath = "Assets/AssetsItaf/seahorse.glb";

    [Tooltip("Number of seahorses wanted.")]
    public int targetCount = 20;

    [Tooltip("Objects whose name starts with this are seahorses already in the scene.")]
    public string seahorseName = "seahorse";

    [Tooltip("Model to copy when the scene has no seahorse. Needed in a build if the scene has none.")]
    public GameObject seahorsePrefab;

    [Tooltip("Height of a seahorse, in units, for every seahorse (those already in the scene included). 0 = a fifth of the size of the jellyfish.")]
    public float seahorseHeight = 0f;

    [Tooltip("Use the space the sharks, jellyfish and turtles already use as the swim area.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the seahorses swim in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 2000f), new Vector3(6000f, 1200f, 4000f));

    [Tooltip("Smallest distance between two seahorses at the start. 0 = worked out from the area size and count.")]
    public float minSpacing = 0f;

    [Tooltip("Swimming speed range, in seahorse heights per second.")]
    public Vector2 speedRange = new Vector2(0.15f, 0.35f);

    [Tooltip("Size range, as a multiple of the base size.")]
    public Vector2 sizeRange = new Vector2(0.8f, 1.2f);

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<SeahorseSwarm>() != null)
            return;
        if (FindSeahorses("seahorse").Count > 0 || OceanSwimArea.TryGet(out _))
            new GameObject("SeahorseSwarm").AddComponent<SeahorseSwarm>();
    }

    void Start()
    {
        var existing = FindSeahorses(seahorseName);
        GameObject template = existing.Count > 0 ? existing[0].gameObject : seahorsePrefab;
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

        // Wrap every seahorse in a pivot at its centre, snout toward +Z.
        var pivots = new List<Transform>();
        // Every seahorse, the ones already in the scene included, gets the same base size.
        float height = seahorseHeight > 0f ? seahorseHeight : DefaultHeight();
        foreach (var s in existing)
            pivots.Add(Wrap(s, s.name, height));

        for (int i = pivots.Count; i < targetCount; i++)
        {
            var model = Instantiate(template);
            model.name = template.name;
            pivots.Add(Wrap(model.transform, "Seahorse " + (i + 1), height));
        }

        float spacing = minSpacing > 0f ? minSpacing : OceanSwimArea.DefaultSpacing(area, pivots.Count);

        // Starting places spread over the whole area, far from each other.
        var starts = OceanSwimArea.SpreadPoints(pivots.Count, area, spacing, rng);
        for (int n = 0; n < pivots.Count; n++)
        {
            var pivot = pivots[n];
            Vector3 p = starts[n];

            pivot.localScale *= Range(sizeRange.x, sizeRange.y);
            pivot.SetPositionAndRotation(p, Quaternion.Euler(0f, Range(0f, 360f), 0f));
            float h = Height(pivot);

            var swim = pivot.gameObject.AddComponent<SeahorseSwim>();
            swim.swimArea = area;
            swim.speed = Range(speedRange.x, speedRange.y) * h;
            swim.turnRate = Range(18f, 35f);
            swim.personalSpace = Mathf.Max(spacing * 0.6f, h * 4f);
            swim.bobHeight = h * Range(0.04f, 0.08f);
            swim.bobPeriod = Range(3f, 5.5f);
            swim.tailPeriod = Range(2.5f, 4f);
            swim.tailCurl = Range(9f, 15f);
            swim.seed = rng.Next(1, int.MaxValue);
        }
    }

    /// <summary>
    /// Puts the model under a new pivot object at the centre of its mesh, turned so its snout faces
    /// the pivot's +Z. If height is above 0, the pivot is scaled so the seahorse is that tall.
    /// </summary>
    Transform Wrap(Transform model, string name, float height)
    {
        var pivot = new GameObject(name).transform;
        pivot.SetParent(model.parent, false);
        pivot.SetPositionAndRotation(model.position, Quaternion.identity);
        model.SetParent(pivot, true);

        // Measure the mesh in pivot space: centre, height, and where the snout points.
        var pts = SamplePoints(model, pivot);
        if (pts.Count > 0)
        {
            Bounds b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);

            // Body axis from the middle of the body; the snout is the head point farthest from it.
            Vector3 axis = Vector3.zero; int n = 0;
            foreach (var p in pts)
                if (p.y > b.min.y + 0.35f * b.size.y && p.y < b.min.y + 0.65f * b.size.y) { axis += p; n++; }
            if (n > 0) axis /= n; else axis = b.center;

            Vector3 snout = axis;
            float best = -1f;
            foreach (var p in pts)
            {
                if (p.y < b.min.y + 0.75f * b.size.y || p.y > b.min.y + 0.95f * b.size.y) continue;
                float d = (p.x - axis.x) * (p.x - axis.x) + (p.z - axis.z) * (p.z - axis.z);
                if (d > best) { best = d; snout = p; }
            }
            float snoutYaw = Mathf.Atan2(snout.x - axis.x, snout.z - axis.z) * Mathf.Rad2Deg;

            // Turn the model around its body axis so the snout faces +Z, then centre it on the pivot.
            model.RotateAround(pivot.TransformPoint(axis), Vector3.up, -snoutYaw);
            model.localPosition -= new Vector3(axis.x, b.center.y, axis.z);

            if (height > 0f && b.size.y > 1e-5f)
                pivot.localScale = Vector3.one * (height / b.size.y);
        }
        return pivot;
    }

    static List<Vector3> SamplePoints(Transform model, Transform space)
    {
        var pts = new List<Vector3>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            var m = space.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i += 5)
                pts.Add(m.MultiplyPoint3x4(v[i]));
        }
        if (pts.Count == 0)
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                pts.Add(space.InverseTransformPoint(r.bounds.min));
                pts.Add(space.InverseTransformPoint(r.bounds.max));
            }
        return pts;
    }

    static float Height(Transform t)
    {
        bool any = false;
        Bounds b = default;
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any ? b.size.y : 1f;
    }

    /// <summary>A fifth of the size of the jellyfish (or of the turtles): small, like real seahorses.</summary>
    static float DefaultHeight()
    {
        var sizes = new List<float>();
        foreach (var j in FindObjectsByType<JellyfishDrift>())
            sizes.Add(Size(j.transform));
        if (sizes.Count == 0)
            foreach (var t in SeaTurtleManager.FindTurtles("seaturtle3dmodel"))
                sizes.Add(Size(t));
        sizes.RemoveAll(s => s <= 0f);
        if (sizes.Count == 0)
            return 20f;
        sizes.Sort();
        return sizes[sizes.Count / 2] * 0.2f;
    }

    static float Size(Transform t)
    {
        bool any = false;
        Bounds b = default;
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return any ? Mathf.Max(b.size.x, b.size.y, b.size.z) : 0f;
    }

    /// <summary>Seahorse roots in the scene: objects named seahorseName..., not nested in another one.</summary>
    public static List<Transform> FindSeahorses(string namePrefix)
    {
        var result = new List<Transform>();
        if (string.IsNullOrEmpty(namePrefix))
            return result;
        foreach (var t in FindObjectsByType<Transform>())
        {
            // Skip this manager (its name starts with "Seahorse" too), seahorses already set up,
            // and anything with nothing to draw.
            if (!Is(t, namePrefix) || t.GetComponent<SeahorseSwarm>() != null
                || t.GetComponentInParent<SeahorseSwim>() != null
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
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
    }
}
