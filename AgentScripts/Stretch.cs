using UnityEngine;
var sb = new System.Text.StringBuilder();
foreach (var name in new[]{"alligator","alligator (1)"})
{
    var root = GameObject.Find(name).transform;
    foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
    {
        var orig = smr.transform.parent.GetComponent<MeshFilter>().sharedMesh;
        var baked = new Mesh(); smr.BakeMesh(baked, true);
        var a = orig.vertices; var b = baked.vertices; var tr = orig.triangles;
        var bw = orig.boneWeights; // original has none; use skinned mesh? not readable
        int bad = 0; var worst = new System.Collections.Generic.List<int>();
        for (int t = 0; t < tr.Length; t += 3)
        {
            for (int e = 0; e < 3; e++)
            {
                int i = tr[t+e], j = tr[t+(e+1)%3];
                float la = (a[i]-a[j]).magnitude, lb = (b[i]-b[j]).magnitude;
                if (lb > la * 4f + 1e-6f && lb > 0.01f * orig.bounds.size.magnitude) { bad++; if (worst.Count < 6) { worst.Add(i); worst.Add(j); } }
            }
        }
        sb.AppendLine(name + "/" + smr.name + " verts=" + a.Length + " stretchedEdges=" + bad);
        foreach (var i in worst) sb.AppendLine("   v" + i + " rest=" + a[i].ToString("F4") + " posed=" + b[i].ToString("F4"));
        Object.DestroyImmediate(baked);
    }
}
return sb.ToString();
