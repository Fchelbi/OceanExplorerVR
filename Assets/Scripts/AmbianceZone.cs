using UnityEngine;

/// <summary>
/// Ambiance selon la zone du joueur, avec transition progressive :
/// - au-dessus de l'eau : soleil de fin de journée (orangé, bas sur l'horizon), lumière ambiante chaude ;
/// - sous l'eau : l'ambiance bleue d'origine (lumière bleue douce et lumière ambiante bleutée).
/// La zone vient de la hauteur de la caméra (avec un écart pour éviter les bascules répétées).
/// </summary>
public class AmbianceZone : MonoBehaviour
{
    [Header("Lumières")]
    public Light soleil;
    public Light lumiereSousMarine;

    [Header("Zone")]
    public float hauteurSurface = 6250f;
    public float hauteurSousEau = 6150f;
    [Tooltip("Durée de la transition (s).")]
    public float duree = 2f;

    [Header("Surface : fin de journée")]
    public Color soleilCouleur = new Color(1f, 0.62f, 0.35f);
    public float soleilIntensite = 1.3f;
    public Color ambianteSurface = new Color(0.62f, 0.5f, 0.45f);

    [Header("Sous l'eau : ambiance d'origine")]
    public float sousMarineIntensite = 0.5f;
    public Color ambianteSousEau = new Color(0.38f, 0.51f, 0.68f);

    float t = -1f;       // 1 = surface, 0 = sous l'eau
    bool surface = true;

    void Update()
    {
        var cam = Camera.main;
        if (cam != null)
        {
            float y = cam.transform.position.y;
            if (surface && y < hauteurSousEau) surface = false;
            else if (!surface && y > hauteurSurface) surface = true;
        }
        float cible = surface ? 1f : 0f;
        if (t < 0f) t = cible; // pas de transition au lancement
        t = Mathf.MoveTowards(t, cible, Time.deltaTime / Mathf.Max(0.05f, duree));
        float k = t * t * (3f - 2f * t);

        if (soleil != null)
        {
            soleil.color = soleilCouleur;
            soleil.intensity = soleilIntensite * k;
            soleil.enabled = k > 0.001f;
        }
        if (lumiereSousMarine != null)
        {
            lumiereSousMarine.intensity = sousMarineIntensite * (1f - k);
            lumiereSousMarine.enabled = k < 0.999f;
        }
        RenderSettings.ambientLight = Color.Lerp(ambianteSousEau, ambianteSurface, k);
        RenderSettings.sun = k >= 0.5f ? soleil : lumiereSousMarine;
    }
}
