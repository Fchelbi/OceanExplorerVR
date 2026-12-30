using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

// Joue les instructions vocales en français depuis Resources/Voices/ (sans configuration manuelle).
// Appuie sur R en jeu pour réécouter la dernière consigne vocale.
public class VoiceGuide : MonoBehaviour
{
    public const string AlertSiren = "00_alert_siren";
    public const string AlertNear = "01_alert_near";
    public const string AlertFar = "02_alert_far";
    public const string TooFarBuoy = "03_too_far_buoy";
    public const string BuoyPicked = "04_buoy_picked";
    public const string WrongVehicle = "05_wrong_vehicle";
    public const string GoodChoiceBoat = "06_good_choice_boat";
    public const string GoodChoiceJetski = "07_good_choice_jetski";
    public const string BuoyHooked = "08_buoy_hooked";
    public const string VictimGrabbed = "09_victim_grabbed";
    public const string OverVehicle = "10_over_vehicle";
    public const string VictimDropped = "11_victim_dropped";
    public const string VictimBoarded = "12_victim_boarded";
    public const string VictimBoardedMore = "13_victim_boarded_more";
    public const string TooFarPull = "14_too_far_pull";
    public const string NeedBuoyFirst = "15_need_buoy_first";
    public const string VehicleFull = "16_vehicle_full";
    public const string BuoyAlreadyHooked = "17_buoy_already_hooked";
    public const string MissionSuccess = "18_mission_success";

    static VoiceGuide instance;

    [Range(0f, 1f)]
    public float volume = 1f;
    [Range(0f, 1f)]
    public float sirenVolume = 0.60f;
    [Range(0f, 1f)]
    public float sirenDuckFactor = 0.38f;
    [Range(0f, 15f)]
    public float sirenStartTime = 0f;
    [Range(0f, 6f)]
    public float voiceDelayDuringSiren = 2.0f;
    [Range(0.2f, 3f)]
    public float flashFrequencyHz = 1.0f;
    [Range(0f, 0.8f)]
    public float flashMaxAlpha = 0.32f;

    AudioSource source;
    AudioSource sirenSource;
    readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
    Coroutine alarmRoutine;
    bool alarmActive;
    float currentSirenVol;
    GameObject flashQuad;
    Material flashMat;
    string lastKey;
    float lastTime = -10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStaticState()
    {
        instance = null;
    }

