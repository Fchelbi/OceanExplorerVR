using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Editor tools (menu Tools > Ocean Explorer > Optimize for Quest) for the Pollution_Demo scene.
/// Only MY files are created or changed (Assets/Pollution/Settings); the shared team settings
/// (Assets/Settings, ProjectSettings) are only READ.
///   1 - URP + Volume : my copy of Mobile_RPAsset with the course settings, used only in this scene
///                      (ScenePipelineOverride), and my copy of the Volume profile without the costly effects.
///   2 - Lighting     : my Lighting Settings (baked, Subtractive), the sun in Mixed mode, Static flags,
///                      Generate Lightmap UVs on the models of the static objects.
///   3 - Bake         : bakes the lightmaps.
/// Undo with Cmd + Z (steps 1 and 2).
/// </summary>
public static class OptimizeForQuest
{
    const string Folder = "Assets/Pollution/Settings";
    const string MyPipeline = Folder + "/Pollution_Quest_RPAsset.asset";
    const string MyVolume = Folder + "/PollutionDemo_Volume.asset";
    const string MyLighting = Folder + "/PollutionDemo_Lighting.lighting";
    const string SharedMobilePipeline = "Assets/Settings/Mobile_RPAsset.asset";

    // =====================================================================================
    // 0 - Back to the original settings (to measure BEFORE). Steps 1 + 2 put the optimized ones back.
    // =====================================================================================
    const string OriginalVolume = "Assets/Settings/SampleSceneProfile.asset";
    const string OriginalLighting = "Assets/Pollution/Environment/Beach - resort/Scenes/Beach - resortSettings.lighting";
    const string OriginalLightingData = "Assets/Pollution/Environment/Beach - resort/Scenes/Beach - resort/LightingData.asset";

