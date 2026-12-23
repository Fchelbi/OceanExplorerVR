using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor tool, in three steps (Tools > Shark Cage Cleanup), to keep only what is inside the shark cage zone:
///  1. Report: saves a backup copy of the open scene, measures the zone (centre and radius of shark_cage's
///     bounds, children included) and lists, grouped by parent, the objects under the root "itaf" that are
///     entirely outside it. Changes nothing in the scene. The report is also written to Logs/SharkCageCleanupReport.txt.
///  2. Disable: turns off (SetActive false) the objects of the last report. Undo works.
///  3. Delete: deletes those objects if they are still off. Undo works.
/// Always kept: shark_cage and its children, PlaneShape_1, Skybox_148, every light and camera (and the
/// objects that hold them), and every object whose bounds touch the zone. Objects whose name starts with
/// BakeSimSource or DolphinPod are never listed for removal: they are reported apart, as "unclear".
/// Nothing is created, duplicated or moved; materials, scripts and settings are not touched.
/// </summary>
public static class SharkCageZoneCleanup
{
    const string RootName = "itaf";
    const string CageName = "shark_cage";
    static readonly string[] KeepNames = { "PlaneShape_1", "Skybox_148" };
    static readonly string[] UnclearPrefixes = { "BakeSimSource", "DolphinPod" };
    /// <summary>Listed in the report but kept on your decision: never disabled or deleted (full hierarchy paths).</summary>
    static readonly string[] ExcludedPaths =
    {
        "low_poly_island 1/Collada visual scene group/Camera",               // empty node, kept: no other camera confirmed
        "low_poly_island 1/Collada visual scene group/Plane_001/BN-material", // part of Plane_001, which is in the zone
        "low_poly_island 1/Collada visual scene group/Plane_001/G2-material", // part of Plane_001, which is in the zone
    };
    const string ReportPath = "Logs/SharkCageCleanupReport.txt";
    const string ListKey = "SharkCageZoneCleanup.List";

    [MenuItem("Tools/Shark Cage Cleanup/1. Report (backup + list, changes nothing)")]
    static void Report()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Shark Cage Cleanup: leave Play mode first."); return; }
        var scene = SceneManager.GetActiveScene();

        // 1. Backup copy of the scene as it is now, unsaved changes included. The open scene is not changed.
        string backup = BackupPath(scene);
        if (backup != null)
        {
            if (!EditorSceneManager.SaveScene(scene, backup, true))
            {
                Debug.LogError("Shark Cage Cleanup: could not save the backup " + backup + "; stopping.");
                return;
            }
            AssetDatabase.Refresh();
        }

        // 2. The zone.
        var cage = Find(scene, CageName);
        if (cage == null) { Debug.LogError("Shark Cage Cleanup: no object named " + CageName + " in the scene."); return; }
        if (!TryBounds(cage, out Bounds cb)) { Debug.LogError("Shark Cage Cleanup: " + CageName + " has no renderer or collider."); return; }
        Vector3 center = cb.center;
        float radius = Mathf.Max(cb.extents.x, cb.extents.z);   // the circle around the cage, seen from above

        var roots = new List<Transform>();
        var root = Find(scene, RootName);
        if (root != null) roots.Add(root);
        else roots.AddRange(scene.GetRootGameObjects().Select(g => g.transform));

        // 3. Objects entirely outside, without anything to keep inside them.
        var outside = new List<Transform>();
        var kept = new List<string>();
        var unclear = new List<string>();
        foreach (var r in roots)
            foreach (Transform child in r)
                Visit(child, cage, center, radius, outside, kept, unclear);

