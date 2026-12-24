using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// Nage libre (sans gravité) :
/// - joystick droit haut/bas : monter / descendre (gauche/droite reste la rotation XRI) ;
/// - clavier : flèches ou pavé numérique 8/4/5/6 pour bouger, Page haut / Début / 9 pour monter,
///   Page bas / Fin / 3 pour descendre ;
/// - accélération progressive : Maj droite, 0 du pavé numérique ou clic du joystick gauche.
/// Tous les déplacements passent par le CharacterController : on ne traverse pas les colliders.
/// Les flèches et Page haut/bas du XR Device Simulator sont coupées pendant que ce script est actif
/// (comme le faisait KeyboardCameraMove), puis rendues à la désactivation.
/// A placer sur le XR Origin.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class NageurLocomotion : MonoBehaviour
{
    [Header("Références")]
    public Transform head;
    [Tooltip("Déplacement XRI du joystick gauche, dont la vitesse suit l'accélération.")]
    public ContinuousMoveProvider leftStickMove;
    [Tooltip("Repère pour la vitesse limitée près du phare.")]
    public Transform lighthouse;

    [Header("Vitesses (m/s ressentis, multipliées par l'échelle du XR Origin)")]
    public float baseSpeed = 2.5f;
    [Tooltip("Vitesse max en accélérant près du phare.")]
    public float boostSpeedNear = 5f;
    [Tooltip("Vitesse max en accélérant loin du phare.")]
    public float boostSpeedFar = 25f;
    [Tooltip("Distance (m ressentis) au phare en dessous de laquelle la vitesse reste limitée.")]
    public float nearRadius = 25f;
    [Tooltip("Temps (s) pour atteindre la vitesse max en accélérant.")]
    public float boostRampTime = 2f;

    [Header("Joystick droit")]
    [Range(0f, 0.9f)] public float deadZone = 0.25f;

    InputAction moveKeys, upKeys, downKeys, boostAction, rightStick;
    CharacterController controller;
    float boost; // 0..1, progressif
    readonly List<(InputAction action, int index)> simulatorOverrides = new List<(InputAction, int)>();

    void Awake()
    {
        controller = GetComponent<CharacterController>();

        moveKeys = new InputAction("Nage Clavier", InputActionType.Value, expectedControlType: "Vector2");
        moveKeys.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        moveKeys.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/numpad8").With("Down", "<Keyboard>/numpad5")
            .With("Left", "<Keyboard>/numpad4").With("Right", "<Keyboard>/numpad6");

        upKeys = new InputAction("Monter", InputActionType.Button);
        upKeys.AddBinding("<Keyboard>/pageUp"); upKeys.AddBinding("<Keyboard>/home"); upKeys.AddBinding("<Keyboard>/numpad9");

        downKeys = new InputAction("Descendre", InputActionType.Button);
        downKeys.AddBinding("<Keyboard>/pageDown"); downKeys.AddBinding("<Keyboard>/end"); downKeys.AddBinding("<Keyboard>/numpad3");

        boostAction = new InputAction("Accelerer", InputActionType.Button);
        boostAction.AddBinding("<Keyboard>/rightShift");
        boostAction.AddBinding("<Keyboard>/numpad0");
        boostAction.AddBinding("<XRController>{LeftHand}/{Primary2DAxisClick}");

        rightStick = new InputAction("Joystick Droit", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}", expectedControlType: "Vector2");
    }

    void OnEnable()
    {
        moveKeys.Enable(); upKeys.Enable(); downKeys.Enable(); boostAction.Enable(); rightStick.Enable();
        // Attendre une image : le panneau du simulateur lit ces touches à son démarrage (Start)
        // et plante si elles sont déjà vides.
        StartCoroutine(DisableSimulatorKeysNextFrame());
    }

    System.Collections.IEnumerator DisableSimulatorKeysNextFrame()
    {
        yield return null;
        yield return null;
        if (isActiveAndEnabled) DisableSimulatorKeys();
    }

    void OnDisable()
    {
        moveKeys.Disable(); upKeys.Disable(); downKeys.Disable(); boostAction.Disable(); rightStick.Disable();
        RestoreSimulatorKeys();
    }

    void Update()
    {
        var cam = head != null ? head : (Camera.main != null ? Camera.main.transform : null);
        if (cam == null) return;

        // Accélération progressive
        float target = boostAction.IsPressed() ? 1f : 0f;
        boost = Mathf.MoveTowards(boost, target, Time.deltaTime / Mathf.Max(0.05f, boostRampTime));
        // Echelle du joueur : XRI multiplie déjà la vitesse du joystick gauche par localScale.x
        float scale = Mathf.Max(0.0001f, transform.localScale.x);
        bool near = lighthouse != null && Vector3.Distance(cam.position, lighthouse.position) < nearRadius * scale;
        float maxSpeed = near ? boostSpeedNear : boostSpeedFar;
        float speed = Mathf.Lerp(baseSpeed, maxSpeed, boost * boost); // démarre doucement
        if (leftStickMove != null) leftStickMove.moveSpeed = speed;

        // Clavier : horizontal selon l'orientation de la tête
        Vector2 k = moveKeys.ReadValue<Vector2>();
        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
        Vector3 move = Vector3.ClampMagnitude(fwd * k.y + right * k.x, 1f);

        // Vertical : touches + joystick droit (haut/bas seulement, la rotation garde gauche/droite)
        float v = (upKeys.IsPressed() ? 1f : 0f) - (downKeys.IsPressed() ? 1f : 0f);
        Vector2 rs = rightStick.ReadValue<Vector2>();
        if (Mathf.Abs(rs.y) > deadZone && Mathf.Abs(rs.y) > Mathf.Abs(rs.x))
            v += Mathf.Sign(rs.y) * Mathf.InverseLerp(deadZone, 1f, Mathf.Abs(rs.y));
        v = Mathf.Clamp(v, -1f, 1f);

        Vector3 velocity = (move + Vector3.up * v) * speed * scale;
        if (velocity.sqrMagnitude > 1e-6f)
            controller.Move(velocity * Time.deltaTime);
    }

#pragma warning disable CS0618 // XRDeviceSimulator est le simulateur utilisé dans cette scène
    void DisableSimulatorKeys()
    {
        var simulator = FindAnyObjectByType<XRDeviceSimulator>();
        if (simulator == null) return;
        foreach (var reference in new[] { simulator.keyboardXTranslateAction, simulator.keyboardYTranslateAction, simulator.keyboardZTranslateAction })
        {
            var action = reference != null ? reference.action : null;
            if (action == null) continue;
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var path = action.bindings[i].path;
                if (path != null && (path.Contains("Arrow") || path.Contains("page")))
                {
                    action.ApplyBindingOverride(i, string.Empty);
                    simulatorOverrides.Add((action, i));
                }
            }
        }
    }
#pragma warning restore CS0618

    void RestoreSimulatorKeys()
    {
        foreach (var (action, index) in simulatorOverrides)
            if (action != null) action.RemoveBindingOverride(index);
        simulatorOverrides.Clear();
    }
}
