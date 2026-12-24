using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Set up guided path). For the Pollution_Demo scene.
/// Creates:
///   - "WristPanel" on the Left Controller: a small World Space canvas (12 x 7 cm) with the step and the counter;
///   - "GuidedPath" with the GuidedPath script and the hidden "FinalScreen" (80 x 50 cm canvas, shown at the end).
/// Run it again to rebuild them. Undo with Cmd + Z.
/// </summary>
public static class SetupGuidedPath
{
    static readonly Color PanelColor = new Color(0.02f, 0.15f, 0.30f, 0.85f);   // deep sea blue, a bit transparent

    [MenuItem("Tools/Ocean Explorer/Set up guided path")]
    static void Run()
    {
        Transform leftHand = null;   // the one of the XR Origin (under Camera Offset)
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == "Left Controller" && t.parent != null && t.parent.name == "Camera Offset") leftHand = t;
        if (leftHand == null) { Debug.LogError("SetupGuidedPath: no 'Left Controller' (XR Origin) in the scene."); return; }

        Undo.SetCurrentGroupName("Set up guided path");
        foreach (string old in new[] { "WristPanel", "GuidedPath" })
        {
            Transform t = FindByName(old);
            if (t != null) Undo.DestroyObjectImmediate(t.gameObject);
        }

        // ---------- Wrist panel ----------
        // 240 x 140 canvas units * 0.00025 = 6 x 3.5 cm (a big watch). Above the back of the left hand, tilted toward the eyes.
        Canvas wrist = MakeCanvas("WristPanel", leftHand, new Vector2(240, 140), 0.00025f);
        wrist.gameObject.AddComponent<CanvasGroup>();
        wrist.gameObject.AddComponent<WristPanelVisibility>();   // clear only when you look at your wrist
        wrist.transform.localPosition = new Vector3(0f, 0.03f, -0.06f);
        wrist.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
        TMP_Text title = MakeText(wrist.transform, "StepTitle", "Étape 1 / 3", 20, new Vector2(0, 45), new Color(0.6f, 0.9f, 1f));
        TMP_Text step = MakeText(wrist.transform, "StepText", "1. Nettoie la plage", 26, new Vector2(0, 5), Color.white);
        TMP_Text counter = MakeText(wrist.transform, "Counter", "Déchets : 0 / 0", 22, new Vector2(0, -42), new Color(1f, 0.85f, 0.4f));

        // ---------- Guided path + final screen ----------
        var root = new GameObject("GuidedPath");
        Undo.RegisterCreatedObjectUndo(root, "Set up guided path");
        Canvas final = MakeCanvas("FinalScreen", root.transform, new Vector2(800, 500), 0.001f);   // 80 x 50 cm
        TMP_Text finalText = MakeText(final.transform, "FinalText", "Récif sauvé : 100 %", 40, Vector2.zero, Color.white);
        finalText.rectTransform.sizeDelta = new Vector2(740, 450);
        final.gameObject.SetActive(false);

        GuidedPath path = root.AddComponent<GuidedPath>();
        path.stepTitle = title;
        path.stepText = step;
        path.counterText = counter;
        path.finalScreen = final.gameObject;
        path.finalText = finalText;
        path.beachSpawner = Object.FindAnyObjectByType<TrashSpawner>();
        path.reef = Object.FindAnyObjectByType<ReefHealth>(FindObjectsInactive.Include);

        Selection.activeGameObject = wrist.gameObject;
        Debug.Log("SetupGuidedPath: WristPanel on the Left Controller + GuidedPath with the final screen. Save with Cmd + S.");
    }

    /// <summary>A World Space canvas with a blue background. Size in canvas units, scale = metres per unit.</summary>
    static Canvas MakeCanvas(string name, Transform parent, Vector2 size, float scale)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(Image));
        Undo.RegisterCreatedObjectUndo(go, name);
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.localScale = Vector3.one * scale;
        go.GetComponent<Image>().color = PanelColor;
        return canvas;
    }

    static TMP_Text MakeText(Transform parent, string name, string text, float size, Vector2 position, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        var rect = tmp.rectTransform;
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(((RectTransform)parent).sizeDelta.x - 16, size * 1.6f);
        return tmp;
    }

    static Transform FindByName(string name)
    {
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == name && t.gameObject.scene.IsValid()) return t;
        return null;
    }
}
