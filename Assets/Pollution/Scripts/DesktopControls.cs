using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Simple keyboard + mouse controls to test and show the demo on a computer, WITHOUT a headset.
///   Arrows      : walk slowly (up/down = forward/back, left/right = side steps)
///   Mouse       : look around (smooth). Click in the Game view to capture the mouse, Esc to free it.
///   G (hold)    : grab the nearest trash in front of you and carry it
///   G (release) : drop / throw it (gently forward)
///   F1          : switch between these controls and the XR Interaction Simulator
/// It switches itself OFF when a real headset is active (Quest build, Quest Link), so VR is not changed.
/// While it is on, the simulator and the Tracked Pose Drivers are paused, so the keys do not fight.
/// </summary>
[DefaultExecutionOrder(100)]
public class DesktopControls : MonoBehaviour
{
    [Header("Rig (empty = found automatically)")]
    public Transform xrOrigin;
    public Camera head;
    public Transform leftHand, rightHand;

    [Header("Walk and look")]
    public float walkSpeed = 1.5f;
    [Tooltip("Degrees per mouse pixel.")]
    public float mouseSensitivity = 0.12f;
    [Tooltip("Higher = more smoothing (0 = raw mouse).")]
    [Range(0f, 0.95f)] public float mouseSmoothing = 0.6f;
    [Tooltip("Lower keyboard rotation speed of the XR Interaction Simulator (default 0.2).")]
    public float simulatorRotateSensitivity = 0.05f;

    [Header("Grab with G")]
    public float reach = 3f;
    [Tooltip("Max angle between your view and the trash to grab it.")]
    public float grabAngle = 35f;
    [Tooltip("Where the trash is carried, in front of the eyes.")]
    public Vector3 carryOffset = new Vector3(0.15f, -0.2f, 0.6f);
    public float throwSpeed = 2f;
    public string[] trashTags = { "Plastic", "Glass", "Metal" };

    [Header("Hands while in desktop mode (local, under Camera Offset)")]
    public Vector3 leftHandPose = new Vector3(-0.2f, -0.45f, 0.3f);
    public Vector3 rightHandPose = new Vector3(0.2f, -0.45f, 0.3f);

    /// <summary>Raised when trash is picked up with G (for the grab sound).</summary>
    public static event System.Action<GameObject> Grabbed;

    static GameObject carriedObject;
    /// <summary>True if this trash is carried with G (the detector ignores it).</summary>
    public static bool IsCarried(GameObject g) => g != null && g == carriedObject;

    bool desktopMode;
    float yaw, pitch;
    Vector2 smoothDelta;
    CharacterController body;
    float fallSpeed;

    Rigidbody carried;
    XRGrabInteractable carriedGrab;
    bool carriedWasKinematic;
    Vector3 carryVelocity, lastCarryPos;

    readonly List<Behaviour> poseDrivers = new List<Behaviour>();

    void Start()
    {
        if (XRSettings.isDeviceActive) { enabled = false; return; }   // real headset: VR only

        if (head == null) head = Camera.main;
        if (xrOrigin == null && head != null) xrOrigin = head.transform.parent != null ? head.transform.parent.parent : null;
        if (xrOrigin == null) { Debug.LogWarning("DesktopControls: no XR Origin found."); enabled = false; return; }
        body = xrOrigin.GetComponent<CharacterController>();
        if (leftHand == null) leftHand = FindChild(xrOrigin, "Left Controller");
        if (rightHand == null) rightHand = FindChild(xrOrigin, "Right Controller");
        foreach (Behaviour b in xrOrigin.GetComponentsInChildren<Behaviour>(true))
            if (b.GetType().Name == "TrackedPoseDriver") poseDrivers.Add(b);

        yaw = xrOrigin.eulerAngles.y;
        SetDesktopMode(true);
        Debug.Log("DesktopControls: arrows = walk, mouse = look (click the Game view, Esc = free the mouse), " +
                  "hold G = carry trash, release G = throw, F1 = XR Interaction Simulator.");
    }

