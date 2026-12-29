using UnityEngine;

/// <summary>
/// Ambiances sonores en boucle, avec un fondu entre la surface et le fond :
/// - surface : vagues et vent ; fond : sons sourds et bulles (deux sources 2D, volume modéré) ;
/// - les sons spatialisés de chaque zone (phare, bouée Plonger / bouée Remonter) sont coupés en fondu
///   quand le joueur n'est pas dans leur zone (sinon le phare s'entendrait au fond de l'océan) ;
/// - pendant qu'une voix du guide parle, les ambiances baissent (ducking) pour rester compréhensibles.
/// A placer sur un objet de la scène.
/// </summary>
public class AmbianceSonore : MonoBehaviour
{
    public PlongeeSurface plongee;
    public GuideParcours guide;
    public AudioSource ambianceSurface;
    public AudioSource ambianceFond;
    [Tooltip("Sons spatialisés entendus seulement en surface (phare, bouée Plonger).")]
    public AudioSource[] sonsSurface;
    [Tooltip("Sons spatialisés entendus seulement sous l'eau (bouée Remonter).")]
    public AudioSource[] sonsFond;

    [Range(0f, 1f)] public float volumeSurface = 0.3f;
    [Range(0f, 1f)] public float volumeFond = 0.35f;
    [Tooltip("Durée du fondu entre les deux ambiances (s).")]
    public float dureeFondu = 2f;
    [Tooltip("Volume des ambiances pendant une voix (multiplicateur).")]
    [Range(0f, 1f)] public float ducking = 0.4f;

    float melange;   // 1 = surface, 0 = fond
    float duck = 1f;
    float[] volSurface, volFond;

    void Start()
    {
        if (plongee == null) plongee = FindAnyObjectByType<PlongeeSurface>();
        if (guide == null) guide = FindAnyObjectByType<GuideParcours>();
        melange = plongee == null || plongee.EnSurface ? 1f : 0f;
        volSurface = Volumes(sonsSurface);
        volFond = Volumes(sonsFond);
        foreach (var s in new[] { ambianceSurface, ambianceFond })
            if (s) { s.loop = true; s.spatialBlend = 0f; s.dopplerLevel = 0f; if (!s.isPlaying) s.Play(); }
        Appliquer();
    }

    static float[] Volumes(AudioSource[] a)
    {
        var v = new float[a != null ? a.Length : 0];
        for (int i = 0; i < v.Length; i++) v[i] = a[i] ? a[i].volume : 0f;
        return v;
    }

    void Update()
    {
        float cible = plongee == null || plongee.EnSurface ? 1f : 0f;
        melange = Mathf.MoveTowards(melange, cible, Time.unscaledDeltaTime / Mathf.Max(0.01f, dureeFondu));
        float duckCible = guide != null && guide.VoixActive ? ducking : 1f;
        duck = Mathf.MoveTowards(duck, duckCible, Time.unscaledDeltaTime * 2f);
        Appliquer();
    }

    void Appliquer()
    {
        // fondu à puissance constante (pas de creux de volume au milieu)
        float gS = Mathf.Sin(melange * Mathf.PI * 0.5f), gF = Mathf.Cos(melange * Mathf.PI * 0.5f);
        if (ambianceSurface) ambianceSurface.volume = volumeSurface * gS * duck;
        if (ambianceFond) ambianceFond.volume = volumeFond * gF * duck;
        Zone(sonsSurface, volSurface, gS);
        Zone(sonsFond, volFond, gF);
    }

    void Zone(AudioSource[] a, float[] v, float g)
    {
        if (a == null || v == null) return;
        for (int i = 0; i < a.Length && i < v.Length; i++)
        {
            var s = a[i]; if (!s) continue;
            // le phare règle lui-même le volume de ses sons : on agit sur "mute" et sur son atténuation
            var phare = s.GetComponentInParent<PhareActivation>();
            if (phare) { s.mute = g < 0.05f; phare.Attenuation = duck; continue; }
            s.volume = v[i] * g * duck;
            if (s.loop && !s.isPlaying && g > 0.01f && s.clip) s.Play();
        }
    }
}
