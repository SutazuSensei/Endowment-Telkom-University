using System;
using System.Collections;
using System.Collections.Generic;
using Endowment.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Replaces click-to-clean algae in Personal Aquarium with organic glass-splatter algae spots
/// that gradually multiply and widen (capped below full-screen coverage) and are scrubbed clean
/// via opacity reduction using a white Glass Scraper cursor for coin rewards.
/// </summary>
[DefaultExecutionOrder(-40)]
public class AquariumGlassAlgaeController : MonoBehaviour
{
    private const string TARGET_SCENE_NAME = "Aquarium";
    private const string SPLATTER_RESOURCE_PREFIX = "Sprites/Aquarium/AlgaeSplatter_";
    private const string SCRAPER_RESOURCE_PATH = "Sprites/Aquarium/GlassScraperCursor";

    public static AquariumGlassAlgaeController Instance { get; private set; }
    public bool IsCleanModeActive => cleanModeActive;

    private sealed class AlgaeSpot
    {
        public GameObject go;
        public RectTransform rt;
        public UnityEngine.UI.Image image;
        public float size;
        public float maxSize;
        public float opacity;
        public float maxOpacity;
        public float pulsePhase;
    }

    [Header("Growth & Coverage Limits")]
    [SerializeField] private int initialSpotCount = 3;
    [SerializeField] private int maxActiveSpots = 14;
    [SerializeField, Range(0.08f, 0.45f)] private float maxScreenCoverageRatio = 0.28f;
    [SerializeField] private float minSpawnInterval = 15f;
    [SerializeField] private float maxSpawnInterval = 23f;

    private readonly List<AlgaeSpot> activeSpots = new List<AlgaeSpot>();
    private readonly Sprite[] splatterSprites = new Sprite[4];
    private Sprite scraperSprite;
    private static Sprite cachedSparkleSprite;

    private Canvas hudCanvas;
    private RectTransform overlayLayer;
    private RectTransform scraperCursorRt;
    private UnityEngine.UI.Image scraperCursorImg;
    private GameObject cleanBannerGo;
    private TMP_FontAsset sharedFont;

    private AquariumDropdownHUDController subscribedHud;
    private bool cleanModeActive = false;
    private bool scrubStartedOnButton = false;
    private Vector2 prevPointerLocal;
    private bool hasPrevPointer = false;
    private float prevMouseX = 0f;
    private float scraperTilt = 0f;

    private float nextSpawnTime = 0f;
    private float coinAccumulator = 0f;
    private float nextSfxTime = 0f;
    private float nextPopupTime = 0f;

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

        if (Instance != null || FindFirstObjectByType<AquariumGlassAlgaeController>() != null)
            return;

