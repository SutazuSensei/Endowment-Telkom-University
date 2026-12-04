using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

/// <summary>
/// Controls the UI in the Collection Scene (3D Architecture).
/// Handles:
/// 1. Displaying the Player's 3D Fish & 3D Accessories in the Showcase view via Fish3DView.
/// 2. Switching fish colors via Color Palette buttons.
/// 3. Equipping 3D Accessories from the player's collection.
/// 4. Navigating back to the Personal Aquarium.
/// </summary>
public class CollectionUIController : MonoBehaviour
{
    [System.Serializable]
    public struct ColorPaletteItem
    {
        [Tooltip("Unique color variant ID (e.g. 'red', 'blue', 'yellow', 'green').")]
        public string colorVariant;

        [Tooltip("UI Button in the palette to select this color.")]
        public Button paletteButton;
    }

    [System.Serializable]
    public struct AccessoryItem
    {
        [Tooltip("Unique accessory ID (e.g. 'hat_bigtop', 'hat_cowboy', 'glasses_fancy').")]
        public string accessoryId;

        [Tooltip("Display name shown in UI.")]
        public string displayName;

        [Tooltip("UI Button in the accessory grid to equip this accessory.")]
        public Button accessoryButton;
    }

    [Header("Showcase 3D & UI References")]
    [Tooltip("The Fish3DView component displaying the 3D showcase fish.")]
    [SerializeField] private Fish3DView showcaseFish3D;

    [Tooltip("Text element displaying fish information (species, tier, current color, etc.).")]
    [SerializeField] private TextMeshProUGUI fishInfoText;

    [Header("Full Custom ColorPicker")]
    [Tooltip("Reference to the full custom ColorPicker.")]
    [SerializeField] private Endowment.UI.ColorPicker colorPicker;

    [Header("Color Palette Configuration (Optional fallback/presets)")]
    [Tooltip("List of UI buttons for selecting color variants.")]
    [SerializeField] private ColorPaletteItem[] colorPalette;

    [Header("Accessory Configuration")]
    [Tooltip("List of available accessories and their matching UI buttons.")]
    [SerializeField] private AccessoryItem[] accessoryItems;

    [Header("Navigation")]
    [Tooltip("Name of the scene to return to when Back button is pressed.")]
    [SerializeField] private string backSceneName = "Aquarium";
    [SerializeField] private Button backButton;

    private static Sprite cachedLockSprite;

    private void OnEnable()
    {
        PlayerDataRepository.OnInventoryUpdated += HandleInventoryUpdated;
    }

    private void OnDisable()
    {
        PlayerDataRepository.OnInventoryUpdated -= HandleInventoryUpdated;
    }

    private void HandleInventoryUpdated()
    {
        if (this != null && isActiveAndEnabled)
        {
            RefreshShowcase();
        }
    }

    private void Start()
    {
        if (showcaseFish3D == null)
        {
            showcaseFish3D = FindFirstObjectByType<Fish3DView>();
        }

        SetupListeners();
        RefreshShowcase();

        PlayerDataRepository.SyncFromBackend(() =>
        {
            if (this != null && isActiveAndEnabled)
            {
                RefreshShowcase();
            }
        });
    }

    private void SetupListeners()
    {
        if (backButton != null)
        {
            backButton.onClick.AddListener(OnBackButtonClicked);
        }

        if (colorPalette != null)
        {
            foreach (var item in colorPalette)
            {
                if (item.paletteButton != null)
                {
                    string variant = item.colorVariant;
                    item.paletteButton.onClick.AddListener(() => SelectColor(variant));
                }
            }
        }

        if (accessoryItems != null)
        {
            foreach (var item in accessoryItems)
            {
                if (item.accessoryButton != null)
                {
                    string accId = item.accessoryId;
                    item.accessoryButton.onClick.AddListener(() => SelectAccessory(accId));
                }
            }
        }
    }

    /// <summary>
    /// Refreshes the 3D Showcase display according to current data in PlayerDataRepository.
    /// </summary>
    public void RefreshShowcase()
    {
        FishData data = PlayerDataRepository.GetPlayerFish();
        if (data == null) return;

        if (showcaseFish3D == null)
        {
            showcaseFish3D = FindFirstObjectByType<Fish3DView>();
        }

        if (showcaseFish3D != null)
        {
            showcaseFish3D.ApplyCustomization(data.tier, data.colorVariant, data.selectedAccessoryId);
        }

        if (colorPicker == null)
        {
            colorPicker = FindFirstObjectByType<Endowment.UI.ColorPicker>();
        }

        if (colorPicker != null && !string.IsNullOrEmpty(data.colorVariant))
        {
            if (colorPicker.CurrentHex != data.colorVariant)
            {
                colorPicker.SetColorFromHex(data.colorVariant, notifySave: false);
            }
        }

        if (fishInfoText != null)
        {
            string accessoryText = string.IsNullOrEmpty(data.selectedAccessoryId) ? "None" : data.selectedAccessoryId;
            string tierLower = !string.IsNullOrEmpty(data.tier) ? data.tier.ToLowerInvariant() : "common";
            string tierColor = "#FFFFFF";
            if (tierLower.Contains("rare") || tierLower.Contains("tier2")) tierColor = "#5CD6FF";
            else if (tierLower.Contains("epic") || tierLower.Contains("tier3")) tierColor = "#D07AFF";
            else if (tierLower.Contains("legendary") || tierLower.Contains("tier4")) tierColor = "#FFD23F";
            fishInfoText.text = $"Species: {data.species} | <color={tierColor}><b>Tier: {data.tier}</b></color>\nColor: {data.colorVariant} | Accessory: {accessoryText}";
        }

        RefreshAccessoryButtonStates(data.selectedAccessoryId);
    }

