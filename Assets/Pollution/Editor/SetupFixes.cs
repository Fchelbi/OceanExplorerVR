using System.Collections.Generic;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Fixes - bins, one-click grab, aim label, test keys, grey beach),
/// for Pollution_Demo. Run it once, then save (Cmd + S). Undo with Cmd + Z.
///   1. Bins: the 3 beach bins turn so their front (label PLASTIQUE / VERRE / MÉTAL + symbol) faces the player
///      start; the 3 boat bins face the deck teleport zone. The bins of a row keep the same direction (aligned).
///      The label and its icon are put again on the front, readable (not mirrored). Then the teleport anchors
///      are rebuilt (Guide 3), so Anchor_Bins is again in front of the bins.
///   2. Guide/TrashTypeLabel: floating label above the aimed trash (VR hover and desktop crosshair).
///   3. Near-Far Interactors (both hands): Select Action Trigger = Toggle (press once = take, press again = drop).
///   4. Guide/TestKeys: F1 - F4 (Editor only).
///   5. Guide/BeachColors: Global Volume Color Adjustments + beach props, grey → colorful with ReefHealth.
/// </summary>
public static class SetupFixes
{
    [MenuItem("Tools/Ocean Explorer/Fixes - bins, one-click grab, aim label, test keys, grey beach")]
    static void Run()
    {
        if (GameObject.Find("Gameplay") == null) { Debug.LogError("SetupFixes: open Pollution_Demo first."); return; }
        GuideAssets.Setup();
        Undo.SetCurrentGroupName("Fixes");
        var log = new StringBuilder("SetupFixes:\n");

        // ---------- 1. Bins ----------
        var origin = Object.FindAnyObjectByType<XROrigin>();
        Vector3 start = origin != null ? origin.transform.position : GameObject.Find("Gameplay").transform.position;
        log.AppendLine("  1. " + TurnRow(new[] { "Bin_Plastic", "Bin_Glass", "Bin_Metal" }, start, true, "the player start"));
        Transform zone = RemovePlaceholders.FindInScene("ZoneTeleport_Boat");
        Vector3 deck = zone != null ? (zone.TryGetComponent(out Collider zc) ? zc.bounds.center : zone.position) : start;
        log.AppendLine("     " + TurnRow(new[] { "Boat_Bin_Plastic", "Boat_Bin_Glass", "Boat_Bin_Metal" }, deck, false, "the deck"));
        if (GuideAssets.Root().Find("Anchors") != null)
        {
            SetupAnchors.Run();
            log.AppendLine("     Teleport anchors rebuilt (Anchor_Bins in front of the bins again).");
        }

        // ---------- 2. Aim label, 4. test keys ----------
        Holder<TrashTypeLabel>("TrashTypeLabel");
        log.AppendLine("  2. Guide/TrashTypeLabel: name + type of the aimed trash (VR hover, desktop crosshair).");

        // ---------- 3. One-click grab in VR ----------
        int hands = 0;
        foreach (NearFarInteractor hand in Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include))
        {
            Undo.RecordObject(hand, "Grab toggle");
            hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.Toggle;
            PrefabUtility.RecordPrefabInstancePropertyModifications(hand);
            hands++;
        }
        log.AppendLine($"  3. {hands} Near-Far Interactor(s): Select Action Trigger = Toggle (press = take, press again = drop).");

        Holder<TestKeys>("TestKeys");
        log.AppendLine("  4. Guide/TestKeys: F1 sort the beach, F2 fill the boat, F3 go to the Dive button, F4 restart (Editor only).");

        // ---------- 5. Grey beach ----------
        log.AppendLine("  5. " + BeachColorsSetup());

