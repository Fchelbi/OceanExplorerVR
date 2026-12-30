using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Shows WHAT the player aims at: a small floating label above the trash, facing the player, e.g.
///     Sac plastique
///     PLASTIQUE → poubelle jaune        (in the color of the bin)
///   - VR (headset or XR Interaction Simulator): the trash HOVERED by a Near-Far Interactor (ray or hand).
///   - Desktop mode: the trash in the crosshair (DesktopControls.AimTarget).
/// One label for the whole scene (one TextMeshPro, made in code), searched 10 times per second: light for Quest.
/// </summary>
public class TrashTypeLabel : MonoBehaviour
{
    [Tooltip("Height of the label above the top of the trash (metres).")]
    public float height = 0.15f;
    [Tooltip("Font size of the 3D text (1 = about 10 cm per line).")]
    public float fontSize = 0.9f;

    static readonly string[] TrashTags = { "Plastic", "Glass", "Metal" };

    readonly List<NearFarInteractor> hands = new List<NearFarInteractor>();
    TextMeshPro text;
    GameObject shown;
    float nextSearch;

    /// <summary>French name of the object and its bin, from the prefab name (Trash_Plastic_Bag(Clone) → "Sac plastique").</summary>
    public static (string name, string type, string bin, Color color) Describe(GameObject trash)
    {
        string n = trash != null ? trash.name : "";
        string name =
            n.StartsWith("Trash_Plastic_Bag") ? "Sac plastique" :
            n.StartsWith("Trash_Plastic_Cup") ? "Gobelet avec paille" :
            n.StartsWith("Trash_Plastic_Net") ? "Filet de pêche (nylon)" :
            n.StartsWith("Trash_Plastic") ? "Bouteille en plastique" :
            n.StartsWith("Trash_Glass_Jar") ? "Bocal en verre" :
            n.StartsWith("Trash_Glass") ? "Bouteille en verre" :
            n.StartsWith("Trash_Metal_Crushed") ? "Canette écrasée" :
            n.StartsWith("Trash_Metal") ? "Canette" : "Déchet";
        switch (trash != null ? trash.tag : "")
        {
            case "Plastic": return (name, "PLASTIQUE", "poubelle jaune", new Color(1f, 0.82f, 0.25f));
            case "Glass": return (name, "VERRE", "poubelle verte", new Color(0.36f, 0.89f, 0.48f));
            case "Metal": return (name, "MÉTAL", "poubelle bleue", new Color(0.31f, 0.66f, 1f));
            default: return (name, "", "", Color.white);
        }
    }

    void Start()
    {
        hands.AddRange(FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include));

        var go = new GameObject("AimLabel");
        go.transform.SetParent(transform, false);
        text = go.AddComponent<TextMeshPro>();
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = new Vector2(3f, 0.5f);
        text.outlineWidth = 0.25f;                   // dark outline: readable on the sand and the sky
        text.outlineColor = new Color32(0, 0, 0, 255);
        go.SetActive(false);
    }

    void LateUpdate()
    {
        if (Time.time >= nextSearch)
        {
            nextSearch = Time.time + 0.1f;
            GameObject aim = DesktopControls.AimTarget != null && IsTrash(DesktopControls.AimTarget)
                ? DesktopControls.AimTarget : HoveredTrash();
            if (aim != shown) Show(aim);
        }
        if (shown == null) { if (text.gameObject.activeSelf) text.gameObject.SetActive(false); return; }

        // Above the trash, turned toward the eyes (TextMeshPro is read from its -Z side).
        Camera cam = Camera.main;
        Vector3 top = shown.transform.position + Vector3.up * height;
        Collider col = shown.GetComponentInChildren<Collider>();
        if (col != null) top = new Vector3(col.bounds.center.x, col.bounds.max.y + height, col.bounds.center.z);
        text.transform.position = top;
        if (cam != null) text.transform.rotation = Quaternion.LookRotation(top - cam.transform.position, Vector3.up);
    }

    void Show(GameObject trash)
    {
        shown = trash;
        if (trash == null) { text.gameObject.SetActive(false); return; }
        var d = Describe(trash);
        text.text = $"{d.name}\n<color=#{ColorUtility.ToHtmlStringRGB(d.color)}><b>{d.type}</b> → {d.bin}</color>";
        text.gameObject.SetActive(true);
    }

    /// <summary>The first trash hovered by a hand (not already held or in a boat bin).</summary>
    GameObject HoveredTrash()
    {
        foreach (NearFarInteractor hand in hands)
        {
            if (hand == null || !hand.isActiveAndEnabled) continue;
            foreach (var h in hand.interactablesHovered)
            {
                if (h == null || h.transform == null) continue;
                GameObject g = h.transform.gameObject;
                if (!IsTrash(g)) continue;
                if (g.TryGetComponent(out XRGrabInteractable grab) && grab.isSelected) continue;
                return g;
            }
        }
        return null;
    }

    static bool IsTrash(GameObject g)
    {
        foreach (string t in TrashTags) if (g.CompareTag(t)) return true;
        return false;
    }
}
