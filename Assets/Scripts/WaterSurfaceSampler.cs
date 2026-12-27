using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lit la hauteur réelle de la surface d'eau animée (blend shapes pilotés par WaveMorphLoop)
/// en un point précis, sans recalculer tout le maillage : on ne garde que les 3 sommets du triangle sous le point.
/// </summary>
public class WaterSurfaceSampler
{
    class Patch
    {
        public SkinnedMeshRenderer renderer;
        public float[] restY;          // hauteur monde au repos, par sommet retenu
        public float[,] deltaY;        // [forme, sommet] décalage vertical monde à poids max
        public float[] frameWeight;    // poids max de chaque forme
        public float[] idw;            // poids d'interpolation (barycentriques du triangle)
    }

    // Données d'un maillage, lues une seule fois (mesh.vertices / triangles allouent de la mémoire).
    class MeshData
    {
        public const int Cells = 64;
        public Matrix4x4 toWorld;
        public Vector3[] world;
        public int[] tris;
        public Vector3[][] deltas;      // [forme][sommet], repère local
        public float[] frameWeight;
        public List<int>[] grid;        // triangles rangés par case (x, z)
        public float minX, minZ, sizeX, sizeZ;

        public int Cell(float v, float min, float size) => Mathf.Clamp((int)((v - min) / size), 0, Cells - 1);
    }

    static readonly Dictionary<SkinnedMeshRenderer, MeshData> cache = new Dictionary<SkinnedMeshRenderer, MeshData>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ClearCache() => cache.Clear();

    public static void Preload(IEnumerable<SkinnedMeshRenderer> surfaces)
    {
        foreach (var smr in surfaces)
            if (smr != null && smr.sharedMesh != null) Data(smr);
    }

    static MeshData Data(SkinnedMeshRenderer smr)
    {
        var toWorld = smr.transform.localToWorldMatrix;
        if (cache.TryGetValue(smr, out var d) && d.toWorld == toWorld) return d;

        var mesh = smr.sharedMesh;
        var verts = mesh.vertices;
        d = new MeshData { toWorld = toWorld, tris = mesh.triangles, world = new Vector3[verts.Length] };
        float maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity;
        d.minX = d.minZ = float.PositiveInfinity;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 w = d.world[i] = toWorld.MultiplyPoint3x4(verts[i]);
            d.minX = Mathf.Min(d.minX, w.x); maxX = Mathf.Max(maxX, w.x);
            d.minZ = Mathf.Min(d.minZ, w.z); maxZ = Mathf.Max(maxZ, w.z);
        }
        d.sizeX = Mathf.Max(1e-4f, (maxX - d.minX) / MeshData.Cells);
        d.sizeZ = Mathf.Max(1e-4f, (maxZ - d.minZ) / MeshData.Cells);

        d.grid = new List<int>[MeshData.Cells * MeshData.Cells];
        for (int t = 0; t + 2 < d.tris.Length; t += 3)
        {
            Vector3 a = d.world[d.tris[t]], b = d.world[d.tris[t + 1]], c = d.world[d.tris[t + 2]];
            int x0 = d.Cell(Mathf.Min(a.x, b.x, c.x), d.minX, d.sizeX), x1 = d.Cell(Mathf.Max(a.x, b.x, c.x), d.minX, d.sizeX);
            int z0 = d.Cell(Mathf.Min(a.z, b.z, c.z), d.minZ, d.sizeZ), z1 = d.Cell(Mathf.Max(a.z, b.z, c.z), d.minZ, d.sizeZ);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    (d.grid[x * MeshData.Cells + z] ??= new List<int>()).Add(t);
        }

        d.deltas = new Vector3[mesh.blendShapeCount][];
        d.frameWeight = new float[mesh.blendShapeCount];
        for (int s = 0; s < mesh.blendShapeCount; s++)
        {
            int last = mesh.GetBlendShapeFrameCount(s) - 1;
            d.frameWeight[s] = Mathf.Max(0.0001f, mesh.GetBlendShapeFrameWeight(s, last));
            d.deltas[s] = new Vector3[verts.Length];
            mesh.GetBlendShapeFrameVertices(s, last, d.deltas[s], null, null);
        }
        cache[smr] = d;
        return d;
    }

    readonly List<Patch> patches = new List<Patch>();

    /// <summary>
    /// Prépare l'échantillonnage au point (x, z) donné : sur chaque surface, on trouve le triangle
    /// situé sous le point (vu de dessus) et ses 3 sommets, interpolés exactement (coordonnées barycentriques).
    /// Une surface qui ne passe pas sous le point est ignorée. (k n'est plus utilisé, gardé pour compatibilité.)
    /// </summary>
    public WaterSurfaceSampler(IEnumerable<SkinnedMeshRenderer> surfaces, Vector3 point, int k = 4)
    {
        foreach (var smr in surfaces)
        {
            if (smr == null || smr.sharedMesh == null) continue;
            var d = Data(smr);
            var cell = d.grid[d.Cell(point.x, d.minX, d.sizeX) * MeshData.Cells + d.Cell(point.z, d.minZ, d.sizeZ)];
            if (cell == null) continue;

            // Triangle sous le point (le plus haut si plusieurs)
            int found = -1;
            Vector3 weights = default;
            float bestY = float.NegativeInfinity;
            foreach (int t in cell)
            {
                Vector3 a = d.world[d.tris[t]], b = d.world[d.tris[t + 1]], c = d.world[d.tris[t + 2]];
                float det = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(det) < 1e-6f) continue;
                float l1 = ((b.z - c.z) * (point.x - c.x) + (c.x - b.x) * (point.z - c.z)) / det;
                float l2 = ((c.z - a.z) * (point.x - c.x) + (a.x - c.x) * (point.z - c.z)) / det;
                float l3 = 1f - l1 - l2;
                if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (y <= bestY) continue;
                bestY = y;
                found = t;
                weights = new Vector3(l1, l2, l3);
            }
            if (found < 0) continue;

            var p = new Patch
            {
                renderer = smr,
                restY = new float[3],
                idw = new[] { weights.x, weights.y, weights.z },
                frameWeight = d.frameWeight,
                deltaY = new float[d.deltas.Length, 3],
            };
            for (int j = 0; j < 3; j++)
            {
                int v = d.tris[found + j];
                p.restY[j] = d.world[v].y;
                for (int s = 0; s < d.deltas.Length; s++)
                    p.deltaY[s, j] = d.toWorld.MultiplyVector(d.deltas[s][v]).y;
            }
            patches.Add(p);
        }
    }

    public bool IsValid => patches.Count > 0;

    /// <summary>Hauteur actuelle de l'eau au point préparé (la surface la plus haute).</summary>
    public float SampleHeight()
    {
        float top = float.NegativeInfinity;
        foreach (var p in patches)
        {
            int shapes = p.frameWeight.Length;
            float h = 0f;
            for (int j = 0; j < p.restY.Length; j++)
            {
                float y = p.restY[j];
                for (int s = 0; s < shapes; s++)
                {
                    float w = p.renderer.GetBlendShapeWeight(s);
                    if (w != 0f) y += p.deltaY[s, j] * (w / p.frameWeight[s]);
                }
                h += y * p.idw[j];
            }
            if (h > top) top = h;
        }
        return top;
    }
}