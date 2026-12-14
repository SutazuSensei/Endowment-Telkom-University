using System;
using System.Collections.Generic;
using Endowment.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Single-scene Collection customizer embedded directly inside Personal Aquarium.
/// - All UI uses Liquid Glass (All Frosted + Dome Magnifier) with a clean baked-or-runtime
///   hierarchy under Canvas/CollectionOverlay_Panel so manual layout tweaks are preserved.
/// - While open, the player's fish keeps swimming freely while Main Camera smoothly follows
///   it using BigAquariumSearchController's 3D camera-follow behavior.
/// </summary>
[DefaultExecutionOrder(-35)]
public class AquariumCollectionController : MonoBehaviour
{
    private const string TARGET_SCENE_NAME = "Aquarium";

    public static AquariumCollectionController Instance { get; private set; }
    public static bool OpenOnNextAquariumLoad = false;

    public bool IsOpen => isOpen;

    private struct AccessoryDef
    {
        public string id;
        public string label;
        public string spriteResourcePath;
    }

    private struct AccessorySlot
    {
        public string accessoryId;
        public string displayName;
        public UnityEngine.UI.Button button;
        public UnityEngine.UI.Image bgImage;
        public UnityEngine.UI.Image iconImage;
        public TextMeshProUGUI labelTmp;
    }

    private static readonly AccessoryDef[] AccessoryDefinitions =
    {
        new AccessoryDef { id = "",                  label = "None",     spriteResourcePath = "" },
        new AccessoryDef { id = "hat_bigtop",        label = "Top Hat",  spriteResourcePath = "Sprites/Accessories/Hat/Big Top Hat" },
        new AccessoryDef { id = "hat_cowboy",        label = "Cowboy",   spriteResourcePath = "Sprites/Accessories/Hat/Cowboy Honour" },
        new AccessoryDef { id = "hat_sailor",        label = "Sailor",   spriteResourcePath = "Sprites/Accessories/Hat/Sailor Hat" },
        new AccessoryDef { id = "hat_unicorn",       label = "Unicorn",  spriteResourcePath = "Sprites/Accessories/Hat/Unicorn Hat" },
        new AccessoryDef { id = "glasses_redsand",   label = "Evil",     spriteResourcePath = "Sprites/Accessories/Glasses/Evil Redsand Glasses" },
        new AccessoryDef { id = "glasses_fancy",     label = "Fancy",    spriteResourcePath = "Sprites/Accessories/Glasses/Fancy Glasses" },
        new AccessoryDef { id = "glasses_starfish",  label = "Starfish", spriteResourcePath = "Sprites/Accessories/Glasses/Starfish Eyesocket" },
    };

    [Header("BigAquarium-Style Camera Follow")]
    [SerializeField] private float followSmoothSpeed = 5.5f;
    [SerializeField] private float inspectDistance3D = 1.65f;
    [SerializeField] private float inspectFov3D = 32f;

    private static Sprite cachedLockSprite;

    private Canvas hudCanvas;
    private GameObject panelRoot;
    private TextMeshProUGUI fishInfoText;
    private Endowment.UI.ColorPicker colorPicker;
    private TextMeshProUGUI auraSelectorLabel;
    private readonly List<AccessorySlot> accessorySlots = new List<AccessorySlot>();

    private Fish3DView playerFish3DView;
    private FishMovement playerFishMovement;
    private Camera cam3D;

    private Vector3 defaultCam3DPos;
    private Quaternion defaultCam3DRot;
    private float overviewFov3D = 38f;
    private bool captured3DOverview = false;

    private bool isOpen = false;
    private bool isReturningToOverview = false;
    private bool uiBuilt = false;

