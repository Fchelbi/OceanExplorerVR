using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns a fish model so its body lies along its pivot's Z axis with the head toward +Z, whatever
/// rotation the model had in the scene. The body is the longer horizontal axis of the mesh; the head
/// is the end that is wider from side to side (the tail end narrows to the tail fin).
/// </summary>
public static class FishAxis
{
    /// <summary>Rotates model around a vertical axis through its centre, in pivot space.</summary>
    public static void AlignHeadToZ(Transform model, Transform pivot)
    {
        var pts = Sample(model, pivot);
        if (pts.Count < 8) return;
        Bounds b = BoundsOf(pts);

        // Body along Z.
        if (b.size.x > b.size.z)
        {
            model.RotateAround(pivot.TransformPoint(b.center), pivot.up, 90f);
            pts = Sample(model, pivot);
            b = BoundsOf(pts);
        }

        // Head toward +Z: compare the side-to-side width of the last 15% at each end.
        float zMin = b.min.z, zMax = b.max.z, end = 0.15f * b.size.z;
        float wFront = Width(pts, p => p.z > zMax - end);
        float wBack = Width(pts, p => p.z < zMin + end);
        if (wBack > wFront)
            model.RotateAround(pivot.TransformPoint(b.center), pivot.up, 180f);
    }

    static float Width(List<Vector3> pts, System.Func<Vector3, bool> inSlice)
    {
        float mn = float.MaxValue, mx = float.MinValue;
        foreach (var p in pts)
            if (inSlice(p)) { mn = Mathf.Min(mn, p.x); mx = Mathf.Max(mx, p.x); }
        return mx > mn ? mx - mn : 0f;
    }

    static Bounds BoundsOf(List<Vector3> pts)
    {
        var b = new Bounds(pts[0], Vector3.zero);
        foreach (var p in pts) b.Encapsulate(p);
        return b;
    }

    static List<Vector3> Sample(Transform model, Transform space)
    {
        var pts = new List<Vector3>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            var m = space.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var v = mesh.vertices;
            int step = Mathf.Max(1, v.Length / 4000);
            for (int i = 0; i < v.Length; i += step)
                pts.Add(m.MultiplyPoint3x4(v[i]));
        }
        return pts;
    }
}
