using System;
using System.Collections.Generic;
using Endowment.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

/// <summary>
/// Manages Personal Aquarium's minimalist Liquid Glass HUD matching BigAquarium:
/// - Top-left toggle button with inverted '^' chevron symbol.
/// - Dropdown panel consolidating all Aquarium actions inside one clean menu:
///   1. Donate
///   2. Feed
///   3. Clean (prepared hook, no-op yet)
///   4. Edit (Coral/Environment edit mode)
///   5. Collection
///   6. Store
///   7. Back
/// - Keeps Endowment Fish Logo unchanged beside the top-left toggle.
/// - Moves PointsUI to top-right.
/// </summary>
[DefaultExecutionOrder(-50)]
public class AquariumDropdownHUDController : MonoBehaviour
{
    private const string TARGET_SCENE_NAME = "Aquarium";

    public event Action OnCleanRequested;

    private Canvas hudCanvas;
    private UnityEngine.UI.Button menuToggleButton;
    private LiquidGlassUI menuToggleGlass;
    private RectTransform chevronLabelRect;

    private GameObject dropdownPanel;
    private RectTransform dropdownPanelRt;
    private UnityEngine.UI.Button feedDropdownBtn;
    private UnityEngine.UI.Button editDropdownBtn;
    private TMP_FontAsset sharedFont;

    private bool built = false;

    public UnityEngine.UI.Button EditDropdownButton => editDropdownBtn;
    public UnityEngine.UI.Button FeedDropdownButton => feedDropdownBtn;

    // ───────────────────────────── Auto-Bootstrapper ─────────────────────────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrapOnLoad()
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

        if (FindFirstObjectByType<AquariumDropdownHUDController>() != null)
            return;

