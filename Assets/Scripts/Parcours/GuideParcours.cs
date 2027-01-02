using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using System.Linq;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using TMPro;

/// <summary>
/// Expérience guidée : « Le phare s'est éteint. Rendez-lui sa lumière, puis plongez pour découvrir la vie marine. »
/// 1. Accueil sur le ponton : le MenuPrincipal affiche le titre puis le menu ; « Jouer » appelle Commencer().
/// 2. Attraper la boule, 3. la poser dans la lanterne (le phare se rallume).
/// 4. Plonger et découvrir 4 animaux en les visant avec le rayon de la manette.
/// 5. Remonter : message de fin et bouton Recommencer.
/// Pendant le jeu, le menu met le parcours en pause (Pause) : tout reprend ensuite au même endroit.
/// L'objectif en cours est affiché dans un petit panneau attaché à la vue, avec une flèche ;
/// une balise lumineuse marque la prochaine cible. Si le joueur n'avance pas pendant 30 s, l'aide est répétée.
/// Les autres scripts (voix, sous-titres, sons) écoutent les événements EtapeChangee, AideRepetee et AnimalDecouvert.
/// </summary>
public class GuideParcours : MonoBehaviour
{
    public enum Etape { Accueil, Boule, Lanterne, Plonger, Decouvrir, Remonter, Fin, RemonterAvant }

    [Header("Monde")]
    public PlongeeSurface plongee;
    public EchelleJoueur echelle;
    public XRGrabInteractable boule;
    public PhareActivation phare;
    public Transform cibleLanterne;
    [Tooltip("Déplacement du joueur : sait s'il est devant l'échelle, dessus ou en haut.")]
    public NageurLocomotion nageur;
    public Transform boueePlonger;
    public Transform boueeRemonter;
    public AnimalDecouverte[] animaux;
    [Tooltip("Origines des rayons de visée (les manettes).")]
    public Transform[] viseurs;
    [Tooltip("Permet aussi de viser avec la tête (accessibilité, tests).")]
    public bool viseTete;

    [Header("Interface")]
    public Canvas panneauFin;
    public Button boutonRecommencer;
    public Canvas hud;
    public TMP_Text texteEtape, texteObjectif, texteAide;
    public RectTransform fleche;
    public Image jaugeVisee;
    public GameObject carteAnimal;
    public TMP_Text titreCarte, texteCarte;
    public BaliseGuide balise;

    [Header("Sons (petits sons discrets, 2D)")]
    public AudioSource sourceInterface;
    public AudioClip sonEtape;
    public AudioClip sonDecouverte;
    public AudioClip sonFin;
    [Range(0f, 1f)] public float volumeInterface = 0.45f;

    [Header("Voix (facultatif : laisser vide = pas de voix, tout fonctionne)")]
    public AudioSource sourceVoix;
    public AudioClip voixAccueil;
    public AudioClip voixBoule;
    public AudioClip voixLanterne;
    public AudioClip voixPlonger;
    public AudioClip voixDecouvrir;
    public AudioClip voixRemonter;
    public AudioClip voixRemonterAvant;
    public AudioClip voixFin;
    [Tooltip("Rejouer la voix de l'étape quand l'aide est répétée (joueur bloqué).")]
    public bool voixAvecAide = true;
    [Tooltip("Sous-titres affichés pendant les voix (vide = pas de sous-titres).")]
    public SousTitres sousTitres;
    [Tooltip("Une étape doit durer ce temps (s) avant que sa voix parte (évite les changements d'un instant).")]
    public float delaiVoixEtape = 0.6f;
    [Tooltip("Boule lâchée : attente (s) avant de redire la voix de la boule (elle est peut-être en train de se poser dans la lanterne).")]
    public float delaiVoixBouleLachee = 2.5f;
    [Tooltip("Silence (s) entre deux voix qui se suivent.")]
    public float pauseEntreVoix = 0.3f;

