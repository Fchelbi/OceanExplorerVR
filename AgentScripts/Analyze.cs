using UnityEngine;
var sb = new System.Text.StringBuilder();
foreach (var name in new[]{"alligator","alligator (1)"})
{
    var root = GameObject.Find(name).transform;
    var pts = new System.Collections.Generic.List<Vector3>();
    foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
    {
        var m = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
        foreach (var v in mf.sharedMesh.vertices) pts.Add(m.MultiplyPoint3x4(v));
        var c = mf.transform; string path = c.name; while (c.parent != null && c != root) { c = c.parent; path = c.name + "/" + path; }
        sb.AppendLine(name + " part " + path + " localRot=" + mf.transform.localEulerAngles);
    }
    var b = new Bounds(pts[0], Vector3.zero); foreach (var p in pts) b.Encapsulate(p);
    sb.AppendLine(name + " rootLocal bounds c=" + b.center.ToString("F4") + " size=" + b.size.ToString("F4") + " rootUp(local)=" + root.InverseTransformDirection(Vector3.up).ToString("F2"));
    // slices along each axis
    for (int ax = 0; ax < 3; ax++)
    {
        sb.Append(" axis" + ax + ": ");
        int N = 12;
        for (int s = 0; s < N; s++)
        {
            float lo = b.min[ax] + b.size[ax] * s / N, hi = b.min[ax] + b.size[ax] * (s + 1) / N;
            int cnt = 0; Vector3 sum = Vector3.zero; Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
            foreach (var p in pts) if (p[ax] >= lo && p[ax] <= hi) { cnt++; sum += p; mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
            if (cnt == 0) { sb.Append("[0] "); continue; }
            var avg = sum / cnt;
            sb.Append("[" + cnt + " avg=" + avg.ToString("F3") + " ext=" + (mx - mn).ToString("F3") + "] ");
        }
        sb.AppendLine();
    }
}
return sb.ToString();
