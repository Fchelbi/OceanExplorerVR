#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Editor builder that generates/imports the nautical guide sprites and materials,
/// builds the interactive 3D FishingGuideBook prefab, and places it in the open scene.
/// Menu: Tools > OceanExplorerVR > Create Fishing Guide Book
/// </summary>
public static class FishingGuideBookBuilder
{
    private const string GuideUiFolder = "Assets/Fishing/UI/Guide";
    private const string MaterialsFolder = "Assets/Fishing/Materials";
    private const string PrefabsFolder = "Assets/Fishing/Prefabs";
    private const string PrefabPath = PrefabsFolder + "/FishingGuideBook.prefab";

    private const string IconFile = "icon_guide_book.png";
    private const string Page1File = "page_01_mission.png";
    private const string Page2File = "page_02_harpoon_launch.png";
    private const string Page3File = "page_03_catch_store.png";
    private const string Page4File = "page_04_controls_tips.png";

    private const string DefaultTmpFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

    // Nautical palette
    private static readonly Color LeatherCoverColor = new Color(0.24f, 0.14f, 0.08f, 1f);
    private static readonly Color BrassAccentColor = new Color(0.84f, 0.62f, 0.20f, 1f);
    private static readonly Color PageThicknessColor = new Color(0.90f, 0.84f, 0.71f, 1f);
    private static readonly Color ParchmentColor = new Color(0.96f, 0.92f, 0.83f, 1f);
    private static readonly Color CreaseColor = new Color(0.68f, 0.58f, 0.44f, 1f);
    private static readonly Color RibbonColor = new Color(0.86f, 0.32f, 0.21f, 1f);

    private static readonly Color InkDarkColor = new Color(0.18f, 0.11f, 0.06f, 1f);
    private static readonly Color InkBodyColor = new Color(0.26f, 0.17f, 0.11f, 1f);
    private static readonly Color NavyButtonColor = new Color(0.08f, 0.22f, 0.34f, 1f);
    private static readonly Color NavyButtonDarkColor = new Color(0.05f, 0.15f, 0.25f, 1f);
    private static readonly Color CloseButtonColor = new Color(0.58f, 0.20f, 0.16f, 1f);
    private static readonly Color GoldTextColor = new Color(0.96f, 0.84f, 0.52f, 1f);

    [MenuItem("Tools/OceanExplorerVR/Switch EventSystem to XR UI Input Module")]
    public static void SwitchEventSystemToXrUiInputModuleMenu()
    {
        bool changed = UpgradeEventSystemAndRaycasters(out string summary);
        var activeScene = EditorSceneManager.GetActiveScene();
        if (changed && activeScene.IsValid())
            EditorSceneManager.MarkSceneDirty(activeScene);

        Debug.Log($"[FishingGuideBookBuilder] {summary}");
    }

    [MenuItem("Tools/OceanExplorerVR/Create Fishing Guide Book")]
    public static void CreateFishingGuideBook()
    {
        EnsureFolder(GuideUiFolder);
        EnsureFolder(MaterialsFolder);
        EnsureFolder(PrefabsFolder);

        // 1. Ensure PNG sprites exist (keeps high-res pre-generated artwork; creates C# fallback only if missing).
        Sprite iconSprite = EnsureAndImportSprite(IconFile, 512, 512, GenerateFallbackIcon);
        Sprite page1Sprite = EnsureAndImportSprite(Page1File, 640, 400, GenerateFallbackPage1);
        Sprite page2Sprite = EnsureAndImportSprite(Page2File, 640, 400, GenerateFallbackPage2);
        Sprite page3Sprite = EnsureAndImportSprite(Page3File, 640, 400, GenerateFallbackPage3);
        Sprite page4Sprite = EnsureAndImportSprite(Page4File, 640, 400, GenerateFallbackPage4);

        // 2. Create/reuse nautical materials.
        Material coverMat = GetOrCreateMaterial(MaterialsFolder + "/GuideBook_Cover.mat", LeatherCoverColor, 0.0f, 0.28f, false);
        Material brassMat = GetOrCreateMaterial(MaterialsFolder + "/GuideBook_Brass.mat", BrassAccentColor, 0.72f, 0.55f, false);
        Material pageEdgeMat = GetOrCreateMaterial(MaterialsFolder + "/GuideBook_PageEdge.mat", PageThicknessColor, 0.0f, 0.05f, true);
        Material parchmentMat = GetOrCreateMaterial(MaterialsFolder + "/GuideBook_Parchment.mat", ParchmentColor, 0.0f, 0.04f, true);
        Material creaseMat = GetOrCreateMaterial(MaterialsFolder + "/GuideBook_Crease.mat", CreaseColor, 0.0f, 0.04f, true);
        Material ribbonMat = GetOrCreateMaterial(MaterialsFolder + "/GuideBook_Ribbon.mat", RibbonColor, 0.0f, 0.15f, true);

        // 3. Ensure EventSystem exists (never duplicates it).
        EnsureEventSystem(out bool hasXrUiModule);

        // 4. Resolve TextMeshPro font asset.
        TMP_FontAsset tmpFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DefaultTmpFontPath);
        if (tmpFont == null)
            tmpFont = TMP_Settings.defaultFontAsset;