    [Header("Vibrations des manettes")]
    [Range(0f, 1f)] public float vibrationPose = 0.7f;
    public float dureeVibrationPose = 0.25f;
    [Range(0f, 1f)] public float vibrationDecouverte = 0.35f;
    public float dureeVibrationDecouverte = 0.1f;

    [Header("Réglages")]
    public float delaiAide = 30f;
    [Tooltip("Temps (s) pendant lequel il faut garder un animal en visée.")]
    public float dureeVisee = 0.8f;
    [Tooltip("Portée de la visée, en mètres à l'échelle du joueur.")]
    public float porteeVisee = 40f;
    public float dureeCarte = 7f;

    public event Action<Etape> EtapeChangee;
    public event Action<Etape> AideRepetee;
    public event Action<AnimalDecouverte> AnimalDecouvert;

    public Etape EtapeActuelle { get; private set; } = Etape.Accueil;
    public int NombreDecouverts { get { int n = 0; foreach (var a in animaux) if (a && a.Decouvert) n++; return n; } }

    float debutEtape, dernierProgres, finCarte, visee;
    CanvasGroup hudGroupe;
    readonly Vector3[] coins = new Vector3[4];
    AnimalDecouverte vise;
    Transform viseurActif;
    float dernierSon = -10f;
    string aideAffichee;
    IXRSelectInteractor derniereMain;
    float lacheeA = -10f;

    /// <summary>Vrai pendant qu'une voix du guide est jouée (les ambiances baissent).</summary>
    public bool VoixEnCours => sourceVoix != null && sourceVoix.isPlaying;

    /// <summary>Comme VoixEnCours, mais reste vrai pendant le court silence entre deux voix qui se suivent.</summary>
    public bool VoixActive => VoixEnCours || (fileVoix.Count > 0 && Time.time < finVoix + 1f);

    /// <summary>Une voix en attente. etape == null : voix d'animal, toujours jouée.</summary>
    class VoixEnAttente { public AudioClip clip; public string texte; public Etape? etape; public float auPlusTot; }
    readonly List<VoixEnAttente> fileVoix = new List<VoixEnAttente>();
    bool voixJouee;          // une voix a été lancée et sa fin n'a pas encore été traitée
    float finVoix = -10f;
    bool blink;
    float volumeVoix = 1f;       // volume réglé dans la scène, multiplié par le réglage du joueur
    bool enPause, voixSuspendue, hudAvantPause, finAvantPause;
    Coroutine pauseSocket;

    /// <summary>Vrai entre « Jouer » et l'écran de fin.</summary>
    public bool PartieEnCours => EtapeActuelle != Etape.Accueil && EtapeActuelle != Etape.Fin;
    /// <summary>Vrai pendant la remise à zéro, avant que le parcours reparte.</summary>
    public bool EnRelance { get; private set; }

    // ---------------------------------------------------------------- textes
    public static string Objectif(Etape e, int trouves, int total)
    {
        switch (e)
        {
            case Etape.Boule: return "Attrapez la boule lumineuse qui flotte sur l'eau.";
            case Etape.Lanterne: return "Montez par l'échelle et posez la boule dans la lanterne.";
            case Etape.Plonger: return trouves > 0 ? $"Replongez : il reste {total - trouves} {(total - trouves > 1 ? "animaux" : "animal")} à découvrir." : "Le phare brille ! Plongez pour découvrir la vie marine.";
            case Etape.Decouvrir: return $"Visez les animaux avec votre rayon pour les découvrir ({trouves}/{total}).";
            case Etape.Remonter: return "Les 4 animaux sont découverts ! Remontez à la surface.";
            case Etape.RemonterAvant: return "Remontez d'abord : le phare doit retrouver sa lumière.";
            case Etape.Fin: return "Mission accomplie !";
            default: return "";
        }
    }

