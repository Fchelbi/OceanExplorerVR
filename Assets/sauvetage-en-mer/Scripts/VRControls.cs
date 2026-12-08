using UnityEngine;
using UnityEngine.InputSystem;

// À mettre sur "XR Origin (XR Rig)".
// Lit les actions des contrôleurs VR et les met à disposition du véhicule et du système de sauvetage.
[DefaultExecutionOrder(-100)]
public class VRControls : MonoBehaviour
{
    public static VRControls Instance;

    [Header("Actions (XRI Default Input Actions)")]
    public InputActionProperty moveAction;    // XRI Left Locomotion / Move      : joystick gauche
    public InputActionProperty throwAction;   // XRI Right Interaction / Activate : gâchette droite
    public InputActionProperty pullAction;    // XRI Right Interaction / Select   : grip droit

    [Range(0f, 0.5f)]
    public float deadZone = 0.15f;            // ignore les petits mouvements du joystick

    public Vector2 Move { get; private set; }
    public bool ThrowPressed { get; private set; }
    public bool PullPressed { get; private set; }

    void Awake()
    {
        Instance = this;
    }

    void OnEnable()
    {
        EnableAction(moveAction);
        EnableAction(throwAction);
        EnableAction(pullAction);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    static void EnableAction(InputActionProperty property)
    {
        InputAction action = property.action;
        if (action != null && !action.enabled) action.Enable();
    }

    void Update()
    {
        Vector2 stick = (moveAction.action != null) ? moveAction.action.ReadValue<Vector2>() : Vector2.zero;
        Move = (stick.magnitude > deadZone) ? stick : Vector2.zero;

        ThrowPressed = throwAction.action != null && throwAction.action.WasPressedThisFrame();
        PullPressed = pullAction.action != null && pullAction.action.WasPressedThisFrame();
    }
}