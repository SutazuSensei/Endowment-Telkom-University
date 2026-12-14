using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class AuraCatalogItem
{
    public string auraId;
    public string displayName;
    public int price;
    public GameObject prefab;
    public Color accentColor = Color.cyan;
    [Tooltip("Uniform world-scale factor relative to the fish's 3D body extent.")]
    public float fishRelativeScale = 0.55f;
}

/// <summary>
/// Catalog of purchasable Hovl Studio 3D Auras that can be equipped on the player's fish.
/// Loaded from Resources/AuraCatalogConfig.asset.
/// </summary>
[CreateAssetMenu(fileName = "AuraCatalogConfig", menuName = "Endowment/Aura Catalog Config")]
public class AuraCatalogConfig : ScriptableObject
{
    public const string DEFAULT_AURA_ID = "default";
    private const string RESOURCE_PATH = "AuraCatalogConfig";
    private static AuraCatalogConfig instance;

    public static AuraCatalogConfig Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<AuraCatalogConfig>(RESOURCE_PATH);
            }
            return instance;
        }
    }

    public List<AuraCatalogItem> items = new List<AuraCatalogItem>();

    public AuraCatalogItem FindById(string auraId)
    {
        if (string.IsNullOrEmpty(auraId) ||
            string.Equals(auraId, DEFAULT_AURA_ID, StringComparison.OrdinalIgnoreCase) ||
            items == null)
        {
            return null;
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null && string.Equals(items[i].auraId, auraId, StringComparison.OrdinalIgnoreCase))
            {
                return items[i];
            }
        }
        return null;
    }
}
