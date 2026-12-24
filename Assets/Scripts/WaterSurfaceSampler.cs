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
            var mesh = smr.sharedMesh;
            var toWorld = smr.transform.localToWorldMatrix;
            var verts = mesh.vertices;
            var world = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) world[i] = toWorld.MultiplyPoint3x4(verts[i]);
            var tris = mesh.triangles;

            // Triangle sous le point (le plus haut si plusieurs)
            var best = new List<(float d, int i)>();
            float bestY = float.NegativeInfinity;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = world[tris[t]], b = world[tris[t + 1]], c = world[tris[t + 2]];
                float det = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(det) < 1e-6f) continue;
                float l1 = ((b.z - c.z) * (point.x - c.x) + (c.x - b.x) * (point.z - c.z)) / det;
                float l2 = ((c.z - a.z) * (point.x - c.x) + (a.x - c.x) * (point.z - c.z)) / det;
                float l3 = 1f - l1 - l2;
                if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (y <= bestY) continue;
                bestY = y;
                best.Clear();
                best.Add((l1, tris[t])); best.Add((l2, tris[t + 1])); best.Add((l3, tris[t + 2]));
            }
            if (best.Count == 0) continue;

            var p = new Patch
            {
                renderer = smr,
                restY = new float[best.Count],
                idw = new float[best.Count],
                frameWeight = new float[mesh.blendShapeCount],
                deltaY = new float[mesh.blendShapeCount, best.Count],
            };
            for (int j = 0; j < best.Count; j++)
            {
                p.restY[j] = world[best[j].i].y;
                p.idw[j] = best[j].d; // poids barycentrique
            }

            var dv = new Vector3[verts.Length];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                int last = mesh.GetBlendShapeFrameCount(s) - 1;
                p.frameWeight[s] = Mathf.Max(0.0001f, mesh.GetBlendShapeFrameWeight(s, last));
                mesh.GetBlendShapeFrameVertices(s, last, dv, null, null);
                for (int j = 0; j < best.Count; j++)
                    p.deltaY[s, j] = toWorld.MultiplyVector(dv[best[j].i]).y;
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