    static VoiceGuide EnsureInstance()
    {
        if (instance != null) return instance;

        VoiceGuide existing = FindAnyObjectByType<VoiceGuide>();
        if (existing != null)
        {
            instance = existing;
            return instance;
        }

        GameObject go = new GameObject("VoiceGuide");
        instance = go.AddComponent<VoiceGuide>();
        return instance;
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        cache.Clear();
        lastKey = null;
        lastTime = -10f;

        source = GetComponent<AudioSource>();
        if (source == null) source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.mute = false;
        source.spatialBlend = 0f;
        source.ignoreListenerPause = true;

        sirenSource = gameObject.AddComponent<AudioSource>();
        sirenSource.playOnAwake = false;
        sirenSource.loop = true;
        sirenSource.mute = false;
        sirenSource.spatialBlend = 0f;
        sirenSource.ignoreListenerPause = true;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !string.IsNullOrEmpty(lastKey))
            PlayClip(lastKey, interrupt: true, bypassCooldown: true);
    }

    void OnDestroy()
    {
        HideFlash();
        if (flashMat != null) Destroy(flashMat);
        if (flashQuad != null) Destroy(flashQuad);
        if (instance == this) instance = null;
    }

    public static void Play(string key, bool interrupt = true)
    {
        if (string.IsNullOrEmpty(key)) return;
        EnsureInstance().PlayClip(key, interrupt, bypassCooldown: false);
    }

    public static void StopAll()
    {
        if (instance == null) return;
        instance.StopAlarm();
        if (instance.source != null) instance.source.Stop();
        instance.lastKey = null;
        instance.lastTime = -10f;
    }

    // Arrête immédiatement la sirène et le clignotement rouge (appelé quand la bouée est prise).
    public static void StopSiren()
    {
        if (instance == null) return;
        instance.StopAlarm();
    }

    // Lance la sirène + clignotement rouge en continu jusqu'à StopSiren(),
    // puis joue la consigne vocale pendant que la sirène baisse légèrement.
    public static void PlayWithSiren(string voiceKey)
    {
        if (string.IsNullOrEmpty(voiceKey)) return;
        EnsureInstance().StartIntroAlert(voiceKey);
    }

    void StartIntroAlert(string voiceKey)
    {
        StopAlarm();
        alarmActive = true;
        lastKey = voiceKey;
        alarmRoutine = StartCoroutine(AlarmLoopRoutine(voiceKey));
    }

    void StopAlarm()
    {
        alarmActive = false;
        if (alarmRoutine != null)
        {
            StopCoroutine(alarmRoutine);
            alarmRoutine = null;
        }
        if (sirenSource != null) sirenSource.Stop();
        currentSirenVol = 0f;
        HideFlash();
    }

    IEnumerator AlarmLoopRoutine(string voiceKey)
    {
        // Laisse une frame pour que la caméra XR et l'AudioListener soient prêts
        yield return null;
        if (!alarmActive) yield break;

        AudioClip siren = LoadClip(AlertSiren);
        if (siren == null)
        {
            Debug.LogWarning("VoiceGuide : sirène introuvable dans Resources/Voices/" + AlertSiren);
        }
        else if (siren.loadState != AudioDataLoadState.Loaded)
        {
            siren.LoadAudioData();
            float wait = 0f;
            while (siren.loadState == AudioDataLoadState.Loading && wait < 1.5f)
            {
                wait += 0.05f;
                yield return null;
            }
            if (siren.loadState != AudioDataLoadState.Loaded)
                Debug.LogWarning("VoiceGuide : échec de chargement de la sirène (" + siren.loadState + ")");
        }

        if (!alarmActive) yield break;

        if (siren != null)
        {
            sirenSource.Stop();
            sirenSource.clip = siren;
            sirenSource.loop = true;
            sirenSource.mute = false;
            sirenSource.spatialBlend = 0f;
            sirenSource.volume = 0f;
            if (sirenStartTime > 0.01f && siren.length > 0.5f)
                sirenSource.time = Mathf.Clamp(sirenStartTime, 0f, siren.length - 0.5f);
            sirenSource.Play();
            Debug.Log("VoiceGuide : alarme continue jusqu'à prise de la bouée (" + siren.name + ", vol=" + sirenVolume + ")");
        }

        EnsureFlashOverlay();
        float elapsed = 0f;
        bool voiceStarted = false;
        currentSirenVol = 0f;

        while (alarmActive)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            elapsed += dt;

            // Lance la voix d'alerte après voiceDelayDuringSiren sans couper la sirène
            if (!voiceStarted && elapsed >= voiceDelayDuringSiren)
            {
                voiceStarted = true;
                PlayClip(voiceKey, interrupt: true, bypassCooldown: true);
            }

            // Clignotement rouge continu et confortable (~flashFrequencyHz flash/s)
            float pulse = Mathf.Pow(0.5f - 0.5f * Mathf.Cos(elapsed * Mathf.PI * 2f * flashFrequencyHz), 1.4f);
            float fadeIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.25f, elapsed));
            SetFlashAlpha(pulse * fadeIn * flashMaxAlpha);

            // Baisse automatiquement le volume de la sirène quand le guide parle
            if (siren != null)
            {
                float targetVol = sirenVolume * fadeIn * (source != null && source.isPlaying ? sirenDuckFactor : 1f);
                currentSirenVol = Mathf.MoveTowards(currentSirenVol, targetVol, dt * 1.8f);
                sirenSource.volume = currentSirenVol;
            }

            yield return null;
        }

        if (sirenSource != null) sirenSource.Stop();
        HideFlash();
        alarmRoutine = null;
    }

    void EnsureFlashOverlay()
    {
        // Cible la caméra VR active (celle qui porte l'AudioListener actif), sinon Camera.main
        Camera cam = null;
        foreach (AudioListener listener in FindObjectsByType<AudioListener>())
        {
            if (listener.isActiveAndEnabled)
            {
                cam = listener.GetComponent<Camera>();
                if (cam != null) break;
            }
        }
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        if (flashQuad == null)
        {
            flashQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flashQuad.name = "AlertRedFlash";
            Destroy(flashQuad.GetComponent<Collider>());

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            bool isUrpUnlit = sh != null;
            if (!isUrpUnlit) sh = Shader.Find("Sprites/Default");

            flashMat = new Material(sh);
            if (isUrpUnlit)
            {
                flashMat.SetFloat("_Surface", 1f);
                flashMat.SetFloat("_Blend", 0f);
                flashMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                flashMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                flashMat.SetFloat("_ZWrite", 0f);
                flashMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            flashMat.renderQueue = 4000;

            Renderer r = flashQuad.GetComponent<Renderer>();
            r.material = flashMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        flashQuad.transform.SetParent(cam.transform, false);
        flashQuad.transform.localPosition = new Vector3(0f, 0f, 0.35f);
        flashQuad.transform.localRotation = Quaternion.identity;
        flashQuad.transform.localScale = new Vector3(2.6f, 2.6f, 1f);
        flashQuad.SetActive(true);
        SetFlashAlpha(0f);
    }

    void SetFlashAlpha(float alpha)
    {
        if (flashMat == null) return;
        Color c = new Color(0.95f, 0.08f, 0.05f, Mathf.Clamp01(alpha));
        if (flashMat.HasProperty("_BaseColor")) flashMat.SetColor("_BaseColor", c);
        if (flashMat.HasProperty("_Color")) flashMat.SetColor("_Color", c);
    }

    void HideFlash()
    {
        SetFlashAlpha(0f);
        if (flashQuad != null) flashQuad.SetActive(false);
    }

    AudioClip LoadClip(string key)
    {
        if (cache.TryGetValue(key, out AudioClip clip) && clip != null)
            return clip;

        clip = Resources.Load<AudioClip>("Voices/" + key);
        if (clip != null) cache[key] = clip;
        return clip;
    }

    void PlayClip(string key, bool interrupt, bool bypassCooldown)
    {
        if (!bypassCooldown && key == lastKey && Time.unscaledTime - lastTime < 2f)
            return;
        if (!interrupt && source.isPlaying)
            return;

        AudioClip clip = LoadClip(key);
        if (clip == null)
        {
            Debug.LogWarning("VoiceGuide : audio introuvable dans Resources/Voices/" + key);
            return;
        }

        lastKey = key;
        lastTime = Time.unscaledTime;
        source.Stop();
        source.clip = clip;
        source.volume = volume;
        source.Play();
    }
}
