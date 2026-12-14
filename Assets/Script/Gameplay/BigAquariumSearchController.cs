using System.Collections;
using Endowment.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Controls Big Aquarium's Minimalist Liquid Glass HUD (matching Personal Aquarium):
/// - Top-left dropdown toggle button with inverted '^' chevron symbol.
/// - Dropdown menu containing 3 Liquid Glass pill buttons:
///   1. Hide Name (toggles all fish floating owner names & tier badges hidden/visible)
///   2. Search (toggles the Liquid Glass donor search bar)
///   3. Back (returns to MainMenu)
/// - Camera Follow & Inspect HUD (OwnerInfoCard & Lepas Fokus button) styled in Liquid Glass.
/// </summary>
public class BigAquariumSearchController : MonoBehaviour
{
    [Header("Core References")]
    [SerializeField] private BigAquariumManager bigAquariumManager;
    [SerializeField] private RectTransform aquariumArea;
    [SerializeField] private Camera cam2D;

    [Header("Top-Left Menu & Search UI (In Hierarchy)")]
    [SerializeField] private GameObject gearPanelRoot;
    [SerializeField] private GameObject gearMenuBackground;
    [SerializeField] private GameObject searchInputContainer;
    [SerializeField] private TMP_InputField searchInputField;
    [SerializeField] private Button searchSubmitButton;
    [SerializeField] private TextMeshProUGUI searchFeedbackText;

    [Header("Menu Buttons (Auto-resolved if null)")]
    [SerializeField] private Button menuToggleButton;
    [SerializeField] private Button hideNameButton;
    [SerializeField] private Button searchToggleButton;
    [SerializeField] private Button backButton;
    [SerializeField] private string backSceneName = "MainMenu";

    [Header("Inspect / Follow UI (In Hierarchy)")]
    [SerializeField] private GameObject inspectPanelRoot;
    [SerializeField] private TextMeshProUGUI inspectOwnerNameText;
    [SerializeField] private TextMeshProUGUI inspectTierText;
    [SerializeField] private Button releaseFocusButton;

    [Header("Camera Follow Settings (Opsi A)")]
    [SerializeField] private float fullAquariumOrthoSize = 129f;
    [SerializeField] private float inspectFollowOrthoSize = 72f;
    [SerializeField] private Vector2 defaultCam2DPosition = new Vector2(-389f, 120f);
    [SerializeField] private float followSmoothSpeed = 5.5f;

    [Header("Full 3D Camera Follow Mode")]
    [SerializeField] public bool useFull3DWorldMode = false;
    [SerializeField] public Camera cam3D;
    [SerializeField] public float overviewFov3D = 76f;
    [SerializeField] public float inspectFov3D = 55f;
    [SerializeField] public float inspectDistance3D = 1.65f;

    private AquariumFish inspectedFish;
    private RectTransform inspectedFishRect;
    private bool isInspecting = false;
    private bool isReturningToOverview = false;
    private Coroutine feedbackCoroutine;
    private Vector3 defaultCam3DPos;
    private Quaternion defaultCam3DRot;
    private bool captured3DOverview = false;

    // Menu & Hide Name runtime state
    private RectTransform chevronLabelRect;
    private LiquidGlassUI menuToggleGlass;
    private LiquidGlassUI hideNameGlass;
    private TextMeshProUGUI hideNameLabel;
    private LiquidGlassUI searchMenuBtnGlass;
    private TMP_FontAsset sharedFont;

    public bool IsInspecting => isInspecting;
    public AquariumFish InspectedFish => inspectedFish;

