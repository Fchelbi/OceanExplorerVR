using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shared editor helpers for the "no placeholder" polish (Assets/Pollution/Polish):
///   - Materials PL_... (URP Lit, flat colors like the Reef Kit), the sparkle texture and particle material;
///   - import settings of the Blender models of Polish/Models (Y up, flat normals, materials remapped by name);
///   - the Sparkles prefab: ONE particle system for all the sparkle bursts of the scene (1 draw call);
///   - small helpers to place models (find a part, turn a model to the front, fit it to a size).
/// Used by Build Reef Kit, Remove placeholders and Polish bins and trash.
/// </summary>
public static class PolishAssets
{
    public const string Dir = "Assets/Pollution/Polish";
    public const string ModelDir = Dir + "/Models", MatDir = Dir + "/Materials", PrefabDir = Dir + "/Prefabs", TexDir = Dir + "/Textures";

    // name -> (color, metallic, smoothness, emission)
    static readonly Dictionary<string, (Color c, float metal, float smooth, Color glow)> Palette =
        new Dictionary<string, (Color, float, float, Color)>
    {
        { "PL_White", (new Color(0.95f, 0.95f, 0.95f), 0f, 0.4f, Color.black) },
        { "PL_Rim", (new Color(0.16f, 0.17f, 0.19f), 0f, 0.3f, Color.black) },
        { "PL_BinMain", (new Color(0.6f, 0.6f, 0.6f), 0f, 0.35f, Color.black) },   // replaced by each bin's own color
        { "PL_Gold", (new Color(1f, 0.76f, 0.25f), 0.85f, 0.7f, new Color(0.25f, 0.17f, 0.03f)) },
        { "PL_Pearl", (new Color(1f, 0.98f, 0.94f), 0f, 0.9f, new Color(0.9f, 0.85f, 0.75f)) },
        { "PL_Stone", (new Color(0.1f, 0.18f, 0.36f), 0f, 0.35f, Color.black) },
        { "PL_Wood", (new Color(0.45f, 0.29f, 0.16f), 0f, 0.2f, Color.black) },
        { "PL_Brass", (new Color(0.82f, 0.6f, 0.25f), 0.8f, 0.65f, new Color(0.08f, 0.05f, 0.01f)) },
        { "PL_Glass", (new Color(0.08f, 0.3f, 0.35f), 0f, 0.95f, new Color(0.02f, 0.12f, 0.14f)) },
        { "PL_Button", (new Color(0.9f, 0.08f, 0.08f), 0f, 0.5f, new Color(0.6f, 0.02f, 0.02f)) },
        { "PL_Metal", (new Color(0.75f, 0.77f, 0.8f), 0.8f, 0.6f, Color.black) },
        { "PL_CanRed", (new Color(0.85f, 0.1f, 0.12f), 0.4f, 0.5f, Color.black) },
        { "PL_Bag", (new Color(0.86f, 0.92f, 0.98f), 0f, 0.55f, Color.black) },
        { "PL_Cup", (new Color(0.97f, 0.97f, 0.96f), 0f, 0.3f, Color.black) },
        { "PL_CupBand", (new Color(0.1f, 0.62f, 0.7f), 0f, 0.3f, Color.black) },
        { "PL_Straw", (new Color(1f, 0.32f, 0.42f), 0f, 0.4f, Color.black) },
        { "PL_GlassGreen", (new Color(0.22f, 0.58f, 0.32f), 0f, 0.9f, Color.black) },
    };

    static Dictionary<string, Material> mats;