        var sb = new StringBuilder();
        sb.AppendLine("SHARK CAGE CLEANUP REPORT (nothing changed in the scene)");
        sb.AppendLine("Scene: " + scene.path + (scene.isDirty ? " (has unsaved changes)" : ""));
        sb.AppendLine("Backup: " + (backup ?? "none (the scene has never been saved)"));
        sb.AppendLine("Root: " + (root != null ? Path(root) : "no object named '" + RootName + "': all root objects checked"));
        sb.AppendLine("Zone: centre " + V(center) + ", radius " + radius.ToString("0.##")
            + " (shark_cage bounds size " + V(cb.size) + ", height " + cb.min.y.ToString("0.##") + " to " + cb.max.y.ToString("0.##") + ")");
        sb.AppendLine();
        sb.AppendLine("OUTSIDE THE ZONE (" + outside.Count + "), grouped by parent:");
        foreach (var g in outside.GroupBy(t => t.parent != null ? Path(t.parent) : "(scene root)").OrderBy(g => g.Key))
        {
            sb.AppendLine("  [" + g.Key + "]");
            foreach (var t in g)
                sb.AppendLine("    - " + t.name + Describe(t, center));
        }
        sb.AppendLine();
        sb.AppendLine("KEPT ON PURPOSE although outside (" + kept.Count + "):");
        foreach (var k in kept) sb.AppendLine("    - " + k);
        sb.AppendLine();
        sb.AppendLine("UNCLEAR, not listed for removal, to decide (" + unclear.Count + "):");
        foreach (var u in unclear) sb.AppendLine("    - " + u);

        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText(ReportPath, text);
        SessionState.SetString(ListKey, string.Join("\n",
            outside.Select(t => GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject).ToString())));
        Debug.Log(text);
    }

    [MenuItem("Tools/Shark Cage Cleanup/2. Disable the listed objects")]
    static void Disable()
    {
        var list = Listed();
        if (list == null) return;
        int n = 0;
        foreach (var go in list.Where(g => g.activeSelf))
        {
            Undo.RecordObject(go, "Disable outside shark cage zone");
            go.SetActive(false);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("Shark Cage Cleanup: " + n + " objects disabled (Ctrl+Z to undo). The scene is not saved.");
    }

    [MenuItem("Tools/Shark Cage Cleanup/3. Delete the disabled listed objects")]
    static void Delete()
    {
        var list = Listed();
        if (list == null) return;
        var off = list.Where(g => !g.activeSelf).ToList();
        if (!EditorUtility.DisplayDialog("Shark Cage Cleanup",
                "Delete " + off.Count + " disabled objects from the scene? (Ctrl+Z undoes it until you save.)", "Delete", "Cancel"))
            return;
        foreach (var go in off)
            Undo.DestroyObjectImmediate(go);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        int remaining = SceneManager.GetActiveScene().GetRootGameObjects().Sum(g => g.GetComponentsInChildren<Transform>(true).Length);
        Debug.Log("Shark Cage Cleanup: " + off.Count + " objects deleted, " + (list.Count - off.Count)
            + " skipped because they were active again. " + remaining + " objects remain in the scene. The scene is not saved.");
        SessionState.EraseString(ListKey);
    }

    const string DomeName = "Skybox_148";
    const string WaterName = "PlaneShape_1";
    const string DomeReportPath = "Logs/SharkCageDomeReport.txt";

    /// <summary>
    /// Report only, changes nothing: every renderer under shark_cage (except the water, lights, cameras,
    /// BakeSimSource_* and DolphinPod) that lies entirely outside the dome sphere, measured from the dome
    /// mesh (Skybox_148) itself; how far the water goes outside the dome; and what the BakeSimSource_* and
    /// DolphinPod objects are.
    /// </summary>
    [MenuItem("Tools/Shark Cage Cleanup/4. Dome report (shark_cage contents, changes nothing)")]
    static void DomeReport()
    {
        var scene = SceneManager.GetActiveScene();
        var cage = Find(scene, CageName);
        if (cage == null) { Debug.LogError("Shark Cage Cleanup: no object named " + CageName + "."); return; }
        var dome = Find(scene, DomeName);
        var domeR = dome != null ? dome.GetComponentsInChildren<Renderer>(true).FirstOrDefault() : null;
        if (domeR == null) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ") found."); return; }

        // Sphere from the dome mesh: centre of its world bounds, radius = mean of its half sizes.
        Bounds db = domeR.bounds;
        Vector3 c = db.center;
        float r = (db.extents.x + db.extents.y + db.extents.z) / 3f;

        var sb = new StringBuilder();
        sb.AppendLine("SHARK CAGE DOME REPORT (nothing changed in the scene)");
        sb.AppendLine("Dome: " + Path(domeR.transform) + ", centre " + V(c) + ", radius " + r.ToString("0.##")
            + " (bounds size " + V(db.size) + ")");
        sb.AppendLine();

        var outside = new List<string>();
        var inside = new List<string>();
        var bake = new List<Transform>();
        var dolphins = new List<Transform>();
        foreach (var t in cage.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.StartsWith("BakeSimSource") && (t.parent == null || !t.parent.name.StartsWith("BakeSimSource"))) bake.Add(t);
            if (t.name.StartsWith("DolphinPod") || t.GetComponent<DolphinPod>() != null) dolphins.Add(t);
        }
        foreach (var dp in Object.FindObjectsByType<DolphinPod>(FindObjectsInactive.Include))
            if (!dolphins.Contains(dp.transform)) dolphins.Add(dp.transform);

        foreach (var rend in cage.GetComponentsInChildren<Renderer>(true))
        {
            var t = rend.transform;
            if (rend == domeR || Under(t, WaterName) || Under(t, "BakeSimSource") || Under(t, "DolphinPod")
                || t.GetComponentInParent<Light>(true) != null || t.GetComponentInParent<Camera>(true) != null)
                continue;
            Bounds b = rend.bounds;
            float gap = Mathf.Sqrt(b.SqrDistance(c)) - r;          // > 0: the whole box is outside the sphere
            float dist = Vector3.Distance(b.center, c);
            string line = Path(t) + "  | distance " + dist.ToString("0") + " | bounds size " + V(b.size)
                + (rend.gameObject.activeInHierarchy ? "" : " | inactive");
            if (gap > 0f) outside.Add(line + " | " + gap.ToString("0") + " outside the dome surface");
            else inside.Add(line);
        }
        sb.AppendLine("ENTIRELY OUTSIDE THE DOME (" + outside.Count + "):");
        foreach (var l in outside) sb.AppendLine("  - " + l);
        sb.AppendLine();
        sb.AppendLine("INSIDE OR CROSSING THE DOME (" + inside.Count + "):");
        foreach (var l in inside) sb.AppendLine("  - " + l);
        sb.AppendLine();

        var water = Find(scene, WaterName);
        sb.AppendLine("WATER (" + WaterName + "):");
        var wr = water != null ? water.GetComponentInChildren<Renderer>(true) : null;
        if (wr == null) sb.AppendLine("  not found, or no renderer.");
        else
        {
            Bounds wb = wr.bounds;
            float dy = wb.center.y - c.y;
            float circle = Mathf.Sqrt(Mathf.Max(r * r - dy * dy, 0f));   // the dome's circle at the water height
            float far = 0f;
            foreach (var corner in new[] {
                new Vector3(wb.min.x, 0, wb.min.z), new Vector3(wb.min.x, 0, wb.max.z),
                new Vector3(wb.max.x, 0, wb.min.z), new Vector3(wb.max.x, 0, wb.max.z) })
                far = Mathf.Max(far, new Vector2(corner.x - c.x, corner.z - c.z).magnitude);
            float side = Mathf.Max(
                Mathf.Max(Mathf.Abs(wb.min.x - c.x), Mathf.Abs(wb.max.x - c.x)),
                Mathf.Max(Mathf.Abs(wb.min.z - c.z), Mathf.Abs(wb.max.z - c.z)));
            sb.AppendLine("  path " + Path(wr.transform) + ", bounds centre " + V(wb.center) + ", size " + V(wb.size));
            sb.AppendLine("  height above the dome centre: " + dy.ToString("0") + "; dome circle at that height: radius " + circle.ToString("0"));
            sb.AppendLine("  farthest corner from the dome axis: " + far.ToString("0") + " -> " + Mathf.Max(far - circle, 0f).ToString("0") + " outside");
            sb.AppendLine("  farthest edge middle from the dome axis: " + side.ToString("0") + " -> " + Mathf.Max(side - circle, 0f).ToString("0") + " outside");
            var mf = wr.GetComponent<MeshFilter>();
            sb.AppendLine("  mesh: " + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + ", " + mf.sharedMesh.vertexCount + " vertices, readable " + mf.sharedMesh.isReadable : "none")
                + "; material: " + (wr.sharedMaterial != null ? wr.sharedMaterial.name + " (" + wr.sharedMaterial.shader.name + ")" : "none"));
        }
        sb.AppendLine();

        sb.AppendLine("BAKESIMSOURCE_* (" + bake.Count + "), not touched:");
        foreach (var t in bake)
        {
            var rend = t.GetComponentInChildren<Renderer>(true);
            string what = rend == null ? "no renderer" :
                rend.GetType().Name + ", mesh " + MeshName(rend) + ", material " + (rend.sharedMaterial != null ? rend.sharedMaterial.name : "none")
                + ", distance " + Vector3.Distance(rend.bounds.center, c).ToString("0");
            sb.AppendLine("  - " + Path(t) + " | " + what);
        }
        sb.AppendLine();
        sb.AppendLine("DOLPHINPOD (" + dolphins.Count + "), not touched:");
        if (dolphins.Count == 0) sb.AppendLine("  none in the scene in Edit mode (it is created automatically in Play mode).");
        foreach (var t in dolphins)
            sb.AppendLine("  - " + Path(t) + " | components: " + string.Join(", ", t.GetComponents<Component>().Select(x => x.GetType().Name)));

        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText(DomeReportPath, text);
        Debug.Log(text);
    }

    const string ClippedMeshPath = "Assets/AssetsItaf/PlaneShape_1_clipped.asset";
    const string OriginalMeshKey = "SharkCageZoneCleanup.OriginalWaterMesh";
    const float WaterMargin = 0.02f;   // 2 percent outside the dome is still kept

    /// <summary>The egg-shaped dome as an ellipsoid: centre and semi-axes of the dome mesh's world bounds.</summary>
    static bool TryDome(Scene scene, out Renderer domeR, out Vector3 c, out Vector3 e)
    {
        var dome = Find(scene, DomeName);
        domeR = dome != null ? dome.GetComponentsInChildren<Renderer>(true).FirstOrDefault() : null;
        c = e = Vector3.zero;
        if (domeR == null) return false;
        c = domeR.bounds.center;
        e = domeR.bounds.extents;
        return e.x > 0f && e.y > 0f && e.z > 0f;
    }

    /// <summary>Size of a point in "dome units": below 1 inside the dome, above 1 outside.</summary>
    static float DomeScale(Vector3 p, Vector3 c, Vector3 e)
    {
        Vector3 d = p - c;
        return Mathf.Sqrt(d.x * d.x / (e.x * e.x) + d.y * d.y / (e.y * e.y) + d.z * d.z / (e.z * e.z));
    }

    /// <summary>True if the whole box lies outside the dome (its nearest point is outside).</summary>
    static bool BoxOutsideDome(Bounds b, Vector3 c, Vector3 e)
    {
        Vector3 nearest = new Vector3(Mathf.Clamp(c.x, b.min.x, b.max.x), Mathf.Clamp(c.y, b.min.y, b.max.y), Mathf.Clamp(c.z, b.min.z, b.max.z));
        return DomeScale(nearest, c, e) > 1f;
    }

    static bool IsTransparent(Renderer r) => r.sharedMaterials.Any(m => m != null &&
        (m.renderQueue >= 3000 || m.shader.name.ToLower().Contains("transparent")
         || (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f)
         || (m.HasProperty("_BaseColor") && m.GetColor("_BaseColor").a < 0.99f)));

    /// <summary>Objects that look like a base block under the dome: wide, around the dome's bottom, centred under it.</summary>
    static List<Renderer> PedestalCandidates(Renderer domeR, Vector3 c, Vector3 e)
    {
        float bottom = c.y - e.y, h = 2f * e.y;
        var list = new List<Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == domeR || r is ParticleSystemRenderer) continue;
            Bounds b = r.bounds;
            bool centred = new Vector2(b.center.x - c.x, b.center.z - c.z).magnitude < Mathf.Max(e.x, e.z) * 0.5f;
            bool atBottom = b.max.y > bottom - 0.2f * h && b.max.y < bottom + 0.3f * h && b.min.y < bottom + 0.1f * h;
            bool wide = Mathf.Max(b.size.x, b.size.z) > Mathf.Max(e.x, e.z) * 0.6f;
            if (centred && atBottom && wide) list.Add(r);
        }
        return list.OrderByDescending(r => IsTransparent(r)).ThenByDescending(r => r.bounds.size.x * r.bounds.size.z).Take(6).ToList();
    }

    [MenuItem("Tools/Shark Cage Cleanup/5. Dome cleanup (backup, clip water, disable outside)")]
    static void DomeCleanup()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Shark Cage Cleanup: leave Play mode first."); return; }
        var scene = SceneManager.GetActiveScene();
        var cage = Find(scene, CageName);
        if (cage == null) { Debug.LogError("Shark Cage Cleanup: no object named " + CageName + "."); return; }
        if (!TryDome(scene, out var domeR, out var c, out var e)) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ")."); return; }
        var water = Find(scene, WaterName);
        var smr = water != null ? water.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
        var pedestals = PedestalCandidates(domeR, c, e);

        var sb = new StringBuilder();
        sb.AppendLine("SHARK CAGE DOME CLEANUP");
        sb.AppendLine("Dome: " + Path(domeR.transform) + ", centre " + V(c) + ", semi-axes " + V(e)
            + " (egg: radius " + Mathf.Max(e.x, e.z).ToString("0") + " across, " + e.y.ToString("0") + " up/down; sphere-equivalent radius " + ((e.x + e.y + e.z) / 3f).ToString("0") + ")");
        sb.AppendLine("Pedestal candidates (NOT touched, kept until you decide):");
        if (pedestals.Count == 0) sb.AppendLine("  none found under the dome.");
        foreach (var r in pedestals)
            sb.AppendLine("  - " + Path(r.transform) + " | " + r.GetType().Name + " | size " + V(r.bounds.size) + " | top " + r.bounds.max.y.ToString("0")
                + " (dome bottom " + (c.y - e.y).ToString("0") + ") | material " + string.Join(", ", r.sharedMaterials.Where(m => m != null).Select(m => m.name + " [" + m.shader.name + "]"))
                + (IsTransparent(r) ? " | TRANSLUCENT" : ""));

        // Show the numbers and ask before changing anything.
        string intro = sb.ToString();
        if (!EditorUtility.DisplayDialog("Shark Cage Cleanup", intro + "\nContinue: back up the scene, clip the water and disable the renderers outside the dome?", "Continue", "Cancel"))
        {
            File.WriteAllText(DomeReportPath, intro + "\nCancelled: nothing changed.\n");
            Debug.Log(intro + "\nCancelled: nothing changed.");
            return;
        }

        // Backup before any change.
        string backup = BackupPath(scene);
        if (backup != null && !EditorSceneManager.SaveScene(scene, backup, true))
        {
            Debug.LogError("Shark Cage Cleanup: could not save the backup; stopping.");
            return;
        }
        sb.AppendLine("Backup: " + (backup ?? "none (scene never saved)"));
        sb.AppendLine();

        // Water: a clipped copy of the mesh, same vertices, bone weights and blend shapes, fewer triangles.
        sb.AppendLine("WATER (" + WaterName + "):");
        if (smr == null || smr.sharedMesh == null) sb.AppendLine("  not found, or no SkinnedMeshRenderer with a mesh: not changed.");
        else sb.AppendLine("  " + ClipWater(smr, c, e));
        foreach (var other in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                     .Where(r => r.name.StartsWith("PlaneShape") || r.transform.parent != null && r.transform.parent.name.StartsWith("PlaneShape")))
            if (smr == null || other != smr)
                sb.AppendLine("  other water piece, not changed: " + Path(other.transform)
                    + (BoxOutsideDome(other.bounds, c, e) ? " (entirely outside the dome)" : " (inside or crossing the dome)"));
        sb.AppendLine();

        // Renderers under shark_cage entirely outside the dome: disabled (not deleted).
        var disabled = new List<string>();
        var keptOutside = new List<string>();
        foreach (var r in cage.GetComponentsInChildren<Renderer>(false))
        {
            var t = r.transform;
            if (r == domeR || Under(t, WaterName) || Under(t, "BakeSimSource") || Under(t, "DolphinPod")
                || t.GetComponentInParent<Light>(true) != null || t.GetComponentInParent<Camera>(true) != null)
                continue;
            if (!BoxOutsideDome(r.bounds, c, e)) continue;
            string line = Path(t) + " | distance " + Vector3.Distance(r.bounds.center, c).ToString("0") + " | size " + V(r.bounds.size);
            if (pedestals.Contains(r)) { keptOutside.Add(line + " (pedestal candidate)"); continue; }
            Undo.RecordObject(r.gameObject, "Disable outside dome");
            r.gameObject.SetActive(false);
            disabled.Add(line);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine("DISABLED under shark_cage, entirely outside the dome (" + disabled.Count + "):");
        foreach (var l in disabled) sb.AppendLine("  - " + l);
        if (keptOutside.Count > 0)
        {
            sb.AppendLine("Outside but kept (" + keptOutside.Count + "):");
            foreach (var l in keptOutside) sb.AppendLine("  - " + l);
        }
        sb.AppendLine();
        sb.AppendLine("Not touched: the dome, everything inside it, lights, cameras, BakeSimSource_*, DolphinPod, the 54 island objects already disabled.");
        sb.AppendLine("The scene is not saved. Ctrl+Z undoes the disabling and the water mesh swap; menu 6 puts the original water mesh back.");

        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText(DomeReportPath, text);
        Debug.Log(text);
    }

    /// <summary>
    /// Copies the water mesh to a new asset, keeps its vertices, bone weights and blend shapes as they are,
    /// and drops only the triangles whose three corners are all outside the dome (with a 2 percent margin).
    /// The original mesh asset is not changed; the renderer is switched to the copy.
    /// </summary>
    static string ClipWater(SkinnedMeshRenderer smr, Vector3 c, Vector3 e)
    {
        Mesh original = smr.sharedMesh;
        if (original.name.EndsWith("_clipped"))
            return "already uses a clipped mesh (" + original.name + "): not clipped again. Use menu 6 first to start over.";
        if (!original.isReadable)
            return "the mesh " + original.name + " cannot be read (Read/Write off in its import settings): not changed.";

        // Where each vertex is in the world right now (pose, blend shapes and scale included).
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        var local = baked.vertices;
        var toWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        var outside = new bool[local.Length];
        for (int i = 0; i < local.Length; i++)
            outside[i] = DomeScale(toWorld.MultiplyPoint3x4(local[i]), c, e) > 1f + WaterMargin;
        Object.DestroyImmediate(baked);

        Mesh copy = Object.Instantiate(original);   // vertices, bone weights, bind poses and blend shapes copied as they are
        copy.name = original.name + "_clipped";
        int before = 0, removed = 0;
        for (int sub = 0; sub < original.subMeshCount; sub++)
        {
            if (original.GetTopology(sub) != MeshTopology.Triangles) continue;
            var tris = original.GetTriangles(sub);
            var kept = new List<int>(tris.Length);
            for (int k = 0; k < tris.Length; k += 3)
            {
                before++;
                if (outside[tris[k]] && outside[tris[k + 1]] && outside[tris[k + 2]]) { removed++; continue; }
                kept.Add(tris[k]); kept.Add(tris[k + 1]); kept.Add(tris[k + 2]);
            }
            copy.SetTriangles(kept, sub, false);
        }
        copy.bounds = original.bounds;   // same bounds as before, so the animation is never culled too early

        string path = AssetDatabase.GenerateUniqueAssetPath(ClippedMeshPath);
        AssetDatabase.CreateAsset(copy, path);
        AssetDatabase.SaveAssets();

        EditorPrefs.SetString(OriginalMeshKey, GlobalObjectId.GetGlobalObjectIdSlow(original).ToString());
        Undo.RecordObject(smr, "Clip water to dome");
        smr.sharedMesh = copy;
        PrefabUtility.RecordPrefabInstancePropertyModifications(smr);

        return "copy " + path + " assigned (original mesh " + original.name + " in " + AssetDatabase.GetAssetPath(original) + " unchanged). "
            + removed + " of " + before + " triangles removed; " + original.vertexCount + " vertices, "
            + original.blendShapeCount + " blend shapes and the bone weights kept.";
    }

    [MenuItem("Tools/Shark Cage Cleanup/6. Put the original water meshes back")]
    static void RestoreWater()
    {
        int n = 0;
        foreach (var smr in WaterPieces())
        {
            Mesh original = OriginalMesh(smr);
            if (original == null || smr.sharedMesh == original) continue;
            Undo.RecordObject(smr, "Restore water mesh");
            smr.sharedMesh = original;
            PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
            n++;
            Debug.Log("Shark Cage Cleanup: " + smr.name + " uses its original mesh " + original.name + " again.");
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("Shark Cage Cleanup: " + n + " water meshes put back. The clipped assets are kept.");
    }

    static readonly string[] WaterPieceNames = { "PlaneShape_0", "PlaneShape_1", "PlaneShape_2", "PlaneShape_3" };
    const float EllipsoidLimit = 1.02f;   // inside when the sum of the three squared ratios is at most this

    static IEnumerable<SkinnedMeshRenderer> WaterPieces()
    {
        var scene = SceneManager.GetActiveScene();
        foreach (var name in WaterPieceNames)
        {
            var t = Find(scene, name);
            if (t != null && t.TryGetComponent<SkinnedMeshRenderer>(out var smr)) yield return smr;
        }
    }

    /// <summary>The mesh the water piece has in the model file itself (never a clipped copy).</summary>
    static Mesh OriginalMesh(SkinnedMeshRenderer smr)
    {
        var source = PrefabUtility.GetCorrespondingObjectFromSource(smr);
        if (source != null && source.sharedMesh != null) return source.sharedMesh;
        if (smr.sharedMesh != null && !smr.sharedMesh.name.EndsWith("_clipped")) return smr.sharedMesh;
        return null;
    }

    static float EllipsoidSum(Vector3 p, Vector3 c, Vector3 e)
    {
        Vector3 d = p - c;
        return d.x * d.x / (e.x * e.x) + d.y * d.y / (e.y * e.y) + d.z * d.z / (e.z * e.z);
    }

    /// <summary>True if the whole box is outside the ellipsoid (sum above the limit at its nearest point).</summary>
    static bool BoxOutsideEllipsoid(Bounds b, Vector3 c, Vector3 e, float limit)
    {
        Vector3 nearest = new Vector3(Mathf.Clamp(c.x, b.min.x, b.max.x), Mathf.Clamp(c.y, b.min.y, b.max.y), Mathf.Clamp(c.z, b.min.z, b.max.z));
        return EllipsoidSum(nearest, c, e) > limit;
    }

    /// <summary>
    /// Clips one water piece from its ORIGINAL mesh: a new mesh asset with the same vertices, bone weights
    /// and blend shapes, without the triangles whose three corners are outside the ellipsoid. The original
    /// mesh asset is not changed; an earlier clipped asset is kept too, only no longer used.
    /// </summary>
    static string ClipFromOriginal(SkinnedMeshRenderer smr, Vector3 c, Vector3 e)
    {
        Mesh original = OriginalMesh(smr);
        if (original == null) return smr.name + ": original mesh not found, not changed.";
        if (!original.isReadable) return smr.name + ": the mesh " + original.name + " cannot be read (Read/Write off), not changed.";

        // World position of every vertex in the current pose, computed with the original mesh.
        Mesh current = smr.sharedMesh;
        smr.sharedMesh = original;
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        smr.sharedMesh = current;
        var local = baked.vertices;
        Object.DestroyImmediate(baked);
        var toWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        var outside = new bool[local.Length];
        int outsideVerts = 0;
        for (int i = 0; i < local.Length; i++)
            if (outside[i] = EllipsoidSum(toWorld.MultiplyPoint3x4(local[i]), c, e) > EllipsoidLimit) outsideVerts++;

        Mesh copy = Object.Instantiate(original);
        copy.name = smr.name + "_clipped";
        int before = 0, removed = 0;
        for (int sub = 0; sub < original.subMeshCount; sub++)
        {
            if (original.GetTopology(sub) != MeshTopology.Triangles) continue;
            var tris = original.GetTriangles(sub);
            var kept = new List<int>(tris.Length);
            for (int k = 0; k < tris.Length; k += 3)
            {
                before++;
                if (outside[tris[k]] && outside[tris[k + 1]] && outside[tris[k + 2]]) { removed++; continue; }
                kept.Add(tris[k]); kept.Add(tris[k + 1]); kept.Add(tris[k + 2]);
            }
            copy.SetTriangles(kept, sub, false);
        }
        copy.bounds = original.bounds;

        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/AssetsItaf/" + smr.name + "_clipped.asset");
        AssetDatabase.CreateAsset(copy, path);

        Undo.RecordObject(smr, "Clip water to dome ellipsoid");
        smr.sharedMesh = copy;
        PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
        string was = current != null && current != original ? " (replaces " + current.name + ", whose asset is kept)" : "";
        return smr.name + ": " + removed + " of " + before + " triangles removed (" + outsideVerts + " of " + local.Length
            + " vertices outside); new asset " + path + was + "; original " + original.name + " unchanged.";
    }

    [MenuItem("Tools/Shark Cage Cleanup/7. Ellipsoid round (backup, clip 4 water meshes, list pedestal and outside)")]
    static void EllipsoidRound()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Shark Cage Cleanup: leave Play mode first."); return; }
        var scene = SceneManager.GetActiveScene();
        if (!TryDome(scene, out var domeR, out var c, out var e)) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ")."); return; }

        var sb = new StringBuilder();
        sb.AppendLine("SHARK CAGE ELLIPSOID ROUND");
        sb.AppendLine("Zone: inside when ((x-" + c.x.ToString("0.##") + ")/" + e.x.ToString("0.##") + ")^2 + ((y-" + c.y.ToString("0.##") + ")/" + e.y.ToString("0.##")
            + ")^2 + ((z-" + c.z.ToString("0.##") + ")/" + e.z.ToString("0.##") + ")^2 <= " + EllipsoidLimit);
        sb.AppendLine("Dome bottom y = " + (c.y - e.y).ToString("0.##") + ", top y = " + (c.y + e.y).ToString("0.##"));

        string backup = BackupPath(scene);
        if (backup != null && !EditorSceneManager.SaveScene(scene, backup, true))
        {
            Debug.LogError("Shark Cage Cleanup: could not save the backup; stopping.");
            return;
        }
        sb.AppendLine("Backup: " + (backup ?? "none (scene never saved)"));
        sb.AppendLine();

        // 1-2. Water: the four pieces, each clipped from its original mesh with the ellipsoid.
        sb.AppendLine("WATER:");
        var pieces = WaterPieces().ToList();
        foreach (var name in WaterPieceNames.Where(n => pieces.All(p => p.name != n)))
            sb.AppendLine("  " + name + ": not found (or no SkinnedMeshRenderer), not changed.");
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (var smr in pieces)
                sb.AppendLine("  " + ClipFromOriginal(smr, c, e));
        }
        finally { AssetDatabase.StopAssetEditing(); }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine();

        // Keep list for the checks below.
        bool Kept(Renderer r)
        {
            var t = r.transform;
            return r == domeR || pieces.Any(p => p == r) || Under(t, "BakeSimSource") || Under(t, "DolphinPod")
                || ExcludedPaths.Contains(Path(t))
                || t.GetComponentInParent<Light>(true) != null || t.GetComponentInParent<Camera>(true) != null
                || t.root.GetComponentInChildren<Camera>(true) != null;   // the player rig (XR Origin, simulator)
        }
        var all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => !(r is ParticleSystemRenderer)).ToList();

        // 3. Pedestal: translucent blocks below the dome bottom, nearest to the dome axis first.
        float bottom = c.y - e.y;
        var below = all.Where(r => r.bounds.center.y < bottom && r != domeR)
            .OrderByDescending(r => IsTransparent(r))
            .ThenBy(r => new Vector2(r.bounds.center.x - c.x, r.bounds.center.z - c.z).magnitude).ToList();
        sb.AppendLine("PEDESTAL search: renderers whose bounds centre is below the dome bottom (" + below.Count + "), translucent first, NOT touched:");
        foreach (var r in below.Take(15))
            sb.AppendLine("  - " + Path(r.transform) + " | size " + V(r.bounds.size) + " | centre " + V(r.bounds.center)
                + " | " + Vector2.Distance(new Vector2(r.bounds.center.x, r.bounds.center.z), new Vector2(c.x, c.z)).ToString("0") + " from the dome axis"
                + " | material " + string.Join(", ", r.sharedMaterials.Where(m => m != null).Select(m => m.name + " [" + m.shader.name + "]"))
                + (IsTransparent(r) ? " | TRANSLUCENT" : ""));
        if (below.Count > 15) sb.AppendLine("  ... and " + (below.Count - 15) + " more.");
        sb.AppendLine();

        // 4. Every other active renderer entirely outside the ellipsoid, not on the keep list. Only listed.
        var outside = all.Where(r => !Kept(r) && BoxOutsideEllipsoid(r.bounds, c, e, EllipsoidLimit)).ToList();
        sb.AppendLine("ENTIRELY OUTSIDE THE ELLIPSOID, whole scene (" + outside.Count + "), grouped by top object, NOT disabled:");
        foreach (var g in outside.GroupBy(r => r.transform.root.name).OrderBy(g => g.Key))
        {
            sb.AppendLine("  [" + g.Key + "] (" + g.Count() + ")");
            foreach (var r in g)
                sb.AppendLine("    - " + Path(r.transform) + " | distance " + Vector3.Distance(r.bounds.center, c).ToString("0") + " | size " + V(r.bounds.size)
                    + (IsTransparent(r) ? " | translucent" : ""));
        }
        sb.AppendLine();
        sb.AppendLine("Keep list (not checked): the dome, the 4 water pieces, lights, cameras and the player rig, BakeSimSource_*, DolphinPod,");
        sb.AppendLine("the 3 island objects kept earlier; the 54 disabled island objects are inactive, so not listed.");
        sb.AppendLine("The scene is not saved. Menu 6 puts all original water meshes back.");

        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/SharkCageEllipsoidReport.txt", text);
        Debug.Log(text);
    }

    /// <summary>
    /// Diagnostic only, changes nothing: for each water piece, the world-space extent of its vertices computed
    /// three ways (exact blend shape sum with the full transform, BakeMesh without scale + full transform, and
    /// the earlier method), next to the ellipsoid limits; how many vertices and triangles are outside in the
    /// current pose; and, since the water is animated by blend shapes, how far each vertex can move and how
    /// many triangles stay outside in every pose of the animation.
    /// </summary>
    [MenuItem("Tools/Shark Cage Cleanup/8. Water diagnostic (changes nothing)")]
    static void WaterDiagnostic()
    {
        var scene = SceneManager.GetActiveScene();
        if (!TryDome(scene, out _, out var c, out var e)) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ")."); return; }
        var sb = new StringBuilder();
        sb.AppendLine("WATER DIAGNOSTIC (nothing changed)");
        sb.AppendLine("Ellipsoid limits: x " + (c.x - e.x).ToString("0") + " .. " + (c.x + e.x).ToString("0")
            + ", y " + (c.y - e.y).ToString("0") + " .. " + (c.y + e.y).ToString("0")
            + ", z " + (c.z - e.z).ToString("0") + " .. " + (c.z + e.z).ToString("0") + "  (inside when sum <= " + EllipsoidLimit + ")");
        sb.AppendLine();

        foreach (var smr in WaterPieces())
        {
            Mesh mesh = OriginalMesh(smr);
            sb.AppendLine(Path(smr.transform));
            if (mesh == null || !mesh.isReadable) { sb.AppendLine("  original mesh missing or not readable."); continue; }
            var tr = smr.transform;
            Matrix4x4 l2w = tr.localToWorldMatrix;
            sb.AppendLine("  uses mesh " + (smr.sharedMesh != null ? smr.sharedMesh.name : "none") + "; original " + mesh.name
                + " | lossyScale " + V(tr.lossyScale) + " | bones " + smr.bones.Length + ", bind poses " + mesh.bindposeCount
                + " | blend shapes " + mesh.blendShapeCount);

            // A. Exact: base vertex + weighted blend shape deltas (current weights), then the full transform.
            var baseV = mesh.vertices;
            int vc = baseV.Length;
            var posed = (Vector3[])baseV.Clone();
            var dv = new Vector3[vc];
            var maxMove = new float[vc];   // furthest world-space move of each vertex over all blend shapes
            var activeW = new List<string>();
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                int last = mesh.GetBlendShapeFrameCount(s) - 1;
                if (last < 0) continue;
                mesh.GetBlendShapeFrameVertices(s, last, dv, null, null);
                float fullW = mesh.GetBlendShapeFrameWeight(s, last);
                float w = smr.GetBlendShapeWeight(s) / Mathf.Max(fullW, 1e-4f);
                if (w != 0f) activeW.Add(s + "=" + smr.GetBlendShapeWeight(s).ToString("0.#"));
                for (int i = 0; i < vc; i++)
                {
                    if (w != 0f) posed[i] += dv[i] * w;
                    float m = l2w.MultiplyVector(dv[i]).magnitude;
                    if (m > maxMove[i]) maxMove[i] = m;
                }
            }
            sb.AppendLine("  current blend shape weights: " + (activeW.Count > 0 ? string.Join(", ", activeW) : "all 0"));
            var world = new Vector3[vc];
            for (int i = 0; i < vc; i++) world[i] = l2w.MultiplyPoint3x4(posed[i]);
            sb.AppendLine("  A exact (vertex + blend shapes, full transform): " + MinMax(world));

            // B. BakeMesh without scale, then the full transform. C. The earlier method (BakeMesh with scale, no scale in the matrix).
            Mesh current = smr.sharedMesh;
            smr.sharedMesh = mesh;
            var bakedB = new Mesh(); smr.BakeMesh(bakedB, false);
            var bakedC = new Mesh(); smr.BakeMesh(bakedC, true);
            smr.sharedMesh = current;
            var vB = bakedB.vertices; var vC = bakedC.vertices;
            Object.DestroyImmediate(bakedB); Object.DestroyImmediate(bakedC);
            var trs = Matrix4x4.TRS(tr.position, tr.rotation, Vector3.one);
            sb.AppendLine("  B BakeMesh(no scale) + full transform:         " + MinMax(vB.Select(v => l2w.MultiplyPoint3x4(v)).ToArray()));
            sb.AppendLine("  C earlier method (BakeMesh(scale) + no scale): " + MinMax(vC.Select(v => trs.MultiplyPoint3x4(v)).ToArray()));
            sb.AppendLine("  renderer bounds (Unity): min " + V(smr.bounds.min) + " max " + V(smr.bounds.max));

            // Outside counts with A, in the current pose.
            var outNow = new bool[vc];
            int outV = 0;
            for (int i = 0; i < vc; i++) if (outNow[i] = EllipsoidSum(world[i], c, e) > EllipsoidLimit) outV++;

            // Safe for the whole animation: still outside even if the vertex moves by its largest blend shape
            // move in any direction (tested against the ellipsoid grown by that distance on every axis).
            var outAlways = new bool[vc];
            int outAlwaysV = 0;
            float maxMoveAll = 0f;
            for (int i = 0; i < vc; i++)
            {
                maxMoveAll = Mathf.Max(maxMoveAll, maxMove[i]);
                Vector3 p0 = l2w.MultiplyPoint3x4(baseV[i]);
                Vector3 grown = e + Vector3.one * maxMove[i];
                if (outAlways[i] = EllipsoidSum(p0, c, grown) > EllipsoidLimit) outAlwaysV++;
            }
            int tris = 0, outT = 0, outAlwaysT = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                var t = mesh.GetTriangles(sub);
                for (int k = 0; k < t.Length; k += 3)
                {
                    tris++;
                    if (outNow[t[k]] && outNow[t[k + 1]] && outNow[t[k + 2]]) outT++;
                    if (outAlways[t[k]] && outAlways[t[k + 1]] && outAlways[t[k + 2]]) outAlwaysT++;
                }
            }
            sb.AppendLine("  outside now (A): " + outV + " of " + vc + " vertices, " + outT + " of " + tris + " triangles (all 3 corners outside)");
            sb.AppendLine("  largest blend shape move of a vertex: " + maxMoveAll.ToString("0.#") + " world units");
            sb.AppendLine("  outside in EVERY pose of the animation: " + outAlwaysV + " vertices, " + outAlwaysT + " triangles"
                + " -> " + (outT - outAlwaysT) + " triangles are outside now but may come back inside while the water moves");
            sb.AppendLine();
        }
        sb.AppendLine("No mesh was replaced. Note: step 7 put copies with 0 triangles removed on the water (identical to the originals); menu 6 puts the originals back.");
        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/SharkCageWaterDiagnostic.txt", text);
        Debug.Log(text);
    }

    /// <summary>
    /// Vertices that stay outside the ellipsoid in every pose of the blend shape animation (method A, as in
    /// the diagnostic): the base vertex with the full transform, tested against the ellipsoid grown on every
    /// axis by that vertex's largest blend shape move.
    /// </summary>
    static bool[] OutsideInEveryPose(SkinnedMeshRenderer smr, Mesh mesh, Vector3 c, Vector3 e)
    {
        Matrix4x4 l2w = smr.transform.localToWorldMatrix;
        var baseV = mesh.vertices;
        int vc = baseV.Length;
        var maxMove = new float[vc];
        var dv = new Vector3[vc];
        for (int s = 0; s < mesh.blendShapeCount; s++)
        {
            int last = mesh.GetBlendShapeFrameCount(s) - 1;
            if (last < 0) continue;
            mesh.GetBlendShapeFrameVertices(s, last, dv, null, null);
            for (int i = 0; i < vc; i++)
            {
                float m = l2w.MultiplyVector(dv[i]).magnitude;
                if (m > maxMove[i]) maxMove[i] = m;
            }
        }
        var outside = new bool[vc];
        for (int i = 0; i < vc; i++)
            outside[i] = EllipsoidSum(l2w.MultiplyPoint3x4(baseV[i]), c, e + Vector3.one * maxMove[i]) > EllipsoidLimit;
        return outside;
    }

    static readonly Dictionary<string, int> ExpectedRemoved = new Dictionary<string, int>
        { { "PlaneShape_0", 106776 }, { "PlaneShape_1", 23935 }, { "PlaneShape_2", 38015 }, { "PlaneShape_3", 1282 } };

    static readonly string[] IslandOutsidePaths =
    {
        "low_poly_island 1/Collada visual scene group/Plane_039/GN3-material",
        "low_poly_island 1/Collada visual scene group/Plane_038/GN3-material",
        "low_poly_island 1/Collada visual scene group/Cube_005/YW2-material",
        "low_poly_island 1/Collada visual scene group/Plane_001/GN1-material",
        "low_poly_island 1/Collada visual scene group/Plane_039/GN1-material",
        "low_poly_island 1/Collada visual scene group/Cube_005/G2-material",
        "low_poly_island 1/Collada visual scene group/Plane_041/GN4-material",
        "low_poly_island 1/Collada visual scene group/Plane_041/GN1-material",
        "low_poly_island 1/Collada visual scene group/Plane_039/GN4-material",
        "low_poly_island 1/Collada visual scene group/Cube_005/BN-material",
        "low_poly_island 1/Collada visual scene group/Plane_041/GN3-material",
        "low_poly_island 1/Collada visual scene group/Plane_038/GN4-material",
        "low_poly_island 1/Collada visual scene group/Plane_044/GN1-material",
    };

    const long MinFreeBytes = 2L * 1024 * 1024 * 1024;

    static long FreeBytes()
    {
        try { return new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath("Assets"))).AvailableFreeSpace; }
        catch { return -1; }
    }

    static string MB(long bytes) => (bytes / (1024.0 * 1024.0)).ToString("0.#") + " MB";

    /// <summary>
    /// A new, compact mesh: only the kept triangles, and only the vertices they use. Every vertex attribute
    /// (positions, normals, tangents, colours, all UV channels with their dimension, bone weights) and every
    /// blend shape frame (vertex, normal and tangent deltas) is copied for the remaining vertices, so they
    /// animate exactly as before. Triangle indices are remapped to the new vertex order (same triangle order).
    /// </summary>
    static Mesh CompactMesh(Mesh src, List<int>[] keptPerSub, string name)
    {
        int vc = src.vertexCount;
        var remap = new int[vc];
        for (int i = 0; i < vc; i++) remap[i] = -1;
        var order = new List<int>();
        foreach (var kept in keptPerSub)
            if (kept != null)
                foreach (int v in kept)
                    if (remap[v] < 0) { remap[v] = order.Count; order.Add(v); }
        int nc = order.Count;

        T[] Pick<T>(T[] a) { if (a == null || a.Length != vc) return null; var r = new T[nc]; for (int i = 0; i < nc; i++) r[i] = a[order[i]]; return r; }

        var m = new Mesh { name = name, indexFormat = nc > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
        m.vertices = Pick(src.vertices);
        if (src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal)) m.normals = Pick(src.normals);
        if (src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)) m.tangents = Pick(src.tangents);
        if (src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)) m.colors = Pick(src.colors);
        for (int ch = 0; ch < 8; ch++)
        {
            var attr = UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch;
            if (!src.HasVertexAttribute(attr)) continue;
            int dim = src.GetVertexAttributeDimension(attr);
            if (dim <= 2) { var l = new List<Vector2>(); src.GetUVs(ch, l); m.SetUVs(ch, Pick(l.ToArray())); }
            else if (dim == 3) { var l = new List<Vector3>(); src.GetUVs(ch, l); m.SetUVs(ch, Pick(l.ToArray())); }
            else { var l = new List<Vector4>(); src.GetUVs(ch, l); m.SetUVs(ch, Pick(l.ToArray())); }
        }

        // Bone weights (the water has none, but keep them if a mesh does).
        var perVertex = src.GetBonesPerVertex();
        if (perVertex.Length == vc)
        {
            var weights = src.GetAllBoneWeights();
            var start = new int[vc];
            for (int i = 1; i < vc; i++) start[i] = start[i - 1] + perVertex[i - 1];
            var newPer = new byte[nc];
            var newW = new List<BoneWeight1>();
            for (int i = 0; i < nc; i++)
            {
                int o = order[i];
                newPer[i] = perVertex[o];
                for (int k = 0; k < perVertex[o]; k++) newW.Add(weights[start[o] + k]);
            }
            var nPer = new Unity.Collections.NativeArray<byte>(newPer, Unity.Collections.Allocator.Temp);
            var nW = new Unity.Collections.NativeArray<BoneWeight1>(newW.ToArray(), Unity.Collections.Allocator.Temp);
            m.SetBoneWeights(nPer, nW);
            nPer.Dispose(); nW.Dispose();
        }
        m.bindposes = src.bindposes;

        // Triangles, remapped, sub-mesh by sub-mesh.
        m.subMeshCount = src.subMeshCount;
        for (int sub = 0; sub < src.subMeshCount; sub++)
        {
            var kept = keptPerSub[sub] ?? new List<int>();
            var idx = new int[kept.Count];
            for (int k = 0; k < idx.Length; k++) idx[k] = remap[kept[k]];
            m.SetTriangles(idx, sub, false);
        }

        // Blend shapes: every frame, vertex/normal/tangent deltas for the remaining vertices.
        var dv = new Vector3[vc]; var dn = new Vector3[vc]; var dt = new Vector3[vc];
        for (int sh = 0; sh < src.blendShapeCount; sh++)
        {
            string sn = src.GetBlendShapeName(sh);
            for (int f = 0; f < src.GetBlendShapeFrameCount(sh); f++)
            {
                src.GetBlendShapeFrameVertices(sh, f, dv, dn, dt);
                m.AddBlendShapeFrame(sn, src.GetBlendShapeFrameWeight(sh, f), Pick(dv), Pick(dn), Pick(dt));
            }
        }
        m.bounds = src.bounds;   // the same bounds as before, so the animation is never culled too early
        return m;
    }

    [MenuItem("Tools/Shark Cage Cleanup/9. Apply: clip water (every pose, compact) + disable 13 island objects")]
    static void ApplyAnimationSafeClip()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Shark Cage Cleanup: leave Play mode first."); return; }
        var scene = SceneManager.GetActiveScene();
        if (!TryDome(scene, out _, out var c, out var e)) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ")."); return; }

        var sb = new StringBuilder();
        sb.AppendLine("SHARK CAGE: WATER CLIPPED FOR EVERY POSE (COMPACT) + ISLAND OBJECTS DISABLED");

        // Free disk space first.
        long free = FreeBytes();
        sb.AppendLine("Free disk space: " + (free < 0 ? "unknown" : MB(free)) + (free >= 0 && free < MinFreeBytes ? "  -> BELOW 2 GB" : ""));
        if (free >= 0 && free < MinFreeBytes &&
            !EditorUtility.DisplayDialog("Shark Cage Cleanup", "Only " + MB(free) + " free on the disk (below 2 GB).\n\nThe compact water meshes should need far less than the 147 MB of the earlier copies, but a full disk makes saving fail.\n\nContinue anyway?", "Continue", "Cancel"))
        {
            sb.AppendLine("Cancelled because of low disk space: nothing changed.");
            File.WriteAllText("Logs/SharkCageApplyReport.txt", sb.ToString());
            Debug.LogWarning(sb.ToString());
            return;
        }

        string backup = BackupPath(scene);
        try
        {
            if (backup != null && !EditorSceneManager.SaveScene(scene, backup, true)) throw new IOException("SaveScene returned false");
        }
        catch (System.Exception ex)
        {
            sb.AppendLine("Backup FAILED (" + ex.Message + "): stopping, nothing changed.");
            File.WriteAllText("Logs/SharkCageApplyReport.txt", sb.ToString());
            Debug.LogError(sb.ToString());
            return;
        }
        sb.AppendLine("Backup: " + (backup ?? "none (scene never saved)"));
        sb.AppendLine();

        // 1. Build and save every new mesh first; nothing in the scene changes until all of them succeed.
        sb.AppendLine("WATER:");
        var pieces = WaterPieces().ToList();
        var made = new List<(SkinnedMeshRenderer smr, Mesh copy, string path)>();
        bool failed = false;
        foreach (var smr in pieces)
        {
            string path = null;
            try
            {
                Mesh original = OriginalMesh(smr);
                if (original == null || !original.isReadable) throw new System.InvalidOperationException("original mesh missing or not readable");
                var outside = OutsideInEveryPose(smr, original, c, e);

                int before = 0, removed = 0;
                var keptPerSub = new List<int>[original.subMeshCount];
                for (int sub = 0; sub < original.subMeshCount; sub++)
                {
                    if (original.GetTopology(sub) != MeshTopology.Triangles) throw new System.InvalidOperationException("sub-mesh " + sub + " is not triangles");
                    var tris = original.GetTriangles(sub);
                    var kept = new List<int>(tris.Length);
                    for (int k = 0; k < tris.Length; k += 3)
                    {
                        before++;
                        if (outside[tris[k]] && outside[tris[k + 1]] && outside[tris[k + 2]]) { removed++; continue; }
                        kept.Add(tris[k]); kept.Add(tris[k + 1]); kept.Add(tris[k + 2]);
                    }
                    keptPerSub[sub] = kept;
                }
                Mesh copy = CompactMesh(original, keptPerSub, smr.name + "_clipped_compact");

                path = AssetDatabase.GenerateUniqueAssetPath("Assets/AssetsItaf/" + copy.name + ".asset");
                AssetDatabase.CreateAsset(copy, path);
                AssetDatabase.SaveAssets();
                long size = File.Exists(path) ? new FileInfo(path).Length : -1;
                if (size <= 0) throw new IOException("the asset file was not written");
                made.Add((smr, copy, path));

                string check = ExpectedRemoved.TryGetValue(smr.name, out int exp)
                    ? (exp == removed ? " (matches the diagnostic)" : " (diagnostic said " + exp + "!)") : "";
                sb.AppendLine("  " + smr.name + ": CREATED " + path + " (" + MB(size) + ") | " + removed + " of " + before + " triangles removed" + check
                    + " | vertices " + original.vertexCount + " -> " + copy.vertexCount + " | blend shapes " + copy.blendShapeCount
                    + " | original " + original.name + " unchanged");
            }
            catch (System.Exception ex)
            {
                failed = true;
                sb.AppendLine("  " + smr.name + ": FAILED" + (path != null ? " at " + path : "") + " -> " + ex.GetType().Name + ": " + ex.Message);
                break;   // stop at the first failure: nothing will be swapped
            }
        }

        // 2. Swap all meshes, or none. If a swap throws, put back the ones already swapped.
        var swapped = new List<(SkinnedMeshRenderer smr, Mesh before)>();
        if (!failed)
        {
            try
            {
                foreach (var (smr, copy, _) in made)
                {
                    var before = smr.sharedMesh;
                    Undo.RecordObject(smr, "Clip water for every pose");
                    smr.sharedMesh = copy;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
                    swapped.Add((smr, before));
                    sb.AppendLine("  " + smr.name + ": ASSIGNED " + copy.name);
                }
            }
            catch (System.Exception ex)
            {
                failed = true;
                sb.AppendLine("  swap FAILED -> " + ex.GetType().Name + ": " + ex.Message);
            }
        }
        if (failed)
        {
            foreach (var (smr, before) in swapped)
            {
                smr.sharedMesh = before;
                PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
            }
            sb.AppendLine("  -> NOT APPLIED: " + swapped.Count + " swapped meshes put back; every water piece keeps the mesh it had before.");
            if (made.Count > 0)
                sb.AppendLine("  New assets created in this run and not used (not deleted): " + string.Join(", ", made.Select(m => m.path)));
            sb.AppendLine("  The island objects were NOT disabled.");
        }
        sb.AppendLine();

        // 3. Island objects: only when the water succeeded.
        if (!failed)
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            int off = 0;
            sb.AppendLine("ISLAND OBJECTS DISABLED:");
            foreach (var path in IslandOutsidePaths)
            {
                var t = all.FirstOrDefault(x => Path(x) == path);
                if (t == null) { sb.AppendLine("  - " + path + ": NOT FOUND"); continue; }
                if (!t.gameObject.activeSelf) { sb.AppendLine("  - " + path + ": already off"); continue; }
                Undo.RecordObject(t.gameObject, "Disable island object outside dome");
                t.gameObject.SetActive(false);
                off++;
                sb.AppendLine("  - " + path);
            }
            sb.AppendLine("  " + off + " disabled.");
            sb.AppendLine();
        }
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine("Free disk space now: " + MB(FreeBytes()));
        sb.AppendLine("Nothing else touched. The scene is not saved: Ctrl+Z undoes the swaps and the disabling; menu 6 puts the original water meshes back.");

        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/SharkCageApplyReport.txt", text);
        if (failed) Debug.LogError(text); else Debug.Log(text);
    }

    /// <summary>Lists the water mesh copies in Assets/AssetsItaf that no water piece uses now, with their sizes. Deletes nothing.</summary>
    [MenuItem("Tools/Shark Cage Cleanup/10. List unused water copies (deletes nothing)")]
    static void ListUnusedCopies()
    {
        var used = new HashSet<string>(WaterPieces().Where(s => s.sharedMesh != null)
            .Select(s => AssetDatabase.GetAssetPath(s.sharedMesh)));
        var sb = new StringBuilder();
        sb.AppendLine("WATER MESH COPIES (nothing deleted)");
        sb.AppendLine("Free disk space: " + MB(FreeBytes()));
        long unusedTotal = 0;
        foreach (var f in Directory.GetFiles("Assets/AssetsItaf", "PlaneShape_*_clipped*.asset").Select(x => x.Replace('\\', '/')).OrderBy(x => x))
        {
            long size = new FileInfo(f).Length;
            bool inUse = used.Contains(f);
            string kind = f.Contains("_clipped_compact") ? "step 9 compact (current)" : f.Contains("_clipped_anim") ? "step 9 first try (failed run)" : "steps 5/7 (0 triangles removed, or sphere-era margin)";
            if (!inUse) unusedTotal += size;
            sb.AppendLine("  " + (inUse ? "IN USE  " : "unused  ") + f + " | " + MB(size) + " | " + kind);
        }
        sb.AppendLine("Unused total: " + MB(unusedTotal));
        sb.AppendLine("Water pieces now use: " + string.Join(", ", WaterPieces().Select(s => s.name + " -> " + (s.sharedMesh != null ? s.sharedMesh.name : "MISSING MESH"))));
        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/SharkCageCopies.txt", text);
        Debug.Log(text);
    }

    static readonly string[] CopiesToDelete =
    {
        "Assets/AssetsItaf/PlaneShape_0_clipped.asset",
        "Assets/AssetsItaf/PlaneShape_1_clipped.asset",
        "Assets/AssetsItaf/PlaneShape_1_clipped 1.asset",
        "Assets/AssetsItaf/PlaneShape_2_clipped.asset",
        "Assets/AssetsItaf/PlaneShape_3_clipped.asset",
        "Assets/AssetsItaf/PlaneShape_0_clipped_anim.asset",
        "Assets/AssetsItaf/PlaneShape_1_clipped_anim.asset",
    };

    /// <summary>
    /// Deletes exactly the 7 old water copies with AssetDatabase.DeleteAsset, but only if none of them is used:
    /// it first redoes the step 10 check (the 4 water pieces) and also checks every mesh renderer in the open
    /// scene. If any of the 7 is in use, nothing is deleted.
    /// </summary>
    [MenuItem("Tools/Shark Cage Cleanup/11. Delete the 7 old water copies (only if unused)")]
    static void DeleteOldCopies()
    {
        var sb = new StringBuilder();
        sb.AppendLine("DELETE OLD WATER COPIES");
        sb.AppendLine("Free disk space before: " + MB(FreeBytes()));

        var inUse = new List<string>();
        foreach (var smr in WaterPieces())
        {
            string ap = smr.sharedMesh != null ? AssetDatabase.GetAssetPath(smr.sharedMesh) : "";
            sb.AppendLine("  " + smr.name + " uses " + (smr.sharedMesh != null ? smr.sharedMesh.name + " (" + ap + ")" : "MISSING MESH"));
            if (smr.sharedMesh == null) inUse.Add(smr.name + " has no mesh: run step 6 first");
        }
        var scene = SceneManager.GetActiveScene();
        foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
        {
            Mesh m = t.TryGetComponent<SkinnedMeshRenderer>(out var sr) ? sr.sharedMesh
                   : t.TryGetComponent<MeshFilter>(out var mf) ? mf.sharedMesh : null;
            if (m == null) continue;
            string ap = AssetDatabase.GetAssetPath(m);
            if (CopiesToDelete.Contains(ap)) inUse.Add(Path(t) + " uses " + ap);
        }
        if (inUse.Count > 0)
        {
            sb.AppendLine("NOTHING DELETED, still in use:");
            foreach (var u in inUse) sb.AppendLine("  - " + u);
            sb.AppendLine("Run step 6 (put the original water meshes back), then this step again.");
            File.WriteAllText("Logs/SharkCageDeleteReport.txt", sb.ToString());
            Debug.LogError(sb.ToString());
            return;
        }

        sb.AppendLine("None of the 7 copies is used by any renderer in the scene.");
        if (!EditorUtility.DisplayDialog("Shark Cage Cleanup", "Delete these 7 unused water copies?\n\n" + string.Join("\n", CopiesToDelete), "Delete", "Cancel"))
        {
            sb.AppendLine("Cancelled: nothing deleted.");
            File.WriteAllText("Logs/SharkCageDeleteReport.txt", sb.ToString());
            Debug.Log(sb.ToString());
            return;
        }
        sb.AppendLine("Deleted:");
        foreach (var ap in CopiesToDelete)
        {
            long size = File.Exists(ap) ? new FileInfo(ap).Length : -1;
            if (size < 0) { sb.AppendLine("  - " + ap + ": not found, skipped"); continue; }
            bool ok = AssetDatabase.DeleteAsset(ap);
            sb.AppendLine("  - " + ap + " (" + MB(size) + "): " + (ok ? "DELETED" : "FAILED"));
        }
        AssetDatabase.Refresh();
        sb.AppendLine("Free disk space after: " + MB(FreeBytes()));
        string text = sb.ToString();
        File.WriteAllText("Logs/SharkCageDeleteReport.txt", text);
        Debug.Log(text);
    }

    // ---------------------------------------------------------------- whole-scene cut to the dome

    class MeshInfo
    {
        public Renderer r;
        public Mesh mesh;              // the ORIGINAL mesh (from the model file when it is a prefab instance)
        public Vector3[] world;        // world position of each vertex, current pose
        public float[] maxMove;        // largest world move of each vertex over its blend shapes (0 if none)
        public bool boneSkinned;       // moved by bones: its pose changes in ways we cannot bound here
        public string problem;
    }

    static Mesh OriginalOf(Renderer r)
    {
        if (r is SkinnedMeshRenderer smr)
        {
            var src = PrefabUtility.GetCorrespondingObjectFromSource(smr);
            return src != null && src.sharedMesh != null ? src.sharedMesh : smr.sharedMesh;
        }
        if (r.TryGetComponent<MeshFilter>(out var mf))
        {
            var src = PrefabUtility.GetCorrespondingObjectFromSource(mf);
            return src != null && src.sharedMesh != null ? src.sharedMesh : mf.sharedMesh;
        }
        return null;
    }

    /// <summary>World-space vertices of a renderer's original mesh (method A for blend shapes), or a problem.</summary>
    static MeshInfo Measure(Renderer r)
    {
        var info = new MeshInfo { r = r, mesh = OriginalOf(r) };
        if (info.mesh == null) { info.problem = "no mesh"; return info; }
        if (!info.mesh.isReadable) { info.problem = "mesh " + info.mesh.name + " not readable (Read/Write off)"; return info; }
        Matrix4x4 l2w = r.transform.localToWorldMatrix;
        var v = info.mesh.vertices;
        int vc = v.Length;
        info.maxMove = new float[vc];
        if (r is SkinnedMeshRenderer smr && (smr.bones.Length > 0 || info.mesh.bindposeCount > 0))
        {
            info.boneSkinned = true;   // current pose only, from Unity's own skinning
            Mesh current = smr.sharedMesh;
            smr.sharedMesh = info.mesh;
            var baked = new Mesh(); smr.BakeMesh(baked, false);
            smr.sharedMesh = current;
            var bv = baked.vertices; Object.DestroyImmediate(baked);
            info.world = bv.Select(p => l2w.MultiplyPoint3x4(p)).ToArray();
            return info;
        }
        var posed = (Vector3[])v.Clone();
        var dv = new Vector3[vc];
        var skin = r as SkinnedMeshRenderer;
        for (int s = 0; s < info.mesh.blendShapeCount; s++)
        {
            int last = info.mesh.GetBlendShapeFrameCount(s) - 1;
            if (last < 0) continue;
            info.mesh.GetBlendShapeFrameVertices(s, last, dv, null, null);
            float w = skin != null ? skin.GetBlendShapeWeight(s) / Mathf.Max(info.mesh.GetBlendShapeFrameWeight(s, last), 1e-4f) : 0f;
            for (int i = 0; i < vc; i++)
            {
                if (w != 0f) posed[i] += dv[i] * w;
                float m = l2w.MultiplyVector(dv[i]).magnitude;
                if (m > info.maxMove[i]) info.maxMove[i] = m;
            }
        }
        info.world = posed.Select(p => l2w.MultiplyPoint3x4(p)).ToArray();
        return info;
    }

    /// <summary>Per vertex: outside now, and outside in every pose (blend shape moves included).</summary>
    static void Classify(MeshInfo info, Vector3 c, Vector3 e, out bool[] outNow, out bool[] outAlways)
    {
        int vc = info.world.Length;
        outNow = new bool[vc]; outAlways = new bool[vc];
        Matrix4x4 l2w = info.r.transform.localToWorldMatrix;
        var baseV = info.mesh.vertices;
        for (int i = 0; i < vc; i++)
        {
            outNow[i] = EllipsoidSum(info.world[i], c, e) > EllipsoidLimit;
            if (info.boneSkinned) { outAlways[i] = outNow[i]; continue; }
            Vector3 p0 = l2w.MultiplyPoint3x4(baseV[i]);
            outAlways[i] = EllipsoidSum(p0, c, e + Vector3.one * info.maxMove[i]) > EllipsoidLimit;
        }
    }

    static bool BoxInsideEllipsoid(Bounds b, Vector3 c, Vector3 e)
    {
        for (int k = 0; k < 8; k++)
        {
            var p = new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z);
            if (EllipsoidSum(p, c, e) > EllipsoidLimit) return false;
        }
        return true;
    }

    static bool KeptForDome(Renderer r, Renderer domeR)
    {
        var t = r.transform;
        return r == domeR || Under(t, "BakeSimSource") || Under(t, "DolphinPod")
            || t.GetComponentInParent<Light>(true) != null || t.GetComponentInParent<Camera>(true) != null
            || t.root.GetComponentInChildren<Camera>(true) != null;   // the player rig (XR Origin, simulator)
    }

    static string DomeLine(Renderer domeR, Vector3 c, Vector3 e) =>
        "Dome: " + Path(domeR.transform) + "\n  centre " + V(c) + "\n  diameters x " + (2 * e.x).ToString("0.##") + ", y " + (2 * e.y).ToString("0.##") + ", z " + (2 * e.z).ToString("0.##")
        + "\n  radii (semi-axes) " + V(e) + ", mean radius " + ((e.x + e.y + e.z) / 3f).ToString("0.##")
        + "\n  extent x " + (c.x - e.x).ToString("0") + " .. " + (c.x + e.x).ToString("0") + ", y " + (c.y - e.y).ToString("0") + " .. " + (c.y + e.y).ToString("0")
        + ", z " + (c.z - e.z).ToString("0") + " .. " + (c.z + e.z).ToString("0") + "\n  inside when sum of squared ratios <= " + EllipsoidLimit;

    /// <summary>How far the farthest vertex sticks out past the dome surface, roughly, in world units.</summary>
    static float Overshoot(Vector3[] world, Vector3 c, Vector3 e)
    {
        float worst = 0f;
        foreach (var p in world) worst = Mathf.Max(worst, EllipsoidSum(p, c, e));
        return worst <= 1f ? 0f : (Mathf.Sqrt(worst) - 1f) * (e.x + e.y + e.z) / 3f;
    }

    /// <summary>Report only: every active renderer that crosses or lies outside the dome, with how much of it is outside.</summary>
    [MenuItem("Tools/Shark Cage Cleanup/12. Dome cut report: whole scene (changes nothing)")]
    static void DomeCutReport()
    {
        var scene = SceneManager.GetActiveScene();
        if (!TryDome(scene, out var domeR, out var c, out var e)) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ")."); return; }
        var sb = new StringBuilder();
        sb.AppendLine("DOME CUT REPORT (nothing changed)");
        sb.AppendLine(DomeLine(domeR, c, e));
        sb.AppendLine("Free disk space: " + MB(FreeBytes()) + (FreeBytes() < MinFreeBytes ? "  -> BELOW 2 GB: step 13 will create no asset" : ""));
        sb.AppendLine();

        var crossing = new List<string>(); var outside = new List<string>(); var keptCross = new List<string>(); var other = new List<string>();
        int inside = 0; long estBytes = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).OrderBy(r => Path(r.transform)))
        {
            Bounds b = r.bounds;
            if (BoxInsideEllipsoid(b, c, e)) { inside++; continue; }
            bool allOut = BoxOutsideEllipsoid(b, c, e, EllipsoidLimit);
            string head = r.name + " | " + Path(r.transform) + " | " + r.GetType().Name + " | bounds size " + V(b.size)
                + (IsTransparent(r) ? " | TRANSLUCENT" : "");
            if (KeptForDome(r, domeR)) { keptCross.Add(head + (allOut ? " | entirely outside" : " | crossing")); continue; }
            if (allOut) { outside.Add(head + " | entirely outside -> would be disabled"); continue; }
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) { other.Add(head + " | crossing, not a mesh: not cut"); continue; }

            var info = Measure(r);
            if (info.problem != null) { other.Add(head + " | crossing, " + info.problem + ": not cut"); continue; }
            Classify(info, c, e, out var outNow, out var outAlways);
            int vOut = outNow.Count(x => x), vAlways = outAlways.Count(x => x);
            int tris = 0, tOut = 0, tAlways = 0;
            var keptVerts = new HashSet<int>();
            for (int sub = 0; sub < info.mesh.subMeshCount; sub++)
            {
                if (info.mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                var t = info.mesh.GetTriangles(sub);
                for (int k = 0; k < t.Length; k += 3)
                {
                    tris++;
                    if (outNow[t[k]] && outNow[t[k + 1]] && outNow[t[k + 2]]) tOut++;
                    if (outAlways[t[k]] && outAlways[t[k + 1]] && outAlways[t[k + 2]]) tAlways++;
                    else { keptVerts.Add(t[k]); keptVerts.Add(t[k + 1]); keptVerts.Add(t[k + 2]); }
                }
            }
            long est = (long)keptVerts.Count * (150 + 140L * Mathf.Max(info.mesh.blendShapeCount, 0));
            if (tAlways > 0) estBytes += est;
            crossing.Add(head + "\n      outside: " + vOut + " of " + info.world.Length + " vertices (" + (100f * vOut / Mathf.Max(1, info.world.Length)).ToString("0.#") + "%), "
                + tOut + " of " + tris + " triangles now; " + tAlways + " triangles outside in every pose"
                + (info.boneSkinned ? " (BONE-SKINNED: current pose only)" : info.mesh.blendShapeCount > 0 ? " (blend shapes counted)" : "")
                + "\n      sticks out up to about " + Overshoot(info.world, c, e).ToString("0") + " past the dome surface"
                + (tAlways > 0 ? "; would be cut: " + tAlways + " triangles, new compact mesh ~" + MB(est) : "; nothing safe to cut"));
        }
        sb.AppendLine("CROSSING THE DOME, to be cut (" + crossing.Count + "):");
        foreach (var l in crossing) sb.AppendLine("  - " + l);
        sb.AppendLine();
        sb.AppendLine("ENTIRELY OUTSIDE, to be disabled (" + outside.Count + "):");
        foreach (var l in outside) sb.AppendLine("  - " + l);
        sb.AppendLine();
        sb.AppendLine("CROSSING OR OUTSIDE BUT ON THE KEEP LIST, not changed (" + keptCross.Count + "):");
        foreach (var l in keptCross) sb.AppendLine("  - " + l);
        if (other.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("CROSSING BUT CANNOT BE CUT (" + other.Count + "):");
            foreach (var l in other) sb.AppendLine("  - " + l);
        }
        sb.AppendLine();
        sb.AppendLine("Entirely inside the dome: " + inside + " renderers (kept).");
        sb.AppendLine("Estimated size of all new compact meshes: ~" + MB(estBytes));

        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/SharkCageDomeCutReport.txt", text);
        Debug.Log(text);
    }

    /// <summary>
    /// Applies the step 12 report: each crossing mesh gets a new compact mesh without the triangles outside
    /// the dome in every pose (original kept), and each renderer entirely outside is disabled. All new meshes
    /// are created first; if any fails, nothing in the scene changes. Stops if less than 2 GB is free.
    /// </summary>
    [MenuItem("Tools/Shark Cage Cleanup/13. Apply dome cut: cut crossing meshes + disable outside")]
    static void ApplyDomeCut()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Shark Cage Cleanup: leave Play mode first."); return; }
        var scene = SceneManager.GetActiveScene();
        if (!TryDome(scene, out var domeR, out var c, out var e)) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ")."); return; }
        var sb = new StringBuilder();
        sb.AppendLine("DOME CUT APPLIED");
        sb.AppendLine(DomeLine(domeR, c, e));
        long free = FreeBytes();
        sb.AppendLine("Free disk space: " + MB(free));
        if (free >= 0 && free < MinFreeBytes)
        {
            sb.AppendLine("BELOW 2 GB: no asset created, nothing changed. Free some space and run this step again.");
            File.WriteAllText("Logs/SharkCageDomeCutApply.txt", sb.ToString());
            Debug.LogWarning(sb.ToString());
            EditorUtility.DisplayDialog("Shark Cage Cleanup", "Only " + MB(free) + " free (below 2 GB). Nothing was created or changed.", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("Shark Cage Cleanup", "Apply the dome cut from the step 12 report?\n(backup first; crossing meshes get new compact meshes; entirely-outside renderers are disabled)", "Apply", "Cancel"))
            return;

        string backup = BackupPath(scene);
        try { if (backup != null && !EditorSceneManager.SaveScene(scene, backup, true)) throw new IOException("SaveScene returned false"); }
        catch (System.Exception ex)
        {
            sb.AppendLine("Backup FAILED (" + ex.Message + "): nothing changed.");
            File.WriteAllText("Logs/SharkCageDomeCutApply.txt", sb.ToString());
            Debug.LogError(sb.ToString());
            return;
        }
        sb.AppendLine("Backup: " + (backup ?? "none (scene never saved)"));
        sb.AppendLine();

        var toCut = new List<(Renderer r, Mesh copy, string path)>();
        var toDisable = new List<Renderer>();
        bool failed = false;
        sb.AppendLine("MESHES CUT:");
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).OrderBy(r => Path(r.transform)))
        {
            Bounds b = r.bounds;
            if (BoxInsideEllipsoid(b, c, e) || KeptForDome(r, domeR)) continue;
            if (BoxOutsideEllipsoid(b, c, e, EllipsoidLimit)) { toDisable.Add(r); continue; }
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            string path = null;
            try
            {
                var info = Measure(r);
                if (info.problem != null) { sb.AppendLine("  - " + Path(r.transform) + ": skipped, " + info.problem); continue; }
                Classify(info, c, e, out _, out var outAlways);
                int before = 0, removed = 0;
                var keptPerSub = new List<int>[info.mesh.subMeshCount];
                for (int sub = 0; sub < info.mesh.subMeshCount; sub++)
                {
                    if (info.mesh.GetTopology(sub) != MeshTopology.Triangles) throw new System.InvalidOperationException("sub-mesh " + sub + " is not triangles");
                    var tris = info.mesh.GetTriangles(sub);
                    var kept = new List<int>(tris.Length);
                    for (int k = 0; k < tris.Length; k += 3)
                    {
                        before++;
                        if (outAlways[tris[k]] && outAlways[tris[k + 1]] && outAlways[tris[k + 2]]) { removed++; continue; }
                        kept.Add(tris[k]); kept.Add(tris[k + 1]); kept.Add(tris[k + 2]);
                    }
                    keptPerSub[sub] = kept;
                }
                if (removed == 0) { sb.AppendLine("  - " + Path(r.transform) + ": nothing safe to cut, left as is"); continue; }
                Mesh copy = CompactMesh(info.mesh, keptPerSub, r.name + "_domecut");
                path = AssetDatabase.GenerateUniqueAssetPath("Assets/AssetsItaf/DomeCut/" + copy.name + ".asset");
                if (!AssetDatabase.IsValidFolder("Assets/AssetsItaf/DomeCut")) AssetDatabase.CreateFolder("Assets/AssetsItaf", "DomeCut");
                AssetDatabase.CreateAsset(copy, path);
                AssetDatabase.SaveAssets();
                long size = File.Exists(path) ? new FileInfo(path).Length : -1;
                if (size <= 0) throw new IOException("the asset file was not written");
                toCut.Add((r, copy, path));
                sb.AppendLine("  - " + Path(r.transform) + ": CREATED " + path + " (" + MB(size) + ") | " + removed + " of " + before + " triangles removed | vertices "
                    + info.mesh.vertexCount + " -> " + copy.vertexCount + (info.boneSkinned ? " | bone-skinned: cut for the current pose" : "")
                    + " | original " + info.mesh.name + " unchanged");
            }
            catch (System.Exception ex)
            {
                failed = true;
                sb.AppendLine("  - " + Path(r.transform) + ": FAILED" + (path != null ? " at " + path : "") + " -> " + ex.GetType().Name + ": " + ex.Message);
                break;
            }
        }

        var swapped = new List<(Renderer r, Mesh before)>();
        if (!failed)
        {
            try
            {
                foreach (var (r, copy, _) in toCut)
                {
                    if (r is SkinnedMeshRenderer smr)
                    {
                        swapped.Add((r, smr.sharedMesh));
                        Undo.RecordObject(smr, "Dome cut");
                        smr.sharedMesh = copy;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
                    }
                    else if (r.TryGetComponent<MeshFilter>(out var mf))
                    {
                        swapped.Add((r, mf.sharedMesh));
                        Undo.RecordObject(mf, "Dome cut");
                        mf.sharedMesh = copy;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(mf);
                    }
                }
            }
            catch (System.Exception ex)
            {
                failed = true;
                sb.AppendLine("  swap FAILED -> " + ex.GetType().Name + ": " + ex.Message);
            }
        }
        if (failed)
        {
            foreach (var (r, before) in swapped)
            {
                if (r is SkinnedMeshRenderer smr) smr.sharedMesh = before;
                else if (r.TryGetComponent<MeshFilter>(out var mf)) mf.sharedMesh = before;
            }
            sb.AppendLine("NOT APPLIED: " + swapped.Count + " swapped meshes put back; nothing disabled.");
            if (toCut.Count > 0) sb.AppendLine("New assets created in this run, not used (not deleted): " + string.Join(", ", toCut.Select(x => x.path)));
        }
        else
        {
            sb.AppendLine("  " + toCut.Count + " meshes cut and assigned.");
            sb.AppendLine();
            sb.AppendLine("DISABLED (entirely outside):");
            foreach (var r in toDisable)
            {
                if (!r.gameObject.activeSelf) continue;
                Undo.RecordObject(r.gameObject, "Dome cut: disable outside");
                r.gameObject.SetActive(false);
                sb.AppendLine("  - " + Path(r.transform) + " | size " + V(r.bounds.size));
            }
            sb.AppendLine("  " + toDisable.Count + " disabled.");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine();
        sb.AppendLine("Free disk space now: " + MB(FreeBytes()));
        sb.AppendLine("Kept: the dome, everything inside, lights, cameras and the player rig, BakeSimSource_*, DolphinPod. The scene is not saved; Ctrl+Z undoes this step.");
        string text = sb.ToString();
        File.WriteAllText("Logs/SharkCageDomeCutApply.txt", text);
        if (failed) Debug.LogError(text); else Debug.Log(text);
    }

    // ---------------------------------------------------------------- water animation check

    /// <summary>Blend shape names and frame weights of a mesh, one line each, to compare two meshes.</summary>
    static List<string> ShapeSignature(Mesh m)
    {
        var list = new List<string>();
        for (int s = 0; s < m.blendShapeCount; s++)
        {
            var w = new List<string>();
            for (int f = 0; f < m.GetBlendShapeFrameCount(s); f++) w.Add(m.GetBlendShapeFrameWeight(s, f).ToString("0.###"));
            list.Add(m.GetBlendShapeName(s) + " [" + string.Join(",", w) + "]");
        }
        return list;
    }

    /// <summary>World vertices of a blend-shape-only skinned mesh with its current weights (method A).</summary>
    static Vector3[] WorldNow(SkinnedMeshRenderer smr, Mesh mesh, Vector3[][] deltas)
    {
        Matrix4x4 l2w = smr.transform.localToWorldMatrix;
        var v = (Vector3[])mesh.vertices.Clone();
        for (int s = 0; s < mesh.blendShapeCount; s++)
        {
            int last = mesh.GetBlendShapeFrameCount(s) - 1;
            float w = smr.GetBlendShapeWeight(s) / Mathf.Max(mesh.GetBlendShapeFrameWeight(s, last), 1e-4f);
            if (w == 0f) continue;
            for (int i = 0; i < v.Length; i++) v[i] += deltas[s][i] * w;
        }
        for (int i = 0; i < v.Length; i++) v[i] = l2w.MultiplyPoint3x4(v[i]);
        return v;
    }

    /// <summary>
    /// Check only: what animates the water, whether the clip binds to the water's blend shapes, whether a compact
    /// clipped mesh keeps the same blend shapes, how much the vertices really move over one loop (sampled with
    /// AnimationMode, which puts everything back afterwards), whether the bounds cover that motion, and whether
    /// the every-pose clip ever removes a triangle that is inside the dome in some sampled frame.
    /// </summary>
    [MenuItem("Tools/Shark Cage Cleanup/14. Water animation check (changes nothing)")]
    static void WaterAnimationCheck()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Shark Cage Cleanup: leave Play mode first."); return; }
        var scene = SceneManager.GetActiveScene();
        if (!TryDome(scene, out _, out var c, out var e)) { Debug.LogError("Shark Cage Cleanup: no dome mesh (" + DomeName + ")."); return; }
        var sb = new StringBuilder();
        sb.AppendLine("WATER ANIMATION CHECK (nothing changed)");

        // All water renderers of the model, not only the 4 known names.
        var known = WaterPieces().ToList();
        if (known.Count == 0) { sb.AppendLine("No water piece found."); Debug.Log(sb.ToString()); return; }
        Transform group = known[0].transform.parent;
        var allWater = group.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToList();
        sb.AppendLine("Water renderers under " + Path(group) + ": " + allWater.Count);
        foreach (var w in allWater)
            sb.AppendLine("  - " + w.name + (known.Contains(w) ? "" : "  <- NOT one of the 4 handled pieces") + " | active " + w.gameObject.activeInHierarchy
                + " | enabled " + w.enabled + " | mesh " + (w.sharedMesh != null ? w.sharedMesh.name : "none") + " | blend shapes " + (w.sharedMesh != null ? w.sharedMesh.blendShapeCount : 0)
                + " | Update When Offscreen " + w.updateWhenOffscreen + " | local bounds " + V(w.localBounds.size));
        sb.AppendLine();

        // 1. What drives them.
        Transform root = known[0].transform;
        Animator animator = null; Animation legacy = null;
        for (var t = root; t != null; t = t.parent)
        {
            if (animator == null && t.TryGetComponent<Animator>(out var a)) animator = a;
            if (legacy == null && t.TryGetComponent<Animation>(out var l)) legacy = l;
        }
        var clips = new List<AnimationClip>();
        GameObject animRoot = null;
        sb.AppendLine("1. DRIVER:");
        if (animator != null)
        {
            animRoot = animator.gameObject;
            var ctrl = animator.runtimeAnimatorController;
            sb.AppendLine("  Animator on " + Path(animator.transform) + " | enabled " + animator.enabled + " | controller " + (ctrl != null ? ctrl.name + " (" + AssetDatabase.GetAssetPath(ctrl) + ")" : "NONE")
                + " | culling " + animator.cullingMode + " | update " + animator.updateMode);
            if (ctrl != null) clips.AddRange(ctrl.animationClips);
        }
        if (legacy != null)
        {
            animRoot = animRoot ?? legacy.gameObject;
            sb.AppendLine("  Animation (legacy) on " + Path(legacy.transform) + " | enabled " + legacy.enabled + " | play automatically " + legacy.playAutomatically
                + " | default clip " + (legacy.clip != null ? legacy.clip.name : "none") + " | wrap " + legacy.wrapMode + " | culling " + legacy.cullingType);
            foreach (AnimationState st in legacy) if (st.clip != null) clips.Add(st.clip);
        }
        if (animator == null && legacy == null) sb.AppendLine("  NO Animator and NO Animation component above the water: nothing plays the waves.");
        var src = PrefabUtility.GetCorrespondingObjectFromSource(known[0].gameObject);
        string modelPath = src != null ? AssetDatabase.GetAssetPath(src) : null;
        if (modelPath != null)
        {
            var inModel = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>().Where(x => !x.name.StartsWith("__preview__")).ToList();
            sb.AppendLine("  Clips inside " + modelPath + ": " + (inModel.Count > 0 ? string.Join(", ", inModel.Select(x => x.name)) : "none"));
            foreach (var x in inModel) if (!clips.Contains(x)) clips.Add(x);
        }
        if (animRoot == null) animRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(known[0].gameObject) ?? known[0].transform.root.gameObject;
        clips = clips.Distinct().ToList();
        foreach (var clip in clips)
        {
            var binds = AnimationUtility.GetCurveBindings(clip);
            var water = binds.Where(b => allWater.Any(w => b.path.EndsWith(w.name))).ToList();
            int unresolved = water.Count(b => AnimationUtility.GetAnimatedObject(animRoot, b) == null);
            sb.AppendLine("  Clip '" + clip.name + "' | length " + clip.length.ToString("0.###") + " s | loops " + clip.isLooping + " | wrap " + clip.wrapMode + " | legacy " + clip.legacy
                + " | " + binds.Length + " curves, " + water.Count + " on the water, " + unresolved + " of them NOT bound from " + animRoot.name);
            foreach (var g in water.GroupBy(b => b.path))
                sb.AppendLine("     " + g.Key + " : " + string.Join(", ", g.Select(b => b.propertyName).Distinct().Take(20)) + (g.Count() > 20 ? " ..." : ""));
        }
        sb.AppendLine();

        // 2. Blend shapes: original vs current vs a compact clipped mesh built in memory only (not saved).
        sb.AppendLine("2. BLEND SHAPES (original / current / compact test built in memory, not saved):");
        foreach (var smr in known)
        {
            Mesh original = OriginalMesh(smr);
            if (original == null || !original.isReadable) { sb.AppendLine("  " + smr.name + ": original missing or not readable"); continue; }
            var outside = OutsideInEveryPose(smr, original, c, e);
            var keptPerSub = new List<int>[original.subMeshCount];
            for (int sub = 0; sub < original.subMeshCount; sub++)
            {
                var tris = original.GetTriangles(sub); var kept = new List<int>();
                for (int k = 0; k < tris.Length; k += 3)
                    if (!(outside[tris[k]] && outside[tris[k + 1]] && outside[tris[k + 2]])) { kept.Add(tris[k]); kept.Add(tris[k + 1]); kept.Add(tris[k + 2]); }
                keptPerSub[sub] = kept;
            }
            Mesh test = CompactMesh(original, keptPerSub, smr.name + "_test");
            var a = ShapeSignature(original); var cur = smr.sharedMesh != null ? ShapeSignature(smr.sharedMesh) : new List<string>(); var t2 = ShapeSignature(test);
            sb.AppendLine("  " + smr.name + ": original " + a.Count + " | current (" + (smr.sharedMesh != null ? smr.sharedMesh.name : "none") + ") " + cur.Count + (cur.SequenceEqual(a) ? " same" : " DIFFERENT")
                + " | compact test " + t2.Count + (t2.SequenceEqual(a) ? " same names and weights" : " DIFFERENT") + " | vertices " + original.vertexCount + " -> " + test.vertexCount);
            if (smr == known[0]) foreach (var line in a) sb.AppendLine("     " + line);
            Object.DestroyImmediate(test);
        }
        sb.AppendLine();

        // 3-5. Sample the clip over one loop.
        var clipForWater = clips.FirstOrDefault(cl => AnimationUtility.GetCurveBindings(cl).Any(b => allWater.Any(w => b.path.EndsWith(w.name))));
        sb.AppendLine("3-5. MOTION OVER ONE LOOP (" + (clipForWater != null ? "clip '" + clipForWater.name + "', sampled with AnimationMode" : "no clip animates the water") + "):");
        if (clipForWater != null)
        {
            const int samples = 32;
            var data = known.Select(smr =>
            {
                Mesh m = OriginalMesh(smr);
                var deltas = new Vector3[m.blendShapeCount][];
                for (int s = 0; s < m.blendShapeCount; s++)
                {
                    deltas[s] = new Vector3[m.vertexCount];
                    m.GetBlendShapeFrameVertices(s, m.GetBlendShapeFrameCount(s) - 1, deltas[s], null, null);
                }
                return new { smr, m, deltas, first = (Vector3[])null, maxDisp = new float[m.vertexCount], outAll = Enumerable.Repeat(true, m.vertexCount).ToArray(),
                             outAny = new bool[m.vertexCount], localMin = Vector3.positiveInfinity, localMax = Vector3.negativeInfinity };
            }).ToList();
            var firsts = new Vector3[data.Count][];
            var lmin = data.Select(_ => Vector3.positiveInfinity).ToArray(); var lmax = data.Select(_ => Vector3.negativeInfinity).ToArray();
            bool started = !AnimationMode.InAnimationMode();
            if (started) AnimationMode.StartAnimationMode();
            try
            {
                for (int k = 0; k < samples; k++)
                {
                    float time = clipForWater.length * k / samples;
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(animRoot, clipForWater, time);
                    AnimationMode.EndSampling();
                    for (int d = 0; d < data.Count; d++)
                    {
                        var x = data[d];
                        var w = WorldNow(x.smr, x.m, x.deltas);
                        if (firsts[d] == null) firsts[d] = w;
                        var w2l = x.smr.transform.worldToLocalMatrix;
                        for (int i = 0; i < w.Length; i++)
                        {
                            float disp = (w[i] - firsts[d][i]).magnitude;
                            if (disp > x.maxDisp[i]) x.maxDisp[i] = disp;
                            bool o = EllipsoidSum(w[i], c, e) > EllipsoidLimit;
                            if (o) x.outAny[i] = true; else x.outAll[i] = false;
                            Vector3 lp = w2l.MultiplyPoint3x4(w[i]);
                            lmin[d] = Vector3.Min(lmin[d], lp); lmax[d] = Vector3.Max(lmax[d], lp);
                        }
                    }
                }
            }
            finally { if (started) AnimationMode.StopAnimationMode(); }

            for (int d = 0; d < data.Count; d++)
            {
                var x = data[d];
                float maxD = x.maxDisp.Max();
                int moving = x.maxDisp.Count(v => v > 1e-3f);
                int sometimesOut = Enumerable.Range(0, x.m.vertexCount).Count(i => x.outAny[i] && !x.outAll[i]);
                // Triangles the every-pose clip would remove, checked against the sampled frames.
                var everyPose = OutsideInEveryPose(x.smr, x.m, c, e);
                int removedTris = 0, wrong = 0;
                for (int sub = 0; sub < x.m.subMeshCount; sub++)
                {
                    var t = x.m.GetTriangles(sub);
                    for (int k = 0; k < t.Length; k += 3)
                        if (everyPose[t[k]] && everyPose[t[k + 1]] && everyPose[t[k + 2]])
                        {
                            removedTris++;
                            if (!(x.outAll[t[k]] && x.outAll[t[k + 1]] && x.outAll[t[k + 2]])) wrong++;
                        }
                }
                var swept = new Bounds(); swept.SetMinMax(lmin[d], lmax[d]);
                var lb = x.smr.localBounds;
                bool covered = lb.Contains(swept.min) && lb.Contains(swept.max);
                sb.AppendLine("  " + x.smr.name + ": max vertex displacement over the loop " + maxD.ToString("0.#") + " world units; " + moving + " of " + x.m.vertexCount + " vertices move"
                    + (maxD < 1e-3f ? "  -> NOTHING MOVES" : ""));
                sb.AppendLine("     vertices inside the dome in some frames and outside in others: " + sometimesOut);
                sb.AppendLine("     every-pose clip removes " + removedTris + " triangles; of these, inside the dome in some sampled frame: " + wrong + (wrong == 0 ? " (safe)" : "  -> NOT SAFE"));
                sb.AppendLine("     animated local bounds " + V(swept.size) + " vs renderer local bounds " + V(lb.size) + (covered ? " -> covered" : " -> NOT covered")
                    + " | Update When Offscreen " + x.smr.updateWhenOffscreen);
            }
        }
        sb.AppendLine();
        sb.AppendLine("Possible reasons if the waves do not move in Play mode: no Animator/Animation, Animator without controller, component disabled,");
        sb.AppendLine("clip not looping, curves not bound (wrong path), Animator culling mode not 'Always Animate' with the water off screen.");

        string text = sb.ToString();
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/SharkCageWaterAnimation.txt", text);
        Debug.Log(text);
    }

    static string MinMax(Vector3[] pts)
    {
        if (pts.Length == 0) return "no vertices";
        Vector3 mn = pts[0], mx = pts[0];
        foreach (var p in pts) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
        return "x " + mn.x.ToString("0") + " .. " + mx.x.ToString("0") + ", y " + mn.y.ToString("0") + " .. " + mx.y.ToString("0")
            + ", z " + mn.z.ToString("0") + " .. " + mx.z.ToString("0");
    }

    static bool Under(Transform t, string prefix)
    {
        for (var p = t; p != null; p = p.parent)
            if (p.name.StartsWith(prefix)) return true;
        return false;
    }

    static string MeshName(Renderer r)
    {
        if (r is SkinnedMeshRenderer s) return s.sharedMesh != null ? s.sharedMesh.name : "none";
        var mf = r.GetComponent<MeshFilter>();
        return mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "none";
    }

    static void Visit(Transform t, Transform cage, Vector3 center, float radius,
                      List<Transform> outside, List<string> kept, List<string> unclear)
    {
        if (t == cage || t.IsChildOf(cage)) return;                     // the cage and its children
        if (UnclearPrefixes.Any(p => t.name.StartsWith(p)))
        {
            unclear.Add(Path(t) + Describe(t, center));
            return;
        }
        if (Touches(t, center, radius)) {                                  // partly inside: keep it, look inside
            foreach (Transform c in t) Visit(c, cage, center, radius, outside, kept, unclear);
            return;
        }
        if (KeepNames.Contains(t.name) || t.GetComponent<Light>() != null || t.GetComponent<Camera>() != null)
        {
            kept.Add(Path(t) + Describe(t, center));
            return;
        }
        bool holdsKept = cage.IsChildOf(t)
            || t.GetComponentsInChildren<Transform>(true).Any(c => c != t && (KeepNames.Contains(c.name)
                || c.GetComponent<Light>() != null || c.GetComponent<Camera>() != null
                || UnclearPrefixes.Any(p => c.name.StartsWith(p))));
        if (holdsKept)
        {
            // Outside, but holds something to keep: keep it, and look at its children one by one.
            kept.Add(Path(t) + " (holds a light, camera, kept or unclear object)");
            foreach (Transform c in t) Visit(c, cage, center, radius, outside, kept, unclear);
            return;
        }
        outside.Add(t);
    }

    /// <summary>True if the object's bounds (children included) touch the zone, seen from above; for an object
    /// without renderer or collider, if its position is inside.</summary>
    static bool Touches(Transform t, Vector3 center, float radius)
    {
        if (!TryBounds(t, out Bounds b))
        {
            Vector2 d = new Vector2(t.position.x - center.x, t.position.z - center.z);
            return d.magnitude <= radius;
        }
        float cx = Mathf.Clamp(center.x, b.min.x, b.max.x), cz = Mathf.Clamp(center.z, b.min.z, b.max.z);
        return new Vector2(cx - center.x, cz - center.z).magnitude <= radius;
    }

    static bool TryBounds(Transform t, out Bounds b)
    {
        bool any = false;
        b = default;
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        foreach (var c in t.GetComponentsInChildren<Collider>(true))
        {
            if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
        }
        return any;
    }

    static List<GameObject> Listed()
    {
        string s = SessionState.GetString(ListKey, "");
        if (string.IsNullOrEmpty(s)) { Debug.LogWarning("Shark Cage Cleanup: run step 1 (Report) first."); return null; }
        var ids = s.Split('\n').Select(x => { GlobalObjectId.TryParse(x, out var id); return id; }).ToArray();
        var objs = new Object[ids.Length];
        GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, objs);
        var list = objs.OfType<GameObject>().ToList();
        var skipped = list.Where(g => ExcludedPaths.Contains(Path(g.transform))).ToList();
        foreach (var g in skipped)
            Debug.Log("Shark Cage Cleanup: kept on purpose, not touched: " + Path(g.transform));
        return list.Except(skipped).ToList();
    }

    static Transform Find(Scene scene, string name)
    {
        foreach (var g in scene.GetRootGameObjects())
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }

    static string BackupPath(Scene scene)
    {
        if (string.IsNullOrEmpty(scene.path)) return null;
        string dir = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
        string name = System.IO.Path.GetFileNameWithoutExtension(scene.path) + "_backup";
        string path = dir + "/" + name + ".unity";
        for (int i = 2; File.Exists(path); i++) path = dir + "/" + name + i + ".unity";
        return path;
    }

    static string Describe(Transform t, Vector3 center)
    {
        Vector3 p = TryBounds(t, out Bounds b) ? b.center : t.position;
        float d = new Vector2(p.x - center.x, p.z - center.z).magnitude;
        return "  (at " + V(p) + ", " + d.ToString("0") + " from the centre)";
    }

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    static string V(Vector3 v) => "(" + v.x.ToString("0.##") + ", " + v.y.ToString("0.##") + ", " + v.z.ToString("0.##") + ")";
}
