using UnityEngine;

/// <summary>
/// In Play mode, takes every shark that follows a SharkOrbit path, spreads them across the whole
/// swim area, far from each other, and makes each one swim freely and alone (SharkWander) at about
/// its original speed, keeping its model orientation. Some kinds of fish are first copied up to a
/// wanted number (Copy Groups: the pink fish and the blue and yellow fish of low_poly_island 1,
/// recognised by the name of one of their parts). The scene itself is not changed: SharkOrbit is
/// only turned off while playing, and the copies only exist while playing.
/// If the scene has sharks but no SharkSpread, one is created automatically.
/// </summary>
public class SharkSpread : MonoBehaviour
{
    [Tooltip("Use the shared underwater space (OceanSwimArea) as the swim area.")]
    public bool autoSwimArea = true;

    [Tooltip("World-space box the sharks swim in (used when Auto Swim Area is off, or when nothing is found).")]
    public Bounds swimArea = new Bounds(new Vector3(0f, 2200f, 0f), new Vector3(14000f, 4000f, 14000f));

    [Tooltip("Smallest distance between two sharks at the start. 0 = worked out from the area size and count.")]
    public float minSpacing = 0f;

    [System.Serializable]
    public class CopyGroup
    {
        [Tooltip("A swimmer belongs to this group when one of its parts has a name starting with this.")]
        public string partName;
        [Tooltip("Number wanted. Copies of the ones already in the scene are added up to this number.")]
        public int count;
    }

    [Tooltip("Kinds of fish to copy up to a wanted number before spreading them out.")]
    public CopyGroup[] copyGroups =
    {
        new CopyGroup { partName = "PK-material", count = 100 },    // pink fish
        new CopyGroup { partName = "YW2-material", count = 100 },   // blue and yellow fish
    };

    [Tooltip("Multiplier on each shark's original speed.")]
    public float speedMultiplier = 1f;

    [Tooltip("Seed for the random layout. 0 gives a different layout every time.")]
    public int randomSeed = 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateIfNeeded()
    {
        if (FindAnyObjectByType<SharkSpread>() != null)
            return;
        if (FindObjectsByType<SharkOrbit>().Length > 0)
            new GameObject("SharkSpread").AddComponent<SharkSpread>();
    }

    void Start()
    {
        if (copyGroups != null)
            foreach (var g in copyGroups)
                AddCopies(g.partName, g.count);
        var sharks = FindObjectsByType<SharkOrbit>();
        if (sharks.Length == 0)
            return;
        System.Array.Sort(sharks, (a, b) => string.CompareOrdinal(a.name, b.name));

        var rng = randomSeed != 0 ? new System.Random(randomSeed) : new System.Random();
        float Range(float a, float b) => a + (b - a) * (float)rng.NextDouble();

        Bounds area = swimArea;
        if (autoSwimArea && OceanSwimArea.TryGet(out var shared))
            area = shared;
        swimArea = area;

        float spacing = minSpacing > 0f ? minSpacing : OceanSwimArea.DefaultSpacing(area, sharks.Length);
        var starts = OceanSwimArea.SpreadPoints(sharks.Length, area, spacing, rng);

        for (int i = 0; i < sharks.Length; i++)
        {
            var orbit = sharks[i];
            if (!orbit.enabled) continue;

            // Original speed along its path: degrees per second times the mean radius.
            float radius = 0.5f * (Mathf.Abs(orbit.radiusX) + Mathf.Abs(orbit.radiusZ));
            float speed = Mathf.Abs(orbit.angularSpeed) * Mathf.Deg2Rad * radius;
            if (speed <= 0f) speed = 200f;

            var t = orbit.transform;
            t.SetPositionAndRotation(starts[i],
                Quaternion.Euler(0f, Range(0f, 360f), 0f) * Quaternion.Euler(orbit.modelRotationOffset));
            orbit.enabled = false;

            var wander = orbit.GetComponent<SharkWander>();
            if (wander == null) wander = orbit.gameObject.AddComponent<SharkWander>();
            wander.swimArea = area;
            wander.speed = speed * speedMultiplier * Range(0.85f, 1.15f);
            wander.turnRate = Range(10f, 20f);
            wander.personalSpace = spacing * 0.6f;
            wander.modelRotationOffset = orbit.modelRotationOffset;
            wander.seed = rng.Next(1, int.MaxValue);
        }
    }

    /// <summary>Copies the swimmers that have a part named partName... until there are count of them.</summary>
    static void AddCopies(string partName, int count)
    {
        if (string.IsNullOrEmpty(partName)) return;
        var group = new System.Collections.Generic.List<SharkOrbit>();
        foreach (var o in FindObjectsByType<SharkOrbit>())
        {
            if (!o.enabled) continue;
            foreach (var r in o.GetComponentsInChildren<Renderer>())
                if (r.name.StartsWith(partName, System.StringComparison.OrdinalIgnoreCase)) { group.Add(o); break; }
        }
        if (group.Count == 0) return;
        group.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        for (int i = group.Count; i < count; i++)
        {
            var source = group[i % group.Count];
            var copy = Instantiate(source.gameObject, source.transform.parent);
            copy.name = source.name + " (copy " + (i - group.Count + 1) + ")";
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(swimArea.center, swimArea.size);
    }
}
