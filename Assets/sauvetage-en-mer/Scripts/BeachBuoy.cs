using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Bouée posée sur le sable au début du jeu.
// Le joueur se téléporte près d'elle, la prend avec le grip (G), puis le menu des véhicules s'ouvre.
// Quand il relâche G, elle reste avec lui, puis elle monte à bord du véhicule choisi.
[RequireComponent(typeof(XRGrabInteractable))]
public class BeachBuoy : MonoBehaviour, IXRSelectFilter, IXRHoverFilter
{
    public float maxGrabDistance = 3f;      // plus loin, il faut d'abord se téléporter
    public GameObject marker;               // repère lumineux, caché une fois la bouée prise

    public Vector3 carryOffset = new Vector3(0.5f, 0.8f, 1.2f);   // place devant le joueur une fois G relâché

    XRGrabInteractable grab;
    Transform player;
    bool picked;
    bool stowed;

    public bool canProcess => isActiveAndEnabled;

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        grab.selectFilters.Add(this);
        grab.hoverFilters.Add(this);
        grab.selectEntered.AddListener(OnGrab);
    }

    void Start()
    {
        player = Camera.main.transform;

        // la bouée tenue ne doit pas pousser le joueur
        CharacterController body = player.GetComponentInParent<CharacterController>();
        if (body == null) return;
        foreach (Collider c in GetComponentsInChildren<Collider>())
            Physics.IgnoreCollision(c, body);
    }

    void Update()
    {
        if (!picked && !IsNear() && VRControls.Instance != null && VRControls.Instance.PullPressed)
        {
            GameManager.Instance.ShowMessage("Trop loin ! Téléporte-toi près de la bouée.");
            VoiceGuide.Play(VoiceGuide.TooFarBuoy, interrupt: false);
        }
    }

    void LateUpdate()
    {
        // G relâché : la bouée ne tombe pas, elle suit le joueur
        if (picked && !stowed && !grab.isSelected)
            AttachTo(GameManager.Instance.cameraFollow.transform, carryOffset, Quaternion.identity);
    }

    // Range la bouée à bord du véhicule
    public void Board(Transform point)
    {
        AttachTo(point, Vector3.zero, Quaternion.identity);
    }

    void AttachTo(Transform parent, Vector3 localPos, Quaternion localRot)
    {
        stowed = true;
        grab.enabled = false;   // lâche aussi la bouée si G est encore maintenu

        Rigidbody rb = GetComponent<Rigidbody>();
        rb.interpolation = RigidbodyInterpolation.None;
        rb.isKinematic = true;
        foreach (Collider c in GetComponentsInChildren<Collider>())
            c.enabled = false;   // ne gêne ni le rayon, ni le véhicule

        transform.SetParent(parent, true);   // garde sa taille même si le véhicule est réduit
        transform.localPosition = localPos;
        transform.localRotation = localRot;
    }

    // Distance au sol entre le joueur et la bouée
    bool IsNear()
    {
        if (player == null) return false;
        Vector3 d = player.position - transform.position;
        d.y = 0f;
        return d.magnitude <= maxGrabDistance;
    }

    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
    {
        return interactor.IsSelecting(interactable) || IsNear();
    }

    public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
    {
        return grab.isSelected || IsNear();
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        if (picked) return;
        picked = true;
        if (marker != null) marker.SetActive(false);
        GameManager.Instance.OnBuoyPicked();
    }
}
