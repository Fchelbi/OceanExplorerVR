using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public class RescueTool : MonoBehaviour
{
    [Header("Références")]
    public GameObject buoyPrefab;
    public Transform throwPoint;
    public Transform seat;
    public Transform buoyPoint;             // place de la bouée à bord
    [HideInInspector] public GameObject boardBuoy;   // bouée ramassée sur la plage

    [Header("Réglages")]
    public int capacity = 1;
    public float throwRange = 20f;
    public float throwSpeed = 15f;
    public float pullRange = 12f;
    public float dropMargin = 0.75f;        // marge autour du véhicule pour y déposer la victime
    public float handHeight = 0f;           // hauteur ajoutée aux manettes du simulateur dans ce véhicule (m)

    [Header("Commandes")]
    public bool keyboardFallback = false;   // Espace / E en secours (désactivé : le simulateur les utilise)

    public List<Victim> onBoard = new List<Victim>();
    RescueBuoy currentBuoy;
    float enabledTime;
    bool pendingGrabHint;

    void OnEnable()
    {
        // Ignore le clic qui a servi à choisir le véhicule
        enabledTime = Time.unscaledTime;
        pendingGrabHint = false;
    }

    void Update()
    {
        if (GameManager.Instance == null || !GameManager.Instance.IsPlaying)
        {
            pendingGrabHint = false;
            return;
        }

        if (pendingGrabHint)
        {
            pendingGrabHint = false;
            ShowGrabHint();
        }

        if (Time.unscaledTime - enabledTime < 0.25f) return;

        bool throwNow = false;
        bool pullNow = false;
        bool gripNow = false;

        // Ne déclenche pas de consigne bouée quand le joueur clique sur un bouton UI
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        // Gâchette droite = lancer la bouée. La victime se prend avec le rayon + grip (G), voir Victim.cs
        if (!overUI && VRControls.Instance != null)
        {
            throwNow = VRControls.Instance.ThrowPressed;
            gripNow = VRControls.Instance.PullPressed;
        }

        if (keyboardFallback)
        {
            throwNow |= Input.GetKeyDown(KeyCode.Space);
            pullNow |= Input.GetKeyDown(KeyCode.E);
        }

        if (throwNow) ThrowBuoy();
        // Diffère l'aide d'une frame : laisse à Victim.OnRayGrab le temps de passer en Held
        if (gripNow) pendingGrabHint = true;
        if (pullNow) PullVictim();

        // La bouée quitte le bord quand on la lance, et revient quand la victime est embarquée
        if (boardBuoy != null) boardBuoy.SetActive(currentBuoy == null);
    }

    void ThrowBuoy()
    {
        // Bloqué seulement si la bouée est accrochée à une victime
        if (currentBuoy != null && currentBuoy.victim != null)
        {
            GameManager.Instance.ShowMessage("La bouée est accrochée ! Vise la victime avec le rayon et maintiens G (grip).");
            VoiceGuide.Play(VoiceGuide.BuoyAlreadyHooked, interrupt: false);
            return;
        }
        if (onBoard.Count >= capacity)
        {
            GameManager.Instance.ShowMessage("Véhicule plein ! Retourne à la plage.");
            VoiceGuide.Play(VoiceGuide.VehicleFull, interrupt: false);
            return;
        }

        Vector3 start = throwPoint.position;

        // Point visé : la victime la plus proche, sinon 8 m devant, au niveau de l'eau
        Victim target = FindNearestVictim();
        Vector3 aim;
        if (target != null)
        {
            aim = target.transform.position;
        }
        else
        {
            aim = start + transform.forward * 8f;
            aim.y = 0f;
        }

        // Trajectoire en arc (gravité comprise) qui arrive pile sur le point visé
        Vector3 delta = aim - start;
        float flightTime = Mathf.Max(0.4f, delta.magnitude / throwSpeed);
        Vector3 velocity = delta / flightTime;
        velocity.y = delta.y / flightTime - 0.5f * Physics.gravity.y * flightTime;

        GameObject buoy = Instantiate(buoyPrefab, start, Quaternion.identity);
        buoy.GetComponent<Rigidbody>().linearVelocity = velocity;
        currentBuoy = buoy.GetComponent<RescueBuoy>();
    }

    // Aide affichée si le joueur appuie sur G sans attraper de victime
    void ShowGrabHint()
    {
        if (GameManager.Instance == null || !GameManager.Instance.IsPlaying) return;
        if (onBoard.Count >= capacity) return;

        if (currentBuoy == null || currentBuoy.victim == null)
        {
            GameManager.Instance.ShowMessage("Lance d'abord la bouée sur une victime (gâchette droite).");
            VoiceGuide.Play(VoiceGuide.NeedBuoyFirst, interrupt: false);
        }
        else if (currentBuoy.victim.state == VictimState.OnBuoy)
        {
            GameManager.Instance.ShowMessage("Vise la victime avec le rayon (à moins de 15 m), puis maintiens G.");
            VoiceGuide.Play(VoiceGuide.BuoyHooked, interrupt: false);
        }
    }

    // Vrai si la position est au-dessus du véhicule (ou à moins de dropMargin du bord)
    public bool IsOverVehicle(Vector3 worldPos)
    {
        BoxCollider box = GetComponent<BoxCollider>();
        Vector3 p = box.ClosestPoint(worldPos);
        p.y = worldPos.y;
        return Vector3.Distance(p, worldPos) <= dropMargin;
    }

    Victim FindNearestVictim()
    {
        GameObject[] all = GameObject.FindGameObjectsWithTag("Victim");
        Victim best = null;
        float bestDist = throwRange;

        foreach (GameObject g in all)
        {
            Victim v = g.GetComponent<Victim>();
            if (v == null || v.state != VictimState.Drowning) continue;

            float d = Vector3.Distance(throwPoint.position, g.transform.position);
            if (d < bestDist) { bestDist = d; best = v; }
        }
        return best;
    }

    void PullVictim()
    {
        if (currentBuoy == null || currentBuoy.victim == null)
        {
            GameManager.Instance.ShowMessage("Lance d'abord la bouée sur une victime (gâchette droite).");
            VoiceGuide.Play(VoiceGuide.NeedBuoyFirst, interrupt: false);
            return;
        }

        Victim v = currentBuoy.victim;
        if (v.state != VictimState.OnBuoy) return;

        if (Vector3.Distance(transform.position, v.transform.position) > pullRange)
        {
            GameManager.Instance.ShowMessage("Trop loin ! Rapproche-toi de la victime.");
            VoiceGuide.Play(VoiceGuide.TooFarPull, interrupt: false);
            return;
        }
        v.StartPull(this);
    }

    public void Board(Victim v)
    {
        onBoard.Add(v);
        if (currentBuoy != null) Destroy(currentBuoy.gameObject);   // seulement la bouée utilisée
        currentBuoy = null;

        v.transform.SetParent(seat);
        v.transform.localPosition = new Vector3(0f, 0f, -(onBoard.Count - 1) * 0.5f);

        bool moreVictims = GameManager.Instance != null
                        && (GameManager.Instance.SavedVictims + onBoard.Count < GameManager.Instance.TotalVictims);
        bool canTakeMore = onBoard.Count < capacity && moreVictims;

        GameManager.Instance.ShowMessage(canTakeMore
            ? "Victime à bord (" + onBoard.Count + "/" + capacity + ") ! Tu peux secourir une autre victime."
            : "Victime à bord (" + onBoard.Count + "/" + capacity + ") ! Retourne à la plage.");
        VoiceGuide.Play(canTakeMore ? VoiceGuide.VictimBoardedMore : VoiceGuide.VictimBoarded);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("BeachZone") && onBoard.Count > 0)
        {
            foreach (Victim v in onBoard)
            {
                Vector3 landPos = GameManager.Instance.beachDropPoint.position
                                + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-1f, 1f));
                v.Disembark(landPos, GameManager.Instance.medicalPoint.position);
            }
            GameManager.Instance.OnVictimsSaved(onBoard.Count);
            onBoard.Clear();
        }
    }
}