        EditorSceneManager.MarkSceneDirty(GameObject.Find("Gameplay").scene);
        Debug.Log(log.Append("Save the scene with Cmd + S.").ToString());
    }

    static T Holder<T>(string name) where T : Component
    {
        GuideAssets.Remove(name);
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, name);
        go.transform.SetParent(GuideAssets.Root(), false);
        return go.AddComponent<T>();
    }

    // =========================================================== 1. Bins
    /// <summary>Turns a row of bins toward a point: all with the same direction (across the row, on the point's side).</summary>
    static string TurnRow(string[] names, Vector3 target, bool beach, string what)
    {
        var bins = new List<Transform>();
        foreach (string n in names) { Transform t = RemovePlaceholders.FindInScene(n); if (t != null) bins.Add(t); }
        if (bins.Count == 0) return $"{names[0]}...: not found.";

        Vector3 center = Vector3.zero;
        foreach (Transform t in bins) center += t.position;
        center /= bins.Count;
        Vector3 toTarget = Flat(target - center);
        Vector3 face = toTarget;
        if (bins.Count >= 2)
        {
            Vector3 row = Flat(bins[bins.Count - 1].position - bins[0].position);
            if (row.sqrMagnitude > 0.25f)
            {
                face = Vector3.Cross(Vector3.up, row.normalized);            // across the row
                if (Vector3.Dot(face, toTarget) < 0f) face = -face;           // on the target's side
                if (Vector3.Angle(face, toTarget) > 60f) face = toTarget;     // target far to the side: look at it
            }
        }
        if (face.sqrMagnitude < 1e-4f) return $"{names[0]}...: target on the bins, skipped.";
        face.Normalize();

        var done = new List<string>();
        foreach (Transform bin in bins)
        {
            Transform model = PolishAssets.Find(bin, "RecycleBin");
            if (model == null) { done.Add(bin.name + " (no RecycleBin: run Polish bins first)"); continue; }
            Vector3 front = Front(bin, model);
            float angle = Vector3.SignedAngle(front, face, Vector3.up);
            Undo.RegisterFullObjectHierarchyUndo(bin.gameObject, "Turn bin");
            bin.RotateAround(bin.position, Vector3.up, angle);

            // Label + icon again on the front, readable from the front.
            TextMeshPro label = bin.GetComponentInChildren<TextMeshPro>(true);
            if (label != null)
            {
                for (int i = bin.childCount - 1; i >= 0; i--)                    // the old icon (direct child)
                    if (bin.GetChild(i).name == "Icon") Undo.DestroyObjectImmediate(bin.GetChild(i).gameObject);
                string type = bin.name.Substring(bin.name.LastIndexOf('_') + 1);
                PolishBins.PlaceLabelAndIcon(bin, model.gameObject, label, type, face);
            }
            if (bin.TryGetComponent(out BinLid lid))
            {
                Undo.RecordObject(lid, "Bin front");
                lid.frontLocal = bin.InverseTransformDirection(face).normalized;
            }
            done.Add($"{bin.name} {angle:+0;-0}°");
        }
        return $"{(beach ? "Beach" : "Boat")} bins face {what}: {string.Join(", ", done)}.";
    }

    /// <summary>The real front of the bin model: from its center to the label spot (symbol side).</summary>
    static Vector3 Front(Transform bin, Transform model)
    {
        Transform spot = PolishAssets.Find(model, "LabelSpot");
        Bounds b = PolishAssets.Bounds(model.gameObject);
        Vector3 f = spot != null ? Flat(spot.position - b.center) : Vector3.zero;
        if (f.sqrMagnitude < 1e-4f && bin.TryGetComponent(out BinLid lid)) f = Flat(bin.TransformDirection(lid.frontLocal));
        return f.sqrMagnitude > 1e-6f ? f.normalized : bin.forward;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    // =========================================================== 5. Grey beach
    static readonly string[] PropKeys = { "BeachPlant" };

    static string BeachColorsSetup()
    {
        var colors = Holder<BeachColors>("BeachColors");
        Volume volume = null;
        foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include)) if (v.isGlobal) { volume = v; break; }
        colors.volume = volume;

        // Props = objects of the Beach - resort pack (palms, umbrellas, deck chairs, towels...) and the Reef Kit beach plants.
        var props = new List<Renderer>();
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r is ParticleSystemRenderer || r.transform.IsChildOf(GuideAssets.Root())) continue;
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject);
            string path = root != null ? AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(root)) : "";
            bool pack = path.Contains("Beach - resort/Models/Prefabs/");
            bool plant = false;
            foreach (string k in PropKeys) if (r.name.Contains(k) || (root != null && root.name.Contains(k))) plant = true;
            if (pack || plant) props.Add(r);
        }
        colors.props = props.ToArray();

        string vol = volume != null ? $"Global Volume '{volume.name}' (Color Adjustments, runtime copy of its profile)" : "NO Global Volume found (only the props)";
        return $"Guide/BeachColors: {vol} + {props.Count} prop renderers, grey → colorful with ReefHealth. " +
               "Post-processing is turned on for the camera in Play mode (off on Quest by default: 'Post Processing On Quest').";
    }
}