    private void Awake()
    {
        AquariumFish.SetGlobalHideAllNames(false);

        if (bigAquariumManager == null)
        {
            bigAquariumManager = FindFirstObjectByType<BigAquariumManager>();
        }

        if (aquariumArea == null && bigAquariumManager != null)
        {
            aquariumArea = bigAquariumManager.aquariumArea;
        }

        if (cam2D == null)
        {
            GameObject c2dObj = GameObject.Find("2d camera");
            if (c2dObj != null) cam2D = c2dObj.GetComponent<Camera>();
        }

        if (cam3D == null) cam3D = Camera.main;
        if (cam3D != null && !captured3DOverview)
        {
            defaultCam3DPos = cam3D.transform.position;
            defaultCam3DRot = cam3D.transform.rotation;
            overviewFov3D = cam3D.fieldOfView;
            captured3DOverview = true;
        }

        SetupAndStyleLiquidGlassHUD();

        if (searchSubmitButton != null)
        {
            searchSubmitButton.onClick = new Button.ButtonClickedEvent();
            searchSubmitButton.onClick.AddListener(ExecuteSearch);
        }

        if (searchInputField != null)
        {
            searchInputField.onSubmit.AddListener(_ => ExecuteSearch());
        }

        if (releaseFocusButton != null)
        {
            releaseFocusButton.onClick = new Button.ButtonClickedEvent();
            releaseFocusButton.onClick.AddListener(ReleaseFocus);
        }

        if (gearMenuBackground != null)
        {
            gearMenuBackground.SetActive(false);
        }

        if (searchInputContainer != null)
        {
            searchInputContainer.SetActive(false);
        }

        if (inspectPanelRoot != null)
        {
            inspectPanelRoot.SetActive(false);
        }

        if (searchFeedbackText != null)
        {
            searchFeedbackText.gameObject.SetActive(false);
        }

        SyncChevronOrientation();
        SyncHideNameButtonVisual();
    }

