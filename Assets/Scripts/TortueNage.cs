using UnityEngine;

/// <summary>
/// Nage lente et légère d'une tortue : boucle autour de son point de départ, légère ondulation
/// verticale, roulis doux dans les virages et petit balancement des nageoires (roulis).
/// Ne coûte presque rien : un seul calcul de position par image, aucun maillage déformé.
/// Le chemin reste dans un cercle de rayon "rayon" autour du point de départ.
/// </summary>
public class TortueNage : MonoBehaviour
{
    [Tooltip("Rayon (m) de la boucle de nage autour du point de départ.")]
    public float rayon = 180f;
    [Tooltip("Vitesse de nage (m/s).")]
    public float vitesse = 22f;
    [Tooltip("Amplitude (m) de la montée et descente lente.")]
    public float ondulation = 18f;
    [Tooltip("Sens de la boucle (1 ou -1).")]
    public float sens = 1f;
    [Tooltip("Décalage de départ sur la boucle (0 à 1).")]
    [Range(0f, 1f)] public float phase;
    [Tooltip("Direction de la tête dans le repère local du modèle.")]
    public Vector3 teteLocale = Vector3.left;
    [Tooltip("Décoché : l'animal garde son orientation (méduse, poulpe) et tourne seulement sur lui-même.")]
    public bool orienter = true;
    [Tooltip("Rotation lente sur lui-même (degrés/s), quand Orienter est décoché.")]
    public float rotationLente = 6f;

    Vector3 centre;
    Quaternion correction;      // ramène le modèle "tête vers l'avant"
    float angle;
    bool pret;

    void Start()
    {
        if (pret) return;
        pret = true;
        // Le point de départ est sur la boucle : le centre est décalé de "rayon" sur le côté.
        angle = phase * Mathf.PI * 2f;
        Vector3 tete = transform.rotation * teteLocale; tete.y = 0f;
        if (tete.sqrMagnitude < 1e-4f) tete = Vector3.forward;
        correction = Quaternion.Inverse(Quaternion.LookRotation(tete.normalized, Vector3.up)) * transform.rotation;
        centre = transform.position - new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * rayon;
    }

    void Update()
    {
        float w = vitesse / Mathf.Max(rayon, 1f) * sens;
        angle += w * Time.deltaTime;
        float t = Time.time;
        Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        Vector3 tangente = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * sens;
        float h = Mathf.Sin(t * 0.25f + phase * 6.28f) * ondulation;
        float vy = Mathf.Cos(t * 0.25f + phase * 6.28f) * ondulation * 0.25f;   // dérivée de h
        transform.position = centre + radial * rayon + Vector3.up * h;
        if (!orienter) { transform.Rotate(Vector3.up, rotationLente * Time.deltaTime, Space.World); return; }

        Vector3 avance = (tangente * vitesse + Vector3.up * vy).normalized;
        float roulis = -sens * 6f + Mathf.Sin(t * 1.6f + phase * 10f) * 3f;   // penche dans le virage + balancement
        transform.rotation = Quaternion.LookRotation(avance, Vector3.up) * Quaternion.Euler(0f, 0f, roulis) * correction;
    }

    /// <summary>Points de la boucle (pour vérifier qu'elle ne traverse rien).</summary>
    public static Vector3 PointBoucle(Vector3 depart, float rayon, float phase, float a)
    {
        float a0 = phase * Mathf.PI * 2f;
        Vector3 c = depart - new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * rayon;
        return c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rayon;
    }
}