    [MenuItem("Tools/Ocean Explorer/Optimize for Quest/0 - Back to ORIGINAL settings (for BEFORE)")]
    static void Step0()
    {
        Undo.SetCurrentGroupName("Original settings");

        // URP: switch my override off -> the scene uses the shared URP asset of the quality level.
        GameObject holder = GameObject.Find("QuestPipeline");
        if (holder != null) { Undo.RecordObject(holder, "Original"); holder.SetActive(false); }

        // Volume: the shared profile with Bloom, Vignette, Motion Blur.
        Volume volume = Object.FindAnyObjectByType<Volume>(FindObjectsInactive.Include);
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(OriginalVolume);
        if (volume != null && profile != null) { Undo.RecordObject(volume, "Original"); volume.sharedProfile = profile; }

        // Lighting: the Beach-resort settings and their lighting data, sun in Realtime.
        var lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(OriginalLighting);
        if (lighting != null) Lightmapping.lightingSettings = lighting;
        var data = AssetDatabase.LoadAssetAtPath<LightingDataAsset>(OriginalLightingData);
        if (data != null) Lightmapping.lightingDataAsset = data;
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            if (l.type == LightType.Directional) { Undo.RecordObject(l, "Original"); l.lightmapBakeType = LightmapBakeType.Realtime; }

        // Static flags: none (the objects were not static before step 2).
        int n = 0;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.gameObject.scene.IsValid() && GameObjectUtility.GetStaticEditorFlags(t.gameObject) != 0)
            {
                Undo.RecordObject(t.gameObject, "Original");
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                n++;
            }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log($"Optimize 0: ORIGINAL settings (shared URP asset, {OriginalVolume}, Beach-resort lighting, sun Realtime, " +
                  $"{n} objects no longer static). Save (Cmd + S), Play, measure BEFORE. Then run steps 1, 2, 3.");
    }

    // =====================================================================================
    // 1 - URP asset + Volume
    // =====================================================================================
    [MenuItem("Tools/Ocean Explorer/Optimize for Quest/1 - URP asset + Volume")]
    static void Step1()
    {
        Directory.CreateDirectory(Folder);

        // ---- My URP asset: a copy of the shared Mobile one (the Quest quality level) ----
        if (!File.Exists(MyPipeline) && !AssetDatabase.CopyAsset(SharedMobilePipeline, MyPipeline))
        { Debug.LogError("Optimize: could not copy " + SharedMobilePipeline); return; }
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(MyPipeline);
        var so = new SerializedObject(urp);
        Set(so, "m_MainLightRenderingMode", 1);          // Main Light: Per Pixel
        Set(so, "m_MainLightShadowsSupported", 1);       //   + shadows
        Set(so, "m_MainLightShadowmapResolution", 2048); // Shadow Resolution 2048
        Set(so, "m_AdditionalLightsRenderingMode", 1);   // Additional Lights: Per Pixel
        Set(so, "m_AdditionalLightsPerObjectLimit", 4);  //   limit 4
        Set(so, "m_AdditionalLightShadowsSupported", 0); //   without shadows
        Set(so, "m_ShadowDistance", 50f);                // Shadow Distance 50
        Set(so, "m_ShadowCascadeCount", 2);              // Cascades 2
        Set(so, "m_SoftShadowsSupported", 0);            // Soft Shadows off
        Set(so, "m_MSAA", 4);                            // MSAA 4x
        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(urp);

        // ---- My Volume profile: a copy of the shared one, only Color Adjustments + Tonemapping Neutral ----
        Volume volume = Object.FindAnyObjectByType<Volume>(FindObjectsInactive.Include);
        if (volume == null) { Debug.LogError("Optimize: no Global Volume in the scene."); return; }
        if (!File.Exists(MyVolume))
        {
            string source = volume.sharedProfile != null ? AssetDatabase.GetAssetPath(volume.sharedProfile) : null;
            if (string.IsNullOrEmpty(source) || !AssetDatabase.CopyAsset(source, MyVolume))
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<VolumeProfile>(), MyVolume);
        }
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(MyVolume);
        var removed = new List<string>();
        for (int i = profile.components.Count - 1; i >= 0; i--)
        {
            VolumeComponent c = profile.components[i];
            if (c is ColorAdjustments || c is Tonemapping) continue;
            removed.Add(c.GetType().Name);
            profile.components.RemoveAt(i);
            Object.DestroyImmediate(c, true);                // also remove it from the asset file
        }
        if (!profile.TryGet(out Tonemapping tone)) { tone = profile.Add<Tonemapping>(); AssetDatabase.AddObjectToAsset(tone, profile); }
        tone.active = true;
        tone.mode.Override(TonemappingMode.Neutral);
        if (!profile.TryGet(out ColorAdjustments adjust)) { adjust = profile.Add<ColorAdjustments>(); AssetDatabase.AddObjectToAsset(adjust, profile); }
        adjust.active = true;
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        Undo.RecordObject(volume, "Use my Volume profile");
        volume.sharedProfile = profile;

        // ---- Use my URP asset in this scene only ----
        GameObject holder = null;   // also finds it when step 0 switched it off
        foreach (var o in Object.FindObjectsByType<ScenePipelineOverride>(FindObjectsInactive.Include)) holder = o.gameObject;
        if (holder == null) { holder = new GameObject("QuestPipeline"); Undo.RegisterCreatedObjectUndo(holder, "Quest pipeline"); }
        Undo.RecordObject(holder, "Quest pipeline");
        holder.SetActive(true);
        var over = holder.GetComponent<ScenePipelineOverride>();
        if (over == null) over = Undo.AddComponent<ScenePipelineOverride>(holder);
        Undo.RecordObject(over, "Quest pipeline");
        over.pipeline = urp;

        // ---- Camera: MSAA allowed, no TAA ----
        Camera cam = Camera.main;
        if (cam != null)
        {
            Undo.RecordObject(cam, "Camera MSAA");
            cam.allowMSAA = true;
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (data != null && data.antialiasing == AntialiasingMode.TemporalAntiAliasing)
            {
                Undo.RecordObject(data, "No TAA");
                data.antialiasing = AntialiasingMode.None;
            }
        }

        Debug.Log($"Optimize 1: {MyPipeline} (MSAA 4x, shadows 2048 / 50 m / 2 cascades, soft shadows off, " +
                  $"4 per-pixel additional lights without shadows), used only in this scene by QuestPipeline. " +
                  $"Volume {MyVolume}: removed [{string.Join(", ", removed)}], kept Color Adjustments + Tonemapping Neutral.");
    }

    // =====================================================================================
    // 2 - Lighting settings, Mixed sun, Static flags, Lightmap UVs
    // =====================================================================================
    [MenuItem("Tools/Ocean Explorer/Optimize for Quest/2 - Lighting + Static + Lightmap UVs")]
    static void Step2()
    {
        Directory.CreateDirectory(Folder);

        // ---- My Lighting Settings asset ----
        var lighting = AssetDatabase.LoadAssetAtPath<LightingSettings>(MyLighting);
        if (lighting == null) { lighting = new LightingSettings { name = "PollutionDemo_Lighting" }; AssetDatabase.CreateAsset(lighting, MyLighting); }
        lighting.realtimeGI = false;                                    // Realtime GI off
        lighting.bakedGI = true;                                        // Baked GI on
        lighting.mixedBakeMode = MixedLightingMode.Subtractive;         // Subtractive
        lighting.lightmapResolution = 30;                               // 30 texels per unit
        lighting.lightmapCompression = LightmapCompression.NormalQuality; // Normal compression
        lighting.ao = false;                                            // Ambient Occlusion off
        lighting.directionalityMode = LightmapsMode.NonDirectional;     // Non-Directional
        EditorUtility.SetDirty(lighting);
        AssetDatabase.SaveAssets();
        Lightmapping.lightingSettings = lighting;

        // ---- The sun must be Mixed for Subtractive ----
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            if (l.type == LightType.Directional)
            {
                Undo.RecordObject(l, "Sun Mixed");
                l.lightmapBakeType = LightmapBakeType.Mixed;
            }

        // ---- Static flags ----
        const StaticEditorFlags all = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic |
                                      StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic |
                                      StaticEditorFlags.ReflectionProbeStatic;
        // Corals change size and color at runtime (ReefHealth): baked light yes, static batching NO
        // (a batched mesh cannot be resized).
        const StaticEditorFlags noBatching = all & ~StaticEditorFlags.BatchingStatic;

        int count = 0;
        var models = new HashSet<string>();
        foreach (string root in new[] { "Geometry", "Gameplay", "ship-wreck" })
        {
            GameObject go = GameObject.Find(root);
            if (go != null) count += MarkStatic(go.transform, all, models);
        }
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.parent == null && t.name.StartsWith("OceanLife")) count += MarkStatic(t, noBatching, models);

        // The sea: static for batching, but no baked light on a transparent moving surface.
        GameObject water = GameObject.Find("water");
        if (water != null)
            foreach (Transform t in water.GetComponentsInChildren<Transform>(true))
            {
                Undo.RecordObject(t.gameObject, "Static water");
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, all & ~StaticEditorFlags.ContributeGI);
            }

        // ---- Generate Lightmap UVs on the models of the static objects (my folders only) ----
        var uvChanged = new List<string>();
        foreach (string path in models)
        {
            if (!path.StartsWith("Assets/Pollution/")) continue;
            if (AssetImporter.GetAtPath(path) is ModelImporter importer && !importer.generateSecondaryUV)
            {
                importer.generateSecondaryUV = true;
                importer.SaveAndReimport();
                uvChanged.Add(Path.GetFileName(path));
            }
        }

        Debug.Log($"Optimize 2: Lighting {MyLighting} (Realtime GI off, Baked GI, Subtractive, 30 texels, Normal compression, " +
                  $"AO off, Non-Directional), sun = Mixed, {count} objects Static (corals without static batching), " +
                  $"Generate Lightmap UVs on {uvChanged.Count} models: {string.Join(", ", uvChanged)}. Now run step 3 (Bake).");
    }

    /// <summary>Marks a hierarchy Static, except what moves or changes at runtime. Collects the model files used.</summary>
    static int MarkStatic(Transform root, StaticEditorFlags flags, HashSet<string> models)
    {
        int n = 0;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            GameObject go = t.gameObject;
            if (IsDynamic(t)) continue;
            Undo.RecordObject(go, "Static");
            GameObjectUtility.SetStaticEditorFlags(go, flags);
            n++;
            if (go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
            {
                string path = AssetDatabase.GetAssetPath(mf.sharedMesh);
                if (!string.IsNullOrEmpty(path)) models.Add(path);
            }
        }
        return n;
    }

    /// <summary>Things that must NOT be static: player rig, trash, physics, animations, texts, interactions, the success group.</summary>
    static bool IsDynamic(Transform t)
    {
        for (Transform p = t; p != null; p = p.parent)
        {
            if (p.name.StartsWith("XR Origin") || p.name == "SuccessGroup" || p.name.StartsWith("Trash_")) return true;
            if (p.GetComponent<Rigidbody>() != null || p.GetComponent<Animator>() != null) return true;
        }
        foreach (Component c in t.GetComponents<Component>())
        {
            if (c == null) continue;
            string type = c.GetType().Name;
            if (type.Contains("TextMeshPro") || type.Contains("Interactable") || type.Contains("Interactor") ||
                type.Contains("TeleportationArea")) return true;
        }
        return false;
    }

    // =====================================================================================
    // 3 - Bake
    // =====================================================================================
    [MenuItem("Tools/Ocean Explorer/Optimize for Quest/3 - Bake lighting")]
    static void Step3()
    {
        Lightmapping.bakeCompleted -= OnBaked;
        Lightmapping.bakeCompleted += OnBaked;
        if (Lightmapping.BakeAsync()) Debug.Log("Optimize 3: baking... Do NOT press Play before 'bake done' (Play cancels the bake).");
        else Debug.LogError("Optimize 3: the bake could not start.");
    }

    static void OnBaked()
    {
        Lightmapping.bakeCompleted -= OnBaked;
        Debug.Log($"Optimize 3: bake done, {LightmapSettings.lightmaps.Length} lightmaps. Save the scene (Cmd + S), then Play + measure AFTER.");
    }

    static void Set(SerializedObject so, string name, float value)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p == null) { Debug.LogWarning("Optimize: property not found " + name); return; }
        if (p.propertyType == SerializedPropertyType.Float) p.floatValue = value;
        else if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0f;
        else p.intValue = (int)value;
    }
}
