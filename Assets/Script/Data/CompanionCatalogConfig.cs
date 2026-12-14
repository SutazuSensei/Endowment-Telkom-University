using System;
using System.Collections.Generic;
using UnityEngine;

public enum CompanionBehaviorType
{
    SingleSwimmer = 0,
    DrifterBobber = 1,
    RiggedSchool = 2,
    ParticleSchool = 3
}

[Serializable]
public class CompanionCatalogItem
{
    public string companionId;
    public string displayName;
    public int price;
    public GameObject prefab;
    public CompanionBehaviorType behaviorType = CompanionBehaviorType.SingleSwimmer;
    [Tooltip("Desired world span in meters inside the Aquarium (for ParticleSchool, calibrated mesh particle startSize).")]
    public float targetWorldSize = 0.5f;
    [Tooltip("Local Y rotation offset in degrees so the creature's head faces +Z forward when swimming.")]
    public float modelYawOffsetDeg = 0f;
    [Tooltip("Optional embedded schooling AnimationClip (used by BlueTangs and YellowTangs schools).")]
    public AnimationClip schoolingAnimationClip;
}

/// <summary>
/// Catalog of purchasable Companion marine creatures & schooling fish for the Personal Aquarium.
/// Loaded from Resources/CompanionCatalogConfig.asset.
/// </summary>
[CreateAssetMenu(fileName = "CompanionCatalogConfig", menuName = "Endowment/Companion Catalog Config")]
public class CompanionCatalogConfig : ScriptableObject
{
    private const string RESOURCE_PATH = "CompanionCatalogConfig";
    private static CompanionCatalogConfig instance;

    public static CompanionCatalogConfig Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<CompanionCatalogConfig>(RESOURCE_PATH);
            }
            return instance;
        }
    }

    public List<CompanionCatalogItem> items = new List<CompanionCatalogItem>();

    public CompanionCatalogItem FindById(string companionId)
    {
        if (string.IsNullOrEmpty(companionId) || items == null) return null;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null && string.Equals(items[i].companionId, companionId, StringComparison.OrdinalIgnoreCase))
            {
                return items[i];
            }
        }
        return null;
    }
}
