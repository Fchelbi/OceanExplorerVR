using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Set up metal detector), for Pollution_Demo.
///   1. Materials (Detector/Materials): metal, black grip, yellow body, light (emissive).
///   2. Model import (Blender, Y up, flat normals, readable for the convex colliders).
///   3. Prefab Detector/Prefabs/MetalDetector: Rigidbody, convex Mesh Colliders, XR Grab Interactable
///      (Attach = grip), TrashDetector (senses at the head), DetectorDevice (stays in the hand, blinking light).
///   4. Scene: the old TrashDetector of the Left Controller is removed; the detector is put on the sand
///      near the bins; the trash spawner keeps away from it; the 2 voice lines are connected.
/// Run it again to rebuild. Undo (scene part) with Cmd + Z.
/// </summary>
public static class SetupDetector
{
    const string Dir = "Assets/Pollution/Detector";
    const string ModelPath = Dir + "/Models/MetalDetector.fbx";

    [MenuItem("Tools/Ocean Explorer/Set up metal detector")]
    static void Run()
    {
        GameObject gameplay = GameObject.Find("Gameplay");
        if (gameplay == null) { Debug.LogError("SetupDetector: open Pollution_Demo first."); return; }

        // ---------- 1. Materials ----------
        Directory.CreateDirectory(Dir + "/Materials");
        Directory.CreateDirectory(Dir + "/Prefabs");
        Material metal = Mat("DT_Metal", new Color(0.72f, 0.74f, 0.78f), 0.8f, 0.6f);
        Material gripMat = Mat("DT_Grip", new Color(0.07f, 0.07f, 0.08f), 0f, 0.3f);
        Material body = Mat("DT_Body", new Color(1f, 0.78f, 0.1f), 0f, 0.45f);
        Material light = Mat("DT_Light", new Color(0.05f, 0.35f, 0.1f), 0f, 0.8f);

        // ---------- 2. Model ----------
        var imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        imp.bakeAxisConversion = true;
        imp.preserveHierarchy = true;
        imp.importNormals = ModelImporterNormals.Import;
        imp.isReadable = true;                  // needed by the convex Mesh Colliders
        imp.addCollider = false;
        imp.importAnimation = false;
        imp.importCameras = false;
        imp.importLights = false;
        imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (Material m in new[] { metal, gripMat, body, light })
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), m);
        imp.SaveAndReimport();

        // ---------- 3. Prefab ----------
        var root = new GameObject("MetalDetector");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.transform.SetParent(root.transform, false);
        Transform head = Find(model.transform, "Head"), lightPart = Find(model.transform, "Light");

        // Turn it (around Y only) so the stick goes forward (+Z), like the hand's forward.
        Vector3 dir = head.position - root.transform.position; dir.y = 0f;
        model.transform.rotation = Quaternion.Euler(0f, Vector3.SignedAngle(dir, Vector3.forward, Vector3.up), 0f);

        var attach = new GameObject("Attach").transform;   // the grip = the model origin
        attach.SetParent(root.transform, false);

        foreach (string partName in new[] { "Grip", "Stick", "ControlBox", "Head" })
        {
            Transform p = Find(model.transform, partName);
            if (p == null) continue;
            var col = p.gameObject.AddComponent<MeshCollider>();
            col.convex = true;
        }

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 0.8f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var grab = root.AddComponent<XRGrabInteractable>();
        grab.attachTransform = attach;
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = false;

        var detector = root.AddComponent<TrashDetector>();
        detector.hand = head;                    // it senses at the round head
        var device = root.AddComponent<DetectorDevice>();
        device.detector = detector;
        device.lightRenderer = lightPart != null ? lightPart.GetComponent<Renderer>() : null;
        device.attachPoint = attach;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, Dir + "/Prefabs/MetalDetector.prefab");
        Object.DestroyImmediate(root);

        // ---------- 4. Scene ----------
        Undo.SetCurrentGroupName("Set up metal detector");
        foreach (TrashDetector old in Object.FindObjectsByType<TrashDetector>(FindObjectsInactive.Include))
        {
            if (old.GetComponent<DetectorDevice>() != null) continue;
            GameObject holder = old.gameObject;
            Undo.DestroyObjectImmediate(old);
            if (holder.TryGetComponent(out AudioSource src) && src.clip == null) Undo.DestroyObjectImmediate(src);   // its beep speaker
        }
        foreach (DetectorDevice oldDevice in Object.FindObjectsByType<DetectorDevice>(FindObjectsInactive.Include))
            Undo.DestroyObjectImmediate(oldDevice.gameObject);

        // On the sand, between the bins and the player start, a bit to the side.
        Vector3 bins = gameplay.transform.position;
        Vector3 player = Camera.main != null ? Camera.main.transform.position : bins + Vector3.back * 3f;
        Vector3 toPlayer = player - bins; toPlayer.y = 0f;
        toPlayer = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : Vector3.back;
        Vector3 side = Vector3.Cross(Vector3.up, toPlayer);
        Vector3 spot = bins + toPlayer * 1.8f + side * 0.9f;
        Physics.SyncTransforms();
        float ground = Physics.Raycast(spot + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point.y : bins.y;

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Metal detector");
        float yaw = Quaternion.LookRotation(side).eulerAngles.y;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(-37f, 0f, 0f);   // stick flat on the sand
        go.transform.position = new Vector3(spot.x, ground + 0.12f, spot.z);                       // falls the last cm

        // The trash spawner keeps away from it.
        foreach (TrashSpawner spawner in Object.FindObjectsByType<TrashSpawner>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(spawner);
            SerializedProperty names = so.FindProperty("keepOutNames");
            bool has = false;
            for (int i = 0; i < names.arraySize; i++) if (names.GetArrayElementAtIndex(i).stringValue == "Detector") has = true;
            if (!has)
            {
                names.InsertArrayElementAtIndex(names.arraySize);
                names.GetArrayElementAtIndex(names.arraySize - 1).stringValue = "Detector";
                so.ApplyModifiedProperties();
            }
        }

        // Voice lines.
        foreach (PollutionAudio audio in Object.FindObjectsByType<PollutionAudio>(FindObjectsInactive.Include))
        {
            Undo.RecordObject(audio, "Detector voices");
            audio.voiceTakeDetector = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Pollution/Audio/Voice/Voice_TakeDetector.wav");
            audio.voiceDetectorReady = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Pollution/Audio/Voice/Voice_DetectorReady.wav");
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        Debug.Log($"SetupDetector: MetalDetector prefab + on the sand at {go.transform.position}. Old hand detector removed, " +
                  "voice lines connected. Save with Cmd + S.");
    }

    static Material Mat(string name, Color color, float metallic, float smooth)
    {
        string path = $"{Dir}/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        m.EnableKeyword("_EMISSION");             // the light glows (kept in the Quest build)
        m.SetColor("_EmissionColor", Color.black);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        return m;
    }

    static Transform Find(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }
}
