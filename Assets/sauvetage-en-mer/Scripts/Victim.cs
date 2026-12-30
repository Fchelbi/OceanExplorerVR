using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public enum VictimState { Drowning, OnBuoy, Pulled, Climbing, OnBoard, Safe, Held }

[DefaultExecutionOrder(50)]   // après CameraFollow : la victime tenue suit le rayon sans retard
[RequireComponent(typeof(XRSimpleInteractable))]
public class Victim : MonoBehaviour
{
    public VictimState state = VictimState.Drowning;
    public float bobHeight = 0.1f;
    public float bobSpeed = 2f;
    public float pullSpeed = 5f;

    [Header("Prise au rayon (grip / touche G)")]
    public float holdDistance = 2.5f;       // distance de la main une fois la victime ramenée
    public float reelSpeed = 5f;            // vitesse à laquelle elle se rapproche (m/s)

    [Header("Montée à bord")]
    public Animator climbAnimator;          // l'Animator de l'objet Visual
    public string climbStateName = "Climb"; // nom exact du clip
    public float climbDuration = 1.5f;      // durée du clip en secondes
    public float sidePadding = 0.6f;        // distance entre la coque et la victime
    public float hopHeight = 0.5f;          // hauteur du saut au-dessus du pont
    [Range(0f, 0.8f)]
    public float enterDelay = 0.35f;        // part de l'animation passée à se hisser avant d'avancer vers le siège

    [Header("Hauteur du personnage")]
    public Transform model;                 // Man relax (trouvé automatiquement si vide)
    public float standY = 0f;               // Y local debout (pieds sur le point d'ancrage)
    public float standRotY = 0f;            // rotation Y locale du modèle une fois à bord (0 = face à l'avant)

    [Header("Appel à l'aide")]
    public float helpCallDistance = 24f;    // distance d'approche qui déclenche le cri
    [Range(0f, 1f)]
    public float helpCallVolume = 0.95f;

    float waterY;                           // Y local du modèle dans l'eau
    Quaternion waterRot;                    // rotation locale du modèle dans l'eau (180)

    float baseY;
    float phase;
    float sideSign = 1f;
    float sideDistance = 1.5f;
    float climbTimer;
    Vector3 climbStartLocal;
    Vector3 climbMidLocal;
    Vector3 climbEndLocal;
    Quaternion climbStartLocalRot;

    RescueBuoy buoy;
    RescueTool tool;
    NavMeshAgent agent;
    Collider col;
    AudioSource helpSource;

    static AudioClip cachedHelpClip;
    static bool anyVictimCalledForHelp;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHelpStatics()
    {
        cachedHelpClip = null;
        anyVictimCalledForHelp = false;
    }

    public static void ResetHelpCooldown()
    {
        anyVictimCalledForHelp = false;
    }

    XRSimpleInteractable interactable;
    Transform hand;                         // origine du rayon qui tient la victime
    float handDistance;
    bool wasOverVehicle;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        col = GetComponent<Collider>();

        // Le rayon ne peut la prendre qu'une fois la bouée accrochée
        interactable = GetComponent<XRSimpleInteractable>();
        interactable.enabled = false;
        interactable.selectEntered.AddListener(OnRayGrab);
        interactable.selectExited.AddListener(OnRayRelease);
        phase = Random.Range(0f, 6.28f);

        if (climbAnimator != null)
        {
            climbAnimator.transform.localPosition = Vector3.zero;
            climbAnimator.transform.localRotation = Quaternion.identity;
            climbAnimator.enabled = false;   // il ne joue que pendant la montée

            if (model == null && climbAnimator.transform.childCount > 0)
                model = climbAnimator.transform.GetChild(0);
        }

