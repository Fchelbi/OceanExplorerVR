using System.Collections.Generic;
using UnityEngine;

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

    void Update()
    {
        bool throwNow = false;
        bool pullNow = false;
        bool gripNow = false;

        // Gâchette droite = lancer la bouée. La victime se prend avec le rayon + grip (G), voir Victim.cs
        if (VRControls.Instance != null)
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
        if (gripNow) ShowGrabHint();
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
            return;
        }
        if (onBoard.Count >= capacity)
        {
            GameManager.Instance.ShowMessage("Véhicule plein ! Retourne à la plage.");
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
        if (onBoard.Count >= capacity) return;

        if (currentBuoy == null || currentBuoy.victim == null)
            GameManager.Instance.ShowMessage("Lance d'abord la bouée sur une victime (gâchette droite).");
        else if (currentBuoy.victim.state == VictimState.OnBuoy)
            GameManager.Instance.ShowMessage("Vise la victime avec le rayon (à moins de 15 m), puis maintiens G.");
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
            return;
        }

        Victim v = currentBuoy.victim;
        if (v.state != VictimState.OnBuoy) return;

        if (Vector3.Distance(transform.position, v.transform.position) > pullRange)
        {
            GameManager.Instance.ShowMessage("Trop loin ! Rapproche-toi de la victime.");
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

        GameManager.Instance.ShowMessage("Victime à bord (" + onBoard.Count + "/" + capacity + ") ! Retourne à la plage.");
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