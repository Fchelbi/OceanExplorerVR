using UnityEngine;

/// <summary>
/// Panneau qui suit doucement le regard (confortable en VR) : il reste devant le joueur, un peu plus bas
/// que les yeux, et ne se recale que si le joueur tourne la tête au-delà d'un angle. A placer sur un
/// panneau enfant du XR Origin : les distances sont en mètres du joueur, quelle que soit son échelle.
/// </summary>
public class PanneauSuivi : MonoBehaviour
{
    public Transform tete;
    [Tooltip("Distance devant les yeux (m).")]
    public float distance = 1.3f;
    [Tooltip("Hauteur sous les yeux (m).")]
    public float sousLesYeux = 0.5f;
    [Tooltip("Le panneau se recale quand la tête tourne de plus de cet angle (degrés).")]
    public float angleRecalage = 25f;
    public float douceur = 4f;
    [Tooltip("Sur l'échelle et le balcon du phare, le panneau est rapproché (même taille apparente) pour ne pas finir dans le mur.")]
    [Range(0.2f, 1f)] public float facteurEchelle = 0.5f;
    [Tooltip("Se rapproche (même taille apparente) si un mur, le phare, le ponton ou la boule se trouve entre les yeux et le panneau.")]
    public bool eviterDecor;

    static readonly RaycastHit[] touches = new RaycastHit[16];
    NageurLocomotion nageur;
    Vector3 tailleOrigine;
    float facteur = 1f;
    bool rapprocheAvant;

    Vector3 directionCible;   // direction horizontale, dans le repère du XR Origin
    bool pret;

    void Awake() { tailleOrigine = transform.localScale; nageur = GetComponentInParent<NageurLocomotion>(true); }
    void OnEnable() { pret = false; }

    void LateUpdate()
    {
        if (tete == null) { var c = Camera.main; if (c) tete = c.transform; else return; }
        var rig = transform.parent;
        if (rig == null) return;
        Vector3 yeux = rig.InverseTransformPoint(tete.position);
        Vector3 regard = rig.InverseTransformDirection(tete.forward); regard.y = 0f;
        if (regard.sqrMagnitude < 1e-4f) regard = Vector3.forward;
        regard.Normalize();
        if (!pret || Vector3.Angle(directionCible, regard) > angleRecalage) directionCible = regard;
        float k = pret ? 1f - Mathf.Exp(-douceur * Time.unscaledDeltaTime) : 1f;
        bool rapproche = nageur != null && nageur.EnSurface && nageur.EtatActuel != NageurLocomotion.Etat.Libre;
        if (rapproche != rapprocheAvant) { rapprocheAvant = rapproche; directionCible = regard; }   // se remet en face
        facteur = Mathf.Lerp(facteur, Mathf.Min(rapproche ? facteurEchelle : 1f, eviterDecor ? PlaceLibre(rig, yeux) : 1f), k);
        transform.localScale = tailleOrigine * facteur;
        Vector3 cible = yeux + (directionCible * distance + Vector3.down * sousLesYeux) * facteur;
        transform.localPosition = Vector3.Lerp(transform.localPosition, cible, k);
        Vector3 versPanneau = transform.localPosition - yeux;
        if (versPanneau.sqrMagnitude > 1e-4f)
            transform.localRotation = Quaternion.LookRotation(versPanneau, Vector3.up);
        pret = true;
    }

    // Part de la distance normale libre entre les yeux et le panneau (centre, coins, milieux des bords).
    float PlaceLibre(Transform rig, Vector3 yeux)
    {
        var demi = Vector2.Scale(((RectTransform)transform).rect.size * 0.5f, tailleOrigine);
        Vector3 centre = directionCible * distance + Vector3.down * sousLesYeux;
        Quaternion face = Quaternion.LookRotation(centre, Vector3.up);
        Vector3 depart = rig.TransformPoint(yeux);
        float libre = 1f;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        {
            Vector3 rayon = rig.TransformVector(centre + face * new Vector3(x * demi.x, y * demi.y, 0f));
            float longueur = rayon.magnitude * 1.08f;
            int n = Physics.RaycastNonAlloc(depart, rayon, touches, longueur, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = touches[i].collider;
                if (c.transform.IsChildOf(rig)) continue;   // le joueur lui-même
                libre = Mathf.Min(libre, touches[i].distance / longueur);
            }
        }
        return Mathf.Max(0.3f, libre);
    }
}
