using UnityEngine;

// A mettre sur Old_Boat_Mesh. Ya3mel "ghta" ma yetchafch fou9 westh el flouka,
// bech el ma ma yodhhorch ldakhel.
[RequireComponent(typeof(BoatPilot))]
public class BoatWaterMask : MonoBehaviour
{
    [Header("Kobr el mask (nesba mel kobr el flouka)")]
    [Range(0.3f, 1f)] public float length = 0.85f;
    [Range(0.3f, 1f)] public float width = 0.8f;
    [Range(0f, 1f)] public float height = 0.5f;      // 3olou el 7afa
    [Range(-0.3f, 0.3f)] public float forward = 0f;  // l9oddem / lel talli
    [Range(1.5f, 6f)] public float roundness = 2.5f; // sghir = mdabbeb, kbir = morabba3
    public bool show;                                // warri el mask (rose) bech ta3tih el blasa

    const int Segments = 24;
    Mesh mesh;
    Material material;
    Bounds hull;   // fi repère el flouka: z = l9oddem

    void Start()
    {
        var shader = Resources.Load<Shader>("WaterMask");
        if (!shader) { Debug.LogError("BoatWaterMask: 7ott WaterMask.shader fi Assets/Resources"); enabled = false; return; }

        float bow = GetComponent<BoatPilot>().bowAngle;
        Quaternion frame = Quaternion.Euler(0f, transform.eulerAngles.y + bow, 0f);
        bool first = true;
        foreach (var part in GetComponentsInChildren<MeshRenderer>())
        {
            Bounds b = part.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = Quaternion.Inverse(frame) * (part.transform.TransformPoint(corner) - transform.position);
                if (first) { hull = new Bounds(p, Vector3.zero); first = false; }
                else hull.Encapsulate(p);
            }
        }
        if (first) { Debug.LogError("BoatWaterMask: ma fama 7atta MeshRenderer"); enabled = false; return; }

        var lid = new GameObject("Water Mask");
        lid.transform.SetPositionAndRotation(transform.position, frame);
        lid.transform.SetParent(transform, true);
        mesh = new Mesh();
        material = new Material(shader);
        lid.AddComponent<MeshFilter>().sharedMesh = mesh;
        lid.AddComponent<MeshRenderer>().sharedMaterial = material;

        // el ma lazem yetrsem BA3D el mask
        foreach (var wave in FindObjectsByType<WaveMorphLoop>(FindObjectsInactive.Exclude))
            foreach (var surface in wave.GetComponentsInChildren<Renderer>())
                foreach (var water in surface.materials)
                    if (water.renderQueue < 2020) water.renderQueue = 2020;
    }

    // bech tbaddel el 9iyam fel Inspector w tchouf toul
    void Update()
    {
        var points = new Vector3[Segments * 2 + 2];
        var triangles = new int[Segments * 6];
        for (int i = 0; i <= Segments; i++)
        {
            float t = i / (float)Segments * 2f - 1f;   // -1 (lel talli) .. 1 (l9oddem)
            float half = hull.extents.x * width * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(t), roundness)), 0.5f);
            float z = hull.center.z + forward * hull.size.z + t * hull.extents.z * length;
            float y = hull.min.y + height * hull.size.y;
            points[i * 2] = new Vector3(hull.center.x - half, y, z);
            points[i * 2 + 1] = new Vector3(hull.center.x + half, y, z);
        }
        for (int i = 0; i < Segments; i++)
        {
            int v = i * 2, k = i * 6;
            triangles[k] = v; triangles[k + 1] = v + 2; triangles[k + 2] = v + 1;
            triangles[k + 3] = v + 1; triangles[k + 4] = v + 2; triangles[k + 5] = v + 3;
        }
        mesh.vertices = points;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        material.SetFloat("_Mask", show ? 15f : 0f);
    }
}
