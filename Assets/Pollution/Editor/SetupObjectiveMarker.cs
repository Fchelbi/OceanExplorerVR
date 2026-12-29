using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Guide 1 - Objective marker and voice hints), for Pollution_Demo.
/// Creates Guide/ObjectiveMarker: the yellow Blender arrow + the pulse ring (ObjectiveMarker) and the voice
/// hints after 20 s without progress (IdleHint), connected to GuidedPath and PollutionAudio.
/// Run it again to rebuild. Undo with Cmd + Z.
/// </summary>
public static class SetupObjectiveMarker
{
    [MenuItem("Tools/Ocean Explorer/Guide 1 - Objective marker and voice hints")]
    static void Run()
    {
        var guide = Object.FindAnyObjectByType<GuidedPath>();
        var voice = Object.FindAnyObjectByType<PollutionAudio>();
        if (guide == null || voice == null)
        {
            Debug.LogError("SetupObjectiveMarker: open Pollution_Demo (it needs GuidedPath and PollutionAudio).");
            return;
        }
        GuideAssets.Setup();
        Undo.SetCurrentGroupName("Objective marker");
        GuideAssets.Remove("ObjectiveMarker");

        var root = new GameObject("ObjectiveMarker");
        Undo.RegisterCreatedObjectUndo(root, "Objective marker");
        root.transform.SetParent(GuideAssets.Root(), false);
        GameObject arrow = GuideAssets.InstantiateModel("MarkerArrow", root.transform);
        GameObject ring = GuideAssets.InstantiateModel("MarkerRing", root.transform);

        var marker = root.AddComponent<ObjectiveMarker>();
        marker.guide = guide;
        marker.arrow = arrow.transform;
        marker.ring = ring.transform;
        marker.ringRenderer = ring.GetComponentInChildren<Renderer>();

        var hint = root.AddComponent<IdleHint>();
        hint.guide = guide;
        hint.voice = voice;
        hint.hintDetector = GuideAssets.Clip("Voice_Hint_Detector");
        hint.hintTrash = GuideAssets.Clip("Voice_Hint_Trash");
        hint.hintBin = GuideAssets.Clip("Voice_Hint_Bin");
        hint.hintBoat = GuideAssets.Clip("Voice_Hint_Boat");
        hint.hintDive = GuideAssets.Clip("Voice_Hint_Dive");

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log("SetupObjectiveMarker: yellow arrow + pulse ring over the next target, voice hint after 20 s without progress. Save with Cmd + S.");
    }
}
