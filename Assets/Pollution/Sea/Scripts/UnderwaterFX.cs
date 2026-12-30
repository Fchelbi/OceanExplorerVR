using UnityEngine;

/// <summary>
/// The underwater feeling, switched on when the camera goes under the surface (SwimMode.Underwater), off when it comes out:
///   - blue FOG (Exponential) and a blue camera background (the sky is not drawn under water);
///   - LIGHT: the sun gets bluer and weaker, the ambient light becomes a flat blue;
///   - SOUND: the beach ambience (waves, seagulls) is muffled by an Audio Low Pass Filter, an underwater loop fades in;
///   - BUBBLES: a few around the face, and slow bubbles rising from both hands (small particle systems);
///   - LIGHT RAYS: a few soft additive beams under the surface, around the player, slowly turning;
///   - the first time: the voice "Regarde le récif… ramasse les déchets pour le sauver."
/// Everything is restored exactly when the head comes out. Light for Quest: no post-processing, few particles,
/// the fog is computed in the shaders (the scene keeps a very light fog above water so the fog shaders are in the build).
/// </summary>
public class UnderwaterFX : MonoBehaviour
{
    [Header("Fog and light")]
    public Color fogColor = new Color(0.05f, 0.33f, 0.45f);
    public float fogDensity = 0.07f;
    public Color sunTint = new Color(0.55f, 0.8f, 1f);
    [Range(0f, 1f)] public float sunFactor = 0.65f;
    public Color ambient = new Color(0.16f, 0.36f, 0.48f);

    [Header("Sound")]
    public AudioSource[] muffled;            // the beach ambience
    public float muffledCutoff = 700f;
    public AudioSource underwaterLoop;
    public float loopVolume = 0.5f;

    [Header("Bubbles and rays")]
    public ParticleSystem[] bubbles;         // face + hands
    public Transform rays;

    [Header("Voice")]
    public PollutionAudio voice;
    public AudioClip firstDiveVoice;

    bool on, saidFirst;
    // Saved state above water.
    bool fog; FogMode fogMode; Color fogCol; float fogDens;
    UnityEngine.Rendering.SphericalHarmonicsL2 ambProbe;
    Color sunColor; float sunIntensity;
    CameraClearFlags clear; Color background;
    AudioLowPassFilter[] filters;

    void Start()
    {
        filters = new AudioLowPassFilter[muffled.Length];
        for (int i = 0; i < muffled.Length; i++)
        {
            if (muffled[i] == null) continue;
            filters[i] = muffled[i].GetComponent<AudioLowPassFilter>();
            if (filters[i] == null) filters[i] = muffled[i].gameObject.AddComponent<AudioLowPassFilter>();
            filters[i].cutoffFrequency = muffledCutoff;
            filters[i].enabled = false;
        }
        if (underwaterLoop != null) { underwaterLoop.volume = 0f; underwaterLoop.loop = true; }
        foreach (ParticleSystem p in bubbles) if (p != null) p.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (rays != null) rays.gameObject.SetActive(false);
    }

    void OnEnable() => SwimMode.UnderwaterChanged += Switch;
    void OnDisable()
    {
        SwimMode.UnderwaterChanged -= Switch;
        if (on) Switch(false);
    }

    void Update()
    {
        if (underwaterLoop != null)
        {
            float target = on ? loopVolume : 0f;
            underwaterLoop.volume = Mathf.MoveTowards(underwaterLoop.volume, target, Time.deltaTime * 0.8f);
            if (underwaterLoop.volume <= 0f && underwaterLoop.isPlaying && !on) underwaterLoop.Stop();
        }
        if (on && rays != null)
        {
            Transform head = PlayerRig.Head;
            if (head != null) rays.position = new Vector3(head.position.x, SwimMode.WaterY, head.position.z);
            rays.Rotate(0f, 3f * Time.deltaTime, 0f, Space.World);
        }
    }

    void Switch(bool under)
    {
        if (under == on) return;
        on = under;
        Light sun = RenderSettings.sun;
        Camera cam = Camera.main;
        if (under)
        {
            fog = RenderSettings.fog; fogMode = RenderSettings.fogMode; fogCol = RenderSettings.fogColor; fogDens = RenderSettings.fogDensity;
            ambProbe = RenderSettings.ambientProbe;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            var probe = new UnityEngine.Rendering.SphericalHarmonicsL2();
            probe.AddAmbientLight(ambient);                               // flat blue light from every side
            RenderSettings.ambientProbe = probe;
            if (sun != null) { sunColor = sun.color; sunIntensity = sun.intensity; sun.color = sunColor * sunTint; sun.intensity = sunIntensity * sunFactor; }
            if (cam != null) { clear = cam.clearFlags; background = cam.backgroundColor; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = fogColor; }
            if (underwaterLoop != null && !underwaterLoop.isPlaying) underwaterLoop.Play();
            foreach (ParticleSystem p in bubbles) if (p != null) p.Play(true);
            if (!saidFirst && voice != null && firstDiveVoice != null) { saidFirst = true; voice.SayLine(firstDiveVoice); }
        }
        else
        {
            RenderSettings.fog = fog; RenderSettings.fogMode = fogMode; RenderSettings.fogColor = fogCol; RenderSettings.fogDensity = fogDens;
            RenderSettings.ambientProbe = ambProbe;
            if (sun != null) { sun.color = sunColor; sun.intensity = sunIntensity; }
            if (cam != null) { cam.clearFlags = clear; cam.backgroundColor = background; }
            foreach (ParticleSystem p in bubbles) if (p != null) p.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        foreach (AudioLowPassFilter f in filters) if (f != null) f.enabled = under;
        if (rays != null) rays.gameObject.SetActive(under);
    }
}
