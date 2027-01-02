using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

/// <summary>
/// Menu principal : titre, menu (Jouer / Reprendre, Recommencer, Paramètres, Quitter), réglages et
/// confirmation avant de quitter. Un seul panneau, enfant du XR Origin : il garde la même taille
/// ressentie aux deux échelles et reste face au joueur (PanneauSuivi).
/// Pendant le jeu, le bouton Menu de la manette gauche ou la touche P l'ouvre et le referme.
/// Tant qu'il est ouvert, le temps du jeu est arrêté (Time.timeScale = 0) : décor figé et légèrement assombri,
/// parcours en pause. Le casque, les manettes, les rayons et le menu suivent le temps réel. Le joueur ne se déplace pas
/// et les rayons n'agissent plus sur la boule ni sur les bouées. A placer sur l'objet du GuideParcours.
/// </summary>
[DefaultExecutionOrder(50)]   // son Start passe après ceux du décor, du guide et du fondu noir
public class MenuPrincipal : MonoBehaviour
{
    public enum Page { Aucune, Titre, Menu, Parametres, Quitter }

    [Serializable]
    public class PanneauPage
    {
        public Page page;
        public CanvasGroup groupe;
        [Tooltip("Taille du panneau pour cette page.")]
        public Vector2 taille = new Vector2(1000f, 700f);
    }

    [Header("Monde")]
    public GuideParcours guide;
    public NageurLocomotion nageur;
    public PlongeeSurface plongee;

    [Header("Panneau")]
    public Canvas panneau;
    public PanneauPage[] pages;
    [Tooltip("Durée d'un fondu entre deux pages (s).")]
    public float dureeFondu = 0.18f;

    [Header("Décor en pause")]
    [Tooltip("Lancement : temps de jeu (s) laissé aux bancs d'animaux pour se créer, derrière un écran noir.")]
    public float dureePreparation = 2f;
    public float dureeFonduLancement = 0.6f;
    [Tooltip("Sphère sombre autour de la caméra, dessinée sur le décor mais sous les rayons et le menu.")]
    public Renderer voile;
    [Range(0f, 1f)] public float assombrissement = 0.4f;

    [Header("Boutons")]
    public Button commencer;
    public Button jouer, recommencer, parametres, quitter;
    public Button voixMoins, voixPlus, effetsMoins, effetsPlus, sousTitres, rotation, retour;
    public Button oui, non;

    [Header("Textes qui changent")]
    public TMP_Text texteJouer;
    public TMP_Text texteRecommencer, valeurVoix, valeurEffets, valeurSousTitres, valeurRotation;

    [Header("Son")]
    public AudioClip sonClic;
    [Range(0f, 1f)] public float volumeClic = 0.5f;

    /// <summary>Vrai tant que le menu est affiché.</summary>
    public static bool Ouvert { get; private set; }
    public Page PageActuelle { get; private set; } = Page.Aucune;
    /// <summary>Vrai pendant un fondu : les boutons ne répondent pas.</summary>
    public bool EnTransition => transition != null;

    CanvasGroup groupePanneau;
    Coroutine transition;
    InputAction actionMenu;
    readonly List<LocomotionProvider> bloques = new List<LocomotionProvider>();
    readonly List<InputAction> touchesBloquees = new List<InputAction>();
    bool joueurBloque;
    MaterialPropertyBlock bloc;
    static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    // ---------------------------------------------------------------- cycle
    void Awake()
    {
        Ouvert = true;   // dès le lancement : rien ne répond avant la page de titre
        bloc = new MaterialPropertyBlock();
        groupePanneau = panneau.GetComponent<CanvasGroup>();
        actionMenu = new InputAction("Menu", InputActionType.Button);
        actionMenu.AddBinding("<XRController>{LeftHand}/{MenuButton}");
        actionMenu.AddBinding("<XRController>{LeftHand}/menu");
        actionMenu.AddBinding("<Keyboard>/p");   // libre dans le jeu et dans le simulateur, même place en AZERTY et QWERTY
    }

    void OnEnable() { actionMenu.Enable(); actionMenu.performed += OnToucheMenu; }
    void OnDisable() { actionMenu.performed -= OnToucheMenu; actionMenu.Disable(); }
    void OnDestroy() { Ouvert = false; Figer(false); actionMenu.Dispose(); }

