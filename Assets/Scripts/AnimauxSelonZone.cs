using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Fluidité : met en pause les animaux que le joueur ne peut pas voir, sans rien supprimer.
/// - Un animal appartient à la surface ou au fond selon sa position (centre de son rendu), pas selon son script.
/// - Animaux de l'autre zone : scripts en pause et rendu caché (on ne les voit pas à travers l'eau).
/// - Animaux de la zone du joueur : ils bougent s'ils sont proches, ou s'ils sont dans le champ de vision
///   (avec une petite marge et un délai, pour qu'ils ne s'arrêtent jamais sous les yeux du joueur).
/// - Seuls les scripts mis en pause par ce composant sont réactivés : un script déjà coupé par un autre
///   (par exemple SharkOrbit, remplacé par SharkWander au lancement) reste coupé.
/// - Les Animator ne sont jamais coupés (ils repartiraient au début) : on les règle pour ne plus calculer
///   les os quand ils sont hors champ (CullUpdateTransforms).
/// - Ombres des animaux coupées pendant le jeu.
/// Tout ce qui a été changé est remis en état quand le composant est désactivé.
/// </summary>
[DefaultExecutionOrder(-50)]
public class AnimauxSelonZone : MonoBehaviour
{
    [Tooltip("Scripts d'animaux (nom de la classe) que l'on peut mettre en pause.")]
    public string[] scriptsAnimaux = { "SharkWander", "SharkOrbit", "BodyUndulation", "BakedUndulation", "JellyfishDrift",
        "JellyfishWander", "SeaTurtleSwim", "OctopusSwim", "LeviathanSwim", "SeahorseSwim", "TortueNage", "DolphinSwim" };
    // Pas dans la liste : AlligatorWalk / AlligatorSwim (reconstruisent tout leur squelette et replacent l'animal à chaque
    // réactivation) et FlamingoFlock (repart de zéro) ; ils sont peu nombreux et peu coûteux.
    [Tooltip("Racines d'animaux sans script de nage (seulement cachés quand le joueur est dans l'autre zone).")]
    public string[] animauxSansScript = { "seaturtle", "alien_in_the_water", "seahorse", "tropical_fish", "futuristic_bioluminescent", "bloop_" };

    [Tooltip("Hauteur de la surface de l'eau (m monde) : au-dessus = animal de surface.")]
    public float niveauEau = 6000f;
    [Tooltip("Hauteur de caméra pour la bascule si PlongeeSurface est absent.")]
    public float hauteurSurface = 6200f, hauteurSousEau = 6000f;
    [Tooltip("En dessous de cette distance (m), un animal de la zone du joueur bouge toujours, même hors champ.")]
    public float distanceProche = 600f;
    [Tooltip("Au-delà de cette distance (m), un animal est en pause même dans le champ (trop loin pour voir qu'il bouge).")]
    public float distanceVue = 9000f;
    [Tooltip("En surface (joueur à l'échelle 160), distances équivalentes : toujours animé en dessous, en pause au-delà.")]
    public float distanceProcheSurface = 4000f, distanceVueSurface = 40000f;
    [Tooltip("Marge (degrés) ajoutée au champ de vision, pour que l'animal bouge déjà quand il entre dans l'image.")]
    public float margeChamp = 25f;
    [Tooltip("Temps (s) pendant lequel un animal continue de bouger après être sorti du champ.")]
    public float delaiSortie = 1.5f;
    [Tooltip("Intervalle (s) entre deux mises à jour.")]
    public float intervalle = 0.2f;
    public bool couperOmbres = true;

    class Comp { public Behaviour b; public bool parMoi; }
    class Animal
    {
        public Transform t;
        public bool sousMarin;
        public readonly List<Comp> comps = new List<Comp>();
        public Renderer[] rends;
        public readonly List<Renderer> cachesParMoi = new List<Renderer>();
        public bool anime = true, cache;
        public float vuJusqua;
    }

    readonly List<Animal> animaux = new List<Animal>();
    readonly Dictionary<Transform, Animal> parTransform = new Dictionary<Transform, Animal>();
    readonly HashSet<Behaviour> connus = new HashSet<Behaviour>();
    readonly HashSet<Transform> racinesConnues = new HashSet<Transform>();
    readonly Dictionary<Renderer, ShadowCastingMode> ombres = new Dictionary<Renderer, ShadowCastingMode>();
    readonly Dictionary<Animator, AnimatorCullingMode> cullings = new Dictionary<Animator, AnimatorCullingMode>();
    readonly Plane[] plans = new Plane[6];
    PlongeeSurface plongee;
    int zone = -1;          // 1 = surface, 0 = sous l'eau
    int zoneForcee = -1;
    float prochain, prochainScan;

