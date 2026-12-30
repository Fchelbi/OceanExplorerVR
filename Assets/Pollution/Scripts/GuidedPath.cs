using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Guided path of the beach mission (Pollution_Demo). It LISTENS to my events, like PollutionAudio:
///   Step 0 "Prends le détecteur"
///   Step 1 "Nettoie la plage"          counter = beach trash + trash floating near the shore + trash near the reef (swim)
///   Step 2 "Nettoie la mer"            counter = floating trash at sea, sorted in the crate of the rowing boat (BoatRide)
///   Step 3 "Trie sur le bateau"         counter = boat bins filled (sockets)
///   Step 4 "Plonge pour voir le récif"  after AssemblyStatus.Completed: final screen (reef %, score, time)
/// Steps 1 - 3 follow what is left to do (the player may take the boat before the beach is clean).
/// The wrist panel (on the left controller) shows the current step and the counter.
/// Haptics: the controller vibrates when it grabs trash, and on a good sort (SortingBin.Sorted).
/// Voice lines are played by PollutionAudio on the same events, so voice and panel always match.
/// Created by Tools > Ocean Explorer > Set up guided path.
/// </summary>
public class GuidedPath : MonoBehaviour
{
    [Header("Wrist panel (left hand)")]
    public TMP_Text stepTitle;     // "Étape 1 / 3"
    public TMP_Text stepText;      // "Nettoie la plage"
    public TMP_Text counterText;   // "Déchets : 3 / 15"

    [Header("Final screen")]
    public GameObject finalScreen;
    public TMP_Text finalText;
    [Tooltip("Distance in front of the player where the final screen appears (metres).")]
    public float finalDistance = 1.6f;

    [Header("Game")]
    public TrashSpawner beachSpawner;
    public ReefHealth reef;
    [Tooltip("Number of boat bins (sockets) to fill in step 2.")]
    public int boatSockets = 3;

    [Header("Score")]
    public int pointsGoodSort = 10;
    public int pointsWrongSort = -5;
    public int pointsBoatBin = 20;

    [Header("Haptics (vibration)")]
    [Range(0f, 1f)] public float grabAmplitude = 0.3f;
    public float grabDuration = 0.08f;
    [Range(0f, 1f)] public float goodSortAmplitude = 0.7f;
    public float goodSortDuration = 0.25f;

    private int step = 1;
    private bool turtleSaved;
    [Tooltip("Bonus points for freeing the turtle from the fishing net.")]
    public int pointsTurtle = 50;
    /// <summary>Current step: 0 detector, 1 beach, 2 sea (boat ride), 3 boat bins, 4 dive. Read by ObjectiveMarker and IdleHint.</summary>
    public int Step => step;
    private int score, goodSorts, wrongSorts;
    private float startTime, endTime = -1f, lastWrong = -999f;
    private readonly HashSet<GrabLogger> trashInBoatBins = new HashSet<GrabLogger>();
    private HapticImpulsePlayer lastHand;   // the controller that grabbed trash last

    static readonly string[] StepNames = { "Prends le détecteur", "Nettoie la plage", "Nettoie la mer", "Trie sur le bateau", "Plonge pour voir le récif" };
    const int LastStep = 4;

    void OnEnable()
    {
        SortingBin.Sorted += OnSorted;
        GrabLogger.Grabbed += OnGrabbed;
        AssemblyStatus.Completed += OnCompleted;
        TurtleRescue.Rescued += OnTurtleRescued;
    }

    void OnDisable()
    {
        SortingBin.Sorted -= OnSorted;
        GrabLogger.Grabbed -= OnGrabbed;
        AssemblyStatus.Completed -= OnCompleted;
        TurtleRescue.Rescued -= OnTurtleRescued;
    }

    void Start()
    {
        if (beachSpawner == null) beachSpawner = FindAnyObjectByType<TrashSpawner>();
        if (reef == null) reef = FindAnyObjectByType<ReefHealth>();
        if (finalScreen != null) finalScreen.SetActive(false);
        startTime = Time.time;
        // Step 0 only if there is a metal detector to take.
        step = DetectorDevice.Instance != null && !DetectorDevice.Instance.Held ? 0 : 1;
    }

    void Update()
    {
        // Step 0 -> 1: the detector is in the hand (or the player already sorts without it).
        if (step == 0 && (DetectorDevice.Instance == null || DetectorDevice.Instance.Held || goodSorts > 0))
            step = 1;

        // Steps 1 - 3: the first thing left to do (the boat ride shows step 2 while it goes to / waits at sea).
        if (step >= 1 && step < LastStep)
        {
            bool beachDone = BeachTotal() > 0 ? BeachRemaining() == 0 : true;
            bool seaDone = SeaTrash.RemainingOf(SeaTrash.Zone.Sea) == 0;
            bool atSea = BoatRide.Instance != null && BoatRide.Instance.AtOrToSea;
            step = !seaDone && atSea ? 2 : !beachDone ? 1 : !seaDone ? 2 : 3;
        }

        RefreshPanel();
        if (step == LastStep) RefreshFinalScreen();   // the reef % keeps going up if the last trash is sorted
    }

