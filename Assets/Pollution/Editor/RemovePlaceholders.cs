using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Remove placeholders), for Pollution_Demo.
/// Goal: NO Unity primitive (Cube, Sphere, Cylinder, Capsule, Plane, Quad) visible in the scene.
///   1. Prefabs (Polish/Prefabs): Trophy (Blender coral & shell trophy + light + gold particles + TrophyGlow)
///      and DiveStation (Blender diving helmet on a stand + red button + ButtonPulse).
///   2. Old hidden Coral_1 ... Coral_6 (primitives) are deleted. The "Corals" object stays (it has ReefHealth).
///   3. SuccessGroup (on the wreck): the green ball AssemblageOK is replaced by the Trophy, the Dive cylinder
///      becomes the DiveStation (same DiveButton + XR Simple Interactable, new box collider, "PLONGER" label).
///      Both are put on the deck, between the boat bins and the boat teleport zone, facing the player.
///   4. Scan: every renderer of the scene with a primitive mesh is switched OFF (invisible helpers like
///      SafetyFloor, teleport zones, bin triggers keep working: only the drawing stops). The Console lists them,
///      and also any visible object that still uses Unity's default material.
/// Run it again to rebuild. Undo (scene part) with Cmd + Z.
/// </summary>
public static class RemovePlaceholders
{
    [MenuItem("Tools/Ocean Explorer/Remove placeholders (trophy, dive station)")]
    static void Run()
    {
        if (GameObject.Find("Gameplay") == null) { Debug.LogError("RemovePlaceholders: open Pollution_Demo first."); return; }
        PolishAssets.Setup();
        GameObject trophyPrefab = MakeTrophy();
        GameObject divePrefab = MakeDiveStation();
        PolishAssets.EnsureSparkles();
        Undo.SetCurrentGroupName("Remove placeholders");
        var log = new StringBuilder("RemovePlaceholders:\n");

        // ---------- 2. Old primitive corals ----------
        Transform corals = FindInScene("Corals");
        if (corals != null)
        {
            var old = new List<GameObject>();
            foreach (Transform c in corals) if (Regex.IsMatch(c.name, @"^Coral_\d+$")) old.Add(c.gameObject);
            foreach (GameObject g in old) Undo.DestroyObjectImmediate(g);
            log.AppendLine($"  - deleted {old.Count} old primitive corals (Coral_1...6) under Corals.");
        }

        // ---------- 3. Success group ----------
        Transform group = FindInScene("SuccessGroup");
        if (group == null) Debug.LogWarning("RemovePlaceholders: SuccessGroup not found.");
        else PlaceSuccess(group, trophyPrefab, divePrefab, log);

        // ---------- 4. Scan ----------
        Scan(log);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log(log.Append("Save the scene with Cmd + S.").ToString());
    }

