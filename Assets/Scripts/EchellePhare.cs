using UnityEngine;

/// <summary>
/// Echelle du phare : donne à NageurLocomotion le chemin à suivre (pied, montée verticale, puis entrée sur
/// la plateforme du balcon) et la zone où l'on peut marcher en haut. Toutes les mesures sont dans le repère
/// du phare (1 unité = 1 m ressenti par le joueur agrandi). A placer sur l'objet « Échelle du phare », enfant du phare.
/// </summary>
public class EchellePhare : MonoBehaviour
{
    [Header("Géométrie (repère du phare)")]
    [Tooltip("Direction de l'échelle autour de la tour (degrés).")]
    public float angle = 22.5f;
    [Tooltip("Distance à l'axe du phare du joueur pendant la montée.")]
    public float rayonMontee = 3.55f;
    [Tooltip("Distance à l'axe du phare du joueur arrivé sur la plateforme.")]
    public float rayonArrivee = 2.8f;
    public float hauteurPied = 0.3f;
    public float hauteurBalcon = 11.2f;

    [Header("Utilisation")]
    [Tooltip("Durée (s) de la montée complète.")]
    public float dureeMontee = 9f;
    [Tooltip("Distance (m) à laquelle on peut prendre l'échelle.")]
    public float porteePrise = 0.75f;
    [Tooltip("S'écarter de plus de cette distance (m) fait quitter l'échelle.")]
    public float ecartMax = 0.85f;

    [Header("Zone de marche du balcon (repère du phare)")]
    public float rayonMin = 2.25f;
    public float rayonMax = 2.4f;
    public float demiLargeurPlateforme = 0.38f;
    public float boutPlateforme = 3f;

    [Header("Guide")]
    [Tooltip("Repère éclairé par la balise, au bas de l'échelle.")]
    public Transform pied;

    /// <summary>Mètres monde pour un mètre ressenti.</summary>
    public float Unite => transform.lossyScale.y;
    public float Montee => hauteurBalcon - hauteurPied;
    public float Longueur => Montee + rayonMontee - rayonArrivee;
    public float Vitesse => Longueur / Mathf.Max(1f, dureeMontee);

    Vector3 DirLocale => Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
    /// <summary>Direction horizontale (monde) de la tour vers l'extérieur.</summary>
    public Vector3 Dehors => transform.TransformDirection(DirLocale).normalized;

    /// <summary>Position horizontale du joueur après s mètres de chemin (la hauteur du résultat est celle du pied).</summary>
    public Vector3 Point(float s) =>
        transform.TransformPoint(DirLocale * (rayonMontee - Mathf.Max(0f, s - Montee)) + Vector3.up * hauteurPied);

    public static float EcartHorizontal(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    /// <summary>Vrai si la tête est assez près de la ligne de montée.</summary>
    public bool APortee(Vector3 tete) => EcartHorizontal(tete, Point(0f)) < porteePrise * Unite;

    /// <summary>Coordonnées dans la plateforme : x = côté, y = distance à l'axe du phare dans la direction de l'échelle (m).</summary>
    Vector2 Plateforme(Vector3 monde)
    {
        Vector3 l = Quaternion.Euler(0f, -angle, 0f) * transform.InverseTransformPoint(monde);
        return new Vector2(l.x, l.z);
    }

    /// <summary>Vrai si l'on est sur la plateforme, d'où l'on peut redescendre ; s = place correspondante sur le chemin.</summary>
    public bool EnHaut(Vector3 tete, out float s)
    {
        Vector2 p = Plateforme(tete);
        s = Mathf.Clamp(Montee + rayonMontee - p.y, Montee, Longueur);
        return Mathf.Abs(p.x) < demiLargeurPlateforme + 0.15f && p.y > rayonMin - 0.05f;
    }

    /// <summary>Ramène une position sur le balcon (couronne autour de la lanterne + plateforme de l'échelle).</summary>
    public Vector3 LimiterBalcon(Vector3 monde)
    {
        Vector2 p = Plateforme(monde);
        float r = p.magnitude;
        if (r >= rayonMin && r <= rayonMax) return monde;
        Vector2 couronne = r < 1e-3f ? new Vector2(0f, rayonMin) : p / r * Mathf.Clamp(r, rayonMin, rayonMax);
        Vector2 plateforme = new Vector2(Mathf.Clamp(p.x, -demiLargeurPlateforme, demiLargeurPlateforme), Mathf.Clamp(p.y, rayonMin, boutPlateforme));
        Vector2 q = (plateforme - p).sqrMagnitude < (couronne - p).sqrMagnitude ? plateforme : couronne;
        Vector3 w = transform.TransformPoint(Quaternion.Euler(0f, angle, 0f) * new Vector3(q.x, 0f, q.y));
        w.y = monde.y;
        return w;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Vector3 bas = Point(0f), haut = bas + Vector3.up * Montee * Unite;
        Gizmos.DrawLine(bas, haut);
        Gizmos.DrawLine(haut, Point(Longueur) + Vector3.up * Montee * Unite);
    }
}
