using UnityEngine;

/// <summary>
/// Un animal à découvrir pendant le parcours : il est découvert quand le joueur le vise avec le rayon
/// de sa manette pendant un court instant (voir GuideParcours). Porte son nom et son information.
/// </summary>
public class AnimalDecouverte : MonoBehaviour
{
    public string identifiant = "requin";
    public string nom = "Requin";
    [TextArea(2, 4)] public string information = "Les requins aident à équilibrer la chaîne alimentaire.";
    [Tooltip("Voix facultative lue à la découverte (vide = pas de voix).")]
    public AudioClip voix;
    [Tooltip("Sous-titre affiché pendant la voix (identique à ce qui est dit).")]
    [TextArea(2, 4)] public string sousTitre = "";
    [Tooltip("Rendus utilisés pour savoir où est l'animal et s'il est visé (vide = tous les enfants).")]
    public Renderer[] rendus;

    public bool Decouvert { get; set; }

    void Awake()
    {
        if (rendus == null || rendus.Length == 0) rendus = GetComponentsInChildren<Renderer>();
    }

    /// <summary>Boîte englobante de l'animal (rendus affichés seulement).</summary>
    public bool Bornes(out Bounds b)
    {
        b = new Bounds(); bool ok = false;
        foreach (var r in rendus)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!ok) { b = r.bounds; ok = true; } else b.Encapsulate(r.bounds);
        }
        if (!ok) b = new Bounds(transform.position, Vector3.one);
        return ok;
    }
}