    public static string Aide(Etape e)
    {
        switch (e)
        {
            case Etape.Boule: return "Visez la boule avec votre rayon, puis serrez la poignée (grip).";
            case Etape.Lanterne: return "Gardez la boule en main et suivez la balise jusqu'au pied de l'échelle du phare.";
            case Etape.Plonger: return "Visez la bouée « Plonger » avec votre rayon et appuyez sur la gâchette.";
            case Etape.Decouvrir: return "Pointez votre manette vers un animal et gardez-le en visée un instant. Suivez la balise turquoise.";
            case Etape.Remonter: return "Visez la bouée « Remonter » et appuyez sur la gâchette, ou nagez vers le haut.";
            case Etape.RemonterAvant: return "Visez la bouée « Remonter » et appuyez sur la gâchette.";
            default: return "";
        }
    }

    public const string AideDevantEchelle = "Vous êtes devant l'échelle : poussez le joystick droit vers le haut (ou Page haut) pour monter.";
    public const string AideSurEchelle = "Joystick droit vers le haut (ou Page haut) pour monter, vers le bas (ou Page bas) pour descendre.";
    public const string AideBalcon = "Approchez la boule de la lanterne, puis relâchez la poignée : elle s'y place toute seule.";

    /// <summary>Aide de l'étape, adaptée à l'endroit où se trouve le joueur (échelle, balcon).</summary>
    string AideCourante()
    {
        if (nageur != null && nageur.EnSurface)
        {
            if (EtapeActuelle == Etape.Lanterne)
            {
                if (nageur.EtatActuel == NageurLocomotion.Etat.Echelle) return AideSurEchelle;
                if (nageur.EtatActuel == NageurLocomotion.Etat.Balcon) return AideBalcon;
                if (nageur.DevantEchelle) return AideDevantEchelle;
            }
            else if (nageur.EtatActuel == NageurLocomotion.Etat.Echelle) return AideSurEchelle;
        }
        return Aide(EtapeActuelle);
    }

    /// <summary>Sous-titre de la voix d'une étape : exactement les paroles enregistrées.</summary>
    public static string SousTitre(Etape e)
    {
        switch (e)
        {
            case Etape.Accueil: return "Bienvenue dans BleuOceanVR. Le phare s'est éteint. Aidez-nous à lui rendre sa lumière. Appuyez sur Commencer.";
            case Etape.Boule: return "Regardez la boule lumineuse qui flotte sur l'eau. Visez-la avec votre rayon, puis attrapez-la.";
            case Etape.Lanterne: return "Bravo ! Montez maintenant jusqu'au sommet du phare et posez la boule dans la lanterne.";
            case Etape.Plonger: return "Magnifique ! Le phare brille à nouveau. Visez la bouée Plonger pour explorer l'océan.";
            case Etape.Decouvrir: return "Vous êtes sous l'eau. Quatre animaux vous attendent. Visez chacun d'eux pour le découvrir.";
            case Etape.Remonter: return "Vous avez découvert les quatre animaux. Visez la bouée Remonter pour revenir à la surface.";
            case Etape.RemonterAvant: return "Cette étape n'est pas encore terminée. Suivez la lumière pour continuer.";
            case Etape.Fin: return "Félicitations ! Vous avez rallumé le phare et exploré l'océan. Pour le protéger, réduisons nos déchets plastiques. Merci d'avoir joué.";
            default: return "";
        }
    }

    static int Numero(Etape e) => e switch
    {
        Etape.Boule => 1, Etape.Lanterne => 2, Etape.Plonger => 3, Etape.Decouvrir => 3, Etape.Remonter => 4, Etape.RemonterAvant => 2, _ => 0
    };