        // 5. Build the FishingGuideBook GameObject hierarchy.
        GameObject bookRoot = BuildBookHierarchy(
            coverMat, brassMat, pageEdgeMat, parchmentMat, creaseMat, ribbonMat,
            tmpFont, hasXrUiModule,
            iconSprite, page1Sprite, page2Sprite, page3Sprite, page4Sprite);

        // 6. Save clean prefab at origin.
        PrefabUtility.SaveAsPrefabAsset(bookRoot, PrefabPath);
        Object.DestroyImmediate(bookRoot);

        // 7. Replace any existing FishingGuideBook in the currently open scene.
        var existing = Object.FindFirstObjectByType<FishingGuideBook>(FindObjectsInactive.Include);
        if (existing != null)
            Undo.DestroyObjectImmediate(existing.gameObject);

        GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefabAsset == null)
        {
            Debug.LogError($"Failed to load saved prefab at {PrefabPath}");
            return;
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
        instance.name = "FishingGuideBook";
        Undo.RegisterCreatedObjectUndo(instance, "Create Fishing Guide Book");

        // 8. Place neatly inside the boat relative to player camera.
        PlaceInScene(instance);

        // 9. Mark active scene dirty & select created object.
        var activeScene = EditorSceneManager.GetActiveScene();
        if (activeScene.IsValid())
            EditorSceneManager.MarkSceneDirty(activeScene);

        Selection.activeGameObject = instance;
        AssetDatabase.SaveAssets();

        string inputNote = hasXrUiModule
            ? "XRUIInputModule detected — VR laser + mouse clicks are ready."
            : "Existing EventSystem does not have XRUIInputModule yet (GraphicRaycaster was added so mouse clicks work immediately; add/switch to XRUIInputModule for full VR ray interaction).";

        Debug.Log($"[FishingGuideBookBuilder] Created prefab at {PrefabPath} and placed FishingGuideBook in scene '{activeScene.name}'. {inputNote}");
    }

    private static GameObject BuildBookHierarchy(
        Material coverMat,
        Material brassMat,
        Material pageEdgeMat,
        Material parchmentMat,
        Material creaseMat,
        Material ribbonMat,
        TMP_FontAsset tmpFont,
        bool hasXrUiModule,
        Sprite iconSprite,
        Sprite page1Sprite,
        Sprite page2Sprite,
        Sprite page3Sprite,
        Sprite page4Sprite)
    {
        GameObject root = new GameObject("FishingGuideBook");
        FishingGuideBook guideComponent = root.AddComponent<FishingGuideBook>();

        // ------------------------------------------------------------------
        // BookVisualRoot (front face points along -Z toward the player)
        // ------------------------------------------------------------------
        GameObject visualRoot = new GameObject("BookVisualRoot");
        visualRoot.transform.SetParent(root.transform, false);
        visualRoot.transform.localPosition = Vector3.zero;
        visualRoot.transform.localRotation = Quaternion.identity;
        visualRoot.transform.localScale = Vector3.one;

        // Low-poly 3D cover, spine, cream page blocks, parchment spread, brass corners, ribbon
        GameObject meshGroup = new GameObject("BookModel3D");
        meshGroup.transform.SetParent(visualRoot.transform, false);

        CreateDecorativeBox("LeatherCover_Left", meshGroup.transform, new Vector3(-0.215f, 0f, 0.020f), new Vector3(0.422f, 0.348f, 0.012f), coverMat, true);
        CreateDecorativeBox("LeatherCover_Right", meshGroup.transform, new Vector3(0.215f, 0f, 0.020f), new Vector3(0.422f, 0.348f, 0.012f), coverMat, true);
        CreateDecorativeBox("LeatherSpine", meshGroup.transform, new Vector3(0f, 0f, 0.021f), new Vector3(0.036f, 0.354f, 0.018f), coverMat, true);

        // Brass spine bands + corner guards
        CreateDecorativeBox("BrassSpineBand_Top", meshGroup.transform, new Vector3(0f, 0.125f, 0.021f), new Vector3(0.042f, 0.014f, 0.020f), brassMat, true);
        CreateDecorativeBox("BrassSpineBand_Bottom", meshGroup.transform, new Vector3(0f, -0.125f, 0.021f), new Vector3(0.042f, 0.014f, 0.020f), brassMat, true);
        CreateDecorativeBox("BrassCorner_TL", meshGroup.transform, new Vector3(-0.415f, 0.163f, 0.019f), new Vector3(0.026f, 0.026f, 0.015f), brassMat, false);
        CreateDecorativeBox("BrassCorner_BL", meshGroup.transform, new Vector3(-0.415f, -0.163f, 0.019f), new Vector3(0.026f, 0.026f, 0.015f), brassMat, false);
        CreateDecorativeBox("BrassCorner_TR", meshGroup.transform, new Vector3(0.415f, 0.163f, 0.019f), new Vector3(0.026f, 0.026f, 0.015f), brassMat, false);
        CreateDecorativeBox("BrassCorner_BR", meshGroup.transform, new Vector3(0.415f, -0.163f, 0.019f), new Vector3(0.026f, 0.026f, 0.015f), brassMat, false);

        // Cream page block thickness (no shadows)
        CreateDecorativeBox("PageBlock_Left", meshGroup.transform, new Vector3(-0.204f, 0f, 0.009f), new Vector3(0.394f, 0.316f, 0.012f), pageEdgeMat, false);
        CreateDecorativeBox("PageBlock_Right", meshGroup.transform, new Vector3(0.204f, 0f, 0.009f), new Vector3(0.394f, 0.316f, 0.012f), pageEdgeMat, false);

        // Warm parchment double-page surface (no shadows)
        CreateDecorativeBox("ParchmentPage_Left", meshGroup.transform, new Vector3(-0.201f, 0f, 0.002f), new Vector3(0.388f, 0.308f, 0.003f), parchmentMat, false);
        CreateDecorativeBox("ParchmentPage_Right", meshGroup.transform, new Vector3(0.201f, 0f, 0.002f), new Vector3(0.388f, 0.308f, 0.003f), parchmentMat, false);
        CreateDecorativeBox("PageCenterCrease", meshGroup.transform, new Vector3(0f, 0f, 0.001f), new Vector3(0.014f, 0.310f, 0.003f), creaseMat, false);

        // Bookmark ribbon peeking out beneath spine
        CreateDecorativeBox("BookmarkRibbon", meshGroup.transform, new Vector3(0f, -0.188f, 0.004f), new Vector3(0.016f, 0.068f, 0.002f), ribbonMat, false);

        // ------------------------------------------------------------------
        // World Space Canvas (offset forward along -Z to prevent Z-fighting)
        // ------------------------------------------------------------------
        GameObject canvasGo = new GameObject("BookCanvas");
        canvasGo.transform.SetParent(visualRoot.transform, false);
        canvasGo.transform.localPosition = new Vector3(0f, 0f, -0.005f);
        canvasGo.transform.localRotation = Quaternion.identity;
        canvasGo.transform.localScale = Vector3.one * 0.0005f;

        Canvas bookCanvas = canvasGo.AddComponent<Canvas>();
        bookCanvas.renderMode = RenderMode.WorldSpace;
        bookCanvas.sortingOrder = 10;
        RectTransform canvasRect = canvasGo.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(1560f, 600f);

        canvasGo.AddComponent<TrackedDeviceGraphicRaycaster>();
        if (!hasXrUiModule)
            canvasGo.AddComponent<GraphicRaycaster>();

        // Left page illustration frame (prominent atlas-style image)
        GameObject illuFrame = CreateUiPanel("IllustrationFrame", canvasRect, new Vector2(-395f, 0f), new Vector2(704f, 456f), new Color(0.14f, 0.24f, 0.32f, 0.14f));
        GameObject illuGo = new GameObject("IllustrationImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        illuGo.transform.SetParent(illuFrame.transform, false);
        RectTransform illuRect = illuGo.GetComponent<RectTransform>();
        illuRect.anchorMin = Vector2.zero;
        illuRect.anchorMax = Vector2.one;
        illuRect.offsetMin = new Vector2(8f, 8f);
        illuRect.offsetMax = new Vector2(-8f, -8f);
        Image illustrationImage = illuGo.GetComponent<Image>();
        illustrationImage.preserveAspect = true;
        illustrationImage.raycastTarget = false;
        illustrationImage.sprite = page1Sprite;

        // Subtle left-page brass header tag
        CreateTmpText("AtlasTag", canvasRect, tmpFont, "JOURNAL DE BORD • OCEAN EXPLORER VR",
            new Vector2(-395f, 258f), new Vector2(680f, 36f), 22f, FontStyles.Bold, TextAlignmentOptions.Center,
            new Color(0.45f, 0.32f, 0.18f, 0.85f));

        // Right page title + decorative brass rule
        TMP_Text titleText = CreateTmpText("PageTitle", canvasRect, tmpFont, "Carnet de l'Explorateur",
            new Vector2(398f, 232f), new Vector2(690f, 66f), 44f, FontStyles.Bold, TextAlignmentOptions.Left, InkDarkColor);

        CreateUiPanel("TitleDivider", canvasRect, new Vector2(398f, 192f), new Vector2(690f, 4f), BrassAccentColor);

        // Right page body text
        TMP_Text bodyText = CreateTmpText("PageBody", canvasRect, tmpFont, "",
            new Vector2(398f, 46f), new Vector2(690f, 240f), 31f, FontStyles.Normal, TextAlignmentOptions.TopLeft, InkBodyColor);
        bodyText.lineSpacing = 10f;

        // Page 2 Objective Badge (hidden on other pages at runtime)
        GameObject badgeRoot = CreateUiPanel("ObjectiveBadge", canvasRect, new Vector2(398f, -110f), new Vector2(660f, 64f), new Color(0.11f, 0.25f, 0.36f, 0.96f));
        Image badgeBg = badgeRoot.GetComponent<Image>();
        badgeBg.raycastTarget = false;

        TMP_Text badgeText = CreateTmpText("ObjectiveBadgeText", badgeRoot.GetComponent<RectTransform>(), tmpFont,
            "Objectif : Effectue ton premier lancer",
            Vector2.zero, new Vector2(630f, 52f), 27f, FontStyles.Bold, TextAlignmentOptions.Center, GoldTextColor);

        // Bottom navigation bar inside right page
        CreateUiPanel("NavDivider", canvasRect, new Vector2(398f, -166f), new Vector2(690f, 2f), new Color(0.72f, 0.60f, 0.42f, 0.6f));

        Button prevButton = CreateStyledButton("PrevButton", canvasRect, tmpFont, "Précédent",
            new Vector2(148f, -222f), new Vector2(190f, 62f), NavyButtonColor, GoldTextColor, 26f);

        TMP_Text indicatorText = CreateTmpText("PageIndicator", canvasRect, tmpFont, "1 / 4",
            new Vector2(314f, -222f), new Vector2(106f, 52f), 30f, FontStyles.Bold, TextAlignmentOptions.Center, InkDarkColor);

        Button nextButton = CreateStyledButton("NextButton", canvasRect, tmpFont, "Suivant",
            new Vector2(476f, -222f), new Vector2(178f, 62f), NavyButtonColor, GoldTextColor, 26f);

        Button closeButton = CreateStyledButton("CloseButton", canvasRect, tmpFont, "Fermer",
            new Vector2(660f, -222f), new Vector2(154f, 62f), CloseButtonColor, Color.white, 26f);

        // ------------------------------------------------------------------
        // Floating always-reachable toggle icon (sibling of BookVisualRoot)
        // ------------------------------------------------------------------
        GameObject toggleRoot = new GameObject("GuideBookToggleIcon");
        toggleRoot.transform.SetParent(root.transform, false);
        toggleRoot.transform.localPosition = guideComponent.RecommendedToggleLocalOffset;
        toggleRoot.transform.localRotation = Quaternion.Euler(0f, -20f, 0f);
        toggleRoot.transform.localScale = Vector3.one * 0.00072f;

        Canvas toggleCanvas = toggleRoot.AddComponent<Canvas>();
        toggleCanvas.renderMode = RenderMode.WorldSpace;
        toggleCanvas.sortingOrder = 15;
        RectTransform toggleCanvasRect = toggleRoot.GetComponent<RectTransform>();
        toggleCanvasRect.sizeDelta = new Vector2(180f, 224f);

        toggleRoot.AddComponent<TrackedDeviceGraphicRaycaster>();
        if (!hasXrUiModule)
            toggleRoot.AddComponent<GraphicRaycaster>();

        GameObject toggleBtnGo = new GameObject("ToggleButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        toggleBtnGo.transform.SetParent(toggleCanvasRect, false);
        RectTransform toggleBtnRect = toggleBtnGo.GetComponent<RectTransform>();
        toggleBtnRect.anchoredPosition = new Vector2(0f, 18f);
        toggleBtnRect.sizeDelta = new Vector2(168f, 168f);

        Image toggleIconImage = toggleBtnGo.GetComponent<Image>();
        toggleIconImage.sprite = iconSprite;
        toggleIconImage.preserveAspect = true;
        toggleIconImage.color = Color.white;

        Button toggleButton = toggleBtnGo.GetComponent<Button>();
        ColorBlock tbColors = toggleButton.colors;
        tbColors.normalColor = Color.white;
        tbColors.highlightedColor = new Color(1f, 0.96f, 0.85f, 1f);
        tbColors.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        toggleButton.colors = tbColors;

        // Compact navy pill label beneath the icon
        GameObject labelPill = CreateUiPanel("GuideLabelPill", toggleCanvasRect, new Vector2(0f, -86f), new Vector2(138f, 38f), NavyButtonDarkColor);
        labelPill.GetComponent<Image>().raycastTarget = false;
        CreateTmpText("GuideLabelText", labelPill.GetComponent<RectTransform>(), tmpFont, "GUIDE",
            Vector2.zero, new Vector2(124f, 34f), 22f, FontStyles.Bold, TextAlignmentOptions.Center, GoldTextColor);

        // Wire up serialized fields on FishingGuideBook
        guideComponent.ConfigureReferences(
            visualRoot,
            toggleRoot.transform,
            titleText,
            bodyText,
            indicatorText,
            illustrationImage,
            toggleIconImage,
            badgeRoot,
            badgeBg,
            badgeText,
            toggleButton,
            prevButton,
            nextButton,
            closeButton,
            openAtStart: false,
            targetOpenScale: Vector3.one);

        guideComponent.ConfigureSprites(iconSprite, page1Sprite, page2Sprite, page3Sprite, page4Sprite);

        EditorUtility.SetDirty(guideComponent);
        return root;
    }

    private static void PlaceInScene(GameObject instance)
    {
        FishingGuideBook guide = instance.GetComponent<FishingGuideBook>();
        GameObject boat = GameObject.Find("Bateau_Joueur");
        Camera mainCam = Camera.main;
        if (mainCam == null)
        {
            var xrOrigin = GameObject.Find("XR Origin (XR Rig)");
            if (xrOrigin != null)
                mainCam = xrOrigin.GetComponentInChildren<Camera>(true);
        }

        if (boat != null)
            instance.transform.SetParent(boat.transform, false);

        Transform iconTransform = instance.transform.Find("GuideBookToggleIcon");

        if (mainCam != null)
        {
            Vector3 flatForward = mainCam.transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f)
                flatForward = boat != null ? boat.transform.forward : Vector3.forward;
            flatForward.Normalize();

            Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward).normalized;

            Vector3 bookOffset = guide != null ? guide.RecommendedBookLocalOffset : new Vector3(0f, -0.05f, 1.05f);
            Vector3 worldBookPos = mainCam.transform.position
                                   + flatForward * bookOffset.z
                                   + flatRight * bookOffset.x
                                   + Vector3.up * bookOffset.y;

            // Book Canvas front faces -Z, so orient local +Z along flatForward (away from viewer).
            instance.transform.position = worldBookPos;
            instance.transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);

            // Position the toggle icon neatly on the left side inside the boat, clear of right-hand harpoon aim.
            if (iconTransform != null)
            {
                Vector3 toggleOffset = guide != null ? guide.RecommendedToggleLocalOffset : new Vector3(-0.38f, -0.14f, 0.72f);
                Vector3 worldIconPos = mainCam.transform.position
                                       + flatForward * toggleOffset.z
                                       + flatRight * toggleOffset.x
                                       + Vector3.up * toggleOffset.y;

                Vector3 toIconFromCam = worldIconPos - mainCam.transform.position;
                toIconFromCam.y = 0f;
                if (toIconFromCam.sqrMagnitude < 0.001f)
                    toIconFromCam = flatForward;

                iconTransform.position = worldIconPos;
                iconTransform.rotation = Quaternion.LookRotation(toIconFromCam.normalized, Vector3.up);
                PrefabUtility.RecordPrefabInstancePropertyModifications(iconTransform);
            }
        }
        else if (boat != null)
        {
            // Fallback relative to Bateau_Joueur walkable center from BoatInteriorBoundary (5.17, 1.45, 2.25)
            instance.transform.localPosition = new Vector3(5.17f, 1.45f, 3.25f);
            instance.transform.localRotation = Quaternion.identity;

            if (iconTransform != null)
            {
                iconTransform.localPosition = new Vector3(-0.42f, -0.12f, -0.35f);
                iconTransform.localRotation = Quaternion.Euler(0f, -24f, 0f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(iconTransform);
            }
        }
        else
        {
            instance.transform.position = new Vector3(0f, 1.45f, 1.05f);
            instance.transform.rotation = Quaternion.identity;
        }

        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
    }

    private static EventSystem EnsureEventSystem(out bool hasXrUiModule)
    {
        UpgradeEventSystemAndRaycasters(out _);
        EventSystem es = Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
        hasXrUiModule = es != null && es.GetComponent<XRUIInputModule>() != null;
        return es;
    }

    private static bool UpgradeEventSystemAndRaycasters(out string summary)
    {
        bool changed = false;
        EventSystem es = Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (es == null)
        {
            GameObject esGo = new GameObject("EventSystem");
            es = esGo.AddComponent<EventSystem>();
            XRUIInputModule createdModule = esGo.AddComponent<XRUIInputModule>();
            createdModule.enableXRInput = true;
            createdModule.enableMouseInput = true;
            createdModule.enableBuiltinActionsAsFallback = true;
            Undo.RegisterCreatedObjectUndo(esGo, "Create EventSystem with XRUIInputModule");
            summary = "Created EventSystem with XRUIInputModule.";
            return true;
        }

        InputSystemUIInputModule oldModule = es.GetComponent<InputSystemUIInputModule>();
        if (oldModule != null)
        {
            Undo.DestroyObjectImmediate(oldModule);
            changed = true;
        }

        XRUIInputModule xrModule = es.GetComponent<XRUIInputModule>();
        if (xrModule == null)
        {
            xrModule = Undo.AddComponent<XRUIInputModule>(es.gameObject);
            xrModule.enableXRInput = true;
            xrModule.enableMouseInput = true;
            xrModule.enableBuiltinActionsAsFallback = true;
            changed = true;
        }
        else if (!xrModule.enabled)
        {
            Undo.RecordObject(xrModule, "Enable XRUIInputModule");
            xrModule.enabled = true;
            changed = true;
        }

        // Remove redundant GraphicRaycaster on FishingGuideBook canvases so clicks never double-fire.
        FishingGuideBook guide = Object.FindFirstObjectByType<FishingGuideBook>(FindObjectsInactive.Include);
        int removedRaycasters = 0;
        if (guide != null)
        {
            GraphicRaycaster[] raycasters = guide.GetComponentsInChildren<GraphicRaycaster>(true);
            foreach (GraphicRaycaster rc in raycasters)
            {
                if (rc != null && rc.GetComponent<TrackedDeviceGraphicRaycaster>() != null)
                {
                    Undo.DestroyObjectImmediate(rc);
                    removedRaycasters++;
                    changed = true;
                }
            }
        }

        summary = changed
            ? $"EventSystem upgraded to XRUIInputModule (removed {removedRaycasters} redundant GraphicRaycaster(s)). Press Ctrl+S to save the scene."
            : "EventSystem is already configured with XRUIInputModule.";
        return changed;
    }

    private static GameObject CreateDecorativeBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool castShadows)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localPos;
        box.transform.localScale = localScale;

        Collider col = box.GetComponent<Collider>();
        if (col != null)
            Object.DestroyImmediate(col);

        MeshRenderer mr = box.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = castShadows;
        return box;
    }

    private static GameObject CreateUiPanel(string name, RectTransform parent, Vector2 anchoredPos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return go;
    }

    private static TMP_Text CreateTmpText(
        string name,
        RectTransform parent,
        TMP_FontAsset font,
        string content,
        Vector2 anchoredPos,
        Vector2 size,
        float fontSize,
        FontStyles style,
        TextAlignmentOptions alignment,
        Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null)
            tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateStyledButton(
        string name,
        RectTransform parent,
        TMP_FontAsset font,
        string label,
        Vector2 anchoredPos,
        Vector2 size,
        Color bgColor,
        Color textColor,
        float fontSize)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image bg = go.GetComponent<Image>();
        bg.color = bgColor;

        Button btn = go.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.12f, 1.08f, 0.96f, 1f);
        cb.pressedColor = new Color(0.80f, 0.80f, 0.80f, 1f);
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.48f);
        btn.colors = cb;

        CreateTmpText("Label", rt, font, label, Vector2.zero, size - new Vector2(12f, 8f),
            fontSize, FontStyles.Bold, TextAlignmentOptions.Center, textColor);

        return btn;
    }

    private static Material GetOrCreateMaterial(string assetPath, Color color, float metallic, float smoothness, bool unlit)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat != null)
            return mat;

        Shader shader = null;
        if (unlit)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");

        mat = new Material(shader);
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
        if (mat.HasProperty("_Metallic"))
            mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness"))
            mat.SetFloat("_Smoothness", smoothness);

        AssetDatabase.CreateAsset(mat, assetPath);
        return mat;
    }

    private static void EnsureFolder(string assetFolderPath)
    {
        if (AssetDatabase.IsValidFolder(assetFolderPath))
            return;

        string parent = Path.GetDirectoryName(assetFolderPath)?.Replace('\\', '/');
        string folderName = Path.GetFileName(assetFolderPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);

        AssetDatabase.CreateFolder(parent, folderName);
    }

    private static Sprite EnsureAndImportSprite(string fileName, int width, int height, System.Action<Texture2D> fallbackDraw)
    {
        string assetPath = GuideUiFolder + "/" + fileName;
        if (!File.Exists(assetPath))
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            fallbackDraw?.Invoke(tex);
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            bool changed = false;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                changed = true;
            }
            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                changed = true;
            }
            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                changed = true;
            }
            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                changed = true;
            }
            if (importer.filterMode != FilterMode.Bilinear)
            {
                importer.filterMode = FilterMode.Bilinear;
                changed = true;
            }
            if (importer.maxTextureSize < 1024)
            {
                importer.maxTextureSize = 1024;
                changed = true;
            }
            if (changed)
                importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    // ------------------------------------------------------------------
    // Minimal C# Texture2D fallbacks (only used if a PNG file is deleted)
    // ------------------------------------------------------------------
    private static void GenerateFallbackIcon(Texture2D tex)
    {
        Color navy = new Color(0.06f, 0.22f, 0.36f, 1f);
        Color gold = new Color(0.88f, 0.65f, 0.22f, 1f);
        Color cream = new Color(0.96f, 0.92f, 0.82f, 1f);
        FillClear(tex);
        DrawDisc(tex, 256, 256, 224, gold);
        DrawDisc(tex, 256, 256, 200, navy);
        DrawRect(tex, 128, 150, 120, 180, cream);
        DrawRect(tex, 264, 150, 120, 180, cream);
        DrawRect(tex, 248, 130, 16, 220, RibbonColor);
    }

    private static void GenerateFallbackPage1(Texture2D tex)
    {
        FillVerticalGradient(tex, new Color(0.05f, 0.17f, 0.29f, 1f), new Color(0.22f, 0.66f, 0.74f, 1f));
        DrawRect(tex, 0, 260, tex.width, tex.height - 260, new Color(0.55f, 0.82f, 0.90f, 1f));
        DrawRect(tex, 230, 262, 180, 36, new Color(0.50f, 0.31f, 0.17f, 1f));
        DrawDisc(tex, 200, 150, 32, new Color(0.96f, 0.56f, 0.18f, 1f));
        DrawDisc(tex, 420, 110, 36, new Color(0.34f, 0.80f, 0.95f, 1f));
        DrawBorder(tex, 6, BrassAccentColor);
    }

    private static void GenerateFallbackPage2(Texture2D tex)
    {
        FillVerticalGradient(tex, new Color(0.05f, 0.17f, 0.29f, 1f), new Color(0.09f, 0.29f, 0.44f, 1f));
        DrawRect(tex, 96, 130, 56, 140, new Color(0.22f, 0.28f, 0.34f, 1f));
        DrawDisc(tex, 156, 210, 24, RibbonColor);
        DrawRect(tex, 190, 204, 240, 8, new Color(0.61f, 0.88f, 0.91f, 1f));
        DrawDisc(tex, 500, 208, 42, new Color(0.96f, 0.56f, 0.18f, 1f));
        DrawBorder(tex, 6, BrassAccentColor);
    }

    private static void GenerateFallbackPage3(Texture2D tex)
    {
        FillVerticalGradient(tex, new Color(0.05f, 0.17f, 0.29f, 1f), new Color(0.09f, 0.39f, 0.50f, 1f));
        DrawDisc(tex, 170, 220, 46, new Color(0.96f, 0.56f, 0.18f, 1f));
        DrawRect(tex, 380, 130, 200, 50, new Color(0.55f, 0.35f, 0.20f, 1f));
        DrawDisc(tex, 480, 205, 36, new Color(0.34f, 0.80f, 0.95f, 1f));
        DrawBorder(tex, 6, BrassAccentColor);
    }

    private static void GenerateFallbackPage4(Texture2D tex)
    {
        FillVerticalGradient(tex, new Color(0.05f, 0.17f, 0.29f, 1f), new Color(0.09f, 0.29f, 0.44f, 1f));
        DrawRect(tex, 40, 210, 260, 150, new Color(0.10f, 0.26f, 0.38f, 1f));
        DrawRect(tex, 340, 210, 260, 150, new Color(0.10f, 0.26f, 0.38f, 1f));
        DrawRect(tex, 40, 40, 260, 150, new Color(0.10f, 0.26f, 0.38f, 1f));
        DrawRect(tex, 340, 40, 260, 150, new Color(0.10f, 0.26f, 0.38f, 1f));
        DrawBorder(tex, 6, BrassAccentColor);
    }

    private static void FillClear(Texture2D tex)
    {
        Color[] px = new Color[tex.width * tex.height];
        for (int i = 0; i < px.Length; i++) px[i] = Color.clear;
        tex.SetPixels(px);
    }

    private static void FillVerticalGradient(Texture2D tex, Color bottom, Color top)
    {
        int w = tex.width, h = tex.height;
        Color[] px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            Color c = Color.Lerp(bottom, top, y / (float)Mathf.Max(1, h - 1));
            for (int x = 0; x < w; x++) px[y * w + x] = c;
        }
        tex.SetPixels(px);
    }

    private static void DrawDisc(Texture2D tex, int cx, int cy, int r, Color col)
    {
        int r2 = r * r;
        int x0 = Mathf.Max(0, cx - r), x1 = Mathf.Min(tex.width - 1, cx + r);
        int y0 = Mathf.Max(0, cy - r), y1 = Mathf.Min(tex.height - 1, cy + r);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r2)
                    tex.SetPixel(x, y, col);
    }

    private static void DrawRect(Texture2D tex, int x, int y, int rw, int rh, Color col)
    {
        int x0 = Mathf.Max(0, x), x1 = Mathf.Min(tex.width, x + rw);
        int y0 = Mathf.Max(0, y), y1 = Mathf.Min(tex.height, y + rh);
        for (int py = y0; py < y1; py++)
            for (int px = x0; px < x1; px++)
                tex.SetPixel(px, py, col);
    }

    private static void DrawBorder(Texture2D tex, int thickness, Color col)
    {
        DrawRect(tex, 0, 0, tex.width, thickness, col);
        DrawRect(tex, 0, tex.height - thickness, tex.width, thickness, col);
        DrawRect(tex, 0, 0, thickness, tex.height, col);
        DrawRect(tex, tex.width - thickness, 0, thickness, tex.height, col);
    }
}
#endif
