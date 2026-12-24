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

    Vector3 directionCible;   // direction horizontale, dans le repère du XR Origin
    bool pret;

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
        Vector3 cible = yeux + directionCible * distance + Vector3.down * sousLesYeux;
        float k = pret ? 1f - Mathf.Exp(-douceur * Time.unscaledDeltaTime) : 1f;
        transform.localPosition = Vector3.Lerp(transform.localPosition, cible, k);
        Vector3 versPanneau = transform.localPosition - yeux;
        if (versPanneau.sqrMagnitude > 1e-4f)
            transform.localRotation = Quaternion.LookRotation(versPanneau, Vector3.up);
        pret = true;
    }
}