    // ---------------------------------------------------------------- cycle
    void Start()
    {
        if (plongee == null) plongee = FindAnyObjectByType<PlongeeSurface>();
        if (echelle == null) echelle = FindAnyObjectByType<EchelleJoueur>();
        if (boutonRecommencer) boutonRecommencer.onClick.AddListener(Recommencer);
        if (sourceVoix) volumeVoix = sourceVoix.volume;
        foreach (var a in animaux) if (a) a.Decouvert = false;
        Afficher(panneauFin, false);
        Afficher(hud, false);
        if (carteAnimal) carteAnimal.SetActive(false);
        if (balise) balise.Cacher();
        if (boule) boule.selectExited.AddListener(OnBouleLachee);
        if (phare && phare.socket) phare.socket.selectEntered.AddListener(OnBoulePosee);
        if (hud) { hudGroupe = hud.GetComponent<CanvasGroup>(); if (hudGroupe == null) hudGroupe = hud.gameObject.AddComponent<CanvasGroup>(); }
        EtapeActuelle = Etape.Accueil;
        CouperVoix();
        EtapeChangee?.Invoke(Etape.Accueil);
    }

    static void Afficher(Canvas c, bool v) { if (c) c.gameObject.SetActive(v); }

    /// <summary>Voix d'accueil, quand la page de titre apparaît (marche aussi décor figé).</summary>
    public void Accueillir() => VoixEtape(Etape.Accueil, 0f);

    /// <summary>Lance le parcours (bouton Jouer du menu).</summary>
    public void Commencer()
    {
        if (EtapeActuelle != Etape.Accueil) return;
        CouperVoix();
        Afficher(hud, true);
        Changer(phare && phare.Allume ? Etape.Plonger : Etape.Boule);
    }

    /// <summary>
    /// Bouton Recommencer du menu et de l'écran de fin : remise à zéro douce, sans recharger la scène
    /// (les bancs de poissons créés au lancement restent en place) : la boule est lâchée et revient
    /// flotter à sa place (le phare s'éteint), les animaux sont à redécouvrir, le joueur revient sur le ponton,
    /// puis le parcours repart au début.
    /// </summary>
    public void Recommencer()
    {
        CouperVoix();
        if (pauseSocket != null) StopCoroutine(pauseSocket);
        pauseSocket = StartCoroutine(SocketEnPause(4.5f));   // sinon le socket ressaisit aussitôt la boule lâchée
        if (boule != null && boule.isSelected && boule.interactionManager != null)
            foreach (var i in boule.interactorsSelecting.ToArray())
                boule.interactionManager.SelectExit(i, boule);
        foreach (var a in animaux) if (a) a.Decouvert = false;
        if (plongee != null)
        {
            if (!plongee.EnSurface) plongee.Remonter();
            else if (plongee.positionSurface != Vector3.zero)
            {
                plongee.transform.SetPositionAndRotation(plongee.positionSurface, Quaternion.Euler(0f, plongee.yawSurface, 0f));
                Physics.SyncTransforms();
            }
        }
        if (nageur != null) nageur.Reinitialiser();   // plus sur l'échelle ni sur le balcon
        if (carteAnimal) carteAnimal.SetActive(false);
        if (balise) balise.Cacher();
        Afficher(panneauFin, false);
        Afficher(hud, false);
        EtapeActuelle = Etape.Accueil;
        EtapeChangee?.Invoke(Etape.Accueil);
        if (!EnRelance) StartCoroutine(Relancer());
    }

    // Attend d'être sur le ponton (remontée écran noir) avant de relancer la première étape.
    IEnumerator Relancer()
    {
        EnRelance = true;
        yield return null;
        while (plongee != null && (!plongee.EnSurface || plongee.EnCours))
        {
            if (!plongee.EnCours) plongee.Remonter();
            yield return null;
        }
        EnRelance = false;
        Commencer();
    }

