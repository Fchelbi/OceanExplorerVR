using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// Editor tools for the sea part of Pollution_Demo (run them in this order, then Cmd + S):
///   Sea 1 - Trash in the shallow water and near the reef
///           4 pieces FLOATING in the shallow water near the beach, 5 pieces LYING on the sea floor near the reef
///           (bottles, bags, cans, a jar, a fishing net). Guide/SeaTrash keeps the lists (counted with the beach).
///   Sea 2 - Swimming and underwater
///           Guide/Swim: SwimMode (walk ↔ swim at the water surface) + UnderwaterFX (fog, light, muffled sound + loop,
///           bubbles around the face and from both hands, light rays, first-dive voice). A very light fog above water.
///   Sea 3 - Guided boat ride
///           Guide/BoatRide: the Blender rowing boat at the shore (teleport circle inside, sorting crate with 3
///           compartments), the path shore → polluted area → wreck, 6 floating pieces of trash at the stop.
/// Places are found by measuring the water depth on the Terrain (no hand placement). Run again to rebuild.
/// </summary>
public static class SetupSea
{
    const string PrefabDir = "Assets/Pollution/Prefabs";

    // ===================================================================== measures
    class Sea
    {
        public Terrain terrain;
        public float waterY;
        public Vector3 beach;          // the bins / Gameplay
        public Bounds wreck;
        public Bounds land;            // terrain area (a bit inside)

        public float Floor(Vector3 p) => SpreadReef.FloorY(terrain, p);
        public float Depth(Vector3 p) => waterY - Floor(p);
        public bool OnTerrain(Vector3 p) => land.Contains(new Vector3(p.x, land.center.y, p.z));
        public bool InWreck(Vector3 p, float margin)
        {
            Bounds b = wreck; b.Expand(margin * 2f);
            return b.Contains(new Vector3(p.x, b.center.y, p.z));
        }

        public static Sea Get()
        {
            Terrain t = Terrain.activeTerrain;
            GameObject water = GameObject.Find("water"), gameplay = GameObject.Find("Gameplay"), wreck = GameObject.Find("ship-wreck");
            if (t == null || water == null || gameplay == null || wreck == null)
            { Debug.LogError("Sea: open Pollution_Demo (Terrain, water, Gameplay, ship-wreck)."); return null; }
            Vector3 size = t.terrainData.size, pos = t.transform.position;
            var land = new Bounds(pos + size / 2f, size);
            land.Expand(new Vector3(-10f, 0f, -10f));
            return new Sea { terrain = t, waterY = SpreadReef.WaterSurfaceY(water), beach = gameplay.transform.position,
                             wreck = SpreadReef.BoundsOf(wreck), land = land };
        }
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    static Vector3 FlatDir(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

    static SeaTrash Lists()
    {
        Transform t = GuideAssets.Root().Find("SeaTrash");
        if (t == null)
        {
            var go = new GameObject("SeaTrash");
            Undo.RegisterCreatedObjectUndo(go, "Sea trash");
            go.transform.SetParent(GuideAssets.Root(), false);
            t = go.transform;
        }
        var list = t.GetComponent<SeaTrash>();
        return list != null ? list : Undo.AddComponent<SeaTrash>(t.gameObject);
    }

    static Transform Group(SeaTrash lists, string name)
    {
        Transform old = lists.transform.Find(name);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, name);
        go.transform.SetParent(lists.transform, false);
        return go.transform;
    }

    /// <summary>One piece of trash (prefab instance, still linked to its prefab).</summary>
    static GameObject Piece(string prefab, Transform parent, Vector3 p, float yaw, bool floats, Sea sea)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{prefab}.prefab");
        if (asset == null) { Debug.LogWarning($"Sea: {prefab}.prefab missing."); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        bool flat = go.GetComponent<LieFlat>() != null;                             // bag, crushed can, net: already flat
        go.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(flat ? 0f : 90f, 0f, 0f));
        var rb = go.GetComponent<Rigidbody>();
        var item = go.AddComponent<SeaItem>();
        item.floats = floats;
        item.waterY = sea.waterY;
        if (floats)
        {
            go.transform.position = new Vector3(p.x, sea.waterY - 0.03f, p.z);
            if (rb != null) rb.isKinematic = true;
        }
        else
        {
            Bounds b = PolishAssets.Bounds(go);                                       // on the sea floor, a bit in the sand
            go.transform.position += Vector3.up * (sea.Floor(p) - b.min.y - 0.02f);
            if (rb != null) rb.isKinematic = false;
        }
        return go;
    }

