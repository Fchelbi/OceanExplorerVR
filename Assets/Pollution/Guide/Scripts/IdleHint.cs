using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Voice hint when the player is stuck: if nothing happens for 20 seconds (no grab, no sort, no new step),
/// the guide says what to do now, for the current step (same logic as the arrow of ObjectiveMarker).
/// Then it waits 30 seconds before the next hint. It never cuts the guide while he is already speaking.
/// </summary>
public class IdleHint : MonoBehaviour
{
    public GuidedPath guide;
    public PollutionAudio voice;

    [Header("Voice lines (French, macOS voice Thomas)")]
    public AudioClip hintDetector;   // "Le détecteur est posé près des poubelles. Suis la flèche jaune !"
    public AudioClip hintTrash;      // "Suis la flèche jaune pour trouver un déchet, puis prends-le."
    public AudioClip hintBin;        // "Jette le déchet dans la bonne poubelle : jaune ... verte ... bleue ..."
    public AudioClip hintSea;        // "Monte dans la barque, au bord de l'eau, pour nettoyer la mer."
    public AudioClip hintBoat;       // "Suis la flèche jusqu'au bateau, et range chaque déchet dans sa petite poubelle."
    public AudioClip hintDive;       // "Appuie sur le bouton rouge pour plonger et voir le récif."

    [Header("Timing")]
    public float idleTime = 20f;
    public float repeatTime = 30f;
    [Tooltip("No hint during the welcome lines at the start.")]
    public float startDelay = 12f;

    float nextHint;
    int lastStep = -1;

    void OnEnable()
    {
        SortingBin.Sorted += OnSorted;
        GrabLogger.Grabbed += OnGrabbed;
        DesktopControls.Grabbed += OnDesktopGrabbed;
        DetectorDevice.PickedUp += Progress;
        AssemblyStatus.Completed += Progress;
        TurtleRescue.Rescued += Progress;
    }

    void OnDisable()
    {
        SortingBin.Sorted -= OnSorted;
        GrabLogger.Grabbed -= OnGrabbed;
        DesktopControls.Grabbed -= OnDesktopGrabbed;
        DetectorDevice.PickedUp -= Progress;
        AssemblyStatus.Completed -= Progress;
        TurtleRescue.Rescued -= Progress;
    }

    void Start()
    {
        if (guide == null) guide = FindAnyObjectByType<GuidedPath>();
        if (voice == null) voice = FindAnyObjectByType<PollutionAudio>();
        nextHint = Time.time + startDelay + idleTime;
    }

    void OnSorted(bool good, string tag) => Progress();
    void OnGrabbed(GrabLogger trash, SelectEnterEventArgs args) => Progress();
    void OnDesktopGrabbed(GameObject trash) => Progress();

    /// <summary>The player did something: the 20 seconds start again.</summary>
    public void Progress() => nextHint = Mathf.Max(nextHint, Time.time + idleTime);

    void Update()
    {
        int step = guide != null ? guide.Step : 1;
        if (step != lastStep) { lastStep = step; nextHint = Mathf.Max(nextHint, Time.time + idleTime); }
        if (Time.time < nextHint || voice == null) return;
        if (voice.IsSpeaking) { nextHint = Time.time + 2f; return; }   // wait for silence

        voice.SayLine(HintFor(step));
        nextHint = Time.time + repeatTime;
    }

    AudioClip HintFor(int step)
    {
        switch (step)
        {
            case 0: return hintDetector;
            case 1: return ObjectiveMarker.HeldTrash() != null ? hintBin : hintTrash;
            case 2:
                if (BoatRide.Instance != null && !BoatRide.Instance.PlayerAboard) return hintSea;
                return ObjectiveMarker.HeldTrash() != null ? hintBin : hintTrash;
            case 3: return hintBoat;
            default: return hintDive;
        }
    }
}