    private void OnDisable()
    {
        if (inspectedFish != null)
        {
            inspectedFish.SetOwnerNameVisible(true);
        }

        inspectedFish = null;
        inspectedFishRect = null;
        isInspecting = false;
        isReturningToOverview = false;
        FishMovement.InspectedFish = null;

        if (aquariumArea != null)
        {
            aquariumArea.localScale = Vector3.one;
            aquariumArea.anchoredPosition = Vector2.zero;
        }

        if (inspectPanelRoot != null)
        {
            inspectPanelRoot.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        AquariumFish.SetGlobalHideAllNames(false);
    }

    // ───────────────────────────── Liquid Glass HUD Styling & Wiring ─────────────────────────────

    private void SetupAndStyleLiquidGlassHUD()
    {
        ResolveSharedFont();

        // 1. Resolve & style Top-Left Menu Button (Gear_Button -> Inverted '^' Liquid Glass Pill)
        if (menuToggleButton == null && gearPanelRoot != null)
        {
            Transform gearTr = gearPanelRoot.transform.Find("Gear_Button");
            if (gearTr != null) menuToggleButton = gearTr.GetComponent<Button>();
        }

        if (menuToggleButton != null)
        {
            menuToggleGlass = ApplyLiquidGlass(menuToggleButton.gameObject, LiquidGlassUI.GlassPreset.FrostedGlass,
                autoPill: true, interactiveButton: true);
            EnsureButtonSound(menuToggleButton.gameObject);

            // Replace old gear icon with clean inverted '^' chevron label
            TextMeshProUGUI chevronTmp = GetOrCreateButtonLabel(menuToggleButton.transform, "Chevron_TMP", "^", 30f);
            chevronTmp.alignment = TextAlignmentOptions.CenterGeoAligned;
            chevronLabelRect = chevronTmp.rectTransform;
            chevronLabelRect.offsetMin = Vector2.zero;
            chevronLabelRect.offsetMax = Vector2.zero;

            // Clear legacy one-way SetActive(true) persistent listener so clicking toggles open & close
            menuToggleButton.onClick = new Button.ButtonClickedEvent();
            menuToggleButton.onClick.AddListener(ToggleDropdownMenu);
        }

        // 2. Style Dropdown Container (Background) & its 3 buttons: Hide Name, Search, Back
        if (gearMenuBackground != null)
        {
            Transform menuParent = gearMenuBackground.transform;
            ApplyLiquidGlass(gearMenuBackground, LiquidGlassUI.GlassPreset.DarkGlass,
                autoPill: false, interactiveButton: false, cornerRadius: 28f);

            // Resolve existing Search & Back buttons inside Background
            if (searchToggleButton == null)
            {
                Transform sTr = menuParent.Find("Search_Button");
                if (sTr != null) searchToggleButton = sTr.GetComponent<Button>();
            }
            if (backButton == null)
            {
                Transform bTr = menuParent.Find("BackHome_Button");
                if (bTr != null) backButton = bTr.GetComponent<Button>();
            }
            if (hideNameButton == null)
            {
                Transform hTr = menuParent.Find("HideName_Button");
                if (hTr != null) hideNameButton = hTr.GetComponent<Button>();
            }

            // Create HideName_Button if not yet in hierarchy
            if (hideNameButton == null)
            {
                GameObject hideGo = new GameObject("HideName_Button",
                    typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                hideGo.layer = gearMenuBackground.layer;
                hideGo.transform.SetParent(menuParent, false);
                hideGo.transform.SetAsFirstSibling();
                hideNameButton = hideGo.GetComponent<Button>();
                hideNameButton.targetGraphic = hideGo.GetComponent<Image>();
            }

            // Position & style the 3 dropdown items cleanly inside Background (216 x 252)
            RectTransform bgRt = gearMenuBackground.GetComponent<RectTransform>();
            if (bgRt != null)
            {
                SetTopLeftAnchor(bgRt, new Vector2(28f, -110f), new Vector2(216f, 250f));
            }

            if (hideNameButton != null)
            {
                RectTransform rt = hideNameButton.GetComponent<RectTransform>();
                SetTopCenterChild(rt, -18f, new Vector2(184f, 60f));
                hideNameGlass = ApplyLiquidGlass(hideNameButton.gameObject, LiquidGlassUI.GlassPreset.FrostedGlass,
                    autoPill: true, interactiveButton: true);
                EnsureButtonSound(hideNameButton.gameObject);
                hideNameLabel = GetOrCreateButtonLabel(hideNameButton.transform, "Label_TMP", "Hide Name", 20f);

                hideNameButton.onClick = new Button.ButtonClickedEvent();
                hideNameButton.onClick.AddListener(ToggleHideFishNames);
            }

            if (searchToggleButton != null)
            {
                RectTransform rt = searchToggleButton.GetComponent<RectTransform>();
                SetTopCenterChild(rt, -94f, new Vector2(184f, 60f));
                searchMenuBtnGlass = ApplyLiquidGlass(searchToggleButton.gameObject, LiquidGlassUI.GlassPreset.FrostedGlass,
                    autoPill: true, interactiveButton: true);
                EnsureButtonSound(searchToggleButton.gameObject);
                GetOrCreateButtonLabel(searchToggleButton.transform, "Label_TMP", "Search", 20f);

                searchToggleButton.onClick = new Button.ButtonClickedEvent();
                searchToggleButton.onClick.AddListener(ToggleSearchBar);
            }

            if (backButton != null)
            {
                RectTransform rt = backButton.GetComponent<RectTransform>();
                SetTopCenterChild(rt, -170f, new Vector2(184f, 60f));
                ApplyLiquidGlass(backButton.gameObject, LiquidGlassUI.GlassPreset.FrostedGlass,
                    autoPill: true, interactiveButton: true);
                EnsureButtonSound(backButton.gameObject);
                GetOrCreateButtonLabel(backButton.transform, "Label_TMP", "Back", 20f);

                backButton.onClick = new Button.ButtonClickedEvent();
                backButton.onClick.AddListener(OnBackClicked);
            }
        }

        // 3. Style Search Input Bar & Submit Button in Liquid Glass
        if (searchInputContainer != null)
        {
            ApplyLiquidGlass(searchInputContainer, LiquidGlassUI.GlassPreset.DarkGlass,
                autoPill: true, interactiveButton: false);

            if (searchInputField != null)
            {
                searchInputField.customCaretColor = true;
                searchInputField.caretColor = Color.white;
                searchInputField.selectionColor = new Color(0.30f, 0.82f, 1f, 0.35f);

                if (searchInputField.textComponent is TextMeshProUGUI inputTmp)
                {
                    StyleGlassText(inputTmp, 21f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, new Color(1f, 1f, 1f, 0.98f));
                }
                if (searchInputField.placeholder is TextMeshProUGUI phTmp)
                {
                    phTmp.text = "Cari nama pemilik ikan...";
                    StyleGlassText(phTmp, 20f, FontStyles.Italic, TextAlignmentOptions.MidlineLeft, new Color(0.82f, 0.94f, 1f, 0.65f));
                }
            }

            if (searchSubmitButton != null)
            {
                ApplyLiquidGlass(searchSubmitButton.gameObject, LiquidGlassUI.GlassPreset.FrostedGlass,
                    autoPill: true, interactiveButton: true,
                    tintStrength: 0.18f, tintColor: new Color(0.32f, 0.88f, 1f, 1f));
                EnsureButtonSound(searchSubmitButton.gameObject);
                GetOrCreateButtonLabel(searchSubmitButton.transform, "Label_TMP", "Search", 20f);
            }

            if (searchFeedbackText != null)
            {
                StyleGlassText(searchFeedbackText, 18f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft,
                    new Color(1f, 0.80f, 0.48f, 1f));
            }
        }

        // 4. Style Inspect Fish HUD (OwnerInfoCard & Btn_LepasFokus) in Liquid Glass
        if (inspectPanelRoot != null)
        {
            Transform ownerCard = inspectPanelRoot.transform.Find("OwnerInfoCard");
            if (ownerCard != null)
            {
                ApplyLiquidGlass(ownerCard.gameObject, LiquidGlassUI.GlassPreset.DarkGlass,
                    autoPill: false, interactiveButton: false, cornerRadius: 32f);
            }

            if (inspectOwnerNameText != null)
            {
                StyleGlassText(inspectOwnerNameText, 26f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            }
            if (inspectTierText != null)
            {
                StyleGlassText(inspectTierText, 20f, FontStyles.Bold, TextAlignmentOptions.Center, new Color(0.88f, 0.96f, 1f, 0.95f));
            }

            if (releaseFocusButton != null)
            {
                ApplyLiquidGlass(releaseFocusButton.gameObject, LiquidGlassUI.GlassPreset.FrostedGlass,
                    autoPill: true, interactiveButton: true);
                EnsureButtonSound(releaseFocusButton.gameObject);
                GetOrCreateButtonLabel(releaseFocusButton.transform, "Label_TMP", "Lepas Fokus", 22f);
            }
        }
    }

    // ───────────────────────────── Dropdown Actions (Hide Name / Search / Back) ─────────────────────────────

    public void ToggleDropdownMenu()
    {
        if (gearMenuBackground == null) return;
        bool nextOpen = !gearMenuBackground.activeSelf;
        gearMenuBackground.SetActive(nextOpen);
        SyncChevronOrientation();
    }

    public void ToggleHideFishNames()
    {
        bool nextHide = !AquariumFish.GlobalHideAllNames;
        AquariumFish.SetGlobalHideAllNames(nextHide);
        SyncHideNameButtonVisual();
    }

    public void ToggleSearchBar()
    {
        if (searchInputContainer == null) return;
        bool nextActive = !searchInputContainer.activeSelf;
        searchInputContainer.SetActive(nextActive);

        if (searchMenuBtnGlass != null)
        {
            searchMenuBtnGlass.tintStrength = nextActive ? 0.22f : 0f;
            searchMenuBtnGlass.tintColor = nextActive ? new Color(0.32f, 0.88f, 1f, 1f) : Color.white;
            searchMenuBtnGlass.SyncMaterialProperties();
        }

        if (nextActive && searchInputField != null)
        {
            searchInputField.ActivateInputField();
        }
        else if (!nextActive && searchFeedbackText != null)
        {
            searchFeedbackText.gameObject.SetActive(false);
        }
    }

    public void OnBackClicked()
    {
        AquariumFish.SetGlobalHideAllNames(false);
        SceneLoader loader = FindFirstObjectByType<SceneLoader>();
        string target = !string.IsNullOrEmpty(backSceneName) ? backSceneName : "MainMenu";
        if (loader != null)
        {
            loader.LoadScene(target);
        }
        else
        {
            SceneManager.LoadScene(target);
        }
    }

    private void SyncChevronOrientation()
    {
        bool isOpen = gearMenuBackground != null && gearMenuBackground.activeSelf;
        if (chevronLabelRect != null)
        {
            // Closed = 180 deg ('^' terbalik pointing down); Open = 0 deg ('^' pointing up)
            chevronLabelRect.localRotation = Quaternion.Euler(0f, 0f, isOpen ? 0f : 180f);
        }
        if (menuToggleGlass != null)
        {
            menuToggleGlass.tintStrength = isOpen ? 0.18f : 0f;
            menuToggleGlass.tintColor = isOpen ? new Color(0.35f, 0.90f, 1f, 1f) : Color.white;
            menuToggleGlass.SyncMaterialProperties();
        }
    }

    private void SyncHideNameButtonVisual()
    {
        bool hidden = AquariumFish.GlobalHideAllNames;
        if (hideNameLabel != null)
        {
            hideNameLabel.text = hidden ? "Show Name" : "Hide Name";
            hideNameLabel.color = hidden ? new Color(0.68f, 1f, 0.94f, 1f) : new Color(1f, 1f, 1f, 0.96f);
        }
        if (hideNameGlass != null)
        {
            hideNameGlass.tintStrength = hidden ? 0.22f : 0f;
            hideNameGlass.tintColor = hidden ? new Color(0.26f, 0.92f, 0.82f, 1f) : Color.white;
            hideNameGlass.SyncMaterialProperties();
        }
    }

    // ───────────────────────────── Search & Camera Follow Flow ─────────────────────────────

    public void ExecuteSearch()
    {
        if (searchInputField == null || bigAquariumManager == null) return;

        string query = searchInputField.text != null ? searchInputField.text.Trim() : "";
        if (string.IsNullOrEmpty(query))
        {
            ShowSearchFeedback("Masukkan nama pemilik ikan!");
            return;
        }

        AquariumFish foundFish = bigAquariumManager.FindOrBringInFishByName(query);
        if (foundFish == null)
        {
            ShowSearchFeedback($"User \"{query}\" tidak ditemukan");
            return;
        }

        if (searchFeedbackText != null)
        {
            searchFeedbackText.gameObject.SetActive(false);
        }

        StartFollowingFish(foundFish);
    }

    public void StartFollowingFish(AquariumFish targetFish)
    {
        if (targetFish == null) return;

        if (inspectedFish != null && inspectedFish != targetFish)
        {
            inspectedFish.SetOwnerNameVisible(true);
        }

        inspectedFish = targetFish;
        inspectedFishRect = targetFish.GetComponent<RectTransform>();
        isInspecting = true;
        isReturningToOverview = false;

        FishMovement movement = targetFish.GetComponent<FishMovement>();
        FishMovement.InspectedFish = movement;

        targetFish.transform.SetAsLastSibling();
        targetFish.SetOwnerNameVisible(false);

        if (searchInputContainer != null) searchInputContainer.SetActive(false);
        if (gearMenuBackground != null) gearMenuBackground.SetActive(false);
        if (gearPanelRoot != null) gearPanelRoot.SetActive(false);
        SyncChevronOrientation();
        if (searchMenuBtnGlass != null)
        {
            searchMenuBtnGlass.tintStrength = 0f;
            searchMenuBtnGlass.SyncMaterialProperties();
        }

        if (inspectPanelRoot != null)
        {
            inspectPanelRoot.SetActive(true);
        }

        UpdateInspectLabels();
        targetFish.PlayInspectBurst();
    }

    private void UpdateInspectLabels()
    {
        if (inspectedFish == null) return;

        if (inspectOwnerNameText != null)
        {
            inspectOwnerNameText.text = inspectedFish.OwnerName;
        }

        if (inspectTierText != null)
        {
            string rarity = inspectedFish.FishRarity ?? "Common";
            string lower = rarity.ToLowerInvariant();
            string hex = "#FFFFFF";
            if (lower.Contains("rare") || lower.Contains("tier2")) hex = "#5CD6FF";
            else if (lower.Contains("epic") || lower.Contains("tier3")) hex = "#D07AFF";
            else if (lower.Contains("legendary") || lower.Contains("tier4")) hex = "#FFD23F";
            inspectTierText.text = $"Tier: <color={hex}><b>{rarity}</b></color>";
        }
    }

    public void ReleaseFocus()
    {
        if (inspectedFish != null)
        {
            inspectedFish.SetOwnerNameVisible(true);
        }

        inspectedFish = null;
        inspectedFishRect = null;
        isInspecting = false;
        isReturningToOverview = true;

        FishMovement.InspectedFish = null;

        if (inspectPanelRoot != null)
        {
            inspectPanelRoot.SetActive(false);
        }

        if (gearPanelRoot != null)
        {
            gearPanelRoot.SetActive(true);
        }
        SyncChevronOrientation();
    }

    public void ReleaseFocusImmediate()
    {
        if (inspectedFish != null)
        {
            inspectedFish.SetOwnerNameVisible(true);
        }

        inspectedFish = null;
        inspectedFishRect = null;
        isInspecting = false;
        isReturningToOverview = false;
        FishMovement.InspectedFish = null;

        if (aquariumArea != null)
        {
            aquariumArea.localScale = Vector3.one;
            aquariumArea.anchoredPosition = Vector2.zero;
        }

        if (cam2D != null)
        {
            cam2D.orthographicSize = fullAquariumOrthoSize;
            Vector3 cPos = cam2D.transform.position;
            cPos.x = defaultCam2DPosition.x;
            cPos.y = defaultCam2DPosition.y;
            cam2D.transform.position = cPos;
        }

        if (useFull3DWorldMode && cam3D != null && captured3DOverview)
        {
            cam3D.transform.position = defaultCam3DPos;
            cam3D.transform.rotation = defaultCam3DRot;
            cam3D.fieldOfView = overviewFov3D;
        }

        if (inspectPanelRoot != null) inspectPanelRoot.SetActive(false);
        if (gearPanelRoot != null) gearPanelRoot.SetActive(true);
        SyncChevronOrientation();
    }

    private void LateUpdate()
    {
        if (useFull3DWorldMode)
        {
            LateUpdateFull3D();
            return;
        }

        if (isInspecting)
        {
            if (inspectedFish == null || inspectedFishRect == null)
            {
                ReleaseFocus();
                return;
            }

            UpdateInspectLabels();

            float dt = Time.deltaTime * followSmoothSpeed;

            if (cam2D != null)
            {
                cam2D.orthographicSize = Mathf.Lerp(cam2D.orthographicSize, inspectFollowOrthoSize, dt);
            }

            float currentOrtho = cam2D != null ? cam2D.orthographicSize : inspectFollowOrthoSize;
            float zoomFactor = Mathf.Clamp(fullAquariumOrthoSize / Mathf.Max(10f, currentOrtho), 1f, 2.5f);

            if (aquariumArea != null)
            {
                Vector3 targetScale = new Vector3(zoomFactor, zoomFactor, 1f);
                aquariumArea.localScale = Vector3.Lerp(aquariumArea.localScale, targetScale, dt);

                Vector2 fishPos = inspectedFishRect.anchoredPosition;
                Vector2 targetAreaPos = -fishPos * aquariumArea.localScale.x;
                aquariumArea.anchoredPosition = Vector2.Lerp(aquariumArea.anchoredPosition, targetAreaPos, dt);
            }

            if (cam2D != null && aquariumArea != null)
            {
                Rect rect = aquariumArea.rect;
                float halfW = Mathf.Max(400f, rect.width * 0.5f);
                float halfH = Mathf.Max(250f, rect.height * 0.5f);

                Vector2 fishPos = inspectedFishRect.anchoredPosition;
                float normX = Mathf.Clamp(fishPos.x / halfW, -1f, 1f);
                float normY = Mathf.Clamp(fishPos.y / halfH, -1f, 1f);

                float targetCamX = defaultCam2DPosition.x + normX * 75f;
                float targetCamY = defaultCam2DPosition.y + normY * 42f;

                Vector3 camPos = cam2D.transform.position;
                camPos.x = Mathf.Lerp(camPos.x, targetCamX, dt);
                camPos.y = Mathf.Lerp(camPos.y, targetCamY, dt);
                cam2D.transform.position = camPos;
            }
        }
        else if (isReturningToOverview)
        {
            float dt = Time.deltaTime * followSmoothSpeed;
            bool done = true;

            if (cam2D != null)
            {
                cam2D.orthographicSize = Mathf.Lerp(cam2D.orthographicSize, fullAquariumOrthoSize, dt);
                Vector3 camPos = cam2D.transform.position;
                camPos.x = Mathf.Lerp(camPos.x, defaultCam2DPosition.x, dt);
                camPos.y = Mathf.Lerp(camPos.y, defaultCam2DPosition.y, dt);
                cam2D.transform.position = camPos;

                if (Mathf.Abs(cam2D.orthographicSize - fullAquariumOrthoSize) > 0.15f)
                    done = false;
            }

            if (aquariumArea != null)
            {
                aquariumArea.localScale = Vector3.Lerp(aquariumArea.localScale, Vector3.one, dt);
                aquariumArea.anchoredPosition = Vector2.Lerp(aquariumArea.anchoredPosition, Vector2.zero, dt);

                if (aquariumArea.anchoredPosition.sqrMagnitude > 1f ||
                    Mathf.Abs(aquariumArea.localScale.x - 1f) > 0.01f)
                {
                    done = false;
                }
            }

            if (done)
            {
                if (cam2D != null)
                {
                    cam2D.orthographicSize = fullAquariumOrthoSize;
                    Vector3 camPos = cam2D.transform.position;
                    camPos.x = defaultCam2DPosition.x;
                    camPos.y = defaultCam2DPosition.y;
                    cam2D.transform.position = camPos;
                }
                if (aquariumArea != null)
                {
                    aquariumArea.localScale = Vector3.one;
                    aquariumArea.anchoredPosition = Vector2.zero;
                }
                isReturningToOverview = false;
            }
        }
    }

    private void ShowSearchFeedback(string message)
    {
        if (searchFeedbackText == null)
        {
            Debug.LogWarning($"[BigAquariumSearch] {message}");
            return;
        }

        if (feedbackCoroutine != null)
        {
            StopCoroutine(feedbackCoroutine);
        }
        feedbackCoroutine = StartCoroutine(ShowFeedbackRoutine(message));
    }

    private void LateUpdateFull3D()
    {
        if (cam3D == null) cam3D = Camera.main;
        if (cam3D == null) return;

        if (!captured3DOverview)
        {
            defaultCam3DPos = cam3D.transform.position;
            defaultCam3DRot = cam3D.transform.rotation;
            overviewFov3D = cam3D.fieldOfView;
            captured3DOverview = true;
        }

        float dt = Time.deltaTime * followSmoothSpeed;

        if (isInspecting)
        {
            if (inspectedFish == null)
            {
                ReleaseFocus();
                return;
            }

            UpdateInspectLabels();

            Fish3DView view = inspectedFish.GetComponent<Fish3DView>();
            Vector3 fishWorldPos = view != null ? view.WorldPosition3D : inspectedFish.transform.position;

            Vector3 viewDir = defaultCam3DRot * Vector3.forward;
            Vector3 desiredCamPos = fishWorldPos - viewDir * inspectDistance3D + Vector3.up * 0.14f;

            Terrain t = Terrain.activeTerrain;
            float minCamY = -1.25f;
            if (t != null)
            {
                minCamY = t.SampleHeight(desiredCamPos) + t.transform.position.y + 0.35f;
            }
            desiredCamPos.y = Mathf.Clamp(desiredCamPos.y, minCamY, 2.05f);

            cam3D.transform.position = Vector3.Lerp(cam3D.transform.position, desiredCamPos, dt);
            Vector3 lookDir = (fishWorldPos + Vector3.up * 0.04f - cam3D.transform.position);
            if (lookDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                cam3D.transform.rotation = Quaternion.Slerp(cam3D.transform.rotation, targetRot, dt);
            }
            cam3D.fieldOfView = Mathf.Lerp(cam3D.fieldOfView, inspectFov3D, dt);
        }
        else if (isReturningToOverview)
        {
            cam3D.transform.position = Vector3.Lerp(cam3D.transform.position, defaultCam3DPos, dt);
            cam3D.transform.rotation = Quaternion.Slerp(cam3D.transform.rotation, defaultCam3DRot, dt);
            cam3D.fieldOfView = Mathf.Lerp(cam3D.fieldOfView, overviewFov3D, dt);

            if (Vector3.Distance(cam3D.transform.position, defaultCam3DPos) < 0.02f &&
                Mathf.Abs(cam3D.fieldOfView - overviewFov3D) < 0.1f)
            {
                cam3D.transform.position = defaultCam3DPos;
                cam3D.transform.rotation = defaultCam3DRot;
                cam3D.fieldOfView = overviewFov3D;
                isReturningToOverview = false;
            }
        }
    }

    private IEnumerator ShowFeedbackRoutine(string message)
    {
        searchFeedbackText.text = message;
        searchFeedbackText.gameObject.SetActive(true);
        yield return new WaitForSeconds(2.5f);
        searchFeedbackText.gameObject.SetActive(false);
        feedbackCoroutine = null;
    }

    // ───────────────────────────── Liquid Glass Helper Utilities ─────────────────────────────

    private void ResolveSharedFont()
    {
        if (sharedFont != null) return;
        if (inspectOwnerNameText != null && inspectOwnerNameText.font != null)
        {
            sharedFont = inspectOwnerNameText.font;
            return;
        }
        TextMeshProUGUI anyTmp = FindFirstObjectByType<TextMeshProUGUI>(FindObjectsInactive.Include);
        if (anyTmp != null) sharedFont = anyTmp.font;
    }

    private LiquidGlassUI ApplyLiquidGlass(GameObject go, LiquidGlassUI.GlassPreset preset,
        bool autoPill, bool interactiveButton, float cornerRadius = 32f,
        float tintStrength = 0f, Color? tintColor = null)
    {
        if (go == null) return null;

        Image img = go.GetComponent<Image>();
        if (img == null) img = go.AddComponent<Image>();
        img.sprite = null;
        img.type = Image.Type.Simple;
        img.color = Color.white;
        img.enabled = true;

        LiquidGlassUI glass = go.GetComponent<LiquidGlassUI>();
        if (glass == null) glass = go.AddComponent<LiquidGlassUI>();

        if (menuToggleGlass != null && menuToggleGlass != glass)
        {
            glass.CopyOpticalSettingsFrom(menuToggleGlass);
        }

        glass.ApplyPreset(preset);
        glass.autoPillRadius = autoPill;
        if (!autoPill)
        {
            glass.cornerRadius = cornerRadius;
            glass.zRadius = cornerRadius;
        }
        glass.tintStrength = tintStrength;
        glass.tintColor = tintColor ?? Color.white;
        glass.buttonInteraction = interactiveButton;
        glass.SyncMaterialProperties();
        return glass;
    }

    private static void EnsureButtonSound(GameObject go)
    {
        if (go != null && go.GetComponent<UIButtonSound>() == null)
        {
            go.AddComponent<UIButtonSound>();
        }
    }

    private TextMeshProUGUI GetOrCreateButtonLabel(Transform btnParent, string labelName, string text, float fontSize)
    {
        // Hide any extra child icon Images on legacy buttons
        for (int i = 0; i < btnParent.childCount; i++)
        {
            Transform ch = btnParent.GetChild(i);
            if (ch.GetComponent<TextMeshProUGUI>() != null) continue;
            if (ch.GetComponent<Image>() != null) ch.gameObject.SetActive(false);
        }

        TextMeshProUGUI tmp = btnParent.GetComponentInChildren<TextMeshProUGUI>(true);
        if (tmp == null)
        {
            GameObject lblGo = new GameObject(labelName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            lblGo.layer = btnParent.gameObject.layer;
            lblGo.transform.SetParent(btnParent, false);
            tmp = lblGo.GetComponent<TextMeshProUGUI>();
        }

        tmp.gameObject.SetActive(true);
        tmp.text = text;
        StyleGlassText(tmp, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.96f));

        RectTransform rt = tmp.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.offsetMin = new Vector2(10f, 4f);
        rt.offsetMax = new Vector2(-10f, -4f);
        rt.localScale = Vector3.one;
        return tmp;
    }

    private void StyleGlassText(TextMeshProUGUI tmp, float fontSize, FontStyles style,
        TextAlignmentOptions alignment, Color color)
    {
        if (tmp == null) return;
        if (sharedFont != null) tmp.font = sharedFont;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
    }

    private static void SetTopLeftAnchor(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;
    }

    private static void SetTopCenterChild(RectTransform rt, float topY, Vector2 size)
    {
        if (rt == null) return;
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, topY);
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;
    }
}