    // =========================================================== 1. Prefabs
    static GameObject MakeTrophy()
    {
        var root = new GameObject("Trophy");
        GameObject model = PolishAssets.InstantiateModel("Trophy", root.transform);
        model.name = "Model";
        Transform pearl = PolishAssets.Find(model.transform, "Pearl");
        PolishAssets.TurnToFront(model.transform, pearl, Vector3.forward);   // pearl on the front (+Z)
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;

        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(root.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0.35f, 0.25f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.85f, 0.55f);
        light.range = 2.5f;
        light.intensity = 2f;
        light.shadows = LightShadows.None;
        light.lightmapBakeType = LightmapBakeType.Realtime;

        var aura = new GameObject("Aura");
        aura.transform.SetParent(root.transform, false);
        aura.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        aura.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // cone points up
        ParticleSystem ps = PolishAssets.MakeParticles(aura, true);
        var main = ps.main;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.35f), new Color(1f, 1f, 0.85f));
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = 0.22f;

        var glowScript = root.AddComponent<TrophyGlow>();
        glowScript.spin = model.transform;
        glowScript.pearl = pearl;
        glowScript.glow = light;
        return Save(root, "Trophy");
    }

    static GameObject MakeDiveStation()
    {
        var root = new GameObject("DiveStation");
        GameObject model = PolishAssets.InstantiateModel("DiveStation", root.transform);
        model.name = "Model";
        Transform button = PolishAssets.Find(model.transform, "Button");
        PolishAssets.TurnToFront(model.transform, button, Vector3.forward);  // button on the front (+Z)
        var pulse = root.AddComponent<ButtonPulse>();
        pulse.button = button.GetComponent<Renderer>();
        return Save(root, "DiveStation");
    }

    static GameObject Save(GameObject root, string name)
    {
        GameObject p = PrefabUtility.SaveAsPrefabAsset(root, $"{PolishAssets.PrefabDir}/{name}.prefab");
        Object.DestroyImmediate(root);
        return p;
    }

    // =========================================================== 3. Success group
    static void PlaceSuccess(Transform group, GameObject trophyPrefab, GameObject divePrefab, StringBuilder log)
    {
        bool wasActive = group.gameObject.activeSelf;
        Undo.RecordObject(group.gameObject, "Success group");
        group.gameObject.SetActive(true);          // renderer bounds need active objects
        Physics.SyncTransforms();                  // raycasts in the editor see the current positions

        // Where: between the boat bins and the boat teleport zone, on the deck.
        var bins = new List<Transform>();
        foreach (string n in new[] { "Boat_Bin_Plastic", "Boat_Bin_Glass", "Boat_Bin_Metal" })
        {
            Transform t = FindInScene(n);
            if (t != null) bins.Add(t);
        }
        Transform zone = FindInScene("ZoneTeleport_Boat");
        Vector3 binsC = group.position;
        if (bins.Count > 0) { binsC = Vector3.zero; foreach (Transform t in bins) binsC += t.position; binsC /= bins.Count; }
        Vector3 dir = zone != null ? zone.position - binsC : -group.forward;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        dir.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        float deckY = zone != null ? zone.position.y : binsC.y - 0.3f;
        Vector3 trophyPos = Deck(binsC + dir * 0.9f, deckY);
        Vector3 divePos = Deck(binsC + dir * 0.9f + side * 1.1f, deckY);
        float parentScale = Mathf.Max(group.lossyScale.x, 1e-4f);

        // ---- Trophy instead of the green ball ----
        Transform oldTrophy = PolishAssets.Find(group, "Trophy");
        if (oldTrophy != null) Undo.DestroyObjectImmediate(oldTrophy.gameObject);
        var trophy = (GameObject)PrefabUtility.InstantiatePrefab(trophyPrefab, group);
        Undo.RegisterCreatedObjectUndo(trophy, "Trophy");
        trophy.transform.SetPositionAndRotation(trophyPos, Quaternion.LookRotation(dir));
        trophy.transform.localScale = Vector3.one / parentScale;
        PolishAssets.FitOnPoint(trophy.transform, 0.8f, trophyPos);
        PrefabUtility.RecordPrefabInstancePropertyModifications(trophy.transform);

        Transform ball = PolishAssets.Find(group, "AssemblageOK");
        if (ball != null)
        {
            foreach (AssemblyStatus status in Object.FindObjectsByType<AssemblyStatus>(FindObjectsInactive.Include))
            {
                var so = new SerializedObject(status);
                SerializedProperty ind = so.FindProperty("successIndicator");
                if (ind.objectReferenceValue == ball.gameObject) { ind.objectReferenceValue = trophy; so.ApplyModifiedProperties(); }
            }
            Undo.DestroyObjectImmediate(ball.gameObject);
            log.AppendLine("  - green ball AssemblageOK replaced by the Trophy (coral & shell, light, gold particles).");
        }

        // ---- Dive station instead of the cylinder (same DiveButton object, so the scripts stay) ----
        Transform dive = PolishAssets.Find(group, "DiveButton");
        if (dive != null)
        {
            Transform oldStation = PolishAssets.Find(dive, "DiveStation");
            if (oldStation != null) Undo.DestroyObjectImmediate(oldStation.gameObject);
            Transform oldLabel = PolishAssets.Find(dive, "Label_Plonger");
            if (oldLabel != null) Undo.DestroyObjectImmediate(oldLabel.gameObject);
            foreach (Component c in dive.GetComponents<Component>())
                if (c is MeshRenderer || c is MeshFilter || c is Collider) Undo.DestroyObjectImmediate(c);

            Undo.RecordObject(dive, "Dive station");
            dive.SetPositionAndRotation(divePos, Quaternion.LookRotation(dir));
            dive.localScale = Vector3.one / parentScale;   // 1 = real size (metres)

            var station = (GameObject)PrefabUtility.InstantiatePrefab(divePrefab, dive);
            Undo.RegisterCreatedObjectUndo(station, "Dive station");
            PolishAssets.FitOnPoint(station.transform, 1.5f, divePos);
            PrefabUtility.RecordPrefabInstancePropertyModifications(station.transform);

            // One box around the whole station: pointing at it or touching it presses the button.
            Bounds lb = LocalBounds(dive, station);
            var box = Undo.AddComponent<BoxCollider>(dive.gameObject);
            box.center = lb.center;
            box.size = lb.size;
            if (dive.TryGetComponent(out XRSimpleInteractable simple))
            {
                var so = new SerializedObject(simple);
                so.FindProperty("m_Colliders").ClearArray();   // empty = takes the colliders it finds (the new box)
                so.ApplyModifiedProperties();
            }

            AddLabel(dive, station, dir);
            log.AppendLine("  - Dive cylinder replaced by the DiveStation (diving helmet on a stand, glowing red button, PLONGER).");
        }

        group.gameObject.SetActive(wasActive);
    }

    /// <summary>The deck height under p: highest solid collider near the teleport zone height, else that height.</summary>
    static Vector3 Deck(Vector3 p, float deckY)
    {
        float best = deckY;
        bool found = false;
        foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(p.x, deckY + 3f, p.z), Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.rigidbody != null) continue;                                   // trash, detector
            if (hit.point.y < deckY - 0.6f || hit.point.y > deckY + 1f) continue;
            if (!found || hit.point.y > best) { best = hit.point.y; found = true; }
        }
        return new Vector3(p.x, best, p.z);
    }

    /// <summary>"PLONGER" above the helmet, a copy of a bin label (same font and size), facing the player.</summary>
    static void AddLabel(Transform dive, GameObject station, Vector3 dir)
    {
        TextMeshPro source = null;
        Transform bin = FindInScene("Bin_Plastic");
        if (bin != null) source = bin.GetComponentInChildren<TextMeshPro>(true);
        if (source == null) return;
        GameObject label = Object.Instantiate(source.gameObject, dive);
        Undo.RegisterCreatedObjectUndo(label, "Label");
        label.name = "Label_Plonger";
        label.SetActive(true);
        var tmp = label.GetComponent<TextMeshPro>();
        tmp.text = "PLONGER";
        tmp.color = Color.white;
        Bounds b = PolishAssets.Bounds(station);
        label.transform.SetPositionAndRotation(new Vector3(b.center.x, b.max.y + 0.15f, b.center.z),
                                               Quaternion.LookRotation(-dir));   // TextMeshPro is read from its -Z side
        label.transform.localScale = source.transform.lossyScale / Mathf.Max(dive.lossyScale.x, 1e-4f);
    }

    /// <summary>Bounds of the meshes of `go`, in the local space of `space`.</summary>
    static Bounds LocalBounds(Transform space, GameObject go)
    {
        bool any = false;
        var lb = new Bounds();
        foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                Vector3 p = space.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (!any) { lb = new Bounds(p, Vector3.zero); any = true; } else lb.Encapsulate(p);
            }
        }
        return lb;
    }

    // =========================================================== 4. Scan
    static void Scan(StringBuilder log)
    {
        var hidden = new List<string>();
        var helpers = new List<string>();
        var defaults = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && PolishAssets.IsPrimitive(mf.sharedMesh))
                {
                    string what = $"{Path(r.transform)} ({mf.sharedMesh.name})";
                    if (r.enabled)
                    {
                        Undo.RecordObject(r, "Hide primitive");
                        r.enabled = false;
                        hidden.Add(what);
                    }
                    else helpers.Add(what);
                    continue;
                }
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.GetComponent<TMP_Text>() != null) continue;
                foreach (Material m in r.sharedMaterials)
                    if (PolishAssets.IsDefaultMaterial(m)) { defaults.Add(Path(r.transform)); break; }
            }
        log.AppendLine($"  - primitives that were VISIBLE, now hidden: {hidden.Count}" + (hidden.Count > 0 ? "\n      " + string.Join("\n      ", hidden) : ""));
        log.AppendLine($"  - invisible helpers kept (renderer off, collider still works): {helpers.Count}" + (helpers.Count > 0 ? "\n      " + string.Join("\n      ", helpers) : ""));
        log.AppendLine($"  - visible objects with Unity's default material: {defaults.Count}" + (defaults.Count > 0 ? "\n      " + string.Join("\n      ", defaults) : ""));
    }

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

    /// <summary>Finds an object by name anywhere in the open scene, also when it is switched off.</summary>
    public static Transform FindInScene(string name)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
        return null;
    }
}
