using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Two ways to test the demo on a computer, switched with the B key (same place on AZERTY and QWERTY):
///   VR SIMULATOR mode (default): the XR Interaction Simulator drives the headset and both VR controllers
///                                (wrist panel, detector, real XR grab). Its keyboard rotation is slower.
///   DESKTOP mode: simple controls. Arrows = walk, mouse = look, press G once = take the trash in the crosshair,
///                 press G again = drop it (one click each time, no need to hold G). The simulator is paused, so the VR controllers are hidden by XRI:
///                 the step panel is drawn on the screen (top left) and a crosshair shows what G will grab.
/// The active mode is written at the top of the screen.
/// On a real headset (Quest, Quest Link) it does nothing: always VR mode.
/// </summary>
[DefaultExecutionOrder(100)]
public class DesktopControls : MonoBehaviour
{
    [Header("Rig (empty = found automatically)")]
    public Transform xrOrigin;
    public Camera head;

    [Header("Walk and look (desktop mode)")]
    public float walkSpeed = 1.5f;
    [Tooltip("Degrees per mouse pixel.")]
    public float mouseSensitivity = 0.12f;
    [Tooltip("Higher = more smoothing (0 = raw mouse).")]
    [Range(0f, 0.95f)] public float mouseSmoothing = 0.6f;

    [Header("VR simulator mode")]
    [Tooltip("Keyboard/mouse rotation speed of the XR Interaction Simulator (its default is 0.2).")]
    public float simulatorRotateSensitivity = 0.05f;

    [Header("Grab with G (desktop mode)")]
    public float reach = 3f;
    [Tooltip("Max angle between the crosshair and the trash to grab it.")]
    public float grabAngle = 20f;
    [Tooltip("Where the trash is carried, in front of the eyes.")]
    public Vector3 carryOffset = new Vector3(0.15f, -0.2f, 0.6f);
    public float throwSpeed = 2f;
    [Tooltip("Swim speed compared to the walk speed (desktop mode).")]
    public float swimFactor = 0.6f;
    [Tooltip("Reach of G while standing in the boat (the floating trash is a bit farther).")]
    public float boatReach = 3.8f;
    public string[] trashTags = { "Plastic", "Glass", "Metal" };

    /// <summary>Raised when trash is picked up with G (for the grab sound).</summary>
    public static event System.Action<GameObject> Grabbed;

    static GameObject carriedObject;
    /// <summary>What the crosshair aims at in desktop mode (null in VR mode). Read by TrashTypeLabel.</summary>
    public static GameObject AimTarget { get; private set; }
    /// <summary>True if this trash is carried with G (the detector ignores it).</summary>
    public static bool IsCarried(GameObject g) => g != null && g == carriedObject;

    bool desktopMode;          // false = VR simulator mode (default)
    bool simulatorTuned;
    float yaw, pitch;
    Vector2 smoothDelta;
    CharacterController body;
    float fallSpeed;

    Rigidbody carried;
    XRGrabInteractable carriedGrab;
    bool carriedWasKinematic;
    Vector3 carryVelocity, lastCarryPos;
    GameObject target;         // trash in the crosshair
    float nextTargetSearch;

    GuidedPath guide;
    readonly List<Behaviour> poseDrivers = new List<Behaviour>();
    GUIStyle boxStyle, smallStyle, crossStyle;

    void Start()
    {
        if (XRSettings.isDeviceActive) { enabled = false; return; }   // real headset: always VR

        if (head == null) head = Camera.main;
        if (xrOrigin == null && head != null && head.transform.parent != null) xrOrigin = head.transform.parent.parent;
        if (xrOrigin == null) { Debug.LogWarning("DesktopControls: no XR Origin found."); enabled = false; return; }
        body = xrOrigin.GetComponent<CharacterController>();
        guide = FindAnyObjectByType<GuidedPath>();
        foreach (Behaviour b in xrOrigin.GetComponentsInChildren<Behaviour>(true))
            if (b.GetType().Name == "TrackedPoseDriver") poseDrivers.Add(b);

        Debug.Log("DesktopControls: VR simulator mode. Press B for the simple desktop mode.");
    }