        GameObject go = new GameObject("AquariumGlassAlgaeController");
        go.AddComponent<AquariumGlassAlgaeController>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        LoadSprites();
    }

    private void Start()
    {
        EnsureOverlaySetup();
        BindHudCleanEvent();
        SpawnInitialSpots();
        ScheduleNextSpawn();
    }

    private void OnDisable()
    {
        ExitCleanMode();
        if (subscribedHud != null)
        {
            subscribedHud.OnCleanRequested -= HandleCleanRequested;
            subscribedHud = null;
        }
    }

    private void OnDestroy()
    {
        ExitCleanMode();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ───────────────────────────── Setup ─────────────────────────────

    private void LoadSprites()
    {
        for (int i = 0; i < splatterSprites.Length; i++)
        {
            splatterSprites[i] = Resources.Load<Sprite>($"{SPLATTER_RESOURCE_PREFIX}{i}");
        }
        scraperSprite = Resources.Load<Sprite>(SCRAPER_RESOURCE_PATH);
    }

    private void EnsureOverlaySetup()
    {
        if (hudCanvas == null)
        {
            hudCanvas = FindAquariumCanvas();
        }
        if (hudCanvas == null) return;

        Transform canvasTr = hudCanvas.transform;
        ResolveFont(canvasTr);

        if (overlayLayer == null)
        {
            Transform existing = canvasTr.Find("AlgaeGlassOverlay_Layer");
            GameObject layerGo;
            if (existing != null)
            {
                layerGo = existing.gameObject;
            }
            else
            {
                layerGo = new GameObject("AlgaeGlassOverlay_Layer", typeof(RectTransform));
                layerGo.layer = canvasTr.gameObject.layer;
                layerGo.transform.SetParent(canvasTr, false);
                layerGo.transform.SetAsFirstSibling();
            }

            overlayLayer = layerGo.GetComponent<RectTransform>();
            overlayLayer.anchorMin = Vector2.zero;
            overlayLayer.anchorMax = Vector2.one;
            overlayLayer.pivot = new Vector2(0.5f, 0.5f);
            overlayLayer.offsetMin = Vector2.zero;
            overlayLayer.offsetMax = Vector2.zero;
            overlayLayer.localScale = Vector3.one;
        }

        EnsureCleanBanner(canvasTr);
        EnsureScraperCursor(canvasTr);
    }

    private Canvas FindAquariumCanvas()
    {
        Scene s = gameObject.scene;
        if (s.IsValid())
        {
            GameObject[] roots = s.GetRootGameObjects();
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

    private void ResolveFont(Transform root)
    {
        if (GlobalFontManager.IndieTMPFont != null)
        {
            sharedFont = GlobalFontManager.IndieTMPFont;
            return;
        }
        if (root == null) return;
        TextMeshProUGUI tmp = root.GetComponentInChildren<TextMeshProUGUI>(true);
        if (tmp != null && tmp.font != null)
        {
            sharedFont = tmp.font;
        }
    }

    private void BindHudCleanEvent()
    {
        AquariumDropdownHUDController hud = FindFirstObjectByType<AquariumDropdownHUDController>();
        if (hud != null && hud != subscribedHud)
        {
            if (subscribedHud != null)
            {
                subscribedHud.OnCleanRequested -= HandleCleanRequested;
            }
            subscribedHud = hud;
            subscribedHud.OnCleanRequested += HandleCleanRequested;
        }
    }

    private void EnsureCleanBanner(Transform canvasTr)
    {
        if (cleanBannerGo != null) return;

        Transform existing = canvasTr.Find("CleanMode_Banner");
        if (existing != null)
        {
            cleanBannerGo = existing.gameObject;
            cleanBannerGo.SetActive(false);
            return;
        }

        cleanBannerGo = new GameObject("CleanMode_Banner",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        cleanBannerGo.layer = canvasTr.gameObject.layer;
        cleanBannerGo.transform.SetParent(canvasTr, false);

        RectTransform bannerRt = cleanBannerGo.GetComponent<RectTransform>();
        bannerRt.anchorMin = new Vector2(0.5f, 1f);
        bannerRt.anchorMax = new Vector2(0.5f, 1f);
        bannerRt.pivot = new Vector2(0.5f, 1f);
        bannerRt.anchoredPosition = new Vector2(0f, -24f);
        bannerRt.sizeDelta = new Vector2(560f, 58f);
        bannerRt.localScale = Vector3.one;

        ApplyFrostedDomeGlass(cleanBannerGo, autoPill: true, interactiveButton: false);

        GameObject txtGo = new GameObject("Banner_TMP", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtGo.layer = cleanBannerGo.layer;
        txtGo.transform.SetParent(cleanBannerGo.transform, false);
        RectTransform txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(22f, 4f);
        txtRt.offsetMax = new Vector2(-124f, -4f);

        TextMeshProUGUI bannerTmp = txtGo.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) bannerTmp.font = sharedFont;
        bannerTmp.text = "Mode Bersih — Gosok kaca untuk bersihkan alga";
        bannerTmp.fontSize = 19f;
        bannerTmp.fontStyle = FontStyles.Bold;
        bannerTmp.alignment = TextAlignmentOptions.MidlineLeft;
        bannerTmp.color = Color.white;
        bannerTmp.raycastTarget = false;

        GameObject doneGo = new GameObject("CleanDone_Button",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
        doneGo.layer = cleanBannerGo.layer;
        doneGo.transform.SetParent(cleanBannerGo.transform, false);
        RectTransform doneRt = doneGo.GetComponent<RectTransform>();
        doneRt.anchorMin = new Vector2(1f, 0.5f);
        doneRt.anchorMax = new Vector2(1f, 0.5f);
        doneRt.pivot = new Vector2(1f, 0.5f);
        doneRt.anchoredPosition = new Vector2(-10f, 0f);
        doneRt.sizeDelta = new Vector2(104f, 42f);

        ApplyFrostedDomeGlass(doneGo, autoPill: true, interactiveButton: true, tintStrength: 0.16f, tintColor: new Color(0.40f, 0.92f, 1f, 1f));

        GameObject doneLblGo = new GameObject("Label_TMP", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        doneLblGo.layer = doneGo.layer;
        doneLblGo.transform.SetParent(doneGo.transform, false);
        RectTransform dlRt = doneLblGo.GetComponent<RectTransform>();
        dlRt.anchorMin = Vector2.zero;
        dlRt.anchorMax = Vector2.one;
        dlRt.offsetMin = Vector2.zero;
        dlRt.offsetMax = Vector2.zero;
        TextMeshProUGUI doneTmp = doneLblGo.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) doneTmp.font = sharedFont;
        doneTmp.text = "Selesai";
        doneTmp.fontSize = 19f;
        doneTmp.fontStyle = FontStyles.Bold;
        doneTmp.alignment = TextAlignmentOptions.Center;
        doneTmp.color = Color.white;
        doneTmp.raycastTarget = false;

        UnityEngine.UI.Button doneBtn = doneGo.GetComponent<UnityEngine.UI.Button>();
        doneBtn.targetGraphic = doneGo.GetComponent<UnityEngine.UI.Image>();
        doneBtn.transition = UnityEngine.UI.Selectable.Transition.None;
        doneBtn.onClick.AddListener(ExitCleanMode);

        cleanBannerGo.SetActive(false);
    }

    private void EnsureScraperCursor(Transform canvasTr)
    {
        if (scraperCursorRt != null) return;

        Transform existing = canvasTr.Find("ScraperCursor_Image");
        GameObject cursorGo;
        if (existing != null)
        {
            cursorGo = existing.gameObject;
        }
        else
        {
            cursorGo = new GameObject("ScraperCursor_Image",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            cursorGo.layer = canvasTr.gameObject.layer;
            cursorGo.transform.SetParent(canvasTr, false);
        }

        scraperCursorRt = cursorGo.GetComponent<RectTransform>();
        scraperCursorRt.anchorMin = new Vector2(0.5f, 0.5f);
        scraperCursorRt.anchorMax = new Vector2(0.5f, 0.5f);
        scraperCursorRt.pivot = new Vector2(0.44f, 0.56f);
        scraperCursorRt.sizeDelta = new Vector2(88f, 88f);
        scraperCursorRt.localScale = Vector3.one;

        scraperCursorImg = cursorGo.GetComponent<UnityEngine.UI.Image>();
        scraperCursorImg.sprite = scraperSprite;
        scraperCursorImg.preserveAspect = true;
        scraperCursorImg.color = Color.white;
        scraperCursorImg.raycastTarget = false;

        cursorGo.SetActive(false);
    }

    // ───────────────────────────── Public Clean Mode API ─────────────────────────────

    private void HandleCleanRequested()
    {
        ToggleCleanMode();
    }

    public void ToggleCleanMode()
    {
        if (cleanModeActive) ExitCleanMode();
        else EnterCleanMode();
    }

    public void EnterCleanMode()
    {
        EnsureOverlaySetup();
        if (cleanModeActive) return;

        if (AquariumCollectionController.Instance != null && AquariumCollectionController.Instance.IsOpen)
        {
            AquariumCollectionController.Instance.CloseCollection();
        }

        AquariumCoralPlacementController coralCtrl = FindFirstObjectByType<AquariumCoralPlacementController>();
        if (coralCtrl != null && coralCtrl.IsEditModeActive)
        {
            coralCtrl.ExitEditMode();
        }

        cleanModeActive = true;
        hasPrevPointer = false;
        scrubStartedOnButton = false;
        prevMouseX = Input.mousePosition.x;
        scraperTilt = 0f;

        Cursor.visible = false;

        if (cleanBannerGo != null)
        {
            cleanBannerGo.SetActive(true);
            cleanBannerGo.transform.SetAsLastSibling();
        }

        if (scraperCursorRt != null)
        {
            scraperCursorRt.gameObject.SetActive(true);
            scraperCursorRt.transform.SetAsLastSibling();
            UpdateScraperCursorTransform();
        }
    }

    public void ExitCleanMode()
    {
        cleanModeActive = false;
        hasPrevPointer = false;
        scrubStartedOnButton = false;

        Cursor.visible = true;
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);

        if (scraperCursorRt != null)
        {
            scraperCursorRt.gameObject.SetActive(false);
        }
        if (cleanBannerGo != null)
        {
            cleanBannerGo.SetActive(false);
        }
    }

    // ───────────────────────────── Update Loop ─────────────────────────────

    private void Update()
    {
        if (subscribedHud == null)
        {
            BindHudCleanEvent();
        }

        EnsureOverlaySetup();

        UpdateAlgaeGrowth();

        if (cleanModeActive)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ExitCleanMode();
                return;
            }
            UpdateScraperScrub();
        }
    }

    private void UpdateAlgaeGrowth()
    {
        float dt = Time.deltaTime;
        float coverage = ComputeCoverageRatio();
        bool allowWidening = coverage < maxScreenCoverageRatio;

        for (int i = activeSpots.Count - 1; i >= 0; i--)
        {
            AlgaeSpot s = activeSpots[i];
            if (s == null || s.go == null)
            {
                activeSpots.RemoveAt(i);
                continue;
            }

            if (allowWidening)
            {
                s.size = Mathf.MoveTowards(s.size, s.maxSize, 2.0f * dt);
                s.rt.sizeDelta = new Vector2(s.size, s.size);
            }

            if (allowWidening || s.opacity < 0.45f)
            {
                s.opacity = Mathf.MoveTowards(s.opacity, s.maxOpacity, 0.0075f * dt);
            }

            s.image.color = new Color(1f, 1f, 1f, s.opacity);
        }

        if (Time.time >= nextSpawnTime)
        {
            ScheduleNextSpawn();
            if (activeSpots.Count < maxActiveSpots && ComputeCoverageRatio() < maxScreenCoverageRatio)
            {
                SpawnSplatterSpot(initial: false);
            }
        }
    }

    private void ScheduleNextSpawn()
    {
        nextSpawnTime = Time.time + UnityEngine.Random.Range(minSpawnInterval, maxSpawnInterval);
    }

    private void SpawnInitialSpots()
    {
        if (overlayLayer == null) return;
        int count = Mathf.Clamp(initialSpotCount, 0, maxActiveSpots);
        for (int i = 0; i < count; i++)
        {
            SpawnSplatterSpot(initial: true, slotIndex: i, totalSlots: count);
        }
    }

    private void SpawnSplatterSpot(bool initial, int slotIndex = -1, int totalSlots = 0)
    {
        if (overlayLayer == null) return;

        Sprite chosenSprite = PickRandomSplatterSprite();
        if (chosenSprite == null) return;

        Rect r = overlayLayer.rect;
        float w = Mathf.Max(320f, r.width);
        float h = Mathf.Max(320f, r.height);

        float marginX = Mathf.Min(120f, w * 0.14f);
        float marginTop = Mathf.Min(140f, h * 0.18f);
        float marginBottom = Mathf.Min(110f, h * 0.14f);

        float minX = r.xMin + marginX;
        float maxX = r.xMax - marginX;
        float minY = r.yMin + marginBottom;
        float maxY = r.yMax - marginTop;

        float x;
        if (slotIndex >= 0 && totalSlots > 1)
        {
            float seg = (maxX - minX) / totalSlots;
            x = UnityEngine.Random.Range(minX + seg * slotIndex, minX + seg * (slotIndex + 1));
        }
        else
        {
            x = UnityEngine.Random.Range(minX, maxX);
        }
        float y = UnityEngine.Random.Range(minY, maxY);

        GameObject go = new GameObject($"AlgaeSplatter_{activeSpots.Count}",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        go.layer = overlayLayer.gameObject.layer;
        go.transform.SetParent(overlayLayer, false);

        float initSize = initial ? UnityEngine.Random.Range(75f, 110f) : UnityEngine.Random.Range(68f, 96f);
        float initAlpha = initial ? UnityEngine.Random.Range(0.25f, 0.38f) : UnityEngine.Random.Range(0.20f, 0.32f);
        float targetMaxSize = UnityEngine.Random.Range(195f, 265f);
        float targetMaxAlpha = UnityEngine.Random.Range(0.78f, 0.88f);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(initSize, initSize);
        rt.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
        rt.localScale = Vector3.one;

        UnityEngine.UI.Image img = go.GetComponent<UnityEngine.UI.Image>();
        img.sprite = chosenSprite;
        img.preserveAspect = true;
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, initAlpha);

        activeSpots.Add(new AlgaeSpot
        {
            go = go,
            rt = rt,
            image = img,
            size = initSize,
            maxSize = targetMaxSize,
            opacity = initAlpha,
            maxOpacity = targetMaxAlpha,
            pulsePhase = UnityEngine.Random.Range(0f, 100f)
        });
    }

    private Sprite PickRandomSplatterSprite()
    {
        int valid = 0;
        for (int i = 0; i < splatterSprites.Length; i++)
        {
            if (splatterSprites[i] != null) valid++;
        }
        if (valid == 0) return null;

        int pick = UnityEngine.Random.Range(0, splatterSprites.Length);
        for (int attempt = 0; attempt < splatterSprites.Length; attempt++)
        {
            int idx = (pick + attempt) % splatterSprites.Length;
            if (splatterSprites[idx] != null) return splatterSprites[idx];
        }
        return null;
    }

    private float ComputeCoverageRatio()
    {
        if (overlayLayer == null) return 0f;
        Rect r = overlayLayer.rect;
        float canvasArea = Mathf.Max(1f, r.width * r.height);
        float covered = 0f;

        for (int i = 0; i < activeSpots.Count; i++)
        {
            AlgaeSpot s = activeSpots[i];
            if (s == null || s.go == null) continue;
            float radius = s.size * 0.5f;
            covered += Mathf.PI * radius * radius * s.opacity;
        }
        return covered / canvasArea;
    }

    // ───────────────────────────── White Glass Scraper Scrubbing ─────────────────────────────

    private void UpdateScraperCursorTransform()
    {
        if (scraperCursorRt == null || hudCanvas == null) return;

        RectTransform canvasRt = hudCanvas.transform as RectTransform;
        if (canvasRt == null) return;

        Camera uiCam = hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, Input.mousePosition, uiCam, out Vector2 localPt))
        {
            scraperCursorRt.anchoredPosition = localPt;
        }

        float mouseDx = Input.mousePosition.x - prevMouseX;
        prevMouseX = Input.mousePosition.x;
        float velX = Time.deltaTime > 0.0001f ? mouseDx / Time.deltaTime : 0f;
        float targetTilt = Mathf.Clamp(-velX * 0.012f, -14f, 14f);
        scraperTilt = Mathf.Lerp(scraperTilt, targetTilt, 16f * Time.deltaTime);
        scraperCursorRt.localRotation = Quaternion.Euler(0f, 0f, scraperTilt);
    }

    private void UpdateScraperScrub()
    {
        UpdateScraperCursorTransform();
        if (overlayLayer == null) return;

        Camera uiCam = hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayLayer, Input.mousePosition, uiCam, out Vector2 pointerLocal))
            return;

        if (Input.GetMouseButtonDown(0))
        {
            scrubStartedOnButton = IsPointerOverSelectableUI();
            prevPointerLocal = pointerLocal;
            hasPrevPointer = true;

            if (!scrubStartedOnButton)
            {
                ApplyScrubAt(pointerLocal, 14f);
            }
            return;
        }

        if (Input.GetMouseButton(0) && !scrubStartedOnButton)
        {
            float dist = hasPrevPointer ? Vector2.Distance(pointerLocal, prevPointerLocal) : 0f;
            prevPointerLocal = pointerLocal;
            hasPrevPointer = true;

            if (dist > 0.2f)
            {
                ApplyScrubAt(pointerLocal, dist);
            }
        }
        else if (Input.GetMouseButtonUp(0))
        {
            scrubStartedOnButton = false;
            hasPrevPointer = false;
        }
    }

    private static bool IsPointerOverSelectableUI()
    {
        if (EventSystem.current == null) return false;
        var ped = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
        var results = new List<RaycastResult>();
        EventSystem.current.RaycastAll(ped, results);
        for (int i = 0; i < results.Count; i++)
        {
            GameObject go = results[i].gameObject;
            if (go != null && go.GetComponentInParent<Selectable>() != null)
                return true;
        }
        return false;
    }

    private void ApplyScrubAt(Vector2 scrubCenterLocal, float scrubDistancePx)
    {
        bool touchedAnySpot = false;

        for (int i = activeSpots.Count - 1; i >= 0; i--)
        {
            AlgaeSpot s = activeSpots[i];
            if (s == null || s.go == null)
            {
                activeSpots.RemoveAt(i);
                continue;
            }

            float spotRadius = s.size * 0.5f;
            float effectiveRadius = spotRadius + 52f;
            float dist = Vector2.Distance(scrubCenterLocal, s.rt.anchoredPosition);
            if (dist > effectiveRadius) continue;

            touchedAnySpot = true;

            float falloff = Mathf.Clamp01(1.15f - dist / effectiveRadius);
            float removedOpacity = (scrubDistancePx / 250f) * falloff;
            float actualRemoved = Mathf.Min(s.opacity, removedOpacity);
            s.opacity = Mathf.Max(0f, s.opacity - removedOpacity);
            s.image.color = new Color(1f, 1f, 1f, s.opacity);

            float sizeT = Mathf.InverseLerp(80f, 265f, s.maxSize);
            coinAccumulator += actualRemoved * Mathf.Lerp(95f, 220f, sizeT);

            if (s.opacity <= 0.025f)
            {
                int bonus = Mathf.RoundToInt(Mathf.Lerp(20f, 45f, sizeT));
                Vector2 clearPos = s.rt.anchoredPosition;
                Destroy(s.go);
                activeSpots.RemoveAt(i);

                if (PointsHandler.Instance != null && bonus > 0)
                {
                    PointsHandler.Instance.AddPoints(bonus);
                }
                if (AudioManager.Instance != null && Time.time >= nextSfxTime)
                {
                    nextSfxTime = Time.time + 0.26f;
                    AudioManager.Instance.PlayClearAlgae();
                }
                SpawnSpotClearFeedback(clearPos, bonus);
            }
        }

        if (touchedAnySpot)
        {
            if (AudioManager.Instance != null && Time.time >= nextSfxTime)
            {
                nextSfxTime = Time.time + 0.26f;
                AudioManager.Instance.PlayClearAlgae();
            }

            if (coinAccumulator >= 25f)
            {
                int coins = Mathf.FloorToInt(coinAccumulator);
                coinAccumulator -= coins;
                if (PointsHandler.Instance != null && coins > 0)
                {
                    PointsHandler.Instance.AddPoints(coins);
                }
                if (Time.time >= nextPopupTime)
                {
                    nextPopupTime = Time.time + 0.28f;
                    SpawnFloatingCoinPopup(scrubCenterLocal, coins);
                }
            }
        }
    }

    private void SpawnSpotClearFeedback(Vector2 anchoredPos, int bonusCoins)
    {
        SpawnFloatingCoinPopup(anchoredPos, bonusCoins, scaleBoost: 1.25f);
        if (overlayLayer == null) return;

        Sprite glow = GetOrCreateSparkleSprite();
        for (int i = 0; i < 6; i++)
        {
            GameObject pGo = new GameObject("AlgaeClearSparkle", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            pGo.layer = overlayLayer.gameObject.layer;
            pGo.transform.SetParent(overlayLayer, false);
            RectTransform rt = pGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos + UnityEngine.Random.insideUnitCircle * 28f;
            float sz = UnityEngine.Random.Range(18f, 30f);
            rt.sizeDelta = new Vector2(sz, sz);

            UnityEngine.UI.Image img = pGo.GetComponent<UnityEngine.UI.Image>();
            img.sprite = glow;
            img.raycastTarget = false;
            img.color = (i % 2 == 0) ? new Color(0.55f, 1f, 0.80f, 0.92f) : new Color(1f, 0.90f, 0.35f, 0.95f);

            float ang = (Mathf.PI * 2f * i / 6f) + UnityEngine.Random.Range(-0.25f, 0.25f);
            Vector2 vel = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * UnityEngine.Random.Range(85f, 165f);
            StartCoroutine(AnimateBurstParticleRoutine(pGo, rt, img, vel));
        }
    }

    private IEnumerator AnimateBurstParticleRoutine(GameObject go, RectTransform rt, UnityEngine.UI.Image img, Vector2 vel)
    {
        float dur = 0.48f;
        float elapsed = 0f;
        Color baseCol = img.color;
        while (elapsed < dur && go != null)
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            float t = Mathf.Clamp01(elapsed / dur);
            rt.anchoredPosition += vel * dt;
            vel *= Mathf.Max(0f, 1f - 3.2f * dt);
            rt.localScale = Vector3.one * (1f - t * 0.7f);
            img.color = new Color(baseCol.r, baseCol.g, baseCol.b, baseCol.a * (1f - t * t));
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    private void SpawnFloatingCoinPopup(Vector2 anchoredPos, int amount, float scaleBoost = 1f)
    {
        if (overlayLayer == null || amount <= 0) return;

        GameObject popGo = new GameObject("AlgaeCoinPopup", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        popGo.layer = overlayLayer.gameObject.layer;
        popGo.transform.SetParent(overlayLayer, false);

        RectTransform rt = popGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos + new Vector2(0f, 16f);
        rt.sizeDelta = new Vector2(180f, 52f);
        rt.localScale = Vector3.one * scaleBoost;

        TextMeshProUGUI tmp = popGo.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) tmp.font = sharedFont;
        tmp.text = $"+{amount}";
        tmp.fontSize = 30f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 0.89f, 0.30f, 1f);
        tmp.outlineWidth = 0.22f;
        tmp.outlineColor = new Color32(18, 48, 42, 240);
        tmp.raycastTarget = false;

        StartCoroutine(AnimatePopupRoutine(popGo, rt, tmp));
    }

    private IEnumerator AnimatePopupRoutine(GameObject go, RectTransform rt, TextMeshProUGUI tmp)
    {
        float dur = 0.65f;
        float elapsed = 0f;
        Vector2 startPos = rt.anchoredPosition;
        while (elapsed < dur && go != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            rt.anchoredPosition = startPos + new Vector2(0f, 68f * (1f - Mathf.Pow(1f - t, 2f)));
            Color c = tmp.color;
            c.a = t < 0.55f ? 1f : Mathf.Clamp01(1f - (t - 0.55f) / 0.45f);
            tmp.color = c;
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    private static Sprite GetOrCreateSparkleSprite()
    {
        if (cachedSparkleSprite != null) return cachedSparkleSprite;
        const int s = 32;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float c = (s - 1) * 0.5f;
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        tex.Apply();
        cachedSparkleSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
        return cachedSparkleSprite;
    }

    private static LiquidGlassUI ApplyFrostedDomeGlass(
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
}