    // ───────────────────────────── Bootstrap & Lifecycle ─────────────────────────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedStatic;
        SceneManager.sceneLoaded += OnSceneLoadedStatic;
        TryEnsureInScene(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
    {
        TryEnsureInScene(scene);
    }

    private static void TryEnsureInScene(Scene scene)
    {
        if (!scene.IsValid() || !string.Equals(scene.name, TARGET_SCENE_NAME, StringComparison.OrdinalIgnoreCase))
            return;

        if (Instance != null || FindFirstObjectByType<AquariumCollectionController>() != null)
            return;

        GameObject go = new GameObject("AquariumCollectionController");
        go.AddComponent<AquariumCollectionController>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        PlayerDataRepository.OnInventoryUpdated += HandleInventoryUpdated;
    }

    private void OnDisable()
    {
        PlayerDataRepository.OnInventoryUpdated -= HandleInventoryUpdated;
        if (FishMovement.InspectedFish == playerFishMovement && playerFishMovement != null)
        {
            FishMovement.InspectedFish = null;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Start()
    {
        ResolvePlayerFish();
        CaptureOverviewCameraIfNeeded();
        BuildOrBindCollectionUI();

        if (OpenOnNextAquariumLoad)
        {
            OpenOnNextAquariumLoad = false;
            OpenCollection();
        }
        else if (panelRoot != null)
        {
            panelRoot.SetActive(false);
        }

        PlayerDataRepository.SyncFromBackend(() =>
        {
            if (this != null && isActiveAndEnabled)
            {
                RefreshUI();
            }
        });
    }

    private void HandleInventoryUpdated()
    {
        if (this != null && isActiveAndEnabled)
        {
            RefreshUI();
        }
    }

    // ───────────────────────────── Public Open / Close / Toggle ─────────────────────────────

    public void ToggleCollection()
    {
        if (isOpen) CloseCollection();
        else OpenCollection();
    }

    public void OpenCollection()
    {
        ResolvePlayerFish();
        CaptureOverviewCameraIfNeeded();
        BuildOrBindCollectionUI();

        if (AquariumGlassAlgaeController.Instance != null && AquariumGlassAlgaeController.Instance.IsCleanModeActive)
        {
            AquariumGlassAlgaeController.Instance.ExitCleanMode();
        }

        AquariumCoralPlacementController coralCtrl = FindFirstObjectByType<AquariumCoralPlacementController>();
        if (coralCtrl != null && coralCtrl.IsEditModeActive)
        {
            coralCtrl.ExitEditMode();
        }

        isOpen = true;
        isReturningToOverview = false;

        // Keep FishMovement fully active so the fish swims freely; set InspectedFish like BigAquarium
        if (playerFishMovement != null)
        {
            FishMovement.InspectedFish = playerFishMovement;
        }

        if (panelRoot != null)
        {
            panelRoot.SetActive(true);
            panelRoot.transform.SetAsLastSibling();
        }

        RefreshUI();
        if (playerFish3DView != null)
        {
            playerFish3DView.PlaySpecialBurst(false);
        }
    }

    public void CloseCollection()
    {
        isOpen = false;
        isReturningToOverview = true;

        if (FishMovement.InspectedFish == playerFishMovement)
        {
            FishMovement.InspectedFish = null;
        }

        if (panelRoot != null)
        {
            panelRoot.SetActive(false);
        }
    }

    // ───────────────────────────── BigAquarium Camera Follow ─────────────────────────────

    private void ResolvePlayerFish()
    {
        if (playerFish3DView == null)
        {
            FishColorApplier applier = FindFirstObjectByType<FishColorApplier>();
            if (applier != null)
            {
                playerFish3DView = applier.GetComponent<Fish3DView>();
                playerFishMovement = applier.GetComponent<FishMovement>();
            }
        }
        if (playerFish3DView == null)
        {
            playerFish3DView = FindFirstObjectByType<Fish3DView>();
        }
        if (playerFishMovement == null && playerFish3DView != null)
        {
            playerFishMovement = playerFish3DView.GetComponent<FishMovement>();
        }
    }

    private void CaptureOverviewCameraIfNeeded()
    {
        if (cam3D == null)
        {
            GameObject c3d = GameObject.Find("3d camera");
            if (c3d != null) cam3D = c3d.GetComponent<Camera>();
            if (cam3D == null) cam3D = Camera.main;
        }
        if (cam3D != null && !captured3DOverview)
        {
            defaultCam3DPos = cam3D.transform.position;
            defaultCam3DRot = cam3D.transform.rotation;
            overviewFov3D = cam3D.fieldOfView;
            captured3DOverview = true;
        }
    }

    private void LateUpdate()
    {
        if (isOpen)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CloseCollection();
                return;
            }

            if (playerFish3DView == null) ResolvePlayerFish();
            CaptureOverviewCameraIfNeeded();
            if (cam3D == null || playerFish3DView == null) return;

            float dt = Time.deltaTime * followSmoothSpeed;
            Vector3 fishWorldPos = playerFish3DView.WorldPosition3D;

            // Keep fish framed left/center of the screen while Collection UI sits on the right
            Vector3 viewDir = defaultCam3DRot * Vector3.forward;
            Vector3 rightDir = defaultCam3DRot * Vector3.right;
            Vector3 focusTarget = fishWorldPos + rightDir * 0.32f;
            Vector3 desiredCamPos = focusTarget - viewDir * inspectDistance3D + Vector3.up * 0.14f;

            Terrain t = Terrain.activeTerrain;
            float minCamY = -1.25f;
            if (t != null)
            {
                minCamY = t.SampleHeight(desiredCamPos) + t.transform.position.y + 0.35f;
            }
            desiredCamPos.y = Mathf.Clamp(desiredCamPos.y, minCamY, 2.05f);

            cam3D.transform.position = Vector3.Lerp(cam3D.transform.position, desiredCamPos, dt);
            Vector3 lookDir = (focusTarget + Vector3.up * 0.04f - cam3D.transform.position);
            if (lookDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                cam3D.transform.rotation = Quaternion.Slerp(cam3D.transform.rotation, targetRot, dt);
            }
            cam3D.fieldOfView = Mathf.Lerp(cam3D.fieldOfView, inspectFov3D, dt);
        }
        else if (isReturningToOverview && cam3D != null && captured3DOverview)
        {
            float dt = Time.deltaTime * followSmoothSpeed;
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

    // ───────────────────────────── UI Build & Bind (All Frosted + Dome) ─────────────────────────────

    private Canvas FindAquariumCanvas()
    {
        Scene aq = gameObject.scene;
        if (aq.IsValid())
        {
            GameObject[] roots = aq.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].TryGetComponent<Canvas>(out Canvas c))
                    return c;
            }
        }
        GameObject named = GameObject.Find("Canvas");
        if (named != null && named.TryGetComponent<Canvas>(out Canvas nc))
            return nc;
        return FindFirstObjectByType<Canvas>();
    }

