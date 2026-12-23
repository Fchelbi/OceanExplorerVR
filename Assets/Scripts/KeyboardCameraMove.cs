using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

/// <summary>
/// Moves the XR rig with the keyboard arrows, in the direction the camera looks,
/// through the rig's CharacterController. While active, it switches off the arrow-key
/// bindings of the XR Device Simulator (which keeps its WASD keys) and restores them on disable.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class KeyboardCameraMove : MonoBehaviour
{
    [Tooltip("Movement speed in units per second.")]
    public float speed = 300f;

    [Tooltip("On: looking up or down moves up or down (swimming). Off: movement stays horizontal.")]
    public bool followCameraPitch = true;

    [Tooltip("Camera giving the direction. Empty: Camera.main.")]
    public Transform cameraTransform;

    [Tooltip("Move input. Up/down = forward/back, left/right = strafe.")]
    public InputAction moveAction = new InputAction("Keyboard Move", InputActionType.Value, expectedControlType: "Vector2");

    CharacterController controller;
    readonly List<(InputAction action, int index)> simulatorOverrides = new List<(InputAction, int)>();

    void Reset()
    {
        AddArrowBindings();
    }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (moveAction.bindings.Count == 0)
            AddArrowBindings();
    }

    void AddArrowBindings()
    {
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/rightArrow");
    }

    void OnEnable()
    {
        moveAction.Enable();
        DisableSimulatorArrows();
    }

    void OnDisable()
    {
        moveAction.Disable();
        RestoreSimulatorArrows();
    }

    void Update()
    {
        Vector2 input = moveAction.ReadValue<Vector2>();
        if (input.sqrMagnitude < 1e-4f)
            return;

        Transform cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
        if (cam == null)
            return;

        Vector3 forward = cam.forward;
        Vector3 right = cam.right;
        if (!followCameraPitch)
        {
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            right = Vector3.ProjectOnPlane(right, Vector3.up).normalized;
        }

        Vector3 direction = Vector3.ClampMagnitude(forward * input.y + right * input.x, 1f);
        controller.Move(direction * (speed * Time.deltaTime));
    }

    // The XR Device Simulator also binds the arrow keys (to translate the simulated devices).
    // Blank those bindings at runtime only; the simulator's asset is not modified.
#pragma warning disable CS0618 // XRDeviceSimulator is the simulator used in this scene
    void DisableSimulatorArrows()
    {
        var simulator = FindAnyObjectByType<XRDeviceSimulator>();
        if (simulator == null)
            return;

        foreach (var reference in new[] { simulator.keyboardXTranslateAction, simulator.keyboardZTranslateAction })
        {
            var action = reference != null ? reference.action : null;
            if (action == null)
                continue;

            for (int i = 0; i < action.bindings.Count; i++)
            {
                if (action.bindings[i].path != null && action.bindings[i].path.Contains("Arrow"))
                {
                    action.ApplyBindingOverride(i, string.Empty);
                    simulatorOverrides.Add((action, i));
                }
            }
        }
    }

#pragma warning restore CS0618

    void RestoreSimulatorArrows()
    {
        foreach (var (action, index) in simulatorOverrides)
        {
            if (action != null)
                action.RemoveBindingOverride(index);
        }
        simulatorOverrides.Clear();
    }
}
