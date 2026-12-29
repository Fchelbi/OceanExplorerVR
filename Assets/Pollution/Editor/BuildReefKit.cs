using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Build Reef Kit). Everything is in Assets/Pollution/ReefKit:
///   1. Materials : one URP Lit material per color of the palette (coral pink, orange, purple, yellow, turquoise...).
///   2. Models    : import settings of the Blender models (Y up, flat normals, no collider) + material remap.
///   3. Prefabs   : corals in several colors, anemones, urchins, starfish, shells, seaweed clumps, mossy rocks,
///                  fish schools, turtle, crab, beach plants, flowers, with their "life" scripts.
///   4. Scene     : one "ReefKit" group (ReefKitGroup: change Kit Scale to resize all) with Reef, Life and Beach,
///                  placed on the shallow sea floor and on the sand. My old OceanLife groups are switched off.
///                  The big corals and seaweed are there from the start (grey, dead reef). The small life comes
///                  back in WAVES as the beach gets cleaner: each anemone, urchin, tube coral, starfish and shell gets
///                  its own random "Appear At" (see AppearWaves), then fish schools, the turtle and the crabs.
///   5. Sparkles  : one shared particle system (Sparkles) for the little bursts when life appears.
/// Run it again to rebuild everything. Undo (scene part) with Cmd + Z.
/// </summary>
public static class BuildReefKit
{
    const string Kit = "Assets/Pollution/ReefKit";
    const string ModelDir = Kit + "/Models", MatDir = Kit + "/Materials", PrefabDir = Kit + "/Prefabs", MeshDir = Kit + "/Meshes";

    static readonly Dictionary<string, Color> Palette = new Dictionary<string, Color>
    {
        { "RK_CoralPink", new Color(1f, 0.42f, 0.55f) },   { "RK_Orange", new Color(1f, 0.55f, 0.18f) },
        { "RK_Purple", new Color(0.62f, 0.34f, 0.88f) },   { "RK_Yellow", new Color(1f, 0.85f, 0.2f) },
        { "RK_Turquoise", new Color(0.15f, 0.85f, 0.8f) }, { "RK_EcoGreen", new Color(0.35f, 0.8f, 0.3f) },
        { "RK_SeaweedGreen", new Color(0.2f, 0.62f, 0.3f) }, { "RK_Rock", new Color(0.5f, 0.48f, 0.45f) },
        { "RK_Moss", new Color(0.42f, 0.68f, 0.22f) },     { "RK_ShellCream", new Color(0.98f, 0.9f, 0.78f) },
        { "RK_ShellPink", new Color(1f, 0.72f, 0.68f) },   { "RK_UrchinPurple", new Color(0.35f, 0.12f, 0.45f) },
        { "RK_StarOrange", new Color(1f, 0.48f, 0.2f) },   { "RK_StarRed", new Color(0.92f, 0.25f, 0.3f) },
        { "RK_FishYellow", new Color(1f, 0.82f, 0.15f) },  { "RK_FishBlue", new Color(0.2f, 0.5f, 1f) },
        { "RK_TurtleShell", new Color(0.45f, 0.38f, 0.18f) }, { "RK_TurtleSkin", new Color(0.5f, 0.66f, 0.38f) },
        { "RK_CrabRed", new Color(0.9f, 0.3f, 0.12f) },    { "RK_Black", new Color(0.05f, 0.05f, 0.05f) },
        { "RK_LeafGreen", new Color(0.3f, 0.68f, 0.25f) }, { "RK_FlowerPink", new Color(1f, 0.4f, 0.7f) },
        { "RK_FlowerYellow", new Color(1f, 0.85f, 0.25f) }, { "RK_FlowerWhite", new Color(0.97f, 0.97f, 0.95f) },
        { "RK_FlowerCenter", new Color(1f, 0.7f, 0.1f) },
    };

    // Material of the "Main" slot of each Blender model (the prefab variants change it).
    static readonly Dictionary<string, string> DefaultMain = new Dictionary<string, string>
    {
        { "Coral_Branch", "RK_CoralPink" }, { "Coral_Brain", "RK_Yellow" }, { "Coral_Fan", "RK_Purple" },
        { "Coral_Tube", "RK_Turquoise" }, { "Coral_Table", "RK_EcoGreen" }, { "Anemone", "RK_CoralPink" },
        { "SeaUrchin", "RK_UrchinPurple" }, { "Starfish", "RK_StarOrange" }, { "Shell_Scallop", "RK_ShellCream" },
        { "Shell_Conch", "RK_ShellPink" }, { "Seaweed_Blade", "RK_SeaweedGreen" }, { "Fish", "RK_FishYellow" },
        { "Crab", "RK_CrabRed" }, { "BeachPlant", "RK_LeafGreen" },
    };