    private void BuildOrBindCollectionUI()
    {
        if (uiBuilt && panelRoot != null) return;

        hudCanvas = FindAquariumCanvas();
        if (hudCanvas == null) return;

        TMP_FontAsset sharedFont = ResolveSharedFont(hudCanvas.transform);
        Transform existing = hudCanvas.transform.Find("CollectionOverlay_Panel");
        if (existing != null)
        {
            panelRoot = existing.gameObject;
        }
        else
        {
            panelRoot = BuildCollectionPanelHierarchy(hudCanvas.transform, sharedFont);
        }

        BindExistingHierarchy(panelRoot.transform, sharedFont);
        uiBuilt = true;
    }

    private void BindExistingHierarchy(Transform root, TMP_FontAsset sharedFont)
    {
        // Close button
        Transform closeTr = root.Find("Header_Bar/Close_Button");
        if (closeTr != null && closeTr.TryGetComponent<UnityEngine.UI.Button>(out var closeBtn))
        {
            closeBtn.onClick.RemoveAllListeners();
            closeBtn.onClick.AddListener(CloseCollection);
        }

        // Fish Info text
        Transform infoTr = root.Find("FishInfo_DomeCard/FishInfo_TMP");
        if (infoTr != null)
        {
            fishInfoText = infoTr.GetComponent<TextMeshProUGUI>();
        }

        // ColorPicker & Presets
        Transform colorSec = root.Find("ColorSection_DomeCard");
        if (colorSec != null)
        {
            colorPicker = colorSec.GetComponent<Endowment.UI.ColorPicker>();
            if (colorPicker == null) colorPicker = colorSec.gameObject.AddComponent<Endowment.UI.ColorPicker>();

            RawImage svRaw = colorSec.Find("SVArea_Box")?.GetComponent<RawImage>();
            Endowment.UI.SVAreaController svCtrl = colorSec.Find("SVArea_Box")?.GetComponent<Endowment.UI.SVAreaController>();
            Slider hueSlider = colorSec.Find("Slider_Hue")?.GetComponent<Slider>();
            UnityEngine.UI.Image previewImg = colorSec.Find("ColorPreview_DomeCard")?.GetComponent<UnityEngine.UI.Image>();
            TextMeshProUGUI hexTmp = colorSec.Find("Text_Hex")?.GetComponent<TextMeshProUGUI>();

            var presetBtns = new UnityEngine.UI.Button[4];
            var presetCols = new Color[4]
            {
                new Color(0.92f, 0.20f, 0.20f, 1f),
                new Color(0.15f, 0.45f, 0.95f, 1f),
                new Color(0.95f, 0.80f, 0.12f, 1f),
                new Color(0.18f, 0.82f, 0.35f, 1f)
            };
            string[] presetNames = { "Preset_Red", "Preset_Blue", "Preset_Yellow", "Preset_Green" };
            for (int i = 0; i < 4; i++)
            {
                Transform pTr = colorSec.Find($"PresetRow/{presetNames[i]}");
                if (pTr != null) presetBtns[i] = pTr.GetComponent<UnityEngine.UI.Button>();
            }

            colorPicker.BindRuntimeUI(svRaw, svCtrl, hueSlider, previewImg, hexTmp, playerFish3DView, presetBtns, presetCols);
        }

        // Accessory Grid Buttons
        accessorySlots.Clear();
        Transform accGrid = root.Find("AccessorySection_DomeCard/Accessory_Grid");
        if (accGrid != null)
        {
            for (int i = 0; i < AccessoryDefinitions.Length; i++)
            {
                var def = AccessoryDefinitions[i];
                string btnName = string.IsNullOrEmpty(def.id) ? "Acc_none" : $"Acc_{def.id}";
                Transform bTr = accGrid.Find(btnName);
                if (bTr == null) continue;

                UnityEngine.UI.Button btn = bTr.GetComponent<UnityEngine.UI.Button>();
                UnityEngine.UI.Image bg = bTr.GetComponent<UnityEngine.UI.Image>();
                UnityEngine.UI.Image icon = bTr.Find("Icon")?.GetComponent<UnityEngine.UI.Image>();
                TextMeshProUGUI lbl = bTr.Find("Label_TMP")?.GetComponent<TextMeshProUGUI>();

                if (btn != null)
                {
                    string accId = def.id;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => SelectAccessory(accId));
                }

                accessorySlots.Add(new AccessorySlot
                {
                    accessoryId = def.id,
                    displayName = def.label,
                    button = btn,
                    bgImage = bg,
                    iconImage = icon,
                    labelTmp = lbl
                });
            }
        }

