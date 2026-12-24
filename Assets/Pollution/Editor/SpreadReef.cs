using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Spread the reef). For the Pollution_Demo scene.
/// 1. Finds the shallow sea floor between the beach (Gameplay bins) and the ship-wreck:
///    Terrain under the water surface, 0.4 m to 3 m deep.
/// 2. Puts each "OceanLife" group on a different spot there (at least 3.5 m apart), with a random
///    rotation and a random size (0.7 to 1.5). Every coral / seaweed sits on the sea floor.
/// 3. Connects all their renderers to ReefHealth, and hides the old primitive placeholders (Coral_1...)
///    that ReefHealth used before.
/// Everything can be undone with Cmd + Z. Run it again for another random layout.
/// </summary>
public static class SpreadReef
{
    const float MinDepth = 0.4f, MaxDepth = 3f;   // shallow sea (metres under the surface)
    const float MaxFromPath = 12f;                // max distance from the beach -> wreck line
    const float Spacing = 3.5f;                   // min distance between two groups
    const float MinScale = 0.7f, MaxScale = 1.5f;

    [MenuItem("Tools/Ocean Explorer/Spread the reef")]
    static void Run()
    {
        // ---------- Scene pieces ----------
        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null) { Debug.LogError("SpreadReef: no Terrain in the scene (the sea floor)."); return; }

        GameObject water = GameObject.Find("water");
        if (water == null || water.GetComponentInChildren<Renderer>() == null) { Debug.LogError("SpreadReef: no object named 'water' with a renderer."); return; }
        float waterY = WaterSurfaceY(water);   // the sea surface

        GameObject gameplay = GameObject.Find("Gameplay");
        GameObject wreck = GameObject.Find("ship-wreck");
        if (gameplay == null || wreck == null) { Debug.LogError("SpreadReef: Gameplay or ship-wreck not found."); return; }
        Vector3 beach = gameplay.transform.position;
        Bounds wreckBounds = BoundsOf(wreck);
        Vector3 wreckPos = wreckBounds.center;

