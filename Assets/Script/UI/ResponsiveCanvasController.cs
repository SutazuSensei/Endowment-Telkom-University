using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace Endowment.UI
{
    /// <summary>
    /// Adapts Canvas scaling, UI anchors/layouts, modal overlays, and background coverage
    /// cleanly for Mobile Portrait viewports while preserving Desktop 16:9 (1920x1080) verbatim.
    /// Runs before other scene Awake/OnEnable hooks so swim bounds and spawners see updated rects.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    [RequireComponent(typeof(Canvas))]
    [RequireComponent(typeof(CanvasScaler))]
    public class ResponsiveCanvasController : MonoBehaviour
    {
        public enum SceneProfile
        {
            Auto,
            Login,
            MainMenu,
            Aquarium,
            Collection,
            Store,
            BigAquarium
        }

        [Header("Profile & Reference Settings")]
        [SerializeField] private SceneProfile sceneProfile = SceneProfile.Auto;
        [SerializeField] private Vector2 portraitReferenceResolution = new Vector2(1080f, 1920f);
        [SerializeField] private float portraitAspectThreshold = 0.98f;

        private struct RectSnapshot
        {
            public Vector2 anchorMin;
            public Vector2 anchorMax;
            public Vector2 pivot;
            public Vector2 anchoredPosition;
            public Vector2 sizeDelta;
            public Vector3 localScale;
        }

        private struct TransformSnapshot
        {
            public Vector3 worldPosition;
            public Vector3 localScale;
        }

        private struct GridSnapshot
        {
            public Vector2 cellSize;
            public Vector2 spacing;
            public RectOffset padding;
            public GridLayoutGroup.Constraint constraint;
            public int constraintCount;
        }

        private CanvasScaler canvasScaler;
        private Vector2 desktopReferenceResolution = new Vector2(1920f, 1080f);
        private float desktopMatchWidthOrHeight = 0f;

        private readonly Dictionary<RectTransform, RectSnapshot> savedRects = new Dictionary<RectTransform, RectSnapshot>();
        private readonly Dictionary<Transform, TransformSnapshot> savedWorldTransforms = new Dictionary<Transform, TransformSnapshot>();
        private readonly Dictionary<GridLayoutGroup, GridSnapshot> savedGrids = new Dictionary<GridLayoutGroup, GridSnapshot>();
        private readonly List<AspectRatioFitter> runtimeAspectFitters = new List<AspectRatioFitter>();

        private VerticalLayoutGroup savedStoreCategoryVBox;
        private ContentSizeFitter savedStoreCategoryFitter;

        private int lastScreenW = -1;
        private int lastScreenH = -1;
        private bool isPortraitActive = false;
        private bool capturedDefaults = false;

        private void Awake()
        {
            canvasScaler = GetComponent<CanvasScaler>();
            CaptureOriginalDefaults();
            ApplyForCurrentResolution(force: true);
        }

        private void Start()
        {
            ApplyForCurrentResolution(force: true);
        }

        private void Update()
        {
            if (Screen.width != lastScreenW || Screen.height != lastScreenH)
            {
                ApplyForCurrentResolution(force: false);
            }
        }

        public static bool IsPortraitViewport()
        {
            float aspect = Screen.width / Mathf.Max(1f, (float)Screen.height);
            return aspect < 0.98f;
        }

        private SceneProfile ResolveProfile()
        {
            if (sceneProfile != SceneProfile.Auto) return sceneProfile;

            string sceneName = (gameObject.scene.IsValid() && !string.IsNullOrEmpty(gameObject.scene.name))
                ? gameObject.scene.name
                : SceneManager.GetActiveScene().name;
            if (string.Equals(sceneName, "Login", System.StringComparison.OrdinalIgnoreCase)) return SceneProfile.Login;
            if (string.Equals(sceneName, "MainMenu", System.StringComparison.OrdinalIgnoreCase)) return SceneProfile.MainMenu;
            if (string.Equals(sceneName, "Aquarium", System.StringComparison.OrdinalIgnoreCase)) return SceneProfile.Aquarium;
            if (string.Equals(sceneName, "Collection", System.StringComparison.OrdinalIgnoreCase)) return SceneProfile.Collection;
            if (string.Equals(sceneName, "Store", System.StringComparison.OrdinalIgnoreCase)) return SceneProfile.Store;
            if (string.Equals(sceneName, "BigAquarium", System.StringComparison.OrdinalIgnoreCase)) return SceneProfile.BigAquarium;
            return SceneProfile.Auto;
        }

        private void CaptureOriginalDefaults()
        {
            if (capturedDefaults) return;
            capturedDefaults = true;

            if (canvasScaler != null)
            {
                desktopReferenceResolution = canvasScaler.referenceResolution;
                desktopMatchWidthOrHeight = canvasScaler.matchWidthOrHeight;
            }

            foreach (RectTransform rt in GetComponentsInChildren<RectTransform>(true))
            {
                if (!savedRects.ContainsKey(rt))
                {
                    savedRects[rt] = new RectSnapshot
                    {
                        anchorMin = rt.anchorMin,
                        anchorMax = rt.anchorMax,
                        pivot = rt.pivot,
                        anchoredPosition = rt.anchoredPosition,
                        sizeDelta = rt.sizeDelta,
                        localScale = rt.localScale
                    };
                }
            }

            foreach (GridLayoutGroup glg in GetComponentsInChildren<GridLayoutGroup>(true))
            {
                if (!savedGrids.ContainsKey(glg))
                {
                    savedGrids[glg] = new GridSnapshot
                    {
                        cellSize = glg.cellSize,
                        spacing = glg.spacing,
                        padding = new RectOffset(glg.padding.left, glg.padding.right, glg.padding.top, glg.padding.bottom),
                        constraint = glg.constraint,
                        constraintCount = glg.constraintCount
                    };
                }
            }

            GameObject protoEnv = GameObject.Find("PrototypeEnvironment");
            if (protoEnv != null)
            {
                foreach (SpriteRenderer sr in protoEnv.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (!savedWorldTransforms.ContainsKey(sr.transform))
                    {
                        savedWorldTransforms[sr.transform] = new TransformSnapshot
                        {
                            worldPosition = sr.transform.position,
                            localScale = sr.transform.localScale
                        };
                    }
                }
            }
        }

        public void ApplyForCurrentResolution(bool force)
        {
            int w = Mathf.Max(1, Screen.width);
            int h = Mathf.Max(1, Screen.height);
            if (!force && w == lastScreenW && h == lastScreenH) return;

            lastScreenW = w;
            lastScreenH = h;

            float aspect = (float)w / h;
            bool shouldUsePortrait = aspect < portraitAspectThreshold;

            if (!shouldUsePortrait)
            {
                RestoreDesktopLayout();
                isPortraitActive = false;
                return;
            }

            isPortraitActive = true;
            ApplyPortraitLayout(aspect);
        }

        private void RestoreDesktopLayout()
        {
            foreach (AspectRatioFitter fitter in runtimeAspectFitters)
            {
                if (fitter != null) fitter.enabled = false;
            }

            if (savedStoreCategoryVBox != null) savedStoreCategoryVBox.enabled = true;
            if (savedStoreCategoryFitter != null) savedStoreCategoryFitter.enabled = true;

            if (canvasScaler != null)
            {
                canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                canvasScaler.referenceResolution = desktopReferenceResolution;
                canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                canvasScaler.matchWidthOrHeight = desktopMatchWidthOrHeight;
            }

            foreach (var kvp in savedGrids)
            {
                if (kvp.Key == null) continue;
                kvp.Key.cellSize = kvp.Value.cellSize;
                kvp.Key.spacing = kvp.Value.spacing;
                kvp.Key.padding = new RectOffset(kvp.Value.padding.left, kvp.Value.padding.right, kvp.Value.padding.top, kvp.Value.padding.bottom);
                kvp.Key.constraint = kvp.Value.constraint;
                kvp.Key.constraintCount = kvp.Value.constraintCount;
            }

            foreach (var kvp in savedRects)
            {
                if (kvp.Key == null) continue;
                kvp.Key.anchorMin = kvp.Value.anchorMin;
                kvp.Key.anchorMax = kvp.Value.anchorMax;
                kvp.Key.pivot = kvp.Value.pivot;
                kvp.Key.anchoredPosition = kvp.Value.anchoredPosition;
                kvp.Key.sizeDelta = kvp.Value.sizeDelta;
                kvp.Key.localScale = kvp.Value.localScale;
            }

            foreach (var kvp in savedWorldTransforms)
            {
                if (kvp.Key == null) continue;
                kvp.Key.position = kvp.Value.worldPosition;
                kvp.Key.localScale = kvp.Value.localScale;
            }

            RectTransform fishRt = FindChildRect("Fish");
            if (fishRt != null)
            {
                ShowcaseFishBob bob = fishRt.GetComponent<ShowcaseFishBob>();
                if (bob != null) bob.SetBasePosition(fishRt.anchoredPosition);
            }

            Canvas.ForceUpdateCanvases();
        }

        private void ApplyPortraitLayout(float aspect)
        {
            if (canvasScaler != null)
            {
                canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                canvasScaler.referenceResolution = portraitReferenceResolution;
                canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                canvasScaler.matchWidthOrHeight = 0f;
            }

            Canvas.ForceUpdateCanvases();

            SceneProfile profile = ResolveProfile();
            switch (profile)
            {
                case SceneProfile.Login:
                    ApplyPortraitLogin();
                    break;
                case SceneProfile.MainMenu:
                    ApplyPortraitMainMenu();
                    break;
                case SceneProfile.Aquarium:
                    ApplyPortraitAquarium();
                    break;
                case SceneProfile.Collection:
                    ApplyPortraitCollection();
                    break;
                case SceneProfile.Store:
                    ApplyPortraitStore();
                    break;
                case SceneProfile.BigAquarium:
                    ApplyPortraitBigAquarium();
                    break;
            }

            AdaptPrototypeEnvironmentBackgrounds(aspect);
            Canvas.ForceUpdateCanvases();
        }

        // ───────────────────────────── Per-Scene Portrait Profiles ─────────────────────────────

        private void ApplyPortraitLogin()
        {
            EnsureEnvelopeBackground(FindChildRect("BackGround"));
            EnsureEnvelopeBackground(FindChildRect("MidGround"));
            EnsureEnvelopeBackground(FindChildRect("Frontground"));

            RectTransform panel = FindChildRect("Panel_Login");
            if (panel != null)
            {
                SetStretch(panel, Vector2.zero, Vector2.zero);
                SetRect(panel, "Image", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 16f), new Vector2(960f, 620f));
                SetRect(panel, "InputField (TMP)", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 168f), new Vector2(800f, 108f));
                SetRect(panel, "Button_Login", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -24f), new Vector2(460f, 102f));
                SetRect(panel, "Button_LoginGuest", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -142f), new Vector2(460f, 76f));

                RectTransform inputRt = FindRect(panel, "InputField (TMP)");
                if (inputRt != null)
                {
                    SetRect(inputRt, "Text_Warning", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -92f), new Vector2(800f, 54f));
                }
            }
        }

        private void ApplyPortraitMainMenu()
        {
            // Top-right AccountBadge & BtnLogout clearly sized and inset from screen edge
            SetRect(transform, "AccountBadge", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -44f), new Vector2(410f, 56f));
            SetRect(transform, "BtnLogout", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -114f), new Vector2(310f, 74f));

            // Center Play/Collection/Aquarium column slightly wider & touch-friendly
            RectTransform btnMenu = FindChildRect("BtnMenu");
            if (btnMenu != null)
            {
                btnMenu.anchorMin = new Vector2(0.5f, 0.5f);
                btnMenu.anchorMax = new Vector2(0.5f, 0.5f);
                btnMenu.pivot = new Vector2(0.5f, 0.5f);
                btnMenu.anchoredPosition = new Vector2(0f, -40f);
                btnMenu.localScale = new Vector3(1.22f, 1.22f, 1f);
            }

            // Bottom utility buttons anchored to bottom corners
            RectTransform btnSettingsRow = FindChildRect("BtnSettings");
            if (btnSettingsRow != null)
            {
                btnSettingsRow.anchorMin = new Vector2(0f, 0f);
                btnSettingsRow.anchorMax = new Vector2(1f, 0f);
                btnSettingsRow.pivot = new Vector2(0.5f, 0f);
                btnSettingsRow.anchoredPosition = new Vector2(0f, 44f);
                btnSettingsRow.sizeDelta = new Vector2(0f, 140f);
                btnSettingsRow.localScale = Vector3.one;

                SetRect(btnSettingsRow, "BtnSettings", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(126f, 126f));
                SetRect(btnSettingsRow, "BtnVolume", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(192f, 0f), new Vector2(126f, 126f));
                SetRect(btnSettingsRow, "BtnAbout", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-40f, 0f), new Vector2(126f, 126f));
            }

            AdaptModalPanel("VolumePanel", 1.12f);
            AdaptModalPanel("SettingsPanel", 1.12f);
        }

        private void ApplyPortraitAquarium()
        {
            EnsureEnvelopeBackground(FindChildRect("background"));

            // Expand swimming tank across full portrait area between top bar and bottom HUD
            RectTransform aq = FindChildRect("aquarium");
            if (aq != null)
            {
                aq.anchorMin = new Vector2(0.03f, 0.14f);
                aq.anchorMax = new Vector2(0.97f, 0.87f);
                aq.pivot = new Vector2(0.5f, 0.5f);
                aq.anchoredPosition = Vector2.zero;
                aq.sizeDelta = Vector2.zero;
                aq.localScale = Vector3.one;
            }

            // Wide algae zone seated comfortably above the bottom HUD buttons
            RectTransform algae = FindChildRect("algaeZone");
            if (algae != null)
            {
                algae.anchorMin = new Vector2(0.06f, 0f);
                algae.anchorMax = new Vector2(0.94f, 0f);
                algae.pivot = new Vector2(0.5f, 0f);
                algae.anchoredPosition = new Vector2(0f, 205f);
                algae.sizeDelta = new Vector2(0f, 210f);
                algae.localScale = Vector3.one;
            }

            // Top HUD (Inverted '^' dropdown toggle + unchanged Logo on top-left, PointsUI on top-right)
            SetRect(transform, "AquariumMenuToggle_Button", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -38f), new Vector2(76f, 76f));
            RectTransform logoRt = FindChildRect("Logo");
            if (logoRt != null)
            {
                logoRt.anchorMin = new Vector2(0f, 1f);
                logoRt.anchorMax = new Vector2(0f, 1f);
                logoRt.pivot = new Vector2(0f, 1f);
                logoRt.anchoredPosition = new Vector2(120f, -38f);
                logoRt.sizeDelta = new Vector2(440f, 76f);
                logoRt.localScale = Vector3.one;
            }
            SetRect(transform, "PointsUI", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -38f), new Vector2(280f, 76f));

            RectTransform donasiPanel = FindChildRect("DonationPanel");
            if (donasiPanel != null)
            {
                donasiPanel.anchorMin = new Vector2(0.5f, 0.5f);
                donasiPanel.anchorMax = new Vector2(0.5f, 0.5f);
                donasiPanel.pivot = new Vector2(0.5f, 0.5f);
                donasiPanel.anchoredPosition = Vector2.zero;
                donasiPanel.localScale = new Vector3(1.12f, 1.12f, 1f);
            }
        }

        private void ApplyPortraitCollection()
        {
            EnsureEnvelopeBackground(FindChildRect("BackgroundBackground"));

            RectTransform canvasRt = (RectTransform)transform;
            float canvasHeight = Mathf.Max(1920f, canvasRt.rect.height);

            // Top-left back button
            SetRect(transform, "BtnBack", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(32f, -40f), new Vector2(110f, 110f));

            // Bottom Accessories panel laid out cleanly as a 4x2 grid
            RectTransform accessories = FindChildRect("Accessories");
            if (accessories != null)
            {
                accessories.anchorMin = new Vector2(0.5f, 0f);
                accessories.anchorMax = new Vector2(0.5f, 0f);
                accessories.pivot = new Vector2(0.5f, 0f);
                accessories.anchoredPosition = new Vector2(0f, 44f);
                accessories.sizeDelta = new Vector2(960f, 430f);
                accessories.localScale = Vector3.one;

                SetRect(accessories, "Border", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(996f, 464f));
                SetRect(accessories, "TMP_Accessory", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(360f, 54f));

                // Title "My Collections" is serialized as child TMP_Accessory (1) under Accessories; place at top center beside Back button
                RectTransform titleRt = FindRect(accessories, "TMP_Accessory (1)");
                if (titleRt != null)
                {
                    titleRt.anchorMin = new Vector2(0.5f, 0f);
                    titleRt.anchorMax = new Vector2(0.5f, 0f);
                    titleRt.pivot = new Vector2(0.5f, 0.5f);
                    titleRt.anchoredPosition = new Vector2(40f, canvasHeight - 139f);
                    titleRt.sizeDelta = new Vector2(580f, 90f);
                }

                RectTransform gridRt = FindRect(accessories, "COntainer");
                if (gridRt != null)
                {
                    gridRt.anchorMin = new Vector2(0.5f, 0.5f);
                    gridRt.anchorMax = new Vector2(0.5f, 0.5f);
                    gridRt.pivot = new Vector2(0.5f, 0.5f);
                    gridRt.anchoredPosition = new Vector2(0f, -20f);
                    gridRt.sizeDelta = new Vector2(820f, 286f);

                    GridLayoutGroup glg = gridRt.GetComponent<GridLayoutGroup>();
                    if (glg != null)
                    {
                        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                        glg.constraintCount = 4;
                        glg.cellSize = new Vector2(122f, 122f);
                        glg.spacing = new Vector2(56f, 20f);
                        glg.padding = new RectOffset(82, 0, 4, 4);
                    }
                }
            }

            // Middle Variants ColorPicker scaled cleanly above Accessories
            RectTransform variants = FindChildRect("Variants");
            if (variants != null)
            {
                variants.anchorMin = new Vector2(0.5f, 0f);
                variants.anchorMax = new Vector2(0.5f, 0f);
                variants.pivot = new Vector2(0.5f, 0f);
                variants.anchoredPosition = new Vector2(0f, 506f);
                variants.sizeDelta = new Vector2(629f, 248f);
                variants.localScale = new Vector3(1.36f, 1.36f, 1f);
            }

            // Upper Fish showcase centered in open upper area
            RectTransform fishRt = FindChildRect("Fish");
            if (fishRt != null)
            {
                fishRt.anchorMin = new Vector2(0.5f, 0.5f);
                fishRt.anchorMax = new Vector2(0.5f, 0.5f);
                fishRt.pivot = new Vector2(0.5f, 0.5f);
                float showcaseBottom = 860f;
                float showcaseTop = canvasHeight - 170f;
                float targetCenterFromBottom = (showcaseBottom + showcaseTop) * 0.5f;
                float posYFromCenter = targetCenterFromBottom - (canvasHeight * 0.5f);
                Vector2 targetPos = new Vector2(0f, posYFromCenter);

                fishRt.sizeDelta = new Vector2(760f, 380f);
                fishRt.localScale = Vector3.one;

                ShowcaseFishBob bob = fishRt.GetComponent<ShowcaseFishBob>();
                if (bob != null)
                {
                    bob.SetBasePosition(targetPos);
                }
                else
                {
                    fishRt.anchoredPosition = targetPos;
                }
            }
        }

        private void ApplyPortraitStore()
        {
            RectTransform bg2D = FindChildRect("BackgroundBackground");
            if (bg2D != null) bg2D.gameObject.SetActive(false);
            RectTransform borderBlue = FindChildRect("BackgroundShopBorder");
            if (borderBlue != null) borderBlue.gameObject.SetActive(false);

            RectTransform canvasRt = (RectTransform)transform;
            float canvasHeight = Mathf.Max(1920f, canvasRt.rect.height);
            float frameH = Mathf.Clamp(canvasHeight - 160f, 1660f, 2060f);

            // Shop frame & header
            SetRect(transform, "BackgroundShopBorder", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1010f, frameH + 40f));
            SetRect(transform, "BackgroundShop", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -6f), new Vector2(960f, frameH));
            SetRect(transform, "Title", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(20f, frameH * 0.435f), new Vector2(420f, 70f));
            SetRect(transform, "BtnClose", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(405f, frameH * 0.44f), new Vector2(76f, 76f));
            SetRect(transform, "BtnTestMode", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-310f, frameH * 0.44f), new Vector2(246f, 68f));

            // Top category grid (3x2 pills)
            RectTransform catContainer = FindChildRect("CategoryCOntainer");
            if (catContainer != null)
            {
                catContainer.anchorMin = new Vector2(0.5f, 0.5f);
                catContainer.anchorMax = new Vector2(0.5f, 0.5f);
                catContainer.pivot = new Vector2(0.5f, 0.5f);
                catContainer.anchoredPosition = new Vector2(0f, frameH * 0.305f);
                catContainer.sizeDelta = new Vector2(880f, 224f);
                catContainer.localScale = Vector3.one;

                SetRect(catContainer, "Background", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880f, 224f));
                SetRect(catContainer, "Text (TMP)", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 80f), new Vector2(280f, 46f));

                RectTransform catGridRt = FindRect(catContainer, "Category");
                if (catGridRt != null)
                {
                    VerticalLayoutGroup vlg = catGridRt.GetComponent<VerticalLayoutGroup>();
                    if (vlg != null)
                    {
                        savedStoreCategoryVBox = vlg;
                        vlg.enabled = false;
                    }

                    ContentSizeFitter csf = catGridRt.GetComponent<ContentSizeFitter>();
                    if (csf != null)
                    {
                        savedStoreCategoryFitter = csf;
                        csf.enabled = false;
                    }

                    catGridRt.anchorMin = new Vector2(0.5f, 0.5f);
                    catGridRt.anchorMax = new Vector2(0.5f, 0.5f);
                    catGridRt.pivot = new Vector2(0.5f, 0.5f);
                    catGridRt.anchoredPosition = new Vector2(0f, -26f);
                    catGridRt.sizeDelta = new Vector2(820f, 146f);

                    // Lay out active category pills neatly as a 2x2 (for 4 categories) or 3x2 grid
                    System.Collections.Generic.List<RectTransform> activeCatPills = new System.Collections.Generic.List<RectTransform>();
                    for (int i = 0; i < catGridRt.childCount; i++)
                    {
                        RectTransform crt = catGridRt.GetChild(i) as RectTransform;
                        if (crt != null && crt.gameObject.activeSelf)
                        {
                            activeCatPills.Add(crt);
                        }
                    }

                    int cols = activeCatPills.Count <= 4 ? 2 : 3;
                    float cellW = cols == 2 ? 360f : 246f;
                    const float cellH = 60f;
                    const float gapX = 24f;
                    const float gapY = 16f;
                    int totalColsW = Mathf.RoundToInt(cols * cellW + (cols - 1) * gapX);
                    float startX = -totalColsW * 0.5f + cellW * 0.5f;
                    float startY = (cellH + gapY) * 0.5f;

                    for (int i = 0; i < activeCatPills.Count; i++)
                    {
                        RectTransform childRt = activeCatPills[i];
                        int col = i % cols;
                        int row = i / cols;
                        childRt.anchorMin = new Vector2(0.5f, 0.5f);
                        childRt.anchorMax = new Vector2(0.5f, 0.5f);
                        childRt.pivot = new Vector2(0.5f, 0.5f);
                        childRt.sizeDelta = new Vector2(cellW, cellH);
                        childRt.anchoredPosition = new Vector2(
                            startX + col * (cellW + gapX),
                            startY - row * (cellH + gapY));
                        childRt.localScale = Vector3.one;
                    }
                }
            }

            // Main ItemContainer occupying lower ~68% of shop frame
            RectTransform itemContainer = FindChildRect("ItemContainer");
            if (itemContainer != null)
            {
                float itemH = frameH * 0.65f;
                float itemCenterY = -frameH * 0.135f;

                itemContainer.anchorMin = new Vector2(0.5f, 0.5f);
                itemContainer.anchorMax = new Vector2(0.5f, 0.5f);
                itemContainer.pivot = new Vector2(0.5f, 0.5f);
                itemContainer.anchoredPosition = new Vector2(0f, itemCenterY);
                itemContainer.sizeDelta = new Vector2(880f, itemH);
                itemContainer.localScale = Vector3.one;

                SetRect(itemContainer, "Background", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880f, itemH));

                RectTransform tabRow = FindRect(itemContainer, "Category");
                if (tabRow != null)
                {
                    tabRow.anchorMin = new Vector2(0.5f, 1f);
                    tabRow.anchorMax = new Vector2(0.5f, 1f);
                    tabRow.pivot = new Vector2(0.5f, 1f);
                    tabRow.anchoredPosition = new Vector2(-115f, -24f);
                    tabRow.localScale = new Vector3(0.95f, 0.95f, 1f);
                }

                SetRect(itemContainer, "POints", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -24f), new Vector2(215f, 72f));

                RectTransform gridScroll = FindRect(itemContainer, "ItemGrid");
                if (gridScroll != null)
                {
                    gridScroll.anchorMin = new Vector2(0.5f, 0f);
                    gridScroll.anchorMax = new Vector2(0.5f, 1f);
                    gridScroll.pivot = new Vector2(0.5f, 0.5f);
                    gridScroll.offsetMin = new Vector2(-415f, 28f);
                    gridScroll.offsetMax = new Vector2(415f, -118f);

                    RectTransform content = FindRect(gridScroll, "Viewport/Content");
                    if (content != null)
                    {
                        GridLayoutGroup glg = content.GetComponent<GridLayoutGroup>();
                        if (glg != null)
                        {
                            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                            glg.constraintCount = 3;
                            glg.cellSize = new Vector2(231.65f, 295.44f);
                            glg.spacing = new Vector2(22f, 22f);
                            glg.padding = new RectOffset(28, 16, 12, 24);
                        }
                    }
                }
            }

            RectTransform confirmPanel = FindChildRect("ConfirmationPanel");
            if (confirmPanel != null)
            {
                confirmPanel.anchorMin = new Vector2(0.5f, 0.5f);
                confirmPanel.anchorMax = new Vector2(0.5f, 0.5f);
                confirmPanel.pivot = new Vector2(0.5f, 0.5f);
                confirmPanel.anchoredPosition = new Vector2(0f, 80f);
                confirmPanel.localScale = new Vector3(1.52f, 1.52f, 1f);
            }
        }

        private void ApplyPortraitBigAquarium()
        {
            EnsureEnvelopeBackground(FindChildRect("Image"));

            // Expand donor swim bounds vertically & horizontally
            RectTransform aq = FindChildRect("aquarium");
            if (aq != null)
            {
                aq.anchorMin = new Vector2(0.03f, 0.06f);
                aq.anchorMax = new Vector2(0.97f, 0.89f);
                aq.pivot = new Vector2(0.5f, 0.5f);
                aq.anchoredPosition = Vector2.zero;
                aq.sizeDelta = Vector2.zero;
                aq.localScale = Vector3.one;
            }

            RectTransform gearPanel = FindChildRect("GearPanel");
            if (gearPanel != null)
            {
                SetStretch(gearPanel, Vector2.zero, Vector2.zero);
                SetRect(gearPanel, "Gear_Button", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -38f), new Vector2(96f, 84f));
                SetRect(gearPanel, "Background", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -138f), new Vector2(252f, 286f));
                SetRect(gearPanel, "InputField (TMP)", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(140f, -38f), new Vector2(640f, 84f));

                RectTransform menuBg = FindRect(gearPanel, "Background");
                if (menuBg != null)
                {
                    SetRect(menuBg, "HideName_Button", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(216f, 68f));
                    SetRect(menuBg, "Search_Button", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -108f), new Vector2(216f, 68f));
                    SetRect(menuBg, "BackHome_Button", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -196f), new Vector2(216f, 68f));
                }

                RectTransform inputRt = FindRect(gearPanel, "InputField (TMP)");
                if (inputRt != null)
                {
                    SetRect(inputRt, "SearchName_Button", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(196f, 84f));
                    SetRect(inputRt, "SearchFeedback_Text", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(0f, 54f));
                }
            }

            RectTransform inspectPanel = FindChildRect("InspectFishPanel");
            if (inspectPanel != null)
            {
                SetStretch(inspectPanel, Vector2.zero, Vector2.zero);
                SetRect(inspectPanel, "OwnerInfoCard", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(720f, 156f));
                SetRect(inspectPanel, "Btn_LepasFokus", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(360f, 96f));
            }
        }

        // ───────────────────────────── Background & Utility Helpers ─────────────────────────────

        private void AdaptModalPanel(string panelName, float portraitScale)
        {
            RectTransform modal = FindChildRect(panelName);
            if (modal == null) return;

            modal.anchorMin = new Vector2(0.5f, 0.5f);
            modal.anchorMax = new Vector2(0.5f, 0.5f);
            modal.pivot = new Vector2(0.5f, 0.5f);
            modal.anchoredPosition = Vector2.zero;
            modal.localScale = new Vector3(portraitScale, portraitScale, 1f);

            RectTransform dim = FindRect(modal, "Transparent");
            if (dim != null)
            {
                // Compensate for parent scale so dimmed backdrop covers entire portrait height
                float inv = 1f / Mathf.Max(0.1f, portraitScale);
                dim.anchorMin = new Vector2(0.5f, 0.5f);
                dim.anchorMax = new Vector2(0.5f, 0.5f);
                dim.pivot = new Vector2(0.5f, 0.5f);
                dim.anchoredPosition = Vector2.zero;
                dim.sizeDelta = new Vector2(3000f * inv, 4000f * inv);
            }
        }

        private void EnsureEnvelopeBackground(RectTransform bgRect)
        {
            if (bgRect == null) return;

            UnityEngine.UI.Image img = bgRect.GetComponent<UnityEngine.UI.Image>();
            float spriteAspect = 16f / 9f;
            if (img != null && img.sprite != null && img.sprite.rect.height > 1f)
            {
                spriteAspect = img.sprite.rect.width / img.sprite.rect.height;
            }

            AspectRatioFitter fitter = bgRect.GetComponent<AspectRatioFitter>();
            if (fitter == null)
            {
                fitter = bgRect.gameObject.AddComponent<AspectRatioFitter>();
            }
            if (!runtimeAspectFitters.Contains(fitter))
            {
                runtimeAspectFitters.Add(fitter);
            }

            fitter.enabled = true;
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = spriteAspect;
        }

        private void AdaptPrototypeEnvironmentBackgrounds(float viewportAspect)
        {
            if (savedWorldTransforms.Count == 0) return;

            GameObject c2dObj = GameObject.Find("2d camera");
            Camera cam2D = c2dObj != null ? c2dObj.GetComponent<Camera>() : null;
            if (cam2D == null || !cam2D.orthographic) return;

            float visibleHeight = cam2D.orthographicSize * 2f;
            float visibleWidth = visibleHeight * Mathf.Max(0.1f, viewportAspect);

            foreach (var kvp in savedWorldTransforms)
            {
                Transform t = kvp.Key;
                if (t == null) continue;

                SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
                if (sr == null || sr.sprite == null) continue;

                // Restore base transform first before measuring sprite size cleanly
                t.position = kvp.Value.worldPosition;
                t.localScale = kvp.Value.localScale;

                Vector2 spriteUnits = sr.sprite.bounds.size;
                float worldW = spriteUnits.x * Mathf.Abs(kvp.Value.localScale.x);
                float worldH = spriteUnits.y * Mathf.Abs(kvp.Value.localScale.y);
                if (worldW <= 0.01f || worldH <= 0.01f) continue;

                float neededScaleY = (visibleHeight * 1.18f) / worldH;
                float neededScaleX = (visibleWidth * 1.12f) / worldW;
                float mult = Mathf.Max(1f, Mathf.Max(neededScaleY, neededScaleX));

                t.localScale = kvp.Value.localScale * mult;

                // Center vertically around 2d camera except foreground coral/seabed (bg2) stays bottom-aligned
                Vector3 pos = kvp.Value.worldPosition;
                if (t.name.IndexOf("bg2", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    float scaledH = worldH * mult;
                    float camBottom = cam2D.transform.position.y - visibleHeight * 0.5f;
                    pos.y = camBottom + scaledH * 0.44f;
                }
                else
                {
                    pos.y = cam2D.transform.position.y;
                }
                t.position = pos;
            }
        }

        private RectTransform FindChildRect(string childName)
        {
            return FindRect(transform, childName);
        }

        private static RectTransform FindRect(Transform parent, string relativePath)
        {
            if (parent == null || string.IsNullOrEmpty(relativePath)) return null;
            Transform found = parent.Find(relativePath);
            return found != null ? found as RectTransform : null;
        }

        private static void SetStretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            rt.localScale = Vector3.one;
        }

        private static void SetRect(
            Transform parent,
            string childName,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta)
        {
            RectTransform rt = FindRect(parent, childName);
            if (rt == null) return;

            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            rt.localScale = Vector3.one;
        }
    }
}
