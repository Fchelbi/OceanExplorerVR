using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// In Play mode, brings the deep sea leviathans (bloop_-_deep_sea_leviathan_animated) up to
/// targetCount, spreads them across the whole swim area, far from each other, and gives each one
/// its own LeviathanSwim with its own speed, rhythm and route.
/// Leviathans already in the scene (objects whose name starts with leviathanName) are used first;
/// the rest are copies of the first one, or of Leviathan Prefab. In the Editor, if there is neither,
/// the model and its animation clips are loaded from Assets/AssetsItaf. The scene is not changed.
/// If the scene has sea animals but no LeviathanSwarm, one is created automatically.
/// </summary>
public class LeviathanSwarm : MonoBehaviour
{
    const string EditorModelPath = "Assets/AssetsItaf/bloop_-_deep_sea_leviathan_animated.glb";

    [Tooltip("Number of leviathans wanted.")]
    public int targetCount = 30;

    [Tooltip("Objects whose name starts with this are leviathans already in the scene.")]
    public string leviathanName = "bloop_-_deep_sea_leviathan_animated";

    [Tooltip("Model to copy when the scene has none. Needed in a build if the scene has none.")]
    public GameObject leviathanPrefab;

    [Tooltip("The model's animation clips (Nadar, Flotando, Nadar_rapido, Morder, Rugido, Coletazo). Needed in a build; loaded from the model in the Editor when empty.")]
    public AnimationClip[] clips;

    [Tooltip("Head to tail length, in units, for every leviathan (those already in the scene included). 0 = five times the size of a typical shark.")]
    public float leviathanLength = 0f;

    [Tooltip("Extra turn, in degrees, after the head is pointed forward using the model's head (Cabeza) and tail (Cola) bones. Set 180 if it still swims tail first.")]
    public float modelYawOffset = 0f;

    [Tooltip("Use the space the sharks, jellyfish and turtles already use as the swim area.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the leviathans swim in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 2000f), new Vector3(6000f, 1200f, 4000f));

    [Tooltip("Smallest distance between two leviathans at the start. 0 = worked out from the area size and count.")]
    public float minSpacing = 0f;

    [Tooltip("Cruising speed range, in body lengths per second.")]
    public Vector2 speedRange = new Vector2(0.12f, 0.25f);

    [Tooltip("Size range, as a multiple of the base size.")]
    public Vector2 sizeRange = new Vector2(0.8f, 1.2f);

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<LeviathanSwarm>() != null)
            return;
        if (FindLeviathans("bloop_-_deep_sea_leviathan_animated").Count > 0 || OceanSwimArea.TryGet(out _))
            new GameObject("LeviathanSwarm").AddComponent<LeviathanSwarm>();
    }

