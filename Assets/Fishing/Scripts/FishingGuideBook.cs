using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Interactive 3D nautical logbook ("Carnet de l'Explorateur") for Fishing_Prototype.
/// Supports VR ray interaction (TrackedDeviceGraphicRaycaster) and mouse clicks.
/// </summary>
[DisallowMultipleComponent]
public class FishingGuideBook : MonoBehaviour
{
    private const int TotalPages = 4;
    private const int HarpoonPageIndex = 1;

    private static readonly string[] PageIndicatorLabels =
    {
        "1 / 4",
        "2 / 4",
        "3 / 4",
        "4 / 4"
    };

    private static readonly string[] DefaultPageTitles =
    {
        "Carnet de l'Explorateur",
        "Lancer le harpon",
        "Récupérer & Ranger",
        "Commandes & Conseils"
    };

    private static readonly string[] DefaultPageBodies =
    {
        "Explore le récif marin depuis ton bateau, observe les espèces aquatiques qui t'entourent et pratique une pêche responsable avec ton harpon.",
        "1. Vise un poisson avec la manette droite.\n2. Appuie sur la gâchette (Trigger) pour tirer.\n3. Si tu rates, le fil ramène automatiquement le harpon.",
        "Vise un poisson attrapé, maintiens Trigger ou Grip pour le saisir, puis relâche pour le déposer sur le bateau.",
        "• Trigger droit : tirer le harpon / saisir un poisson.\n• Grip droit : saisir un poisson attrapé.\n• Retour auto : si tu rates ou dépasses la portée max.\n• Vue libre : observe l'océan et le récif à 360°."
    };

    private const string ObjectivePendingText = "Objectif : Effectue ton premier lancer";
    private const string ObjectiveCompleteText = "✓ Harpon testé !";

    [Header("Behavior")]
    [Tooltip("If true, the book starts open at scene launch.")]
    [SerializeField] private bool startOpen = false;
    [Tooltip("Open scale of the 3D book root transform.")]
    [SerializeField] private Vector3 bookOpenScale = Vector3.one;
    [Tooltip("Duration in seconds of the open/close animation.")]
    [SerializeField, Range(0.08f, 1.0f)] private float animationDuration = 0.28f;
    [Tooltip("Subtle X tilt (degrees) applied while opening/closing.")]
    [SerializeField, Range(0f, 35f)] private float openCloseTiltDegrees = 14f;
    [Tooltip("Subtle vertical bobbing on the floating toggle button.")]
    [SerializeField] private bool animateToggleIconBob = true;
    [SerializeField, Range(0f, 0.03f)] private float toggleBobAmplitude = 0.008f;
    [SerializeField, Range(0.2f, 4f)] private float toggleBobSpeed = 1.6f;

    [Header("Placement Reference (Optional)")]
    [Tooltip("Book visual root that scales and tilts during open/close.")]
    [SerializeField] private GameObject bookVisualRoot;
    [Tooltip("Floating toggle button root kept reachable even when the book is closed.")]
    [SerializeField] private Transform toggleIconRoot;
    [Tooltip("Local offset used by the Editor builder when placing the book.")]
    [SerializeField] private Vector3 recommendedBookLocalOffset = new Vector3(0f, -0.05f, 1.05f);
    [Tooltip("Local offset used by the Editor builder when placing the toggle icon.")]
    [SerializeField] private Vector3 recommendedToggleLocalOffset = new Vector3(-0.38f, -0.14f, 0.72f);

    [Header("Illustrations (Sprites)")]
    [Tooltip("Icon displayed on the floating GuideBookToggleIcon button.")]
    [SerializeField] private Sprite toggleButtonSprite;
    [Tooltip("Illustration for Page 1: Carnet de l'Explorateur.")]
    [SerializeField] private Sprite page1MissionSprite;
    [Tooltip("Illustration for Page 2: Lancer le harpon.")]
    [SerializeField] private Sprite page2HarpoonSprite;
    [Tooltip("Illustration for Page 3: Récupérer & Ranger.")]
    [SerializeField] private Sprite page3CatchStoreSprite;
    [Tooltip("Illustration for Page 4: Commandes & Conseils.")]
    [SerializeField] private Sprite page4ControlsSprite;

