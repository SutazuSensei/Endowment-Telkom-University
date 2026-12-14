using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class CoralCatalogItem
{
    public string coralId;
    public string displayName;
    public int price;
    public GameObject prefab;
    [Tooltip("Optional multiplier on top of the prefab's native localScale (defaults to 1 when <= 0).")]
    public float scaleMultiplier = 1f;

    public float EffectiveScaleMultiplier => scaleMultiplier > 0.001f ? scaleMultiplier : 1f;
}

/// <summary>
/// Catalog of purchasable 3D Environment items (corals, seaweeds, sea urchin, starfishes, oyster)
/// loaded from Resources/CoralCatalogConfig.asset.
/// </summary>
[CreateAssetMenu(fileName = "CoralCatalogConfig", menuName = "Endowment/Coral Catalog Config")]
public class CoralCatalogConfig : ScriptableObject
{
    private const string RESOURCE_PATH = "CoralCatalogConfig";
    private static CoralCatalogConfig instance;

    public static CoralCatalogConfig Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<CoralCatalogConfig>(RESOURCE_PATH);
            }
            return instance;
        }
    }

    public List<CoralCatalogItem> items = new List<CoralCatalogItem>();

    public CoralCatalogItem FindById(string coralId)
    {
        if (string.IsNullOrEmpty(coralId) || items == null) return null;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null && string.Equals(items[i].coralId, coralId, StringComparison.OrdinalIgnoreCase))
            {
                return items[i];
            }
        }
        return null;
    }
}