    public bool EnSurface => zone == 1;
    public int NombreAnimaux => animaux.Count;
    public int NombreAnimes { get { int n = 0; foreach (var a in animaux) if (a.anime) n++; return n; } }

    /// <summary>Force la zone (true = surface) ; LibererZone revient au calcul automatique.</summary>
    [Tooltip("Décoche 'Update When Offscreen' des maillages animés : ils ne sont plus déformés hors du champ de vision.")]
    public bool couperSkinningHorsChamp = true;
    [Tooltip("Agrandissement des bornes des maillages animés (évite qu'un animal disparaisse au bord de l'écran).")]
    public float margeBornes = 1.6f;
    readonly Dictionary<SkinnedMeshRenderer, Bounds> horsChamp = new Dictionary<SkinnedMeshRenderer, Bounds>();

    public void ForcerZone(bool surface) { zoneForcee = surface ? 1 : 0; Appliquer(); }
    public void LibererZone() { zoneForcee = -1; }

    void OnEnable() { prochain = prochainScan = 0f; plongee = FindAnyObjectByType<PlongeeSurface>(); }

    void OnDisable()
    {
        foreach (var a in animaux) { Reprendre(a); Montrer(a); }
        foreach (var kv in ombres) if (kv.Key) kv.Key.shadowCastingMode = kv.Value;
        foreach (var kv in cullings) if (kv.Key) kv.Key.cullingMode = kv.Value;
        foreach (var kv in horsChamp) if (kv.Key) { kv.Key.updateWhenOffscreen = true; kv.Key.localBounds = kv.Value; }
        horsChamp.Clear();
        ombres.Clear(); cullings.Clear(); animaux.Clear(); parTransform.Clear(); connus.Clear(); racinesConnues.Clear(); zone = -1;
    }

    void Update()
    {
        // Laisser les bancs (JellyfishSwarm, SharkSpread...) se mettre en place avant toute pause :
        // ils ignorent les animaux dont le script est coupé au démarrage.
        if (Time.timeSinceLevelLoad < 1.5f) return;
        // Les bancs de poissons sont créés juste après le lancement : on cherche souvent au début, puis rarement.
        // Les bancs sont tous créés dans les premières secondes : après 30 s on ne cherche plus
        // (la recherche de tous les scripts de la scène provoquait une saccade de ~13 ms toutes les 4 s).
        if (Time.timeSinceLevelLoad < 30f && Time.time >= prochainScan) { prochainScan = Time.time + (Time.timeSinceLevelLoad < 10f ? 1f : 5f); Scanner(); }
        if (Time.time >= prochain) { prochain = Time.time + intervalle; Appliquer(); }
    }

    void Scanner()
    {
        foreach (var mb in FindObjectsByType<MonoBehaviour>())
        {
            if (mb == null || connus.Contains(mb)) continue;
            if (System.Array.IndexOf(scriptsAnimaux, mb.GetType().Name) < 0) continue;
            connus.Add(mb);
            if (!mb.enabled) continue;   // déjà coupé par quelqu'un d'autre : on n'y touche jamais
            Suivre(mb.transform).comps.Add(new Comp { b = mb });
        }
        foreach (var r in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (racinesConnues.Contains(r.transform)) continue;
            foreach (var n in animauxSansScript)
                if (r.name.StartsWith(n)) { racinesConnues.Add(r.transform); Suivre(r.transform); break; }
        }
        // Maillages animés (skinning) : beaucoup de modèles importés ont "Update When Offscreen" coché,
        // ce qui force Unity à déformer chaque animal même hors du champ de vision (≈ 10 ms par image
        // sous l'eau). On le décoche et on agrandit leurs bornes pour qu'ils ne disparaissent pas au bord de l'écran.
        if (couperSkinningHorsChamp)
            foreach (var smr in FindObjectsByType<SkinnedMeshRenderer>())
            {
                if (!smr.updateWhenOffscreen || horsChamp.ContainsKey(smr) || smr.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>()) continue;
                var b = smr.localBounds;
                horsChamp[smr] = b;
                smr.updateWhenOffscreen = false;
                b.extents *= margeBornes;
                smr.localBounds = b;
            }
        zone = -1; // réappliquer avec les nouveaux animaux
    }