    /// <summary>
    /// Menu ouvert pendant la partie : la voix s'arrête où elle en est, l'aide ne se répète plus et les panneaux
    /// sont cachés. Les délais s'arrêtent avec le temps du jeu (voir MenuPrincipal.Figer) : tout continue ensuite au même endroit.
    /// </summary>
    public void Pause(bool pause)
    {
        if (pause == enPause) return;
        enPause = pause;
        if (sousTitres) sousTitres.Suspendu = pause;
        if (pause)
        {
            voixSuspendue = VoixEnCours;
            if (voixSuspendue) sourceVoix.Pause();
            hudAvantPause = hud && hud.gameObject.activeSelf; finAvantPause = panneauFin && panneauFin.gameObject.activeSelf;
            Afficher(hud, false); Afficher(panneauFin, false);
            return;
        }
        if (voixSuspendue) sourceVoix.UnPause();
        voixSuspendue = false;
        if (hudAvantPause) Afficher(hud, true);
        if (finAvantPause) Afficher(panneauFin, true);
    }

    void Changer(Etape e)
    {
        if (e == EtapeActuelle) return;
        bool bouleLachee = EtapeActuelle == Etape.Lanterne && e == Etape.Boule;
        EtapeActuelle = e;
        debutEtape = Time.time;
        dernierProgres = Time.time;
        visee = 0f; vise = null;
        MettreAJourTextes();
        if (e == Etape.Fin) MontrerFin();
        // son discret + voix facultative (le son d'étape ne recouvre pas un son qui vient d'être joué)
        if (e == Etape.Fin) Son(sonFin, true);
        else if (e != Etape.Accueil) Son(sonEtape, false);
        VoixEtape(e, bouleLachee ? delaiVoixBouleLachee : delaiVoixEtape);
        EtapeChangee?.Invoke(e);
    }

    // ---------------------------------------------------------------- sons, voix, vibrations
    void Son(AudioClip c, bool prioritaire)
    {
        if (c == null || sourceInterface == null) return;
        if (!prioritaire && Time.unscaledTime - dernierSon < 1.2f) return;   // pas de superposition gênante
        if (prioritaire) sourceInterface.Stop();
        sourceInterface.PlayOneShot(c, volumeInterface * ReglagesJeu.VolumeEffets);
        dernierSon = Time.unscaledTime;
    }

    AudioClip VoixDe(Etape e) => e switch
    {
        Etape.Accueil => voixAccueil, Etape.Boule => voixBoule, Etape.Lanterne => voixLanterne, Etape.Plonger => voixPlonger,
        Etape.Decouvrir => voixDecouvrir, Etape.Remonter => voixRemonter, Etape.RemonterAvant => voixRemonterAvant, Etape.Fin => voixFin, _ => null
    };

    /// <summary>
    /// Met une voix en file : jamais deux voix en même temps, la suivante attend la fin de la précédente.
    /// Emplacement vide : rien ne se passe.
    /// </summary>
    void Voix(AudioClip c, string texte, Etape? etape, float delai)
    {
        if (c == null || sourceVoix == null) return;
        fileVoix.Add(new VoixEnAttente { clip = c, texte = texte, etape = etape, auPlusTot = Time.time + delai });
    }

    void VoixEtape(Etape e, float delai)
    {
        fileVoix.RemoveAll(v => v.etape != null);   // une consigne pas encore dite est remplacée par la nouvelle
        Voix(VoixDe(e), SousTitre(e), e, delai);
    }

    /// <summary>Arrête la voix en cours et oublie celles qui attendent.</summary>
    public void CouperVoix()
    {
        fileVoix.Clear();
        if (sourceVoix != null) sourceVoix.Stop();
        voixJouee = false; finVoix = -10f;
        if (sousTitres) sousTitres.Cacher();
    }

    void AvancerVoix()
    {
        if (sourceVoix == null || sourceVoix.isPlaying) return;
        if (voixJouee)
        {
            voixJouee = false; finVoix = Time.time;
            if (sousTitres) sousTitres.Cacher();
        }
        if (fileVoix.Count == 0 || Time.time < finVoix + pauseEntreVoix) return;
        var v = fileVoix[0];
        if (Time.time < v.auPlusTot) return;
        fileVoix.RemoveAt(0);
        sourceVoix.clip = v.clip;
        sourceVoix.Play();
        voixJouee = true;
        if (sousTitres) sousTitres.Montrer(v.texte);
    }

