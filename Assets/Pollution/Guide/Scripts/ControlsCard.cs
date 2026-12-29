using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The small controls card on the RIGHT wrist (G = prendre, I = téléporter, Shift + I = marcher).
/// Like the left wrist panel, it becomes clear when you look at your wrist (WristPanelVisibility).
/// It can be hidden / shown again with the F key (keyboard, same place on AZERTY) or the B button of the
/// right controller (Input System action made in code: one action, two bindings).
/// </summary>
public class ControlsCard : MonoBehaviour
{
    public Canvas canvas;
    InputAction toggle;

    void Awake()
    {
        if (canvas == null) canvas = GetComponent<Canvas>();
        toggle = new InputAction("Toggle controls card", InputActionType.Button);
        toggle.AddBinding("<Keyboard>/f");
        toggle.AddBinding("<XRController>{RightHand}/secondaryButton");
    }

    void OnEnable()
    {
        toggle.performed += OnToggle;
        toggle.Enable();
    }

    void OnDisable()
    {
        toggle.performed -= OnToggle;
        toggle.Disable();
    }

    void OnDestroy() => toggle?.Dispose();

    void OnToggle(InputAction.CallbackContext _)
    {
        if (canvas != null) canvas.enabled = !canvas.enabled;
    }
}
