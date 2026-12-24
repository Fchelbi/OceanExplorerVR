using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

/// <summary>
/// Makes the arrow keys move the player with the XR Interaction Simulator, without editing the teammate's scripts.
/// Put it on its own empty GameObject (for example "WalkSwimModes"). It does 3 things:
/// 1. Frees the arrow keys: the XR Interaction Simulator uses them to rotate the view, so it blanks those
///    bindings at runtime (binding override, the simulator's asset file is not changed). Look around with the mouse
///    (hold the right mouse button).
/// 2. Chooses the mode every frame and gives it to the teammate's KeyboardCameraMove (which does the moving):
///    - Walk: head above the water and sand under the feet -> slow (beachSpeed), horizontal only.
///    - Swim: head under the water, or no sand under the feet -> fast (swimSpeed), follows where you look.
/// 3. When walking, keeps the feet on the sand (a raycast down, then CharacterController.Move).
/// </summary>
[DefaultExecutionOrder(-50)]   // before KeyboardCameraMove, so its speed is set before it moves
public class WalkSwimModes : MonoBehaviour
{
    [Tooltip("The teammate's KeyboardCameraMove on the XR Origin. Empty: found automatically.")]
    public KeyboardCameraMove mover;

    [Tooltip("Walking speed on the beach (units per second, 1 unit = 1 m).")]
    public float beachSpeed = 4f;

    [Tooltip("Swimming speed underwater.")]
    public float swimSpeed = 300f;

    [Tooltip("Height (Y) of the sea surface. Value from the PlaceOnBeach tool: Water level 6920.788.")]
    public float waterLevel = 6920.8f;

    [Tooltip("Sand must be closer than this under the feet to walk on it (metres).")]
    public float groundSearch = 2f;

    [Tooltip("Blank the simulator's arrow-key rotation so the arrows only move the player.")]
    public bool freeArrowKeys = true;

    CharacterController controller;
    Transform head;
    bool walking;
    bool firstMode = true;
    readonly List<(InputAction action, int index)> overrides = new List<(InputAction, int)>();

    void Start()
    {
        if (mover == null) mover = FindAnyObjectByType<KeyboardCameraMove>();
        if (mover == null) { Debug.LogError("WalkSwimModes: no KeyboardCameraMove in the scene."); enabled = false; return; }
        controller = mover.GetComponent<CharacterController>();
        if (freeArrowKeys) FreeArrowKeys();
    }

    void OnDisable()
    {
        foreach (var (action, index) in overrides)
            if (action != null) action.RemoveBindingOverride(index);
        overrides.Clear();
    }

    void Update()
    {
        if (head == null) head = mover.cameraTransform != null ? mover.cameraTransform : (Camera.main != null ? Camera.main.transform : null);
        if (head == null) return;

        bool headUnderwater = head.position.y < waterLevel;
        walking = !headUnderwater && FindSand(out _);

        mover.speed = walking ? beachSpeed : swimSpeed;
        mover.followCameraPitch = !walking;   // walk = stay horizontal, swim = go where you look

        LogModeChange();
    }

    void LateUpdate()
    {
        // Feet on the sand while walking (runs after KeyboardCameraMove, before DomeBoundary).
        if (!walking || controller == null) return;
        if (FindSand(out RaycastHit hit))
        {
            float dy = hit.point.y - mover.transform.position.y;
            if (Mathf.Abs(dy) > 0.01f) controller.Move(new Vector3(0f, dy, 0f));
        }
    }

    /// <summary>Raycast down from a bit above the feet: is there ground close under the player?</summary>
    bool FindSand(out RaycastHit hit)
    {
        Vector3 feet = mover.transform.position;
        // Default layers skip "Ignore Raycast" (the XR Origin's own layer), so the ray does not hit the player.
        return Physics.Raycast(feet + Vector3.up * 1f, Vector3.down, out hit, 1f + groundSearch,
                               Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    bool lastWalking;
    void LogModeChange()
    {
        if (!firstMode && walking == lastWalking) return;
        firstMode = false;
        lastWalking = walking;
        Debug.Log(walking ? $"WalkSwimModes: WALK on the beach, speed {beachSpeed}"
                          : $"WalkSwimModes: SWIM, speed {swimSpeed}");
    }

    /// <summary>Blank the arrow keys in the XR Interaction Simulator's "Keyboard Rotation Delta" action.</summary>
    void FreeArrowKeys()
    {
        var simulator = FindAnyObjectByType<XRInteractionSimulator>();
        if (simulator == null) { Debug.LogWarning("WalkSwimModes: no XR Interaction Simulator in the scene."); return; }

        var reader = simulator.keyboardRotationDeltaInput;
        InputAction action = reader.inputSourceMode == XRInputValueReader.InputSourceMode.InputActionReference
            ? (reader.inputActionReference != null ? reader.inputActionReference.action : null)
            : reader.inputAction;
        if (action == null) { Debug.LogWarning("WalkSwimModes: the simulator's keyboard rotation action was not found."); return; }

        for (int i = 0; i < action.bindings.Count; i++)
        {
            string path = action.bindings[i].path;
            if (path != null && path.Contains("Arrow"))
            {
                action.ApplyBindingOverride(i, string.Empty);
                overrides.Add((action, i));
            }
        }
        Debug.Log($"WalkSwimModes: {overrides.Count} arrow keys taken away from the simulator's view rotation.");
    }
}