        // Aura Selector
        Transform auraBar = root.Find("AuraSelector_DomeBar");
        if (auraBar != null)
        {
            auraSelectorLabel = auraBar.Find("AuraName_TMP")?.GetComponent<TextMeshProUGUI>();
            UnityEngine.UI.Button prevBtn = auraBar.Find("BtnPrevAura")?.GetComponent<UnityEngine.UI.Button>();
            UnityEngine.UI.Button nextBtn = auraBar.Find("BtnNextAura")?.GetComponent<UnityEngine.UI.Button>();

            if (prevBtn != null)
            {
                prevBtn.onClick.RemoveAllListeners();
                prevBtn.onClick.AddListener(() => CycleOwnedAura(-1));
            }
            if (nextBtn != null)
            {
                nextBtn.onClick.RemoveAllListeners();
                nextBtn.onClick.AddListener(() => CycleOwnedAura(1));
            }
        }
    }

    /// <summary>
    /// Builds the clean All-Frosted + Dome Liquid Glass Collection panel hierarchy.
    /// Can also be invoked by Editor tooling to bake into Aquarium.unity for manual editing.
    /// </summary>
    public static GameObject BuildCollectionPanelHierarchy(Transform canvasTr, TMP_FontAsset fontOverride = null)
    {
        if (canvasTr == null) return null;

        TMP_FontAsset sharedFont = fontOverride != null ? fontOverride : ResolveSharedFont(canvasTr);

        Transform old = canvasTr.Find("CollectionOverlay_Panel");
        if (old != null)
        {
            if (Application.isPlaying) Destroy(old.gameObject);
            else DestroyImmediate(old.gameObject);
        }

        GameObject panel = new GameObject("CollectionOverlay_Panel",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        panel.layer = canvasTr.gameObject.layer;
        panel.transform.SetParent(canvasTr, false);

        RectTransform panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(1f, 0.5f);
        panelRt.anchorMax = new Vector2(1f, 0.5f);
        panelRt.pivot = new Vector2(1f, 0.5f);
        panelRt.anchoredPosition = new Vector2(-28f, -16f);
        panelRt.sizeDelta = new Vector2(476f, 656f);
        panelRt.localScale = Vector3.one;

        ApplyFrostedDomeGlass(panel, autoPill: false, interactiveButton: false, cornerRadius: 34f);

        // 1. Header Bar
        GameObject header = CreateUIRect("Header_Bar", panel.transform,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -16f), new Vector2(436f, 48f));
        CreateTMP("Title_TMP", header.transform, Vector2.zero, Vector2.one,
            new Vector2(6f, 0f), new Vector2(-120f, 0f),
            "Collection", 28f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, Color.white, sharedFont);

        GameObject closeBtnGo = CreateGlassButton("Close_Button", header.transform, "Tutup",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            Vector2.zero, new Vector2(106f, 42f), 19f, sharedFont,
            tintStrength: 0.14f, tintColor: new Color(0.55f, 0.92f, 1f, 1f));
        closeBtnGo.GetComponent<UnityEngine.UI.Button>();

        // 2. Fish Info Dome Card
        GameObject infoCard = CreateFrostedDomeBox("FishInfo_DomeCard", panel.transform,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -74f), new Vector2(436f, 70f), cornerRadius: 22f, interactive: false);
        CreateTMP("FishInfo_TMP", infoCard.transform, Vector2.zero, Vector2.one,
            new Vector2(14f, 6f), new Vector2(-14f, -6f),
            "Species: Fish | Tier: Common", 16f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, sharedFont);

        // 3. Color Picker Section (All Frosted + Dome)
        GameObject colorSec = CreateFrostedDomeBox("ColorSection_DomeCard", panel.transform,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -154f), new Vector2(436f, 206f), cornerRadius: 26f, interactive: false);

        CreateTMP("SectionTitle_TMP", colorSec.transform,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -26f), new Vector2(-14f, -6f),
            "Warna Ikan", 17f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, new Color(0.92f, 0.97f, 1f, 0.95f), sharedFont);

        // SV Area Box
        GameObject svGo = new GameObject("SVArea_Box",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(Endowment.UI.SVAreaController));
        svGo.layer = colorSec.layer;
        svGo.transform.SetParent(colorSec.transform, false);
        RectTransform svRt = svGo.GetComponent<RectTransform>();
        svRt.anchorMin = new Vector2(0f, 1f);
        svRt.anchorMax = new Vector2(0f, 1f);
        svRt.pivot = new Vector2(0f, 1f);
        svRt.anchoredPosition = new Vector2(14f, -34f);
        svRt.sizeDelta = new Vector2(214f, 114f);

        GameObject svHandleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        svHandleGo.layer = svGo.layer;
        svHandleGo.transform.SetParent(svGo.transform, false);
        RectTransform svHandleRt = svHandleGo.GetComponent<RectTransform>();
        svHandleRt.anchorMin = new Vector2(0.5f, 0.5f);
        svHandleRt.anchorMax = new Vector2(0.5f, 0.5f);
        svHandleRt.pivot = new Vector2(0.5f, 0.5f);
        svHandleRt.sizeDelta = new Vector2(16f, 16f);
        UnityEngine.UI.Image svHandleImg = svHandleGo.GetComponent<UnityEngine.UI.Image>();
        svHandleImg.color = Color.white;
        svHandleImg.raycastTarget = false;
        svGo.GetComponent<Endowment.UI.SVAreaController>().handle = svHandleRt;

        // Hue Slider
        GameObject hueGo = new GameObject("Slider_Hue", typeof(RectTransform), typeof(Slider));
        hueGo.layer = colorSec.layer;
        hueGo.transform.SetParent(colorSec.transform, false);
        RectTransform hueRt = hueGo.GetComponent<RectTransform>();
        hueRt.anchorMin = new Vector2(0f, 1f);
        hueRt.anchorMax = new Vector2(0f, 1f);
        hueRt.pivot = new Vector2(0f, 1f);
        hueRt.anchoredPosition = new Vector2(14f, -158f);
        hueRt.sizeDelta = new Vector2(214f, 24f);

        GameObject hueBg = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        hueBg.layer = hueGo.layer;
        hueBg.transform.SetParent(hueGo.transform, false);
        RectTransform hueBgRt = hueBg.GetComponent<RectTransform>();
        hueBgRt.anchorMin = Vector2.zero;
        hueBgRt.anchorMax = Vector2.one;
        hueBgRt.offsetMin = Vector2.zero;
        hueBgRt.offsetMax = Vector2.zero;

        GameObject slideArea = CreateUIRect("Handle Slide Area", hueGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RectTransform saRt = slideArea.GetComponent<RectTransform>();
        saRt.offsetMin = new Vector2(8f, 0f);
        saRt.offsetMax = new Vector2(-8f, 0f);

        GameObject hueHandle = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        hueHandle.layer = hueGo.layer;
        hueHandle.transform.SetParent(slideArea.transform, false);
        RectTransform hhRt = hueHandle.GetComponent<RectTransform>();
        hhRt.sizeDelta = new Vector2(14f, 28f);
        UnityEngine.UI.Image hhImg = hueHandle.GetComponent<UnityEngine.UI.Image>();
        hhImg.color = Color.white;

        Slider hueSlider = hueGo.GetComponent<Slider>();
        hueSlider.targetGraphic = hhImg;
        hueSlider.handleRect = hhRt;
        hueSlider.direction = Slider.Direction.LeftToRight;
        hueSlider.minValue = 0f;
        hueSlider.maxValue = 1f;
        hueGo.AddComponent<Endowment.UI.HueSliderGradient>();

        // Color Preview + Hex + 4 Presets on right half of ColorSection_DomeCard
        GameObject previewGo = CreateFrostedDomeBox("ColorPreview_DomeCard", colorSec.transform,
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-14f, -34f), new Vector2(180f, 44f), cornerRadius: 18f, interactive: false);
        previewGo.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;

        CreateTMP("Text_Hex", colorSec.transform,
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-194f, -110f), new Vector2(-14f, -84f),
            "#2673F2", 18f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, sharedFont);

        GameObject presetRow = CreateUIRect("PresetRow", colorSec.transform,
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-14f, -124f), new Vector2(180f, 52f));
        string[] presetNames = { "Preset_Red", "Preset_Blue", "Preset_Yellow", "Preset_Green" };
        Color[] presetColors =
        {
            new Color(0.92f, 0.20f, 0.20f, 1f),
            new Color(0.15f, 0.45f, 0.95f, 1f),
            new Color(0.95f, 0.80f, 0.12f, 1f),
            new Color(0.18f, 0.82f, 0.35f, 1f)
        };
        for (int i = 0; i < 4; i++)
        {
            GameObject pBtn = new GameObject(presetNames[i],
                typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
            pBtn.layer = presetRow.layer;
            pBtn.transform.SetParent(presetRow.transform, false);
            RectTransform prt = pBtn.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0f, 0.5f);
            prt.anchorMax = new Vector2(0f, 0.5f);
            prt.pivot = new Vector2(0f, 0.5f);
            prt.anchoredPosition = new Vector2(i * 46f, 0f);
            prt.sizeDelta = new Vector2(40f, 40f);
            ApplyFrostedDomeGlass(pBtn, autoPill: true, interactiveButton: true, tintStrength: 0.55f, tintColor: presetColors[i]);
            UnityEngine.UI.Button b = pBtn.GetComponent<UnityEngine.UI.Button>();
            b.targetGraphic = pBtn.GetComponent<UnityEngine.UI.Image>();
            b.transition = UnityEngine.UI.Selectable.Transition.None;
        }

        colorSec.AddComponent<Endowment.UI.ColorPicker>();

        // 4. Accessory Grid Section (All Frosted + Dome)
        GameObject accSec = CreateFrostedDomeBox("AccessorySection_DomeCard", panel.transform,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -370f), new Vector2(436f, 196f), cornerRadius: 26f, interactive: false);

        CreateTMP("SectionTitle_TMP", accSec.transform,
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -26f), new Vector2(-14f, -6f),
            "Aksesoris", 17f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, new Color(0.92f, 0.97f, 1f, 0.95f), sharedFont);

        GameObject accGrid = CreateUIRect("Accessory_Grid", accSec.transform,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -12f), new Vector2(416f, 152f));
        GridLayoutGroup glg = accGrid.AddComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(96f, 68f);
        glg.spacing = new Vector2(8f, 8f);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 4;
        glg.childAlignment = TextAnchor.MiddleCenter;

        for (int i = 0; i < AccessoryDefinitions.Length; i++)
        {
            var def = AccessoryDefinitions[i];
            string btnName = string.IsNullOrEmpty(def.id) ? "Acc_none" : $"Acc_{def.id}";
            GameObject accBtnGo = new GameObject(btnName,
                typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
            accBtnGo.layer = accGrid.layer;
            accBtnGo.transform.SetParent(accGrid.transform, false);

            ApplyFrostedDomeGlass(accBtnGo, autoPill: false, interactiveButton: true, cornerRadius: 18f);
            UnityEngine.UI.Button accBtn = accBtnGo.GetComponent<UnityEngine.UI.Button>();
            accBtn.targetGraphic = accBtnGo.GetComponent<UnityEngine.UI.Image>();
            accBtn.transition = UnityEngine.UI.Selectable.Transition.None;

            Sprite sp = string.IsNullOrEmpty(def.spriteResourcePath) ? null : Resources.Load<Sprite>(def.spriteResourcePath);
            if (sp != null)
            {
                GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
                iconGo.layer = accBtnGo.layer;
                iconGo.transform.SetParent(accBtnGo.transform, false);
                RectTransform irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0.5f, 1f);
                irt.anchorMax = new Vector2(0.5f, 1f);
                irt.pivot = new Vector2(0.5f, 1f);
                irt.anchoredPosition = new Vector2(0f, -5f);
                irt.sizeDelta = new Vector2(38f, 38f);
                UnityEngine.UI.Image iconImg = iconGo.GetComponent<UnityEngine.UI.Image>();
                iconImg.sprite = sp;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
            }

            CreateTMP("Label_TMP", accBtnGo.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(4f, 3f), new Vector2(-4f, sp != null ? 24f : 64f),
                def.label, sp != null ? 13f : 16f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, sharedFont);
        }

        // 5. Aura Selector Bar (All Frosted + Dome)
        GameObject auraBar = CreateFrostedDomeBox("AuraSelector_DomeBar", panel.transform,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 18f), new Vector2(436f, 58f), cornerRadius: 28f, interactive: false);

        CreateGlassButton("BtnPrevAura", auraBar.transform, "<",
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(10f, 0f), new Vector2(54f, 42f), 22f, sharedFont);

        CreateGlassButton("BtnNextAura", auraBar.transform, ">",
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-10f, 0f), new Vector2(54f, 42f), 22f, sharedFont);

        CreateTMP("AuraName_TMP", auraBar.transform, Vector2.zero, Vector2.one,
            new Vector2(72f, 4f), new Vector2(-72f, -4f),
            "Aura: Default Aura", 20f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, sharedFont);

        return panel;
    }

    // ───────────────────────────── Refresh & Actions ─────────────────────────────

    public void RefreshUI()
    {
        FishData data = PlayerDataRepository.GetPlayerFish();
        if (data == null) return;

        ResolvePlayerFish();
        if (playerFish3DView != null)
        {
            playerFish3DView.ApplyCustomization(data.tier, data.colorVariant, data.selectedAccessoryId, data.selectedAuraId);
        }

        if (colorPicker != null && !string.IsNullOrEmpty(data.colorVariant) && colorPicker.CurrentHex != data.colorVariant)
        {
            colorPicker.SetColorFromHex(data.colorVariant, notifySave: false);
        }

        string activeAuraDisplay = ResolveAuraDisplayName(data.selectedAuraId);
        if (fishInfoText != null)
        {
            string accessoryText = string.IsNullOrEmpty(data.selectedAccessoryId) ? "None" : data.selectedAccessoryId;
            string tierLower = !string.IsNullOrEmpty(data.tier) ? data.tier.ToLowerInvariant() : "common";
            string tierColor = "#FFFFFF";
            if (tierLower.Contains("rare") || tierLower.Contains("tier2")) tierColor = "#5CD6FF";
            else if (tierLower.Contains("epic") || tierLower.Contains("tier3")) tierColor = "#D07AFF";
            else if (tierLower.Contains("legendary") || tierLower.Contains("tier4")) tierColor = "#FFD23F";
            fishInfoText.text = $"Species: {data.species} | <color={tierColor}><b>Tier: {data.tier}</b></color>\nColor: {data.colorVariant} | Acc: {accessoryText} | Aura: {activeAuraDisplay}";
        }

        if (auraSelectorLabel != null)
        {
            auraSelectorLabel.text = $"Aura: {activeAuraDisplay}";
        }

        RefreshAccessorySlotStates(data.selectedAccessoryId);
    }

    private void RefreshAccessorySlotStates(string equippedAccessoryId)
    {
        string cleanEquipped = string.IsNullOrEmpty(equippedAccessoryId) ? "" : equippedAccessoryId.Trim();

        for (int i = 0; i < accessorySlots.Count; i++)
        {
            var slot = accessorySlots[i];
            if (slot.button == null) continue;

            string itemId = string.IsNullOrEmpty(slot.accessoryId) ? "" : slot.accessoryId.Trim();
            bool isNoneOption = string.IsNullOrEmpty(itemId) || string.Equals(itemId, "none", StringComparison.OrdinalIgnoreCase);
            bool isOwned = isNoneOption || PlayerDataRepository.IsAccessoryOwned(itemId);
            bool isEquipped = isNoneOption
                ? string.IsNullOrEmpty(cleanEquipped) || string.Equals(cleanEquipped, "none", StringComparison.OrdinalIgnoreCase)
                : string.Equals(cleanEquipped, itemId, StringComparison.OrdinalIgnoreCase);

            slot.button.interactable = isOwned;
            slot.button.transform.localScale = isEquipped ? new Vector3(1.05f, 1.05f, 1f) : Vector3.one;

            LiquidGlassUI glass = slot.button.GetComponent<LiquidGlassUI>();
            if (glass != null)
            {
                if (isEquipped)
                {
                    glass.tintStrength = 0.28f;
                    glass.tintColor = new Color(0.45f, 1f, 0.85f, 1f);
                }
                else if (!isOwned)
                {
                    glass.tintStrength = 0.22f;
                    glass.tintColor = new Color(0.18f, 0.22f, 0.30f, 1f);
                }
                else
                {
                    glass.tintStrength = 0f;
                    glass.tintColor = Color.white;
                }
                glass.SyncMaterialProperties();
            }

            if (slot.iconImage != null)
            {
                slot.iconImage.color = isOwned ? Color.white : new Color(0.45f, 0.48f, 0.55f, 0.55f);
            }
            if (slot.labelTmp != null)
            {
                slot.labelTmp.color = isOwned ? Color.white : new Color(0.75f, 0.80f, 0.86f, 0.65f);
            }

            UpdateLockBadge(slot.button.transform, !isOwned);
        }
    }

    private void SelectAccessory(string accessoryId)
    {
        bool isNoneOption = string.IsNullOrEmpty(accessoryId) || string.Equals(accessoryId.Trim(), "none", StringComparison.OrdinalIgnoreCase);
        if (!isNoneOption && !PlayerDataRepository.IsAccessoryOwned(accessoryId))
        {
            RefreshUI();
            return;
        }

        if (AudioManager.Instance != null) AudioManager.Instance.PlayUISelect();
        PlayerDataRepository.SaveSelectedAccessory(accessoryId);
        RefreshUI();
    }

    private void CycleOwnedAura(int step)
    {
        List<string> available = new List<string> { AuraCatalogConfig.DEFAULT_AURA_ID };
        if (AuraCatalogConfig.Instance != null && AuraCatalogConfig.Instance.items != null)
        {
            foreach (var item in AuraCatalogConfig.Instance.items)
            {
                if (item != null && !string.IsNullOrEmpty(item.auraId) && PlayerDataRepository.IsAuraOwned(item.auraId))
                {
                    available.Add(item.auraId);
                }
            }
        }

        string current = PlayerDataRepository.GetSelectedAuraId();
        int idx = 0;
        for (int i = 0; i < available.Count; i++)
        {
            if (string.Equals(available[i], current, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }

        int nextIdx = (idx + step % available.Count + available.Count) % available.Count;
        if (AudioManager.Instance != null) AudioManager.Instance.PlayUISelect();
        PlayerDataRepository.SaveSelectedAura(available[nextIdx]);
        RefreshUI();
    }

    private static string ResolveAuraDisplayName(string auraId)
    {
        if (string.IsNullOrEmpty(auraId) ||
            string.Equals(auraId, AuraCatalogConfig.DEFAULT_AURA_ID, StringComparison.OrdinalIgnoreCase))
        {
            return "Default Aura";
        }
        AuraCatalogItem item = AuraCatalogConfig.Instance != null ? AuraCatalogConfig.Instance.FindById(auraId) : null;
        return item != null ? item.displayName : "Default Aura";
    }

    private static void UpdateLockBadge(Transform buttonRoot, bool locked)
    {
        Transform existing = buttonRoot.Find("LockBadge");
        if (!locked)
        {
            if (existing != null) existing.gameObject.SetActive(false);
            return;
        }

        if (existing == null)
        {
            GameObject badgeObj = new GameObject("LockBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            badgeObj.layer = buttonRoot.gameObject.layer;
            badgeObj.transform.SetParent(buttonRoot, false);
            RectTransform rt = badgeObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-4f, -4f);
            rt.sizeDelta = new Vector2(20f, 20f);

            UnityEngine.UI.Image lockImg = badgeObj.GetComponent<UnityEngine.UI.Image>();
            lockImg.sprite = GetOrCreateLockSprite();
            lockImg.color = new Color(1f, 0.85f, 0.28f, 0.96f);
            lockImg.raycastTarget = false;
            existing = badgeObj.transform;
        }

        existing.gameObject.SetActive(true);
    }

    private static Sprite GetOrCreateLockSprite()
    {
        if (cachedLockSprite != null) return cachedLockSprite;
        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color32 clear = new Color32(0, 0, 0, 0);
        Color32 shadow = new Color32(20, 28, 42, 210);
        Color32 white = new Color32(255, 255, 255, 255);
        Color32 hole = new Color32(35, 42, 56, 255);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool inBadgeBg = ((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f)) <= 14.5f * 14.5f;
                Color32 c = inBadgeBg ? shadow : clear;
                if (x >= 8 && x <= 23 && y >= 6 && y <= 16)
                {
                    bool keyhole = ((x - 15.5f) * (x - 15.5f) + (y - 12f) * (y - 12f) <= 2.1f * 2.1f)
                                   || (x >= 14 && x <= 17 && y >= 8 && y <= 12);
                    c = keyhole ? hole : white;
                }
                else
                {
                    float dx = x - 15.5f;
                    float dy = y - 16.0f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (y >= 16 && r >= 3.4f && r <= 6.2f) c = white;
                }
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        cachedLockSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return cachedLockSprite;
    }

    // ───────────────────────────── Liquid Glass UI Helpers ─────────────────────────────

    public static LiquidGlassUI ApplyFrostedDomeGlass(
        GameObject target,
        bool autoPill,
        bool interactiveButton,
        float cornerRadius = 28f,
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
        glass.ApplyPreset(LiquidGlassUI.GlassPreset.FrostedGlass);
        glass.bevelMode = LiquidGlassUI.BevelMode.DomeMagnifier;
        glass.refraction = 0.80f;
        glass.edgeHighlight = 0.08f;
        glass.specular = 0.15f;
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

    private static TMP_FontAsset ResolveSharedFont(Transform root)
    {
        if (GlobalFontManager.IndieTMPFont != null) return GlobalFontManager.IndieTMPFont;
        if (root == null) return null;
        TextMeshProUGUI tmp = root.GetComponentInChildren<TextMeshProUGUI>(true);
        return tmp != null ? tmp.font : null;
    }

    private static GameObject CreateUIRect(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;
        return go;
    }

    private static GameObject CreateFrostedDomeBox(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size,
        float cornerRadius, bool interactive)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;
        ApplyFrostedDomeGlass(go, autoPill: false, interactiveButton: interactive, cornerRadius: cornerRadius);
        return go;
    }

    private static GameObject CreateGlassButton(string name, Transform parent, string text,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size,
        float fontSize, TMP_FontAsset font, float tintStrength = 0f, Color? tintColor = null)
    {
        GameObject go = new GameObject(name,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        ApplyFrostedDomeGlass(go, autoPill: true, interactiveButton: true, tintStrength: tintStrength, tintColor: tintColor);
        UnityEngine.UI.Button btn = go.GetComponent<UnityEngine.UI.Button>();
        btn.targetGraphic = go.GetComponent<UnityEngine.UI.Image>();
        btn.transition = UnityEngine.UI.Selectable.Transition.None;

        CreateTMP("Label_TMP", go.transform, Vector2.zero, Vector2.one,
            Vector2.zero, Vector2.zero, text, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white, font);
        return go;
    }

    private static TextMeshProUGUI CreateTMP(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
        string text, float fontSize, FontStyles style, TextAlignmentOptions alignment, Color color, TMP_FontAsset font)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        rt.localScale = Vector3.one;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }
}