    private void RefreshAccessoryButtonStates(string equippedAccessoryId)
    {
        if (accessoryItems == null) return;

        string cleanEquipped = string.IsNullOrEmpty(equippedAccessoryId) ? "" : equippedAccessoryId.Trim();

        foreach (var item in accessoryItems)
        {
            if (item.accessoryButton == null) continue;

            string itemId = string.IsNullOrEmpty(item.accessoryId) ? "" : item.accessoryId.Trim();
            bool isNoneOption = string.IsNullOrEmpty(itemId) || string.Equals(itemId, "none", System.StringComparison.OrdinalIgnoreCase);
            bool isOwned = isNoneOption || PlayerDataRepository.IsAccessoryOwned(itemId);
            bool isEquipped = isNoneOption
                ? string.IsNullOrEmpty(cleanEquipped) || string.Equals(cleanEquipped, "none", System.StringComparison.OrdinalIgnoreCase)
                : string.Equals(cleanEquipped, itemId, System.StringComparison.OrdinalIgnoreCase);

            item.accessoryButton.interactable = isOwned;
            item.accessoryButton.transform.localScale = isEquipped ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;

            Image bgImage = item.accessoryButton.GetComponent<Image>();
            if (bgImage != null)
            {
                if (!isOwned)
                    bgImage.color = new Color(0.42f, 0.48f, 0.58f, 0.78f);
                else if (isEquipped)
                    bgImage.color = new Color(0.55f, 1f, 0.86f, 1f);
                else
                    bgImage.color = Color.white;
            }

            Image[] childImages = item.accessoryButton.GetComponentsInChildren<Image>(true);
            foreach (var img in childImages)
            {
                if (img == bgImage || img.gameObject.name == "LockBadge") continue;
                img.color = isOwned ? Color.white : new Color(0.32f, 0.36f, 0.44f, 0.55f);
            }

            UpdateButtonLockBadge(item.accessoryButton.transform, !isOwned);
        }
    }

    private void UpdateButtonLockBadge(Transform buttonRoot, bool locked)
    {
        Transform existing = buttonRoot.Find("LockBadge");
        if (!locked)
        {
            if (existing != null) existing.gameObject.SetActive(false);
            return;
        }

        if (existing == null)
        {
            GameObject badgeObj = new GameObject("LockBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            badgeObj.transform.SetParent(buttonRoot, false);
            RectTransform rt = badgeObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-6f, 6f);
            rt.sizeDelta = new Vector2(30f, 30f);

            Image lockImg = badgeObj.GetComponent<Image>();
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

                // Padlock body (x: 8..23, y: 6..16)
                if (x >= 8 && x <= 23 && y >= 6 && y <= 16)
                {
                    bool keyhole = ((x - 15.5f) * (x - 15.5f) + (y - 12f) * (y - 12f) <= 2.1f * 2.1f)
                                   || (x >= 14 && x <= 17 && y >= 8 && y <= 12);
                    c = keyhole ? hole : white;
                }
                else
                {
                    // Shackle arc centered at (15.5, 16)
                    float dx = x - 15.5f;
                    float dy = y - 16.0f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (y >= 16 && r >= 3.4f && r <= 6.2f)
                    {
                        c = white;
                    }
                }

                tex.SetPixel(x, y, c);
            }
        }

        tex.Apply();
        cachedLockSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return cachedLockSprite;
    }

    public void SelectColor(string colorVariant)
    {
        PlayerDataRepository.SaveFishColor(colorVariant);
        RefreshShowcase();
    }

    public void SelectAccessory(string accessoryId)
    {
        bool isNoneOption = string.IsNullOrEmpty(accessoryId) || string.Equals(accessoryId.Trim(), "none", System.StringComparison.OrdinalIgnoreCase);
        if (!isNoneOption && !PlayerDataRepository.IsAccessoryOwned(accessoryId))
        {
            RefreshShowcase();
            return;
        }

        PlayerDataRepository.SaveSelectedAccessory(accessoryId);
        RefreshShowcase();
    }

    public void UnequipAccessory()
    {
        PlayerDataRepository.SaveSelectedAccessory(null);
        RefreshShowcase();
    }

    public void OnBackButtonClicked()
    {
        if (!string.IsNullOrEmpty(backSceneName))
        {
            SceneManager.LoadScene(backSceneName);
        }
    }
}
