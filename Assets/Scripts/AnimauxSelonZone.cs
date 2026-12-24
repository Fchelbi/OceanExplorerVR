using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Fluidité : met en pause les animaux que le joueur ne peut pas voir, sans rien supprimer.
/// - Au-dessus de l'eau : animaux sous-marins en pause (scripts, Animator, rendu).
/// - Sous l'eau : animaux de surface en pause ; animaux sous-marins lointains figés (scripts et Animator coupés),
///   seuls ceux proches du joueur bougent.
/// - Ombres des animaux coupées pendant le jeu.
/// Tout ce qui a été coupé par ce script est remis en état quand il est désactivé.
/// PlongeeSurface peut forcer la zone pendant le fondu au noir (ForcerZone).
/// </summary>
public class AnimauxSelonZone : MonoBehaviour
{
    [Tooltip("Scripts des animaux sous-marins (nom de la classe). Les dauphins n'y sont pas : on les voit sauter depuis le phare.")]
    public string[] scriptsSousMarins = { "SharkWander", "BodyUndulation", "BakedUndulation", "SeaTurtleSwim", "OctopusSwim",
        "LeviathanSwim", "JellyfishWander", "SeahorseSwim" };
    [Tooltip("Scripts des animaux de surface (nom de la classe).")]
    public string[] scriptsSurface = { "FlamingoFlock" };

    [Tooltip("Au-dessus de cette hauteur de caméra, le joueur est en surface.")]
    public float hauteurSurface = 6200f;
    [Tooltip("En dessous de cette hauteur de caméra, le joueur est sous l'eau (écart = pas de bascule répétée).")]
    public float hauteurSousEau = 6000f;
    [Tooltip("Sous l'eau : distance (m) au-delà de laquelle un animal est figé.")]
    public float distanceAnimee = 1500f;
    [Tooltip("Intervalle (s) entre deux mises à jour des distances.")]
    public float intervalle = 0.5f;
    public bool couperOmbres = true;

    class Animal
    {
        public Transform t;
        public bool sousMarin;
        public List<Behaviour> comps = new List<Behaviour>();   // scripts + Animator
        public List<Renderer> rends = new List<Renderer>();
        public bool anime = true, visible = true;
    }

    readonly List<Animal> animaux = new List<Animal>();
    readonly HashSet<Object> connus = new HashSet<Object>();
    readonly Dictionary<Renderer, ShadowCastingMode> ombres = new Dictionary<Renderer, ShadowCastingMode>();
    int zone = -1;          // 1 = surface, 0 = sous l'eau
    int zoneForcee = -1;
    float prochain, prochainScan;

    public bool EnSurface => zone == 1;

    /// <summary>Force la zone (true = surface) ; -1 pour revenir au calcul par la hauteur.</summary>
    public void ForcerZone(bool surface) { zoneForcee = surface ? 1 : 0; Appliquer(true); }
    public void LibererZone() { zoneForcee = -1; }

    void OnEnable() { prochain = prochainScan = 0f; }

    void OnDisable()
    {
        foreach (var a in animaux) Regler(a, true, true);
        foreach (var kv in ombres) if (kv.Key) kv.Key.shadowCastingMode = kv.Value;
        ombres.Clear(); animaux.Clear(); connus.Clear(); zone = -1;
    }

    void Update()
    {
        if (Time.time >= prochainScan) { prochainScan = Time.time + 2f; Scanner(); }
        if (Time.time >= prochain) { prochain = Time.time + intervalle; Appliquer(false); }
    }

    void Scanner()
    {
        foreach (var mb in FindObjectsByType<MonoBehaviour>())
        {
            if (mb == null || !mb.enabled || connus.Contains(mb)) continue; // déjà coupé par quelqu'un d'autre : on n'y touche pas
            string n = mb.GetType().Name;
            bool sm = System.Array.IndexOf(scriptsSousMarins, n) >= 0, sf = System.Array.IndexOf(scriptsSurface, n) >= 0;
            if (!sm && !sf) continue;
            connus.Add(mb);
            // Un animal = l'objet qui porte le script ; ses Animator et renderers enfants vont avec.
            var a = animaux.Find(x => x.t == mb.transform);
            if (a == null)
            {
                a = new Animal { t = mb.transform, sousMarin = sm };
                foreach (var an in mb.GetComponentsInChildren<Animator>(true)) if (an.enabled) a.comps.Add(an);
                foreach (var r in mb.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled) continue;
                    a.rends.Add(r);
                    if (couperOmbres && !ombres.ContainsKey(r)) { ombres[r] = r.shadowCastingMode; r.shadowCastingMode = ShadowCastingMode.Off; }
                }
                animaux.Add(a);
            }
            a.comps.Add(mb);
        }
        zone = -1; // réappliquer avec les nouveaux animaux
    }

    void Appliquer(bool force)
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position;
        int z = zoneForcee >= 0 ? zoneForcee : (c.y > hauteurSurface ? 1 : c.y < hauteurSousEau ? 0 : (zone < 0 ? 1 : zone));
        bool changement = z != zone || force;
        zone = z;
        float d2 = distanceAnimee * distanceAnimee;
        foreach (var a in animaux)
        {
            if (a.t == null) continue;
            bool actifZone = a.sousMarin ? zone == 0 : zone == 1;
            bool anime = actifZone && (!a.sousMarin || (a.t.position - c).sqrMagnitude < d2);
            if (changement || anime != a.anime) Regler(a, anime, actifZone);
        }
    }

    static void Regler(Animal a, bool anime, bool visible)
    {
        if (anime != a.anime)
        {
            foreach (var b in a.comps) if (b) b.enabled = anime;
            a.anime = anime;
        }
        if (visible != a.visible)
        {
            foreach (var r in a.rends) if (r) r.enabled = visible;
            a.visible = visible;
        }
    }
}
