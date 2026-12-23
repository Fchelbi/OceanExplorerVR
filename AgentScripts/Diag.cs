using UnityEngine;
var sb = new System.Text.StringBuilder();
foreach (var name in new[]{"alligator (1)", "alligator"})
{
    var root = GameObject.Find(name).transform;
    int nb = 22;
    foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
    {
        var m = smr.sharedMesh;
        var baked = new Mesh(); smr.BakeMesh(baked, true);
        var a = m.vertices; var b = baked.vertices; var tr = m.triangles; var bw = m.boneWeights;
        var hist = new System.Collections.Generic.Dictionary<string,int>();
        int shown = 0;
        for (int t = 0; t < tr.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                int i = tr[t+e], j = tr[t+(e+1)%3];
                float la = (a[i]-a[j]).magnitude, lb = (b[i]-b[j]).magnitude;
                if (!(lb > la * 4f + 1e-6f && lb > 0.01f * m.bounds.size.magnitude)) continue;
                string Desc(BoneWeight w) => (w.boneIndex0 >= nb ? "L" + (w.boneIndex0-nb) : "S" + w.boneIndex0) + ":" + w.weight0.ToString("F2") + "," + (w.boneIndex1 >= nb ? "L" + (w.boneIndex1-nb) : "S" + w.boneIndex1) + ":" + w.weight1.ToString("F2") + "," + (w.boneIndex2 >= nb ? "L" + (w.boneIndex2-nb) : "S" + w.boneIndex2) + ":" + w.weight2.ToString("F2");
                string k = (bw[i].boneIndex0 >= nb ? "L" : "S") + "-" + (bw[j].boneIndex0 >= nb ? "L" : "S") + " dBone=" + Mathf.Abs(bw[i].boneIndex0 - bw[j].boneIndex0);
                hist[k] = hist.TryGetValue(k, out var c) ? c + 1 : 1;
                if (shown++ < 8) sb.AppendLine("   " + Desc(bw[i]) + " | " + Desc(bw[j]) + "  la=" + la.ToString("F4") + " lb=" + lb.ToString("F4"));
            }
        sb.AppendLine(name + "/" + smr.name);
        foreach (var kv in hist) sb.AppendLine("  " + kv.Key + " x" + kv.Value);
        Object.DestroyImmediate(baked);
    }
}
return sb.ToString();