    // ===================================================================== Sea 1
    [MenuItem("Tools/Ocean Explorer/Sea 1 - Trash in the shallow water and near the reef")]
    static void SeaTrashTool()
    {
        Sea sea = Sea.Get();
        if (sea == null) return;
        SeaAssets.Setup();
        Undo.SetCurrentGroupName("Sea trash");
        SeaTrash lists = Lists();
        var avoid = new List<Vector3>();
        foreach (string n in new[] { "RescueTurtle", "Anchor_Shore" })
        {
            Transform t = RemovePlaceholders.FindInScene(n);
            if (t != null) avoid.Add(t.position);
        }

        // ---- Floating near the shore: water 0.4 - 1.2 m deep, closest to the beach, 2.5 m apart ----
        var spots = new List<Vector3>();
        for (float x = -22f; x <= 22f; x += 0.5f)
            for (float z = -22f; z <= 22f; z += 0.5f)
            {
                var p = new Vector3(sea.beach.x + x, 0f, sea.beach.z + z);
                float d = sea.Depth(p);
                if (d < 0.4f || d > 1.2f || sea.InWreck(p, 3f) || !sea.OnTerrain(p)) continue;
                if (avoid.Exists(a => Flat(a, p) < 3f)) continue;
                spots.Add(p);
            }
        spots.Sort((a, b) => Flat(a, sea.beach).CompareTo(Flat(b, sea.beach)));
        Transform shore = Group(lists, "Shore");
        var shorePieces = new List<GameObject>();
        string[] shoreKinds = { "Trash_Plastic", "Trash_Plastic_Bag", "Trash_Metal", "Trash_Glass" };
        var used = new List<Vector3>();
        foreach (Vector3 p in spots)
        {
            if (shorePieces.Count == shoreKinds.Length) break;
            if (used.Exists(u => Flat(u, p) < 2.5f)) continue;
            used.Add(p);
            GameObject g = Piece(shoreKinds[shorePieces.Count], shore, p, Random.Range(0f, 360f), true, sea);
            if (g != null) shorePieces.Add(g);
        }

        // ---- On the sea floor near the reef: water >= 1 m deep (swim to get them), 2 m apart ----
        var reefBounds = new Bounds();
        bool any = false;
        foreach (string n in new[] { "Corals", "Reef" })
        {
            Transform t = RemovePlaceholders.FindInScene(n);
            if (t == null) continue;
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            {
                if (!any) { reefBounds = r.bounds; any = true; } else reefBounds.Encapsulate(r.bounds);
            }
        }
        Transform reef = Group(lists, "Reef");
        var reefPieces = new List<GameObject>();
        if (any)
        {
            var rnd = new System.Random(42);
            string[] reefKinds = { "Trash_Plastic_Bag", "Trash_Metal_Crushed", "Trash_Glass", "Trash_Glass_Jar", "Trash_Plastic_Net" };
            for (float minDepth = 1.0f; minDepth >= 0.5f && reefPieces.Count < reefKinds.Length; minDepth -= 0.25f)
            {
                var cand = new List<Vector3>();
                for (float x = reefBounds.min.x - 1.5f; x <= reefBounds.max.x + 1.5f; x += 0.7f)
                    for (float z = reefBounds.min.z - 1.5f; z <= reefBounds.max.z + 1.5f; z += 0.7f)
                    {
                        var p = new Vector3(x, 0f, z);
                        if (sea.Depth(p) >= minDepth && !sea.InWreck(p, 2f) && sea.OnTerrain(p)) cand.Add(p);
                    }
                for (int i = cand.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); (cand[i], cand[j]) = (cand[j], cand[i]); }
                foreach (Vector3 p in cand)
                {
                    if (reefPieces.Count == reefKinds.Length) break;
                    if (reefPieces.Exists(g => Flat(g.transform.position, p) < 2f)) continue;
                    GameObject g = Piece(reefKinds[reefPieces.Count], reef, p, (float)rnd.NextDouble() * 360f, false, sea);
                    if (g != null) reefPieces.Add(g);
                }
            }
        }

