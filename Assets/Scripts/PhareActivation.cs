using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Le phare s'allume quand la boule est posée dans le Socket de la lanterne :
/// - la boule brille fort (au lancement elle brille légèrement) ;
/// - une lumière éclaire autour de la lanterne ;
/// - deux faisceaux opposés tournent lentement, légèrement relevés pour ne pas éblouir le joueur ;
/// - un carillon sonne une fois, puis un bourdonnement doux tourne en boucle.
/// Boule retirée : tout s'éteint en douceur. Les sons ne se superposent jamais (une seule source chacun,
/// arrêtée avant de rejouer). A placer sur la Lanterne.
/// </summary>
public class PhareActivation : MonoBehaviour
{
    [Header("Références")]
    public XRSocketInteractor socket;
    public Renderer boule;
    public Light lumiere;
    public Transform pivotFaisceaux;
    public Renderer[] faisceaux;
    public AudioSource sourceCarillon;
    public AudioSource sourceBourdon;

    [Header("Réglages")]
    public Color couleurBoule = new Color(1f, 0.7f, 0.1f);
    public float brillanceRepos = 0.6f;
    public float brillanceAllume = 4f;
    public float intensiteLumiere = 400000f;
    [Range(0f, 2f)] public float intensiteFaisceaux = 0.45f;
    [Tooltip("Secondes pour un tour complet des faisceaux.")]
    public float dureeTour = 20f;
    public float volumeCarillon = 0.6f;
    public float volumeBourdon = 0.3f;
    public float dureeAllumage = 1.5f;
    public float dureeExtinction = 1.2f;

    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly int IntensiteId = Shader.PropertyToID("_Intensite");
    MaterialPropertyBlock blocBoule, blocFaisceau;
    float niveau;        // 0 éteint .. 1 allumé
    float cible;
    public bool Allume => cible > 0.5f;
    /// <summary>Multiplicateur de volume des sons du phare (baissé par AmbianceSonore pendant une voix).</summary>
    public float Attenuation { get; set; } = 1f;

    void Awake()
    {
        blocBoule = new MaterialPropertyBlock();
        blocFaisceau = new MaterialPropertyBlock();
        if (sourceBourdon != null) { sourceBourdon.loop = true; sourceBourdon.playOnAwake = false; sourceBourdon.Stop(); }
        if (sourceCarillon != null) { sourceCarillon.loop = false; sourceCarillon.playOnAwake = false; sourceCarillon.Stop(); }
        Appliquer(0f);
    }

    void OnEnable()
    {
        if (socket == null) return;
        socket.selectEntered.AddListener(OnPose);
        socket.selectExited.AddListener(OnRetrait);
        if (socket.hasSelection) OnPose(null);
    }

    void OnDisable()
    {
        if (socket == null) return;
        socket.selectEntered.RemoveListener(OnPose);
        socket.selectExited.RemoveListener(OnRetrait);
    }

    void OnPose(SelectEnterEventArgs args)
    {
        if (cible > 0.5f) return;
        cible = 1f;
        if (sourceCarillon != null)
        {
            sourceCarillon.Stop();              // jamais deux carillons à la fois
            sourceCarillon.volume = volumeCarillon * Attenuation;
            sourceCarillon.Play();
        }
        if (sourceBourdon != null && !sourceBourdon.isPlaying)
        {
            sourceBourdon.volume = 0f;
            sourceBourdon.PlayDelayed(1.2f);    // le bourdonnement commence après le carillon
        }
    }

    void OnRetrait(SelectExitEventArgs args)
    {
        if (socket != null && socket.hasSelection) return;
        cible = 0f;
    }

    void Update()
    {
        float duree = cible > niveau ? dureeAllumage : dureeExtinction;
        niveau = Mathf.MoveTowards(niveau, cible, Time.deltaTime / Mathf.Max(0.05f, duree));
        Appliquer(niveau);

        if (pivotFaisceaux != null && niveau > 0f)
            pivotFaisceaux.Rotate(0f, 360f / Mathf.Max(1f, dureeTour) * Time.deltaTime * niveau, 0f, Space.Self);

        if (sourceBourdon != null)
        {
            sourceBourdon.volume = volumeBourdon * niveau * Attenuation;
            if (niveau <= 0f && cible <= 0f && sourceBourdon.isPlaying) sourceBourdon.Stop();
        }
        if (sourceCarillon != null && sourceCarillon.isPlaying)
            sourceCarillon.volume = volumeCarillon * Attenuation * (cible <= 0f ? niveau : 1f);  // le carillon s'efface aussi si on retire la boule
    }

    void Appliquer(float k)
    {
        float lisse = k * k * (3f - 2f * k);
        if (boule != null)
        {
            boule.GetPropertyBlock(blocBoule);
            blocBoule.SetColor(EmissionId, couleurBoule * Mathf.Lerp(brillanceRepos, brillanceAllume, lisse));
            boule.SetPropertyBlock(blocBoule);
        }
        if (lumiere != null)
        {
            lumiere.intensity = intensiteLumiere * lisse;
            lumiere.enabled = lisse > 0.001f;
        }
        if (faisceaux != null)
            foreach (var f in faisceaux)
            {
                if (f == null) continue;
                f.GetPropertyBlock(blocFaisceau);
                blocFaisceau.SetFloat(IntensiteId, intensiteFaisceaux * lisse);
                f.SetPropertyBlock(blocFaisceau);
                f.enabled = lisse > 0.001f;
            }
    }
}
