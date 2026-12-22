using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The underwater space all the animals share, measured once per scene before anything moves.
/// Horizontally it is most of the big sphere that surrounds the player (the underwater backdrop);
/// vertically it runs from just below the lowest shark or jellyfish path to well above the highest.
/// If there is no such sphere, it is a box around the shark and jellyfish paths.
/// Also places the animals' starting points, spread over the whole space.
/// </summary>
public static class OceanSwimArea
{
    /// <summary>Share of the backdrop sphere's width the animals use.</summary>
    const float HorizontalShare = 0.7f;
    /// <summary>Room left above the highest path and below the lowest one, in units.</summary>
    const float HeadRoom = 1500f, FloorRoom = 250f;

    static bool cached;
    static Bounds area;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        cached = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => cached = false;

    /// <summary>The shared swim area. False if the scene has nothing to measure it from.</summary>
    public static bool TryGet(out Bounds result)
    {
        if (!cached)
            cached = Measure(out area);
        result = area;
        return cached;
    }

    static bool Measure(out Bounds result)
    {
        // Where the existing animals swim: sets the depth range, and the fallback box.
        bool any = false;
        Bounds paths = default;
        void Add(Vector3 p)
        {
            if (!any) { paths = new Bounds(p, Vector3.zero); any = true; }
            else paths.Encapsulate(p);
        }
        foreach (var shark in Object.FindObjectsByType<SharkOrbit>())
            for (int i = 0; i < 36; i++)
                Add(shark.PointAt(i * 10f));
        foreach (var jelly in Object.FindObjectsByType<JellyfishDrift>())
        {
            float cycle = 2f * jelly.distance / Mathf.Max(jelly.speed, 0.01f);
            for (int i = 0; i <= 20; i++)
                Add(jelly.PositionAt(cycle * i / 20f));
        }
        if (!any)
            foreach (var t in SeaTurtleManager.FindTurtles("seaturtle3dmodel"))
                Add(t.position);

        var cam = Camera.main;
        if (!any)
        {
            if (cam == null) { result = default; return false; }
            Add(cam.transform.position);
        }

        // The backdrop: a big renderer that surrounds the player, centred on it (the underwater
        // sphere). Large meshes that merely reach over the player, like an island's ground, are
        // off-centre and skipped.
        Vector3 viewer = cam != null ? cam.transform.position : paths.center;
        Bounds backdrop = default;
        float bestSize = 0f, bestOffset = float.MaxValue;
        foreach (var r in Object.FindObjectsByType<Renderer>())
        {
            Bounds b = r.bounds;
            if (!b.Contains(viewer)) continue;
            float size = Mathf.Min(b.size.x, b.size.z);
            if (size <= Mathf.Max(paths.size.x, paths.size.z)) continue;
            Vector2 off = new Vector2(b.center.x - viewer.x, b.center.z - viewer.z);
            float offset = off.magnitude / size;            // 0 = centred on the player
            if (offset > 0.25f) continue;
            if (offset < bestOffset) { bestOffset = offset; bestSize = size; backdrop = b; }
        }

        float bottom = paths.min.y - FloorRoom;
        float top = paths.max.y + HeadRoom;
        if (bestSize > Mathf.Max(paths.size.x, paths.size.z))
        {
            float half = HorizontalShare * 0.5f * bestSize;
            top = Mathf.Min(top, backdrop.max.y - FloorRoom);
            result = new Bounds(new Vector3(backdrop.center.x, (bottom + top) * 0.5f, backdrop.center.z),
                                new Vector3(2f * half, Mathf.Max(top - bottom, 100f), 2f * half));
        }
        else
        {
            result = new Bounds(new Vector3(paths.center.x, (bottom + top) * 0.5f, paths.center.z),
                                new Vector3(paths.size.x, Mathf.Max(top - bottom, 100f), paths.size.z));
        }
        return true;
    }

    /// <summary>
    /// Starting points for count animals inside area, at least about spacing apart, spread over the
    /// whole area. A share of them (nearShare) start within nearRadius of the player, so some are in
    /// sight from the beginning.
    /// </summary>
    public static List<Vector3> SpreadPoints(int count, Bounds area, float spacing, System.Random rng,
                                             float nearShare = 0.2f, float nearRadius = 3000f)
    {
        float Range(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        var points = new List<Vector3>();
        Vector3 ext = area.extents * 0.9f;
        var cam = Camera.main;
        int near = cam != null ? Mathf.RoundToInt(count * nearShare) : 0;

        for (int i = 0; i < count; i++)
        {
            bool nearPlayer = i < near;
            float need = nearPlayer ? Mathf.Min(spacing, nearRadius * 0.5f) : spacing;
            Vector3 p = area.center;
            for (int attempt = 0; attempt < 2000; attempt++)
            {
                if (nearPlayer)
                {
                    // In front of the player, at a comfortable viewing distance.
                    Vector3 fwd = cam.transform.forward; fwd.y = 0f;
                    if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
                    float yaw = Range(-70f, 70f);
                    Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * fwd.normalized;
                    p = cam.transform.position + dir * Range(nearRadius * 0.3f, nearRadius)
                        + Vector3.up * Range(-nearRadius * 0.25f, nearRadius * 0.25f);
                    p = Vector3.Max(area.min, Vector3.Min(area.max, p));
                }
                else
                {
                    p = area.center + new Vector3(Range(-ext.x, ext.x), Range(-ext.y, ext.y), Range(-ext.z, ext.z));
                }

                bool ok = true;
                foreach (var q in points)
                    if ((p - q).sqrMagnitude < need * need) { ok = false; break; }
                if (ok) break;
                if (attempt % 50 == 49) need *= 0.9f;   // crowded: relax a little
            }
            points.Add(p);
        }

        // Shuffle so the animals that start near the player are not always the same ones.
        for (int i = points.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (points[i], points[j]) = (points[j], points[i]);
        }
        return points;
    }

    /// <summary>Default spacing for count animals spread over area.</summary>
    public static float DefaultSpacing(Bounds area, int count) =>
        0.8f * Mathf.Pow(Mathf.Max(area.size.x * area.size.y * area.size.z, 1f) / Mathf.Max(count, 1), 1f / 3f);
}