    [Header("UI References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text bodyText;
    [SerializeField] private TMP_Text pageIndicatorText;
    [SerializeField] private Image illustrationImage;
    [SerializeField] private Image toggleIconImage;

    [Header("Page 2 Objective Badge")]
    [SerializeField] private GameObject objectiveBadgeRoot;
    [SerializeField] private Image objectiveBadgeBackground;
    [SerializeField] private TMP_Text objectiveBadgeText;
    [SerializeField] private Color objectivePendingBgColor = new Color(0.11f, 0.25f, 0.36f, 0.96f);
    [SerializeField] private Color objectivePendingTextColor = new Color(0.96f, 0.82f, 0.45f, 1f);
    [SerializeField] private Color objectiveCompleteBgColor = new Color(0.14f, 0.46f, 0.29f, 0.98f);
    [SerializeField] private Color objectiveCompleteTextColor = new Color(0.91f, 1f, 0.93f, 1f);

    [Header("Navigation Buttons")]
    [SerializeField] private Button toggleButton;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private Button closeButton;

    [Header("Quick Toggle Shortcuts")]
    [Tooltip("Allows toggling the guide with the right VR controller Secondary Button (B on Quest).")]
    [SerializeField] private bool enableRightControllerToggle = true;
    [Tooltip("Also allow the right VR controller Primary Button (A on Quest) to toggle the guide.")]
    [SerializeField] private bool alsoAllowRightPrimaryButton = false;
    [Tooltip("Allows quick editor testing with keyboard shortcuts (F = Open/Close, F1 = Previous, F2 = Next, F3 = Close — zero conflict with XR Device Simulator).")]
    [SerializeField] private bool enableKeyboardToggle = true;
    [SerializeField] private Key keyboardToggleKey = Key.F;
    [SerializeField] private Key keyboardPreviousKey = Key.F1;
    [SerializeField] private Key keyboardNextKey = Key.F2;
    [SerializeField] private Key keyboardCloseKey = Key.F3;
    [Tooltip("At runtime, automatically upgrades EventSystem from InputSystemUIInputModule to XRUIInputModule so VR laser + Trigger clicks work immediately.")]
    [SerializeField] private bool autoUpgradeEventSystemForXR = true;

    [Header("Runtime State (Debug)")]
    [SerializeField] private bool harpoonLaunched;

    private int currentPageIndex;
    private bool isOpen;
    private bool listenersRegistered;
    private Coroutine transitionCoroutine;

    private InputAction rightControllerToggleAction;

    private Quaternion bookBaseLocalRotation = Quaternion.identity;
    private Vector3 toggleIconBaseLocalPosition;
    private bool toggleBaseCaptured;

    public bool IsOpen => isOpen;
    public bool HasLaunchedHarpoon => harpoonLaunched;
    public int CurrentPageIndex => currentPageIndex;
    public Vector3 RecommendedBookLocalOffset => recommendedBookLocalOffset;
    public Vector3 RecommendedToggleLocalOffset => recommendedToggleLocalOffset;

    private void Awake()
    {
        if (bookVisualRoot != null)
        {
            bookBaseLocalRotation = bookVisualRoot.transform.localRotation;
            if (bookOpenScale.sqrMagnitude < 0.0001f)
                bookOpenScale = Vector3.one;
        }

        if (toggleIconRoot != null)
        {
            toggleIconBaseLocalPosition = toggleIconRoot.localPosition;
            toggleBaseCaptured = true;
        }

        ApplyToggleSprite();
        ApplyBookFontSizes();
        EnsureXrUiInputModuleAtRuntime();
        RegisterButtonListeners();
        SetupToggleInputActions();
        ApplyPageContent(currentPageIndex);
        ApplyObjectiveBadgeState();

        SetOpenImmediate(startOpen);
    }

    private void OnEnable()
    {
        RegisterButtonListeners();
        EnableToggleInputActions();
    }

    private void OnDisable()
    {
        DisableToggleInputActions();
        if (transitionCoroutine != null)
        {
            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }
    }

    private void OnDestroy()
    {
        UnregisterButtonListeners();
        DisposeToggleInputActions();
    }

    private void Update()
    {
        // Strictly zero allocations per frame.
        if (enableRightControllerToggle && rightControllerToggleAction != null && rightControllerToggleAction.WasPressedThisFrame())
        {
            ToggleBook();
        }
        else if (enableKeyboardToggle && Keyboard.current != null)
        {
            if (keyboardToggleKey != Key.None && Keyboard.current[keyboardToggleKey].wasPressedThisFrame)
            {
                ToggleBook();
            }
            else if (isOpen)
            {
                if (keyboardPreviousKey != Key.None && Keyboard.current[keyboardPreviousKey].wasPressedThisFrame)
                    PreviousPage();
                else if (keyboardNextKey != Key.None && Keyboard.current[keyboardNextKey].wasPressedThisFrame)
                    NextPage();
                else if ((keyboardCloseKey != Key.None && Keyboard.current[keyboardCloseKey].wasPressedThisFrame) ||
                         Keyboard.current[Key.Backspace].wasPressedThisFrame)
                    CloseBook();
            }
        }

        if (!animateToggleIconBob || !toggleBaseCaptured || toggleIconRoot == null)
            return;

        float offsetY = Mathf.Sin(Time.unscaledTime * toggleBobSpeed) * toggleBobAmplitude;
        Vector3 pos = toggleIconBaseLocalPosition;
        pos.y += offsetY;
        toggleIconRoot.localPosition = pos;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (!Application.isPlaying)
        {
            ApplyToggleSprite();
            ApplyPageContent(Mathf.Clamp(currentPageIndex, 0, TotalPages - 1));
            ApplyObjectiveBadgeState();
        }
    }
#endif

    /// <summary>Opens the 3D nautical logbook with a smooth scale and tilt animation.</summary>
    public void OpenBook()
    {
        if (isOpen && transitionCoroutine == null && bookVisualRoot != null && bookVisualRoot.activeSelf)
            return;

        isOpen = true;
        ApplyPageContent(currentPageIndex);
        ApplyObjectiveBadgeState();
        StartBookTransition(true);
    }

    /// <summary>Closes the 3D nautical logbook with a smooth scale and tilt animation.</summary>
    public void CloseBook()
    {
        if (!isOpen && transitionCoroutine == null && (bookVisualRoot == null || !bookVisualRoot.activeSelf))
            return;

        isOpen = false;
        StartBookTransition(false);
    }

    /// <summary>Toggles the book between open and closed states.</summary>
    public void ToggleBook()
    {
        if (isOpen)
            CloseBook();
        else
            OpenBook();
    }

    /// <summary>Navigates to the next guide page if available.</summary>
    public void NextPage()
    {
        if (currentPageIndex >= TotalPages - 1)
            return;

        currentPageIndex++;
        ApplyPageContent(currentPageIndex);
        ApplyObjectiveBadgeState();
    }

    /// <summary>Navigates to the previous guide page if available.</summary>
    public void PreviousPage()
    {
        if (currentPageIndex <= 0)
            return;

        currentPageIndex--;
        ApplyPageContent(currentPageIndex);
        ApplyObjectiveBadgeState();
    }

    /// <summary>Jumps directly to a specific page index (0 to 3).</summary>
    public void GoToPage(int pageIndex)
    {
        int clamped = Mathf.Clamp(pageIndex, 0, TotalPages - 1);
        if (clamped == currentPageIndex && titleText != null && titleText.text == DefaultPageTitles[clamped])
            return;

        currentPageIndex = clamped;
        ApplyPageContent(currentPageIndex);
        ApplyObjectiveBadgeState();
    }

    /// <summary>
    /// Marks the first harpoon launch objective on Page 2 as completed.
    /// Guarded by a boolean so repeated calls are safe no-ops.
    /// </summary>
    public void NotifyHarpoonLaunched()
    {
        if (harpoonLaunched)
            return;

        harpoonLaunched = true;
        ApplyObjectiveBadgeState();
    }

    /// <summary>Resets the Page 2 harpoon objective status back to pending.</summary>
    [ContextMenu("Reset Harpoon Objective")]
    public void ResetObjective()
    {
        harpoonLaunched = false;
        ApplyObjectiveBadgeState();
    }

    /// <summary>Assigns all page and button sprites (used by the Editor builder).</summary>
    public void ConfigureSprites(
        Sprite toggleSprite,
        Sprite page1Sprite,
        Sprite page2Sprite,
        Sprite page3Sprite,
        Sprite page4Sprite)
    {
        toggleButtonSprite = toggleSprite;
        page1MissionSprite = page1Sprite;
        page2HarpoonSprite = page2Sprite;
        page3CatchStoreSprite = page3Sprite;
        page4ControlsSprite = page4Sprite;

        ApplyToggleSprite();
        ApplyPageContent(currentPageIndex);
    }

    /// <summary>Assigns scene/prefab hierarchy references (used by the Editor builder).</summary>
    public void ConfigureReferences(
        GameObject visualRoot,
        Transform iconRoot,
        TMP_Text title,
        TMP_Text body,
        TMP_Text indicator,
        Image illustration,
        Image iconImage,
        GameObject badgeRoot,
        Image badgeBg,
        TMP_Text badgeText,
        Button toggleBtn,
        Button prevBtn,
        Button nextBtn,
        Button closeBtn,
        bool openAtStart,
        Vector3 targetOpenScale)
    {
        bookVisualRoot = visualRoot;
        toggleIconRoot = iconRoot;
        titleText = title;
        bodyText = body;
        pageIndicatorText = indicator;
        illustrationImage = illustration;
        toggleIconImage = iconImage;
        objectiveBadgeRoot = badgeRoot;
        objectiveBadgeBackground = badgeBg;
        objectiveBadgeText = badgeText;
        toggleButton = toggleBtn;
        previousButton = prevBtn;
        nextButton = nextBtn;
        closeButton = closeBtn;
        startOpen = openAtStart;
        bookOpenScale = targetOpenScale;

        if (bookVisualRoot != null)
            bookBaseLocalRotation = bookVisualRoot.transform.localRotation;

        if (toggleIconRoot != null)
        {
            toggleIconBaseLocalPosition = toggleIconRoot.localPosition;
            toggleBaseCaptured = true;
        }
    }

    private void RegisterButtonListeners()
    {
        if (listenersRegistered)
            return;

        listenersRegistered = true;

        if (toggleButton != null)
            toggleButton.onClick.AddListener(ToggleBook);
        if (previousButton != null)
            previousButton.onClick.AddListener(PreviousPage);
        if (nextButton != null)
            nextButton.onClick.AddListener(NextPage);
        if (closeButton != null)
            closeButton.onClick.AddListener(CloseBook);
    }

    private void UnregisterButtonListeners()
    {
        if (!listenersRegistered)
            return;

        listenersRegistered = false;

        if (toggleButton != null)
            toggleButton.onClick.RemoveListener(ToggleBook);
        if (previousButton != null)
            previousButton.onClick.RemoveListener(PreviousPage);
        if (nextButton != null)
            nextButton.onClick.RemoveListener(NextPage);
        if (closeButton != null)
            closeButton.onClick.RemoveListener(CloseBook);
    }

    private void EnsureXrUiInputModuleAtRuntime()
    {
        if (!autoUpgradeEventSystemForXR)
            return;

        EventSystem es = EventSystem.current != null
            ? EventSystem.current
            : Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);

        if (es == null)
            return;

        bool changed = false;
        XRUIInputModule xrModule = es.GetComponent<XRUIInputModule>();
        if (xrModule == null)
        {
            InputSystemUIInputModule legacyModule = es.GetComponent<InputSystemUIInputModule>();
            if (legacyModule != null)
            {
                legacyModule.enabled = false;
                Destroy(legacyModule);
            }

            xrModule = es.gameObject.AddComponent<XRUIInputModule>();
            xrModule.enableXRInput = true;
            xrModule.enableMouseInput = true;
            xrModule.enableBuiltinActionsAsFallback = true;
            changed = true;
        }
        else if (!xrModule.enabled)
        {
            xrModule.enabled = true;
            changed = true;
        }

        // Avoid double-firing clicks when both GraphicRaycaster and TrackedDeviceGraphicRaycaster are present.
        GraphicRaycaster[] redundantRaycasters = GetComponentsInChildren<GraphicRaycaster>(true);
        foreach (GraphicRaycaster raycaster in redundantRaycasters)
        {
            if (raycaster != null && raycaster.GetComponent<TrackedDeviceGraphicRaycaster>() != null)
            {
                raycaster.enabled = false;
            }
        }

        if (changed)
            es.UpdateModules();
    }

    private void SetupToggleInputActions()
    {
        if (rightControllerToggleAction == null)
        {
            rightControllerToggleAction = new InputAction("GuideBookRightToggle", InputActionType.Button);
            rightControllerToggleAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");
            if (alsoAllowRightPrimaryButton)
                rightControllerToggleAction.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
        }

        EnableToggleInputActions();
    }

    private void EnableToggleInputActions()
    {
        if (enableRightControllerToggle && rightControllerToggleAction != null && !rightControllerToggleAction.enabled)
            rightControllerToggleAction.Enable();
    }

    private void DisableToggleInputActions()
    {
        if (rightControllerToggleAction != null && rightControllerToggleAction.enabled)
            rightControllerToggleAction.Disable();
    }

    private void DisposeToggleInputActions()
    {
        if (rightControllerToggleAction != null)
        {
            rightControllerToggleAction.Dispose();
            rightControllerToggleAction = null;
        }
    }

    private void SetOpenImmediate(bool open)
    {
        isOpen = open;
        if (transitionCoroutine != null)
        {
            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }

        if (bookVisualRoot == null)
            return;

        Transform rootTransform = bookVisualRoot.transform;
        if (open)
        {
            bookVisualRoot.SetActive(true);
            rootTransform.localScale = bookOpenScale;
            rootTransform.localRotation = bookBaseLocalRotation;
        }
        else
        {
            rootTransform.localScale = Vector3.zero;
            rootTransform.localRotation = bookBaseLocalRotation * Quaternion.Euler(openCloseTiltDegrees, 0f, 0f);
            bookVisualRoot.SetActive(false);
        }
    }

    private void StartBookTransition(bool opening)
    {
        if (bookVisualRoot == null)
            return;

        if (transitionCoroutine != null)
        {
            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }

        transitionCoroutine = StartCoroutine(AnimateBookCoroutine(opening));
    }

    private IEnumerator AnimateBookCoroutine(bool opening)
    {
        Transform rootTransform = bookVisualRoot.transform;
        if (opening)
            bookVisualRoot.SetActive(true);

        Vector3 startScale = rootTransform.localScale;
        Vector3 targetScale = opening ? bookOpenScale : Vector3.zero;

        Quaternion closedRotation = bookBaseLocalRotation * Quaternion.Euler(openCloseTiltDegrees, 0f, 0f);
        Quaternion startRotation = rootTransform.localRotation;
        Quaternion targetRotation = opening ? bookBaseLocalRotation : closedRotation;

        float duration = Mathf.Max(0.05f, animationDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            // Smooth ease-out with gentle overshoot on open; smooth ease-in on close.
            float scaleT;
            if (opening)
            {
                const float c1 = 1.15f;
                const float c3 = c1 + 1f;
                float u = t - 1f;
                scaleT = 1f + c3 * u * u * u + c1 * u * u;
            }
            else
            {
                scaleT = 1f - (1f - t) * (1f - t);
            }

            float rotT = t * t * (3f - 2f * t);

            rootTransform.localScale = Vector3.LerpUnclamped(startScale, targetScale, scaleT);
            rootTransform.localRotation = Quaternion.SlerpUnclamped(startRotation, targetRotation, rotT);

            yield return null;
        }

        rootTransform.localScale = targetScale;
        rootTransform.localRotation = targetRotation;

        if (!opening)
            bookVisualRoot.SetActive(false);

        transitionCoroutine = null;
    }

    private void ApplyBookFontSizes()
    {
        if (titleText != null)
            titleText.fontSize = 44f;

        if (bodyText != null)
        {
            bodyText.fontSize = 31f;
            bodyText.lineSpacing = 10f;
        }

        if (objectiveBadgeText != null)
            objectiveBadgeText.fontSize = 27f;

        if (pageIndicatorText != null)
            pageIndicatorText.fontSize = 30f;

        ApplyButtonLabelFontSize(previousButton, 26f);
        ApplyButtonLabelFontSize(nextButton, 26f);
        ApplyButtonLabelFontSize(closeButton, 26f);
    }

    private static void ApplyButtonLabelFontSize(Button button, float size)
    {
        if (button == null)
            return;

        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
            label.fontSize = size;
    }

    private void ApplyToggleSprite()
    {
        if (toggleIconImage == null)
            return;

        toggleIconImage.sprite = toggleButtonSprite;
        toggleIconImage.enabled = toggleButtonSprite != null;
    }

    private void ApplyPageContent(int pageIndex)
    {
        int clamped = Mathf.Clamp(pageIndex, 0, TotalPages - 1);

        if (titleText != null)
            titleText.text = DefaultPageTitles[clamped];

        if (bodyText != null)
            bodyText.text = DefaultPageBodies[clamped];

        if (pageIndicatorText != null)
            pageIndicatorText.text = PageIndicatorLabels[clamped];

        if (illustrationImage != null)
        {
            Sprite pageSprite = GetSpriteForPage(clamped);
            illustrationImage.sprite = pageSprite;
            illustrationImage.preserveAspect = true;
            illustrationImage.enabled = pageSprite != null;
        }

        if (previousButton != null)
            previousButton.interactable = clamped > 0;

        if (nextButton != null)
            nextButton.interactable = clamped < TotalPages - 1;
    }

    private void ApplyObjectiveBadgeState()
    {
        bool showBadge = currentPageIndex == HarpoonPageIndex;
        if (objectiveBadgeRoot != null)
            objectiveBadgeRoot.SetActive(showBadge);

        if (!showBadge)
            return;

        if (objectiveBadgeBackground != null)
            objectiveBadgeBackground.color = harpoonLaunched ? objectiveCompleteBgColor : objectivePendingBgColor;

        if (objectiveBadgeText != null)
        {
            objectiveBadgeText.text = harpoonLaunched ? ObjectiveCompleteText : ObjectivePendingText;
            objectiveBadgeText.color = harpoonLaunched ? objectiveCompleteTextColor : objectivePendingTextColor;
        }
    }

    private Sprite GetSpriteForPage(int pageIndex)
    {
        switch (pageIndex)
        {
            case 0: return page1MissionSprite;
            case 1: return page2HarpoonSprite;
            case 2: return page3CatchStoreSprite;
            case 3: return page4ControlsSprite;
            default: return page1MissionSprite;
        }
    }
}
