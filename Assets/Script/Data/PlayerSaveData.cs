using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class PlacedCoralSaveData
{
    public string instanceId;
    public string coralId;
    public int purchasePrice;
    public Vector3 position;
    public Quaternion rotation;
    public Vector3 scale;
}

/// <summary>
/// Serializable container for persistent player data stored in PlayerPrefs.
/// Used both as local cache when online and as primary persistence when running in Offline Mode.
/// </summary>
[System.Serializable]
public class PlayerSaveData
{
    public string donorId;
    public int points;
    public string tier;
    public string colorVariant;
    public string selectedAccessoryId;
    public string selectedAuraId;
    public List<string> ownedAccessoryIds;
    public List<string> ownedAuraIds;
    public List<string> ownedCompanionIds;
    public List<PlacedCoralSaveData> placedCorals;
}