    // ---------------- Events ----------------

    void OnGrabbed(GrabLogger trash, SelectEnterEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor)
        {
            if (trashInBoatBins.Add(trash)) score += pointsBoatBin;   // each trash counts once
            return;
        }
        // Grabbed by a hand: remember it, and vibrate it.
        lastHand = args.interactorObject.transform.GetComponentInParent<HapticImpulsePlayer>();
        if (lastHand != null) lastHand.SendHapticImpulse(grabAmplitude, grabDuration);
    }

    void OnSorted(bool good, string trashTag)
    {
        if (good)
        {
            goodSorts++;
            score += pointsGoodSort;
            if (lastHand != null) lastHand.SendHapticImpulse(goodSortAmplitude, goodSortDuration);   // the hand that threw it
        }
        else if (Time.time - lastWrong > 2f)   // one wrong bin can touch the trigger several times
        {
            lastWrong = Time.time;
            wrongSorts++;
            score = Mathf.Max(0, score + pointsWrongSort);
        }
    }

    void OnTurtleRescued()
    {
        if (turtleSaved) return;
        turtleSaved = true;
        score += pointsTurtle;
    }

    /// <summary>Beach trash (spawner) + sea trash near the shore and near the reef.</summary>
    int BeachTotal() => (beachSpawner != null ? beachSpawner.SpawnedCount : 0)
                        + SeaTrash.TotalOf(SeaTrash.Zone.Shore) + SeaTrash.TotalOf(SeaTrash.Zone.Reef);
    int BeachRemaining() => (beachSpawner != null ? beachSpawner.Remaining : 0)
                            + SeaTrash.RemainingOf(SeaTrash.Zone.Shore) + SeaTrash.RemainingOf(SeaTrash.Zone.Reef);

    void OnCompleted()
    {
        if (step == LastStep) return;
        step = LastStep;
        endTime = Time.time;
        ShowFinalScreen();
    }

    // ---------------- Display ----------------

    void RefreshPanel()
    {
        if (stepTitle != null) stepTitle.text = $"Étape {step} / {LastStep}";
        if (stepText != null) stepText.text = $"{step}. {StepNames[step]}";
        if (counterText == null) return;

        if (step == 0)
            counterText.text = "Il est près des poubelles";
        else if (step == 1)
            counterText.text = $"Déchets : {BeachTotal() - BeachRemaining()} / {BeachTotal()}";
        else if (step == 2)
        {
            int total = SeaTrash.TotalOf(SeaTrash.Zone.Sea);
            bool inBoat = BoatRide.Instance != null && BoatRide.Instance.PlayerAboard;
            counterText.text = $"Mer : {total - SeaTrash.RemainingOf(SeaTrash.Zone.Sea)} / {total}" + (inBoat ? "" : "\nMonte dans la barque");
        }
        else if (step == 3)
            counterText.text = $"Déchets : {CountFilledSockets()} / {boatSockets}";
        else
            counterText.text = "Appuie sur le bouton rouge !";
    }

    int CountFilledSockets()
    {
        int n = 0;
        foreach (GrabLogger trash in trashInBoatBins)
            if (trash != null && trash.TryGetComponent(out UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable g)
                && g.isSelected && g.firstInteractorSelecting is XRSocketInteractor) n++;
        return n;
    }

    void ShowFinalScreen()
    {
        if (finalScreen == null) return;
        // In front of the player, at eye height, facing them.
        Transform head = Camera.main != null ? Camera.main.transform : null;
        if (head != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            finalScreen.transform.position = head.position + forward * finalDistance;
            finalScreen.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }
        finalScreen.SetActive(true);
        RefreshFinalScreen();
    }

    void RefreshFinalScreen()
    {
        if (finalText == null) return;
        int reefPercent = reef != null ? Mathf.RoundToInt(reef.Health * 100f) : 100;
        float seconds = (endTime > 0f ? endTime : Time.time) - startTime;
        string title = reefPercent >= 100 ? "Récif sauvé : 100 %" : $"Récif : {reefPercent} %";
        string bonus = turtleSaved ? $"<color=#5BE37A>Bonus : tortue sauvée ! +{pointsTurtle}</color>\n"
                     : TurtleRescue.Instance != null ? "<color=#AAAAAA>Bonus : une tortue attend de l'aide près du rivage...</color>\n"
                     : "";
        finalText.text =
            $"<size=140%><b>{title}</b></size>\n\n" +
            $"Score : {score}\n" +
            $"Temps : {(int)seconds / 60:00}:{(int)seconds % 60:00}\n" +
            $"Bons tris : {goodSorts}   Erreurs : {wrongSorts}\n" +
            bonus + "\n" +
            (reefPercent >= 100 ? "Appuie sur le bouton rouge pour plonger !"
                                : "Trie le dernier déchet du bateau pour sauver tout le récif.");
    }
}
