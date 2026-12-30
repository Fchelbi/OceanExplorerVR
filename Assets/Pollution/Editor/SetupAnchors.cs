using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Guide 3 - Teleport anchors and controls card), for Pollution_Demo.
///   1. Three teleport anchors (XR Teleportation Anchor + glowing Blender circle + AnchorGlow), in Guide/Anchors:
///        Anchor_Bins  in front of the beach bins, looking at them;
///        Anchor_Shore on the sand at the water's edge, looking at the boat;
///        Anchor_Deck  on the deck of the wreck, looking at the boat bins.
///      Same layer and interaction layer as ZoneTeleport_Beach, so the teleport ray already works with them.
///      "Match orientation = Target Up And Forward": after the teleport you look where the chevron points.
///   2. "ControlsCard" on the Right Controller: G = prendre, I = téléporter, Shift + I = marcher (F / B = hide).
/// Run it again to rebuild. Undo with Cmd + Z.
/// </summary>
public static class SetupAnchors
{
    [MenuItem("Tools/Ocean Explorer/Guide 3 - Teleport anchors and controls card")]
    internal static void Run()
    {
        var area = Object.FindAnyObjectByType<TeleportationArea>();
        var bins = new List<SortingBin>(Object.FindObjectsByType<SortingBin>(FindObjectsInactive.Exclude));
        if (area == null || bins.Count == 0) { Debug.LogError("SetupAnchors: open Pollution_Demo (it needs the bins and a teleport zone)."); return; }
        GuideAssets.Setup();
        Undo.SetCurrentGroupName("Teleport anchors");
        GuideAssets.Remove("Anchors");
        Physics.SyncTransforms();

        int layer = area.gameObject.layer;
        int bits = new SerializedObject(area).FindProperty("m_InteractionLayers").FindPropertyRelative("m_Bits").intValue;
        var root = new GameObject("Anchors");
        Undo.RegisterCreatedObjectUndo(root, "Anchors");
        root.transform.SetParent(GuideAssets.Root(), false);
        var made = new List<string>();

        // ---- 1. In front of the beach bins ----
        Vector3 binsC = Vector3.zero, front = Vector3.zero;
        foreach (SortingBin b in bins)
        {
            binsC += b.transform.position;
            front += b.TryGetComponent(out BinLid lid) ? b.transform.TransformDirection(lid.frontLocal) : Vector3.zero;
        }
        binsC /= bins.Count;
        front.y = 0f;
        if (front.sqrMagnitude < 1e-4f)
        {
            var spawner = Object.FindAnyObjectByType<TrashSpawner>();
            front = spawner != null ? spawner.transform.position - binsC : Vector3.forward;
            front.y = 0f;
        }
        front.Normalize();
        Vector3 p = Ground(binsC + front * 1.8f);
        Make(root.transform, "Anchor_Bins", p, -front, layer, bits);
        made.Add("Anchor_Bins (in front of the bins)");

        // ---- 2. On the shore, near the boat ----
        GameObject wreck = GameObject.Find("ship-wreck"), water = GameObject.Find("water");
        Terrain terrain = Terrain.activeTerrain;
        if (wreck != null && water != null && terrain != null)
        {
            float waterY = SpreadReef.WaterSurfaceY(water);
            Vector3 w = SpreadReef.BoundsOf(wreck).center;
            Vector3 dir = binsC - w; dir.y = 0f;
            float len = dir.magnitude; dir /= Mathf.Max(len, 1e-4f);
            for (float d = 0f; d < len; d += 0.25f)
            {
                Vector3 q = w + dir * d;
                if (SpreadReef.FloorY(terrain, q) < waterY + 0.1f) continue;      // still in the water
                q += dir * 0.8f;                                                     // a bit up on the sand
                Make(root.transform, "Anchor_Shore", Ground(q), -dir, layer, bits);
                made.Add("Anchor_Shore (water's edge, looking at the boat)");
                break;
            }
        }

        // ---- 3. On the deck ----
        Transform zone = RemovePlaceholders.FindInScene("ZoneTeleport_Boat");
        GameObject boatBin = GameObject.Find("Boat_Bin_Glass");
        if (zone != null)
        {
            Vector3 look = boatBin != null ? boatBin.transform.position - zone.position : zone.forward;
            look.y = 0f;
            look = look.sqrMagnitude > 1e-4f ? look.normalized : Vector3.forward;
            Vector3 q = zone.position - look * 0.3f;
            Make(root.transform, "Anchor_Deck", new Vector3(q.x, zone.position.y + 0.005f, q.z), look, layer, bits);
            made.Add("Anchor_Deck (on the wreck, looking at the boat bins)");
        }

        // ---- Controls card on the right wrist ----
        string card = ControlsCard();

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log($"SetupAnchors: {made.Count} teleport anchors: {string.Join(", ", made)}. {card} Save with Cmd + S.");
    }