    void SetDesktopMode(bool on)
    {
        desktopMode = on;
        var sim = XRInteractionSimulator.instance;
        if (sim != null)
        {
            sim.rotateXSensitivity = simulatorRotateSensitivity;   // smaller steps with the arrows
            sim.rotateYSensitivity = simulatorRotateSensitivity;
            sim.gameObject.SetActive(!on);
        }
        foreach (Behaviour b in poseDrivers) if (b != null) b.enabled = !on;
        if (on)
        {
            head.transform.localPosition = Vector3.zero;   // Camera Offset already gives the eye height
            pitch = 0f;
            if (leftHand != null) { leftHand.localPosition = leftHandPose; leftHand.localRotation = Quaternion.Euler(-20f, 0f, 0f); }
            if (rightHand != null) { rightHand.localPosition = rightHandPose; rightHand.localRotation = Quaternion.Euler(-20f, 0f, 0f); }
        }
        else
        {
            Drop(false);
            Cursor.lockState = CursorLockMode.None;
        }
    }

    void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null) return;

        // The simulator is created by XRI after the scene starts: switch it off as soon as it exists.
        var sim = XRInteractionSimulator.instance;
        if (desktopMode && sim != null && sim.gameObject.activeSelf) SetDesktopMode(true);

        if (kb.f1Key.wasPressedThisFrame) SetDesktopMode(!desktopMode);
        if (!desktopMode) return;

        // ---- Mouse look (smooth) ----
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
            if (kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            Vector2 raw = Cursor.lockState == CursorLockMode.Locked ? mouse.delta.ReadValue() : Vector2.zero;
            smoothDelta = Vector2.Lerp(raw, smoothDelta, mouseSmoothing);   // keep part of the last move = smooth
            yaw += smoothDelta.x * mouseSensitivity;
            pitch = Mathf.Clamp(pitch - smoothDelta.y * mouseSensitivity, -80f, 80f);

            // Turn the whole rig around the head (left/right), tilt only the camera (up/down).
            Vector3 eye = head.transform.position;
            float turn = Mathf.DeltaAngle(xrOrigin.eulerAngles.y, yaw);
            xrOrigin.RotateAround(eye, Vector3.up, turn);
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

        if (body != null && body.enabled)
        {
            fallSpeed = body.isGrounded ? -1f : fallSpeed - 9.81f * Time.deltaTime;
            body.Move((move + Vector3.up * fallSpeed) * Time.deltaTime);
        }
        else
        {
            xrOrigin.position += move * Time.deltaTime;
            // Stay on the ground (sand, deck of the boat).
            if (Physics.Raycast(xrOrigin.position + Vector3.up * 1f, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                xrOrigin.position = new Vector3(xrOrigin.position.x, hit.point.y, xrOrigin.position.z);
        }

        // ---- Grab with G ----
        if (kb.gKey.wasPressedThisFrame) TryGrab();
        if (kb.gKey.wasReleasedThisFrame) Drop(true);
    }

    void FixedUpdate()
    {
        if (carried == null) { carriedObject = null; return; }                 // sorted in a bin (destroyed)
        if (carriedGrab != null && carriedGrab.isSelected) { Release(); return; }   // a boat socket took it
        Vector3 target = head.transform.TransformPoint(carryOffset);
        carryVelocity = (target - lastCarryPos) / Time.fixedDeltaTime;
        lastCarryPos = target;
        carried.MovePosition(target);                                          // MovePosition: triggers still work
        carried.MoveRotation(Quaternion.LookRotation(head.transform.forward, Vector3.up));
    }

    void TryGrab()
    {
        Transform eye = head.transform;
        GameObject best = null;
        float bestScore = float.MaxValue;
        foreach (string tag in trashTags)
            foreach (GameObject t in GameObject.FindGameObjectsWithTag(tag))
            {
                if (t.TryGetComponent(out XRGrabInteractable g) && g.isSelected) continue;   // already in a socket
                Vector3 to = t.transform.position - eye.position;
                float angle = Vector3.Angle(eye.forward, to);
                if (to.magnitude > reach || angle > grabAngle) continue;
                float score = to.magnitude + angle * 0.03f;                      // near AND in front
                if (score < bestScore) { bestScore = score; best = t; }
            }
        if (best == null || !best.TryGetComponent(out carried)) return;

        carriedObject = best;
        carriedGrab = best.GetComponent<XRGrabInteractable>();
        carriedWasKinematic = carried.isKinematic;
        carried.isKinematic = true;
        lastCarryPos = carried.position;
        Grabbed?.Invoke(best);
    }

    void Drop(bool throwIt)
    {
        if (carried == null) { carriedObject = null; return; }
        carried.isKinematic = carriedWasKinematic;
        if (throwIt && !carried.isKinematic)
            carried.linearVelocity = carryVelocity + head.transform.forward * throwSpeed + Vector3.up * 1f;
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
        Drop(false);
        Cursor.lockState = CursorLockMode.None;
    }

    static Transform FindChild(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }
}
