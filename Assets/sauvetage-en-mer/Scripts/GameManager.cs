using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    [Header("Scénarios")]
    public GameObject victimPrefab;
    public Transform[] nearSpawns;
    public Transform[] farSpawns;
    public GameObject bigShip;
    public GameObject nearMarker;
    public GameObject farMarker;

    [Header("Véhicules")]
    public RescueTool boat;
    public RescueTool jetski;
    public CameraFollow cameraFollow;

    [Header("Plage")]
    public Transform beachDropPoint;
    public Transform medicalPoint;
    public BeachBuoy beachBuoy;         // bouée à ramasser avant de choisir un véhicule
    public GameObject locomotion;       // téléportation et rotation : actives sur la plage seulement
    public GameObject teleportZone;     // sable où l'on peut se téléporter

    [Header("UI")]
    public GameObject choicePanel;
    public GameObject endPanel;
    public TMP_Text alertText;
    public TMP_Text infoText;
    public TMP_Text messageText;
    public TMP_Text endText;

    int scenario;
    int totalVictims;
    int savedVictims;
    float timer;
    float penalty;
    float messageTimer;
    bool playing;
    bool hasBuoy;
    const string BuoyHint = "Téléporte-toi (I ou stick droit) près de la bouée, puis maintiens G pour la prendre.";
    RescueTool activeTool;
    public RescueTool ActiveTool => activeTool;   // véhicule choisi (null avant le choix)
    public bool IsPlaying => playing;
    public int SavedVictims => savedVictims;
    public int TotalVictims => totalVictims;
    Transform currentTarget;

    void Awake()
    {
        Instance = this;
        Victim.ResetHelpCooldown();
    }

    void Start()
    {
        SetVehicleActive(boat, false);
        SetVehicleActive(jetski, false);
        endPanel.SetActive(false);
        messageText.text = "";

        // Le menu des véhicules s'ouvre quand le joueur prend la bouée
        choicePanel.SetActive(false);
        infoText.text = "";
        messageText.text = BuoyHint;

        scenario = Random.Range(1, 3);   // 1 ou 2
        SpawnScenario();
    }

    void SpawnScenario()
    {
        Transform[] spawns = (scenario == 1) ? nearSpawns : farSpawns;

        foreach (Transform s in spawns)
            Instantiate(victimPrefab, s.position, Quaternion.identity);
        totalVictims = spawns.Length;

        bigShip.SetActive(scenario == 2);
        nearMarker.SetActive(scenario == 1);
        farMarker.SetActive(scenario == 2);
        currentTarget = (scenario == 1) ? nearMarker.transform : farMarker.transform;

        alertText.text = (scenario == 1)
            ? "ALERTE : une personne se noie près de la plage !"
            : "ALERTE : un grand navire est en détresse au large ! Plusieurs personnes sont à l'eau !";
        VoiceGuide.PlayWithSiren(scenario == 1 ? VoiceGuide.AlertNear : VoiceGuide.AlertFar);
    }

    public void OnBuoyPicked()
    {
        if (hasBuoy) return;
        hasBuoy = true;
        infoText.text = "";
        choicePanel.SetActive(true);
        ShowMessage("Bouée récupérée ! Relâche G et choisis ton véhicule.");
        VoiceGuide.StopSiren();
        VoiceGuide.Play(VoiceGuide.BuoyPicked);
    }

    public void ChooseVehicle(int choice)
    {
        if (playing || !hasBuoy) return;

        if (choice != scenario)
        {
            penalty += 10f;
            ShowMessage("Mauvais choix ! Près de la plage : bateau. Au large : jet-ski. (+10 s)");
            VoiceGuide.Play(VoiceGuide.WrongVehicle);
            return;
        }

        choicePanel.SetActive(false);
        teleportZone.SetActive(false);
        locomotion.SetActive(false);             // à bord, le rig suit le véhicule
        activeTool = (choice == 1) ? boat : jetski;
        beachBuoy.Board(activeTool.buoyPoint);   // la bouée part avec le véhicule
        activeTool.boardBuoy = beachBuoy.gameObject;
        SetVehicleActive(activeTool, true);
        cameraFollow.target = activeTool.transform;
        playing = true;
        ShowMessage("Bon choix ! Suis le marqueur jaune.");
        VoiceGuide.Play(choice == 1 ? VoiceGuide.GoodChoiceBoat : VoiceGuide.GoodChoiceJetski);
    }

    void SetVehicleActive(RescueTool tool, bool value)
    {
        tool.enabled = value;
        tool.GetComponent<VehicleController>().enabled = value;
    }

    void Update()
    {
        if (playing)
        {
            timer += Time.deltaTime;

            Transform target = (activeTool.onBoard.Count > 0) ? beachDropPoint : currentTarget;
            float dist = Vector3.Distance(activeTool.transform.position, target.position);

            infoText.text = "Sauvés : " + savedVictims + "/" + totalVictims
                          + "\nTemps : " + timer.ToString("0") + " s"
                          + "\nDistance : " + dist.ToString("0") + " m";
        }

        if (messageTimer > 0f)
        {
            messageTimer -= Time.deltaTime;
            if (messageTimer <= 0f) messageText.text = hasBuoy ? "" : BuoyHint;
        }
    }

    public void ShowMessage(string msg)
    {
        messageText.text = msg;
        messageTimer = 4f;
    }

    public void OnVictimsSaved(int count)
    {
        savedVictims += count;
        if (savedVictims >= totalVictims) EndMission();
    }

    void EndMission()
    {
        playing = false;
        SetVehicleActive(activeTool, false);
        endPanel.SetActive(true);
        endText.text = "Mission réussie !\nTemps : " + timer.ToString("0") + " s"
                     + "\nPénalités : " + penalty.ToString("0") + " s"
                     + "\nScore total : " + (timer + penalty).ToString("0") + " s";
        VoiceGuide.Play(VoiceGuide.MissionSuccess);
    }

    public void Restart()
    {
        Debug.Log("GameManager : Restart()");
        VoiceGuide.StopAll();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}