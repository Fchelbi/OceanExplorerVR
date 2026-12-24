using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Apply test fixes) for Pollution_Demo, after the first tests:
///   1. desktop test controls (DesktopControls object);
///   2. seagulls: a random call every 6-12 s instead of a loop;
///   3. trash detector quieter;
///   4. wrist panel half size, clear only when you look at it;
///   5. reef: darker grey at the start (the brighter colors are in ReefHealth).
/// Only my objects are changed. Undo with Cmd + Z.
/// </summary>
public static class ApplyTestFixes
{
    [MenuItem("Tools/Ocean Explorer/Apply test fixes")]
    static void Run()
    {
        Undo.SetCurrentGroupName("Apply test fixes");
        var done = new System.Collections.Generic.List<string>();

        // 1. Desktop controls
        if (Object.FindAnyObjectByType<DesktopControls>(FindObjectsInactive.Include) == null)
        {
            var go = new GameObject("DesktopControls");
            Undo.RegisterCreatedObjectUndo(go, "Desktop controls");
            go.AddComponent<DesktopControls>();
        }
        done.Add("desktop controls");

        // 2. Seagulls
        GameObject gulls = GameObject.Find("Ambient_Seagulls");
        GameObject gameplay = GameObject.Find("Gameplay");
        if (gulls != null && gameplay != null && gulls.TryGetComponent(out AudioSource gullSource))
        {
            SetupAudio.MakeGulls(gullSource, gameplay.transform.position);
            done.Add("seagulls random every 6-12 s");
        }
        else Debug.LogWarning("ApplyTestFixes: Ambient_Seagulls or Gameplay not found (run Set up audio).");

        // 3. Detector quieter
        foreach (TrashDetector d in Object.FindObjectsByType<TrashDetector>(FindObjectsInactive.Include))
        {
            Undo.RecordObject(d, "Detector volume");
            d.volume = 0.15f;
            done.Add("detector volume 0.15");
        }

        // 4. Wrist panel
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.name != "WristPanel" || !t.gameObject.scene.IsValid()) continue;
            Undo.RecordObject(t, "Wrist panel");
            t.localScale = Vector3.one * 0.00025f;               // 6 x 3.5 cm
            t.localPosition = new Vector3(0f, 0.03f, -0.06f);
            if (t.GetComponent<CanvasGroup>() == null) Undo.AddComponent<CanvasGroup>(t.gameObject);
            if (t.GetComponent<WristPanelVisibility>() == null) Undo.AddComponent<WristPanelVisibility>(t.gameObject);
            done.Add("wrist panel half size + look to show");
        }

        // 5. Reef: darker dead color (private field -> SerializedObject)
        foreach (ReefHealth reef in Object.FindObjectsByType<ReefHealth>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(reef);
            so.FindProperty("deadColor").colorValue = new Color(0.32f, 0.32f, 0.30f);
            so.ApplyModifiedProperties();
            done.Add("reef darker grey");
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log("ApplyTestFixes: " + string.Join(", ", done) + ". Save with Cmd + S.");
    }
}
