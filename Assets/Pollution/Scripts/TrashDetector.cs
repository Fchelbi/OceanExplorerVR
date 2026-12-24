using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Trash detector for the LEFT HAND (put it on "Left Controller" in the XR Origin).
/// Like a metal detector:
/// - every trash closer than detectRange (5 m) GLOWS: the closer, the brighter (emission of the material);
/// - a BEEP plays, faster and higher when the closest trash is near.
/// Trash = objects with the tags Plastic, Glass or Metal (the Trash_ prefabs). Trash held in a hand is ignored.
/// The beep sound is made by code (a short sine wave), so no audio file is needed.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class TrashDetector : MonoBehaviour
{
    [Header("Detection")]
    [Tooltip("The hand that detects. Empty: this object (the Left Controller).")]
    public Transform hand;
    [Tooltip("Distance in metres where the detector starts to react.")]
    public float detectRange = 5f;
    [Tooltip("Tags of the trash to detect.")]
    public string[] trashTags = { "Plastic", "Glass", "Metal" };

    [Header("Glow")]
    public Color glowColor = new Color(0.2f, 1f, 0.4f);   // green
    [Tooltip("Glow strength when the hand touches the trash.")]
    public float maxGlow = 3f;

    [Header("Beep")]
    [Tooltip("Time between two beeps at the edge of the range (slow).")]
    public float slowestInterval = 1f;
    [Tooltip("Time between two beeps when the hand is on the trash (fast).")]
    public float fastestInterval = 0.1f;
    [Range(0f, 1f)] public float volume = 0.15f;

    /// <summary>Raised at each beep with the closeness: 0 = at the edge of the range, 1 = on the trash.
    /// The metal detector device makes its light blink with it.</summary>
    public event System.Action<float> Beeped;

    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    AudioSource speaker;
    AudioClip beep;
    float beepTimer;
    float nextScan;

    readonly List<GameObject> trash = new List<GameObject>();                     // trash found in the scene
    readonly Dictionary<GameObject, List<Material>> materials = new Dictionary<GameObject, List<Material>>();
    readonly HashSet<GameObject> glowing = new HashSet<GameObject>();             // trash glowing now

    void Awake()
    {
        if (hand == null) hand = transform;
        speaker = GetComponent<AudioSource>();
        speaker.playOnAwake = false;
        speaker.spatialBlend = 0f;   // 2D sound: same volume in both ears, easy to hear
        beep = MakeBeep(880f, 0.05f);   // short and soft
    }

    void Update()
    {
        // 1. Find the trash every half second (new trash is spawned, sorted trash is destroyed).
        if (Time.time >= nextScan)
        {
            nextScan = Time.time + 0.5f;
            ScanTrash();
        }

        // 2. Find the CLOSEST trash (not held), only that one glows.
        float nearest = float.MaxValue;
        GameObject closest = null;
        foreach (GameObject t in trash)
        {
            if (t == null) continue;                           // destroyed (sorted in a bin)
            bool held = (t.TryGetComponent(out XRGrabInteractable grab) && grab.isSelected) || DesktopControls.IsCarried(t);
            if (held) continue;
            float d = Vector3.Distance(hand.position, t.transform.position);
            if (d < detectRange && d < nearest) { nearest = d; closest = t; }
        }
        foreach (GameObject t in new List<GameObject>(glowing))
            if (t != closest) { glowing.Remove(t); if (t != null) SetGlow(t, Color.black); }   // glow off
        if (closest != null)
        {
            float closeness = 1f - nearest / detectRange;      // 0 at the edge, 1 on the trash
            SetGlow(closest, glowColor * (maxGlow * closeness));
            glowing.Add(closest);
        }

        // 3. Beep: the closer the trash, the shorter the time between beeps (and the higher the sound).
        if (nearest < detectRange)
        {
            float t01 = nearest / detectRange;                 // 0 = very close, 1 = far
            float interval = Mathf.Lerp(fastestInterval, slowestInterval, t01);
            beepTimer += Time.deltaTime;
            if (beepTimer >= interval)
            {
                beepTimer = 0f;
                speaker.pitch = Mathf.Lerp(1.5f, 1f, t01);
                speaker.PlayOneShot(beep, volume);
                Beeped?.Invoke(1f - t01);
            }
        }
        else beepTimer = 0f;
    }

    void OnDisable()
    {
        foreach (GameObject t in glowing) if (t != null) SetGlow(t, Color.black);
        glowing.Clear();
    }

    /// <summary>Collects every object with one of the trash tags.</summary>
    void ScanTrash()
    {
        trash.Clear();
        foreach (string tag in trashTags)
            trash.AddRange(GameObject.FindGameObjectsWithTag(tag));
        glowing.RemoveWhere(t => t == null);
        // Forget destroyed trash and free its material copies.
        var gone = new List<GameObject>();
        foreach (var pair in materials)
            if (pair.Key == null) { foreach (Material m in pair.Value) Destroy(m); gone.Add(pair.Key); }
        foreach (GameObject g in gone) materials.Remove(g);
    }

    /// <summary>Turns on the Emission of the trash's materials with this color (black = off).</summary>
    void SetGlow(GameObject t, Color color)
    {
        if (!materials.TryGetValue(t, out List<Material> list))
        {
            // First time: take copies of the materials (.materials), so only THIS trash glows.
            list = new List<Material>();
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
                list.AddRange(r.materials);
            foreach (Material m in list) m.EnableKeyword("_EMISSION");
            materials[t] = list;
        }
        foreach (Material m in list) m.SetColor(EmissionColor, color);
    }

    /// <summary>Builds a short "bip" sound: a sine wave with a quick fade in and fade out.</summary>
    static AudioClip MakeBeep(float frequency, float seconds)
    {
        const int rate = 44100;
        int samples = Mathf.CeilToInt(rate * seconds);
        float[] data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float time = (float)i / rate;
            float fade = Mathf.Min(1f, Mathf.Min(i, samples - i) / (rate * 0.005f));   // 5 ms fade, no click
            data[i] = Mathf.Sin(2f * Mathf.PI * frequency * time) * fade;
        }
        AudioClip clip = AudioClip.Create("Beep", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