    void Start()
    {
        Brancher(commencer, () => { guide.CouperVoix(); Aller(Page.Menu); });   // la voix d'accueil s'arrête tout de suite
        Brancher(jouer, Jouer);
        Brancher(recommencer, () => Fermer(guide.Recommencer));
        Brancher(parametres, () => Aller(Page.Parametres));
        Brancher(quitter, () => Aller(Page.Quitter));
        Brancher(retour, () => Aller(Page.Menu));
        Brancher(non, () => Aller(Page.Menu));
        Brancher(oui, Quitter);
        Brancher(voixMoins, () => ReglagesJeu.VolumeVoix = Pas(ReglagesJeu.VolumeVoix, -1));
        Brancher(voixPlus, () => ReglagesJeu.VolumeVoix = Pas(ReglagesJeu.VolumeVoix, 1));
        Brancher(effetsMoins, () => ReglagesJeu.VolumeEffets = Pas(ReglagesJeu.VolumeEffets, -1));
        Brancher(effetsPlus, () => ReglagesJeu.VolumeEffets = Pas(ReglagesJeu.VolumeEffets, 1));
        Brancher(sousTitres, () => ReglagesJeu.SousTitres = !ReglagesJeu.SousTitres);
        Brancher(rotation, () => ReglagesJeu.RotationContinue = !ReglagesJeu.RotationContinue);
        ReglagesJeu.Change += AppliquerReglages;
        AppliquerReglages();

        // Menu ouvert : on ne peut ni prendre la boule ni actionner une bouée à travers le panneau.
        var filtre = new XRSelectFilterDelegate(SelectionPermise);
        foreach (var i in FindObjectsByType<XRBaseInteractable>(FindObjectsInactive.Include)) i.selectFilters.Add(filtre);

        foreach (var p in pages) { p.groupe.alpha = 0f; p.groupe.gameObject.SetActive(false); }
        Panneau(0f);
        panneau.gameObject.SetActive(false);
        transition = StartCoroutine(Preparer());
    }

