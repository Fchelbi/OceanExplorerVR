using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Shared editor helpers for the guided scenario (Assets/Pollution/Guide):
///   - materials GD_... (marker yellow, transparent pulse ring, glowing teleport cyan, net, floats);
///   - import settings of the Blender models of Guide/Models (Y up, flat normals, materials remapped by name);
///   - the "Guide" root object of the scene, where the setup tools put their objects;
///   - loading the voice lines and sounds of Assets/Pollution/Audio.
/// </summary>
public static class GuideAssets
{
    public const string Dir = "Assets/Pollution/Guide";
    public const string ModelDir = Dir + "/Models", MatDir = Dir + "/Materials", PrefabDir = Dir + "/Prefabs";

    public static void Setup()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);
        Material marker = Lit("GD_Marker", new Color(1f, 0.82f, 0.1f), new Color(0.9f, 0.6f, 0.05f), 0.5f);
        Material ring = Unlit("GD_MarkerRing", new Color(1f, 0.9f, 0.3f, 0.85f), true);
        Material teleport = Unlit("GD_Teleport", new Color(0.3f, 0.95f, 1f), false);
        Material net = Lit("GD_Net", new Color(0.15f, 0.45f, 0.4f), Color.black, 0.2f);
        Material floats = Lit("GD_Float", new Color(1f, 0.45f, 0.1f), Color.black, 0.4f);
        AssetDatabase.SaveAssets();

        foreach (string path in Directory.GetFiles(ModelDir, "*.fbx"))
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(path.Replace('\\', '/'));
            imp.bakeAxisConversion = true;
            imp.preserveHierarchy = true;
            imp.importNormals = ModelImporterNormals.Import;
            imp.addCollider = false;
            imp.isReadable = false;
            imp.importAnimation = false;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (Material m in new[] { marker, ring, teleport, net, floats })
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), m);
            imp.SaveAndReimport();
        }
    }

    static Material Lit(string name, Color c, Color glow, float smooth)
    {
        Material m = Load(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", glow);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>URP Unlit = always bright (it "glows" without a light). Transparent = alpha can fade.</summary>
    static Material Unlit(string name, Color c, bool transparent)
    {
        Material m = Load(name, "Universal Render Pipeline/Unlit");
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Surface", transparent ? 1f : 0f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", transparent ? (float)BlendMode.SrcAlpha : (float)BlendMode.One);
        m.SetFloat("_DstBlend", transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
        m.SetFloat("_ZWrite", transparent ? 0f : 1f);
        m.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
        if (transparent) m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); else m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = transparent ? (int)RenderQueue.Transparent : -1;
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Load(string name, string shader)
    {
        string path = $"{MatDir}/{name}.mat";
        Shader sh = Shader.Find(shader);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        return m;
    }

    public static GameObject InstantiateModel(string model, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{model}.fbx");
        if (asset == null) { Debug.LogError($"Guide: model {model}.fbx missing in {ModelDir}."); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = model;
        if (parent != null) go.transform.SetParent(parent, false);
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    /// <summary>Voice line or sound of Assets/Pollution/Audio (Voice or SFX folder).</summary>
    public static AudioClip Clip(string name)
    {
        foreach (string folder in new[] { "Voice", "SFX" })
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Pollution/Audio/{folder}/{name}.wav");
            if (c != null) return c;
        }
        Debug.LogWarning($"Guide: sound {name}.wav not found in Assets/Pollution/Audio.");
        return null;
    }

    /// <summary>The "Guide" root of the scene (created if missing). Each setup tool puts its objects in it.</summary>
    public static Transform Root()
    {
        foreach (GameObject g in SceneManager.GetActiveScene().GetRootGameObjects())
            if (g.name == "Guide") return g.transform;
        var root = new GameObject("Guide");
        Undo.RegisterCreatedObjectUndo(root, "Guide");
        return root.transform;
    }

    /// <summary>Deletes the child `name` of the Guide root (to rebuild it).</summary>
    public static void Remove(string name)
    {
        Transform old = Root().Find(name);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
    }
}
