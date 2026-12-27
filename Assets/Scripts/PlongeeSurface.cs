using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Passage surface / fond, toujours avec un court fondu au noir :
/// - Plonger : la boule est lâchée si on la tient (elle revient flotter), le joueur passe à l'échelle 1
///   et arrive à l'ancien départ sous-marin ;
/// - Remonter : échelle 160, retour sur le ponton.
/// L'échelle ne change que pendant l'écran noir. Déclenché par les bouées (BoueeTransition), ou
/// automatiquement en descendant sous la surface / en remontant à la nage, avec un délai anti-répétition.
/// A placer sur le XR Origin, avec EchelleJoueur.
/// </summary>
public class PlongeeSurface : MonoBehaviour
{
    [Header("Références")]
    public EchelleJoueur echelle;
    public Renderer fondu;                 // sphère noire autour de la caméra
    public XRGrabInteractable boule;

    [Header("Destinations")]
    public float echelleSurface = 160f;
    public float echelleFond = 1f;
    public Vector3 positionFond = new Vector3(0f, 1279f, -131f);
    public float yawFond = 0f;
    [Tooltip("Départ sur le ponton (rempli au lancement depuis la position du joueur si laissé à zéro).")]
    public Vector3 positionSurface;
    public float yawSurface;

    [Header("Déclenchement à la nage")]
    [Tooltip("En surface : plonger quand la caméra passe sous cette hauteur.")]
    public float hauteurPlongee = 6150f;
    [Tooltip("Au fond : remonter quand la caméra dépasse cette hauteur.")]
    public float hauteurRemontee = 6150f;
    [Tooltip("Délai minimal (s) entre deux transitions.")]
    public float delai = 3f;

    [Header("Fondu")]
    public float dureeFondu = 0.5f;
    public float dureeNoir = 0.4f;

    static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    MaterialPropertyBlock bloc;
    bool enSurface = true, enCours;
    float prochain;

    public bool EnSurface => enSurface;
    public bool EnTransition => enCours;

    /// <summary>Exécute une action derrière un fondu au noir. Faux si un fondu est déjà en cours.</summary>
    public bool FaireEnFondu(System.Action action)
    {
        if (enCours) return false;
        StartCoroutine(ActionEnFondu(action));
        return true;
    }

    IEnumerator ActionEnFondu(System.Action action)
    {
        enCours = true;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / dureeFondu) { Fondu(t); yield return null; }
        Fondu(1f);
        action();
        yield return new WaitForSecondsRealtime(dureeNoir);
        for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / dureeFondu) { Fondu(t); yield return null; }
        Fondu(0f);
        prochain = Time.time + delai;
        enCours = false;
    }

    void Start()
    {
        if (echelle == null) echelle = GetComponent<EchelleJoueur>();
        if (positionSurface == Vector3.zero) { positionSurface = transform.position; yawSurface = transform.eulerAngles.y; }
        bloc = new MaterialPropertyBlock();
        Fondu(0f);
    }

    public void Plonger() { if (enSurface) Lancer(false); }
    public void Remonter() { if (!enSurface) Lancer(true); }

    void Update()
    {
        if (enCours || Time.time < prochain) return;
        var cam = Camera.main;
        if (cam == null) return;
        float y = cam.transform.position.y;
        if (enSurface && y < hauteurPlongee) Lancer(false);
        else if (!enSurface && y > hauteurRemontee) Lancer(true);
    }

    void Lancer(bool versSurface)
    {
        if (enCours) return;
        StartCoroutine(Transition(versSurface));
    }

    IEnumerator Transition(bool versSurface)
    {
        enCours = true;
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / dureeFondu) { Fondu(t); yield return null; }
        Fondu(1f);

        // Ecran noir : on lâche la boule, on change d'échelle et de place
        if (boule != null && boule.isSelected && boule.firstInteractorSelecting is UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor sel
            && !(sel is UnityEngine.XR.Interaction.Toolkit.Interactors.XRSocketInteractor))
            boule.interactionManager.SelectExit(sel, boule);
        if (echelle != null) echelle.Appliquer(versSurface ? echelleSurface : echelleFond);
        transform.SetPositionAndRotation(versSurface ? positionSurface : positionFond,
            Quaternion.Euler(0f, versSurface ? yawSurface : yawFond, 0f));
        Physics.SyncTransforms();
        enSurface = versSurface;
        yield return new WaitForSecondsRealtime(dureeNoir);

        for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / dureeFondu) { Fondu(t); yield return null; }
        Fondu(0f);
        prochain = Time.time + delai;
        enCours = false;
    }

    void Fondu(float a)
    {
        if (fondu == null) return;
        fondu.enabled = a > 0.001f;
        fondu.GetPropertyBlock(bloc);
        bloc.SetFloat(AlphaId, Mathf.Clamp01(a));
        fondu.SetPropertyBlock(bloc);
    }
}