        var groups = new List<Transform>();
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.parent == null && t.name.StartsWith("OceanLife")) groups.Add(t);
        if (groups.Count == 0) { Debug.LogError("SpreadReef: no OceanLife groups found."); return; }

        // ---------- 1. Shallow sea floor spots ----------
        List<Vector3> spots = FindSpots(terrain, waterY, beach, wreckPos, wreckBounds, MaxDepth, MaxFromPath, groups.Count);
        if (spots.Count < groups.Count)   // not enough room: accept a bit deeper and wider
            spots = FindSpots(terrain, waterY, beach, wreckPos, wreckBounds, MaxDepth * 2f, MaxFromPath * 2f, groups.Count);
        if (spots.Count == 0)
        {
            Debug.LogError($"SpreadReef: no shallow sea floor found (water surface y = {waterY:F2}). Check the Terrain and the water.");
            return;
        }
        if (spots.Count < groups.Count) Debug.LogWarning($"SpreadReef: only {spots.Count} spots for {groups.Count} groups, some will share a spot.");

        // ---------- 2. Place the groups ----------
        Undo.SetCurrentGroupName("Spread the reef");
        int undoGroup = Undo.GetCurrentGroup();
        var renderers = new List<Renderer>();

        for (int i = 0; i < groups.Count; i++)
        {
            Transform g = groups[i];
            Vector3 spot = spots[i % spots.Count];
            Undo.RegisterFullObjectHierarchyUndo(g.gameObject, "Spread the reef");

            g.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            float s = Random.Range(MinScale, MaxScale);
            g.localScale = new Vector3(s, s, s);

            // Move the group so the middle of its corals lands on the spot.
            Vector3 middle = Vector3.zero; int n = 0;
            foreach (Transform child in g) { middle += child.position; n++; }
            if (n > 0) middle /= n; else middle = g.position;
            g.position += new Vector3(spot.x - middle.x, 0f, spot.z - middle.z);

            // Each coral / seaweed: its own random turn, and its bottom on the sea floor.
            foreach (Transform child in g)
            {
                child.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * child.rotation;
                float floor = FloorY(terrain, child.position);
                Bounds b = BoundsOf(child.gameObject);
                float bottom = b.size == Vector3.zero ? child.position.y : b.min.y;
                child.position += Vector3.up * (floor - 0.05f - bottom);   // 5 cm into the sand
            }
            renderers.AddRange(g.GetComponentsInChildren<Renderer>(true));
        }

        // ---------- 3. Connect to ReefHealth ----------
        ReefHealth reef = Object.FindAnyObjectByType<ReefHealth>(FindObjectsInactive.Include);
        if (reef != null)
        {
            var so = new SerializedObject(reef);
            SerializedProperty list = so.FindProperty("corals");

            // Hide the old primitive placeholders it used before (not part of the OceanLife groups).
            for (int i = 0; i < list.arraySize; i++)
            {
                var old = list.GetArrayElementAtIndex(i).objectReferenceValue as Renderer;
                if (old != null && !renderers.Contains(old) && old.gameObject.activeSelf)
                {
                    Undo.RecordObject(old.gameObject, "Hide old coral placeholder");
                    old.gameObject.SetActive(false);
                }
            }

            list.arraySize = renderers.Count;
            for (int i = 0; i < renderers.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            SerializedProperty own = so.FindProperty("useMaterialColors");
            if (own != null) own.boolValue = true;
            so.ApplyModifiedProperties();
        }
        else Debug.LogWarning("SpreadReef: no ReefHealth in the scene, the corals were placed but not connected.");

        Undo.CollapseUndoOperations(undoGroup);
        Selection.objects = groups.ConvertAll(t => (Object)t.gameObject).ToArray();
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();

        Debug.Log($"SpreadReef: {groups.Count} groups spread on the sea floor (water surface y = {waterY:F2}), " +
                  $"{renderers.Count} corals/seaweed connected to ReefHealth. Undo with Cmd + Z.");
    }

    /// <summary>Random spots on the shallow sea floor near the beach -> wreck line, at least Spacing apart.</summary>
    internal static List<Vector3> FindSpots(Terrain terrain, float waterY, Vector3 beach, Vector3 wreck, Bounds wreckBounds,
                                   float maxDepth, float maxFromPath, int wanted)
    {
        var candidates = new List<(Vector3 p, float score)>();
        Vector3 min = Vector3.Min(beach, wreck) - new Vector3(maxFromPath, 0, maxFromPath);
        Vector3 max = Vector3.Max(beach, wreck) + new Vector3(maxFromPath, 0, maxFromPath);
        Bounds keepOut = wreckBounds; keepOut.Expand(new Vector3(3f, 1000f, 3f));   // not inside the wreck

        for (float x = min.x; x <= max.x; x += 1f)
        for (float z = min.z; z <= max.z; z += 1f)
        {
            Vector3 p = new Vector3(x, 0f, z);
            p.y = FloorY(terrain, p);
            float depth = waterY - p.y;
            if (depth < MinDepth || depth > maxDepth) continue;             // dry sand or too deep
            if (keepOut.Contains(p)) continue;
            float fromPath = DistanceToSegmentXZ(p, beach, wreck);
            if (fromPath > maxFromPath) continue;
            candidates.Add((p, fromPath + Random.Range(0f, 4f)));           // a bit of randomness = natural
        }
        candidates.Sort((a, b) => a.score.CompareTo(b.score));

        var spots = new List<Vector3>();
        foreach (var c in candidates)
        {
            bool free = true;
            foreach (Vector3 s in spots)
                if (Vector2.Distance(new Vector2(s.x, s.z), new Vector2(c.p.x, c.p.z)) < Spacing) { free = false; break; }
            if (!free) continue;
            spots.Add(c.p);
            if (spots.Count == wanted) break;
        }
        return spots;
    }

    /// <summary>
    /// Height of the sea surface: the MEDIAN height of the water mesh's points.
    /// Not the top of its box: this water plane has raised edges (1.75 m higher), so the top would be wrong.
    /// </summary>
    internal static float WaterSurfaceY(GameObject water)
    {
        var heights = new List<float>();
        foreach (MeshFilter mf in water.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            foreach (Vector3 v in mf.sharedMesh.vertices) heights.Add(mf.transform.TransformPoint(v).y);
        }
        if (heights.Count == 0) return BoundsOf(water).center.y;
        heights.Sort();
        return heights[heights.Count / 2];
    }

    internal static float FloorY(Terrain terrain, Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

    static float DistanceToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector2 P = new Vector2(p.x, p.z), A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z);
        Vector2 ab = B - A;
        float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(P - A, ab) / ab.sqrMagnitude);
        return Vector2.Distance(P, A + ab * t);
    }

    internal static Bounds BoundsOf(GameObject go)
    {
        Bounds b = default; bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any ? b : new Bounds(go.transform.position, Vector3.zero);
    }
}
