using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Guide 2 - Fact cards), for Pollution_Demo.
/// Creates Guide/FactCards: one World Space card (50 x 28 cm, deep sea blue like the wrist panel) with a
/// title and a fact, the FactCards script and the chime SFX_FactCard. It appears above a bin after a good sort.
/// Run it again to rebuild. Undo with Cmd + Z.
/// </summary>
public static class SetupFactCards
{
    [MenuItem("Tools/Ocean Explorer/Guide 2 - Fact cards")]
    static void Run()
    {
        if (Object.FindAnyObjectByType<SortingBin>() == null) { Debug.LogError("SetupFactCards: open Pollution_Demo first."); return; }
        Undo.SetCurrentGroupName("Fact cards");
        GuideAssets.Remove("FactCards");

        var root = new GameObject("FactCards");
        Undo.RegisterCreatedObjectUndo(root, "Fact cards");
        root.transform.SetParent(GuideAssets.Root(), false);

        // 500 x 280 canvas units x 0.001 = 50 x 28 cm.
        var cardGo = new GameObject("Card", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(Image));
        cardGo.transform.SetParent(root.transform, false);
        var canvas = cardGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)cardGo.transform;
        rect.sizeDelta = new Vector2(500, 280);
        rect.localScale = Vector3.one * 0.001f;
        cardGo.GetComponent<Image>().color = new Color(0.02f, 0.15f, 0.30f, 0.9f);
        var group = cardGo.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        TMP_Text title = Text(cardGo.transform, "Title", 32, new Vector2(0, 95), new Vector2(470, 60), new Color(0.6f, 0.9f, 1f), FontStyles.Bold);
        TMP_Text body = Text(cardGo.transform, "Fact", 28, new Vector2(0, -25), new Vector2(460, 190), Color.white, FontStyles.Normal);

        var cards = root.AddComponent<FactCards>();
        cards.card = canvas;
        cards.group = group;
        cards.title = title;
        cards.body = body;
        cards.sound = GuideAssets.Clip("SFX_FactCard");

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log("SetupFactCards: a 'Le savais-tu ?' card appears above the bin for 4 s after each good sort. Save with Cmd + S.");
    }

    static TMP_Text Text(Transform parent, string name, float size, Vector2 pos, Vector2 box, Color color, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.rectTransform.anchoredPosition = pos;
        t.rectTransform.sizeDelta = box;
        return t;
    }
}
