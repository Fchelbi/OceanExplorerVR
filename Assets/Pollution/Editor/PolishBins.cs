using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Polish bins, trash and sparkles), for Pollution_Demo.
///   1. Bins: the 3 beach bins and the 3 boat bins get the Blender RecycleBin (same size and color as before):
///      a lid that opens (BinLid), the recycling symbol, and a white icon (bottle / wine glass / can) next to
///      the PLASTIQUE / VERRE / METAL label. Beach bins: the lid opens when trash comes near, sparkles on a good
///      sort, shakes on a wrong one. Boat bins (sockets): the lid stays open. The old BinModel is switched off.
///   2. Trash: 4 new prefabs (Assets/Pollution/Prefabs), copies of the trash prefabs with a new Blender model:
///      Trash_Metal_Crushed (crushed can), Trash_Plastic_Bag (plastic bag), Trash_Plastic_Cup (cup + straw),
///      Trash_Glass_Jar (glass jar). Same tag, interaction layer, Rigidbody and grab settings as their type.
///      They are added to the TrashSpawner list.
///   3. Sparkles: the shared Sparkles object is added to the scene if missing.
/// Run it again to rebuild. Undo (scene part) with Cmd + Z.
/// </summary>
public static class PolishBins
{
    const string TrashDir = "Assets/Pollution/Prefabs";

