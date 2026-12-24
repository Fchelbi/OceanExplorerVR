using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// The metal detector, a real object (low-poly model made in Blender).
///   - At the start it lies on the sand near the bins (Rigidbody + XR Grab Interactable).
///   - The player grabs it (left hand): it then STAYS in the hand (it is attached to the controller,
///     so releasing the grip button does not drop it).
///   - While held, TrashDetector works (glow + faster beeps near trash) and the light on the head
///     blinks with each beep: green when the trash is far, red when it is very close.
///   - Desktop mode (DesktopControls): it is shown at the bottom left of the view.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class DetectorDevice : MonoBehaviour
{
    public TrashDetector detector;
    public Renderer lightRenderer;
    [Tooltip("The grip point (where the hand holds it).")]
    public Transform attachPoint;

    [Header("Light")]
    public Color farColor = new Color(0.1f, 1f, 0.25f);    // green
    public Color nearColor = new Color(1f, 0.1f, 0.05f);   // red
    public Color idleColor = new Color(0.05f, 0.35f, 0.1f); // dim green: on, nothing near
    public float blinkTime = 0.08f;

    [Header("Desktop mode: position in the view (camera space)")]
    public Vector3 desktopPosition = new Vector3(-0.22f, -0.28f, 0.45f);
    public Vector3 desktopRotation = new Vector3(-20f, 10f, 0f);

    public static DetectorDevice Instance { get; private set; }
    /// <summary>Raised once, the first time the player takes the detector.</summary>
    public static event System.Action PickedUp;
    public bool Held { get; private set; }

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    XRGrabInteractable grab;
    Rigidbody rb;
    Material lightMat;
    Transform handAttach;       // where it is held in VR
    Transform pendingHand;      // grabbed this frame: attach it in LateUpdate
    Transform desktopCamera;    // not null = shown in the desktop view
    float blink;
    Color blinkColor;

    void Awake()
    {
        Instance = this;
        grab = GetComponent<XRGrabInteractable>();
        rb = GetComponent<Rigidbody>();
        if (lightRenderer != null) { lightMat = lightRenderer.material; lightMat.EnableKeyword("_EMISSION"); }
        if (detector != null) detector.enabled = false;   // works only when held
        SetLight(Color.black, 0f);
    }

    void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrabbed);
        if (detector != null) detector.Beeped += OnBeep;
    }

    void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrabbed);
        if (detector != null) detector.Beeped -= OnBeep;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (lightMat != null) Destroy(lightMat);
    }

    // ---------------- Taking it ----------------

    void OnGrabbed(SelectEnterEventArgs args)
    {
        if (Held || args.interactorObject is XRSocketInteractor) return;
        pendingHand = args.interactorObject.GetAttachTransform(grab);   // the hand's attach point
    }

    void LateUpdate()
    {
        if (pendingHand != null)
        {
            handAttach = pendingHand;
            pendingHand = null;
            Equip(desktopCamera != null ? desktopCamera : handAttach, desktopCamera != null);
        }

        // Light: a short flash at each beep, else dim green.
        if (!Held) return;
        if (blink > 0f) { blink -= Time.deltaTime; SetLight(blinkColor, 4f); }
        else SetLight(idleColor, 0.6f);
    }

    /// <summary>Desktop mode: the player takes it with G.</summary>
    public void TakeDesktop(Transform cam)
    {
        desktopCamera = cam;
        if (!Held) Equip(cam, true);
    }

    /// <summary>Called by DesktopControls when the mode changes.</summary>
    public void SetDesktopView(bool on, Transform cam)
    {
        desktopCamera = on ? cam : null;
        if (!Held) return;
        if (on) Equip(cam, true);
        else Equip(handAttach != null ? handAttach : FindLeftHand(), false);
    }

    void Equip(Transform parent, bool desktopView)
    {
        if (parent == null) return;
        bool first = !Held;
        Held = true;
        if (grab.enabled) grab.enabled = false;          // no more release: it stays in the hand
        rb.isKinematic = true;
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;   // no bumping into the player

        transform.SetParent(parent, false);
        if (desktopView)
        {
            transform.localPosition = desktopPosition;
            transform.localRotation = Quaternion.Euler(desktopRotation);
        }
        else
        {
            // The grip point of the detector goes exactly on the hand's attach point.
            transform.localRotation = Quaternion.Inverse(attachPoint.localRotation);
            transform.localPosition = -(transform.localRotation * attachPoint.localPosition);
        }

        if (detector != null) detector.enabled = true;
        if (first) PickedUp?.Invoke();
    }

    static Transform FindLeftHand()
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (t.name == "Left Controller" && t.parent != null && t.parent.name == "Camera Offset") return t;
        return null;
    }

    // ---------------- Light ----------------

    void OnBeep(float closeness)
    {
        blinkColor = Color.Lerp(farColor, nearColor, closeness * closeness);
        blink = blinkTime;
    }

    void SetLight(Color c, float glow)
    {
        if (lightMat == null) return;
        lightMat.SetColor(BaseColor, c);
        lightMat.SetColor(EmissionColor, c * glow);
    }
}
