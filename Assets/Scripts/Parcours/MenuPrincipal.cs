using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Menu principal : titre, menu (Jouer / Reprendre, Recommencer, Paramètres, Quitter), réglages et
/// confirmation avant de quitter. Un seul panneau, enfant du XR Origin, de la même taille pour toutes les pages.
/// - Avec un casque : il reste face au joueur (PanneauSuivi), même taille ressentie aux deux échelles ; rayon et gâchette.
/// - Sans casque : il est affiché par-dessus l'image, centré, et occupe environ 80 % de sa hauteur ; on clique à la souris. Le
///   simulateur XR est coupé (ni souris ni clavier), les manettes restent visibles mais figées, sans rayon ; tout revient en jeu.
/// Pendant le jeu, deux icônes restent visibles : Pause (bouton Menu de la manette gauche, touche P) et Paramètres (touche F).
/// Sans casque elles sont en haut à droite de l'écran ; avec un casque, sur un petit panneau au-dessus de la manette gauche.
/// Tant qu'il est ouvert, le temps du jeu est arrêté (Time.timeScale = 0) : décor figé et légèrement assombri,
/// parcours en pause. Le casque, les manettes, les rayons et le menu suivent le temps réel. Le joueur ne se déplace pas
/// et les rayons n'agissent plus sur la boule ni sur les bouées. A placer sur l'objet du GuideParcours.
/// </summary>
[DefaultExecutionOrder(50)]   // son Start passe après ceux du décor, du guide et du fondu noir
public class MenuPrincipal : MonoBehaviour
{
    public enum Page { Aucune, Titre, Menu, Parametres, Quitter, Pause, Recommencer }

    [Serializable]
    public class PanneauPage
    {
        public Page page;
        public CanvasGroup groupe;
        [Tooltip("Taille du panneau pour cette page (les textes gardent la même taille à l'écran).")]
        public Vector2 taille = new Vector2(1500f, 900f);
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
    [Tooltip("Sans casque : part de la hauteur de l'écran occupée par le panneau.")]
    [Range(0.3f, 1f)] public float partHauteur = 0.8f;
    [Tooltip("Sans casque : part maximale de la largeur (écrans étroits).")]
    [Range(0.3f, 1f)] public float partLargeur = 0.94f;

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
    public Slider curseurVoix, curseurEffets;   // 0 à 10
    public Button oui, non;
    public Button reprendre, pauseRecommencer, pauseQuitter;          // page Pause
    public Button ouiRecommencer, nonRecommencer;

    [Header("Icônes pendant la partie")]
    [Tooltip("Petit panneau des deux icônes, enfant du XR Origin.")]
    public Canvas icones;
    public Button iconePause, iconeParametres;
    public TMP_Text legendePause, legendeParametres;
    public Transform manetteGauche;
    [Tooltip("Avec un casque : place du panneau au-dessus de la manette gauche (m).")]
    public Vector3 auDessusManette = new Vector3(0f, 0.15f, 0.02f);
    [Tooltip("Sans casque : la vue tourne en gardant le clic droit enfoncé, le curseur reste libre le reste du temps. Décoché : elle tourne à chaque mouvement de souris.")]
    public bool regarderClicDroit = true;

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
    InputAction actionMenu, actionParametres;
    Page origine = Page.Menu;   // où ramènent « Retour » et « Non » (Aucune : dans la partie)
    readonly List<LocomotionProvider> bloques = new List<LocomotionProvider>();
    bool joueurBloque;
    bool souris;          // sans casque : clic direct à la souris
    Canvas ecran;         // sans casque : porte le panneau par-dessus l'image
    readonly List<Renderer> rayonsCaches = new List<Renderer>();
    Canvas ecranIcones;
    List<Material> matieresIcones;
    bool iconesDevant;
    bool sourisAuSimulateur;   // sans casque, en jeu : la souris sert à regarder ou à bouger une main
    Vector2 curseurAvant;
    Coroutine gachetteEnAttente;
    MaterialPropertyBlock bloc;
    static readonly int ZTestId = Shader.PropertyToID("unity_GUIZTestMode");
    static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    // ---------------------------------------------------------------- cycle
    void Awake()
    {
        Ouvert = true;   // dès le lancement : rien ne répond avant la page de titre
        bloc = new MaterialPropertyBlock();
        groupePanneau = panneau.GetComponent<CanvasGroup>();
        souris = !CasqueOuSimulateur.VraiCasque();
        panneau.GetComponent<PanneauSuivi>().enabled = !souris;
        panneau.GetComponent<GraphicRaycaster>().enabled = souris;
        if (!souris) icones.worldCamera = Camera.main;
        icones.GetComponent<GraphicRaycaster>().enabled = souris;
        if (souris) PoserSurEcran();
        actionMenu = new InputAction("Menu", InputActionType.Button);
        actionMenu.AddBinding("<XRController>{LeftHand}/{MenuButton}");
        actionMenu.AddBinding("<XRController>{LeftHand}/menu");
        actionMenu.AddBinding("<Keyboard>/p");   // libre dans le jeu et dans le simulateur, même place en AZERTY et QWERTY
        actionParametres = new InputAction("Parametres", InputActionType.Button, "<Keyboard>/f");   // libre aussi
        legendePause.text = souris ? "Touche P" : "Pause";
        legendeParametres.text = souris ? "Touche F" : "Paramètres";
        icones.gameObject.SetActive(false);
    }