        GameObject go = new GameObject("AquariumDropdownHUDController");
        go.AddComponent<AquariumDropdownHUDController>();
    }

    // ───────────────────────────── Lifecycle ─────────────────────────────

    private void Awake()
    {
        EnsureDropdownHUD();
    }

    private void Start()
    {
        EnsureDropdownHUD();
    }

    public void EnsureDropdownHUD()
    {
        if (built) return;
        hudCanvas = FindAquariumCanvas();
        if (hudCanvas == null) return;

        Transform canvasTr = hudCanvas.transform;
        ResolveSharedFont(canvasTr);

        // 1. Hide all old loose HUD buttons so every action lives neatly inside the dropdown
        string[] legacyButtons =
        {
            "BtnDonasi",
            "Feed_Button",
            "Edit_Button",
            "BtnCollection",
            "Store_Button",
            "Button_Back",
            "Btn_smallAquarium"
        };
        for (int i = 0; i < legacyButtons.Length; i++)
        {
            Transform t = canvasTr.Find(legacyButtons[i]);
            if (t != null)
            {
                t.gameObject.SetActive(false);
            }
        }

        // 2. Preserve Logo unchanged, positioned cleanly right beside top-left '^' toggle button
        Transform logoTr = canvasTr.Find("Logo");
        if (logoTr != null && logoTr.TryGetComponent<RectTransform>(out RectTransform logoRt))
        {
            logoTr.gameObject.SetActive(true);
            logoRt.anchorMin = new Vector2(0f, 1f);
            logoRt.anchorMax = new Vector2(0f, 1f);
            logoRt.pivot = new Vector2(0f, 1f);
            logoRt.anchoredPosition = new Vector2(108f, -32f);
            logoRt.sizeDelta = new Vector2(360f, 66f);
            logoRt.localScale = Vector3.one;
        }

        // 3. Move PointsUI to Top-Right in Liquid Glass style
        Transform pointsTr = canvasTr.Find("PointsUI");
        if (pointsTr != null && pointsTr.TryGetComponent<RectTransform>(out RectTransform ptsRt))
        {
            pointsTr.gameObject.SetActive(true);
            ptsRt.anchorMin = new Vector2(1f, 1f);
            ptsRt.anchorMax = new Vector2(1f, 1f);
            ptsRt.pivot = new Vector2(1f, 1f);
            ptsRt.anchoredPosition = new Vector2(-28f, -32f);
            ptsRt.sizeDelta = new Vector2(260f, 66f);
            ptsRt.localScale = Vector3.one;
        }

        // 4. Create Top-Left Inverted '^' Toggle Button (exact match with BigAquarium HUD)
        CreateTopLeftToggleButton(canvasTr);

        // 5. Create Dropdown Menu Panel with Donate, Feed, Clean, Edit, Collection, Store, Back
        CreateDropdownMenuPanel(canvasTr);

        // 6. Wire FeedController and AquariumCoralPlacementController to the dropdown buttons
        FeedController feedCtrl = FindFirstObjectByType<FeedController>();
        if (feedCtrl != null && feedDropdownBtn != null)
        {
            feedCtrl.BindFeedButton(feedDropdownBtn, "Feed");
        }

        AquariumCoralPlacementController coralCtrl = FindFirstObjectByType<AquariumCoralPlacementController>();
        if (coralCtrl != null && editDropdownBtn != null)
        {
            coralCtrl.BindEditButton(editDropdownBtn);
        }

        SyncChevronOrientation();
        built = true;
    }

    private Canvas FindAquariumCanvas()
    {
        Scene aqScene = gameObject.scene;
        if (aqScene.IsValid())
        {
            GameObject[] roots = aqScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].TryGetComponent<Canvas>(out Canvas c))
                    return c;
            }
        }
        GameObject named = GameObject.Find("Canvas");
        if (named != null && named.TryGetComponent<Canvas>(out Canvas namedCanvas))
            return namedCanvas;

        return FindFirstObjectByType<Canvas>();
    }

    private void ResolveSharedFont(Transform root)
    {
        if (GlobalFontManager.IndieTMPFont != null)
        {
            sharedFont = GlobalFontManager.IndieTMPFont;
            return;
        }

        TextMeshProUGUI[] tmps = root.GetComponentsInChildren<TextMeshProUGUI>(true);
        for (int i = 0; i < tmps.Length; i++)
        {
            if (tmps[i] != null && tmps[i].font != null)
            {
                sharedFont = tmps[i].font;
                break;
            }
        }
    }

    private void CreateTopLeftToggleButton(Transform canvasTr)
    {
        Transform existing = canvasTr.Find("AquariumMenuToggle_Button");
        GameObject toggleGo;
        if (existing != null)
        {
            toggleGo = existing.gameObject;
        }
        else
        {
            toggleGo = new GameObject("AquariumMenuToggle_Button",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
            toggleGo.layer = canvasTr.gameObject.layer;
            toggleGo.transform.SetParent(canvasTr, false);
        }

        RectTransform rt = toggleGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(28f, -32f);
        rt.sizeDelta = new Vector2(66f, 66f);
        rt.localScale = Vector3.one;

        menuToggleGlass = ApplyLiquidGlass(toggleGo, LiquidGlassUI.GlassPreset.FrostedGlass,
            autoPill: true, interactiveButton: true);

        menuToggleButton = toggleGo.GetComponent<UnityEngine.UI.Button>();
        menuToggleButton.targetGraphic = toggleGo.GetComponent<UnityEngine.UI.Image>();
        menuToggleButton.transition = UnityEngine.UI.Selectable.Transition.None;
        menuToggleButton.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
        menuToggleButton.onClick.AddListener(ToggleDropdownMenu);

        TextMeshProUGUI chevronTmp = GetOrCreateLabel(toggleGo.transform, "Chevron_TMP", "^", 30f);
        chevronTmp.alignment = TextAlignmentOptions.CenterGeoAligned;
        chevronLabelRect = chevronTmp.rectTransform;
        chevronLabelRect.offsetMin = Vector2.zero;
        chevronLabelRect.offsetMax = Vector2.zero;
    }

    private void CreateDropdownMenuPanel(Transform canvasTr)
    {
        Transform existingPanel = canvasTr.Find("AquariumDropdownMenu_Panel");
        if (existingPanel != null)
        {
            Destroy(existingPanel.gameObject);
        }

        dropdownPanel = new GameObject("AquariumDropdownMenu_Panel",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        dropdownPanel.layer = canvasTr.gameObject.layer;
        dropdownPanel.transform.SetParent(canvasTr, false);

        var items = new List<(string key, string label, Action action)>
        {
            ("Donate",     "Donate",     OnDonateClicked),
            ("Feed",       "Feed",       OnFeedClicked),
            ("Clean",      "Clean",      OnCleanClicked),
            ("Collection", "Collection", OnCollectionClicked),
            ("Store",      "Store",      OnStoreClicked),
            ("Edit",       "Edit",       OnEditClicked),
            ("Back",       "Back",       OnBackClicked)
        };

        const float width = 224f;
        const float itemHeight = 52f;
        const float gap = 10f;
        const float padV = 16f;
        float panelHeight = padV * 2f + items.Count * itemHeight + (items.Count - 1) * gap;

        dropdownPanelRt = dropdownPanel.GetComponent<RectTransform>();
        dropdownPanelRt.anchorMin = new Vector2(0f, 1f);
        dropdownPanelRt.anchorMax = new Vector2(0f, 1f);
        dropdownPanelRt.pivot = new Vector2(0f, 1f);
        dropdownPanelRt.anchoredPosition = new Vector2(28f, -110f);
        dropdownPanelRt.sizeDelta = new Vector2(width, panelHeight);
        dropdownPanelRt.localScale = Vector3.one;

        ApplyLiquidGlass(dropdownPanel, LiquidGlassUI.GlassPreset.DarkGlass,
            autoPill: false, interactiveButton: false, cornerRadius: 26f);

        for (int i = 0; i < items.Count; i++)
        {
            var entry = items[i];
            float y = -padV - i * (itemHeight + gap);
            UnityEngine.UI.Button pillBtn = CreateDropdownPillButton(
                $"{entry.key}_Button",
                dropdownPanel.transform,
                entry.label,
                new Vector2(0f, y),
                new Vector2(width - 28f, itemHeight),
                entry.action);

            if (entry.key == "Feed") feedDropdownBtn = pillBtn;
            else if (entry.key == "Edit") editDropdownBtn = pillBtn;
        }

        dropdownPanel.SetActive(false);
    }

    private UnityEngine.UI.Button CreateDropdownPillButton(
        string objName,
        Transform parent,
        string labelText,
        Vector2 topCenterPos,
        Vector2 size,
        Action onClick)
    {
        GameObject btnGo = new GameObject(objName,
            typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UIButtonSound));
        btnGo.layer = parent.gameObject.layer;
        btnGo.transform.SetParent(parent, false);

        RectTransform rt = btnGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = topCenterPos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;

        ApplyLiquidGlass(btnGo, LiquidGlassUI.GlassPreset.FrostedGlass,
            autoPill: true, interactiveButton: true);

        TextMeshProUGUI lbl = GetOrCreateLabel(btnGo.transform, "Label_TMP", labelText, 22f);
        lbl.alignment = TextAlignmentOptions.Center;

        UnityEngine.UI.Button btn = btnGo.GetComponent<UnityEngine.UI.Button>();
        btn.targetGraphic = btnGo.GetComponent<UnityEngine.UI.Image>();
        btn.transition = UnityEngine.UI.Selectable.Transition.None;
        if (onClick != null)
        {
            btn.onClick.AddListener(() => onClick.Invoke());
        }

        return btn;
    }

    // ───────────────────────────── Actions ─────────────────────────────

    public void ToggleDropdownMenu()
    {
        if (dropdownPanel == null) return;
        bool open = !dropdownPanel.activeSelf;
        dropdownPanel.SetActive(open);
        if (open)
        {
            dropdownPanel.transform.SetAsLastSibling();
            if (menuToggleButton != null) menuToggleButton.transform.SetAsLastSibling();
        }
        SyncChevronOrientation();
    }

    private void CloseDropdownMenu()
    {
        if (dropdownPanel != null && dropdownPanel.activeSelf)
        {
            dropdownPanel.SetActive(false);
        }
        SyncChevronOrientation();
    }

    private void SyncChevronOrientation()
    {
        bool open = dropdownPanel != null && dropdownPanel.activeSelf;
        if (chevronLabelRect != null)
        {
            // Inverted '^' when closed, upright '^' when open (identical to BigAquarium)
            chevronLabelRect.localRotation = Quaternion.Euler(0f, 0f, open ? 0f : 180f);
        }
        if (menuToggleGlass != null)
        {
            menuToggleGlass.tintStrength = open ? 0.16f : 0f;
            menuToggleGlass.tintColor = Color.white;
            menuToggleGlass.SyncMaterialProperties();
        }
    }

    private void OnDonateClicked()
    {
        CloseDropdownMenu();
        AquariumGlassAlgaeController.Instance?.ExitCleanMode();
        AquariumCollectionController.Instance?.CloseCollection();
        DonationUIController donation = FindFirstObjectByType<DonationUIController>();
        if (donation != null)
        {
            donation.ShowPanel();
        }
    }

    private void OnFeedClicked()
    {
        CloseDropdownMenu();
        AquariumGlassAlgaeController.Instance?.ExitCleanMode();
        FeedController feed = FindFirstObjectByType<FeedController>();
        if (feed != null && feedDropdownBtn == null)
        {
            feed.OnFeedButtonClicked();
        }
    }

    private void OnCleanClicked()
    {
        CloseDropdownMenu();
        AquariumCollectionController.Instance?.CloseCollection();
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUISelect();
        }
        OnCleanRequested?.Invoke();
    }

    private void OnEditClicked()
    {
        CloseDropdownMenu();
        AquariumGlassAlgaeController.Instance?.ExitCleanMode();
        AquariumCollectionController.Instance?.CloseCollection();
    }

    private void OnCollectionClicked()
    {
        CloseDropdownMenu();
        AquariumGlassAlgaeController.Instance?.ExitCleanMode();
        if (AquariumCollectionController.Instance != null)
        {
            AquariumCollectionController.Instance.ToggleCollection();
        }
    }

    private void OnStoreClicked()
    {
        CloseDropdownMenu();
        AquariumGlassAlgaeController.Instance?.ExitCleanMode();
        AquariumCollectionController.Instance?.CloseCollection();
        LoadTargetScene("Store");
    }

    private void OnBackClicked()
    {
        CloseDropdownMenu();
        AquariumGlassAlgaeController.Instance?.ExitCleanMode();
        AquariumCollectionController.Instance?.CloseCollection();
        LoadTargetScene("MainMenu");
    }

    private static void LoadTargetScene(string sceneName)
    {
        SceneLoader loader = FindFirstObjectByType<SceneLoader>();
        if (loader != null)
        {
            loader.LoadScene(sceneName);
        }
        else
        {
            SceneManager.LoadScene(sceneName);
        }
    }

    // ───────────────────────────── Liquid Glass Helpers ─────────────────────────────

    private TextMeshProUGUI GetOrCreateLabel(Transform parent, string objName, string text, float fontSize)
    {
        Transform existing = parent.Find(objName);
        TextMeshProUGUI tmp = existing != null ? existing.GetComponent<TextMeshProUGUI>() : null;
        if (tmp == null)
        {
            GameObject txtGo = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            txtGo.layer = parent.gameObject.layer;
            txtGo.transform.SetParent(parent, false);
            RectTransform rt = txtGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8f, 4f);
            rt.offsetMax = new Vector2(-8f, -4f);
            tmp = txtGo.GetComponent<TextMeshProUGUI>();
        }

        if (sharedFont != null) tmp.font = sharedFont;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static LiquidGlassUI ApplyLiquidGlass(
        GameObject target,
        LiquidGlassUI.GlassPreset preset,
        bool autoPill,
        bool interactiveButton,
        float cornerRadius = 24f)
    {
        if (target == null) return null;

        UnityEngine.UI.Image img = target.GetComponent<UnityEngine.UI.Image>();
        if (img == null) img = target.AddComponent<UnityEngine.UI.Image>();
        img.sprite = null;
        img.type = UnityEngine.UI.Image.Type.Simple;
        img.color = Color.white;

        LiquidGlassUI glass = target.GetComponent<LiquidGlassUI>();
        if (glass == null) glass = target.AddComponent<LiquidGlassUI>();
        glass.ApplyPreset(preset);
        glass.autoPillRadius = autoPill;
        if (!autoPill)
        {
            glass.cornerRadius = cornerRadius;
            glass.zRadius = cornerRadius;
        }
        glass.buttonInteraction = interactiveButton;
        glass.SyncMaterialProperties();
        return glass;
    }
}