    static Dictionary<string, Material> mats;
    static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();

    [MenuItem("Tools/Ocean Explorer/Build Reef Kit")]
    static void Run()
    {
        if (GameObject.Find("Gameplay") == null) { Debug.LogError("BuildReefKit: open Pollution_Demo first."); return; }
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);
        MakeMaterials();
        SetupModels();
        MakePrefabs();
        PlaceInScene();
        PolishAssets.EnsureSparkles();
    }

    /// <summary>Waves of life: prefab name start -> health range (0..1) where it appears (random in the range).
    /// Not in the list = there from the start (big corals, seaweed, mossy rocks, beach plants, flowers).</summary>
    static readonly (string prefix, float from, float to)[] AppearWaves =
    {
        ("Anemone", 0.1f, 0.4f), ("SeaUrchin", 0.15f, 0.45f), ("Coral_Tube", 0.2f, 0.55f),
        ("Starfish", 0.3f, 0.7f), ("Shell", 0.4f, 0.85f),
    };

    static float AppearAt(string prefab)
    {
        foreach (var w in AppearWaves)
            if (prefab.StartsWith(w.prefix)) return Random.Range(w.from, w.to);
        return 0f;
    }

    // =========================================================== 1. Materials
    static void MakeMaterials()
    {
        mats = new Dictionary<string, Material>();
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var p in Palette)
        {
            string path = $"{MatDir}/{p.Key}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, path); }
            m.shader = lit;
            m.SetColor("_BaseColor", p.Value);
            m.SetFloat("_Smoothness", p.Key == "RK_ShellCream" || p.Key == "RK_ShellPink" ? 0.45f : 0.15f);
            m.EnableKeyword("_EMISSION");                      // kept in the Quest build: ReefLife makes it glow
            m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            mats[p.Key] = m;
        }
        AssetDatabase.SaveAssets();
    }

    // =========================================================== 2. Models
    static void SetupModels()
    {
        foreach (string path in Directory.GetFiles(ModelDir, "*.fbx"))
        {
            string model = Path.GetFileNameWithoutExtension(path);
            var imp = (ModelImporter)AssetImporter.GetAtPath(path);
            imp.bakeAxisConversion = true;             // Blender is Z up, Unity is Y up
            imp.preserveHierarchy = true;              // keep the part names (Tail, Head, Flipper, Leg, Seg)
            imp.importNormals = ModelImporterNormals.Import;   // flat shading from Blender
            imp.addCollider = false;                   // decoration: no physics cost
            imp.isReadable = false;
            imp.importAnimation = false;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.generateSecondaryUV = false;           // not static (it moves / changes): no lightmap
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var slot in new[] { "Main", "Petal", "RK_Rock", "RK_Moss", "RK_TurtleShell", "RK_TurtleSkin",
                                         "RK_Black", "RK_LeafGreen", "RK_FlowerCenter" })
            {
                string target = slot == "Main" ? (DefaultMain.TryGetValue(model, out string d) ? d : "RK_Rock")
                              : slot == "Petal" ? "RK_FlowerPink" : slot;
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), mats[target]);
            }
            imp.SaveAndReimport();
        }
        // Axis check (in the log): the table coral must be wide and flat.
        var table = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "/Coral_Table.fbx");
        if (table != null)
        {
            Bounds b = table.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
            Debug.Log($"BuildReefKit: axis check, Coral_Table mesh size {b.size} (Y must be the small one).");
        }
    }

    // =========================================================== 3. Prefabs
    static void MakePrefabs()
    {
        prefabs.Clear();
        // ---- Reef ----
        foreach (var c in new[] { "CoralPink", "Purple", "Orange" }) Coral("Coral_Branch", c, 0.2f, true);
        foreach (var c in new[] { "Yellow", "Turquoise", "CoralPink" }) Coral("Coral_Brain", c, 0.2f, true);
        foreach (var c in new[] { "Purple", "Orange", "CoralPink" }) Coral("Coral_Fan", c, 0.2f, true);
        foreach (var c in new[] { "Turquoise", "Yellow", "Purple" }) Coral("Coral_Tube", c, 0.2f, false);
        foreach (var c in new[] { "EcoGreen", "Orange" }) Coral("Coral_Table", c, 0.2f, true);
        foreach (var c in new[] { "CoralPink", "Turquoise", "Yellow" }) Coral("Anemone", c, 0.25f, false);
        Coral("SeaUrchin", "UrchinPurple", 0.1f, false);
        foreach (var c in new[] { "StarOrange", "StarRed", "Purple" }) Coral("Starfish", c, 0.1f, false, 1f);
        Coral("Shell_Scallop", "ShellCream", 0.05f, false, 1f);
        Coral("Shell_Scallop", "ShellPink", 0.05f, false, 1f);
        Coral("Shell_Conch", "ShellPink", 0.05f, false, 1f);
        Coral("Rock_Moss", null, 0f, true, 1f);
        foreach (var c in new[] { "SeaweedGreen", "EcoGreen" }) SeaweedClump(c);

        // ---- Life ----
        FishSchool("FishSchool_Yellow", "FishYellow", 8);
        FishSchool("FishSchool_Blue", "FishBlue", 10);
        Animal("Turtle", "Turtle", null, "Head", null, go =>
        {
            var life = go.AddComponent<ReefLife>(); life.appearAt = 0.95f; life.deadSize = 1f; life.healthyGlow = 0.05f;
            go.AddComponent<TurtleSwim>();
        }, shadows: true);
        Animal("Crab", "Crab", null, "ClawL", "ClawR", go =>
        {
            var life = go.AddComponent<ReefLife>(); life.appearWhenBeachClean = true; life.deadSize = 1f; life.healthyGlow = 0.05f;
            go.AddComponent<CrabWalk>();
        }, shadows: false);

        // ---- Beach ----
        Prefab("BeachPlant", "BeachPlant", null, go => { var l = go.AddComponent<ReefLife>(); l.deadSize = 0.6f; l.healthyGlow = 0f; }, false);
        foreach (var c in new[] { "FlowerPink", "FlowerYellow", "FlowerWhite" })
            Prefab("Flower_" + c.Substring(6), "Flower", "RK_" + c, go => { var l = go.AddComponent<ReefLife>(); l.deadSize = 0.25f; l.healthyGlow = 0.1f; }, false, "RK_FlowerPink");

        AssetDatabase.SaveAssets();
    }

    static void Coral(string model, string color, float glow, bool shadows, float deadSize = 0.85f)
    {
        string name = color == null ? model : $"{model}_{color.Replace("Coral", "")}";
        Prefab(name, model, color != null ? "RK_" + color : null, go =>
        {
            var life = go.AddComponent<ReefLife>();
            life.healthyGlow = glow;
            life.deadSize = deadSize;
        }, shadows);
    }

    /// <summary>Creates Prefabs/name.prefab: an empty root (scripts) with the model inside.</summary>
    static GameObject Prefab(string name, string model, string mainMat, System.Action<GameObject> setup, bool shadows,
                             string replaced = null)
    {
        GameObject root = Build(model, mainMat, shadows, replaced);
        root.name = name;
        setup?.Invoke(root);
        return Save(root, name);
    }

    static GameObject Build(string model, string mainMat, bool shadows, string replaced = null)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{model}.fbx");
        var root = new GameObject(model);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        inst.transform.SetParent(root.transform, false);
        Material from = mats[replaced ?? (DefaultMain.TryGetValue(model, out string d) ? d : "RK_Rock")];
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;   // fewer shadow casters
            if (mainMat == null) continue;
            Material[] list = r.sharedMaterials;
            for (int i = 0; i < list.Length; i++) if (list[i] == from) list[i] = mats[mainMat];
            r.sharedMaterials = list;
        }
        return root;
    }

    static GameObject Save(GameObject root, string name)
    {
        GameObject p = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
        Object.DestroyImmediate(root);
        prefabs[name] = p;
        return p;
    }

    /// <summary>Turns the model inside its root so the head looks along +Z (Unity forward).</summary>
    static void FaceForward(GameObject root, string head, string head2, bool headIsBack)
    {
        Transform model = root.transform.GetChild(0);
        Vector3 h = Vector3.zero; int n = 0;
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            if (t.name == head || t.name == head2) { h += t.position; n++; }
        if (n == 0) return;
        Vector3 dir = h / n - model.position;
        if (headIsBack) dir = -dir;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-6f) return;
        model.rotation = Quaternion.Euler(0f, Vector3.SignedAngle(dir, Vector3.forward, Vector3.up), 0f) * model.rotation;   // turn around Y only
    }

    static void Animal(string name, string model, string mainMat, string head, string head2,
                       System.Action<GameObject> setup, bool shadows)
    {
        GameObject root = Build(model, mainMat, shadows);
        root.name = name;
        FaceForward(root, head, head2, false);
        setup(root);
        Skin(root, name, 0.15f);                          // all parts -> 1 draw call per material
        Save(root, name);
    }

    static void FishSchool(string name, string color, int count)
    {
        var school = new GameObject(name);
        var life = school.AddComponent<ReefLife>();
        life.deadSize = 1f; life.healthyGlow = 0.1f;
        school.AddComponent<FishSchool>();
        for (int i = 0; i < count; i++)
        {
            GameObject fish = Build("Fish", "RK_" + color, false);
            fish.name = "Fish_" + i;
            FaceForward(fish, "Tail", null, true);       // the tail is at the back
            fish.transform.SetParent(school.transform, false);
            fish.transform.localScale = Vector3.one * Random.Range(0.85f, 1.15f);
        }
        Skin(school, name, 0f);                           // the whole school -> 1 draw call
        school.GetComponent<SkinnedMeshRenderer>().localBounds = new Bounds(Vector3.zero, new Vector3(4.5f, 1.2f, 4.5f));   // swim circle
        Save(school, name);
    }

    static void SeaweedClump(string color)
    {
        var clump = new GameObject("SeaweedClump_" + color.Replace("Seaweed", ""));
        for (int i = 0; i < 4; i++)
        {
            GameObject blade = Build("Seaweed_Blade", "RK_" + color, false);
            Vector2 o = Random.insideUnitCircle * 0.1f;
            blade.transform.SetParent(clump.transform, false);
            blade.transform.localPosition = new Vector3(o.x, 0f, o.y);
            blade.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            blade.transform.localScale = new Vector3(1f, Random.Range(0.7f, 1.4f), 1f);
        }
        var life = clump.AddComponent<ReefLife>();
        life.deadSize = 0.9f; life.healthyGlow = 0.05f;
        clump.AddComponent<SeaweedSway>();
        Skin(clump, clump.name, 0.4f);                    // 16 segments -> 1 draw call
        Save(clump, clump.name);
    }

    /// <summary>
    /// Optimization: merges all the parts (MeshRenderers) under root into ONE SkinnedMeshRenderer on root.
    /// Each part becomes a "bone" (its transform stays and can still move: tail, flipper, leg, seaweed segment),
    /// but the GPU draws the whole object in 1 draw call (one per material) instead of one per part.
    /// </summary>
    static void Skin(GameObject root, string meshName, float boundsPadding)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))   // edit the parts freely
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                PrefabUtility.UnpackPrefabInstance(t.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        var verts = new List<Vector3>(); var normals = new List<Vector3>(); var weights = new List<BoneWeight>();
        var bones = new List<Transform>(); var bindposes = new List<Matrix4x4>();
        var materials = new List<Material>(); var tris = new List<List<int>>();
        ShadowCastingMode shadows = ShadowCastingMode.Off;
        Matrix4x4 toRoot = root.transform.worldToLocalMatrix;

        foreach (MeshRenderer part in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = part.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Mesh m = mf.sharedMesh;
            int bone = bones.Count, offset = verts.Count;
            bones.Add(part.transform);
            bindposes.Add(part.transform.worldToLocalMatrix * root.transform.localToWorldMatrix);
            Matrix4x4 toRootSpace = toRoot * part.transform.localToWorldMatrix;
            Vector3[] v = m.vertices, n = m.normals;
            for (int i = 0; i < v.Length; i++)
            {
                verts.Add(toRootSpace.MultiplyPoint3x4(v[i]));
                normals.Add(n.Length == v.Length ? toRootSpace.MultiplyVector(n[i]).normalized : Vector3.up);
                weights.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
            }
            Material[] pm = part.sharedMaterials;
            for (int sub = 0; sub < m.subMeshCount; sub++)
            {
                Material mat = pm[Mathf.Min(sub, pm.Length - 1)];
                int k = materials.IndexOf(mat);
                if (k < 0) { materials.Add(mat); tris.Add(new List<int>()); k = materials.Count - 1; }
                foreach (int index in m.GetTriangles(sub)) tris[k].Add(index + offset);
            }
            if (part.shadowCastingMode == ShadowCastingMode.On) shadows = ShadowCastingMode.On;
            Object.DestroyImmediate(part);
            Object.DestroyImmediate(mf);
        }

        var mesh = new Mesh { name = meshName };
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.subMeshCount = tris.Count;
        for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
        mesh.boneWeights = weights.ToArray();
        mesh.bindposes = bindposes.ToArray();
        mesh.RecalculateBounds();
        Directory.CreateDirectory(MeshDir);
        string path = $"{MeshDir}/{meshName}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);

        var smr = root.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = bones.ToArray();
        smr.rootBone = root.transform;
        smr.sharedMaterials = materials.ToArray();
        smr.shadowCastingMode = shadows;
        smr.updateWhenOffscreen = false;
        Bounds b = mesh.bounds; b.Expand(boundsPadding);   // room for the moving parts
        smr.localBounds = b;
    }

    // =========================================================== 4. Scene
    static readonly string[] BigCorals = { "Coral_Branch_Pink", "Coral_Branch_Purple", "Coral_Branch_Orange",
        "Coral_Fan_Purple", "Coral_Fan_Orange", "Coral_Fan_Pink", "Coral_Table_EcoGreen", "Coral_Table_Orange",
        "Coral_Brain_Yellow", "Coral_Brain_Turquoise", "Coral_Brain_Pink" };
    static readonly string[] SmallReef = { "Coral_Tube_Turquoise", "Coral_Tube_Yellow", "Coral_Tube_Purple",
        "Anemone_Pink", "Anemone_Turquoise", "Anemone_Yellow", "SeaUrchin_UrchinPurple", "Starfish_StarOrange", "Starfish_StarRed",
        "Starfish_Purple", "Shell_Conch_ShellPink", "Rock_Moss", "SeaweedClump_Green", "SeaweedClump_EcoGreen",
        "SeaweedClump_Green" };

    static void PlaceInScene()
    {
        Terrain terrain = Terrain.activeTerrain;
        GameObject water = GameObject.Find("water"), gameplay = GameObject.Find("Gameplay"), wreck = GameObject.Find("ship-wreck");
        if (terrain == null || water == null || wreck == null) { Debug.LogError("BuildReefKit: Terrain, water or ship-wreck missing."); return; }
        float waterY = SpreadReef.WaterSurfaceY(water);
        Vector3 beach = gameplay.transform.position;
        Bounds wreckBounds = SpreadReef.BoundsOf(wreck);
        Physics.SyncTransforms();

        Undo.SetCurrentGroupName("Build Reef Kit");
        GameObject old = GameObject.Find("ReefKit");
        if (old != null) Undo.DestroyObjectImmediate(old);

        // My old simple corals: switched off (not deleted).
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.parent == null && t.name.StartsWith("OceanLife")) { Undo.RecordObject(t.gameObject, "Old corals"); t.gameObject.SetActive(false); }

        Vector3 middle = (beach + wreckBounds.center) / 2f; middle.y = waterY;
        var kit = new GameObject("ReefKit");
        Undo.RegisterCreatedObjectUndo(kit, "Build Reef Kit");
        kit.transform.position = middle;
        kit.AddComponent<ReefKitGroup>();
        Transform reef = Group(kit, "Reef"), life = Group(kit, "Life"), sand = Group(kit, "Beach");

        // ---- Reef clusters on the shallow sea floor ----
        List<Vector3> spots = SpreadReef.FindSpots(terrain, waterY, beach, wreckBounds.center, wreckBounds, 3f, 12f, 14);
        if (spots.Count < 8) spots = SpreadReef.FindSpots(terrain, waterY, beach, wreckBounds.center, wreckBounds, 6f, 24f, 14);
        int items = 0;
        foreach (Vector3 spot in spots)
        {
            if (Place(BigCorals[Random.Range(0, BigCorals.Length)], spot, reef, terrain, waterY, 0.7f, 0.9f, 1.3f)) items++;
            int small = Random.Range(4, 7);
            for (int i = 0; i < small; i++)
            {
                Vector2 o = Random.insideUnitCircle * 1.5f;
                if (Place(SmallReef[Random.Range(0, SmallReef.Length)], spot + new Vector3(o.x, 0, o.y), reef, terrain, waterY, 0.45f, 0.8f, 1.4f)) items++;
            }
        }

        // ---- Life: 3 fish schools + 1 turtle above the deepest clusters ----
        spots.Sort((a, b) => a.y.CompareTo(b.y));   // deepest first
        string[] schools = { "FishSchool_Blue", "FishSchool_Yellow", "FishSchool_Blue" };
        float[] appear = { 0.35f, 0.65f, 0.9f };
        for (int i = 0; i < Mathf.Min(3, spots.Count); i++)
        {
            Vector3 s = spots[i];
            float y = (SpreadReef.FloorY(terrain, s) + waterY) / 2f;
            float r = SafeRadius(terrain, waterY, s, y, 1.6f);
            GameObject g = Spawn(schools[i], new Vector3(s.x, y, s.z), life);
            g.GetComponent<ReefLife>().appearAt = appear[i];
            g.GetComponent<FishSchool>().radius = r;
            PrefabUtility.RecordPrefabInstancePropertyModifications(g.GetComponent<ReefLife>());
            PrefabUtility.RecordPrefabInstancePropertyModifications(g.GetComponent<FishSchool>());
        }
        if (spots.Count > 0)
        {
            Vector3 s = spots[0];
            float y = (SpreadReef.FloorY(terrain, s) + waterY) / 2f;
            GameObject turtle = Spawn("Turtle", new Vector3(s.x, y, s.z), life);
            turtle.GetComponent<TurtleSwim>().radius = SafeRadius(terrain, waterY, s, y, 4f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(turtle.GetComponent<TurtleSwim>());
        }

        // ---- Beach: shells, starfish, plants, crabs, flowers near the palms ----
        int beachItems = 0;
        var dry = new List<Vector3>(); var shore = new List<Vector3>();
        Vector3 player = Camera.main != null ? Camera.main.transform.position : beach;
        for (float x = beach.x - 16; x <= beach.x + 16; x += 0.75f)
        for (float z = beach.z - 16; z <= beach.z + 16; z += 0.75f)
        {
            var p = new Vector3(x + Random.Range(-0.3f, 0.3f), 0, z + Random.Range(-0.3f, 0.3f));
            p.y = SpreadReef.FloorY(terrain, p);
            float above = p.y - waterY;
            if (above < 0.05f) continue;                                           // in the water
            if (Flat(beach, p) < 2.8f || Flat(player, p) < 1.5f) continue;         // keep the bins and the start free
            if (Physics.Raycast(p + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 25f, ~0, QueryTriggerInteraction.Ignore)
                && hit.point.y > p.y + 0.1f) continue;                             // something is there (palm, towel...)
            (above < 0.6f ? shore : dry).Add(p);
        }
        Shuffle(dry); Shuffle(shore);
        int k = 0;
        string[] sandThings = { "Shell_Scallop_ShellCream", "Shell_Scallop_ShellPink", "Shell_Conch_ShellPink",
                                "Starfish_StarOrange", "Starfish_StarRed", "BeachPlant", "BeachPlant" };
        for (int i = 0; i < 24 && k < dry.Count; i++, k++)
            if (Place(sandThings[i % sandThings.Length], dry[k], sand, terrain, float.NaN, 0f, 0.9f, 1.4f)) beachItems++;
        for (int i = 0; i < 4 && i < shore.Count; i++)
            if (Place("Crab", shore[i], sand, terrain, float.NaN, 0f, 0.9f, 1.2f)) beachItems++;
        for (int i = 4; i < 10 && i < shore.Count; i++)
            if (Place(i % 2 == 0 ? "Shell_Scallop_ShellCream" : "Starfish_Purple", shore[i], sand, terrain, float.NaN, 0f, 0.9f, 1.3f)) beachItems++;

        string[] flowers = { "Flower_Pink", "Flower_Yellow", "Flower_White" };
        // Palms: the objects named "palm" that have no "palm" child (each tree, not the group), 1.5 m apart.
        var palmSpots = new List<Vector3>();
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (!t.name.ToLower().Contains("palm") || Flat(t.position, beach) > 25f) continue;
            bool group = false;
            foreach (Transform c in t) if (c.name.ToLower().Contains("palm")) { group = true; break; }
            if (group) continue;
            Renderer r = t.GetComponentInChildren<Renderer>();
            Vector3 trunk = r != null ? new Vector3(r.bounds.center.x, 0f, r.bounds.center.z) : t.position;
            bool near = false;
            foreach (Vector3 q in palmSpots) if (Flat(q, trunk) < 1.5f) { near = true; break; }
            if (!near) palmSpots.Add(trunk);
        }
        int palms = Mathf.Min(palmSpots.Count, 10);
        for (int pi = 0; pi < palms; pi++)
            for (int i = 0; i < 4; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f), d = Random.Range(0.8f, 1.8f);
                var p = palmSpots[pi] + new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                if (SpreadReef.FloorY(terrain, p) < waterY + 0.1f) continue;
                if (Place(i == 3 ? "BeachPlant" : flowers[Random.Range(0, flowers.Length)], p, sand, terrain, float.NaN, 0f, 0.9f, 1.3f)) beachItems++;
            }

        // ---- Triangle count ----
        int tris = 0;
        foreach (MeshFilter mf in kit.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh != null) tris += Tris(mf.sharedMesh);
        foreach (SkinnedMeshRenderer smr in kit.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (smr.sharedMesh != null) tris += Tris(smr.sharedMesh);
        int draws = 0;
        foreach (Renderer r in kit.GetComponentsInChildren<Renderer>(true)) draws += r.sharedMaterials.Length;

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(kit.scene);
        Selection.activeGameObject = kit;
        Debug.Log($"BuildReefKit: {prefabs.Count} prefabs in {PrefabDir}. Scene: {spots.Count} reef clusters ({items} objects), " +
                  $"3 fish schools + 1 turtle, {beachItems} beach objects near {palms} palms. About {tris} triangles and {draws} draw calls (max, all animals visible). " +
                  $"Water y = {waterY:F2}. Old OceanLife groups switched off. " +
                  "Small life (anemones, urchins, tube corals, starfish, shells) comes back in waves between 10 % and 85 % clean. Save with Cmd + S.");
    }

    static int Tris(Mesh m) { int n = 0; for (int i = 0; i < m.subMeshCount; i++) n += (int)m.GetIndexCount(i) / 3; return n; }

    static Transform Group(GameObject kit, string name)
    {
        var g = new GameObject(name);
        g.transform.SetParent(kit.transform, false);
        return g.transform;
    }

    static GameObject Spawn(string prefab, Vector3 pos, Transform parent)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[prefab], parent);
        go.transform.position = pos;
        return go;
    }

    /// <summary>Puts a prefab on the ground (Terrain) with a random turn and size.
    /// Under water: only if the water is deep enough for its height (minDepth). waterY = NaN: on the sand.</summary>
    static bool Place(string prefab, Vector3 p, Transform parent, Terrain terrain, float waterY, float minDepth, float minScale, float maxScale)
    {
        p.y = SpreadReef.FloorY(terrain, p) - 0.02f;
        if (!float.IsNaN(waterY) && waterY - p.y < minDepth) return false;
        GameObject go = Spawn(prefab, p, parent);
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        go.transform.localScale = Vector3.one * Random.Range(minScale, maxScale);
        float at = AppearAt(prefab);
        if (at > 0f && go.TryGetComponent(out ReefLife life))
        {
            life.appearAt = at;                                            // comes back with the waves
            PrefabUtility.RecordPrefabInstancePropertyModifications(life); // keep it in the saved scene
        }
        return true;
    }

    /// <summary>Largest swim circle (up to max) that stays in the water above the sea floor.</summary>
    static float SafeRadius(Terrain terrain, float waterY, Vector3 c, float y, float max)
    {
        for (float r = max; r > 0.6f; r -= 0.25f)
        {
            bool ok = true;
            for (int i = 0; i < 16 && ok; i++)
            {
                float a = i * Mathf.PI / 8f;
                Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                ok = SpreadReef.FloorY(terrain, p) < y - 0.25f && y < waterY - 0.15f;
            }
            if (ok) return r;
        }
        return 0.6f;
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (list[i], list[j]) = (list[j], list[i]); }
    }
}