    Animal Suivre(Transform t)
    {
        if (parTransform.TryGetValue(t, out var a)) return a;
        a = new Animal { t = t, rends = t.GetComponentsInChildren<Renderer>(true) };
        var b = Bornes(a, out bool ok);
        a.sousMarin = (ok ? b.center.y : t.position.y) < niveauEau;
        foreach (var r in a.rends)
            if (couperOmbres && r && !ombres.ContainsKey(r)) { ombres[r] = r.shadowCastingMode; r.shadowCastingMode = ShadowCastingMode.Off; }
        foreach (var an in t.GetComponentsInChildren<Animator>(true))
            if (!cullings.ContainsKey(an)) { cullings[an] = an.cullingMode; an.cullingMode = AnimatorCullingMode.CullUpdateTransforms; }
        animaux.Add(a); parTransform[t] = a;
        return a;
    }

    static Bounds Bornes(Animal a, out bool ok)
    {
        ok = false; var b = new Bounds();
        foreach (var r in a.rends)
        {
            if (!r || !r.gameObject.activeInHierarchy || !(r.enabled || (a.cache && a.cachesParMoi.Contains(r)))) continue;
            if (!ok) { b = r.bounds; ok = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    void Appliquer()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position;
        int z;
        if (zoneForcee >= 0) z = zoneForcee;
        else if (plongee != null) z = plongee.EnSurface ? 1 : 0;
        else z = c.y > hauteurSurface ? 1 : c.y < hauteurSousEau ? 0 : (zone < 0 ? 1 : zone);
        zone = z;

        // Champ de vision élargi (la caméra VR couvre les deux yeux ; la marge évite qu'un animal démarre sous nos yeux).
        float fov = Mathf.Min(cam.fieldOfView + margeChamp * 2f, 170f);
        var proj = Matrix4x4.Perspective(fov, Mathf.Max(cam.aspect, 1f) * 1.2f, cam.nearClipPlane, Mathf.Min(cam.farClipPlane, (zone == 1 ? distanceVueSurface : distanceVue) * 1.2f));
        GeometryUtility.CalculateFrustumPlanes(proj * cam.worldToCameraMatrix, plans);

        float dp = zone == 1 ? distanceProcheSurface : distanceProche, dv = zone == 1 ? distanceVueSurface : distanceVue;
        float proche2 = dp * dp, vue2 = dv * dv;
        float now = Time.time;
        for (int i = animaux.Count - 1; i >= 0; i--)
        {
            var a = animaux[i];
            if (a.t == null) { animaux.RemoveAt(i); continue; }
            // Un animal peut changer de zone en nageant : sa zone est recalculée à chaque fois (même caché).
            var b = Bornes(a, out bool ok);
            if (ok) a.sousMarin = b.center.y < niveauEau;
            bool memeZone = a.sousMarin ? zone == 0 : zone == 1;
            if (!memeZone)
            {
                Pause(a); Cacher(a);
                continue;
            }
            Montrer(a);
            if (a.comps.Count == 0) continue;
            Vector3 centre = ok ? b.center : a.t.position;
            float d2 = (centre - c).sqrMagnitude;
            bool visible = ok && d2 < vue2 && GeometryUtility.TestPlanesAABB(plans, b);
            if (d2 < proche2 || visible) a.vuJusqua = now + delaiSortie;
            if (now < a.vuJusqua) Reprendre(a); else Pause(a);
        }
    }

    static void Pause(Animal a)
    {
        if (!a.anime) return;
        a.anime = false;
        for (int i = a.comps.Count - 1; i >= 0; i--)
        {
            var c = a.comps[i];
            if (c.b == null) { a.comps.RemoveAt(i); continue; }
            if (c.b.enabled) { c.b.enabled = false; c.parMoi = true; }
            else if (!c.parMoi) a.comps.RemoveAt(i);   // coupé par un autre script : on l'oublie
        }
    }

    static void Reprendre(Animal a)
    {
        if (a.anime) return;
        a.anime = true;
        foreach (var c in a.comps)
            if (c.b != null && c.parMoi) { c.b.enabled = true; c.parMoi = false; }
    }

    static void Cacher(Animal a)
    {
        if (a.cache) return;
        a.cache = true;
        foreach (var r in a.rends)
            if (r && r.enabled) { r.enabled = false; a.cachesParMoi.Add(r); }
    }

    static void Montrer(Animal a)
    {
        if (!a.cache) return;
        a.cache = false;
        foreach (var r in a.cachesParMoi) if (r) r.enabled = true;
        a.cachesParMoi.Clear();
    }
}