    [MenuItem("Tools/Ocean Explorer/Polish bins, trash and sparkles")]
    static void Run()
    {
        if (GameObject.Find("Gameplay") == null) { Debug.LogError("PolishBins: open Pollution_Demo first."); return; }
        PolishAssets.Setup();
        PolishAssets.EnsureSparkles();
        Undo.SetCurrentGroupName("Polish bins and trash");
        var log = new StringBuilder("PolishBins:\n");

        // ---------- 1. Bins ----------
        var bins = new (string name, string type, bool beach)[]
        {
            ("Bin_Plastic", "Plastic", true), ("Bin_Glass", "Glass", true), ("Bin_Metal", "Metal", true),
            ("Boat_Bin_Plastic", "Plastic", false), ("Boat_Bin_Glass", "Glass", false), ("Boat_Bin_Metal", "Metal", false),
        };
        foreach (var b in bins)
        {
            Transform bin = RemovePlaceholders.FindInScene(b.name);
            if (bin == null) { log.AppendLine($"  - {b.name}: not found, skipped."); continue; }
            log.AppendLine("  - " + Bin(bin, b.type, b.beach));
        }

        // ---------- 2. Trash ----------
        var made = new List<GameObject>
        {
            Trash("Trash_Metal", "Trash_Metal_Crushed", "Trash_CrushedCan", true, 0.9f),
            Trash("Trash_Plastic", "Trash_Plastic_Bag", "Trash_Bag", true, 1.3f),
            Trash("Trash_Plastic", "Trash_Plastic_Cup", "Trash_Cup", false, 0.9f),
            Trash("Trash_Glass", "Trash_Glass_Jar", "Trash_Jar", false, 0.8f),
        };
        made.RemoveAll(g => g == null);
        log.AppendLine($"  - {made.Count} new trash prefabs in {TrashDir}: " + string.Join(", ", made.ConvertAll(g => g.name)));

        TrashSpawner spawner = Object.FindAnyObjectByType<TrashSpawner>(FindObjectsInactive.Include);
        if (spawner != null)
        {
            var so = new SerializedObject(spawner);
            SerializedProperty list = so.FindProperty("trashPrefabs");
            var have = new HashSet<Object>();
            for (int i = 0; i < list.arraySize; i++) have.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
            int added = 0;
            foreach (GameObject g in made)
            {
                if (have.Contains(g)) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = g;
                added++;
            }
            so.ApplyModifiedProperties();
            log.AppendLine($"  - TrashSpawner: {added} prefabs added, {list.arraySize} kinds of trash now.");
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log(log.Append("Save the scene with Cmd + S.").ToString());
    }

    // =========================================================== 1. One bin
    static string Bin(Transform bin, string type, bool beach)
    {
        // The old Blender bin (BinModel_...) and its label.
        Transform old = null;
        foreach (Transform t in bin.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("BinModel")) { old = t; break; }
        if (old == null) return $"{bin.name}: no BinModel child, skipped.";
        TextMeshPro label = bin.GetComponentInChildren<TextMeshPro>(true);

        // Remove what an earlier run made.
        foreach (string n in new[] { "RecycleBin", "Icon" })
        {
            Transform prev = PolishAssets.Find(bin, n);
            if (prev != null) Undo.DestroyObjectImmediate(prev.gameObject);
        }

        Undo.RecordObject(old.gameObject, "Old bin");
        old.gameObject.SetActive(true);                     // to measure it
        var oldRenderer = old.GetComponent<Renderer>();
        Bounds ob = PolishAssets.Bounds(old.gameObject);
        Material color = BinColor(oldRenderer);
        Vector3 front = label != null ? label.transform.position - ob.center : bin.forward;
        front.y = 0f;
        front = front.sqrMagnitude > 1e-6f ? front.normalized : Vector3.forward;

        // New model, same place, same height, same color.
        GameObject model = PolishAssets.InstantiateModel("RecycleBin", bin);
        Undo.RegisterCreatedObjectUndo(model, "Recycle bin");
        PolishAssets.TurnToFront(model.transform, PolishAssets.Find(model.transform, "Symbol"), front);
        PolishAssets.FitOnPoint(model.transform, ob.size.y, new Vector3(ob.center.x, ob.min.y, ob.center.z));
        Material main = PolishAssets.Mat("PL_BinMain");
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>())
        {
            Material[] list = r.sharedMaterials;
            for (int i = 0; i < list.Length; i++) if (list[i] == main) list[i] = color;
            r.sharedMaterials = list;
            r.shadowCastingMode = beach ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
        old.gameObject.SetActive(false);

        // Label on the front + icon next to it.
        if (label != null) PlaceLabelAndIcon(bin, model, label, type, front);

        // The lid.
        BinLid lid = bin.GetComponent<BinLid>();
        if (lid == null) lid = Undo.AddComponent<BinLid>(bin.gameObject); else Undo.RecordObject(lid, "Bin lid");
        lid.lid = PolishAssets.Find(model.transform, "Lid");
        lid.frontLocal = bin.InverseTransformDirection(front).normalized;
        lid.alwaysOpen = !beach;
        lid.sparkleColor = color.HasProperty("_BaseColor") ? color.GetColor("_BaseColor") : color.color;
        return $"{bin.name}: RecycleBin with lid ({(beach ? "opens when trash comes near, sparkles on a good sort" : "always open, socket bin")}), symbol, {type} icon.";
    }

    static Material BinColor(Renderer r)
    {
        if (r == null) return PolishAssets.Mat("PL_BinMain");
        foreach (Material m in r.sharedMaterials)
            if (m != null && m.name.Contains("BinModel")) return m;
        return r.sharedMaterials.Length > 0 && r.sharedMaterials[0] != null ? r.sharedMaterials[0] : PolishAssets.Mat("PL_BinMain");
    }

    /// <summary>Puts the text on the front of the new bin, with the icon on its left; shrinks the text if both do not fit.</summary>
    internal static void PlaceLabelAndIcon(Transform bin, GameObject model, TextMeshPro label, string type, Vector3 front)
    {
        Transform spot = PolishAssets.Find(model.transform, "LabelSpot");
        Transform lt = label.transform;
        Vector3 lossy = lt.lossyScale;
        Undo.SetTransformParent(lt, bin, "Label");
        Undo.RecordObject(lt, "Label");
        lt.rotation = Quaternion.LookRotation(-front);            // TextMeshPro is read from its -Z side
        lt.localScale = lossy / Mathf.Max(bin.lossyScale.x, 1e-4f);
        lt.position = (spot != null ? spot.position : lt.position) + front * 0.004f;

        Bounds mb = PolishAssets.Bounds(model);
        Vector3 viewerRight = Vector3.Cross(Vector3.up, -front);   // the right of a player who faces the bin
        float width = (Mathf.Abs(viewerRight.x) * mb.size.x + Mathf.Abs(viewerRight.z) * mb.size.z) * 0.78f;
        float iconH = mb.size.y * 0.12f, iconW = iconH * 0.6f, gap = iconH * 0.25f;

        label.ForceMeshUpdate();
        Bounds tb = label.textBounds;
        float textW = tb.size.x * lt.lossyScale.x;
        float need = textW + gap + iconW;
        if (need > width && need > 1e-4f)
        {
            float s = (width - gap - iconW) / Mathf.Max(textW, 1e-4f);
            lt.localScale *= Mathf.Clamp(s, 0.3f, 1f);
            label.ForceMeshUpdate();
            tb = label.textBounds;
            textW = tb.size.x * lt.lossyScale.x;
            need = textW + gap + iconW;
        }
        Vector3 textCenter = lt.TransformPoint(tb.center);
        Vector3 left = textCenter - viewerRight * (need / 2f);
        lt.position += left + viewerRight * (iconW + gap + textW / 2f) - textCenter;

        GameObject icon = PolishAssets.InstantiateModel("Icon_" + type, bin);
        Undo.RegisterCreatedObjectUndo(icon, "Icon");
        icon.name = "Icon";
        icon.transform.rotation = model.transform.rotation;        // made facing the same way as the bin
        Vector3 iconCenter = left + viewerRight * (iconW / 2f);
        PolishAssets.FitOnPoint(icon.transform, iconH, iconCenter - Vector3.up * (iconH / 2f));
        icon.transform.position += front * 0.008f;
        foreach (Renderer r in icon.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // =========================================================== 2. Trash
    /// <summary>Copy of the trash prefab `from` with the Blender model `model`, sized like the original (x sizeFactor).</summary>
    static GameObject Trash(string from, string name, string model, bool lieFlat, float sizeFactor) =>
        Trash(from, name, parent => PolishAssets.InstantiateModel(model, parent), lieFlat, sizeFactor);

    /// <summary>Same, with a model made by `make` (used by SeaAssets for the fishing net).</summary>
    internal static GameObject Trash(string from, string name, System.Func<Transform, GameObject> make, bool lieFlat, float sizeFactor)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{TrashDir}/{from}.prefab");
        if (src == null) { Debug.LogError($"PolishBins: {from}.prefab missing."); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = name;
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        // Keep the root (tag, Rigidbody, XR Grab Interactable) and the GripPose; remove the old model and shapes.
        var children = new List<GameObject>();
        foreach (Transform c in go.transform) if (c.name != "GripPose") children.Add(c.gameObject);
        float oldSize = 0f;                                // size of the old model (bottle / can), not of the hidden root cube
        foreach (GameObject c in children) oldSize = Mathf.Max(oldSize, MaxSize(PolishAssets.LocalBounds(go.transform, c)));
        foreach (GameObject c in children) Object.DestroyImmediate(c);
        foreach (Component c in go.GetComponents<Component>())
            if (c is MeshRenderer || c is Collider) Object.DestroyImmediate(c);
        if (go.TryGetComponent(out MeshFilter mf)) Object.DestroyImmediate(mf);

        GameObject m = make(go.transform);
        m.name = "Model";
        float newSize = MaxSize(PolishAssets.LocalBounds(go.transform, m));
        if (oldSize > 1e-4f && newSize > 1e-4f) m.transform.localScale *= oldSize * sizeFactor / newSize;

        Bounds b = PolishAssets.LocalBounds(go.transform, m);
        var box = go.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = Vector3.Max(b.size, Vector3.one * 0.02f);
        Transform grip = go.transform.Find("GripPose");
        if (grip != null) grip.localPosition = b.center;
        if (lieFlat) go.AddComponent<LieFlat>();
        if (go.TryGetComponent(out XRGrabInteractable grab))
        {
            var so = new SerializedObject(grab);
            so.FindProperty("m_Colliders").ClearArray();       // empty = takes the new box collider
            so.ApplyModifiedProperties();
        }

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{TrashDir}/{name}.prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    static float MaxSize(Bounds b) => Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
}
