using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// All the game sounds of the beach (Pollution_Demo). It LISTENS to events of my other scripts:
///   GrabLogger.Grabbed      -> grab sound (hand) or "clunk" (trash put in a boat socket)
///   SortingBin.Sorted       -> happy sound + "Bravo, bon tri !"   or   wrong sound + "Attention, mauvaise poubelle."
///   TrashSpawner.Remaining  -> 0 = "La plage est propre ! Va au bateau."
///   AssemblyStatus.Completed-> success sound + "Mission réussie, le récif revit !" (the green ball appears)
/// At the start it says the welcome line. While the guide speaks, the ambient sounds (waves, seagulls) get quieter.
/// Created by Tools > Ocean Explorer > Set up audio.
/// </summary>
public class PollutionAudio : MonoBehaviour
{
    [Header("Effects")]
    public AudioClip grab;
    public AudioClip goodSort;
    public AudioClip wrongSort;
    public AudioClip socketFill;
    public AudioClip success;

    [Header("Voice lines (French, macOS voice Thomas)")]
    public AudioClip voiceWelcome;
    public AudioClip voiceGoodSort;
    public AudioClip voiceWrongSort;
    public AudioClip voiceBeachClean;
    public AudioClip voiceSuccess;
    public AudioClip voiceTakeDetector;    // "Prends le détecteur, près des poubelles, avec la main gauche."
    public AudioClip voiceDetectorReady;   // "Bien ! Il bipe plus vite près des déchets."

    [Header("Sources")]
    [Tooltip("2D source for the effects (heard the same in both ears).")]
    public AudioSource effectsSource;
    [Tooltip("2D source for the guide's voice.")]
    public AudioSource voiceSource;
    [Tooltip("Ambient loops (waves, seagulls), made quieter while the guide speaks.")]
    public AudioSource[] ambientSources;
    [Range(0f, 1f)] public float ambientWhileSpeaking = 0.4f;

    [Header("Timing")]
    public float welcomeDelay = 1.5f;
    [Tooltip("\"Bravo, bon tri !\" at most once every N seconds (not 15 times in a row).")]
    public float bravoCooldown = 10f;
    [Tooltip("A wrong sort can touch the bin trigger several times: one wrong sound per N seconds.")]
    public float wrongCooldown = 2f;

    [Tooltip("The beach TrashSpawner. Empty: found automatically.")]
    public TrashSpawner beachSpawner;

    private float lastBravo = -999f, lastWrong = -999f;
    private bool beachCleanSaid, successSaid;
    private float[] ambientVolumes;

    void OnEnable()
    {
        SortingBin.Sorted += OnSorted;
        GrabLogger.Grabbed += OnGrabbed;
        DesktopControls.Grabbed += OnDesktopGrabbed;
        DetectorDevice.PickedUp += OnDetectorPickedUp;
        AssemblyStatus.Completed += OnAssemblyCompleted;
    }

    void OnDisable()
    {
        SortingBin.Sorted -= OnSorted;
        GrabLogger.Grabbed -= OnGrabbed;
        DesktopControls.Grabbed -= OnDesktopGrabbed;
        DetectorDevice.PickedUp -= OnDetectorPickedUp;
        AssemblyStatus.Completed -= OnAssemblyCompleted;
    }

    void Start()
    {
        if (beachSpawner == null) beachSpawner = FindAnyObjectByType<TrashSpawner>();
        ambientVolumes = new float[ambientSources.Length];
        for (int i = 0; i < ambientSources.Length; i++)
            if (ambientSources[i] != null) ambientVolumes[i] = ambientSources[i].volume;
        Invoke(nameof(SayWelcome), welcomeDelay);
    }

    void Update()
    {
        // The beach is clean when every piece of trash of the spawner was sorted.
        if (!beachCleanSaid && beachSpawner != null && beachSpawner.SpawnedCount > 0 && beachSpawner.Remaining == 0
            && SeaTrash.RemainingOf(SeaTrash.Zone.Shore) == 0 && SeaTrash.RemainingOf(SeaTrash.Zone.Reef) == 0)
        {
            beachCleanSaid = true;
            Say(voiceBeachClean, important: true);
        }

        // Ducking: ambient quieter while the guide speaks, so the voice is clear.
        bool speaking = voiceSource != null && voiceSource.isPlaying;
        for (int i = 0; i < ambientSources.Length; i++)
        {
            if (ambientSources[i] == null) continue;
            float target = ambientVolumes[i] * (speaking ? ambientWhileSpeaking : 1f);
            ambientSources[i].volume = Mathf.MoveTowards(ambientSources[i].volume, target, Time.deltaTime);
        }
    }

    void SayWelcome()
    {
        Say(voiceWelcome, important: true);
        // Then step 0 of the guided path: take the detector (if it is still on the sand).
        if (voiceTakeDetector != null && DetectorDevice.Instance != null)
            Invoke(nameof(SayTakeDetector), (voiceWelcome != null ? voiceWelcome.length : 0f) + 0.4f);
    }

    void SayTakeDetector()
    {
        if (DetectorDevice.Instance != null && !DetectorDevice.Instance.Held) Say(voiceTakeDetector, important: true);
    }

    void OnDetectorPickedUp() => Say(voiceDetectorReady, important: true);

    void OnGrabbed(GrabLogger trash, SelectEnterEventArgs args)
    {
        bool bySocket = args.interactorObject is XRSocketInteractor;
        AudioClip clip = bySocket ? socketFill : grab;
        if (clip != null) AudioSource.PlayClipAtPoint(clip, trash.transform.position);   // 3D: heard where it happens
    }

    // Trash picked up with the G key (desktop test controls).
    void OnDesktopGrabbed(GameObject trash)
    {
        if (grab != null) AudioSource.PlayClipAtPoint(grab, trash.transform.position);
    }

    void OnSorted(bool good, string trashTag)
    {
        if (good)
        {
            Play(goodSort);
            if (Time.time - lastBravo >= bravoCooldown)
            {
                lastBravo = Time.time;
                Say(voiceGoodSort, important: false);
            }
        }
        else
        {
            if (Time.time - lastWrong < wrongCooldown) return;
            lastWrong = Time.time;
            Play(wrongSort);
            Say(voiceWrongSort, important: true);   // useful advice: it can cut a "Bravo"
        }
    }

    void OnAssemblyCompleted()
    {
        if (successSaid) return;   // only the first time the green ball appears
        successSaid = true;
        Play(success);
        Say(voiceSuccess, important: true);
    }

    void Play(AudioClip clip)
    {
        if (clip != null && effectsSource != null) effectsSource.PlayOneShot(clip);
    }

    /// <summary>True while the guide is speaking (IdleHint waits for silence).</summary>
    public bool IsSpeaking => voiceSource != null && voiceSource.isPlaying;

    /// <summary>Plays a voice line from another script (hints, turtle), with the same ducking of the ambient.</summary>
    public void SayLine(AudioClip line) => Say(line, important: true);

    /// <summary>Plays a voice line. Not important = only if the guide is not already speaking.</summary>
    void Say(AudioClip line, bool important)
    {
        if (line == null || voiceSource == null) return;
        if (voiceSource.isPlaying && !important) return;
        voiceSource.Stop();
        voiceSource.clip = line;
        voiceSource.Play();
    }
}
