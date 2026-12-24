using UnityEngine;

/// <summary>
/// Repère lumineux vers la prochaine étape : un halo qui pulse autour de la cible et une colonne
/// de lumière au-dessus, visible de loin. La taille suit la cible (et donc l'échelle du joueur).
/// Le GuideParcours l'appelle avec Suivre(cible) ou Cacher().
/// </summary>
public class BaliseGuide : MonoBehaviour
{
    public Transform halo;
    public Transform colonne;
    public Renderer[] rendus;
    [Tooltip("Taille minimale du halo, en mètres à l'échelle du joueur.")]
    public float tailleMin = 0.6f;
    [Tooltip("Hauteur de la colonne, en mètres à l'échelle du joueur.")]
    public float hauteurColonne = 6f;
    public float vitessePulse = 2.2f;

    Transform cible;
    Renderer rendusCible;
    float echelle = 1f;
    static readonly int IntensiteId = Shader.PropertyToID("_Intensite");
    MaterialPropertyBlock bloc;

    public Transform Cible => cible;

    public void Suivre(Transform t, float echelleJoueur)
    {
        cible = t;
        echelle = Mathf.Max(0.01f, echelleJoueur);
        rendusCible = t ? t.GetComponentInChildren<Renderer>() : null;
        gameObject.SetActive(t != null);
    }

    public void Cacher() { cible = null; gameObject.SetActive(false); }

    void LateUpdate()
    {
        if (cible == null) { gameObject.SetActive(false); return; }
        Vector3 centre = cible.position; float taille = tailleMin * echelle;
        if (rendusCible != null && rendusCible.enabled)
        {
            var b = rendusCible.bounds;
            centre = b.center;
            taille = Mathf.Max(taille, b.extents.magnitude * 1.5f);
        }
        transform.position = centre;
        float p = 1f + 0.12f * Mathf.Sin(Time.time * vitessePulse);
        if (halo) halo.localScale = Vector3.one * taille * p;
        if (colonne)
        {
            float h = hauteurColonne * echelle;
            colonne.localPosition = Vector3.up * (taille * 0.5f + h * 0.5f);
            colonne.localScale = new Vector3(taille * 0.12f, h * 0.5f, taille * 0.12f);   // cylindre : hauteur 2 unités
        }
        if (bloc == null) bloc = new MaterialPropertyBlock();
        float intensite = 0.45f + 0.2f * Mathf.Sin(Time.time * vitessePulse);
        foreach (var r in rendus)
        {
            if (!r) continue;
            r.GetPropertyBlock(bloc); bloc.SetFloat(IntensiteId, intensite); r.SetPropertyBlock(bloc);
        }
    }
}