    static void Vibrer(Component main, float amplitude, float duree)
    {
        if (main == null || amplitude <= 0f) return;
        var h = main.GetComponentInParent<HapticImpulsePlayer>();
        if (h != null) h.SendHapticImpulse(amplitude, duree);
    }

    void OnBouleLachee(SelectExitEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor) return;
        derniereMain = args.interactorObject; lacheeA = Time.time;
    }

    void OnBoulePosee(SelectEnterEventArgs args)
    {
        // la main qui vient de lâcher la boule dans la lanterne vibre (la prise vibre déjà via XRI)
        if (derniereMain != null && Time.time - lacheeA < 1.5f) Vibrer(derniereMain.transform, vibrationPose, dureeVibrationPose);
        derniereMain = null;
    }

    void MettreAJourTextes()
    {
        int total = animaux.Length, n = NombreDecouverts;
        int num = Numero(EtapeActuelle);
        if (texteEtape) texteEtape.text = num > 0 ? $"ÉTAPE {num}/4" : "";
        if (texteObjectif) texteObjectif.text = Objectif(EtapeActuelle, n, total);
        if (texteAide) { texteAide.text = aideAffichee = AideCourante(); texteAide.alpha = 0.75f; }
    }

    void Update()
    {
        if (sourceVoix) sourceVoix.volume = volumeVoix * ReglagesJeu.VolumeVoix;
        if (enPause) return;
        AvancerVoix();
        if (EtapeActuelle == Etape.Accueil || EtapeActuelle == Etape.Fin) return;
        bool surface = plongee == null || plongee.EnSurface;
        bool tenue = boule != null && boule.isSelected && !(boule.firstInteractorSelecting is XRSocketInteractor);
        bool allume = phare != null && phare.Allume;

        // -------- logique des étapes (le joueur peut faire les choses dans le désordre)
        Etape e = EtapeActuelle;
        if (!allume)
            e = surface ? (tenue ? Etape.Lanterne : Etape.Boule) : Etape.RemonterAvant;
        else if (NombreDecouverts < animaux.Length)
            e = surface ? Etape.Plonger : Etape.Decouvrir;
        else
            e = surface ? Etape.Fin : Etape.Remonter;
        Changer(e);

        if (EtapeActuelle == Etape.Decouvrir) Viser();

        // -------- aide selon l'endroit (pied de l'échelle, montée, balcon)
        string aide = AideCourante();
        if (texteAide && aide != aideAffichee) { aideAffichee = aide; texteAide.text = aide; }

        // -------- balise et flèche
        Transform cible = CibleActuelle();
        if (balise)
        {
            if (cible != balise.Cible) balise.Suivre(cible, echelle ? echelle.Echelle : 1f);
        }
        OrienterFleche(cible);

        // -------- le panneau devient transparent s'il passe devant la cible (boule, phare, animal)
        if (hudGroupe)
        {
            float a = cible != null && PanneauDevant(cible) ? 0.25f : 1f;
            hudGroupe.alpha = Mathf.MoveTowards(hudGroupe.alpha, a, Time.deltaTime * 3f);
        }

        // -------- carte d'information
        if (carteAnimal && carteAnimal.activeSelf && Time.time > finCarte) carteAnimal.SetActive(false);

        // -------- aide répétée si le joueur est bloqué
        if (Time.time > dernierProgres + delaiAide)
        {
            dernierProgres = Time.time;
            blink = true;
            if (voixAvecAide && !VoixEnCours && fileVoix.Count == 0) VoixEtape(EtapeActuelle, 0f);
            AideRepetee?.Invoke(EtapeActuelle);
        }
        if (texteAide && blink)
        {
            float t = Time.time - dernierProgres;
            texteAide.alpha = t < 3f ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 4f)) : 0.75f;
            if (t >= 3f) blink = false;
        }
    }

    Transform CibleActuelle()
    {
        switch (EtapeActuelle)
        {
            case Etape.Boule: return boule ? boule.transform : null;
            case Etape.Lanterne:
                // le bas de l'échelle d'abord, rien pendant la montée (la colonne gênerait la vue), puis la lanterne
                if (nageur == null || !nageur.EnSurface || nageur.EtatActuel == NageurLocomotion.Etat.Balcon) return cibleLanterne;
                return nageur.EtatActuel == NageurLocomotion.Etat.Echelle ? null : nageur.echellePhare.pied;
            case Etape.Plonger: return boueePlonger;
            case Etape.Remonter:
            case Etape.RemonterAvant: return boueeRemonter;
            case Etape.Decouvrir:
                AnimalDecouverte best = null; float bd = float.MaxValue;
                var cam = Camera.main ? Camera.main.transform.position : transform.position;
                foreach (var a in animaux)
                {
                    if (!a || a.Decouvert) continue;
                    a.Bornes(out var b); float d = (b.center - cam).sqrMagnitude;
                    if (d < bd) { bd = d; best = a; }
                }
                return best ? best.transform : null;
        }
        return null;
    }

    void OrienterFleche(Transform cible)
    {
        if (!fleche) return;
        var cam = Camera.main;
        if (cible == null || cam == null) { fleche.gameObject.SetActive(false); return; }
        Vector3 pos = cible.position;
        var rc = cible.GetComponentInChildren<Renderer>(); if (rc && rc.enabled) pos = rc.bounds.center;
        Vector3 d = cam.transform.InverseTransformDirection(pos - cam.transform.position);
        // Cible devant et presque au centre : pas besoin de flèche.
        bool devant = d.z > 0f && Vector3.Angle(Vector3.forward, d) < 12f;
        fleche.gameObject.SetActive(!devant);
        if (devant) return;
        float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        if (d.z < 0f && Mathf.Abs(d.x) < 1e-3f) ang = 0f;   // juste derrière : vers la droite (tourner)
        fleche.localRotation = Quaternion.Euler(0f, 0f, ang);
    }

    /// <summary>Vrai si le panneau (ou sa carte) recouvre la cible à l'écran.</summary>
    bool PanneauDevant(Transform cible)
    {
        var cam = Camera.main;
        if (cam == null) return false;
        var rc = cible.GetComponentInChildren<Renderer>();
        Bounds b = rc && rc.enabled ? rc.bounds : new Bounds(cible.position, Vector3.one * 0.3f * (echelle ? echelle.Echelle : 1f));
        var ac = cible.GetComponent<AnimalDecouverte>(); if (ac) ac.Bornes(out b);
        if (!RectEcran(cam, b, out var rCible)) return false;
        if (!RectPanneau(cam, (RectTransform)hud.transform, out var rHud)) return false;
        if (carteAnimal && carteAnimal.activeInHierarchy && RectPanneau(cam, (RectTransform)carteAnimal.transform, out var rCarte))
            rHud = Rect.MinMaxRect(Mathf.Min(rHud.xMin, rCarte.xMin), Mathf.Min(rHud.yMin, rCarte.yMin), Mathf.Max(rHud.xMax, rCarte.xMax), Mathf.Max(rHud.yMax, rCarte.yMax));
        return rHud.Overlaps(rCible);
    }

    bool RectPanneau(Camera cam, RectTransform rt, out Rect r)
    {
        rt.GetWorldCorners(coins);
        var b = new Bounds(coins[0], Vector3.zero); for (int i = 1; i < 4; i++) b.Encapsulate(coins[i]);
        return RectEcran(cam, b, out r);
    }

    static bool RectEcran(Camera cam, Bounds b, out Rect r)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue; int devant = 0;
        for (int i = 0; i < 8; i++)
        {
            var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, ((i >> 1) & 1) * 2 - 1, ((i >> 2) & 1) * 2 - 1));
            var v = cam.WorldToViewportPoint(c);
            if (v.z <= 0f) continue;
            devant++;
            x0 = Mathf.Min(x0, v.x); y0 = Mathf.Min(y0, v.y); x1 = Mathf.Max(x1, v.x); y1 = Mathf.Max(y1, v.y);
        }
        r = Rect.MinMaxRect(Mathf.Max(x0, 0f), Mathf.Max(y0, 0f), Mathf.Min(x1, 1f), Mathf.Min(y1, 1f));
        return devant > 0 && r.width > 0f && r.height > 0f;
    }

    // ---------------------------------------------------------------- visée des animaux
    void Viser()
    {
        float scale = echelle ? echelle.Echelle : 1f;
        float portee = porteeVisee * scale;
        AnimalDecouverte meilleur = null; float meilleurAngle = float.MaxValue;
        int nv = (viseurs != null ? viseurs.Length : 0) + (viseTete ? 1 : 0);
        for (int v = 0; v < nv; v++)
        {
            Transform o = v < (viseurs != null ? viseurs.Length : 0) ? viseurs[v] : (Camera.main ? Camera.main.transform : null);
            if (!o || !o.gameObject.activeInHierarchy) continue;
            foreach (var a in animaux)
            {
                if (!a || a.Decouvert) continue;
                a.Bornes(out var b);
                Vector3 to = b.center - o.position; float dist = to.magnitude;
                if (dist > portee || dist < 1e-3f) continue;
                float tol = Mathf.Max(3f, 0.6f * Mathf.Atan2(b.extents.magnitude, dist) * Mathf.Rad2Deg);
                float ang = Vector3.Angle(o.forward, to);
                if (ang < tol && ang < meilleurAngle) { meilleurAngle = ang; meilleur = a; viseurActif = o; }
            }
        }
        if (meilleur != null && meilleur == vise) visee += Time.deltaTime;
        else { vise = meilleur; visee = meilleur ? Time.deltaTime : 0f; }
        if (jaugeVisee)
        {
            jaugeVisee.gameObject.SetActive(vise != null);
            jaugeVisee.fillAmount = Mathf.Clamp01(visee / dureeVisee);
        }
        if (vise != null && visee >= dureeVisee) Decouvrir(vise);
    }

    /// <summary>Marque l'animal comme découvert (appelé par la visée).</summary>
    public void Decouvrir(AnimalDecouverte a)
    {
        if (a == null || a.Decouvert) return;
        a.Decouvert = true;
        vise = null; visee = 0f;
        if (jaugeVisee) jaugeVisee.gameObject.SetActive(false);
        if (carteAnimal)
        {
            carteAnimal.SetActive(true);
            if (titreCarte) titreCarte.text = a.nom;
            if (texteCarte) texteCarte.text = a.information;
            finCarte = Time.time + dureeCarte;
        }
        dernierProgres = Time.time;   // le joueur avance : on ne répète pas l'aide
        MettreAJourTextes();
        Son(sonDecouverte, true);
        Vibrer(viseurActif, vibrationDecouverte, dureeVibrationDecouverte);
        Voix(a.voix, a.sousTitre, null, 0.4f);   // juste après le petit son de découverte
        AnimalDecouvert?.Invoke(a);
    }

    IEnumerator SocketEnPause(float duree)
    {
        var s = phare ? phare.socket : null;
        if (s == null) yield break;
        s.socketActive = false;
        yield return new WaitForSeconds(duree);
        s.socketActive = true;
    }

    void MontrerFin()
    {
        Afficher(hud, false);
        if (balise) balise.Cacher();
        if (!panneauFin) return;
        var cam = Camera.main;
        float s = echelle ? echelle.Echelle : 1f;
        if (cam)
        {
            Vector3 f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            panneauFin.transform.SetPositionAndRotation(cam.transform.position + f * 1.8f * s + Vector3.down * 0.15f * s, Quaternion.LookRotation(f, Vector3.up));
            panneauFin.transform.localScale = Vector3.one * 0.001f * s;
        }
        Afficher(panneauFin, true);
    }
}
