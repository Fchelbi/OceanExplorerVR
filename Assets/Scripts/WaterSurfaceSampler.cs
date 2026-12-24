using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lit la hauteur réelle de la surface d'eau animée (blend shapes pilotés par WaveMorphLoop)
/// en un point précis, sans recalculer tout le maillage : on ne garde que quelques sommets proches.
/// </summary>
public class WaterSurfaceSampler
{
    class Patch
    {
        public SkinnedMeshRenderer renderer;
        public float[] restY;          // hauteur monde au repos, par sommet retenu
        public float[,] deltaY;        // [forme, sommet] décalage vertical monde à poids max
        public float[] frameWeight;    // poids max de chaque forme
        public float[] idw;            // poids d'interpolation (inverse distance)
    }

    readonly List<Patch> patches = new List<Patch>();

    /// <summary>Prépare l'échantillonnage au point (x, z) donné, avec les k sommets les plus proches de chaque surface.</summary>
    public WaterSurfaceSampler(IEnumerable<SkinnedMeshRenderer> surfaces, Vector3 point, int k = 4)
    {
        foreach (var smr in surfaces)
        {
            if (smr == null || smr.sharedMesh == null) continue;
            var mesh = smr.sharedMesh;
            var toWorld = smr.transform.localToWorldMatrix;
            var verts = mesh.vertices;

            // k sommets les plus proches en XZ
            var best = new List<(float d, int i)>();
            for (int i = 0; i < verts.Length; i++)
            {
                var w = toWorld.MultiplyPoint3x4(verts[i]);
                float dx = w.x - point.x, dz = w.z - point.z;
                float d = dx * dx + dz * dz;
                if (best.Count < k) { best.Add((d, i)); best.Sort((a, b) => a.d.CompareTo(b.d)); }
                else if (d < best[k - 1].d) { best[k - 1] = (d, i); best.Sort((a, b) => a.d.CompareTo(b.d)); }
            }
            if (best.Count == 0) continue;
            // Trop loin de cette surface (elle ne couvre pas le point) : ignorée
            if (best[0].d > 200f * 200f) continue;

            var p = new Patch
            {
                renderer = smr,
                restY = new float[best.Count],
                idw = new float[best.Count],
                frameWeight = new float[mesh.blendShapeCount],
                deltaY = new float[mesh.blendShapeCount, best.Count],
            };
            float sum = 0f;
            for (int j = 0; j < best.Count; j++)
            {
                p.restY[j] = toWorld.MultiplyPoint3x4(verts[best[j].i]).y;
                p.idw[j] = 1f / Mathf.Max(0.01f, Mathf.Sqrt(best[j].d));
                sum += p.idw[j];
            }
            for (int j = 0; j < best.Count; j++) p.idw[j] /= sum;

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
