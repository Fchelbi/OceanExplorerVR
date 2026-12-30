using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Puts the beach trash ALREADY LYING on the sand, like real beach litter (it does not fall from the sky):
///   1. pick a random point of the beach area around the spawner;
///   2. RAYCAST down to find the sand (Terrain): refuse water, slopes and other objects;
///   3. refuse points near the bins, palms, lifeguard tower, deck chairs, umbrellas, towels, the wreck and the player;
///   4. keep the trash spread out (min distance between two pieces);
///   5. lay it on its side, with a random turn, tilted like the sand, and a bit buried in it.
/// The trash Rigidbody is put to sleep so the physics does not push it out of the sand before the player grabs it.
/// </summary>
public class TrashSpawner : MonoBehaviour
{
    [SerializeField] private GameObject[] trashPrefabs;
    [SerializeField] private int trashCount = 15;

    [Header("Beach area (around this spawner, metres)")]
    [SerializeField] private Vector2 areaMin = new Vector2(-12f, -9f);
    [SerializeField] private Vector2 areaMax = new Vector2(12f, 12f);
    [Tooltip("Sea surface height: no trash under it.")]
    [SerializeField] private float waterLevel = -1f;
    [SerializeField] private float minSpacing = 1.5f;

    [Header("Lying on the sand")]
    [Tooltip("Part of the trash height that is in the sand (0.25 = a quarter).")]
    [Range(0f, 0.5f)] [SerializeField] private float buryFraction = 0.25f;

    [Header("Keep away from")]
    [SerializeField] private string[] keepOutNames = { "Bin", "Palm", "Lifeguard", "DeckChair", "Umbrella", "Towel", "ship-wreck", "XR Origin" };
    [SerializeField] private float keepOutMargin = 0.6f;

    // The trash this spawner put on the beach (an entry becomes null when the trash is sorted = destroyed).
    private readonly List<GameObject> spawned = new List<GameObject>();

    /// <summary>The beach trash (an entry is null once sorted). Read by ObjectiveMarker.</summary>
    public IReadOnlyList<GameObject> Spawned => spawned;

    /// <summary>The trash prefabs (read by the F2 test key to make boat trash if none is left).</summary>
    public IReadOnlyList<GameObject> Prefabs => trashPrefabs;

    /// <summary>How many pieces of beach trash were spawned.</summary>
    public int SpawnedCount => spawned.Count;

    /// <summary>How many pieces of beach trash are not sorted yet. 0 = the beach is clean.</summary>
    public int Remaining
    {
        get
        {
            int count = 0;
            foreach (GameObject trash in spawned) if (trash != null) count++;
            return count;
        }
    }

    void Start()
    {
        List<Bounds> keepOut = FindKeepOutZones();
        var used = new List<Vector3>();
        float spacing = minSpacing;

        for (int attempt = 0; used.Count < trashCount && attempt < trashCount * 60; attempt++)
        {
            if (attempt == trashCount * 30) spacing *= 0.6f;   // beach too small: accept a bit closer

            // 1. Random point of the area, 2. raycast down to the sand.
            Vector3 top = transform.position + new Vector3(Random.Range(areaMin.x, areaMax.x), 30f, Random.Range(areaMin.y, areaMax.y));
            if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (!IsSand(hit)) continue;

            // 3. Not near props, 4. spread out.
            if (InKeepOut(hit.point, keepOut)) continue;
            bool tooClose = false;
            foreach (Vector3 p in used)
                if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(hit.point.x, hit.point.z)) < spacing) { tooClose = true; break; }
            if (tooClose) continue;

            used.Add(hit.point);
            spawned.Add(LayOnSand(trashPrefabs[Random.Range(0, trashPrefabs.Length)], hit));
        }

        if (used.Count < trashCount)
            Debug.LogWarning($"TrashSpawner: only {used.Count} / {trashCount} free places on the sand. Make the area bigger.");
    }

    /// <summary>Sand = a ground that does not move (Terrain or sand mesh, no Rigidbody), above the water,
    /// almost flat, and not one of the props to avoid (towel, deck chair...).</summary>
    bool IsSand(RaycastHit hit)
    {
        if (hit.point.y < waterLevel + 0.1f || hit.normal.y < 0.85f) return false;
        if (hit.collider is TerrainCollider) return true;
        if (hit.rigidbody != null) return false;                 // other trash, moving things
        for (Transform t = hit.collider.transform; t != null; t = t.parent)
            if (NameMatches(t.name)) return false;               // on a towel, a chair...
        return true;
    }

    /// <summary>5. On its side (or flat for a LieFlat trash), random turn, tilted like the sand, a bit buried.</summary>
    GameObject LayOnSand(GameObject prefab, RaycastHit hit)
    {
        Quaternion onSide = prefab.GetComponent<LieFlat>() != null
            ? Quaternion.Euler(Random.Range(-8f, 8f), 0f, Random.Range(-8f, 8f))           // bag, crushed can: already flat
            : Quaternion.Euler(Random.Range(80f, 100f), 0f, Random.Range(-15f, 15f));    // bottles/cans are made standing
        Quaternion turn = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up);
        Quaternion slope = Quaternion.FromToRotation(Vector3.up, hit.normal);
        GameObject trash = Instantiate(prefab, hit.point, slope * turn * onSide);

        // Move it so its lowest point is a bit under the sand.
        Bounds b = WorldBounds(trash);
        float lift = hit.point.y - b.min.y - b.size.y * buryFraction;
        trash.transform.position += Vector3.up * lift;

        if (trash.TryGetComponent(out Rigidbody rb))
        {
            rb.position = trash.transform.position;
            rb.Sleep();                             // stays in the sand until the player touches it
        }
        return trash;
    }

    List<Bounds> FindKeepOutZones()
    {
        var zones = new List<Bounds>();
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            for (Transform t = r.transform; t != null; t = t.parent)
            {
                if (!NameMatches(t.name)) continue;
                Bounds b = r.bounds;
                b.Expand(new Vector3(keepOutMargin * 2f, 0f, keepOutMargin * 2f));
                zones.Add(b);
                break;
            }
        if (Camera.main != null) zones.Add(new Bounds(Camera.main.transform.position, new Vector3(3f, 100f, 3f)));   // player start
        return zones;
    }

    bool NameMatches(string name)
    {
        foreach (string k in keepOutNames)
            if (name.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    static bool InKeepOut(Vector3 p, List<Bounds> zones)
    {
        foreach (Bounds b in zones)
            if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) return true;   // seen from above
        return false;
    }

    static Bounds WorldBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}