        Undo.RecordObject(lists, "Sea trash");
        lists.shore = shorePieces.ToArray();
        lists.reef = reefPieces.ToArray();
        EditorSceneManager.MarkSceneDirty(lists.gameObject.scene);
        Selection.activeGameObject = lists.gameObject;
        Debug.Log($"Sea 1: {shorePieces.Count} pieces floating near the shore, {reefPieces.Count} on the sea floor near the reef " +
                  $"(water at y = {sea.waterY:F2}). They count with the beach trash (wrist panel, ReefHealth). Save with Cmd + S." +
                  (any ? "" : " No reef found (Corals / Reef): no reef trash."));
    }

    // ===================================================================== Sea 2
    [MenuItem("Tools/Ocean Explorer/Sea 2 - Swimming and underwater")]
    static void SwimTool()
    {
        Sea sea = Sea.Get();
        if (sea == null) return;
        SeaAssets.Setup();
        Undo.SetCurrentGroupName("Swimming");
        GuideAssets.Remove("Swim");
        var root = new GameObject("Swim");
        Undo.RegisterCreatedObjectUndo(root, "Swim");
        root.transform.SetParent(GuideAssets.Root(), false);

        var swim = root.AddComponent<SwimMode>();
        swim.waterY = sea.waterY;

        var fx = root.AddComponent<UnderwaterFX>();
        var audio = Object.FindAnyObjectByType<PollutionAudio>();
        fx.voice = audio;
        fx.firstDiveVoice = GuideAssets.Clip("Voice_FirstDive");
        fx.muffled = audio != null ? audio.ambientSources : new AudioSource[0];
        var loopGo = new GameObject("UnderwaterLoop");
        loopGo.transform.SetParent(root.transform, false);
        var loop = loopGo.AddComponent<AudioSource>();
        loop.clip = GuideAssets.Clip("SFX_Underwater");
        loop.loop = true;
        loop.playOnAwake = false;
        loop.spatialBlend = 0f;
        loop.volume = 0f;
        fx.underwaterLoop = loop;

        // Bubbles: around the face (under the camera) and from both hands.
        var bubbles = new List<ParticleSystem>();
        Camera cam = Camera.main;
        if (cam != null) bubbles.Add(Bubbles(cam.transform, new Vector3(0f, -0.25f, 0.3f), 3f, 0.15f));
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == "Left Controller" || t.name == "Right Controller") bubbles.Add(Bubbles(t, Vector3.zero, 1.5f, 0.03f));
        fx.bubbles = bubbles.ToArray();

        // Light rays (follow the player under water).
        var rays = new GameObject("LightRays");
        rays.transform.SetParent(root.transform, false);
        rays.AddComponent<MeshFilter>().sharedMesh = SeaAssets.Rays();
        var mr = rays.AddComponent<MeshRenderer>();
        mr.sharedMaterial = SeaAssets.Mat("SE_LightRay");
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        rays.SetActive(false);
        fx.rays = rays.transform;

        // A very light haze above water: keeps the fog shaders in the Quest build (they are needed under water).
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = new Color(0.74f, 0.84f, 0.92f);
        RenderSettings.fogDensity = 0.002f;

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log($"Sea 2: swim when the head goes under y = {sea.waterY:F2} (walk again where the water is < 1.3 m deep). " +
                  $"Underwater: fog, blue light, muffled ambience ({fx.muffled.Length} sources) + loop, {bubbles.Count} bubble emitters, " +
                  "light rays, first-dive voice. Light haze above water (Lighting > Environment > Fog). Save with Cmd + S.");
    }

    static ParticleSystem Bubbles(Transform parent, Vector3 local, float rate, float radius)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            if (parent.GetChild(i).name == "SeaBubbles") Undo.DestroyObjectImmediate(parent.GetChild(i).gameObject);
        var go = new GameObject("SeaBubbles");
        Undo.RegisterCreatedObjectUndo(go, "Bubbles");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.025f);
        main.gravityModifier = -0.03f;                                // negative = they rise slowly
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 20;
        var em = ps.emission;
        em.rateOverTime = rate;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = radius;
        var noise = ps.noise;                                         // a little wobble
        noise.enabled = true;
        noise.strength = 0.04f;
        noise.frequency = 0.6f;
        noise.quality = ParticleSystemNoiseQuality.Low;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = SeaAssets.Mat("SE_Bubble");
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    // ===================================================================== Sea 3
    [MenuItem("Tools/Ocean Explorer/Sea 3 - Guided boat ride")]
    static void BoatTool()
    {
        Sea sea = Sea.Get();
        var area = Object.FindAnyObjectByType<TeleportationArea>();
        if (sea == null || area == null) { if (area == null) Debug.LogError("Sea 3: no Teleportation Area in the scene."); return; }
        SeaAssets.Setup();
        Undo.SetCurrentGroupName("Boat ride");
        GuideAssets.Remove("BoatRide");
        SeaTrash lists = Lists();

        var avoid = new List<Vector3>();
        foreach (string n in new[] { "RescueTurtle", "Anchor_Shore" })
        {
            Transform t = RemovePlaceholders.FindInScene(n);
            if (t != null) avoid.Add(t.position);
        }
        foreach (GameObject g in lists.shore) if (g != null) avoid.Add(g.transform.position);

        // ---- Shore dock (0.7 - 1.6 m of water, nearest to the beach) and the polluted area (deep, 16 - 30 m out) ----
        var docks = new List<Vector3>();
        for (float x = -30f; x <= 30f; x += 0.5f)
            for (float z = -30f; z <= 30f; z += 0.5f)
            {
                var p = new Vector3(sea.beach.x + x, sea.waterY, sea.beach.z + z);
                float d = sea.Depth(p);
                if (d < 0.7f || d > 1.6f || sea.InWreck(p, 6f) || !sea.OnTerrain(p)) continue;
                if (avoid.Exists(a => Flat(a, p) < 3f)) continue;
                docks.Add(p);
            }
        docks.Sort((a, b) => Flat(a, sea.beach).CompareTo(Flat(b, sea.beach)));
        Vector3 dock = Vector3.zero, stop = Vector3.zero;
        bool found = false;
        foreach (Vector3 dk in docks)
        {
            if (FindStop(sea, dk, out stop))
            {
                Vector3 h = FlatDir(stop - dk);
                if (sea.Depth(dk + h * 1.6f) < 0.4f || sea.Depth(dk - h * 1.6f) < 0.4f) continue;   // the whole boat floats
                dock = dk;
                found = true;
                break;
            }
        }
        if (!found) { Debug.LogError("Sea 3: no shore dock + deep sea area found on the Terrain."); return; }
        Vector3 heading = FlatDir(stop - dock);

        // ---- Wreck dock: water beside the wreck, nearest to the deck ----
        Transform deckT = RemovePlaceholders.FindInScene("Anchor_Deck");
        if (deckT == null) deckT = RemovePlaceholders.FindInScene("ZoneTeleport_Boat");
        Vector3 deck = deckT != null ? deckT.position : sea.wreck.center;
        Vector3 wdock = Vector3.zero, wdir = Vector3.zero;
        float best = float.MaxValue;
        for (int i = 0; i < 24; i++)
        {
            float a = i * Mathf.PI * 2f / 24f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (float r = 1f; r < 40f; r += 0.5f)
            {
                Vector3 p = new Vector3(sea.wreck.center.x, sea.waterY, sea.wreck.center.z) + dir * r;
                if (sea.InWreck(p, 1.2f)) continue;
                if (sea.Depth(p) < 0.8f || !sea.OnTerrain(p)) break;
                if (Flat(p, deck) < best) { best = Flat(p, deck); wdock = p; wdir = dir; }
                break;
            }
        }
        var back = new List<Vector3>();
        if (best < float.MaxValue)
        {
            Vector3 approach = wdock + wdir * (sea.Depth(wdock + wdir * 6f) >= 0.8f ? 6f : 3f);
            if (Crosses(sea, stop, approach))                      // go around the wreck
            {
                Vector3 mid = FlatDir(FlatDir(stop - sea.wreck.center) + FlatDir(approach - sea.wreck.center));
                back.Add(new Vector3(sea.wreck.center.x, sea.waterY, sea.wreck.center.z) + mid * (new Vector2(sea.wreck.extents.x, sea.wreck.extents.z).magnitude + 6f));
            }
            back.Add(approach);
            back.Add(wdock);
        }
        else back.Add(dock);                                       // no place at the wreck: back to the shore

        // ---- Build the boat ----
        var root = new GameObject("BoatRide");
        Undo.RegisterCreatedObjectUndo(root, "Boat ride");
        root.transform.SetParent(GuideAssets.Root(), false);
        root.transform.SetPositionAndRotation(dock, Quaternion.LookRotation(heading, Vector3.up));
        var rb = root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        GameObject model = SeaAssets.InstantiateModel("RowBoat", root.transform);
        model.name = "Model";
        Transform front = PolishAssets.Find(model.transform, "Front");
        if (front != null) PolishAssets.TurnToFront(model.transform, front, heading);
        PolishAssets.FitOnPoint(model.transform, PolishAssets.Bounds(model).size.y, dock + Vector3.down * 0.18f);   // keel under the water
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;

        Transform seatM = PolishAssets.Find(model.transform, "Seat"), floorM = PolishAssets.Find(model.transform, "Floor");
        float floorY = floorM != null ? floorM.position.y : sea.waterY + 0.05f;
        var seat = new GameObject("Seat").transform;
        seat.SetParent(root.transform, false);
        seat.position = seatM != null ? seatM.position : dock - heading * 0.55f + Vector3.up * (floorY - dock.y);

        var floor = new GameObject("Floor");
        floor.transform.SetParent(root.transform, false);
        var fc = floor.AddComponent<BoxCollider>();
        Vector3 fl = floorM != null ? root.transform.InverseTransformPoint(floorM.position) : new Vector3(0f, floorY - dock.y, -0.2f);
        fc.center = new Vector3(0f, fl.y - 0.025f, fl.z);                       // the floor boards (Blender -Y front = Unity +Z)
        fc.size = new Vector3(0.72f, 0.05f, 1.9f);

        int bits = new SerializedObject(area).FindProperty("m_InteractionLayers").FindPropertyRelative("m_Bits").intValue;
        SetupAnchors.Make(root.transform, "Anchor_Boat", seat.position, heading, area.gameObject.layer, bits);
        Transform anchorT = root.transform.Find("Anchor_Boat");
        anchorT.localScale = Vector3.one * 0.7f;

        var crates = new List<SortingBin>();
        foreach (string type in new[] { "Plastic", "Glass", "Metal" })
        {
            Transform slot = PolishAssets.Find(model.transform, "Slot_" + type);
            if (slot != null) crates.Add(Crate(root.transform, slot.position, heading, type));
        }

        var ride = root.AddComponent<BoatRide>();
        ride.model = model.transform;
        ride.seat = seat;
        ride.anchor = anchorT.GetComponent<TeleportationAnchor>();
        ride.crates = crates.ToArray();
        ride.toSea = new[] { stop };
        ride.toWreck = back.ToArray();
        ride.voice = Object.FindAnyObjectByType<PollutionAudio>();
        ride.startVoice = GuideAssets.Clip("Voice_BoatStart");
        ride.cleanVoice = GuideAssets.Clip("Voice_SeaClean");

        // ---- Floating trash around the stop ----
        Transform group = Group(lists, "Sea");
        Vector3 right = Vector3.Cross(Vector3.up, heading);
        var offsets = new[] { new Vector2(1.5f, -0.5f), new Vector2(-1.5f, 0.1f), new Vector2(1.6f, 0.9f),
                              new Vector2(-1.55f, -1.0f), new Vector2(0.45f, 2.2f), new Vector2(-0.45f, -2.3f) };
        string[] kinds = { "Trash_Plastic", "Trash_Plastic_Bag", "Trash_Metal", "Trash_Glass", "Trash_Plastic_Net", "Trash_Metal_Crushed" };
        var seaPieces = new List<GameObject>();
        for (int i = 0; i < offsets.Length; i++)
        {
            Vector3 p = stop + right * offsets[i].x + heading * offsets[i].y;
            if (sea.Depth(p) < 0.5f) continue;
            GameObject g = Piece(kinds[i], group, p, i * 61f, true, sea);
            if (g != null) seaPieces.Add(g);
        }
        Undo.RecordObject(lists, "Sea trash");
        lists.sea = seaPieces.ToArray();

        var hint = Object.FindAnyObjectByType<IdleHint>();
        if (hint != null) { Undo.RecordObject(hint, "Sea hint"); hint.hintSea = GuideAssets.Clip("Voice_Hint_Sea"); }

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log($"Sea 3: rowing boat at {dock} ({Flat(dock, sea.beach):F1} m from the beach), polluted area at {stop} " +
                  $"({Flat(dock, stop):F1} m out, {sea.Depth(stop):F1} m deep), {seaPieces.Count} floating pieces, " +
                  $"back to the wreck in {back.Count} point(s). Teleport onto the circle in the boat to start. Save with Cmd + S.");
    }

    /// <summary>The polluted area: deep water 16 - 30 m from the dock, the way there stays in the water, far from the wreck.</summary>
    static bool FindStop(Sea sea, Vector3 dock, out Vector3 stop)
    {
        stop = Vector3.zero;
        float bestScore = float.MinValue;
        for (int i = 0; i < 32; i++)
        {
            float a = i * Mathf.PI * 2f / 32f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (float r = 16f; r <= 30f; r += 3.5f)
            {
                Vector3 p = dock + dir * r;
                float d = sea.Depth(p);
                if (d < 1.5f || !sea.OnTerrain(p) || sea.InWreck(p, 8f)) continue;
                bool ok = true;
                for (float s = 1f; s < r && ok; s += 1f)
                    if (sea.Depth(dock + dir * s) < 0.5f || sea.InWreck(dock + dir * s, 3f)) ok = false;
                if (!ok) continue;
                float score = Mathf.Min(d, 4f) + 0.15f * Flat(p, sea.beach);
                if (score > bestScore) { bestScore = score; stop = p; }
            }
        }
        return bestScore > float.MinValue;
    }

    static bool Crosses(Sea sea, Vector3 a, Vector3 b)
    {
        for (float t = 0f; t <= 1f; t += 0.05f)
            if (sea.InWreck(Vector3.Lerp(a, b, t), 1.5f)) return true;
        return false;
    }

    /// <summary>One compartment of the crate: trigger + SortingBin + small label on the side facing the player.</summary>
    static SortingBin Crate(Transform root, Vector3 top, Vector3 heading, string type)
    {
        var go = new GameObject("Crate_" + type);
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(top + Vector3.down * 0.12f, Quaternion.LookRotation(heading, Vector3.up));
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(0.2f, 0.5f, 0.38f);
        box.center = new Vector3(0f, 0.1f, 0f);
        var bin = go.AddComponent<SortingBin>();
        var so = new SerializedObject(bin);
        so.FindProperty("acceptedTag").stringValue = type;
        so.ApplyModifiedPropertiesWithoutUndo();

        var label = new GameObject("Label");
        label.transform.SetParent(go.transform, false);
        label.transform.localPosition = new Vector3(0f, 0.07f, -0.205f);    // on the wall facing the seat
        label.transform.localRotation = Quaternion.identity;                 // read from -Z = from the seat
        var tmp = label.AddComponent<TextMeshPro>();
        tmp.text = type == "Plastic" ? "PLASTIQUE" : type == "Glass" ? "VERRE" : "MÉTAL";
        tmp.fontSize = 0.28f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.rectTransform.sizeDelta = new Vector2(0.2f, 0.06f);
        tmp.color = Color.white;
        return bin;
    }
}