    /// <summary>The sand under p (Terrain), else the highest solid ground (not triggers, not moving objects).</summary>
    static Vector3 Ground(Vector3 p)
    {
        Terrain sand = Terrain.activeTerrain;
        if (sand != null) return new Vector3(p.x, SpreadReef.FloorY(sand, p), p.z);   // not on an umbrella or a palm
        if (Physics.Raycast(new Vector3(p.x, p.y + 20f, p.z), Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore)
            && hit.rigidbody == null)
            return hit.point;
        Terrain t = Terrain.activeTerrain;
        return t != null ? new Vector3(p.x, SpreadReef.FloorY(t, p), p.z) : p;
    }

    internal static void Make(Transform parent, string name, Vector3 pos, Vector3 look, int layer, int bits)
    {
        var go = new GameObject(name) { layer = layer };
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos + Vector3.up * 0.01f, Quaternion.LookRotation(look, Vector3.up));

        GameObject pad = GuideAssets.InstantiateModel("TeleportPad", go.transform);
        Transform frontMark = PolishAssets.Find(pad.transform, "Front");
        if (frontMark != null) PolishAssets.TurnToFront(pad.transform, frontMark, look);   // chevron = view direction
        // The circle stays on the Default layer (always drawn); only the root (collider) is on the Teleport layer.

        var box = go.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.02f, 0f);
        box.size = new Vector3(1.05f, 0.04f, 1.05f);

        var anchor = go.AddComponent<TeleportationAnchor>();
        anchor.matchOrientation = MatchOrientation.TargetUpAndForward;
        var so = new SerializedObject(anchor);
        so.FindProperty("m_InteractionLayers").FindPropertyRelative("m_Bits").intValue = bits;
        so.ApplyModifiedPropertiesWithoutUndo();

        go.AddComponent<AnchorGlow>().pad = pad.transform;
    }

    static string ControlsCard()
    {
        Transform rightHand = null;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == "Right Controller" && t.parent != null && t.parent.name == "Camera Offset") rightHand = t;
        if (rightHand == null) return "No Right Controller found: no controls card.";
        Transform old = rightHand.Find("ControlsCard");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        // 240 x 170 canvas units x 0.00025 = 6 x 4.3 cm, like the left wrist panel.
        var go = new GameObject("ControlsCard", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(Image));
        Undo.RegisterCreatedObjectUndo(go, "Controls card");
        go.transform.SetParent(rightHand, false);
        go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = new Vector2(240, 170);
        rect.localScale = Vector3.one * 0.00025f;
        rect.localPosition = new Vector3(0f, 0.03f, -0.06f);
        rect.localRotation = Quaternion.Euler(45f, 0f, 0f);
        go.GetComponent<Image>().color = new Color(0.02f, 0.15f, 0.30f, 0.85f);
        go.AddComponent<WristPanelVisibility>();
        go.AddComponent<ControlsCard>().canvas = go.GetComponent<Canvas>();

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var tmp = textGo.AddComponent<TextMeshProUGUI>();
        tmp.text = "<b><color=#99E6FF>Commandes</color></b>\n" +
                   "<color=#FFD966>G</color> : prendre / lâcher\n" +
                   "<color=#FFD966>I</color> : téléporter\n" +
                   "<color=#FFD966>Shift + I</color> : marcher\n" +
                   "<size=70%><color=#AAAAAA>F ou bouton B : cacher</color></size>";
        tmp.fontSize = 22;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.rectTransform.sizeDelta = new Vector2(224, 160);
        return "ControlsCard on the Right Controller (F or B button to hide).";
    }
}