    // Les bancs d'animaux se créent et se placent derrière un écran noir, puis le décor se fige sous le titre.
    IEnumerator Preparer()
    {
        BloquerJoueur(true);
        while (Time.timeSinceLevelLoad < dureePreparation) { plongee.Fondu(1f); yield return null; }
        guide.Accueillir();
        StartCoroutine(Changer(Page.Titre, null));
        for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime / Mathf.Max(0.01f, dureeFonduLancement)) { plongee.Fondu(t); yield return null; }
        plongee.Fondu(0f);
    }

    static void Figer(bool v) => Time.timeScale = v ? 0f : 1f;

    static bool SelectionPermise(IXRSelectInteractor main, IXRSelectInteractable objet) =>
        !Ouvert || main is XRSocketInteractor || main.IsSelecting(objet);   // ce qui est déjà tenu le reste

    void Brancher(Button b, Action action)
    {
        b.onClick.AddListener(() =>
        {
            if (EnTransition) return;
            if (sonClic && guide.sourceInterface) guide.sourceInterface.PlayOneShot(sonClic, volumeClic * ReglagesJeu.VolumeEffets);
            action();
        });
    }

    static float Pas(float v, int sens) => Mathf.Clamp(Mathf.RoundToInt(v * 10f) + sens, 0, 10) / 10f;

    // ---------------------------------------------------------------- actions
    void OnToucheMenu(InputAction.CallbackContext _) => Basculer();

    /// <summary>Ouvre la page Menu pendant le jeu, ou referme le menu et reprend.</summary>
    public void Basculer()
    {
        if (EnTransition || guide.EnRelance || (plongee != null && plongee.EnCours)) return;
        if (!Ouvert) { guide.Pause(true); Aller(Page.Menu); }
        else if (guide.PartieEnCours || guide.EtapeActuelle == GuideParcours.Etape.Fin) Fermer(null);
    }

    void Jouer()
    {
        if (guide.PartieEnCours) Fermer(null);                                                    // Reprendre
        else if (guide.EtapeActuelle == GuideParcours.Etape.Fin) Fermer(guide.Recommencer);       // partie finie : nouvelle partie
        else Fermer(guide.Commencer);
    }

    void Quitter()
    {
        Figer(false);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------------------------------------------------------------- pages
    PanneauPage Trouver(Page p) => Array.Find(pages, x => x.page == p);

    void Aller(Page p)
    {
        if (EnTransition) return;
        transition = StartCoroutine(Changer(p, null));
    }

    void Fermer(Action ensuite)
    {
        if (EnTransition) return;
        transition = StartCoroutine(Changer(Page.Aucune, ensuite));
    }

    IEnumerator Changer(Page p, Action ensuite)
    {
        var ancienne = Trouver(PageActuelle);
        var nouvelle = Trouver(p);
        if (nouvelle != null)
        {
            Ouvert = true;
            Figer(true);
            BloquerJoueur(true);
            if (!panneau.gameObject.activeSelf) panneau.gameObject.SetActive(true);
        }
        if (ancienne != null)
        {
            ancienne.groupe.interactable = false;
            yield return Fondu(1f, 0f, ancienne.groupe, nouvelle == null);
            ancienne.groupe.gameObject.SetActive(false);
        }
        PageActuelle = p;
        if (nouvelle != null)
        {
            ((RectTransform)panneau.transform).sizeDelta = nouvelle.taille;
            MettreAJourBoutons();
            nouvelle.groupe.gameObject.SetActive(true);
            nouvelle.groupe.interactable = true;
            yield return Fondu(0f, 1f, nouvelle.groupe, ancienne == null);
        }
        else
        {
            panneau.gameObject.SetActive(false);
            BloquerJoueur(false);
            Ouvert = false;
            Figer(false);
            guide.Pause(false);
            ensuite?.Invoke();
        }
        transition = null;
    }

    IEnumerator Fondu(float de, float vers, CanvasGroup page, bool toutLePanneau)
    {
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.01f, dureeFondu))
        {
            float a = Mathf.SmoothStep(de, vers, t);
            page.alpha = a;
            if (toutLePanneau) Panneau(a);
            yield return null;
        }
        page.alpha = vers;
        if (toutLePanneau) Panneau(vers);
    }

    // Opacité du panneau entier ; le décor s'assombrit en même temps.
    void Panneau(float a)
    {
        groupePanneau.alpha = a;
        voile.enabled = a > 0.001f;
        voile.GetPropertyBlock(bloc);
        bloc.SetFloat(AlphaId, assombrissement * a);
        voile.SetPropertyBlock(bloc);
    }

    void MettreAJourBoutons()
    {
        bool enCours = guide.PartieEnCours;
        texteJouer.text = enCours ? "Reprendre" : "Jouer";
        recommencer.interactable = enCours;
        texteRecommencer.alpha = enCours ? 1f : 0.45f;
    }

    // ---------------------------------------------------------------- réglages
    void AppliquerReglages()
    {
        valeurVoix.text = $"{Mathf.RoundToInt(ReglagesJeu.VolumeVoix * 100f)} %";
        valeurEffets.text = $"{Mathf.RoundToInt(ReglagesJeu.VolumeEffets * 100f)} %";
        valeurSousTitres.text = ReglagesJeu.SousTitres ? "Oui" : "Non";
        valeurRotation.text = ReglagesJeu.RotationContinue ? "Continue" : "Par paliers";
        foreach (var m in nageur.GetComponentsInChildren<ControllerInputActionManager>(true))
            if (!m.smoothMotionEnabled) m.smoothTurnEnabled = ReglagesJeu.RotationContinue;   // la main qui tourne (droite)
    }

    // ---------------------------------------------------------------- joueur
#pragma warning disable CS0618 // XRDeviceSimulator est le simulateur utilisé dans cette scène
    void BloquerJoueur(bool bloquer)
    {
        if (bloquer == joueurBloque) return;
        joueurBloque = bloquer;
        nageur.Bloque = bloquer;
        if (bloquer)
        {
            foreach (var p in nageur.GetComponentsInChildren<LocomotionProvider>(true))
                if (p.enabled) { p.enabled = false; bloques.Add(p); }
            // le casque simulé ne doit pas avancer non plus ; la souris continue d'orienter les rayons
            var simulateur = FindAnyObjectByType<XRDeviceSimulator>();
            if (simulateur != null)
                foreach (var r in new[] { simulateur.keyboardXTranslateAction, simulateur.keyboardYTranslateAction, simulateur.keyboardZTranslateAction })
                    if (r != null && r.action != null && r.action.enabled) { r.action.Disable(); touchesBloquees.Add(r.action); }
        }
        else
        {
            foreach (var p in bloques) if (p) p.enabled = true;
            foreach (var a in touchesBloquees) a.Enable();
            bloques.Clear(); touchesBloquees.Clear();
        }
    }
#pragma warning restore CS0618
}