    void Start()
    {
        var existing = FindLeviathans(leviathanName);
        GameObject template = existing.Count > 0 ? existing[0].gameObject : leviathanPrefab;
        var clipList = clips != null && clips.Length > 0 ? clips : null;
#if UNITY_EDITOR
        if (template == null)
            template = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(EditorModelPath);
        if (clipList == null)
        {
            var found = new List<AnimationClip>();
            foreach (var a in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(EditorModelPath))
                if (a is AnimationClip c && !c.name.StartsWith("__preview__")) found.Add(c);
            clipList = found.ToArray();
        }
#endif
        if (template == null)
            return;
        if (clipList == null || clipList.Length == 0)
            Debug.LogWarning("LeviathanSwarm: no animation clips. Assign the model's clips to Clips for the leviathans to be animated.", this);

        var rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();
        float Range(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        Bounds area = swimArea;
        if (autoSwimArea && OceanSwimArea.TryGet(out var shared))
            area = shared;
        swimArea = area;

        var pivots = new List<Transform>();
        // Every leviathan, the ones already in the scene included, gets the same base length.
        float length = leviathanLength > 0f ? leviathanLength : DefaultLength();
        foreach (var l in existing)
            pivots.Add(Wrap(l, l.name, length));

        for (int i = pivots.Count; i < targetCount; i++)
        {
            var model = Instantiate(template);
            model.name = template.name;
            pivots.Add(Wrap(model.transform, "Leviathan " + (i + 1), length));
        }

        float spacing = minSpacing > 0f ? minSpacing : OceanSwimArea.DefaultSpacing(area, pivots.Count);

        // Starting places spread over the whole area, far from each other.
        var starts = OceanSwimArea.SpreadPoints(pivots.Count, area, spacing, rng);
        for (int n = 0; n < pivots.Count; n++)
        {
            var pivot = pivots[n];
            Vector3 p = starts[n];

            pivot.localScale *= Range(sizeRange.x, sizeRange.y);
            float len = Length(pivot);   // measured while the pivot still faces +Z
            pivot.SetPositionAndRotation(p, Quaternion.Euler(0f, Range(0f, 360f), 0f));

            var swim = pivot.gameObject.AddComponent<LeviathanSwim>();
            swim.swimArea = area;
            swim.clips = clipList;
            swim.speed = Range(speedRange.x, speedRange.y) * len;
            swim.turnRate = Range(7f, 13f);
            swim.personalSpace = Mathf.Max(spacing * 0.6f, len * 2.5f);
            swim.animationSpeed = Range(0.9f, 1.1f);
            swim.seed = rng.Next(1, int.MaxValue);
        }
    }

    /// <summary>
    /// Puts the model under a new pivot object at the centre of its mesh, turned so its head faces
    /// the pivot's +Z. If length is above 0, the pivot is scaled so the leviathan is that long.
    /// </summary>
    Transform Wrap(Transform model, string name, float length)
    {
        var animator = model.GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false;

        var pivot = new GameObject(name).transform;
        pivot.SetParent(model.parent, false);
        Bounds b = WorldBounds(model);
        pivot.SetPositionAndRotation(b.center, Quaternion.identity);
        model.SetParent(pivot, true);
        model.RotateAround(pivot.position, Vector3.up, modelYawOffset - HeadYaw(model, pivot));

        b = WorldBounds(model);
        model.position -= b.center - pivot.position;
        if (length > 0f && b.size.z > 1e-5f)
            pivot.localScale = Vector3.one * (length / b.size.z);
        return pivot;
    }

    /// <summary>
    /// Direction the head points, as a yaw angle in pivot space (0 = +Z), from the head bone (Cabeza)
    /// and the tail bone farthest from it (Cola...). 180 if the bones are not found: the model's
    /// head is on its -Z side.
    /// </summary>
    static float HeadYaw(Transform model, Transform pivot)
    {
        Transform headBone = null;
        var tails = new List<Transform>();
        foreach (var t in model.GetComponentsInChildren<Transform>())
        {
            if (headBone == null && t.name.StartsWith("Cabeza", System.StringComparison.OrdinalIgnoreCase)) headBone = t;
            else if (t.name.StartsWith("Cola", System.StringComparison.OrdinalIgnoreCase)) tails.Add(t);
        }
        if (headBone == null || tails.Count == 0)
            return 180f;

        Vector3 head = pivot.InverseTransformPoint(headBone.position);
        Vector3 tail = head;
        foreach (var t in tails)
        {
            Vector3 p = pivot.InverseTransformPoint(t.position);
            if ((p - head).sqrMagnitude > (tail - head).sqrMagnitude) tail = p;
        }
        Vector3 dir = head - tail;
        dir.y = 0f;
        return dir.sqrMagnitude > 1e-8f ? Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg : 180f;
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

    static float Length(Transform pivot)
    {
        // Head to tail size: the model faces the pivot's +Z, and the pivot is not rotated yet.
        return WorldBounds(pivot).size.z;
    }

    /// <summary>Five times the size of a typical shark (or twenty turtle lengths), so the leviathans are giants.</summary>
    static float DefaultLength()
    {
        var sizes = new List<float>();
        foreach (var s in FindObjectsByType<SharkOrbit>())
            sizes.Add(MaxSize(s.transform) * 5f);
        if (sizes.Count == 0)
            foreach (var t in SeaTurtleManager.FindTurtles("seaturtle3dmodel"))
                sizes.Add(MaxSize(t) * 20f);
        sizes.RemoveAll(s => s <= 0f);
        if (sizes.Count == 0)
            return 1500f;
        sizes.Sort();
        return sizes[sizes.Count / 2];
    }

    static float MaxSize(Transform t)
    {
        Bounds b = WorldBounds(t);
        return Mathf.Max(b.size.x, b.size.y, b.size.z);
    }

    /// <summary>Leviathan roots in the scene: objects named namePrefix..., not nested in another one.</summary>
    public static List<Transform> FindLeviathans(string namePrefix)
    {
        var result = new List<Transform>();
        if (string.IsNullOrEmpty(namePrefix))
            return result;
        foreach (var t in FindObjectsByType<Transform>())
        {
            if (!Is(t, namePrefix) || t.GetComponent<LeviathanSwarm>() != null
                || t.GetComponentInParent<LeviathanSwim>() != null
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
        Gizmos.color = new Color(1f, 0.4f, 0.1f);
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
    }
}
