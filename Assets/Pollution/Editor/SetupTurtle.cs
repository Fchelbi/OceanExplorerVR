using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Guide 4 - Turtle trapped in a net), for Pollution_Demo.
/// Creates Guide/RescueTurtle at the water's edge (wet sand), about 8 m from the player start, away from the bins:
///   - the Reef Kit turtle (Blender, 1.4 x bigger: an adult), turned toward the sea;
///   - the Blender fishing net over it: Rigidbody (kinematic), Box Collider, XR Grab Interactable
///     (dynamic attach = grabbed where the hand touches it, Default interaction layer like the detector);
///   - TurtleRescue: struggle, freed when the net is grabbed, happy sound + "Merci ! Tu as sauvé une tortue.",
///     swims away into the sea. GuidedPath shows it as a bonus on the final screen.
/// Run it again to rebuild (a new random-free spot: same rules, same result). Undo with Cmd + Z.
/// </summary>
public static class SetupTurtle
{
    const string TurtleModel = "Assets/Pollution/ReefKit/Models/Turtle.fbx";

    [MenuItem("Tools/Ocean Explorer/Guide 4 - Turtle trapped in a net")]
    static void Run()
    {
        Terrain terrain = Terrain.activeTerrain;
        GameObject water = GameObject.Find("water"), gameplay = GameObject.Find("Gameplay");
        if (terrain == null || water == null || gameplay == null) { Debug.LogError("SetupTurtle: open Pollution_Demo (Terrain, water, Gameplay)."); return; }
        GuideAssets.Setup();
        Undo.SetCurrentGroupName("Rescue turtle");
        GuideAssets.Remove("RescueTurtle");

        // ---- Where: wet sand (just above the water), ~8 m from the player, away from bins, wreck, shore anchor ----
        float waterY = SpreadReef.WaterSurfaceY(water);
        Vector3 beach = gameplay.transform.position;
        Vector3 player = Camera.main != null ? Camera.main.transform.position : beach;
        GameObject wreck = GameObject.Find("ship-wreck");
        Bounds wreckB = wreck != null ? SpreadReef.BoundsOf(wreck) : new Bounds(Vector3.one * 1e6f, Vector3.zero);
        wreckB.Expand(4f);
        Transform shoreAnchor = RemovePlaceholders.FindInScene("Anchor_Shore");
        var bins = Object.FindObjectsByType<SortingBin>(FindObjectsInactive.Exclude);

        Vector3 best = Vector3.zero;
        float bestScore = float.MaxValue;
        for (float x = -25f; x <= 25f; x += 0.5f)
        for (float z = -25f; z <= 25f; z += 0.5f)
        {
            var p = new Vector3(beach.x + x, 0f, beach.z + z);
            p.y = SpreadReef.FloorY(terrain, p);
            float above = p.y - waterY;
            if (above < 0.03f || above > 0.3f) continue;                      // wet sand only
            float dPlayer = Flat(p, player);
            if (dPlayer < 5f || wreckB.Contains(new Vector3(p.x, wreckB.center.y, p.z))) continue;
            if (shoreAnchor != null && Flat(p, shoreAnchor.position) < 2.5f) continue;
            bool nearBin = false;
            foreach (SortingBin b in bins) if (Flat(p, b.transform.position) < 5f) { nearBin = true; break; }
            if (nearBin) continue;
            float score = Mathf.Abs(dPlayer - 8f);
            if (score < bestScore) { bestScore = score; best = p; }
        }
        if (bestScore == float.MaxValue) { Debug.LogError("SetupTurtle: no wet sand found near the beach."); return; }

        // Sea direction = where the sand goes down the most (16 directions, 2 m away).
        Vector3 sea = Vector3.forward;
        float lowest = float.MaxValue;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI / 8f;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            float y = SpreadReef.FloorY(terrain, best + d * 2f);
            if (y < lowest) { lowest = y; sea = d; }
        }

        // ---- Build ----
        var root = new GameObject("RescueTurtle");
        Undo.RegisterCreatedObjectUndo(root, "Rescue turtle");
        root.transform.SetParent(GuideAssets.Root(), false);
        root.transform.SetPositionAndRotation(best, Quaternion.LookRotation(sea, Vector3.up));

        var turtle = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(TurtleModel));
        PrefabUtility.UnpackPrefabInstance(turtle, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        turtle.name = "Turtle";
        turtle.transform.SetParent(root.transform, false);
        turtle.transform.localScale *= 1.4f;
        Transform head = PolishAssets.Find(turtle.transform, "Head");
        if (head != null) PolishAssets.TurnToFront(turtle.transform, head, sea);       // head toward the sea
        PolishAssets.FitOnPoint(turtle.transform, PolishAssets.Bounds(turtle).size.y, best + Vector3.down * 0.02f);
        foreach (Renderer r in turtle.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;

        GameObject net = GuideAssets.InstantiateModel("FishingNet", root.transform);
        net.name = "Net";
        Bounds tb = PolishAssets.LocalBounds(root.transform, turtle), nb = PolishAssets.LocalBounds(root.transform, net);
        float s = Mathf.Max(tb.size.x / Mathf.Max(nb.size.x, 1e-3f), tb.size.z / Mathf.Max(nb.size.z, 1e-3f)) * 1.15f;
        net.transform.localScale *= Mathf.Max(s, 0.5f);
        nb = PolishAssets.LocalBounds(root.transform, net);
        net.transform.localPosition += new Vector3(tb.center.x - nb.center.x, tb.min.y - nb.min.y, tb.center.z - nb.center.z);

        Bounds own = PolishAssets.LocalBounds(net.transform, net);
        var box = net.AddComponent<BoxCollider>();
        box.center = own.center;
        box.size = Vector3.Max(own.size, Vector3.one * 0.05f);
        var rb = net.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var grab = net.AddComponent<XRGrabInteractable>();
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.useDynamicAttach = true;
        grab.throwOnDetach = false;

        var rescue = root.AddComponent<TurtleRescue>();
        rescue.turtle = turtle.transform;
        rescue.net = grab;
        rescue.voice = Object.FindAnyObjectByType<PollutionAudio>();
        rescue.happySound = GuideAssets.Clip("SFX_TurtleHappy");
        rescue.thanksVoice = GuideAssets.Clip("Voice_TurtleSaved");
        rescue.seaDirection = sea;
        rescue.waterY = waterY;

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log($"SetupTurtle: turtle in a net at {best} ({Flat(best, player):F1} m from the player start), facing the sea. " +
                  "Grab the net to free it (G in desktop mode). Save with Cmd + S.");
    }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
}
