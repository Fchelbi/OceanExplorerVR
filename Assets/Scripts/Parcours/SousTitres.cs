using TMPro;
using UnityEngine;

/// <summary>
/// Sous-titres des voix du guide : un bandeau qui suit doucement le regard (voir PanneauSuivi), affiché
/// seulement pendant qu'une voix parle. Appelé par GuideParcours. A placer sur le canvas des sous-titres.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class SousTitres : MonoBehaviour
{
    public TMP_Text texte;
    [Tooltip("Durée du fondu (s).")]
    public float dureeFondu = 0.2f;

    CanvasGroup groupe;
    float cible;

    public bool Visible => cible > 0.5f;
    /// <summary>Vrai pendant la pause : caché, le texte en cours revient à la reprise.</summary>
    public bool Suspendu { get; set; }

    void Awake()
    {
        groupe = GetComponent<CanvasGroup>();
        groupe.alpha = 0f; groupe.interactable = false; groupe.blocksRaycasts = false;
    }

    public void Montrer(string t)
    {
        if (string.IsNullOrEmpty(t)) { Cacher(); return; }
        if (texte) texte.text = t;
        cible = 1f;
    }

    public void Cacher() { cible = 0f; }

    void Update()
    {
        if (Suspendu) { groupe.alpha = 0f; return; }   // menu ouvert : rien derrière les pages
        float voulu = !ReglagesJeu.SousTitres ? 0f : cible;
        groupe.alpha = Mathf.MoveTowards(groupe.alpha, voulu, Time.unscaledDeltaTime / Mathf.Max(0.01f, dureeFondu));
    }
}
