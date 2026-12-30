using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Modernise automatiquement le Canvas XR existant au lancement (sans modifier la scène ni les boutons).
// Style maritime professionnel CROSS : cartes sombres translucides, coins arrondis, bordures fines,
// badges d'état, icônes vectorielles procédurales et animations de survol fluides.
public class ProfessionalMenuUI : MonoBehaviour
{
    static readonly Color SurfacePanel   = new Color(0.03f, 0.085f, 0.15f, 0.92f);
    static readonly Color SurfaceCard    = new Color(0.055f, 0.135f, 0.22f, 0.94f);
    static readonly Color SurfaceCardHov = new Color(0.085f, 0.195f, 0.31f, 0.98f);
    static readonly Color SurfacePill    = new Color(0.03f, 0.09f, 0.16f, 0.86f);
    static readonly Color SurfaceInset   = new Color(0.02f, 0.055f, 0.10f, 0.72f);
    static readonly Color BorderSubtle   = new Color(0.24f, 0.45f, 0.62f, 0.55f);
    static readonly Color ShadowColor    = new Color(0f, 0f, 0f, 0.42f);

    static readonly Color AccentTeal     = new Color(0.08f, 0.64f, 0.76f, 1f);
    static readonly Color AccentOrange   = new Color(0.95f, 0.43f, 0.14f, 1f);
    static readonly Color AccentRed      = new Color(0.88f, 0.22f, 0.18f, 1f);
    static readonly Color AccentGreen    = new Color(0.11f, 0.67f, 0.41f, 1f);
    static readonly Color AccentGreenHov = new Color(0.14f, 0.78f, 0.49f, 1f);
    static readonly Color AccentGold     = new Color(1.00f, 0.78f, 0.34f, 1f);
    static readonly Color TextPrimary    = new Color(0.95f, 0.97f, 1.00f, 1f);
    static readonly Color TextMuted      = new Color(0.67f, 0.78f, 0.86f, 1f);

    static bool hookRegistered;
    static Sprite cachedRoundedSprite;
    static Sprite cachedCircleSprite;
    static Sprite cachedBoatIcon;
    static Sprite cachedJetskiIcon;
    static Sprite cachedCheckIcon;

    GameObject alertBanner;
    GameObject alertShadow;
    Image alertDot;
    TMP_Text alertText;

    GameObject infoBanner;
    GameObject infoShadow;
    TMP_Text infoText;

    GameObject messageBanner;
    GameObject messageShadow;
    TMP_Text messageText;

    GameObject choicePanelRef;
    GameObject choiceShadow;
    GameObject endPanelRef;
    GameObject endShadow;

