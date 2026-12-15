using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using Endowment.UI;

/// <summary>
/// Controls the Liquid Glass Store UI overlaid directly on top of the live 3D Aquarium scene:
/// - Outer "Store" frame uses Frosted Liquid Glass (rounded corners, no 2D background, no blue border/icons).
/// - Inner panels, category/tab pills, item cards, points box, and buttons use Non-Frosted (Regular) rounded Liquid Glass.
/// - Manages the 4 Store categories: Accessories, Aura, Environment, and Companion.
/// </summary>
public class StoreUIController : MonoBehaviour
{
    private enum PendingPurchaseKind
    {
        None = 0,
        Accessory = 1,
        Aura = 2,
        Environment = 3,
        Companion = 4
    }

    public const string CAT_ACCESSORIES = "accessories";
    public const string CAT_AURA = "aura";
    public const string CAT_ENVIRONMENT = "environment";
    public const string CAT_COMPANION = "companion";

    // ───────────────────────────── Structs ─────────────────────────────

    [System.Serializable]
    public struct CategoryButtonConfig
    {
        [Tooltip("Category ID: 'accessories', 'aura', 'environment', or 'companion'.")]
        public string categoryId;
        public UnityEngine.UI.Button button;
    }

    [System.Serializable]
    public struct TabButtonConfig
    {
        [Tooltip("Tab ID (e.g. 'semua', 'terbaru', 'terpopuler').")]
        public string tabId;
        public UnityEngine.UI.Button button;
    }

    [System.Serializable]
    public struct AccessoryIconConfig
    {
        [Tooltip("Accessory ID matching catalog (e.g. 'hat_bigtop').")]
        public string accessoryId;
        [Tooltip("Icon sprite to display in the Store grid.")]
        public Sprite icon;
    }

    private struct HiddenHudEntry
    {
        public CanvasGroup group;
        public bool addedByStore;
        public float prevAlpha;
        public bool prevInteractable;
        public bool prevBlocksRaycasts;
    }

    // ───────────────────────────── Inspector References ─────────────────────────────

    [Header("Points Display")]
    [SerializeField] private TextMeshProUGUI pointsText;

    [Header("Item Grid")]
    [SerializeField] private RectTransform itemGridContent;
    [SerializeField] private GameObject itemCardPrefab;

    [Header("Category Sidebar")]
    [SerializeField] private CategoryButtonConfig[] categoryButtons;

    [Header("Tab Buttons")]
    [SerializeField] private TabButtonConfig[] tabButtons;

    [Header("Accessory Icons")]
    [SerializeField] private AccessoryIconConfig[] accessoryIcons;

    [Header("Navigation")]
    [SerializeField] private UnityEngine.UI.Button closeButton;
    [SerializeField] private UnityEngine.UI.Button testModeButton;
    [SerializeField] private string backSceneName = "Aquarium";

    [Header("Confirmation Dialog")]
    [SerializeField] private GameObject confirmationPanel;
    [SerializeField] private TextMeshProUGUI confirmationText;
    [SerializeField] private UnityEngine.UI.Button btnConfirmYes;
    [SerializeField] private UnityEngine.UI.Button btnConfirmNo;

    [Header("Feedback")]
    [SerializeField] private TextMeshProUGUI feedbackText;
    [SerializeField] private float feedbackDuration = 2.2f;

    // ───────────────────────────── Runtime State ─────────────────────────────

    private Canvas storeCanvas;
    private string currentCategory = CAT_ACCESSORIES;
    private string currentTab = "semua";
    private string pendingPurchaseId;
    private PendingPurchaseKind pendingPurchaseKind = PendingPurchaseKind.None;
    private int pendingCompanionDelta = 0;
    private bool isPurchaseInFlight = false;
    private bool isClosingOverlay = false;

    private readonly List<GameObject> spawnedCards = new List<GameObject>();
    private readonly List<CategoryButtonConfig> resolvedCategoryButtons = new List<CategoryButtonConfig>();
    private readonly Dictionary<string, int> stagedCompanionCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private readonly List<HiddenHudEntry> hiddenAquariumHud = new List<HiddenHudEntry>();
    private Coroutine feedbackCoroutine;

    // ───────────────────────────── Lifecycle ─────────────────────────────

    private void Awake()
    {
        ResolveStoreCanvas();
        StripLegacyBackgroundsAndApplyLiquidGlass();
        EnsureLiveAquariumBackdrop();
    }

    private void OnEnable()
    {
        PlayerDataRepository.OnPointsUpdated += HandlePointsUpdated;
    }

    private void OnDisable()
    {
        PlayerDataRepository.OnPointsUpdated -= HandlePointsUpdated;
    }

    private void HandlePointsUpdated(int _)
    {
        UpdatePointsDisplay();
    }

    private void Start()
    {
        SetupListeners();
        HideConfirmation();
        HideFeedback();
        RefreshUI();

        PlayerDataRepository.SyncFromBackend(() =>
        {
            if (this != null && isActiveAndEnabled)
            {
                RefreshUI();
            }
        });
    }

    private void OnDestroy()
    {
        RestoreAquariumHud();

        if (closeButton != null) closeButton.onClick.RemoveListener(OnCloseClicked);
        if (testModeButton != null) testModeButton.onClick.RemoveListener(OnTestModeAddMoneyClicked);
        if (btnConfirmYes != null) btnConfirmYes.onClick.RemoveListener(OnConfirmYes);
        if (btnConfirmNo != null) btnConfirmNo.onClick.RemoveListener(OnConfirmNo);
    }

    // ───────────────────────────── Live Aquarium Backdrop Integration ─────────────────────────────