    void OnEnable()
    {
        actionMenu.Enable(); actionMenu.performed += OnToucheMenu;
        actionParametres.Enable(); actionParametres.performed += OnToucheParametres;
    }
    void OnDisable()
    {
        actionMenu.performed -= OnToucheMenu; actionMenu.Disable();
        actionParametres.performed -= OnToucheParametres; actionParametres.Disable();
    }
    void OnDestroy() { if (matieresIcones != null) foreach (var m in matieresIcones) Destroy(m); Ouvert = false; Figer(false); actionMenu.Dispose(); actionParametres.Dispose(); }

    void Start()
    {
        Brancher(commencer, () => { guide.CouperVoix(); Aller(Page.Menu); });   // la voix d'accueil s'arrête tout de suite
        Brancher(jouer, Jouer);
        Brancher(recommencer, () => AllerDepuis(Page.Recommencer, Page.Menu));
        Brancher(parametres, () => AllerDepuis(Page.Parametres, Page.Menu));
        Brancher(quitter, () => AllerDepuis(Page.Quitter, Page.Menu));
        Brancher(reprendre, () => Fermer(null));
        Brancher(pauseRecommencer, () => AllerDepuis(Page.Recommencer, Page.Pause));
        Brancher(pauseQuitter, () => AllerDepuis(Page.Quitter, Page.Pause));
        Brancher(ouiRecommencer, () => Fermer(guide.Recommencer));
        Brancher(nonRecommencer, Revenir);
        Brancher(retour, Revenir);
        Brancher(non, Revenir);
        Brancher(oui, Quitter);
        Brancher(iconePause, OuvrirPause);
        Brancher(iconeParametres, OuvrirParametres);
        Brancher(voixMoins, () => ReglagesJeu.VolumeVoix = Pas(ReglagesJeu.VolumeVoix, -1));
        Brancher(voixPlus, () => ReglagesJeu.VolumeVoix = Pas(ReglagesJeu.VolumeVoix, 1));
        Brancher(effetsMoins, () => ReglagesJeu.VolumeEffets = Pas(ReglagesJeu.VolumeEffets, -1));
        Brancher(effetsPlus, () => ReglagesJeu.VolumeEffets = Pas(ReglagesJeu.VolumeEffets, 1));
        Brancher(sousTitres, () => ReglagesJeu.SousTitres = !ReglagesJeu.SousTitres);
        Brancher(rotation, () => ReglagesJeu.RotationContinue = !ReglagesJeu.RotationContinue);
        curseurVoix.onValueChanged.AddListener(v => { Clic(); ReglagesJeu.VolumeVoix = v / 10f; });
        curseurEffets.onValueChanged.AddListener(v => { ReglagesJeu.VolumeEffets = v / 10f; Clic(); });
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
        CouperCommandesSimulateur();   // il reste allumé le temps de placer le casque et les manettes simulés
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
            Clic();
            action();
        });
    }

    void Clic()
    {
        if (sonClic && guide.sourceInterface) guide.sourceInterface.PlayOneShot(sonClic, volumeClic * ReglagesJeu.VolumeEffets);
    }

    static float Pas(float v, int sens) => Mathf.Clamp(Mathf.RoundToInt(v * 10f) + sens, 0, 10) / 10f;

    // ---------------------------------------------------------------- actions
    void OnToucheMenu(InputAction.CallbackContext _) => Basculer();

    void OnToucheParametres(InputAction.CallbackContext _)
    {
        if (!Ouvert) OuvrirParametres();
        else if (!EnTransition && PageActuelle == Page.Parametres && origine == Page.Aucune) Fermer(null);
    }

    /// <summary>Vrai pendant la partie (ou l'écran de fin), hors menu, fondu au noir et remise à zéro.</summary>
    bool EnJeu => !Ouvert && !EnTransition && !guide.EnRelance && (plongee == null || !plongee.EnCours)
        && (guide.PartieEnCours || guide.EtapeActuelle == GuideParcours.Etape.Fin);

    void OuvrirEnJeu(Page p)
    {
        if (!EnJeu) return;
        origine = Page.Aucune;
        guide.Pause(true);
        Aller(p);
    }

    void OuvrirPause() => OuvrirEnJeu(guide.PartieEnCours ? Page.Pause : Page.Menu);   // partie finie : rien à reprendre
    void OuvrirParametres() => OuvrirEnJeu(Page.Parametres);

    void AllerDepuis(Page p, Page depuis)
    {
        origine = depuis;
        Aller(p);
    }

    void Revenir()
    {
        if (origine == Page.Aucune) Fermer(null);
        else Aller(origine);
    }

    /// <summary>Ouvre la pause pendant le jeu, ou referme le menu et reprend.</summary>
    public void Basculer()
    {
        if (!Ouvert) OuvrirPause();
        else if (!EnTransition && (guide.PartieEnCours || guide.EtapeActuelle == GuideParcours.Etape.Fin)) Fermer(null);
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
            EteindreSimulateur(true);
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
            MettreAJourBoutons();
            tailleDepart = ancienne != null ? ancienne.taille : nouvelle.taille;
            tailleBut = nouvelle.taille;
            nouvelle.groupe.gameObject.SetActive(true);
            nouvelle.groupe.interactable = true;
            yield return Fondu(0f, 1f, nouvelle.groupe, ancienne == null);
            if (souris) OublierSurvol();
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

    Vector2 tailleDepart, tailleBut;
    RectTransform Rect => (RectTransform)panneau.transform;

    IEnumerator Fondu(float de, float vers, CanvasGroup page, bool toutLePanneau)
    {
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / Mathf.Max(0.01f, dureeFondu))
        {
            float a = Mathf.SmoothStep(de, vers, t);
            page.alpha = a;
            if (vers > de) Rect.sizeDelta = Vector2.Lerp(tailleDepart, tailleBut, a);
            if (toutLePanneau) Panneau(a);
            yield return null;
        }
        page.alpha = vers;
        if (vers > de) Rect.sizeDelta = tailleBut;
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
        curseurVoix.SetValueWithoutNotify(Mathf.Round(ReglagesJeu.VolumeVoix * 10f));
        curseurEffets.SetValueWithoutNotify(Mathf.Round(ReglagesJeu.VolumeEffets * 10f));
        valeurVoix.text = $"{Mathf.RoundToInt(ReglagesJeu.VolumeVoix * 100f)} %";
        valeurEffets.text = $"{Mathf.RoundToInt(ReglagesJeu.VolumeEffets * 100f)} %";
        valeurSousTitres.text = ReglagesJeu.SousTitres ? "Oui" : "Non";
        valeurRotation.text = ReglagesJeu.RotationContinue ? "Continue" : "Par paliers";
        foreach (var m in nageur.GetComponentsInChildren<ControllerInputActionManager>(true))
            if (!m.smoothMotionEnabled) m.smoothTurnEnabled = ReglagesJeu.RotationContinue;   // la main qui tourne (droite)
    }

    // ---------------------------------------------------------------- joueur
    void BloquerJoueur(bool bloquer)
    {
        if (bloquer == joueurBloque) return;
        joueurBloque = bloquer;
        nageur.Bloque = bloquer;
        if (bloquer)
        {
            foreach (var p in nageur.GetComponentsInChildren<LocomotionProvider>(true))
                if (p.enabled) { p.enabled = false; bloques.Add(p); }
        }
        else
        {
            foreach (var p in bloques) if (p) p.enabled = true;
            bloques.Clear();
        }
        if (souris) ModeSouris(bloquer);
    }

    // ---------------------------------------------------------------- sans casque
    // Curseur libre ; les manettes restent visibles, figées, sans rayon ni effet sur les boutons. En jeu, tout redevient comme avant.
    void ModeSouris(bool actif)
    {
        foreach (var m in nageur.GetComponentsInChildren<NearFarInteractor>(true)) m.enableUIInteraction = !actif;
        foreach (var m in nageur.GetComponentsInChildren<XRPokeInteractor>(true)) m.enableUIInteraction = !actif;
        if (Simulateur != null)
            foreach (var c in Simulateur.GetComponentsInChildren<Canvas>(true)) c.enabled = !actif;   // sa fenêtre d'aide
        if (actif)
        {
            RendreCurseur();
            foreach (var m in nageur.GetComponentsInChildren<ControllerInputActionManager>(true))
                foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                    if (!r.forceRenderingOff && (r is LineRenderer || r.GetComponentInParent<XRBaseInteractor>(true) != null)) { r.forceRenderingOff = true; rayonsCaches.Add(r); }
        }
        else
        {
            foreach (var r in rayonsCaches) if (r) r.forceRenderingOff = false;
            rayonsCaches.Clear();
            EteindreSimulateur(false);
        }
    }

    static void MontrerCurseur()
    {
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    // La souris sert soit au curseur, soit au simulateur : la vue tourne clic droit enfoncé, une main bouge tant que le
    // simulateur la tient (Maj gauche, Espace...). Le curseur est alors caché, puis revient où il était.
    void PartagerSouris()
    {
        if (Simulateur == null || !Simulateur.enabled || Mouse.current == null) return;
        bool besoin = Mouse.current.rightButton.isPressed || Simulateur.manipulatingLeftDevice || Simulateur.manipulatingRightDevice;
        if (regarderClicDroit)
        {
            ActionSimulateur(Simulateur.manipulateHeadAction, false);   // sinon le clic droit tourne la tête sans les mains
            ActionSimulateur(Simulateur.mouseDeltaAction, besoin);
        }
        if (besoin == sourisAuSimulateur) return;
        if (!besoin) { RendreCurseur(); return; }
        sourisAuSimulateur = true;
        curseurAvant = Mouse.current.position.ReadValue();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    static void ActionSimulateur(InputActionReference r, bool active)
    {
        if (r == null || r.action == null || r.action.enabled == active) return;
        if (active) r.action.Enable(); else r.action.Disable();
    }

    void RendreCurseur()
    {
        MontrerCurseur();
        if (sourisAuSimulateur && Mouse.current != null) Mouse.current.WarpCursorPosition(curseurAvant);
        sourisAuSimulateur = false;
    }

    // Retour dans la fenêtre du jeu (Alt+Tab) : Windows a pu cacher ou bloquer le curseur entre-temps.
    void OnApplicationFocus(bool present)
    {
        if (!present || !souris || !joueurBloque) return;
        Cursor.visible = false;   // oblige Unity à le redemander à Windows
        MontrerCurseur();
    }

    // Le module d'interface ne recalcule le survol que si la souris bouge : sans cela, un bouton qui apparaît sous
    // une souris immobile ne changerait pas de couleur.
    void OublierSurvol()
    {
        var module = FindAnyObjectByType<XRUIInputModule>();
        if (module == null) return;
        module.enabled = false;
        module.enabled = true;
    }

#pragma warning disable CS0618 // XRDeviceSimulator est le simulateur utilisé dans cette scène
    XRDeviceSimulator simulateur;
    XRDeviceSimulator Simulateur => simulateur != null ? simulateur : simulateur = FindAnyObjectByType<XRDeviceSimulator>(FindObjectsInactive.Include);

    // Annule les touches et la souris en cours : sans cela, le dernier mouvement de souris continuerait à la reprise.
    // La poignée (grip) fait exception : une boule tenue reste tenue.
    void CouperCommandesSimulateur()
    {
        var s = Simulateur;
        if (!souris || s == null) return;
        if (s.deviceSimulatorActionAsset != null) s.deviceSimulatorActionAsset.Disable();
        if (s.controllerActionAsset == null) return;
        var poignee = s.gripAction != null ? s.gripAction.action : null;
        foreach (var carte in s.controllerActionAsset.actionMaps)
            foreach (var a in carte.actions)
                if (poignee == null || a.id != poignee.id) a.Disable();
    }

    // Eteint, le simulateur laisse le casque et les manettes simulés exactement où ils sont.
    void EteindreSimulateur(bool eteint)
    {
        var s = Simulateur;
        if (!souris || s == null || s.enabled == !eteint) return;
        if (eteint) CouperCommandesSimulateur();
        if (gachetteEnAttente != null) { StopCoroutine(gachetteEnAttente); gachetteEnAttente = null; }
        s.enabled = !eteint;
        if (!eteint) PartagerSouris();   // avant la première image : la vue ne doit pas suivre la souris
        if (!eteint && s.triggerAction != null) gachetteEnAttente = StartCoroutine(RendreGachette(s.triggerAction.action));
    }

    // Le clic gauche est aussi la gâchette simulée : elle ne revient qu'une fois le clic sur « Jouer » terminé
    // (bouton relâché, et le temps d'un double clic), pour ne rien déclencher dans le jeu.
    IEnumerator RendreGachette(InputAction gachette)
    {
        gachette.Disable();
        float debut = Time.unscaledTime;
        while (Time.unscaledTime - debut < 0.25f || (Mouse.current != null && Mouse.current.leftButton.isPressed)) yield return null;
        gachette.Enable();
        gachetteEnAttente = null;
    }
#pragma warning restore CS0618

    // Le panneau passe par-dessus l'image : ni barreau d'échelle ni animal ne peut le cacher.
    void PoserSurEcran()
    {
        ecran = CreerEcran("Menu à l'écran", panneau.sortingOrder);
        var rect = (RectTransform)panneau.transform;
        rect.SetParent(ecran.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition3D = Vector3.zero;
        rect.localRotation = Quaternion.identity;
        ecranIcones = CreerEcran("Icônes à l'écran", icones.sortingOrder);
        rect = (RectTransform)icones.transform;
        rect.SetParent(ecranIcones.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.localRotation = Quaternion.identity;
        AjusterALEcran();
    }

    static Canvas CreerEcran(string nom, int ordre)
    {
        var c = new GameObject(nom, typeof(Canvas)).GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = ordre;
        return c;
    }

    void AjusterALEcran()
    {
        var vue = ecran.pixelRect;
        if (vue.height < 1f || vue.width < 1f) return;   // fenêtre réduite
        Rect.localScale = Vector3.one * Mathf.Min(partHauteur * vue.height / 900f, partLargeur * vue.width / 1500f);   // pages de 1500 x 900
        var coin = (RectTransform)icones.transform;
        coin.localScale = Vector3.one * Mathf.Min(vue.height / 1080f, vue.width / 1400f);
        coin.anchoredPosition3D = new Vector3(-24f, -20f, 0f) * coin.localScale.x;
    }

    // Avec un casque : au-dessus de la manette gauche, droit et tourné vers les yeux, à visée du rayon droit.
    void PoserSurManette()
    {
        var cam = Camera.main;
        if (manetteGauche == null || cam == null) return;
        float u = nageur.transform.lossyScale.y;
        Vector3 yeux = cam.transform.position;
        Vector3 devant = Vector3.ProjectOnPlane(manetteGauche.position - yeux, Vector3.up);
        var cap = devant.sqrMagnitude > 1e-6f * u * u ? Quaternion.LookRotation(devant) : icones.transform.rotation;
        Vector3 place = manetteGauche.position + cap * auDessusManette * u;
        icones.transform.SetPositionAndRotation(place, Quaternion.LookRotation(place - yeux));
    }

    // Echelle et balcon : le panneau se dessine par-dessus les montants, qui passent entre la manette et les yeux.
    void DessinerDevant(bool devant)
    {
        if (iconesDevant == devant) return;
        iconesDevant = devant;
        if (matieresIcones == null)
        {
            matieresIcones = new List<Material>();
            foreach (var g in icones.GetComponentsInChildren<Graphic>(true))
            {
                if (g is TMP_Text t) { matieresIcones.Add(t.fontMaterial); continue; }
                g.material = new Material(g.material);
                matieresIcones.Add(g.material);
            }
        }
        foreach (var m in matieresIcones) m.SetInt(ZTestId, (int)(devant ? CompareFunction.Always : CompareFunction.LessEqual));
    }

    // La fenêtre peut changer de taille pendant que le menu est ouvert.
    void LateUpdate()
    {
        if (ecran != null) AjusterALEcran();
        bool montrer = EnJeu;
        if (icones.gameObject.activeSelf != montrer) icones.gameObject.SetActive(montrer);
        if (!souris && montrer) { PoserSurManette(); DessinerDevant(nageur.EtatActuel != NageurLocomotion.Etat.Libre); }
        if (souris && !joueurBloque) PartagerSouris();
        if (souris && joueurBloque) MontrerCurseur();   // le simulateur ou Windows a pu le cacher
    }
}