    bool styled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        if (hookRegistered)
            SceneManager.sceneLoaded -= OnSceneLoaded;
        hookRegistered = false;
        cachedRoundedSprite = null;
        cachedCircleSprite = null;
        cachedBoatIcon = null;
        cachedJetskiIcon = null;
        cachedCheckIcon = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (!hookRegistered)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            hookRegistered = true;
        }
        TryAttachToCurrentScene();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryAttachToCurrentScene();
    }

    static void TryAttachToCurrentScene()
    {
        GameManager gm = FindAnyObjectByType<GameManager>();
        if (gm == null || gm.choicePanel == null) return;

        Canvas canvas = gm.choicePanel.GetComponentInParent<Canvas>(true);
        if (canvas == null) return;

        ProfessionalMenuUI styler = canvas.GetComponent<ProfessionalMenuUI>();
        if (styler == null) styler = canvas.gameObject.AddComponent<ProfessionalMenuUI>();
        styler.Apply(gm, canvas.GetComponent<RectTransform>());
    }

    void Apply(GameManager gm, RectTransform canvasRT)
    {
        if (styled || gm == null || canvasRT == null) return;
        styled = true;

        EnsureSprites();

        TMP_FontAsset baseFont = FindBaseFont(gm);

        alertText = gm.alertText;
        infoText = gm.infoText;
        messageText = gm.messageText;

        StyleAlertBanner(canvasRT, baseFont);
        StyleInfoCard(canvasRT, baseFont);
        StyleMessageBanner(canvasRT);
        StyleHelpBar(canvasRT, baseFont);
        StyleChoicePanel(gm.choicePanel, baseFont);
        StyleEndPanel(gm.endPanel, gm.endText, baseFont);

        choicePanelRef = gm.choicePanel;
        endPanelRef = gm.endPanel;

        // Ordre d'affichage propre (les panneaux modaux et leurs ombres passent devant les bandeaux)
        if (choiceShadow != null) choiceShadow.transform.SetAsLastSibling();
        if (gm.choicePanel != null) gm.choicePanel.transform.SetAsLastSibling();
        if (endShadow != null) endShadow.transform.SetAsLastSibling();
        if (gm.endPanel != null) gm.endPanel.transform.SetAsLastSibling();
        SyncModalShadows();
    }

    void Update()
    {
        // Affiche les bandeaux uniquement lorsqu'ils contiennent du texte
        if (alertBanner != null && alertText != null)
        {
            bool show = !string.IsNullOrWhiteSpace(alertText.text);
            if (alertBanner.activeSelf != show) alertBanner.SetActive(show);
            if (alertShadow != null && alertShadow.activeSelf != show) alertShadow.SetActive(show);
        }

        if (alertDot != null && alertBanner != null && alertBanner.activeSelf)
        {
            float p = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);
            Color c = AccentRed;
            c.a = Mathf.Lerp(0.35f, 1.0f, p);
            alertDot.color = c;
        }

        if (infoBanner != null && infoText != null)
        {
            bool show = !string.IsNullOrWhiteSpace(infoText.text);
            if (infoBanner.activeSelf != show) infoBanner.SetActive(show);
            if (infoShadow != null && infoShadow.activeSelf != show) infoShadow.SetActive(show);
        }

        if (messageBanner != null && messageText != null)
        {
            bool show = !string.IsNullOrWhiteSpace(messageText.text);
            if (messageBanner.activeSelf != show) messageBanner.SetActive(show);
            if (messageShadow != null && messageShadow.activeSelf != show) messageShadow.SetActive(show);
        }

        SyncModalShadows();
    }

    void SyncModalShadows()
    {
        if (choiceShadow != null && choicePanelRef != null && choiceShadow.activeSelf != choicePanelRef.activeSelf)
            choiceShadow.SetActive(choicePanelRef.activeSelf);
        if (endShadow != null && endPanelRef != null && endShadow.activeSelf != endPanelRef.activeSelf)
            endShadow.SetActive(endPanelRef.activeSelf);
    }

    void StyleAlertBanner(RectTransform canvasRT, TMP_FontAsset font)
    {
        if (alertText == null) return;

        alertBanner = CreateRoundedBox(canvasRT, "UI_AlertBanner", new Vector2(0f, -66f), new Vector2(1220f, 94f),
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), SurfacePill, new Color(AccentRed.r, AccentRed.g, AccentRed.b, 0.72f), 2f);
        alertShadow = CreateSiblingShadow(alertBanner.transform, new Vector2(1234f, 108f));

        // Barre verticale rouge à gauche
        GameObject accent = CreateFlatRect(alertBanner.transform, "AccentBar", Vector2.zero, Vector2.zero,
            new Vector2(0f, 0f), new Vector2(0f, 1f), AccentRed);
        accent.GetComponent<RectTransform>().offsetMin = new Vector2(10f, 14f);
        accent.GetComponent<RectTransform>().offsetMax = new Vector2(18f, -14f);

        // Pastille URGENCE + point clignotant
        GameObject badge = CreateRoundedBox(alertBanner.transform, "UrgencyBadge", new Vector2(104f, 0f), new Vector2(146f, 40f),
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Color(AccentRed.r, AccentRed.g, AccentRed.b, 0.24f), AccentRed, 1.5f);
        GameObject dot = CreateIcon(badge.transform, "Dot", cachedCircleSprite, new Vector2(-46f, 0f), new Vector2(14f, 14f), AccentRed);
        alertDot = dot.GetComponent<Image>();
        TMP_Text badgeLbl = CreateLabel(badge.transform, "Label", "ALERTE", font, 17, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
        badgeLbl.rectTransform.offsetMin = new Vector2(20f, 0f);
        badgeLbl.rectTransform.offsetMax = new Vector2(-4f, 0f);

        // Réintègre le vrai AlertText (alimenté par GameManager)
        alertText.transform.SetParent(alertBanner.transform, false);
        RectTransform rt = alertText.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(198f, 10f);
        rt.offsetMax = new Vector2(-28f, -10f);
        alertText.fontSize = 27f;
        alertText.fontStyle = FontStyles.Bold;
        alertText.color = TextPrimary;
        alertText.alignment = TextAlignmentOptions.MidlineLeft;
        alertText.textWrappingMode = TextWrappingModes.Normal;
        alertText.raycastTarget = false;
    }

    void StyleInfoCard(RectTransform canvasRT, TMP_FontAsset font)
    {
        if (infoText == null) return;

        infoBanner = CreateRoundedBox(canvasRT, "UI_InfoCard", new Vector2(-200f, -210f), new Vector2(330f, 152f),
            new Vector2(1f, 1f), new Vector2(1f, 1f), SurfacePill, BorderSubtle, 1.8f);
        infoShadow = CreateSiblingShadow(infoBanner.transform, new Vector2(344f, 166f));

        // Fine barre cyan en haut
        GameObject topBar = CreateFlatRect(infoBanner.transform, "TopAccent", Vector2.zero, Vector2.zero,
            new Vector2(0f, 1f), new Vector2(1f, 1f), AccentTeal);
        topBar.GetComponent<RectTransform>().offsetMin = new Vector2(20f, -6f);
        topBar.GetComponent<RectTransform>().offsetMax = new Vector2(-20f, -2f);

        TMP_Text hdr = CreateLabel(infoBanner.transform, "Header", "SUIVI DE MISSION", font, 16, FontStyles.Bold, AccentTeal, TextAlignmentOptions.MidlineLeft);
        SetRect(hdr.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(-44f, 26f));

        // Réintègre le vrai InfoText
        infoText.transform.SetParent(infoBanner.transform, false);
        RectTransform rt = infoText.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(22f, 14f);
        rt.offsetMax = new Vector2(-22f, -44f);
        infoText.fontSize = 24f;
        infoText.lineSpacing = 12f;
        infoText.fontStyle = FontStyles.Bold;
        infoText.color = TextPrimary;
        infoText.alignment = TextAlignmentOptions.MidlineLeft;
        infoText.textWrappingMode = TextWrappingModes.Normal;
        infoText.raycastTarget = false;

        infoBanner.SetActive(!string.IsNullOrWhiteSpace(infoText.text));
        if (infoShadow != null) infoShadow.SetActive(infoBanner.activeSelf);
    }

    void StyleMessageBanner(RectTransform canvasRT)
    {
        if (messageText == null) return;

        messageBanner = CreateRoundedBox(canvasRT, "UI_MessageBanner", new Vector2(0f, 128f), new Vector2(1380f, 74f),
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), SurfacePill, new Color(AccentTeal.r, AccentTeal.g, AccentTeal.b, 0.65f), 1.8f);
        messageShadow = CreateSiblingShadow(messageBanner.transform, new Vector2(1394f, 88f));

        GameObject bar = CreateFlatRect(messageBanner.transform, "AccentBar", Vector2.zero, Vector2.zero,
            new Vector2(0f, 0f), new Vector2(0f, 1f), AccentTeal);
        bar.GetComponent<RectTransform>().offsetMin = new Vector2(10f, 14f);
        bar.GetComponent<RectTransform>().offsetMax = new Vector2(16f, -14f);

        messageText.transform.SetParent(messageBanner.transform, false);
        RectTransform rt = messageText.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(30f, 6f);
        rt.offsetMax = new Vector2(-30f, -6f);
        messageText.fontSize = 26f;
        messageText.fontStyle = FontStyles.Bold;
        messageText.color = AccentGold;
        messageText.alignment = TextAlignmentOptions.Center;
        messageText.textWrappingMode = TextWrappingModes.Normal;
        messageText.raycastTarget = false;

        messageBanner.SetActive(!string.IsNullOrWhiteSpace(messageText.text));
        if (messageShadow != null) messageShadow.SetActive(messageBanner.activeSelf);
    }

    void StyleHelpBar(RectTransform canvasRT, TMP_FontAsset font)
    {
        Transform helpTr = canvasRT.Find("HelpText");
        if (helpTr == null) return;
        TMP_Text help = helpTr.GetComponent<TMP_Text>();
        if (help == null) return;

        GameObject bar = CreateRoundedBox(canvasRT, "UI_HelpBar", new Vector2(0f, 44f), new Vector2(1500f, 48f),
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Color(0.02f, 0.06f, 0.11f, 0.78f), new Color(BorderSubtle.r, BorderSubtle.g, BorderSubtle.b, 0.35f), 1.2f);

        help.transform.SetParent(bar.transform, false);
        RectTransform rt = help.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(20f, 2f);
        rt.offsetMax = new Vector2(-20f, -2f);
        if (help.font == null && font != null) help.font = font;
        help.text =
            "<color=#FFC857><b>I / J / K / L</b></color> Piloter   <color=#3E6480>|</color>   " +
            "<color=#FFC857><b>Gâchette droite</b></color> Lancer la bouée   <color=#3E6480>|</color>   " +
            "<color=#FFC857><b>Rayon + G maintenu</b></color> Hisser / Déposer   <color=#3E6480>|</color>   " +
            "<color=#FFC857><b>R</b></color> Répéter la radio";
        help.fontSize = 21f;
        help.color = TextMuted;
        help.alignment = TextAlignmentOptions.Center;
        help.raycastTarget = false;
    }

    void StyleChoicePanel(GameObject panel, TMP_FontAsset font)
    {
        if (panel == null) return;

        RectTransform rt = panel.GetComponent<RectTransform>();
        SetRect(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(1060f, 540f));

        Image bg = panel.GetComponent<Image>();
        if (bg != null)
        {
            bg.sprite = cachedRoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = SurfacePanel;
        }
        CreateBorder(panel.transform, BorderSubtle, 2f);
        choiceShadow = CreateSiblingShadow(panel.transform, new Vector2(1082f, 562f));

        // Barre accent supérieure
        GameObject topBar = CreateFlatRect(panel.transform, "TopAccent", Vector2.zero, Vector2.zero,
            new Vector2(0f, 1f), new Vector2(1f, 1f), AccentTeal);
        topBar.GetComponent<RectTransform>().offsetMin = new Vector2(36f, -6f);
        topBar.GetComponent<RectTransform>().offsetMax = new Vector2(-36f, -1f);

        // En-tête du menu
        TMP_Text kicker = CreateLabel(panel.transform, "Kicker", "POSTE DE SECOURS MARITIME  •  CROSS", font, 17, FontStyles.Bold, AccentTeal, TextAlignmentOptions.Center);
        SetRect(kicker.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(960f, 28f));

        TMP_Text title = CreateLabel(panel.transform, "Title", "CHOISISSEZ VOTRE EMBARCATION", font, 36, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
        SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(960f, 48f));

        TMP_Text sub = CreateLabel(panel.transform, "Subtitle", "Sélectionnez le véhicule adapté à la distance et au nombre de victimes.", font, 21, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
        SetRect(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -106f), new Vector2(920f, 34f));

        // Cartes véhicules (réutilise les vrais Boutons de la scène pour conserver onClick!)
        Transform boatTr = panel.transform.Find("BtnBoat");
        if (boatTr != null)
        {
            StyleVehicleCard(boatTr.gameObject, new Vector2(-248f, -44f), AccentTeal, cachedBoatIcon,
                "PROCHE PLAGE", "Bateau de sauvetage",
                "Capacité : 1 victime\nIdéal pour une intervention rapide\nprès du rivage.", font);
            boatTr.SetAsLastSibling();
        }

        Transform jetTr = panel.transform.Find("BtnJetSki");
        if (jetTr != null)
        {
            StyleVehicleCard(jetTr.gameObject, new Vector2(248f, -44f), AccentOrange, cachedJetskiIcon,
                "HAUTE MER / AU LARGE", "Jet-ski de sauvetage",
                "Capacité : 3 victimes\nRapide et puissant pour secourir\nun équipage au large.", font);
            jetTr.SetAsLastSibling();
        }

        TMP_Text foot = CreateLabel(panel.transform, "FooterHint", "Visez une carte avec votre rayon puis appuyez sur la gâchette (ou clic souris)", font, 18, FontStyles.Italic, new Color(TextMuted.r, TextMuted.g, TextMuted.b, 0.85f), TextAlignmentOptions.Center);
        SetRect(foot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(920f, 30f));
    }

    void StyleVehicleCard(GameObject btnGO, Vector2 pos, Color accent, Sprite icon,
                          string badgeLabel, string titleText, string detailsText, TMP_FontAsset font)
    {
        RectTransform rt = btnGO.GetComponent<RectTransform>();
        SetRect(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(448f, 290f));

        Image bg = btnGO.GetComponent<Image>();
        if (bg != null)
        {
            bg.sprite = cachedRoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = SurfaceCard;
            bg.raycastTarget = true;
        }

        Button btn = btnGO.GetComponent<Button>();
        if (btn != null) btn.transition = Selectable.Transition.None;

        // Bordure colorée dynamique au survol
        GameObject borderGO = CreateBorder(btnGO.transform, new Color(accent.r, accent.g, accent.b, 0.55f), 2.2f);
        Image borderImg = borderGO.GetComponent<Image>();

        // Bandeau couleur en haut de la carte
        GameObject stripe = CreateFlatRect(btnGO.transform, "AccentStripe", Vector2.zero, Vector2.zero,
            new Vector2(0f, 1f), new Vector2(1f, 1f), accent);
        stripe.GetComponent<RectTransform>().offsetMin = new Vector2(20f, -8f);
        stripe.GetComponent<RectTransform>().offsetMax = new Vector2(-20f, -2f);

        // Badge catégorie
        GameObject badge = CreateRoundedBox(btnGO.transform, "Badge", new Vector2(0f, 108f), new Vector2(236f, 32f),
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(accent.r, accent.g, accent.b, 0.22f), accent, 1.4f);
        TMP_Text badgeTxt = CreateLabel(badge.transform, "Label", badgeLabel, font, 15, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
        badgeTxt.characterSpacing = 3f;

        // Pastille d'icône vectorielle
        GameObject iconBg = CreateIcon(btnGO.transform, "IconCircle", cachedCircleSprite, new Vector2(0f, 48f), new Vector2(72f, 72f), new Color(accent.r, accent.g, accent.b, 0.22f));
        CreateIcon(iconBg.transform, "IconGlyph", icon, Vector2.zero, new Vector2(50f, 50f), Color.white);

        // Réutilise le TMP_Text existant comme titre principal
        TMP_Text title = btnGO.GetComponentInChildren<TMP_Text>(true);
        if (title != null)
        {
            title.text = titleText;
            if (title.font == null && font != null) title.font = font;
            SetRect(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -18f), new Vector2(400f, 42f));
            title.fontSize = 29f;
            title.fontStyle = FontStyles.Bold;
            title.color = TextPrimary;
            title.alignment = TextAlignmentOptions.Center;
            title.raycastTarget = false;
        }

        // Description structurée
        TMP_Text desc = CreateLabel(btnGO.transform, "Details", detailsText, font, 19, FontStyles.Normal, TextMuted, TextAlignmentOptions.Center);
        SetRect(desc.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -84f), new Vector2(396f, 78f));
        desc.lineSpacing = 8f;

        // Animation de survol et clic
        MenuButtonFX fx = btnGO.GetComponent<MenuButtonFX>();
        if (fx == null) fx = btnGO.AddComponent<MenuButtonFX>();
        fx.Configure(bg, borderImg, SurfaceCard, SurfaceCardHov,
            new Color(accent.r, accent.g, accent.b, 0.55f), accent, 1.045f);
    }

    void StyleEndPanel(GameObject panel, TMP_Text endText, TMP_FontAsset font)
    {
        if (panel == null) return;

        RectTransform rt = panel.GetComponent<RectTransform>();
        SetRect(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(880f, 520f));

        Image bg = panel.GetComponent<Image>();
        if (bg != null)
        {
            bg.sprite = cachedRoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = SurfacePanel;
        }
        CreateBorder(panel.transform, new Color(AccentGreen.r, AccentGreen.g, AccentGreen.b, 0.65f), 2.2f);
        endShadow = CreateSiblingShadow(panel.transform, new Vector2(902f, 542f));

        GameObject topBar = CreateFlatRect(panel.transform, "TopAccent", Vector2.zero, Vector2.zero,
            new Vector2(0f, 1f), new Vector2(1f, 1f), AccentGreen);
        topBar.GetComponent<RectTransform>().offsetMin = new Vector2(36f, -6f);
        topBar.GetComponent<RectTransform>().offsetMax = new Vector2(-36f, -1f);

        GameObject checkBg = CreateIcon(panel.transform, "CheckCircle", cachedCircleSprite, new Vector2(0f, 192f), new Vector2(72f, 72f), new Color(AccentGreen.r, AccentGreen.g, AccentGreen.b, 0.24f));
        CreateIcon(checkBg.transform, "CheckGlyph", cachedCheckIcon, Vector2.zero, new Vector2(44f, 44f), AccentGreen);

        TMP_Text kicker = CreateLabel(panel.transform, "Kicker", "INTERVENTION TERMINÉE", font, 18, FontStyles.Bold, AccentGreen, TextAlignmentOptions.Center);
        SetRect(kicker.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 124f), new Vector2(720f, 30f));
        kicker.characterSpacing = 4f;

        // Encadré interne sobre pour les résultats dynamiques (EndText)
        GameObject statsBox = CreateRoundedBox(panel.transform, "StatsBox", new Vector2(0f, 0f), new Vector2(680f, 200f),
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), SurfaceInset, BorderSubtle, 1.5f);

        if (endText != null)
        {
            endText.transform.SetParent(statsBox.transform, false);
            RectTransform ert = endText.rectTransform;
            ert.anchorMin = Vector2.zero;
            ert.anchorMax = Vector2.one;
            ert.offsetMin = new Vector2(28f, 16f);
            ert.offsetMax = new Vector2(-28f, -16f);
            endText.fontSize = 30f;
            endText.lineSpacing = 14f;
            endText.fontStyle = FontStyles.Bold;
            endText.color = TextPrimary;
            endText.alignment = TextAlignmentOptions.Center;
            endText.raycastTarget = false;
        }

        // Bouton Rejouer (conserve le vrai onClick -> Restart(0)!)
        Transform replayTr = panel.transform.Find("BtnReplay");
        if (replayTr != null)
        {
            GameObject rGO = replayTr.gameObject;
            rGO.SetActive(true);
            rGO.layer = panel.layer;
            SetRect(rGO.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -172f), new Vector2(430f, 92f));

            Image rBg = rGO.GetComponent<Image>();
            if (rBg != null)
            {
                rBg.sprite = cachedRoundedSprite;
                rBg.type = Image.Type.Sliced;
                rBg.color = AccentGreen;
                rBg.raycastTarget = true;
                rBg.raycastPadding = new Vector4(-18f, -14f, -18f, -14f);
            }
            Button rBtn = rGO.GetComponent<Button>();
            if (rBtn != null)
            {
                rBtn.interactable = true;
                rBtn.transition = Selectable.Transition.None;
            }

            GameObject rBorder = CreateBorder(rGO.transform, new Color(1f, 1f, 1f, 0.28f), 1.5f);

            TMP_Text rTxt = rGO.GetComponentInChildren<TMP_Text>(true);
            if (rTxt != null)
            {
                rTxt.text = "REJOUER";
                rTxt.fontSize = 30f;
                rTxt.fontStyle = FontStyles.Bold;
                rTxt.characterSpacing = 3f;
                rTxt.color = Color.white;
                rTxt.alignment = TextAlignmentOptions.Center;
                rTxt.raycastTarget = false;
            }

            rGO.transform.SetAsLastSibling();

            MenuButtonFX fx = rGO.GetComponent<MenuButtonFX>();
            if (fx == null) fx = rGO.AddComponent<MenuButtonFX>();
            fx.Configure(rBg, rBorder.GetComponent<Image>(), AccentGreen, AccentGreenHov,
                new Color(1f, 1f, 1f, 0.28f), Color.white, 1.05f);
        }
    }

    static TMP_FontAsset FindBaseFont(GameManager gm)
    {
        if (gm.alertText != null && gm.alertText.font != null) return gm.alertText.font;
        if (gm.messageText != null && gm.messageText.font != null) return gm.messageText.font;
        if (gm.endText != null && gm.endText.font != null) return gm.endText.font;
        return TMP_Settings.defaultFontAsset;
    }

    static GameObject CreateRoundedBox(Transform parent, string name, Vector2 pos, Vector2 size,
                                       Vector2 anchorMin, Vector2 anchorMax, Color fill, Color borderColor, float borderWidth)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        SetRect(go.GetComponent<RectTransform>(), anchorMin, anchorMax, new Vector2(0.5f, 0.5f), pos, size);
        Image img = go.GetComponent<Image>();
        img.sprite = cachedRoundedSprite;
        img.type = Image.Type.Sliced;
        img.color = fill;
        img.raycastTarget = false;
        if (borderWidth > 0f)
            CreateBorder(go.transform, borderColor, borderWidth);
        return go;
    }

    static GameObject CreateBorder(Transform parent, Color color, float width)
    {
        GameObject border = new GameObject("Border", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        border.transform.SetParent(parent, false);
        border.transform.SetAsLastSibling();
        RectTransform rt = border.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Image img = border.GetComponent<Image>();
        img.sprite = cachedRoundedBorderSprite;
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        img.pixelsPerUnitMultiplier = Mathf.Clamp(2.2f / Mathf.Max(0.8f, width), 0.7f, 2.2f);
        return border;
    }

    static GameObject CreateSiblingShadow(Transform target, Vector2 shadowSize)
    {
        RectTransform trt = target.GetComponent<RectTransform>();
        GameObject shadow = new GameObject(target.name + "_Shadow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        shadow.transform.SetParent(target.parent, false);
        shadow.transform.SetSiblingIndex(target.GetSiblingIndex());
        SetRect(shadow.GetComponent<RectTransform>(), trt.anchorMin, trt.anchorMax, trt.pivot,
            trt.anchoredPosition + new Vector2(0f, -10f), shadowSize);
        Image img = shadow.GetComponent<Image>();
        img.sprite = cachedRoundedSprite;
        img.type = Image.Type.Sliced;
        img.color = ShadowColor;
        img.raycastTarget = false;
        shadow.SetActive(target.gameObject.activeSelf);
        return shadow;
    }

    static GameObject CreateFlatRect(Transform parent, string name, Vector2 pos, Vector2 size,
                                     Vector2 anchorMin, Vector2 anchorMax, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        SetRect(go.GetComponent<RectTransform>(), anchorMin, anchorMax, new Vector2(0.5f, 0.5f), pos, size);
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return go;
    }

    static GameObject CreateIcon(Transform parent, string name, Sprite sprite, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        SetRect(go.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.preserveAspect = true;
        img.raycastTarget = false;
        return go;
    }

    static TMP_Text CreateLabel(Transform parent, string name, string text, TMP_FontAsset font,
                                float size, FontStyles style, Color color, TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = align;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        return tmp;
    }

    static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static Sprite cachedRoundedBorderSprite;

    static void EnsureSprites()
    {
        if (cachedRoundedSprite == null)
            cachedRoundedSprite = MakeRoundedSprite(64, 18f, fill: true, stroke: 0f);
        if (cachedRoundedBorderSprite == null)
            cachedRoundedBorderSprite = MakeRoundedSprite(64, 18f, fill: false, stroke: 2.6f);
        if (cachedCircleSprite == null)
            cachedCircleSprite = MakeCircleSprite(64);
        if (cachedBoatIcon == null)
            cachedBoatIcon = MakeBoatIcon(96);
        if (cachedJetskiIcon == null)
            cachedJetskiIcon = MakeJetskiIcon(96);
        if (cachedCheckIcon == null)
            cachedCheckIcon = MakeCheckIcon(96);
    }

    static Sprite MakeRoundedSprite(int sz, float radius, bool fill, float stroke)
    {
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = sz * 0.5f;
        float b = half - radius - 1f;

        for (int y = 0; y < sz; y++)
        {
            float py = Mathf.Abs(y + 0.5f - half) - b;
            for (int x = 0; x < sz; x++)
            {
                float px = Mathf.Abs(x + 0.5f - half) - b;
                float qx = Mathf.Max(px, 0f);
                float qy = Mathf.Max(py, 0f);
                float dist = Mathf.Sqrt(qx * qx + qy * qy) + Mathf.Min(Mathf.Max(px, py), 0f) - radius;

                float a;
                if (fill)
                {
                    a = Mathf.Clamp01(0.5f - dist);
                }
                else
                {
                    float outer = Mathf.Clamp01(0.5f - dist);
                    float inner = Mathf.Clamp01(0.5f - (dist + stroke));
                    a = Mathf.Clamp01(outer - inner);
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        int pad = Mathf.RoundToInt(radius + 2f);
        return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(pad, pad, pad, pad));
    }

    static Sprite MakeCircleSprite(int sz)
    {
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        float c = sz * 0.5f;
        float r = c - 1.5f;
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(c, c));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(r - d + 0.5f)));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
    }

    static Sprite MakeBoatIcon(int sz)
    {
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        for (int y = 0; y < sz; y++)
        {
            float ny = (y + 0.5f) / sz;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x + 0.5f) / sz;
                float a = 0f;
                // Coque profilée du bateau
                if (ny >= 0.30f && ny <= 0.48f)
                {
                    float t = (ny - 0.30f) / 0.18f;
                    float left = 0.18f - t * 0.04f;
                    float right = 0.72f + t * 0.16f;
                    if (nx >= left && nx <= right) a = 1f;
                }
                // Cabine de sauvetage
                if (nx >= 0.28f && nx <= 0.58f && ny >= 0.48f && ny <= 0.67f) a = 1f;
                // Fenêtre de cabine découpée
                if (nx >= 0.42f && nx <= 0.54f && ny >= 0.54f && ny <= 0.63f) a = 0f;
                // Mât / gyrophare
                if (nx >= 0.40f && nx <= 0.44f && ny >= 0.67f && ny <= 0.78f) a = 1f;
                // Vague stylisée en dessous
                float waveY = 0.21f + 0.025f * Mathf.Sin((nx - 0.12f) * Mathf.PI * 5f);
                if (nx >= 0.12f && nx <= 0.88f && Mathf.Abs(ny - waveY) <= 0.022f) a = 1f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
    }

    static Sprite MakeJetskiIcon(int sz)
    {
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        for (int y = 0; y < sz; y++)
        {
            float ny = (y + 0.5f) / sz;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x + 0.5f) / sz;
                float a = 0f;
                // Carène rapide effilée vers la droite
                if (ny >= 0.30f && ny <= 0.46f)
                {
                    float t = (ny - 0.30f) / 0.16f;
                    float left = 0.16f + (1f - t) * 0.06f;
                    float right = 0.66f + t * 0.22f;
                    if (nx >= left && nx <= right) a = 1f;
                }
                // Selle & carénage avant incliné
                if (ny >= 0.46f && ny <= 0.58f && nx >= 0.26f && nx <= 0.68f - (ny - 0.46f) * 0.45f) a = 1f;
                // Guidon / pare-brise sport
                float dx = nx - 0.58f;
                float dy = ny - 0.58f;
                if (dy >= 0f && dy <= 0.14f && Mathf.Abs(dx + dy * 0.6f) <= 0.035f) a = 1f;
                // Gerbe d'écume arrière (speed lines)
                if (nx >= 0.10f && nx <= 0.26f && Mathf.Abs(ny - (0.30f + (0.26f - nx) * 0.45f)) <= 0.022f) a = 1f;
                if (nx >= 0.08f && nx <= 0.22f && Mathf.Abs(ny - 0.24f) <= 0.018f) a = 1f;
                // Ligne d'eau
                float waveY = 0.21f + 0.022f * Mathf.Sin((nx - 0.12f) * Mathf.PI * 5f);
                if (nx >= 0.12f && nx <= 0.88f && Mathf.Abs(ny - waveY) <= 0.022f) a = 1f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
    }

    static Sprite MakeCheckIcon(int sz)
    {
        Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Vector2 p0 = new Vector2(0.22f, 0.50f);
        Vector2 p1 = new Vector2(0.42f, 0.30f);
        Vector2 p2 = new Vector2(0.78f, 0.68f);
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / sz, (y + 0.5f) / sz);
                float d = Mathf.Min(DistToSegment(p, p0, p1), DistToSegment(p, p1, p2));
                float a = Mathf.Clamp01((0.068f - d) * sz * 0.9f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
    }

    static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }
}