    void SetDesktopMode(bool on)
    {
        desktopMode = on;
        var sim = XRInteractionSimulator.instance;
        if (sim != null) sim.gameObject.SetActive(!on);                  // pause / resume the simulator
        foreach (Behaviour b in poseDrivers) if (b != null) b.enabled = !on;
        if (DetectorDevice.Instance != null) DetectorDevice.Instance.SetDesktopView(on, head.transform);   // bottom left of the view

        if (on)
        {
            head.transform.localPosition = Vector3.zero;                 // Camera Offset gives the eye height
            yaw = xrOrigin.eulerAngles.y;
            pitch = 0f;
            head.transform.localRotation = Quaternion.identity;
        }
        else
        {
            Drop(false);
            AimTarget = null;
            Cursor.lockState = CursorLockMode.None;
        }
        Debug.Log(on ? "DesktopControls: DESKTOP mode." : "DesktopControls: VR SIMULATOR mode.");
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        // The simulator is created by XRI after the scene starts: slow down its rotation once it exists.
        var sim = XRInteractionSimulator.instance;
        if (!simulatorTuned && sim != null)
        {
            sim.rotateXSensitivity = simulatorRotateSensitivity;
            sim.rotateYSensitivity = simulatorRotateSensitivity;
            simulatorTuned = true;
        }

        if (kb.bKey.wasPressedThisFrame) SetDesktopMode(!desktopMode);
        if (!desktopMode) return;

        // ---- Mouse look (smooth) ----
        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
            if (kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            Vector2 raw = Cursor.lockState == CursorLockMode.Locked ? mouse.delta.ReadValue() : Vector2.zero;
            smoothDelta = Vector2.Lerp(raw, smoothDelta, mouseSmoothing);   // keep part of the last move = smooth
            yaw += smoothDelta.x * mouseSensitivity;
            pitch = Mathf.Clamp(pitch - smoothDelta.y * mouseSensitivity, -80f, 80f);

            // Turn the whole rig around the head (left/right), tilt only the camera (up/down).
            float turn = Mathf.DeltaAngle(xrOrigin.eulerAngles.y, yaw);
            xrOrigin.RotateAround(head.transform.position, Vector3.up, turn);
            head.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        // ---- Walk with the arrows ----
        Vector2 input = Vector2.zero;
        if (kb.upArrowKey.isPressed) input.y += 1f;
        if (kb.downArrowKey.isPressed) input.y -= 1f;
        if (kb.rightArrowKey.isPressed) input.x += 1f;
        if (kb.leftArrowKey.isPressed) input.x -= 1f;
        Vector3 forward = Vector3.ProjectOnPlane(xrOrigin.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(xrOrigin.right, Vector3.up).normalized;
        Vector3 move = (forward * input.y + right * input.x).normalized * walkSpeed;

        if (SwimMode.Swimming)
        {
            // Swim: along the camera (look up / down to go up / down), slower, no gravity.
            move = (head.transform.forward * input.y + head.transform.right * input.x).normalized * walkSpeed * swimFactor;
            fallSpeed = 0f;
            if (body != null && body.enabled) body.Move(move * Time.deltaTime);
            else xrOrigin.position += move * Time.deltaTime;
        }
        else if (body != null && body.enabled)
        {
            fallSpeed = body.isGrounded ? -1f : fallSpeed - 9.81f * Time.deltaTime;
            body.Move((move + Vector3.up * fallSpeed) * Time.deltaTime);
        }
        else
        {
            xrOrigin.position += move * Time.deltaTime;
            if (Physics.Raycast(xrOrigin.position + Vector3.up, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                xrOrigin.position = new Vector3(xrOrigin.position.x, hit.point.y, xrOrigin.position.z);
        }

        // ---- Crosshair target + grab with G ----
        if (carried == null && Time.time >= nextTargetSearch)
        {
            nextTargetSearch = Time.time + 0.1f;
            target = FindTarget();
        }
        AimTarget = carried == null ? target : null;
        // G = toggle: one press takes, the next press drops (no holding).
        if (kb.gKey.wasPressedThisFrame)
        {
            if (carried != null) Drop(true);
            else if (target != null) Grab(target);
        }
    }

    /// <summary>The rig was turned by code (the boat turns): the mouse look turns with it.</summary>
    public void AddYaw(float degrees) => yaw += degrees;

    /// <summary>After a teleport (F3 test key): look straight ahead from the new rig rotation.</summary>
    public void SyncLook()
    {
        if (xrOrigin == null || head == null) return;
        yaw = xrOrigin.eulerAngles.y;
        pitch = 0f;
        smoothDelta = Vector2.zero;
        if (desktopMode) head.transform.localRotation = Quaternion.identity;
    }

    void FixedUpdate()
    {
        if (carried == null) { carriedObject = null; return; }                    // sorted in a bin (destroyed)
        if (carriedGrab != null && carriedGrab.isSelected) { Release(); return; }  // a boat socket took it
        Vector3 point = head.transform.TransformPoint(carryOffset);
        carryVelocity = (point - lastCarryPos) / Time.fixedDeltaTime;
        lastCarryPos = point;
        carried.MovePosition(point);                                              // MovePosition: triggers still work
        carried.MoveRotation(Quaternion.LookRotation(head.transform.forward, Vector3.up));
    }

    /// <summary>The trash closest to the crosshair (center of the screen), within reach.</summary>
    GameObject FindTarget()
    {
        Transform eye = head.transform;
        GameObject best = null;
        float bestScore = float.MaxValue;
        float reach = BoatRide.Instance != null && BoatRide.Instance.PlayerAboard ? Mathf.Max(this.reach, boatReach) : this.reach;
        foreach (string tag in trashTags)
            foreach (GameObject t in GameObject.FindGameObjectsWithTag(tag))
            {
                if (t.TryGetComponent(out XRGrabInteractable g) && g.isSelected) continue;   // already in a socket
                Vector3 to = t.transform.position - eye.position;
                float angle = Vector3.Angle(eye.forward, to);
                if (to.magnitude > reach || angle > grabAngle) continue;
                float score = angle + to.magnitude * 2f;                           // in the crosshair first
                if (score < bestScore) { bestScore = score; best = t; }
            }
        // The metal detector on the sand can be taken with G too.
        DetectorDevice d = DetectorDevice.Instance;
        if (d != null && !d.Held)
        {
            Vector3 to = d.transform.position - eye.position;
            float angle = Vector3.Angle(eye.forward, to);
            if (to.magnitude <= reach && angle <= grabAngle && angle + to.magnitude * 2f < bestScore)
            {
                best = d.gameObject;
                bestScore = angle + to.magnitude * 2f;
            }
        }
        // The fishing net of the trapped turtle (bonus): G frees the turtle.
        TurtleRescue turtle = TurtleRescue.Instance;
        if (turtle != null && !turtle.Saved && turtle.net != null)
        {
            Vector3 to = turtle.net.transform.position - eye.position;
            float angle = Vector3.Angle(eye.forward, to);
            if (to.magnitude <= reach && angle <= grabAngle * 1.5f && angle + to.magnitude * 2f < bestScore) best = turtle.net.gameObject;
        }
        return best;
    }

    void Grab(GameObject trash)
    {
        if (trash.TryGetComponent(out DetectorDevice detector)) { detector.TakeDesktop(head.transform); target = null; return; }
        if (TurtleRescue.Instance != null && TurtleRescue.Instance.net != null && trash == TurtleRescue.Instance.net.gameObject)
        {
            TurtleRescue.Instance.FreeDesktop();
            target = null;
            return;
        }
        if (!trash.TryGetComponent(out carried)) return;
        carriedObject = trash;
        carriedGrab = trash.GetComponent<XRGrabInteractable>();
        carriedWasKinematic = carried.isKinematic;
        carried.isKinematic = true;
        lastCarryPos = carried.position;
        target = null;
        Grabbed?.Invoke(trash);
    }

    void Drop(bool throwIt)
    {
        if (carried == null) { carriedObject = null; return; }
        carried.isKinematic = carriedWasKinematic;
        if (throwIt && !carried.isKinematic)
            carried.linearVelocity = carryVelocity + head.transform.forward * throwSpeed + Vector3.up;
        Release();
    }

    void Release()
    {
        carried = null;
        carriedGrab = null;
        carriedObject = null;
    }

    void OnDisable()
    {
        AimTarget = null;
        Drop(false);
        Cursor.lockState = CursorLockMode.None;
    }

    // ---------------- On-screen display (Game view only, never in the headset) ----------------

    void OnGUI()
    {
        if (boxStyle == null)
        {
            boxStyle = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.UpperLeft, richText = true, wordWrap = true };
            boxStyle.padding = new RectOffset(12, 12, 8, 8);
            smallStyle = new GUIStyle(GUI.skin.box) { fontSize = 13, alignment = TextAnchor.MiddleCenter, richText = true };
            crossStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter, richText = true };
        }

        // Mode, at the top center.
        string mode = desktopMode
            ? "<b>Mode BUREAU</b>   (B = simulateur VR)   Flèches : marcher (nager dans l’eau) · Souris : regarder · G : prendre / lâcher · Échap : libérer la souris"
            : "<b>Mode SIMULATEUR VR</b>   (B = mode bureau)";
        GUI.Box(new Rect(Screen.width / 2f - 380, 8, 760, 28), mode, smallStyle);

        if (!desktopMode) return;

        // Step panel, top left (same texts as the wrist panel).
        if (guide != null && guide.stepTitle != null)
        {
            string panel = $"<color=#99E6FF>{guide.stepTitle.text}</color>\n<b>{guide.stepText.text}</b>\n" +
                           $"<color=#FFD966>{guide.counterText.text}</color>";
            GUI.Box(new Rect(12, 12, 260, 82), panel, boxStyle);
        }

        // Crosshair in the center: white "+", green [ + ] and the trash type when G can grab it, yellow ( o ) when carrying.
        var center = new Rect(Screen.width / 2f - 100, Screen.height / 2f - 20, 200, 40);
        if (carried != null)
            GUI.Label(center, "<color=#FFD966>( o )</color>", crossStyle);
        else if (target != null)
            GUI.Label(center, "<color=#66FF88>[ + ]</color>", crossStyle);
        else
            GUI.Label(center, "<color=white>+</color>", crossStyle);

        string hint = carried != null ? "G : lâcher"
                    : target != null && target.GetComponent<DetectorDevice>() != null ? "G : prendre le détecteur"
                    : target != null && TurtleRescue.Instance != null && TurtleRescue.Instance.net != null
                      && target == TurtleRescue.Instance.net.gameObject ? "G : libérer la tortue"
                    : target != null ? $"G : prendre · {TrashTypeLabel.Describe(target).name} → {French(target.tag).ToUpper()}" : null;
        if (hint != null)
            GUI.Box(new Rect(Screen.width / 2f - 170, Screen.height / 2f + 24, 340, 24), hint, smallStyle);
    }

    static string French(string tag) => tag switch
    {
        "Plastic" => "plastique",
        "Glass" => "verre",
        "Metal" => "métal",
        _ => tag
    };
}
