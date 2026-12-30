using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Assets of the sea part (Assets/Pollution/Sea), made by the Sea 1 / 2 / 3 tools:
///   - materials SE_* (boat paint, stripe, wood, the 3 crate colors), SE_Bubble (particles), SE_LightRay (additive beams);
///   - textures Bubble.png (a ring with a highlight) and LightRay.png (soft vertical beam), drawn in code;
///   - mesh LightRays.asset: 7 thin beams in a ring around the player, from the surface down 5 m;
///   - import of the Blender models (RowBoat, TrashNet) with their materials remapped by name;
///   - prefab Assets/Pollution/Prefabs/Trash_Plastic_Net (a lost fishing net is plastic: nylon).
/// </summary>
public static class SeaAssets
{
    public const string Dir = "Assets/Pollution/Sea";
    public const string ModelDir = Dir + "/Models", MatDir = Dir + "/Materials", TexDir = Dir + "/Textures";

    public static void Setup()
    {
        GuideAssets.Setup();                       // GD_Net, GD_Float (the net uses them)
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(TexDir);
        Material[] mats =
        {
            Lit("SE_BoatPaint", new Color(0.18f, 0.42f, 0.72f), 0.35f),
            Lit("SE_BoatStripe", new Color(0.95f, 0.94f, 0.9f), 0.35f),
            Lit("SE_Wood", new Color(0.55f, 0.38f, 0.22f), 0.15f),
            Lit("SE_CrateYellow", new Color(1f, 0.8f, 0.15f), 0.4f),
            Lit("SE_CrateGreen", new Color(0.3f, 0.75f, 0.35f), 0.4f),
            Lit("SE_CrateBlue", new Color(0.2f, 0.5f, 0.95f), 0.4f),
            AssetDatabase.LoadAssetAtPath<Material>(GuideAssets.MatDir + "/GD_Net.mat"),
            AssetDatabase.LoadAssetAtPath<Material>(GuideAssets.MatDir + "/GD_Float.mat"),
        };
        Texture2D bubble = Texture("Bubble", 64, 64, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
            float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.8f) * 8f);
            float spot = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.35f, 0.65f)) * 9f);
            float inside = d < 0.8f ? 0.12f : 0f;
            return new Color(1f, 1f, 1f, Mathf.Clamp01(ring + spot + inside));
        });
        Texture2D ray = Texture("LightRay", 32, 128, (u, v) =>
        {
            float side = Mathf.Sin(u * Mathf.PI);                       // soft left / right edges
            float fade = Mathf.Clamp01(v * 1.5f) * Mathf.Clamp01((1f - v) * 8f);   // bright under the surface, fades down
            return new Color(1f, 1f, 1f, side * side * fade);
        });
        Particle("SE_Bubble", bubble, new Color(0.85f, 0.95f, 1f, 0.7f));
        Additive("SE_LightRay", ray, new Color(0.55f, 0.85f, 1f, 0.35f));
        RaysMesh();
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
            foreach (Material m in mats)
                if (m != null) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), m);
            imp.SaveAndReimport();
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Pollution/Prefabs/Trash_Plastic_Net.prefab") == null)
            PolishBins.Trash("Trash_Plastic", "Trash_Plastic_Net", parent => InstantiateModel("TrashNet", parent), true, 1.7f);
    }

    public static GameObject InstantiateModel(string model, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{model}.fbx");
        if (asset == null) { Debug.LogError($"Sea: model {model}.fbx missing in {ModelDir}."); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = model;
        if (parent != null) go.transform.SetParent(parent, false);
        return go;
    }

    public static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{name}.mat");
    public static Mesh Rays() => AssetDatabase.LoadAssetAtPath<Mesh>($"{ModelDir}/LightRays.asset");

    // ------------------------------------------------------------------ helpers
    static Material Load(string name, string shader)
    {
        string path = $"{MatDir}/{name}.mat";
        Shader sh = Shader.Find(shader);
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        return m;
    }

    static Material Lit(string name, Color c, float smooth)
    {
        Material m = Load(name, "Universal Render Pipeline/Lit");
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Transparent(Material m, bool additive)
    {
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);                                         // both sides
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (additive) m.EnableKeyword("_ALPHAMODULATE_ON"); else m.DisableKeyword("_ALPHAMODULATE_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
    }

    static void Particle(string name, Texture2D tex, Color c)
    {
        Material m = Load(name, "Universal Render Pipeline/Particles/Unlit");
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", c);
        Transparent(m, false);
    }

    static void Additive(string name, Texture2D tex, Color c)
    {
        Material m = Load(name, "Universal Render Pipeline/Unlit");
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", c);
        Transparent(m, true);
        m.DisableKeyword("_ALPHAMODULATE_ON");
    }

    static Texture2D Texture(string name, int w, int h, System.Func<float, float, Color> pixel)
    {
        string path = $"{TexDir}/{name}.png";
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, y, pixel((x + 0.5f) / w, (y + 0.5f) / h));
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.mipmapEnabled = true;
        imp.textureCompression = TextureImporterCompression.Compressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>7 thin vertical beams in a ring (radius 2.5 - 6 m), top at y = 0 (the surface), 5 m long, a bit tilted.</summary>
    static void RaysMesh()
    {
        var verts = new System.Collections.Generic.List<Vector3>();
        var uvs = new System.Collections.Generic.List<Vector2>();
        var tris = new System.Collections.Generic.List<int>();
        var rnd = new System.Random(7);
        for (int i = 0; i < 7; i++)
        {
            float a = i * Mathf.PI * 2f / 7f + (float)rnd.NextDouble() * 0.5f;
            float r = 2.5f + (float)rnd.NextDouble() * 3.5f;
            float width = 0.5f + (float)rnd.NextDouble() * 0.7f, len = 4f + (float)rnd.NextDouble() * 2f;
            var c = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            var side = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * (width / 2f);   // faces the center
            var tilt = new Vector3(0.35f, -1f, 0.2f).normalized * len;                // slanted like sunlight
            int k = verts.Count;
            verts.Add(c - side); verts.Add(c + side); verts.Add(c + side + tilt); verts.Add(c - side + tilt);
            uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(0, 0));
            tris.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
        }
        string path = $"{ModelDir}/LightRays.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null) { mesh = new Mesh { name = "LightRays" }; AssetDatabase.CreateAsset(mesh, path); }
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
    }
}