// Animation fluide de survol et de clic sur les cartes/boutons du menu VR.
public class MenuButtonFX : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    Image bg;
    Image border;
    Button button;
    Color normalBg;
    Color hoverBg;
    Color normalBorder;
    Color hoverBorder;
    float hoverScale = 1.04f;

    bool hovered;
    bool pressed;
    float lastInvokeTime = -10f;
    Vector3 baseScale = Vector3.one;

    public void Configure(Image background, Image borderImg, Color bgNormal, Color bgHover,
                          Color borderNormal, Color borderHover, float scaleOnHover)
    {
        bg = background;
        border = borderImg;
        button = GetComponent<Button>();
        normalBg = bgNormal;
        hoverBg = bgHover;
        normalBorder = borderNormal;
        hoverBorder = borderHover;
        hoverScale = scaleOnHover;
        baseScale = transform.localScale;
    }

    void OnEnable()
    {
        hovered = false;
        pressed = false;
        transform.localScale = baseScale;
        if (bg != null) bg.color = normalBg;
        if (border != null) border.color = normalBorder;
    }

    void Update()
    {
        float targetScale = pressed ? 0.97f : (hovered ? hoverScale : 1f);
        transform.localScale = Vector3.Lerp(transform.localScale, baseScale * targetScale, Time.unscaledDeltaTime * 14f);

        if (bg != null)
            bg.color = Color.Lerp(bg.color, hovered ? hoverBg : normalBg, Time.unscaledDeltaTime * 12f);
        if (border != null)
            border.color = Color.Lerp(border.color, hovered ? hoverBorder : normalBorder, Time.unscaledDeltaTime * 12f);

        // Permet aussi de valider le bouton visé par le rayon XR avec le grip (touche G)
        if (hovered && button != null && button.interactable
            && VRControls.Instance != null && VRControls.Instance.PullPressed
            && Time.unscaledTime - lastInvokeTime > 0.35f)
        {
            lastInvokeTime = Time.unscaledTime;
            button.onClick.Invoke();
        }
    }

    public void OnPointerEnter(PointerEventData eventData) { hovered = true; }
    public void OnPointerExit(PointerEventData eventData) { hovered = false; pressed = false; }
    public void OnPointerDown(PointerEventData eventData) { pressed = true; }
    public void OnPointerUp(PointerEventData eventData) { pressed = false; }
}