    private void ResolveStoreCanvas()
    {
        if (storeCanvas != null) return;

        Scene myScene = gameObject.scene;
        if (myScene.IsValid())
        {
            GameObject[] roots = myScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].TryGetComponent<Canvas>(out Canvas c))
                {
                    storeCanvas = c;
                    break;
                }
            }
        }

        if (storeCanvas == null)
        {
            storeCanvas = FindFirstObjectByType<Canvas>();
        }

        if (storeCanvas != null)
        {
            storeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            storeCanvas.overrideSorting = true;
            storeCanvas.sortingOrder = 50;
        }
    }

    private void EnsureLiveAquariumBackdrop()
    {
        string targetAquariumName = !string.IsNullOrEmpty(backSceneName) ? backSceneName : "Aquarium";
        Scene aquariumScene = SceneManager.GetSceneByName(targetAquariumName);

        if (aquariumScene.IsValid() && aquariumScene.isLoaded)
        {
            BindToLoadedAquariumScene(aquariumScene);
        }
        else if (Application.isPlaying)
        {
            StartCoroutine(LoadAquariumBackdropRoutine(targetAquariumName));
        }
    }

    private IEnumerator LoadAquariumBackdropRoutine(string aquariumSceneName)
    {
        AsyncOperation op = SceneManager.LoadSceneAsync(aquariumSceneName, LoadSceneMode.Additive);
        if (op != null)
        {
            while (!op.isDone)
            {
                yield return null;
            }
        }

        // Wait one frame so Aquarium's Start() initializes CoralRocks, Fish, and Companions
        yield return null;

        Scene aquariumScene = SceneManager.GetSceneByName(aquariumSceneName);
        if (aquariumScene.IsValid() && aquariumScene.isLoaded)
        {
            SceneManager.SetActiveScene(aquariumScene);
            BindToLoadedAquariumScene(aquariumScene);
        }
    }

    private void BindToLoadedAquariumScene(Scene aquariumScene)
    {
        // 1. Disable Store's standalone Camera, Directional Light, and duplicate EventSystem
        //    so Aquarium's 3D Main Camera (with LiquidGlassBackdropFeature) renders directly behind Store UI.
        Scene storeScene = gameObject.scene;
        if (storeScene.IsValid())
        {
            GameObject[] storeRoots = storeScene.GetRootGameObjects();
            for (int i = 0; i < storeRoots.Length; i++)
            {
                GameObject root = storeRoots[i];
                if (root == null) continue;

                if (root.GetComponent<Camera>() != null ||
                    root.GetComponent<Light>() != null ||
                    root.GetComponent<EventSystem>() != null)
                {
                    root.SetActive(false);
                }
            }
        }

        // 2. Hide Aquarium's 2D HUD buttons while keeping its 3D fish ("aquarium" container) swimming live!
        HideAquariumHud(aquariumScene);
    }

    private void HideAquariumHud(Scene aquariumScene)
    {
        RestoreAquariumHud();
        if (!aquariumScene.IsValid() || !aquariumScene.isLoaded) return;

        GameObject[] roots = aquariumScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null || !root.TryGetComponent<Canvas>(out Canvas aqCanvas)) continue;

            Transform canvasTr = aqCanvas.transform;
            for (int c = 0; c < canvasTr.childCount; c++)
            {
                Transform child = canvasTr.GetChild(c);
                if (child == null || !child.gameObject.activeSelf) continue;

                // Keep "aquarium" active so FishMovement + Fish3DView keep swimming live behind Store glass!
                if (string.Equals(child.name, "aquarium", StringComparison.OrdinalIgnoreCase))
                    continue;

                bool added = false;
                CanvasGroup cg = child.GetComponent<CanvasGroup>();
                if (cg == null)
                {
                    cg = child.gameObject.AddComponent<CanvasGroup>();
                    added = true;
                }

                hiddenAquariumHud.Add(new HiddenHudEntry
                {
                    group = cg,
                    addedByStore = added,
                    prevAlpha = cg.alpha,
                    prevInteractable = cg.interactable,
                    prevBlocksRaycasts = cg.blocksRaycasts
                });

                cg.alpha = 0f;
                cg.interactable = false;
                cg.blocksRaycasts = false;
            }
        }
    }

    private void RestoreAquariumHud()
    {
        for (int i = 0; i < hiddenAquariumHud.Count; i++)
        {
            HiddenHudEntry entry = hiddenAquariumHud[i];
            if (entry.group == null) continue;

            if (entry.addedByStore)
            {
                entry.group.alpha = 1f;
                entry.group.interactable = true;
                entry.group.blocksRaycasts = true;
                Destroy(entry.group);
            }
            else
            {
                entry.group.alpha = entry.prevAlpha;
                entry.group.interactable = entry.prevInteractable;
                entry.group.blocksRaycasts = entry.prevBlocksRaycasts;
            }
        }
        hiddenAquariumHud.Clear();
    }

    // ───────────────────────────── Liquid Glass Store Overhaul ─────────────────────────────

    private void StripLegacyBackgroundsAndApplyLiquidGlass()
    {
        if (storeCanvas == null) return;
        Transform root = storeCanvas.transform;

        // 1. Remove 2D illustration background & blue cartoon border completely
        Transform bg2D = root.Find("BackgroundBackground");
        if (bg2D != null) bg2D.gameObject.SetActive(false);

        Transform blueBorder = root.Find("BackgroundShopBorder");
        if (blueBorder != null) blueBorder.gameObject.SetActive(false);

        // 2. Big outer "Store" box -> FROSTED rounded Liquid Glass
        Transform bigStoreBox = root.Find("BackgroundShop");
        if (bigStoreBox != null)
        {
            ConfigureRoundedGlass(
                bigStoreBox.gameObject,
                frosted: true,
                cornerRadius: 40f,
                isInteractiveButton: false,
                shadowOpacity: 0.30f,
                shadowSpread: 14f,
                tintStrength: 0.04f,
                tintColor: Color.white);
        }

        // 3. Smaller boxes in front -> NON-FROSTED (Regular) rounded Liquid Glass
        Transform catContainer = root.Find("CategoryCOntainer");
        if (catContainer != null)
        {
            Transform catBg = catContainer.Find("Background");
            if (catBg != null)
            {
                ConfigureRoundedGlass(
                    catBg.gameObject,
                    frosted: true,
                    cornerRadius: 28f,
                    isInteractiveButton: false,
                    shadowOpacity: 0.18f,
                    shadowSpread: 8f);
            }
        }

        Transform itemContainer = root.Find("ItemContainer");
        if (itemContainer != null)
        {
            Transform itemBg = itemContainer.Find("Background");
            if (itemBg != null)
            {
                ConfigureRoundedGlass(
                    itemBg.gameObject,
                    frosted: true,
                    cornerRadius: 28f,
                    isInteractiveButton: false,
                    shadowOpacity: 0.18f,
                    shadowSpread: 8f);
            }

            // Points box -> Non-Frosted rounded Liquid Glass (no cartoon coin-pill sprite)
            Transform pointsBox = itemContainer.Find("POints");
            if (pointsBox != null)
            {
                ConfigureRoundedGlass(
                    pointsBox.gameObject,
                    frosted: true,
                    cornerRadius: 18f,
                    isInteractiveButton: false,
                    shadowOpacity: 0.15f,
                    shadowSpread: 6f);
            }

            // Scrollbar -> subtle translucent glass track & thumb
            Transform itemGrid = itemContainer.Find("ItemGrid");
            if (itemGrid != null)
            {
                Transform vScroll = itemGrid.Find("Scrollbar Vertical");
                if (vScroll != null)
                {
                    if (vScroll.TryGetComponent<UnityEngine.UI.Image>(out UnityEngine.UI.Image trackImg))
                    {
                        trackImg.sprite = null;
                        trackImg.color = new Color(1f, 1f, 1f, 0.08f);
                    }
                    Transform handle = vScroll.Find("Sliding Area/Handle");
                    if (handle != null && handle.TryGetComponent<UnityEngine.UI.Image>(out UnityEngine.UI.Image handleImg))
                    {
                        handleImg.sprite = null;
                        handleImg.color = new Color(1f, 1f, 1f, 0.42f);
                    }
                }
            }
        }

        if (pointsText != null)
        {
            pointsText.color = new Color(1f, 0.95f, 0.76f, 0.98f);
            pointsText.fontStyle = FontStyles.Bold;
            pointsText.alignment = TextAlignmentOptions.Center;
            pointsText.enableAutoSizing = true;
            pointsText.fontSizeMin = 16f;
            pointsText.fontSizeMax = 24f;
            RectTransform ptRt = pointsText.rectTransform;
            ptRt.anchorMin = Vector2.zero;
            ptRt.anchorMax = Vector2.one;
            ptRt.offsetMin = new Vector2(12f, 4f);
            ptRt.offsetMax = new Vector2(-12f, -4f);
        }

        // 4. Close button -> Rounded Non-Frosted Liquid Glass with clean white 'X'
        if (closeButton != null)
        {
            ConfigureRoundedGlass(
                closeButton.gameObject,
                frosted: true,
                cornerRadius: 16f,
                isInteractiveButton: true,
                shadowOpacity: 0.18f,
                shadowSpread: 6f);

            EnsureCloseButtonGlyph(closeButton.transform);
        }

        // 4b. Test Mode (+100,000) button -> Rounded Non-Frosted Liquid Glass in top-left of Store header
        EnsureTestModeButton(root);

        // 5. Confirmation Dialog -> Frosted outer modal + Non-Frosted rounded Yes/No buttons
        if (confirmationPanel != null)
        {
            Transform modalBg = confirmationPanel.transform.Find("Image");
            if (modalBg != null)
            {
                RectTransform modalRt = modalBg.GetComponent<RectTransform>();
                if (modalRt != null)
                {
                    modalRt.sizeDelta = new Vector2(500f, 270f);
                }

                ConfigureRoundedGlass(
                    modalBg.gameObject,
                    frosted: true,
                    cornerRadius: 28f,
                    isInteractiveButton: false,
                    shadowOpacity: 0.32f,
                    shadowSpread: 12f,
                    tintStrength: 0.05f,
                    tintColor: Color.white);
            }

            if (confirmationText != null)
            {
                confirmationText.color = new Color(1f, 1f, 1f, 0.98f);
                confirmationText.alignment = TextAlignmentOptions.Center;
                confirmationText.enableAutoSizing = true;
                confirmationText.fontSizeMin = 18f;
                confirmationText.fontSizeMax = 26f;
                confirmationText.rectTransform.sizeDelta = new Vector2(430f, 115f);
            }

            StyleModalActionButton(btnConfirmYes, "Ya");
            StyleModalActionButton(btnConfirmNo, "Tidak");
        }
    }

    private void StyleModalActionButton(UnityEngine.UI.Button btn, string cleanText)
    {
        if (btn == null) return;

        RectTransform rt = btn.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.sizeDelta = new Vector2(156f, 44f);
        }

        ConfigureRoundedGlass(
            btn.gameObject,
            frosted: true,
            cornerRadius: 15f,
            isInteractiveButton: true,
            shadowOpacity: 0.16f,
            shadowSpread: 5f);

        TextMeshProUGUI lbl = btn.GetComponentInChildren<TextMeshProUGUI>(true);
        if (lbl != null)
        {
            lbl.text = cleanText;
            lbl.color = Color.white;
            lbl.fontStyle = FontStyles.Bold;
            lbl.fontSize = 22f;
            lbl.alignment = TextAlignmentOptions.Center;
        }
    }

    private void EnsureCloseButtonGlyph(Transform closeBtnTransform)
    {
        TextMeshProUGUI existingTmp = closeBtnTransform.GetComponentInChildren<TextMeshProUGUI>(true);
        if (existingTmp == null)
        {
            GameObject glyphGo = new GameObject("CloseGlyph_TMP", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            glyphGo.layer = closeBtnTransform.gameObject.layer;
            glyphGo.transform.SetParent(closeBtnTransform, false);

            RectTransform rt = glyphGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            existingTmp = glyphGo.GetComponent<TextMeshProUGUI>();
            if (pointsText != null && pointsText.font != null)
            {
                existingTmp.font = pointsText.font;
            }
        }

        existingTmp.text = "X";
        existingTmp.fontSize = 26f;
        existingTmp.fontStyle = FontStyles.Bold;
        existingTmp.alignment = TextAlignmentOptions.Center;
        existingTmp.color = new Color(1f, 1f, 1f, 0.96f);
        existingTmp.raycastTarget = false;
    }

    private void EnsureTestModeButton(Transform canvasRoot)
    {
        if (canvasRoot == null) return;

        if (testModeButton == null)
        {
            Transform existing = canvasRoot.Find("BtnTestMode");
            if (existing != null)
            {
                testModeButton = existing.GetComponent<UnityEngine.UI.Button>();
            }
        }

        if (testModeButton == null)
        {
            GameObject btnObj = new GameObject("BtnTestMode", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
            btnObj.layer = canvasRoot.gameObject.layer;
            btnObj.transform.SetParent(canvasRoot, false);

            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-545f, 375.41327f);
            rt.sizeDelta = new Vector2(246f, 56f);

            testModeButton = btnObj.GetComponent<UnityEngine.UI.Button>();
        }

        ConfigureRoundedGlass(
            testModeButton.gameObject,
            frosted: true,
            cornerRadius: 16f,
            isInteractiveButton: true,
            shadowOpacity: 0.18f,
            shadowSpread: 6f,
            tintStrength: 0.08f,
            tintColor: Color.white);

        TextMeshProUGUI lbl = testModeButton.GetComponentInChildren<TextMeshProUGUI>(true);
        if (lbl == null)
        {
            GameObject txtGo = new GameObject("Text (TMP)", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            txtGo.layer = testModeButton.gameObject.layer;
            txtGo.transform.SetParent(testModeButton.transform, false);

            RectTransform txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(10f, 4f);
            txtRt.offsetMax = new Vector2(-10f, -4f);

            lbl = txtGo.GetComponent<TextMeshProUGUI>();
            if (pointsText != null && pointsText.font != null)
            {
                lbl.font = pointsText.font;
            }
        }

        lbl.text = "Test Mode +100,000";
        lbl.fontStyle = FontStyles.Bold;
        lbl.alignment = TextAlignmentOptions.Center;
        lbl.enableAutoSizing = true;
        lbl.fontSizeMin = 15f;
        lbl.fontSizeMax = 21f;
        lbl.textWrappingMode = TextWrappingModes.NoWrap;
        lbl.color = new Color(1f, 0.96f, 0.80f, 0.98f);
        lbl.raycastTarget = false;
    }

    private static LiquidGlassUI ConfigureRoundedGlass(
        GameObject target,
        bool frosted,
        float cornerRadius,
        bool isInteractiveButton,
        float shadowOpacity = 0.18f,
        float shadowSpread = 6f,
        float shadowPad = 14f,
        float tintStrength = 0f,
        Color? tintColor = null)
    {
        if (target == null) return null;

        UnityEngine.UI.Image img = target.GetComponent<UnityEngine.UI.Image>();
        if (img == null) img = target.AddComponent<UnityEngine.UI.Image>();
        img.sprite = null;
        img.type = UnityEngine.UI.Image.Type.Simple;
        img.color = Color.white;

        LiquidGlassUI glass = target.GetComponent<LiquidGlassUI>();
        if (glass == null) glass = target.AddComponent<LiquidGlassUI>();

        glass.ApplyPreset(frosted ? LiquidGlassUI.GlassPreset.FrostedGlass : LiquidGlassUI.GlassPreset.RegularGlass);
        glass.blurAmount = frosted ? 0.50f : 0.00f;
        glass.autoPillRadius = false;
        glass.cornerRadius = cornerRadius;
        glass.zRadius = cornerRadius;
        glass.shadowOpacity = shadowOpacity;
        glass.shadowSpread = shadowSpread;
        glass.shadowPad = shadowPad;
        glass.tintStrength = tintStrength;
        glass.tintColor = tintColor ?? Color.white;
        glass.buttonInteraction = isInteractiveButton;
        glass.SyncMaterialProperties();

        if (target.TryGetComponent<UnityEngine.UI.Button>(out UnityEngine.UI.Button btn))
        {
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
        }

        return glass;
    }

    private static void StyleItemCardAsNonFrostedGlass(StoreItemCard card, bool buttonInteractable)
    {
        if (card == null) return;

        // Card container -> Non-Frosted rounded Liquid Glass box (no cream/blue background sprite)
        ConfigureRoundedGlass(
            card.gameObject,
            frosted: true,
            cornerRadius: 22f,
            isInteractiveButton: false,
            shadowOpacity: 0.18f,
            shadowSpread: 6f,
            shadowPad: 12f);

        if (card.iconImage != null)
        {
            card.iconImage.preserveAspect = true;
            card.iconImage.raycastTarget = false;
        }

        if (card.nameText != null)
        {
            card.nameText.color = new Color(1f, 1f, 1f, 0.97f);
            card.nameText.fontStyle = FontStyles.Bold;
            card.nameText.alignment = TextAlignmentOptions.Center;
            card.nameText.enableAutoSizing = true;
            card.nameText.fontSizeMin = 15f;
            card.nameText.fontSizeMax = 21f;
        }

        if (card.priceText != null)
        {
            card.priceText.color = new Color(1f, 0.93f, 0.70f, 0.95f);
            card.priceText.fontStyle = FontStyles.Bold;
            card.priceText.alignment = TextAlignmentOptions.Center;
            card.priceText.enableAutoSizing = true;
            card.priceText.fontSizeMin = 14f;
            card.priceText.fontSizeMax = 19f;
        }

        if (card.buyButton != null)
        {
            RectTransform btnRt = card.buyButton.GetComponent<RectTransform>();
            if (btnRt != null)
            {
                btnRt.sizeDelta = new Vector2(166f, 36f);
            }

            ConfigureRoundedGlass(
                card.buyButton.gameObject,
                frosted: true,
                cornerRadius: 13f,
                isInteractiveButton: buttonInteractable,
                shadowOpacity: buttonInteractable ? 0.16f : 0.06f,
                shadowSpread: 4f,
                shadowPad: 8f,
                tintStrength: buttonInteractable ? 0.10f : 0.02f,
                tintColor: Color.white);
        }

        if (card.buyButtonText != null)
        {
            card.buyButtonText.color = buttonInteractable
                ? new Color(1f, 1f, 1f, 0.98f)
                : new Color(0.82f, 0.88f, 0.94f, 0.68f);
            card.buyButtonText.fontStyle = FontStyles.Bold;
            card.buyButtonText.alignment = TextAlignmentOptions.Center;
            card.buyButtonText.enableAutoSizing = true;
            card.buyButtonText.fontSizeMin = 14f;
            card.buyButtonText.fontSizeMax = 19f;
        }
    }

    // ───────────────────────────── Listeners & Categories ─────────────────────────────

    private void SetupListeners()
    {
        if (closeButton != null)
            closeButton.onClick.AddListener(OnCloseClicked);

        if (testModeButton != null)
        {
            testModeButton.onClick.RemoveListener(OnTestModeAddMoneyClicked);
            testModeButton.onClick.AddListener(OnTestModeAddMoneyClicked);
        }

        if (btnConfirmYes != null)
            btnConfirmYes.onClick.AddListener(OnConfirmYes);

        if (btnConfirmNo != null)
            btnConfirmNo.onClick.AddListener(OnConfirmNo);

        ConfigureFourStoreCategories();

        if (tabButtons != null)
        {
            foreach (var tab in tabButtons)
            {
                if (tab.button != null)
                {
                    ConfigureRoundedGlass(
                        tab.button.gameObject,
                        frosted: true,
                        cornerRadius: 18f,
                        isInteractiveButton: true,
                        shadowOpacity: 0.15f,
                        shadowSpread: 5f);

                    string tabId = tab.tabId;
                    tab.button.onClick.AddListener(() => OnTabSelected(tabId));
                }
            }
        }
        UpdateTabButtonHighlight();
    }

    private void ConfigureFourStoreCategories()
    {
        resolvedCategoryButtons.Clear();
        (string id, string label)[] targetCats =
        {
            (CAT_ACCESSORIES, "Accessories"),
            (CAT_AURA,        "Aura"),
            (CAT_ENVIRONMENT, "Environment"),
            (CAT_COMPANION,   "Companion")
        };

        List<UnityEngine.UI.Button> availableButtons = new List<UnityEngine.UI.Button>();
        if (categoryButtons != null)
        {
            for (int i = 0; i < categoryButtons.Length; i++)
            {
                if (categoryButtons[i].button != null && !availableButtons.Contains(categoryButtons[i].button))
                {
                    availableButtons.Add(categoryButtons[i].button);
                }
            }
        }

        if (availableButtons.Count > 0 && availableButtons.Count < targetCats.Length)
        {
            UnityEngine.UI.Button template = availableButtons[availableButtons.Count - 1];
            if (template.transform.parent != null)
            {
                while (availableButtons.Count < targetCats.Length)
                {
                    GameObject clone = Instantiate(template.gameObject, template.transform.parent);
                    UnityEngine.UI.Button cloneBtn = clone.GetComponent<UnityEngine.UI.Button>();
                    if (cloneBtn == null) break;
                    availableButtons.Add(cloneBtn);
                }
            }
        }

        for (int i = 0; i < availableButtons.Count; i++)
        {
            UnityEngine.UI.Button btn = availableButtons[i];
            if (btn == null) continue;

            if (i < targetCats.Length)
            {
                string catId = targetCats[i].id;
                string catLabel = targetCats[i].label;

                btn.gameObject.name = catLabel;
                btn.gameObject.SetActive(true);
                btn.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
                btn.onClick.AddListener(() => OnCategorySelected(catId));

                // Non-Frosted rounded Liquid Glass category button (zero blue icon!)
                ConfigureRoundedGlass(
                    btn.gameObject,
                    frosted: true,
                    cornerRadius: 18f,
                    isInteractiveButton: true,
                    shadowOpacity: 0.16f,
                    shadowSpread: 5f);

                TextMeshProUGUI tmp = btn.GetComponentInChildren<TextMeshProUGUI>(true);
                if (tmp != null)
                {
                    tmp.text = catLabel;
                    tmp.textWrappingMode = TextWrappingModes.NoWrap;
                    tmp.enableAutoSizing = true;
                    tmp.fontSizeMin = 18f;
                    tmp.fontSizeMax = 28f;
                }

                resolvedCategoryButtons.Add(new CategoryButtonConfig
                {
                    categoryId = catId,
                    button = btn
                });
            }
            else
            {
                btn.gameObject.SetActive(false);
            }
        }

        currentCategory = CAT_ACCESSORIES;
        UpdateCategoryButtonHighlight();
    }

    private void UpdateCategoryButtonHighlight()
    {
        for (int i = 0; i < resolvedCategoryButtons.Count; i++)
        {
            UnityEngine.UI.Button btn = resolvedCategoryButtons[i].button;
            if (btn == null) continue;

            bool active = string.Equals(resolvedCategoryButtons[i].categoryId, currentCategory, StringComparison.OrdinalIgnoreCase);

            LiquidGlassUI glass = btn.GetComponent<LiquidGlassUI>();
            if (glass != null)
            {
                glass.tintStrength = active ? 0.18f : 0.00f;
                glass.tintColor = Color.white;
                glass.edgeHighlight = active ? 0.14f : 0.05f;
                glass.SyncMaterialProperties();
            }

            TextMeshProUGUI tmp = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null)
            {
                tmp.color = active ? Color.white : new Color(0.92f, 0.95f, 1f, 0.80f);
                tmp.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
            }
        }
    }

    private void UpdateTabButtonHighlight()
    {
        if (tabButtons == null) return;
        for (int i = 0; i < tabButtons.Length; i++)
        {
            UnityEngine.UI.Button btn = tabButtons[i].button;
            if (btn == null) continue;

            bool active = string.Equals(tabButtons[i].tabId, currentTab, StringComparison.OrdinalIgnoreCase);
            LiquidGlassUI glass = btn.GetComponent<LiquidGlassUI>();
            if (glass != null)
            {
                glass.tintStrength = active ? 0.18f : 0.00f;
                glass.tintColor = Color.white;
                glass.edgeHighlight = active ? 0.14f : 0.05f;
                glass.SyncMaterialProperties();
            }

            TextMeshProUGUI tmp = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null)
            {
                tmp.color = active ? Color.white : new Color(0.92f, 0.95f, 1f, 0.80f);
                tmp.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
            }
        }
    }

    // ───────────────────────────── UI Refresh ─────────────────────────────

    public void RefreshUI()
    {
        UpdatePointsDisplay();
        UpdateCategoryButtonHighlight();
        UpdateTabButtonHighlight();
        RebuildItemGrid();
    }

    private void UpdatePointsDisplay()
    {
        if (pointsText != null)
        {
            int pts = PlayerDataRepository.GetPoints();
            pointsText.text = $"{pts:N0} Coin";
        }
    }

    private void RebuildItemGrid()
    {
        foreach (var card in spawnedCards)
        {
            if (card != null)
            {
                card.SetActive(false);
                card.transform.SetParent(null);
                Destroy(card);
            }
        }
        spawnedCards.Clear();

        if (itemCardPrefab == null || itemGridContent == null) return;

        string cat = NormalizeCategoryId(currentCategory);

        if (cat == CAT_ACCESSORIES)
        {
            BuildAccessoriesGrid();
        }
        else if (cat == CAT_AURA)
        {
            BuildAuraGrid();
        }
        else if (cat == CAT_ENVIRONMENT)
        {
            BuildEnvironmentGrid();
        }
        else if (cat == CAT_COMPANION)
        {
            BuildCompanionGrid();
        }

        GlobalFontManager.ApplyGlobalFontsNow();
    }

    private static string NormalizeCategoryId(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return CAT_ACCESSORIES;
        string lower = raw.Trim().ToLowerInvariant();
        if (lower == "coral" || lower == "environment") return CAT_ENVIRONMENT;
        if (lower == "aura" || lower == "auras") return CAT_AURA;
        if (lower == "companion" || lower == "companions") return CAT_COMPANION;
        return CAT_ACCESSORIES;
    }

    // ───────────────────────────── 1. Accessories Grid ─────────────────────────────

    private void BuildAccessoriesGrid()
    {
        List<AccessoryData> accessories = PlayerDataRepository.GetAccessories();
        if (accessories == null) return;

        foreach (var acc in accessories)
        {
            if (acc == null) continue;
            GameObject cardObj = Instantiate(itemCardPrefab, itemGridContent);
            StoreItemCard card = cardObj.GetComponent<StoreItemCard>();
            if (card != null)
            {
                PopulateAccessoryCard(card, acc);
            }
            spawnedCards.Add(cardObj);
        }
    }

    private void PopulateAccessoryCard(StoreItemCard card, AccessoryData acc)
    {
        card.accessoryId = acc.accessoryId;
        ClearInitialsIconFromCard(card);

        if (card.nameText != null)
            card.nameText.text = acc.displayName;

        if (card.iconImage != null)
        {
            Sprite icon = GetIconForAccessory(acc.accessoryId);
            if (icon != null)
            {
                card.iconImage.sprite = icon;
                card.iconImage.color = Color.white;
            }
            else
            {
                card.iconImage.sprite = null;
                card.iconImage.color = new Color(1f, 1f, 1f, 0.25f);
            }
        }

        bool canBuy = !acc.isOwned;
        if (acc.isOwned)
        {
            if (card.priceText != null) card.priceText.text = "";
            if (card.buyButtonText != null) card.buyButtonText.text = "Owned";
            if (card.buyButton != null) card.buyButton.interactable = false;
        }
        else
        {
            if (card.priceText != null) card.priceText.text = acc.price.ToString("N0");
            if (card.buyButtonText != null) card.buyButtonText.text = "Beli";
            if (card.buyButton != null)
            {
                card.buyButton.interactable = true;
                string accId = acc.accessoryId;
                card.buyButton.onClick.AddListener(() => OnBuyAccessoryClicked(accId));
            }
        }

        StyleItemCardAsNonFrostedGlass(card, canBuy);
    }

    // ───────────────────────────── 2. Aura Grid ─────────────────────────────

    private void BuildAuraGrid()
    {
        string equippedAuraId = PlayerDataRepository.GetSelectedAuraId();

        GameObject defaultCardObj = Instantiate(itemCardPrefab, itemGridContent);
        StoreItemCard defaultCard = defaultCardObj.GetComponent<StoreItemCard>();
        if (defaultCard != null)
        {
            PopulateDefaultAuraCard(defaultCard, equippedAuraId);
        }
        spawnedCards.Add(defaultCardObj);

        if (AuraCatalogConfig.Instance == null || AuraCatalogConfig.Instance.items == null)
            return;

        foreach (var aura in AuraCatalogConfig.Instance.items)
        {
            if (aura == null || aura.prefab == null) continue;

            GameObject cardObj = Instantiate(itemCardPrefab, itemGridContent);
            StoreItemCard card = cardObj.GetComponent<StoreItemCard>();
            if (card != null)
            {
                PopulateAuraCard(card, aura, equippedAuraId);
            }
            spawnedCards.Add(cardObj);
        }
    }

    private void PopulateDefaultAuraCard(StoreItemCard card, string equippedAuraId)
    {
        card.accessoryId = AuraCatalogConfig.DEFAULT_AURA_ID;
        ClearInitialsIconFromCard(card);

        if (card.nameText != null)
            card.nameText.text = "Default Aura";

        if (card.iconImage != null)
        {
            Sprite preview = CoralPreviewGenerator.GetOrCreateAuraPreview(null);
            card.iconImage.sprite = preview;
            card.iconImage.color = Color.white;
        }

        bool isEquipped = string.IsNullOrEmpty(equippedAuraId) ||
                          string.Equals(equippedAuraId, AuraCatalogConfig.DEFAULT_AURA_ID, StringComparison.OrdinalIgnoreCase);

        if (card.priceText != null)
            card.priceText.text = "Bawaan Ikan";

        if (card.buyButtonText != null)
            card.buyButtonText.text = isEquipped ? "Terpasang" : "Pakai";

        if (card.buyButton != null)
        {
            card.buyButton.interactable = !isEquipped;
            if (!isEquipped)
            {
                card.buyButton.onClick.AddListener(() => OnEquipAuraClicked(AuraCatalogConfig.DEFAULT_AURA_ID, "Default Aura"));
            }
        }

        StyleItemCardAsNonFrostedGlass(card, !isEquipped);
    }

    private void PopulateAuraCard(StoreItemCard card, AuraCatalogItem aura, string equippedAuraId)
    {
        card.accessoryId = aura.auraId;
        ClearInitialsIconFromCard(card);

        if (card.nameText != null)
            card.nameText.text = aura.displayName;

        if (card.iconImage != null)
        {
            Sprite preview = CoralPreviewGenerator.GetOrCreateAuraPreview(aura);
            if (preview != null)
            {
                card.iconImage.sprite = preview;
                card.iconImage.color = Color.white;
            }
            else
            {
                card.iconImage.sprite = null;
                card.iconImage.color = aura.accentColor;
            }
        }

        bool isOwned = PlayerDataRepository.IsAuraOwned(aura.auraId);
        bool isEquipped = isOwned && string.Equals(equippedAuraId, aura.auraId, StringComparison.OrdinalIgnoreCase);
        bool interactable = !isEquipped;

        if (isOwned)
        {
            if (card.priceText != null) card.priceText.text = "Owned";
            if (card.buyButtonText != null) card.buyButtonText.text = isEquipped ? "Terpasang" : "Pakai";
            if (card.buyButton != null)
            {
                card.buyButton.interactable = !isEquipped;
                if (!isEquipped)
                {
                    string aid = aura.auraId;
                    string aname = aura.displayName;
                    card.buyButton.onClick.AddListener(() => OnEquipAuraClicked(aid, aname));
                }
            }
        }
        else
        {
            if (card.priceText != null) card.priceText.text = aura.price.ToString("N0");
            if (card.buyButtonText != null) card.buyButtonText.text = "Beli";
            if (card.buyButton != null)
            {
                card.buyButton.interactable = true;
                string aid = aura.auraId;
                card.buyButton.onClick.AddListener(() => OnBuyAuraClicked(aid));
            }
        }

        StyleItemCardAsNonFrostedGlass(card, interactable);
    }

    // ───────────────────────────── 3. Environment Grid ─────────────────────────────

    private void BuildEnvironmentGrid()
    {
        if (CoralCatalogConfig.Instance == null || CoralCatalogConfig.Instance.items == null)
            return;

        foreach (var envItem in CoralCatalogConfig.Instance.items)
        {
            if (envItem == null || envItem.prefab == null) continue;

            GameObject cardObj = Instantiate(itemCardPrefab, itemGridContent);
            StoreItemCard card = cardObj.GetComponent<StoreItemCard>();
            if (card != null)
            {
                PopulateEnvironmentCard(card, envItem);
            }
            spawnedCards.Add(cardObj);
        }
    }

    private void PopulateEnvironmentCard(StoreItemCard card, CoralCatalogItem envItem)
    {
        card.accessoryId = envItem.coralId;

        if (card.nameText != null)
            card.nameText.text = envItem.displayName;

        ApplyInitialsIconToCard(card, envItem.displayName);

        if (card.priceText != null) card.priceText.text = envItem.price.ToString("N0");
        if (card.buyButtonText != null) card.buyButtonText.text = "Beli";
        if (card.buyButton != null)
        {
            card.buyButton.interactable = true;
            string cid = envItem.coralId;
            card.buyButton.onClick.AddListener(() => OnBuyEnvironmentClicked(cid));
        }

        StyleItemCardAsNonFrostedGlass(card, true);
    }

    // ───────────────────────────── 4. Companion Grid (- 99 + Batch Buy / 80% Refund) ─────────────────────────────

    private void BuildCompanionGrid()
    {
        if (CompanionCatalogConfig.Instance == null || CompanionCatalogConfig.Instance.items == null)
            return;

        foreach (var comp in CompanionCatalogConfig.Instance.items)
        {
            if (comp == null || comp.prefab == null) continue;

            GameObject cardObj = Instantiate(itemCardPrefab, itemGridContent);
            StoreItemCard card = cardObj.GetComponent<StoreItemCard>();
            if (card != null)
            {
                PopulateCompanionCard(card, comp);
            }
            spawnedCards.Add(cardObj);
        }
    }

    private void PopulateCompanionCard(StoreItemCard card, CompanionCatalogItem comp)
    {
        card.accessoryId = comp.companionId;

        if (card.nameText != null)
            card.nameText.text = comp.displayName;

        ApplyInitialsIconToCard(card, comp.displayName);

        // Adjust card sub-element vertical positions cleanly so Name, Price, Stepper (- 99 +), and BtnBuy never overlap
        if (card.iconImage != null)
        {
            RectTransform iconRt = card.iconImage.rectTransform;
            iconRt.anchoredPosition = new Vector2(0f, 76f);
            iconRt.sizeDelta = new Vector2(92f, 92f);
        }
        if (card.nameText != null)
        {
            RectTransform nameRt = card.nameText.rectTransform;
            nameRt.anchoredPosition = new Vector2(0f, 10f);
            nameRt.sizeDelta = new Vector2(204f, 34f);
        }
        if (card.priceText != null)
        {
            RectTransform priceRt = card.priceText.rectTransform;
            priceRt.anchoredPosition = new Vector2(0f, -24f);
            priceRt.sizeDelta = new Vector2(204f, 28f);
        }
        if (card.buyButton != null)
        {
            RectTransform buyRt = card.buyButton.GetComponent<RectTransform>();
            buyRt.anchoredPosition = new Vector2(0f, -114f);
            buyRt.sizeDelta = new Vector2(174f, 36f);
        }

        int ownedCount = PlayerDataRepository.GetCompanionOwnedCount(comp.companionId);
        if (!stagedCompanionCounts.TryGetValue(comp.companionId, out int stagedCount))
        {
            stagedCount = ownedCount;
            stagedCompanionCounts[comp.companionId] = stagedCount;
        }
        stagedCount = Mathf.Clamp(stagedCount, 0, PlayerDataRepository.MAX_COMPANION_COUNT);
        stagedCompanionCounts[comp.companionId] = stagedCount;

        // Build - 99 + Stepper Row above BtnBuy
        GameObject stepperGo = new GameObject("CompanionStepper", typeof(RectTransform));
        stepperGo.layer = card.gameObject.layer;
        stepperGo.transform.SetParent(card.transform, false);
        RectTransform stepRt = stepperGo.GetComponent<RectTransform>();
        stepRt.anchorMin = new Vector2(0.5f, 0.5f);
        stepRt.anchorMax = new Vector2(0.5f, 0.5f);
        stepRt.pivot = new Vector2(0.5f, 0.5f);
        stepRt.anchoredPosition = new Vector2(0f, -66f);
        stepRt.sizeDelta = new Vector2(176f, 34f);

        UnityEngine.UI.Button minusBtn = CreateCompanionStepperButton("BtnMinus", stepperGo.transform, "-", new Vector2(-58f, 0f));
        TextMeshProUGUI countLbl = CreateCompanionStepperCountLabel(stepperGo.transform);
        UnityEngine.UI.Button plusBtn = CreateCompanionStepperButton("BtnPlus", stepperGo.transform, "+", new Vector2(58f, 0f));

        void SyncCardState()
        {
            int curOwned = PlayerDataRepository.GetCompanionOwnedCount(comp.companionId);
            int curStaged = stagedCompanionCounts.TryGetValue(comp.companionId, out int s) ? s : curOwned;
            curStaged = Mathf.Clamp(curStaged, 0, PlayerDataRepository.MAX_COMPANION_COUNT);
            stagedCompanionCounts[comp.companionId] = curStaged;

            int delta = curStaged - curOwned;
            if (countLbl != null)
            {
                countLbl.text = curStaged.ToString();
            }

            if (minusBtn != null) minusBtn.interactable = curStaged > 0;
            if (plusBtn != null) plusBtn.interactable = curStaged < PlayerDataRepository.MAX_COMPANION_COUNT;

            bool canApply = delta != 0;
            if (card.priceText != null)
            {
                if (delta > 0)
                {
                    int totalCost = delta * comp.price;
                    card.priceText.text = $"Total: {totalCost:N0}";
                }
                else if (delta < 0)
                {
                    int unitRefund = Mathf.Max(0, Mathf.RoundToInt(comp.price * 0.8f));
                    int refund = (-delta) * unitRefund;
                    card.priceText.text = $"+{refund:N0} (80%)";
                }
                else
                {
                    card.priceText.text = curOwned > 0
                        ? $"{comp.price:N0} (Milik: {curOwned})"
                        : comp.price.ToString("N0");
                }
            }

            if (card.buyButtonText != null)
            {
                if (delta > 0) card.buyButtonText.text = $"Beli +{delta}";
                else if (delta < 0) card.buyButtonText.text = $"Kurangi {delta}";
                else card.buyButtonText.text = curOwned > 0 ? $"Milik: {curOwned}" : "Pilih +/-";
            }

            if (card.buyButton != null)
            {
                card.buyButton.interactable = canApply;
                card.buyButton.onClick.RemoveAllListeners();
                if (canApply)
                {
                    string cid = comp.companionId;
                    int applyDelta = delta;
                    card.buyButton.onClick.AddListener(() => OnApplyCompanionDeltaClicked(cid, applyDelta));
                }
            }

            StyleItemCardAsNonFrostedGlass(card, canApply);
        }

        if (minusBtn != null)
        {
            minusBtn.onClick.AddListener(() =>
            {
                int cur = stagedCompanionCounts.TryGetValue(comp.companionId, out int v) ? v : ownedCount;
                if (cur > 0)
                {
                    stagedCompanionCounts[comp.companionId] = cur - 1;
                    if (AudioManager.Instance != null) AudioManager.Instance.PlayUISelect();
                    SyncCardState();
                }
            });
        }

        if (plusBtn != null)
        {
            plusBtn.onClick.AddListener(() =>
            {
                int cur = stagedCompanionCounts.TryGetValue(comp.companionId, out int v) ? v : ownedCount;
                if (cur < PlayerDataRepository.MAX_COMPANION_COUNT)
                {
                    stagedCompanionCounts[comp.companionId] = cur + 1;
                    if (AudioManager.Instance != null) AudioManager.Instance.PlayUISelect();
                    SyncCardState();
                }
            });
        }

        SyncCardState();
    }

    private UnityEngine.UI.Button CreateCompanionStepperButton(string objName, Transform parent, string symbol, Vector2 anchoredPos)
    {
        GameObject btnGo = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
        btnGo.layer = parent.gameObject.layer;
        btnGo.transform.SetParent(parent, false);

        RectTransform rt = btnGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(40f, 32f);

        ConfigureRoundedGlass(
            btnGo,
            frosted: true,
            cornerRadius: 11f,
            isInteractiveButton: true,
            shadowOpacity: 0.16f,
            shadowSpread: 4f,
            shadowPad: 8f,
            tintStrength: 0.08f,
            tintColor: Color.white);

        GameObject txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtGo.layer = btnGo.layer;
        txtGo.transform.SetParent(btnGo.transform, false);
        RectTransform txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
        if (pointsText != null && pointsText.font != null) tmp.font = pointsText.font;
        tmp.text = symbol;
        tmp.fontSize = 22f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;

        return btnGo.GetComponent<UnityEngine.UI.Button>();
    }

    private TextMeshProUGUI CreateCompanionStepperCountLabel(Transform parent)
    {
        GameObject boxGo = new GameObject("CountBox", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        boxGo.layer = parent.gameObject.layer;
        boxGo.transform.SetParent(parent, false);

        RectTransform rt = boxGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(68f, 32f);

        ConfigureRoundedGlass(
            boxGo,
            frosted: true,
            cornerRadius: 10f,
            isInteractiveButton: false,
            shadowOpacity: 0.12f,
            shadowSpread: 3f,
            shadowPad: 6f);

        GameObject txtGo = new GameObject("Count_TMP", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtGo.layer = boxGo.layer;
        txtGo.transform.SetParent(boxGo.transform, false);
        RectTransform txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
        if (pointsText != null && pointsText.font != null) tmp.font = pointsText.font;
        tmp.text = "0";
        tmp.fontSize = 20f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    private void ApplyInitialsIconToCard(StoreItemCard card, string displayName)
    {
        if (card == null || card.iconImage == null) return;

        card.iconImage.sprite = null;
        card.iconImage.color = new Color(1f, 1f, 1f, 0f);
        card.iconImage.raycastTarget = false;

        Transform existingBadge = card.iconImage.transform.Find("InitialIconBadge");
        GameObject badgeGo;
        if (existingBadge == null)
        {
            badgeGo = new GameObject("InitialIconBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            badgeGo.layer = card.iconImage.gameObject.layer;
            badgeGo.transform.SetParent(card.iconImage.transform, false);

            RectTransform bRt = badgeGo.GetComponent<RectTransform>();
            bRt.anchorMin = Vector2.zero;
            bRt.anchorMax = Vector2.one;
            bRt.offsetMin = new Vector2(6f, 6f);
            bRt.offsetMax = new Vector2(-6f, -6f);

            ConfigureRoundedGlass(
                badgeGo,
                frosted: true,
                cornerRadius: 20f,
                isInteractiveButton: false,
                shadowOpacity: 0.14f,
                shadowSpread: 4f,
                shadowPad: 8f,
                tintStrength: 0.06f,
                tintColor: Color.white);
        }
        else
        {
            badgeGo = existingBadge.gameObject;
            badgeGo.SetActive(true);
        }

        Transform existingTxt = badgeGo.transform.Find("InitialIcon_TMP");
        TextMeshProUGUI tmp;
        if (existingTxt == null)
        {
            GameObject txtGo = new GameObject("InitialIcon_TMP", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            txtGo.layer = badgeGo.layer;
            txtGo.transform.SetParent(badgeGo.transform, false);

            RectTransform tRt = txtGo.GetComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = Vector2.zero;

            tmp = txtGo.GetComponent<TextMeshProUGUI>();
            if (pointsText != null && pointsText.font != null) tmp.font = pointsText.font;
        }
        else
        {
            tmp = existingTxt.GetComponent<TextMeshProUGUI>();
        }

        if (tmp != null)
        {
            tmp.text = GetTwoCharacterInitials(displayName);
            tmp.fontSize = 40f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1f, 1f, 1f, 0.97f);
            tmp.raycastTarget = false;
        }
    }

    private static void ClearInitialsIconFromCard(StoreItemCard card)
    {
        if (card == null || card.iconImage == null) return;
        Transform existingBadge = card.iconImage.transform.Find("InitialIconBadge");
        if (existingBadge != null)
        {
            existingBadge.gameObject.SetActive(false);
        }
    }

    private static string GetTwoCharacterInitials(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return "??";

        string cleaned = displayName.Replace("(", " ").Replace(")", " ").Replace("_", " ").Replace("-", " ").Trim();
        string[] parts = cleaned.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
        {
            return (char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[1][0]));
        }

        string single = parts.Length == 1 ? parts[0] : cleaned;
        if (single.Length >= 2)
        {
            return single.Substring(0, 2).ToUpperInvariant();
        }
        return single.ToUpperInvariant();
    }

    // ───────────────────────────── Category & Tab ─────────────────────────────

    private void OnCategorySelected(string categoryId)
    {
        currentCategory = NormalizeCategoryId(categoryId);
        stagedCompanionCounts.Clear();
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUISelect();
        }
        UpdateCategoryButtonHighlight();
        RebuildItemGrid();
    }

    private void OnTabSelected(string tabId)
    {
        currentTab = tabId != null ? tabId.Trim() : "semua";
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUISelect();
        }
        UpdateTabButtonHighlight();
        RebuildItemGrid();
    }

    // ───────────────────────────── Purchase & Equip Flows ─────────────────────────────

    private void OnBuyAccessoryClicked(string accessoryId)
    {
        AccessoryData acc = PlayerDataRepository.FindAccessory(accessoryId);
        if (acc == null) return;

        if (acc.isOwned)
        {
            ShowFeedback("Aksesoris ini sudah kamu miliki!");
            return;
        }
        if (PlayerDataRepository.GetPoints() < acc.price)
        {
            ShowFeedback("Points tidak cukup!");
            return;
        }

        pendingPurchaseId = accessoryId;
        pendingPurchaseKind = PendingPurchaseKind.Accessory;
        OpenConfirmationDialog($"Beli {acc.displayName} seharga {acc.price:N0} points?");
    }

    private void OnBuyAuraClicked(string auraId)
    {
        AuraCatalogItem aura = AuraCatalogConfig.Instance != null ? AuraCatalogConfig.Instance.FindById(auraId) : null;
        if (aura == null) return;

        if (PlayerDataRepository.IsAuraOwned(aura.auraId))
        {
            OnEquipAuraClicked(aura.auraId, aura.displayName);
            return;
        }
        if (PlayerDataRepository.GetPoints() < aura.price)
        {
            ShowFeedback("Points tidak cukup!");
            return;
        }

        pendingPurchaseId = auraId;
        pendingPurchaseKind = PendingPurchaseKind.Aura;
        OpenConfirmationDialog($"Beli & pasang {aura.displayName} di ikanmu seharga {aura.price:N0} coin?");
    }

    private void OnEquipAuraClicked(string auraId, string auraDisplayName)
    {
        if (!PlayerDataRepository.IsAuraOwned(auraId))
        {
            ShowFeedback("Aura ini belum dibeli!");
            return;
        }

        PlayerDataRepository.SaveSelectedAura(auraId);
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUISelect();
        }
        ShowFeedback($"{auraDisplayName} dipasang ke ikan!");
        RefreshUI();
    }

    private void OnBuyEnvironmentClicked(string coralId)
    {
        CoralCatalogItem envItem = CoralCatalogConfig.Instance != null ? CoralCatalogConfig.Instance.FindById(coralId) : null;
        if (envItem == null) return;

        if (PlayerDataRepository.GetPoints() < envItem.price)
        {
            ShowFeedback("Points tidak cukup!");
            return;
        }

        pendingPurchaseId = coralId;
        pendingPurchaseKind = PendingPurchaseKind.Environment;
        OpenConfirmationDialog($"Beli {envItem.displayName} seharga {envItem.price:N0} coin & langsung pasang di batu?");
    }

    private void OnApplyCompanionDeltaClicked(string companionId, int delta)
    {
        if (delta == 0) return;

        CompanionCatalogItem comp = CompanionCatalogConfig.Instance != null
            ? CompanionCatalogConfig.Instance.FindById(companionId)
            : null;
        if (comp == null) return;

        int ownedCount = PlayerDataRepository.GetCompanionOwnedCount(comp.companionId);

        if (delta > 0)
        {
            int allowed = Mathf.Min(delta, PlayerDataRepository.MAX_COMPANION_COUNT - ownedCount);
            if (allowed <= 0)
            {
                ShowFeedback("Jumlah companion sudah maksimal (99)!");
                return;
            }
            int cost = allowed * comp.price;
            if (PlayerDataRepository.GetPoints() < cost)
            {
                ShowFeedback("Points tidak cukup!");
                return;
            }

            pendingPurchaseId = companionId;
            pendingPurchaseKind = PendingPurchaseKind.Companion;
            pendingCompanionDelta = allowed;
            OpenConfirmationDialog($"Beli +{allowed} {comp.displayName} seharga {cost:N0} coin untuk mengisi Aquarium?");
        }
        else
        {
            int removeCount = Mathf.Min(ownedCount, -delta);
            if (removeCount <= 0) return;

            int unitRefund = Mathf.Max(0, Mathf.RoundToInt(comp.price * 0.8f));
            int totalRefund = removeCount * unitRefund;

            pendingPurchaseId = companionId;
            pendingPurchaseKind = PendingPurchaseKind.Companion;
            pendingCompanionDelta = -removeCount;
            OpenConfirmationDialog($"Kurangi {removeCount} {comp.displayName} & terima kembali +{totalRefund:N0} coin (80%)?");
        }
    }

    private void OpenConfirmationDialog(string prompt)
    {
        if (confirmationPanel != null)
            confirmationPanel.SetActive(true);

        if (confirmationText != null)
            confirmationText.text = prompt;
    }

    private void HideConfirmation()
    {
        if (confirmationPanel != null)
            confirmationPanel.SetActive(false);

        pendingPurchaseId = null;
        pendingPurchaseKind = PendingPurchaseKind.None;
        pendingCompanionDelta = 0;
    }

    private void OnConfirmYes()
    {
        if (isPurchaseInFlight) return;

        if (string.IsNullOrEmpty(pendingPurchaseId) || pendingPurchaseKind == PendingPurchaseKind.None)
        {
            HideConfirmation();
            return;
        }

        string targetId = pendingPurchaseId;
        PendingPurchaseKind kind = pendingPurchaseKind;

        if (kind == PendingPurchaseKind.Environment)
        {
            HideConfirmation();
            PurchaseResult envRes = PlayerDataRepository.PurchaseCoral(targetId, out CoralCatalogItem boughtEnv);
            if (envRes == PurchaseResult.Success && boughtEnv != null)
            {
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.PlayPurchaseSuccess();
                }

                TransitionToEnvironmentPlacement(boughtEnv);
            }
            else if (envRes == PurchaseResult.InsufficientPoints)
            {
                ShowFeedback("Points tidak cukup!");
                RefreshUI();
            }
            else
            {
                ShowFeedback("Item Environment tidak ditemukan.");
            }
            return;
        }

        if (kind == PendingPurchaseKind.Aura)
        {
            HideConfirmation();
            PurchaseResult auraRes = PlayerDataRepository.PurchaseAura(targetId, out AuraCatalogItem boughtAura);
            if (auraRes == PurchaseResult.Success && boughtAura != null)
            {
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.PlayPurchaseSuccess();
                }
                ShowFeedback($"{boughtAura.displayName} berhasil dibeli & dipasang ke ikan!");
                RefreshUI();
            }
            else if (auraRes == PurchaseResult.InsufficientPoints)
            {
                ShowFeedback("Points tidak cukup!");
                RefreshUI();
            }
            else if (auraRes == PurchaseResult.AlreadyOwned)
            {
                ShowFeedback("Aura ini sudah kamu miliki!");
                RefreshUI();
            }
            else
            {
                ShowFeedback("Aura tidak ditemukan.");
            }
            return;
        }

        if (kind == PendingPurchaseKind.Companion)
        {
            int deltaToApply = pendingCompanionDelta;
            HideConfirmation();
            PurchaseResult compRes = PlayerDataRepository.ApplyCompanionQuantityDelta(
                targetId,
                deltaToApply,
                out CompanionCatalogItem boughtComp,
                out int coinDelta);

            if (compRes == PurchaseResult.Success && boughtComp != null)
            {
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.PlayPurchaseSuccess();
                }

                stagedCompanionCounts[boughtComp.companionId] = PlayerDataRepository.GetCompanionOwnedCount(boughtComp.companionId);
                if (deltaToApply > 0)
                {
                    ShowFeedback($"+{deltaToApply} {boughtComp.displayName} berhasil dibeli & masuk ke Aquarium!");
                }
                else
                {
                    ShowFeedback($"{-deltaToApply} {boughtComp.displayName} dikurangi! +{coinDelta:N0} Coin (80%) dikembalikan.");
                }
                RefreshUI();
            }
            else if (compRes == PurchaseResult.InsufficientPoints)
            {
                ShowFeedback("Points tidak cukup!");
                RefreshUI();
            }
            else if (compRes == PurchaseResult.AlreadyOwned)
            {
                ShowFeedback("Companion ini sudah maksimal (99)!");
                RefreshUI();
            }
            else
            {
                ShowFeedback("Companion tidak ditemukan.");
            }
            return;
        }

        // Accessory Purchase Flow
        isPurchaseInFlight = true;
        if (btnConfirmYes != null) btnConfirmYes.interactable = false;
        if (btnConfirmNo != null) btnConfirmNo.interactable = false;

        PlayerDataRepository.PurchaseAccessoryAsync(targetId, (result, serverMessage) =>
        {
            isPurchaseInFlight = false;
            if (btnConfirmYes != null) btnConfirmYes.interactable = true;
            if (btnConfirmNo != null) btnConfirmNo.interactable = true;

            if (this == null || !isActiveAndEnabled) return;

            HideConfirmation();

            switch (result)
            {
                case PurchaseResult.Success:
                    if (AudioManager.Instance != null)
                    {
                        AudioManager.Instance.PlayPurchaseSuccess();
                    }
                    ShowFeedback("Berhasil dibeli!");
                    RefreshUI();
                    break;

                case PurchaseResult.InsufficientPoints:
                    ShowFeedback("Points tidak cukup!");
                    RefreshUI();
                    break;

                case PurchaseResult.AlreadyOwned:
                    ShowFeedback("Aksesoris ini sudah kamu miliki!");
                    RefreshUI();
                    break;

                case PurchaseResult.NotFound:
                    ShowFeedback("Aksesoris tidak ditemukan.");
                    break;

                case PurchaseResult.ServerError:
                    ShowFeedback(!string.IsNullOrEmpty(serverMessage) ? serverMessage : "Pembelian gagal di server.");
                    break;
            }
        });
    }

    private void TransitionToEnvironmentPlacement(CoralCatalogItem boughtEnv)
    {
        string targetAquariumName = !string.IsNullOrEmpty(backSceneName) ? backSceneName : "Aquarium";
        Scene aquariumScene = SceneManager.GetSceneByName(targetAquariumName);

        if (aquariumScene.IsValid() && aquariumScene.isLoaded && SceneManager.sceneCount > 1)
        {
            RestoreAquariumHud();

            AquariumCoralPlacementController placementCtrl = FindFirstObjectByType<AquariumCoralPlacementController>();
            if (placementCtrl != null)
            {
                placementCtrl.BeginNewPurchasePlacement(boughtEnv.coralId, boughtEnv.price);
            }
            else
            {
                CoralPlacementSession.SetPendingPurchase(boughtEnv.coralId, boughtEnv.price);
            }

            CloseStoreOverlay();
            return;
        }

        CoralPlacementSession.SetPendingPurchase(boughtEnv.coralId, boughtEnv.price);
        SceneManager.LoadScene(targetAquariumName);
    }

    private void OnConfirmNo()
    {
        HideConfirmation();
    }

    // ───────────────────────────── Navigation ─────────────────────────────

    private void OnCloseClicked()
    {
        CloseStoreOverlay();
    }

    private void OnTestModeAddMoneyClicked()
    {
        PlayerDataRepository.AddPoints(100000);
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayPurchaseSuccess();
        }
        UpdatePointsDisplay();
        ShowFeedback("Test Mode: +100,000 Coin ditambahkan!");
    }

    private void CloseStoreOverlay()
    {
        if (isClosingOverlay) return;
        isClosingOverlay = true;

        RestoreAquariumHud();

        string targetAquariumName = !string.IsNullOrEmpty(backSceneName) ? backSceneName : "Aquarium";
        Scene aquariumScene = SceneManager.GetSceneByName(targetAquariumName);

        if (aquariumScene.IsValid() && aquariumScene.isLoaded && SceneManager.sceneCount > 1)
        {
            SceneManager.SetActiveScene(aquariumScene);
            SceneManager.UnloadSceneAsync(gameObject.scene);
        }
        else if (!string.IsNullOrEmpty(targetAquariumName))
        {
            SceneManager.LoadScene(targetAquariumName);
        }
    }

    // ───────────────────────────── Feedback ─────────────────────────────

    private void ShowFeedback(string message)
    {
        if (feedbackText == null) return;

        feedbackText.text = message;
        feedbackText.gameObject.SetActive(true);

        if (feedbackCoroutine != null)
            StopCoroutine(feedbackCoroutine);

        feedbackCoroutine = StartCoroutine(HideFeedbackAfterDelay());
    }

    private System.Collections.IEnumerator HideFeedbackAfterDelay()
    {
        yield return new WaitForSeconds(feedbackDuration);
        HideFeedback();
    }

    private void HideFeedback()
    {
        if (feedbackText != null)
            feedbackText.gameObject.SetActive(false);
    }

    // ───────────────────────────── Helpers ─────────────────────────────

    private Sprite GetIconForAccessory(string accessoryId)
    {
        if (accessoryIcons == null) return null;
        foreach (var config in accessoryIcons)
        {
            if (string.Equals(config.accessoryId, accessoryId, StringComparison.OrdinalIgnoreCase))
            {
                return config.icon;
            }
        }
        return null;
    }
}
