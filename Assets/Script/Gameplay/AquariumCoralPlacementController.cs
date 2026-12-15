using System;
using System.Collections.Generic;
using Endowment.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using TMPro;

/// <summary>
/// Manages player-purchased corals in the Personal Aquarium:
/// 1. Spawns persisted corals from PlayerDataRepository on scene load at the 5x base coral scale.
/// 2. Uses an all-white 3D CoralTransformGizmo for custom Placement Mode:
///    - Center Square (Kotak): calibrated resizing around the new 5x base coral size.
///    - Up / Right / Diagonal Arrows: X, Y, and Z (maju-mundur) coordinates snapped strictly onto CoralRocks.
///    - Curved Double-Headed Arrow: Rotates the coral while the rotation gizmo arc rotates along with it.
/// 3. Uses LiquidGlassUI for all Aquarium overlay panels and buttons (Edit banner, Simpan/Reset/Batal,
///    and the Edit Mode popup with Mode Placement & Delete +80% Coin).
/// </summary>
public class AquariumCoralPlacementController : MonoBehaviour
{
    private const string TARGET_SCENE_NAME = "Aquarium";
    private const float CORAL_BASE_SIZE_BOOST = 5.0f;
    private const float MIN_SIZE_MULTIPLIER = 0.35f;
    private const float MAX_SIZE_MULTIPLIER = 3.00f;

    [Header("Optional Scene References (Auto-resolved if null)")]
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Canvas hudCanvas;
    [SerializeField] private UnityEngine.UI.Button editModeButton;

    // ───────────────────────────── Bootstrapper ─────────────────────────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrapOnLoad()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedStatic;
        SceneManager.sceneLoaded += OnSceneLoadedStatic;
        TryEnsureControllerInScene(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
    {
        TryEnsureControllerInScene(scene);
    }

    private static void TryEnsureControllerInScene(Scene scene)
    {
        if (!scene.IsValid() || !string.Equals(scene.name, TARGET_SCENE_NAME, StringComparison.OrdinalIgnoreCase))
            return;

        if (FindFirstObjectByType<AquariumCoralPlacementController>() != null)
            return;

        GameObject go = new GameObject("AquariumCoralPlacementManager");
        go.AddComponent<AquariumCoralPlacementController>();
    }

    // ───────────────────────────── Runtime State ─────────────────────────────

    private Transform placedCoralsRoot;
    private readonly HashSet<Collider> validRockColliders = new HashSet<Collider>();
    private readonly List<PlacedCoralInstance> spawnedCorals = new List<PlacedCoralInstance>();

    // Default base coral world scale = 5x of old 0.27 scale (~1.33 - 1.35)
    private float baseSceneCoralScale = 0.27f * CORAL_BASE_SIZE_BOOST;

    // Edit Mode state
    private bool isEditMode = false;
    private TextMeshProUGUI editButtonLabel;
    private LiquidGlassUI editButtonGlass;
    private PlacedCoralInstance selectedEditCoral;

    // Placement Mode state & 3D White Gizmo
    private CoralTransformGizmo transformGizmo;
    private bool isPlacing = false;
    private bool isNewPurchasePlacement = false;
    private bool returnToEditModeAfterPlacement = false;
    private PlacedCoralInstance activePlacementCoral;

    // Saved transform for Revert/Cancel when re-placing an existing coral
    private Vector3 savedOrigPos;
    private Quaternion savedOrigRot;
    private Vector3 savedOrigScale;

    // Live placement transform state
    private Vector3 currentRockHitPoint;
    private Vector3 currentRockHitNormal = Vector3.up;
    private bool hasValidRockAnchor = false;
    private float currentSizeMultiplier = 1.0f;
    private float currentArcRotationDeg = 0f;
    private Quaternion currentCoralRotation = Quaternion.identity;

    // Active Gizmo Handle Drag State
    private CoralTransformGizmo.HandleType activeDragHandle = CoralTransformGizmo.HandleType.None;
    private Vector2 dragStartMousePos;
    private Vector2 dragScreenAxisDir;
    private Vector3 dragStartRockPoint;
    private Vector3 dragStartRockNormal;
    private float dragStartSizeMultiplier;
    private float prevDragAngleDeg;

    // Runtime Liquid Glass uGUI Elements
    private TMP_FontAsset sharedFont;
    private Material sharedFontMaterial;
    private GameObject editBannerPanel;
    private TextMeshProUGUI editBannerText;

    private GameObject placementBarPanel;
    private TextMeshProUGUI placementStatusText;
    private TextMeshProUGUI placementHintText;
    private UnityEngine.UI.Button btnConfirmPlacement;

    private GameObject editActionPopup;
    private TextMeshProUGUI popupTitleText;
    private TextMeshProUGUI popupDeleteBtnLabel;

    // ───────────────────────────── Lifecycle ─────────────────────────────

    private void Start()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        }

        if (hudCanvas == null)
        {
            hudCanvas = FindMainHudCanvas();
        }

        GameObject containerObj = GameObject.Find("PlacedCoralsContainer");
        if (containerObj == null)
        {
            containerObj = new GameObject("PlacedCoralsContainer");
        }
        placedCoralsRoot = containerObj.transform;

        transformGizmo = CoralTransformGizmo.Create();
        transformGizmo.gameObject.SetActive(false);

        SetupRockCollidersAndScale();
        EnsureEditModeButton();
        BuildLiquidGlassOverlayPanels();
        RespawnSavedCorals();