        if (model != null)
        {
            waterY = model.localPosition.y;
            waterRot = model.localRotation;  // mémorise le 180° du prefab
        }
    }

    void Start()
    {
        baseY = transform.position.y;
    }

    void Update()
    {
        switch (state)
        {
            case VictimState.Drowning:
                Bob();
                TryCallForHelp();
                break;
            case VictimState.OnBuoy:
                Bob();
                break;
            case VictimState.Pulled:
                UpdatePulled();
                break;
            case VictimState.Climbing:
                UpdateClimbing();
                break;
        }

        UpdateBuoy();
    }

    void TryCallForHelp()
    {
        // Une seule victime (même s'il y en a 3) appelle à l'aide une seule fois par partie
        if (anyVictimCalledForHelp || state != VictimState.Drowning) return;
        if (GameManager.Instance == null || !GameManager.Instance.IsPlaying) return;

        Transform listener = (GameManager.Instance.ActiveTool != null)
            ? GameManager.Instance.ActiveTool.transform
            : (Camera.main != null ? Camera.main.transform : null);
        if (listener == null) return;

        Vector3 d = listener.position - transform.position;
        d.y = 0f;
        if (d.magnitude > helpCallDistance) return;

        if (cachedHelpClip == null)
            cachedHelpClip = Resources.Load<AudioClip>("Voices/victim_help");
        if (cachedHelpClip == null) return;

        if (cachedHelpClip.loadState == AudioDataLoadState.Unloaded)
            cachedHelpClip.LoadAudioData();

        if (helpSource == null)
        {
            helpSource = gameObject.AddComponent<AudioSource>();
            helpSource.playOnAwake = false;
            helpSource.loop = false;
            helpSource.spatialBlend = 0.75f;
            helpSource.rolloffMode = AudioRolloffMode.Linear;
            helpSource.minDistance = 12f;
            helpSource.maxDistance = 55f;
            helpSource.ignoreListenerPause = true;
        }

        anyVictimCalledForHelp = true;
        helpSource.Stop();
        helpSource.clip = cachedHelpClip;
        helpSource.volume = helpCallVolume;
        helpSource.Play();
    }

    void LateUpdate()
    {
        if (state != VictimState.Held) return;
        UpdateHeld();
        UpdateBuoy();
    }

    void UpdateBuoy()
    {
        if (buoy != null && (state == VictimState.OnBuoy || state == VictimState.Pulled || state == VictimState.Held))
            buoy.transform.position = transform.position;
    }

    void Bob()
    {
        Vector3 p = transform.position;
        p.y = baseY + Mathf.Sin(Time.time * bobSpeed + phase) * bobHeight;
        transform.position = p;
    }

    // G (grip) appuyé en visant la victime
    void OnRayGrab(SelectEnterEventArgs args)
    {
        if (state != VictimState.OnBuoy) return;

        hand = args.interactorObject.transform;
        handDistance = Vector3.Distance(hand.position, transform.position);
        col.isTrigger = true;               // ne pousse pas le véhicule pendant le transport
        wasOverVehicle = false;
        state = VictimState.Held;
        GameManager.Instance.ShowMessage("Victime attrapée ! Garde G appuyé et amène-la au-dessus du véhicule.");
        VoiceGuide.Play(VoiceGuide.VictimGrabbed);
    }

    void UpdateHeld()
    {
        handDistance = Mathf.MoveTowards(handDistance, holdDistance, reelSpeed * Time.deltaTime);

        Vector3 p = hand.position + hand.forward * handDistance;
        p.y = Mathf.Max(p.y, baseY);        // jamais sous l'eau
        transform.position = p;

        RescueTool vehicle = GameManager.Instance.ActiveTool;
        bool over = vehicle != null && vehicle.IsOverVehicle(p);
        if (over && !wasOverVehicle)
        {
            GameManager.Instance.ShowMessage("Relâche G pour la déposer à bord.");
            VoiceGuide.Play(VoiceGuide.OverVehicle);
        }
        wasOverVehicle = over;
    }

    // G relâché : à bord si elle est au-dessus du véhicule, sinon retour à l'eau avec la bouée
    void OnRayRelease(SelectExitEventArgs args)
    {
        if (state != VictimState.Held || args.interactorObject.transform != hand) return;

        hand = null;
        col.isTrigger = false;

        RescueTool vehicle = GameManager.Instance != null ? GameManager.Instance.ActiveTool : null;
        if (vehicle != null && vehicle.onBoard.Count < vehicle.capacity && vehicle.IsOverVehicle(transform.position))
        {
            tool = vehicle;
            col.enabled = false;
            StartClimb();
            return;
        }

        state = VictimState.OnBuoy;         // Bob() la remet au niveau de l'eau
        if (!args.isCanceled && GameManager.Instance != null)
        {
            GameManager.Instance.ShowMessage("Elle est retombée à l'eau ! Reprends-la avec le rayon et G.");
            VoiceGuide.Play(VoiceGuide.VictimDropped);
        }
    }

    // Emplacement final de cette victime sur le véhicule
    Vector3 SeatSlot()
    {
        return tool.seat.TransformPoint(new Vector3(0f, 0f, -tool.onBoard.Count * 0.5f));
    }

    void SetModelY(float y)
    {
        if (model == null) return;
        Vector3 p = model.localPosition;
        p.y = y;
        model.localPosition = p;
    }

    // Phase 1 : la victime est tirée jusqu'au côté du véhicule
    void UpdatePulled()
    {
        Vector3 target = SeatSlot() + tool.transform.right * sideSign * sideDistance;
        target.y = baseY;

        transform.position = Vector3.MoveTowards(transform.position, target, pullSpeed * Time.deltaTime);

        if (Vector3.Distance(transform.position, target) < 0.1f)
            StartClimb();
    }

    // Phase 2 : montée propre et fluide jusqu'au siège (dans l'espace local du véhicule)
    void StartClimb()
    {
        state = VictimState.Climbing;
        climbTimer = 0f;

        if (climbAnimator != null)
        {
            climbAnimator.enabled = false;
            climbAnimator.transform.localPosition = Vector3.zero;
            climbAnimator.transform.localRotation = Quaternion.identity;
        }

        // Continuité visuelle exacte au moment du lâcher (aucun saut de rotation)
        Quaternion standLocalRot = Quaternion.Euler(0f, standRotY, 0f);
        Quaternion worldModelNow = (model != null) ? (transform.rotation * model.localRotation) : transform.rotation;
        Quaternion rootStartRot = worldModelNow * Quaternion.Inverse(standLocalRot);
        if (model != null) model.localRotation = standLocalRot;
        transform.rotation = rootStartRot;

        // Calcul en espace local du véhicule pour rester calé même s'il bouge
        climbStartLocal = tool.transform.InverseTransformPoint(transform.position);
        climbEndLocal = tool.transform.InverseTransformPoint(SeatSlot());
        climbStartLocalRot = Quaternion.Inverse(tool.transform.rotation) * rootStartRot;

        float midX = Mathf.Lerp(climbStartLocal.x, climbEndLocal.x, 0.35f);
        float midZ = Mathf.Lerp(climbStartLocal.z, climbEndLocal.z, 0.45f);
        float midY = Mathf.Max(climbStartLocal.y, climbEndLocal.y) + Mathf.Max(0.25f, hopHeight * 0.65f);
        climbMidLocal = new Vector3(midX, midY, midZ);
    }

    void UpdateClimbing()
    {
        if (interactable.enabled) interactable.enabled = false;   // plus attrapable
        climbTimer += Time.deltaTime;
        float t = Mathf.Clamp01(climbTimer / Mathf.Max(0.25f, climbDuration));

        // Courbe fluide : départ -> au-dessus du bord -> siège exact
        float e = t * t * (3f - 2f * t);
        float inv = 1f - e;
        Vector3 localPos = inv * inv * climbStartLocal
                         + 2f * inv * e * climbMidLocal
                         + e * e * climbEndLocal;
        transform.position = tool.transform.TransformPoint(localPos);

        // Rotation fluide vers l'avant du bateau/jet-ski + léger penchement en avant pendant le passage du bord
        float lean = Mathf.Sin(t * Mathf.PI) * 18f;
        Quaternion uprightLocal = Quaternion.Slerp(climbStartLocalRot, Quaternion.identity, e);
        transform.rotation = tool.transform.rotation * uprightLocal * Quaternion.Euler(lean, 0f, 0f);

        // les pieds sortent de l'eau avant d'atteindre le pont
        float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.6f, t));
        SetModelY(Mathf.Lerp(waterY, standY, rise));

        if (t >= 1f) EndClimb();
    }

    void EndClimb()
    {
        if (climbAnimator != null)
        {
            climbAnimator.enabled = false;
            climbAnimator.transform.localPosition = Vector3.zero;
            climbAnimator.transform.localRotation = Quaternion.identity;
        }

        SetModelY(standY);
        if (model != null)
            model.localRotation = Quaternion.Euler(0f, standRotY, 0f);

        if (buoy != null) Destroy(buoy.gameObject);
        buoy = null;

        state = VictimState.OnBoard;
        tool.Board(this);
    }

    public void GrabBuoy(RescueBuoy b)
    {
        if (helpSource != null && helpSource.isPlaying) helpSource.Stop();
        buoy = b;
        state = VictimState.OnBuoy;
        interactable.enabled = true;
        GameManager.Instance.ShowMessage("Bouée accrochée ! Vise la victime avec le rayon et maintiens G.");
        VoiceGuide.Play(VoiceGuide.BuoyHooked);
    }

    public void StartPull(RescueTool t)
    {
        tool = t;
        col.enabled = false;

        // côté du véhicule où se trouve la victime
        float side = Vector3.Dot(transform.position - t.transform.position, t.transform.right);
        sideSign = (side >= 0f) ? 1f : -1f;

        // distance entre l'axe du véhicule et le bord réel du collider, du côté où il monte
        BoxCollider bc = t.GetComponent<BoxCollider>();
        float half = 0.5f;
        if (bc != null)
        {
            float edge = sideSign * bc.center.x + bc.size.x * 0.5f;
            half = Mathf.Max(0.3f, edge * Mathf.Abs(t.transform.lossyScale.x));
        }
        sideDistance = half + sidePadding;

        state = VictimState.Pulled;
    }

    public void Disembark(Vector3 landPos, Vector3 destination)
    {
        state = VictimState.Safe;
        transform.SetParent(null);
        transform.position = landPos;
        col.enabled = true;

        SetModelY(standY);
        if (model != null)
            model.localRotation = Quaternion.Euler(0f, standRotY, 0f);

        agent.baseOffset = 0f;   // pieds posés sur le sable
        agent.enabled = true;
        agent.Warp(landPos);
        agent.SetDestination(destination);

        Animation walk = GetComponentInChildren<Animation>();
        if (walk != null) walk.Play();

        Destroy(gameObject, 10f);
    }
}
