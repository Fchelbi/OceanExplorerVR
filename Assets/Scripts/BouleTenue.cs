using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

/// <summary>
/// Place de la boule (3 m de diamètre ressentis) quand une main la tient :
/// - ailleurs que sur l'échelle : tenue normale de XRI, inchangée ;
/// - pendant la montée : elle suit derrière et sous le joueur, du côté opposé à la tour (vue dégagée) ;
/// - sur le balcon : portée devant la main, à hauteur de la lanterne.
/// D'une place à l'autre, elle contourne le joueur sans jamais passer sur sa tête.
/// Remplace le XRGeneralGrabTransformer que XRI ajoute d'habitude tout seul. A placer sur la boule.
/// </summary>
public class BouleTenue : XRGeneralGrabTransformer
{
    public NageurLocomotion nageur;
    [Tooltip("Montée : distance derrière le joueur (m). La boule a un rayon de 1,56 m.")]
    public float distanceDerriere = 2.1f;
    [Tooltip("Montée : hauteur du centre de la boule sous les yeux (m).")]
    public float sousLesYeux = 2.7f;
    [Tooltip("Montée : hauteur minimale du centre au-dessus du ponton (m), pour ne pas entrer dans la passerelle.")]
    public float hauteurMinSol = 1.7f;
    [Tooltip("Balcon : distance devant la main et hauteur au-dessus d'elle (m).")]
    public float devantMain = 2.2f;
    public float auDessusMain = 0.9f;
    public float dureePassage = 0.8f;

    // place de la boule autour des yeux : x = angle (degrés), y = distance horizontale (m), z = hauteur (m)
    Vector3 actuelle, depart;
    float passage = 1f;
    NageurLocomotion.Etat etat = NageurLocomotion.Etat.Libre;

    public override void OnGrab(XRGrabInteractable grab)
    {
        base.OnGrab(grab);
        passage = 1f;
        etat = NageurLocomotion.Etat.Libre;
    }

    public override void Process(XRGrabInteractable grab, XRInteractionUpdateOrder.UpdatePhase phase, ref Pose pose, ref Vector3 taille)
    {
        base.Process(grab, phase, ref pose, ref taille);
        if (nageur == null || nageur.echellePhare == null || !grab.isSelected || grab.firstInteractorSelecting is XRSocketInteractor) return;
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 yeux = cam.transform.position;
        float u = nageur.echellePhare.Unite;

        if (nageur.EtatActuel != etat)
        {
            if (etat == NageurLocomotion.Etat.Libre && passage >= 1f) actuelle = VersPlace(pose.position, yeux, u);
            depart = actuelle; passage = 0f; etat = nageur.EtatActuel;
        }
        if (!nageur.EnSurface) { passage = 1f; return; }
        if (phase == XRInteractionUpdateOrder.UpdatePhase.Dynamic) passage = Mathf.MoveTowards(passage, 1f, Time.deltaTime / Mathf.Max(0.05f, dureePassage));
        if (etat == NageurLocomotion.Etat.Libre && passage >= 1f) return;   // tenue normale

        Vector3 but;
        switch (etat)
        {
            case NageurLocomotion.Etat.Echelle:
                Vector3 d = nageur.echellePhare.Dehors;
                but = new Vector3(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, distanceDerriere,
                    Mathf.Max(-sousLesYeux, (nageur.HauteurSol - yeux.y) / u + hauteurMinSol));
                break;
            case NageurLocomotion.Etat.Balcon:
                var main = grab.firstInteractorSelecting.transform;
                but = VersPlace(main.position + (main.forward * devantMain + Vector3.up * auDessusMain) * u, yeux, u);
                break;
            default:
                but = VersPlace(pose.position, yeux, u);
                break;
        }
        float k = Mathf.SmoothStep(0f, 1f, passage);
        actuelle = new Vector3(Mathf.LerpAngle(depart.x, but.x, k), Mathf.Max(distanceDerriere, Mathf.Lerp(depart.y, but.y, k)), Mathf.Lerp(depart.z, but.z, k));
        pose.position = yeux + (Quaternion.Euler(0f, actuelle.x, 0f) * Vector3.forward * actuelle.y + Vector3.up * actuelle.z) * u;
    }

    static Vector3 VersPlace(Vector3 p, Vector3 yeux, float u)
    {
        Vector3 o = (p - yeux) / u;
        return new Vector3(Mathf.Atan2(o.x, o.z) * Mathf.Rad2Deg, new Vector2(o.x, o.z).magnitude, o.y);
    }
}