    /// <summary>Creates / updates the PL_ materials and imports the Blender models with them.</summary>
    public static void Setup()
    {
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);
        mats = new Dictionary<string, Material>();
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var p in Palette)
        {
            string path = $"{MatDir}/{p.Key}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.SetColor("_BaseColor", p.Value.c);
            m.SetFloat("_Metallic", p.Value.metal);
            m.SetFloat("_Smoothness", p.Value.smooth);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", p.Value.glow);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            mats[p.Key] = m;
        }
        var coral = AssetDatabase.LoadAssetAtPath<Material>("Assets/Pollution/ReefKit/Materials/RK_CoralPink.mat");
        if (coral != null) mats["RK_CoralPink"] = coral;
        AssetDatabase.SaveAssets();

        foreach (string path in Directory.GetFiles(ModelDir, "*.fbx"))
        {
            var imp = (ModelImporter)AssetImporter.GetAtPath(path.Replace('\\', '/'));
            imp.bakeAxisConversion = true;               // Blender is Z up, Unity is Y up
            imp.preserveHierarchy = true;                // keep the part names (Lid, Symbol, Button, Pearl...)
            imp.importNormals = ModelImporterNormals.Import;   // flat shading from Blender
            imp.addCollider = false;                     // colliders are added by the tools (simple boxes)
            imp.isReadable = false;
            imp.importAnimation = false;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var m in mats)
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.Key), m.Value);
            imp.SaveAndReimport();
        }
    }

    public static Material Mat(string name)
    {
        if (mats == null || !mats.ContainsKey(name)) Setup();
        return mats[name];
    }

    // =========================================================== Sparkles
    /// <summary>Soft glowing dot with a small 4-point star, for the sparkle particles.</summary>
    static Texture2D SparkleTexture()
    {
        string path = TexDir + "/PL_Sparkle.png";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null) return tex;
        Directory.CreateDirectory(TexDir);
        const int N = 64;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float dot = Mathf.Exp(-r * r * 9f);
            float star = Mathf.Max(Mathf.Exp(-dx * dx * 300f) * Mathf.Clamp01(1f - Mathf.Abs(dy)),
                                   Mathf.Exp(-dy * dy * 300f) * Mathf.Clamp01(1f - Mathf.Abs(dx))) * 0.8f;
            float a = Mathf.Clamp01(dot + star);
            t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Additive (glowing) particle material, URP Particles/Unlit.</summary>
    public static Material SparkleMaterial()
    {
        Directory.CreateDirectory(MatDir);
        string path = MatDir + "/PL_Sparkle.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetTexture("_BaseMap", SparkleTexture());
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);                        // transparent
        m.SetFloat("_Blend", 2f);                          // additive
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        return m;
    }

    /// <summary>Common settings: world space, fade out and shrink at the end, no shadows.</summary>
    public static ParticleSystem MakeParticles(GameObject go, bool looping)
    {
        if (!go.TryGetComponent(out ParticleSystem ps)) ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = looping;
        main.playOnAwake = looping;
        main.duration = 1f;
        main.startLifetime = 1f;
        main.startSpeed = 0f;
        main.startSize = 0.06f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        main.gravityModifier = looping ? -0.03f : 0.25f;   // aura rises, bursts fall gently
        var emission = ps.emission;
        emission.enabled = looping;
        emission.rateOverTime = looping ? 14f : 0f;
        var shape = ps.shape;
        shape.enabled = looping;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = SparkleMaterial();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    /// <summary>Puts one "Sparkles" object in the open scene (from the Sparkles prefab) if there is none.</summary>
    public static Sparkles EnsureSparkles()
    {
        string path = PrefabDir + "/Sparkles.prefab";
        Directory.CreateDirectory(PrefabDir);
        var go = new GameObject("Sparkles");
        MakeParticles(go, false);
        go.AddComponent<Sparkles>();
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);

        var existing = Object.FindAnyObjectByType<Sparkles>(FindObjectsInactive.Include);
        if (existing != null) return existing;
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(inst, "Sparkles");
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(inst.scene);
        return inst.GetComponent<Sparkles>();
    }

    // =========================================================== Placing models
    public static GameObject InstantiateModel(string model, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{model}.fbx");
        if (asset == null) { Debug.LogError($"Polish: model {model}.fbx missing in {ModelDir}."); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = model;
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    public static Transform Find(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    /// <summary>World bounds of the enabled renderers under go (incl. inactive = false).</summary>
    public static Bounds Bounds(GameObject go, bool includeDisabled = false)
    {
        bool any = false;
        var b = new Bounds(go.transform.position, Vector3.zero);
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(includeDisabled))
        {
            if (!includeDisabled && !r.enabled) continue;
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    /// <summary>Turns `model` around Y so that `marker` (a part on its front) is on the side of `frontWorld`.</summary>
    public static void TurnToFront(Transform model, Transform marker, Vector3 frontWorld)
    {
        Vector3 c = Bounds(model.gameObject).center;
        Vector3 now = marker.position - c; now.y = 0f;
        frontWorld.y = 0f;
        if (now.sqrMagnitude < 1e-8f || frontWorld.sqrMagnitude < 1e-8f) return;
        model.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, frontWorld, Vector3.up), Vector3.up) * model.rotation;
    }

    /// <summary>Scales `model` so its height is `height` (world metres) and puts its bottom centre on `bottom`.</summary>
    public static void FitOnPoint(Transform model, float height, Vector3 bottom)
    {
        Bounds b = Bounds(model.gameObject);
        if (b.size.y > 1e-5f) model.localScale *= height / b.size.y;
        b = Bounds(model.gameObject);
        model.position += bottom - new Vector3(b.center.x, b.min.y, b.center.z);
    }

    /// <summary>Bounds of the meshes of `go`, in the local space of `space`.</summary>
    public static Bounds LocalBounds(Transform space, GameObject go)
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

    /// <summary>True if the mesh is one of Unity's built-in primitives (Cube, Sphere, Cylinder, Capsule, Plane, Quad).</summary>
    public static bool IsPrimitive(Mesh m) =>
        m != null && AssetDatabase.GetAssetPath(m) == "Library/unity default resources";

    /// <summary>True for Unity's default materials (Default-Material, URP's default Lit).</summary>
    public static bool IsDefaultMaterial(Material m)
    {
        if (m == null) return true;
        string p = AssetDatabase.GetAssetPath(m);
        return p == "Resources/unity_builtin_extra" || p.EndsWith("/Runtime/Materials/Lit.mat") || m.name == "Default-Material";
    }
}