        if (CoralPlacementSession.HasPendingPurchase)
        {
            string pendingId = CoralPlacementSession.PendingCoralId;
            int pendingPrice = CoralPlacementSession.PendingPurchasePrice;
            CoralPlacementSession.ClearPendingPurchase();
            BeginNewPurchasePlacement(pendingId, pendingPrice);
        }
    }

    private void OnDestroy()
    {
        if (editModeButton != null)
        {
            editModeButton.onClick.RemoveListener(ToggleEditMode);
        }
        if (transformGizmo != null)
        {
            Destroy(transformGizmo.gameObject);
        }
    }

    private void Update()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null) return;
        }

        if (isPlacing)
        {
            UpdatePlacementGizmoInput();
            if (transformGizmo != null && activePlacementCoral != null)
            {
                transformGizmo.UpdateGizmoPose(mainCamera, activePlacementCoral.transform.position, currentArcRotationDeg);
            }
        }
        else if (isEditMode)
        {
            UpdateEditModeClickInput();
        }
    }

    // ───────────────────────────── Rock Colliders & 5x Base Scale ─────────────────────────────

    public void SetupRockCollidersAndScale()
    {
        validRockColliders.Clear();

        GameObject coralRocksRoot = GameObject.Find("CoralRocks");
        GameObject rocksGroupRoot = GameObject.Find("RocksGroup");

        if (coralRocksRoot != null)
        {
            float lossy = Mathf.Abs(coralRocksRoot.transform.lossyScale.x);
            if (lossy > 0.01f)
            {
                baseSceneCoralScale = Mathf.Clamp(lossy, 0.08f, 1.5f) * CORAL_BASE_SIZE_BOOST;
            }
            RegisterRockHierarchy(coralRocksRoot.transform);
        }

        if (rocksGroupRoot != null)
        {
            RegisterRockHierarchy(rocksGroupRoot.transform);
        }

        MeshRenderer[] allRenderers = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        foreach (var mr in allRenderers)
        {
            if (mr == null) continue;
            if (placedCoralsRoot != null && mr.transform.IsChildOf(placedCoralsRoot)) continue;
            if (transformGizmo != null && mr.transform.IsChildOf(transformGizmo.transform)) continue;
            if (mr.GetComponentInParent<PlacedCoralInstance>() != null) continue;

            string objName = mr.gameObject.name;
            bool nameIsRock = objName.IndexOf("CoralRock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              objName.StartsWith("Rock_", StringComparison.OrdinalIgnoreCase);

            bool matIsCoralRock = mr.sharedMaterial != null &&
                                  mr.sharedMaterial.name.IndexOf("CoralsRocks", StringComparison.OrdinalIgnoreCase) >= 0;

            if (nameIsRock || matIsCoralRock)
            {
                EnsureMeshColliderOnRock(mr.gameObject);
            }
        }

        Physics.SyncTransforms();
    }

    private void RegisterRockHierarchy(Transform root)
    {
        if (root == null) return;
        MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
        foreach (var mf in mfs)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            if (mf.GetComponentInParent<PlacedCoralInstance>() != null) continue;
            EnsureMeshColliderOnRock(mf.gameObject);
        }
    }

    private void EnsureMeshColliderOnRock(GameObject rockObj)
    {
        if (rockObj == null) return;
        MeshFilter mf = rockObj.GetComponent<MeshFilter>();
        Collider col = rockObj.GetComponent<Collider>();
        if (col == null && mf != null && mf.sharedMesh != null)
        {
            MeshCollider mc = rockObj.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            col = mc;
        }

        if (col != null)
        {
            validRockColliders.Add(col);
        }
    }

    // ───────────────────────────── Edit Button Setup ─────────────────────────────

    private Canvas FindMainHudCanvas()
    {
        GameObject canvasGo = GameObject.Find("Canvas");
        if (canvasGo != null && canvasGo.TryGetComponent<Canvas>(out Canvas namedCanvas))
            return namedCanvas;

        return FindFirstObjectByType<Canvas>();
    }

    public void BindEditButton(UnityEngine.UI.Button targetEditButton)
    {
        if (editModeButton != null && editModeButton != targetEditButton)
        {
            editModeButton.onClick.RemoveListener(ToggleEditMode);
        }

        editModeButton = targetEditButton;
        if (editModeButton != null)
        {
            editModeButton.interactable = true;
            editButtonGlass = editModeButton.GetComponent<LiquidGlassUI>();
            editButtonLabel = editModeButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (editButtonLabel != null)
            {
                if (sharedFont == null) sharedFont = editButtonLabel.font;
                if (sharedFontMaterial == null) sharedFontMaterial = editButtonLabel.fontSharedMaterial;
                editButtonLabel.text = isEditMode ? "Selesai" : "Edit";
            }

            editModeButton.onClick.RemoveListener(ToggleEditMode);
            editModeButton.onClick.AddListener(ToggleEditMode);
        }
    }

    private void EnsureEditModeButton()
    {
        if (hudCanvas == null) return;

        // If AquariumDropdownHUDController is active, Edit lives inside the top-left '^' dropdown
        AquariumDropdownHUDController dropdownHud = FindFirstObjectByType<AquariumDropdownHUDController>();
        if (dropdownHud != null)
        {
            dropdownHud.EnsureDropdownHUD();
            if (dropdownHud.EditDropdownButton != null)
            {
                BindEditButton(dropdownHud.EditDropdownButton);
                return;
            }
        }

        if (editModeButton == null)
        {
            Transform existingEdit = hudCanvas.transform.Find("Edit_Button");
            if (existingEdit != null)
            {
                editModeButton = existingEdit.GetComponent<UnityEngine.UI.Button>();
            }
        }

        if (editModeButton == null)
        {
            Transform templateTr = hudCanvas.transform.Find("Feed_Button");
            if (templateTr == null) templateTr = hudCanvas.transform.Find("Store_Button");

            if (templateTr != null)
            {
                GameObject clone = Instantiate(templateTr.gameObject, templateTr.parent);
                clone.name = "Edit_Button";

                RectTransform templateRt = templateTr.GetComponent<RectTransform>();
                RectTransform cloneRt = clone.GetComponent<RectTransform>();
                if (templateRt != null && cloneRt != null)
                {
                    cloneRt.anchoredPosition = templateRt.anchoredPosition + new Vector2(-(templateRt.sizeDelta.x + 18f), 0f);
                }

                editModeButton = clone.GetComponent<UnityEngine.UI.Button>();
                if (editModeButton != null)
                {
                    editModeButton.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
                }
            }
        }

        if (editModeButton != null)
        {
            editModeButton.interactable = true;
            editButtonGlass = editModeButton.GetComponent<LiquidGlassUI>();
            editButtonLabel = editModeButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (editButtonLabel != null)
            {
                sharedFont = editButtonLabel.font;
                sharedFontMaterial = editButtonLabel.fontSharedMaterial;
                editButtonLabel.text = "Edit";
            }

            editModeButton.onClick.RemoveListener(ToggleEditMode);
            editModeButton.onClick.AddListener(ToggleEditMode);
        }

        if (sharedFont == null)
        {
            TextMeshProUGUI anyTmp = hudCanvas.GetComponentInChildren<TextMeshProUGUI>(true);
            if (anyTmp != null)
            {
                sharedFont = anyTmp.font;
                sharedFontMaterial = anyTmp.fontSharedMaterial;
            }
        }
    }

    // ───────────────────────────── Saved Corals Spawning ─────────────────────────────

    private void RespawnSavedCorals()
    {
        for (int i = 0; i < spawnedCorals.Count; i++)
        {
            if (spawnedCorals[i] != null)
            {
                Destroy(spawnedCorals[i].gameObject);
            }
        }
        spawnedCorals.Clear();

        CoralCatalogConfig catalog = CoralCatalogConfig.Instance;
        if (catalog == null) return;

        List<PlacedCoralSaveData> savedList = PlayerDataRepository.GetPlacedCorals();
        if (savedList == null) return;

        foreach (var entry in savedList)
        {
            if (entry == null || string.IsNullOrEmpty(entry.coralId)) continue;
            CoralCatalogItem item = catalog.FindById(entry.coralId);
            if (item == null || item.prefab == null) continue;

            Vector3 unitBaseScale = GetUnitBaseScaleForItem(entry.coralId);
            float unitX = Mathf.Max(0.00001f, Mathf.Abs(unitBaseScale.x));
            float minAllowedItemScale = unitX * MIN_SIZE_MULTIPLIER;
            float maxAllowedItemScale = unitX * MAX_SIZE_MULTIPLIER;

            Vector3 resolvedScale = entry.scale.sqrMagnitude > 0.00000001f
                ? entry.scale
                : unitBaseScale;

            bool isEnvCreature = entry.coralId.StartsWith("env_", StringComparison.OrdinalIgnoreCase);
            bool scaleRepaired = false;

            // Repair items (e.g. Starfish, Sea Urchin, Oyster) whose native prefab localScale < 1
            // previously triggered the raw baseSceneCoralScale 5x upgrade loop across Play sessions.
            while (Mathf.Abs(resolvedScale.x) > maxAllowedItemScale * 1.05f)
            {
                resolvedScale /= CORAL_BASE_SIZE_BOOST;
                scaleRepaired = true;
            }

            if (scaleRepaired && (Mathf.Abs(resolvedScale.x) < minAllowedItemScale * 0.95f || Mathf.Abs(resolvedScale.x) > maxAllowedItemScale * 1.05f))
            {
                float clampedMult = Mathf.Clamp(Mathf.Abs(resolvedScale.x) / unitX, MIN_SIZE_MULTIPLIER, MAX_SIZE_MULTIPLIER);
                resolvedScale = unitBaseScale * clampedMult;
            }
            else if (!isEnvCreature && Mathf.Abs(resolvedScale.x) > 0.00001f && Mathf.Abs(resolvedScale.x) < minAllowedItemScale * 0.85f)
            {
                // Automatically upgrade legacy miniature corals (< 0.35x of item's 5x unitBaseScale) once
                resolvedScale *= CORAL_BASE_SIZE_BOOST;
                scaleRepaired = true;
            }

            if (scaleRepaired)
            {
                entry.scale = resolvedScale;
                PlayerDataRepository.UpsertPlacedCoral(entry);
            }

            GameObject obj = Instantiate(item.prefab, placedCoralsRoot);
            obj.name = $"Placed_{item.displayName}_{entry.instanceId.Substring(0, Mathf.Min(6, entry.instanceId.Length))}";
            obj.transform.position = entry.position;
            obj.transform.rotation = entry.rotation;
            obj.transform.localScale = resolvedScale;

            PlacedCoralInstance inst = obj.AddComponent<PlacedCoralInstance>();
            int price = entry.purchasePrice > 0 ? entry.purchasePrice : item.price;
            inst.Initialize(entry.instanceId, entry.coralId, item.displayName, price);
            spawnedCorals.Add(inst);
        }
    }

    // ───────────────────────────── Edit Mode Flow ─────────────────────────────

    public bool IsEditModeActive => isEditMode;

    public void ExitEditMode()
    {
        if (isEditMode)
        {
            SetEditMode(false);
        }
    }

    public void ToggleEditMode()
    {
        if (isPlacing) return;
        if (!isEditMode)
        {
            AquariumGlassAlgaeController.Instance?.ExitCleanMode();
            AquariumCollectionController.Instance?.CloseCollection();
        }
        SetEditMode(!isEditMode);
    }

    private void SetEditMode(bool active)
    {
        isEditMode = active;
        ClearSelectedEditCoral();
        if (editActionPopup != null) editActionPopup.SetActive(false);

        if (editButtonLabel != null)
        {
            editButtonLabel.text = isEditMode ? "Selesai" : "Edit";
            editButtonLabel.color = isEditMode ? new Color(0.68f, 1f, 0.94f, 1f) : new Color(1f, 1f, 1f, 0.96f);
        }

        if (editButtonGlass != null)
        {
            editButtonGlass.tintStrength = isEditMode ? 0.20f : 0.0f;
            editButtonGlass.tintColor = isEditMode ? new Color(0.28f, 0.92f, 0.82f, 1f) : Color.white;
            editButtonGlass.SyncMaterialProperties();
        }

        if (editBannerPanel != null)
        {
            editBannerPanel.SetActive(isEditMode);
            if (isEditMode && editBannerText != null)
            {
                editBannerText.text = "Mode Edit: Klik koral di batu untuk Atur Posisi atau Delete (Refund 80% Coin).";
            }
        }
    }

    private void UpdateEditModeClickInput()
    {
        if (!Input.GetMouseButtonDown(0)) return;
        Vector2 mousePos = Input.mousePosition;
        if (IsPointerOverBlockingUI(mousePos)) return;

        Ray ray = mainCamera.ScreenPointToRay(mousePos);
        RaycastHit[] hits = Physics.RaycastAll(ray, 100f);
        if (hits == null || hits.Length == 0) return;

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            PlacedCoralInstance coral = hits[i].collider.GetComponentInParent<PlacedCoralInstance>();
            if (coral != null)
            {
                OpenCoralEditPopup(coral);
                return;
            }
        }
    }

    private void OpenCoralEditPopup(PlacedCoralInstance coral)
    {
        if (coral == null) return;
        ClearSelectedEditCoral();

        selectedEditCoral = coral;
        selectedEditCoral.SetSelectedHighlight(true);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUISelect();
        }

        int refund = coral.CalculateRefundAmount(0.8f);
        if (popupTitleText != null)
            popupTitleText.text = coral.displayName;
        if (popupDeleteBtnLabel != null)
            popupDeleteBtnLabel.text = $"Delete  (+{refund:N0} Coin)";

        if (editActionPopup != null)
            editActionPopup.SetActive(true);
    }

    private void ClearSelectedEditCoral()
    {
        if (selectedEditCoral != null)
        {
            selectedEditCoral.SetSelectedHighlight(false);
            selectedEditCoral = null;
        }
    }

    private void OnPopupPlacementClicked()
    {
        if (selectedEditCoral == null) return;
        PlacedCoralInstance target = selectedEditCoral;
        ClearSelectedEditCoral();
        if (editActionPopup != null) editActionPopup.SetActive(false);

        BeginRePlacement(target);
    }

    private void OnPopupDeleteClicked()
    {
        if (selectedEditCoral == null) return;
        PlacedCoralInstance target = selectedEditCoral;
        ClearSelectedEditCoral();
        if (editActionPopup != null) editActionPopup.SetActive(false);

        int refund = PlayerDataRepository.RemoveAndRefundPlacedCoral(target.instanceId, 0.8f);
        spawnedCorals.Remove(target);
        Destroy(target.gameObject);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayPurchaseSuccess();
        }

        if (editBannerText != null)
        {
            editBannerText.text = $"Koral dihapus! +{refund:N0} Coin (80%) dikembalikan.";
        }
    }

    private void OnPopupCloseClicked()
    {
        ClearSelectedEditCoral();
        if (editActionPopup != null) editActionPopup.SetActive(false);
    }

    // ───────────────────────────── Gizmo Placement Mode Flow ─────────────────────────────

    public void BeginNewPurchasePlacement(string coralId, int purchasePrice)
    {
        CoralCatalogConfig catalog = CoralCatalogConfig.Instance;
        CoralCatalogItem item = catalog != null ? catalog.FindById(coralId) : null;
        if (item == null || item.prefab == null)
        {
            Debug.LogWarning($"[AquariumCoralPlacementController] Coral '{coralId}' not found in catalog.");
            return;
        }

        SetupRockCollidersAndScale();
        SetEditMode(false);

        GameObject obj = Instantiate(item.prefab, placedCoralsRoot);
        string newInstanceId = Guid.NewGuid().ToString("N");
        obj.name = $"Placed_{item.displayName}_{newInstanceId.Substring(0, 6)}";

        PlacedCoralInstance inst = obj.AddComponent<PlacedCoralInstance>();
        int price = purchasePrice > 0 ? purchasePrice : item.price;
        inst.Initialize(newInstanceId, item.coralId, item.displayName, price);
        inst.SetCollidersEnabled(false);

        activePlacementCoral = inst;
        isNewPurchasePlacement = true;
        returnToEditModeAfterPlacement = false;
        isPlacing = true;
        activeDragHandle = CoralTransformGizmo.HandleType.None;

        currentSizeMultiplier = 1.0f; // 1.0x is now 5x larger than the old tiny scale
        currentArcRotationDeg = 0f;

        hasValidRockAnchor = TryFindDefaultRockPoint(out currentRockHitPoint, out currentRockHitNormal);
        currentCoralRotation = ComputeDefaultSurfaceRotation(coralId, currentRockHitNormal);

        ApplyLivePlacementTransform();
        ActivateGizmoAndTopBar();
    }

    public void BeginRePlacement(PlacedCoralInstance existingCoral)
    {
        if (existingCoral == null) return;

        SetupRockCollidersAndScale();

        returnToEditModeAfterPlacement = isEditMode;
        if (editBannerPanel != null) editBannerPanel.SetActive(false);

        activePlacementCoral = existingCoral;
        activePlacementCoral.SetCollidersEnabled(false);
        activePlacementCoral.SetSelectedHighlight(false);

        savedOrigPos = existingCoral.transform.position;
        savedOrigRot = existingCoral.transform.rotation;
        savedOrigScale = existingCoral.transform.localScale;

        isNewPurchasePlacement = false;
        isPlacing = true;
        activeDragHandle = CoralTransformGizmo.HandleType.None;

        currentRockHitPoint = savedOrigPos;
        currentRockHitNormal = Vector3.up;
        if (TryFindClosestRockNormal(savedOrigPos, out Vector3 snappedPt, out Vector3 snappedNorm))
        {
            currentRockHitPoint = snappedPt;
            currentRockHitNormal = snappedNorm;
        }
        hasValidRockAnchor = true;

        Vector3 unitBaseScale = GetUnitBaseScaleForItem(existingCoral.coralId);
        currentSizeMultiplier = Mathf.Clamp(
            Mathf.Abs(savedOrigScale.x) / Mathf.Max(0.0001f, Mathf.Abs(unitBaseScale.x)),
            MIN_SIZE_MULTIPLIER,
            MAX_SIZE_MULTIPLIER);

        currentCoralRotation = savedOrigRot;
        currentArcRotationDeg = NormalizeSignedAngle360(savedOrigRot.eulerAngles.z);

        ApplyLivePlacementTransform();
        ActivateGizmoAndTopBar();
    }

    private void ActivateGizmoAndTopBar()
    {
        if (transformGizmo != null && activePlacementCoral != null)
        {
            transformGizmo.gameObject.SetActive(true);
            transformGizmo.SetHighlightState(CoralTransformGizmo.HandleType.None, false);
            transformGizmo.UpdateGizmoPose(mainCamera, activePlacementCoral.transform.position, currentArcRotationDeg);
        }

        UpdatePlacementReadout();
        SetPlacementHint("Tarik panah putih (koordinat / maju-mundur), kotak (size), atau busur (rotasi).", isWarning: false);
        if (placementBarPanel != null) placementBarPanel.SetActive(true);
    }

    private void UpdatePlacementGizmoInput()
    {
        if (activePlacementCoral == null || transformGizmo == null)
        {
            EndPlacementState();
            return;
        }

        Vector2 mousePos = Input.mousePosition;
        bool overUI = IsPointerOverBlockingUI(mousePos);

        // 1. Handle ongoing Gizmo drag
        if (activeDragHandle != CoralTransformGizmo.HandleType.None)
        {
            if (Input.GetMouseButton(0))
            {
                ProcessActiveGizmoDrag(mousePos);
            }
            else
            {
                activeDragHandle = CoralTransformGizmo.HandleType.None;
                CoralTransformGizmo.HandleType hoveredAfter = overUI
                    ? CoralTransformGizmo.HandleType.None
                    : transformGizmo.PickHandle(mainCamera, mousePos);
                transformGizmo.SetHighlightState(hoveredAfter, false);
            }
            return;
        }

        // 2. Hover highlight on White Gizmo handles
        CoralTransformGizmo.HandleType hovered = overUI
            ? CoralTransformGizmo.HandleType.None
            : transformGizmo.PickHandle(mainCamera, mousePos);
        transformGizmo.SetHighlightState(hovered, false);

        // 3. Begin drag on Gizmo handle OR click another CoralRock to relocate
        if (!overUI && Input.GetMouseButtonDown(0))
        {
            if (hovered != CoralTransformGizmo.HandleType.None)
            {
                BeginGizmoHandleDrag(hovered, mousePos);
            }
            else if (TryRaycastRockSurface(mousePos, out Vector3 hitPt, out Vector3 hitNorm))
            {
                currentRockHitPoint = hitPt;
                currentRockHitNormal = hitNorm;
                hasValidRockAnchor = true;
                ApplyLivePlacementTransform();
                SetPlacementHint("Posisi dipindah ke batu ini — gunakan gizmo putih untuk detail posisi, size & rotasi.", isWarning: false);
            }
            else
            {
                SetPlacementHint("Harus menempel di batu (CoralRocks)!", isWarning: true);
            }
        }

        // 4. Calibrated scroll wheel for resizing around the new 5x base size
        if (!overUI && Mathf.Abs(Input.mouseScrollDelta.y) > 0.01f)
        {
            currentSizeMultiplier = Mathf.Clamp(
                currentSizeMultiplier + Input.mouseScrollDelta.y * 0.08f,
                MIN_SIZE_MULTIPLIER,
                MAX_SIZE_MULTIPLIER);
            ApplyLivePlacementTransform();
            UpdatePlacementReadout();
        }

        if (btnConfirmPlacement != null)
        {
            btnConfirmPlacement.interactable = hasValidRockAnchor;
        }
    }

    private void BeginGizmoHandleDrag(CoralTransformGizmo.HandleType handle, Vector2 mousePos)
    {
        activeDragHandle = handle;
        dragStartMousePos = mousePos;
        dragStartRockPoint = currentRockHitPoint;
        dragStartRockNormal = currentRockHitNormal;
        dragStartSizeMultiplier = currentSizeMultiplier;

        Vector3 gizmoPos = transformGizmo.transform.position;
        Vector3 centerScreen = mainCamera.WorldToScreenPoint(gizmoPos);
        Vector2 center2D = new Vector2(centerScreen.x, centerScreen.y);

        if (handle == CoralTransformGizmo.HandleType.MoveX)
        {
            dragScreenAxisDir = ComputeScreenAxisDirection(gizmoPos, Vector3.right);
            SetPlacementHint("Geser Kanan / Kiri (X) mengikuti permukaan CoralRocks", isWarning: false);
        }
        else if (handle == CoralTransformGizmo.HandleType.MoveY)
        {
            dragScreenAxisDir = ComputeScreenAxisDirection(gizmoPos, Vector3.up);
            SetPlacementHint("Geser Naik / Turun (Y) mengikuti permukaan CoralRocks", isWarning: false);
        }
        else if (handle == CoralTransformGizmo.HandleType.MoveZ)
        {
            dragScreenAxisDir = ComputeScreenAxisDirection(gizmoPos, CoralTransformGizmo.VisualDiagonalZDir);
            SetPlacementHint("Geser Diagonal untuk Maju / Mundur (Z) di atas CoralRocks", isWarning: false);
        }
        else if (handle == CoralTransformGizmo.HandleType.ScaleCenter)
        {
            SetPlacementHint($"Geser Kotak Tengah untuk mengubah Size ({MIN_SIZE_MULTIPLIER:0.##}x – {MAX_SIZE_MULTIPLIER:0.##}x)", isWarning: false);
        }
        else if (handle == CoralTransformGizmo.HandleType.RotateArc)
        {
            Vector2 dirFromCenter = mousePos - center2D;
            prevDragAngleDeg = Mathf.Atan2(dirFromCenter.y, dirFromCenter.x) * Mathf.Rad2Deg;
            SetPlacementHint("Putar Busur Panah untuk mengatur Rotasi koral", isWarning: false);
        }

        transformGizmo.SetHighlightState(activeDragHandle, true);
    }

    private void ProcessActiveGizmoDrag(Vector2 mousePos)
    {
        float camDist = Vector3.Distance(mainCamera.transform.position, currentRockHitPoint);
        float worldPerPixel = (2f * camDist * Mathf.Tan(mainCamera.fieldOfView * 0.5f * Mathf.Deg2Rad)) / Mathf.Max(1f, Screen.height);

        switch (activeDragHandle)
        {
            case CoralTransformGizmo.HandleType.ScaleCenter:
            {
                Vector2 delta = mousePos - dragStartMousePos;
                float normDelta = (delta.x + delta.y) / Mathf.Max(240f, Screen.height * 0.34f);
                currentSizeMultiplier = Mathf.Clamp(
                    dragStartSizeMultiplier + normDelta * 1.25f,
                    MIN_SIZE_MULTIPLIER,
                    MAX_SIZE_MULTIPLIER);
                ApplyLivePlacementTransform();
                UpdatePlacementReadout();
                break;
            }

            case CoralTransformGizmo.HandleType.RotateArc:
            {
                Vector3 centerScreen = mainCamera.WorldToScreenPoint(transformGizmo.transform.position);
                Vector2 center2D = new Vector2(centerScreen.x, centerScreen.y);
                Vector2 dir = mousePos - center2D;
                if (dir.sqrMagnitude > 16f)
                {
                    float currAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    float stepDeg = Mathf.DeltaAngle(prevDragAngleDeg, currAngle);
                    prevDragAngleDeg = currAngle;

                    currentArcRotationDeg = NormalizeSignedAngle360(currentArcRotationDeg + stepDeg);
                    currentCoralRotation = Quaternion.AngleAxis(stepDeg, mainCamera.transform.forward) * currentCoralRotation;

                    ApplyLivePlacementTransform();
                    UpdatePlacementReadout();
                }
                break;
            }

            case CoralTransformGizmo.HandleType.MoveX:
            {
                float signedPx = Vector2.Dot(mousePos - dragStartMousePos, dragScreenAxisDir);
                Vector3 desired = dragStartRockPoint + Vector3.right * (signedPx * worldPerPixel);
                if (TrySnapAxisMoveToCoralRocks(desired, CoralTransformGizmo.HandleType.MoveX, dragStartRockNormal, out Vector3 pt, out Vector3 norm))
                {
                    currentRockHitPoint = pt;
                    currentRockHitNormal = norm;
                    hasValidRockAnchor = true;
                    ApplyLivePlacementTransform();
                }
                break;
            }

            case CoralTransformGizmo.HandleType.MoveY:
            {
                float signedPx = Vector2.Dot(mousePos - dragStartMousePos, dragScreenAxisDir);
                Vector3 desired = dragStartRockPoint + Vector3.up * (signedPx * worldPerPixel);
                if (TrySnapAxisMoveToCoralRocks(desired, CoralTransformGizmo.HandleType.MoveY, dragStartRockNormal, out Vector3 pt, out Vector3 norm))
                {
                    currentRockHitPoint = pt;
                    currentRockHitNormal = norm;
                    hasValidRockAnchor = true;
                    ApplyLivePlacementTransform();
                }
                break;
            }

            case CoralTransformGizmo.HandleType.MoveZ:
            {
                float signedPx = Vector2.Dot(mousePos - dragStartMousePos, dragScreenAxisDir);
                Vector3 desired = dragStartRockPoint + Vector3.back * (signedPx * worldPerPixel * 1.4f);
                if (TrySnapAxisMoveToCoralRocks(desired, CoralTransformGizmo.HandleType.MoveZ, dragStartRockNormal, out Vector3 pt, out Vector3 norm))
                {
                    currentRockHitPoint = pt;
                    currentRockHitNormal = norm;
                    hasValidRockAnchor = true;
                    ApplyLivePlacementTransform();
                }
                break;
            }
        }
    }

    private Vector2 ComputeScreenAxisDirection(Vector3 worldOrigin, Vector3 worldAxis)
    {
        Vector3 s0 = mainCamera.WorldToScreenPoint(worldOrigin);
        Vector3 s1 = mainCamera.WorldToScreenPoint(worldOrigin + worldAxis.normalized * 0.35f);
        Vector2 delta = new Vector2(s1.x - s0.x, s1.y - s0.y);
        if (delta.sqrMagnitude < 0.001f)
            return new Vector2(worldAxis.x, worldAxis.y).normalized;
        return delta.normalized;
    }

    private bool TrySnapAxisMoveToCoralRocks(Vector3 desiredPos, CoralTransformGizmo.HandleType axisType,
        Vector3 hintNormal, out Vector3 bestPoint, out Vector3 bestNormal)
    {
        bestPoint = currentRockHitPoint;
        bestNormal = currentRockHitNormal;

        float bestScore = float.MaxValue;
        bool found = false;

        Vector3 n = hintNormal.sqrMagnitude > 0.001f ? hintNormal.normalized : Vector3.up;
        Vector3 camPos = mainCamera.transform.position;
        Vector3 camDir = (desiredPos - camPos).normalized;

        Ray[] probes = new Ray[]
        {
            new Ray(desiredPos + n * 2.2f, -n),
            new Ray(desiredPos + Vector3.up * 3.5f, Vector3.down),
            new Ray(camPos, camDir),
            new Ray(new Vector3(desiredPos.x, desiredPos.y, camPos.z), Vector3.forward),
            new Ray(desiredPos + Vector3.back * 2.5f, Vector3.forward),
            new Ray(desiredPos + Vector3.left * 2.0f, Vector3.right),
            new Ray(desiredPos + Vector3.right * 2.0f, Vector3.left)
        };
        float[] maxDists = { 4.8f, 7.5f, 40f, 40f, 5.5f, 4.5f, 4.5f };

        for (int p = 0; p < probes.Length; p++)
        {
            EvaluateRockRayCandidates(probes[p], maxDists[p], desiredPos, axisType, ref bestScore, ref bestPoint, ref bestNormal, ref found);
        }

        foreach (var col in validRockColliders)
        {
            if (col == null) continue;
            Vector3 toCenter = col.bounds.center - desiredPos;
            float dist = toCenter.magnitude;
            if (dist > 0.01f && dist < 6f)
            {
                Vector3 dir = toCenter / dist;
                Ray inwardRay = new Ray(desiredPos - dir * 1.2f, dir);
                if (col.Raycast(inwardRay, out RaycastHit hit, dist + 2.4f))
                {
                    ScoreRockCandidate(hit.point, hit.normal, desiredPos, axisType, ref bestScore, ref bestPoint, ref bestNormal, ref found);
                }
            }
        }

        return found;
    }

    private void EvaluateRockRayCandidates(Ray ray, float maxDist, Vector3 desiredPos,
        CoralTransformGizmo.HandleType axisType, ref float bestScore, ref Vector3 bestPoint, ref Vector3 bestNormal, ref bool found)
    {
        RaycastHit[] hits = Physics.RaycastAll(ray, maxDist);
        if (hits == null || hits.Length == 0) return;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col != null && validRockColliders.Contains(col))
            {
                ScoreRockCandidate(hits[i].point, hits[i].normal, desiredPos, axisType, ref bestScore, ref bestPoint, ref bestNormal, ref found);
            }
        }
    }

    private static void ScoreRockCandidate(Vector3 candidatePt, Vector3 candidateNorm, Vector3 desiredPos,
        CoralTransformGizmo.HandleType axisType, ref float bestScore, ref Vector3 bestPoint, ref Vector3 bestNormal, ref bool found)
    {
        float dx = candidatePt.x - desiredPos.x;
        float dy = candidatePt.y - desiredPos.y;
        float dz = candidatePt.z - desiredPos.z;

        float wx = (axisType == CoralTransformGizmo.HandleType.MoveX) ? 4.0f : 1.0f;
        float wy = (axisType == CoralTransformGizmo.HandleType.MoveY) ? 4.0f : 0.7f;
        float wz = (axisType == CoralTransformGizmo.HandleType.MoveZ) ? 4.0f : 0.8f;

        float score = wx * dx * dx + wy * dy * dy + wz * dz * dz;
        if (score < bestScore)
        {
            bestScore = score;
            bestPoint = candidatePt;
            bestNormal = candidateNorm.sqrMagnitude > 0.001f ? candidateNorm.normalized : Vector3.up;
            found = true;
        }
    }

    private bool TryRaycastRockSurface(Vector2 screenPos, out Vector3 hitPoint, out Vector3 hitNormal)
    {
        hitPoint = Vector3.zero;
        hitNormal = Vector3.up;

        Ray ray = mainCamera.ScreenPointToRay(screenPos);
        RaycastHit[] hits = Physics.RaycastAll(ray, 100f);
        if (hits == null || hits.Length == 0) return false;

        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col != null && validRockColliders.Contains(col))
            {
                hitPoint = hits[i].point;
                hitNormal = hits[i].normal.sqrMagnitude > 0.001f ? hits[i].normal.normalized : Vector3.up;
                return true;
            }
        }

        return false;
    }

    private bool TryFindDefaultRockPoint(out Vector3 point, out Vector3 normal)
    {
        float[] xs = { 0.5f, 0.38f, 0.62f, 0.28f, 0.72f, 0.2f, 0.8f };
        float[] ys = { 0.38f, 0.30f, 0.46f, 0.22f, 0.54f };

        for (int yi = 0; yi < ys.Length; yi++)
        {
            for (int xi = 0; xi < xs.Length; xi++)
            {
                Vector2 sp = new Vector2(Screen.width * xs[xi], Screen.height * ys[yi]);
                if (TryRaycastRockSurface(sp, out point, out normal))
                {
                    return true;
                }
            }
        }

        foreach (var col in validRockColliders)
        {
            if (col != null)
            {
                Bounds b = col.bounds;
                Vector3 probeOrigin = b.center + Vector3.up * (b.extents.y + 2f);
                if (col.Raycast(new Ray(probeOrigin, Vector3.down), out RaycastHit hit, b.size.y + 4f))
                {
                    point = hit.point;
                    normal = hit.normal.normalized;
                    return true;
                }
                point = new Vector3(b.center.x, b.max.y, b.center.z);
                normal = Vector3.up;
                return true;
            }
        }

        point = new Vector3(0f, -0.5f, 1.5f);
        normal = Vector3.up;
        return false;
    }

    private bool TryFindClosestRockNormal(Vector3 worldPos, out Vector3 snappedPoint, out Vector3 snappedNormal)
    {
        snappedPoint = worldPos;
        snappedNormal = Vector3.up;

        if (mainCamera != null)
        {
            Vector3 sp = mainCamera.WorldToScreenPoint(worldPos);
            if (sp.z > 0f && TryRaycastRockSurface(new Vector2(sp.x, sp.y), out Vector3 hp, out Vector3 hn))
            {
                if (Vector3.Distance(hp, worldPos) < 0.75f)
                {
                    snappedPoint = worldPos;
                    snappedNormal = hn;
                    return true;
                }
            }
        }
        return false;
    }

    private Vector3 GetUnitBaseScaleForItem(string coralId)
    {
        CoralCatalogItem item = CoralCatalogConfig.Instance != null ? CoralCatalogConfig.Instance.FindById(coralId) : null;
        if (item != null && item.prefab != null)
        {
            return item.prefab.transform.localScale * (baseSceneCoralScale * item.EffectiveScaleMultiplier);
        }
        return Vector3.one * baseSceneCoralScale;
    }

    private static Quaternion ComputeDefaultSurfaceRotation(string coralId, Vector3 rockNormal)
    {
        CoralCatalogItem item = CoralCatalogConfig.Instance != null ? CoralCatalogConfig.Instance.FindById(coralId) : null;
        Quaternion prefabBaseRot = (item != null && item.prefab != null) ? item.prefab.transform.localRotation : Quaternion.identity;

        bool isSeaweed = !string.IsNullOrEmpty(coralId) && coralId.IndexOf("seaweed", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isBenthicCreature = !string.IsNullOrEmpty(coralId) && coralId.StartsWith("env_", StringComparison.OrdinalIgnoreCase);
        float alignWeight = isSeaweed ? 0.2f : (isBenthicCreature ? 0.92f : 0.65f);

        Vector3 norm = rockNormal.sqrMagnitude > 0.001f ? rockNormal.normalized : Vector3.up;
        Quaternion surfaceRot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, norm), alignWeight);
        return surfaceRot * prefabBaseRot;
    }

    private void ApplyLivePlacementTransform()
    {
        if (activePlacementCoral == null) return;

        activePlacementCoral.transform.position = currentRockHitPoint - currentRockHitNormal * 0.015f;
        activePlacementCoral.transform.rotation = currentCoralRotation;
        activePlacementCoral.transform.localScale = GetUnitBaseScaleForItem(activePlacementCoral.coralId) * currentSizeMultiplier;
    }

    private void UpdatePlacementReadout()
    {
        if (placementStatusText == null || activePlacementCoral == null) return;
        int displayDeg = Mathf.RoundToInt(Mathf.Repeat(currentArcRotationDeg, 360f));
        placementStatusText.text = $"{activePlacementCoral.displayName}   •   Size: {currentSizeMultiplier:0.00}x   •   Rotasi: {displayDeg}°";
    }

    private void OnConfirmPlacementClicked()
    {
        if (!isPlacing || activePlacementCoral == null) return;
        if (!hasValidRockAnchor)
        {
            SetPlacementHint("Klik pada batu (CoralRocks) terlebih dahulu!", isWarning: true);
            return;
        }

        activePlacementCoral.SetSelectedHighlight(false);
        activePlacementCoral.SetCollidersEnabled(true);

        if (!spawnedCorals.Contains(activePlacementCoral))
        {
            spawnedCorals.Add(activePlacementCoral);
        }

        PlacedCoralSaveData saveData = new PlacedCoralSaveData
        {
            instanceId = activePlacementCoral.instanceId,
            coralId = activePlacementCoral.coralId,
            purchasePrice = activePlacementCoral.purchasePrice,
            position = activePlacementCoral.transform.position,
            rotation = activePlacementCoral.transform.rotation,
            scale = activePlacementCoral.transform.localScale
        };
        PlayerDataRepository.UpsertPlacedCoral(saveData);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayUISelect();
        }

        bool resumeEdit = returnToEditModeAfterPlacement;
        EndPlacementState();
        if (resumeEdit)
        {
            SetEditMode(true);
        }
    }

    private void OnResetPlacementTransformClicked()
    {
        if (!isPlacing || activePlacementCoral == null) return;
        currentSizeMultiplier = 1.0f;
        currentArcRotationDeg = 0f;
        currentCoralRotation = ComputeDefaultSurfaceRotation(activePlacementCoral.coralId, currentRockHitNormal);

        ApplyLivePlacementTransform();
        UpdatePlacementReadout();
    }

    private void OnCancelPlacementClicked()
    {
        if (!isPlacing || activePlacementCoral == null)
        {
            EndPlacementState();
            return;
        }

        if (isNewPurchasePlacement)
        {
            int refundFull = activePlacementCoral.purchasePrice;
            Destroy(activePlacementCoral.gameObject);
            if (refundFull > 0)
            {
                PlayerDataRepository.AddPoints(refundFull);
            }
            EndPlacementState();
        }
        else
        {
            activePlacementCoral.transform.position = savedOrigPos;
            activePlacementCoral.transform.rotation = savedOrigRot;
            activePlacementCoral.transform.localScale = savedOrigScale;
            activePlacementCoral.SetSelectedHighlight(false);
            activePlacementCoral.SetCollidersEnabled(true);

            bool resumeEdit = returnToEditModeAfterPlacement;
            EndPlacementState();
            if (resumeEdit)
            {
                SetEditMode(true);
            }
        }
    }

    private void EndPlacementState()
    {
        isPlacing = false;
        isNewPurchasePlacement = false;
        activeDragHandle = CoralTransformGizmo.HandleType.None;
        activePlacementCoral = null;
        if (transformGizmo != null) transformGizmo.gameObject.SetActive(false);
        if (placementBarPanel != null) placementBarPanel.SetActive(false);
    }

    // ───────────────────────────── UI Raycast Filtering ─────────────────────────────

    private bool IsPointerOverBlockingUI(Vector2 screenPos)
    {
        if (EventSystem.current == null) return false;

        PointerEventData ped = new PointerEventData(EventSystem.current)
        {
            position = screenPos
        };

        List<RaycastResult> results = new List<RaycastResult>();
        EventSystem.current.RaycastAll(ped, results);

        for (int i = 0; i < results.Count; i++)
        {
            GameObject hitGo = results[i].gameObject;
            if (hitGo == null) continue;

            if (placementBarPanel != null && placementBarPanel.activeInHierarchy && hitGo.transform.IsChildOf(placementBarPanel.transform))
                return true;

            if (editActionPopup != null && editActionPopup.activeInHierarchy && hitGo.transform.IsChildOf(editActionPopup.transform))
                return true;

            if (hitGo.GetComponentInParent<UnityEngine.UI.Selectable>() != null)
                return true;

            if (hitGo.name.IndexOf("DonationPanel", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        return false;
    }

    // ───────────────────────────── Liquid Glass uGUI Construction ─────────────────────────────

    private void BuildLiquidGlassOverlayPanels()
    {
        if (hudCanvas == null) return;

        // 1. Edit Mode Top Banner Pill (Liquid Glass)
        editBannerPanel = CreateLiquidGlassPanel("CoralEditModeBanner", hudCanvas.transform,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -26f), new Vector2(700f, 58f),
            LiquidGlassUI.GlassPreset.FrostedGlass, autoPill: true, raycastTarget: false,
            tintStrength: 0.12f, tintColor: new Color(0.25f, 0.85f, 0.95f, 1f));

        editBannerText = CreateGlassLabel("BannerLabel", editBannerPanel.transform,
            "Mode Edit: Klik koral di batu untuk Atur Posisi atau Delete (Refund 80% Coin).",
            19f, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.96f), FontStyles.Bold);
        StretchRect(editBannerText.rectTransform, 20f, 8f);
        editBannerPanel.SetActive(false);

        // 2. Placement Top Action Card + Liquid Glass Buttons (Simpan / Reset / Batal)
        placementBarPanel = CreateLiquidGlassPanel("CoralGizmoActionBar", hudCanvas.transform,
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -22f), new Vector2(580f, 146f),
            LiquidGlassUI.GlassPreset.DarkGlass, autoPill: false, raycastTarget: true,
            cornerRadius: 34f);

        placementStatusText = CreateGlassLabel("StatusReadout", placementBarPanel.transform,
            "Pasang Koral", 20f, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.98f), FontStyles.Bold);
        SetTopAnchoredRect(placementStatusText.rectTransform, 20f, -14f, 540f, 28f);

        placementHintText = CreateGlassLabel("HintLabel", placementBarPanel.transform,
            "Tarik gizmo putih untuk posisi, maju-mundur, size, dan rotasi.",
            15f, TextAlignmentOptions.Center, new Color(0.84f, 0.96f, 1f, 0.95f), FontStyles.Normal);
        SetTopAnchoredRect(placementHintText.rectTransform, 20f, -44f, 540f, 24f);

        btnConfirmPlacement = CreateLiquidGlassButton("BtnConfirm", placementBarPanel.transform, "Simpan",
            new Vector2(74f, -80f), new Vector2(138f, 48f), 19f,
            tintStrength: 0.24f, tintColor: new Color(0.22f, 0.95f, 0.66f, 1f),
            onClick: OnConfirmPlacementClicked);

        CreateLiquidGlassButton("BtnReset", placementBarPanel.transform, "Reset",
            new Vector2(230f, -80f), new Vector2(120f, 48f), 19f,
            tintStrength: 0.08f, tintColor: new Color(0.65f, 0.88f, 1f, 1f),
            onClick: OnResetPlacementTransformClicked);

        CreateLiquidGlassButton("BtnCancel", placementBarPanel.transform, "Batal",
            new Vector2(368f, -80f), new Vector2(138f, 48f), 19f,
            tintStrength: 0.22f, tintColor: new Color(1f, 0.36f, 0.40f, 1f),
            onClick: OnCancelPlacementClicked);

        placementBarPanel.SetActive(false);

        // 3. Edit Mode 2-Option Liquid Glass Popup (Mode Placement & Delete +80% Coin)
        editActionPopup = CreateLiquidGlassPanel("CoralEditActionPopup", hudCanvas.transform,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 12f), new Vector2(440f, 268f),
            LiquidGlassUI.GlassPreset.DarkGlass, autoPill: false, raycastTarget: true,
            cornerRadius: 38f);

        popupTitleText = CreateGlassLabel("PopupCoralName", editActionPopup.transform,
            "Coral", 25f, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.98f), FontStyles.Bold);
        SetTopAnchoredRect(popupTitleText.rectTransform, 28f, -22f, 384f, 36f);

        TextMeshProUGUI subText = CreateGlassLabel("PopupSubtitle", editActionPopup.transform,
            "Pilih aksi untuk koral ini", 16f, TextAlignmentOptions.Center, new Color(0.84f, 0.94f, 1f, 0.92f), FontStyles.Normal);
        SetTopAnchoredRect(subText.rectTransform, 28f, -60f, 384f, 24f);

        CreateLiquidGlassButton("BtnPopupPlacement", editActionPopup.transform, "Mode Placement",
            new Vector2(42f, -104f), new Vector2(356f, 56f), 20f,
            tintStrength: 0.20f, tintColor: new Color(0.32f, 0.86f, 1f, 1f),
            onClick: OnPopupPlacementClicked);

        UnityEngine.UI.Button popupDeleteBtn = CreateLiquidGlassButton("BtnPopupDelete", editActionPopup.transform, "Delete  (+80% Coin)",
            new Vector2(42f, -178f), new Vector2(356f, 56f), 20f,
            tintStrength: 0.28f, tintColor: new Color(1f, 0.30f, 0.36f, 1f),
            onClick: OnPopupDeleteClicked);
        popupDeleteBtnLabel = popupDeleteBtn.GetComponentInChildren<TextMeshProUGUI>();

        CreateLiquidGlassButton("BtnPopupClose", editActionPopup.transform, "X",
            new Vector2(382f, -16f), new Vector2(42f, 42f), 18f,
            tintStrength: 0.0f, tintColor: Color.white,
            onClick: OnPopupCloseClicked);

        editActionPopup.SetActive(false);
    }

    private void SetPlacementHint(string message, bool isWarning)
    {
        if (placementHintText == null) return;
        placementHintText.text = message;
        placementHintText.color = isWarning
            ? new Color(1f, 0.78f, 0.48f, 1f)
            : new Color(0.84f, 0.96f, 1f, 0.95f);
    }

    // ───────────────────────────── Liquid Glass uGUI Helper Builders ─────────────────────────────

    private GameObject CreateLiquidGlassPanel(string name, Transform parent,
        Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 anchoredPos, Vector2 sizeDelta,
        LiquidGlassUI.GlassPreset preset, bool autoPill, bool raycastTarget,
        float cornerRadius = 36f, float tintStrength = 0f, Color? tintColor = null)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;

        UnityEngine.UI.Image img = go.GetComponent<UnityEngine.UI.Image>();
        img.sprite = null;
        img.type = UnityEngine.UI.Image.Type.Simple;
        img.color = Color.white;
        img.raycastTarget = raycastTarget;

        LiquidGlassUI glass = go.AddComponent<LiquidGlassUI>();
        if (editButtonGlass != null)
        {
            glass.CopyOpticalSettingsFrom(editButtonGlass);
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
        glass.buttonInteraction = false;
        glass.SyncMaterialProperties();

        return go;
    }

    private UnityEngine.UI.Button CreateLiquidGlassButton(string name, Transform parent, string labelText,
        Vector2 topLeftPos, Vector2 size, float fontSize,
        float tintStrength, Color tintColor,
        UnityEngine.Events.UnityAction onClick)
    {
        GameObject btnGo = CreateLiquidGlassPanel(name, parent,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            topLeftPos, size,
            LiquidGlassUI.GlassPreset.FrostedGlass, autoPill: true, raycastTarget: true,
            tintStrength: tintStrength, tintColor: tintColor);

        LiquidGlassUI glass = btnGo.GetComponent<LiquidGlassUI>();
        if (glass != null)
        {
            glass.buttonInteraction = true;
            glass.SyncMaterialProperties();
        }

        UnityEngine.UI.Button btn = btnGo.AddComponent<UnityEngine.UI.Button>();
        btn.targetGraphic = btnGo.GetComponent<UnityEngine.UI.Image>();
        btn.onClick.AddListener(onClick);

        btnGo.AddComponent<UIButtonSound>();

        TextMeshProUGUI lbl = CreateGlassLabel("Label_TMP", btnGo.transform, labelText, fontSize,
            TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.97f), FontStyles.Bold);
        StretchRect(lbl.rectTransform, 12f, 4f);
        return btn;
    }

    private TextMeshProUGUI CreateGlassLabel(string name, Transform parent, string text, float fontSize,
        TextAlignmentOptions alignment, Color color, FontStyles style)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (sharedFont != null) tmp.font = sharedFont;
        if (sharedFontMaterial != null) tmp.fontSharedMaterial = sharedFontMaterial;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        return tmp;
    }

    private static void SetTopAnchoredRect(RectTransform rt, float leftX, float topY, float width, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(leftX, topY);
        rt.sizeDelta = new Vector2(width, height);
    }

    private static void StretchRect(RectTransform rt, float padX, float padY)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(padX, padY);
        rt.offsetMax = new Vector2(-padX, -padY);
    }

    private static float NormalizeSignedAngle360(float angle)
    {
        angle %= 360f;
        if (angle > 180f) angle -= 360f;
        if (angle < -180f) angle += 360f;
        return angle;
    }
}
