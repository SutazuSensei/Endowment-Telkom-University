using System;
using System.Collections.Generic;
using UnityEngine;
using Endowment.Network;

/// <summary>
/// Result of a purchase attempt.
/// </summary>
public enum PurchaseResult
{
    Success,
    InsufficientPoints,
    AlreadyOwned,
    NotFound,
    ServerError
}

/// <summary>
/// Single source of truth for all player data: points, fish customization, accessories, auras, environment items, and companions.
/// Operates in Hybrid Online/Offline mode:
/// - Online: Syncs with BackendApiClient (/api/v1/me/*) and caches locally in PlayerPrefs.
/// - Offline: Seamlessly reads/writes to PlayerPrefs using OfflineDummyData defaults with zero errors.
/// </summary>
public static class PlayerDataRepository
{
    public static event Action<int> OnPointsUpdated;
    public static event Action OnInventoryUpdated;

    private const string SAVE_KEY = "player_save_data";
    public const int MAX_COMPANION_COUNT = 99;

    private static bool initialized = false;

    private static string activeDonorId = "";
    private static int points;
    private static int pendingPointSyncCount = 0;
    private static FishData playerFish;
    private static List<AccessoryData> accessoryCatalog;
    private static List<string> ownedAuraIds = new List<string>();
    private static List<string> ownedCompanionIds = new List<string>();
    private static List<PlacedCoralSaveData> placedCorals = new List<PlacedCoralSaveData>();

    private static void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        BuildAccessoryCatalog();

        playerFish = new FishData
        {
            fishId = "player_fish_01",
            species = "Clownfish",
            tier = OfflineDummyData.DEFAULT_PLAYER_TIER,
            colorVariant = OfflineDummyData.DEFAULT_PLAYER_COLOR,
            selectedAccessoryId = null,
            selectedAuraId = AuraCatalogConfig.DEFAULT_AURA_ID
        };

        LoadSavedState();
    }

    private static void BuildAccessoryCatalog()
    {
        accessoryCatalog = new List<AccessoryData>
        {
            // Hat (4)
            new AccessoryData { accessoryId = "hat_bigtop",  displayName = "Big Top Hat",   price = 10000, category = "topi",     isOwned = false },
            new AccessoryData { accessoryId = "hat_cowboy",  displayName = "Cowboy Honour", price = 8000,  category = "topi",     isOwned = false },
            new AccessoryData { accessoryId = "hat_sailor",  displayName = "Sailor Hat",    price = 7000,  category = "topi",     isOwned = false },
            new AccessoryData { accessoryId = "hat_unicorn", displayName = "Unicorn Hat",   price = 15000, category = "topi",     isOwned = false },

            // Glasses (3)
            new AccessoryData { accessoryId = "glasses_fancy",    displayName = "Fancy Glasses", price = 6000,  category = "kacamata", isOwned = false },
            new AccessoryData { accessoryId = "glasses_redsand",  displayName = "Evil Glasses",  price = 9000,  category = "kacamata", isOwned = false },
            new AccessoryData { accessoryId = "glasses_starfish", displayName = "Starfish Eye",  price = 12000, category = "kacamata", isOwned = false }
        };
    }

    private static void LoadSavedState()
    {
        if (!PlayerPrefs.HasKey(SAVE_KEY))
        {
            activeDonorId = "";
            points = OfflineDummyData.DEFAULT_STARTING_POINTS;
            ownedAuraIds = new List<string>();
            ownedCompanionIds = new List<string>();
            placedCorals = new List<PlacedCoralSaveData>();
            return;
        }

        try
        {
            string json = PlayerPrefs.GetString(SAVE_KEY);
            PlayerSaveData save = JsonUtility.FromJson<PlayerSaveData>(json);

            if (save != null)
            {
                activeDonorId = save.donorId ?? "";
                points = Mathf.Max(0, save.points);
                playerFish.tier = !string.IsNullOrEmpty(save.tier) ? save.tier : OfflineDummyData.DEFAULT_PLAYER_TIER;
                playerFish.colorVariant = !string.IsNullOrEmpty(save.colorVariant) ? save.colorVariant : OfflineDummyData.DEFAULT_PLAYER_COLOR;
                playerFish.selectedAccessoryId = save.selectedAccessoryId;
                playerFish.selectedAuraId = !string.IsNullOrEmpty(save.selectedAuraId)
                    ? save.selectedAuraId
                    : AuraCatalogConfig.DEFAULT_AURA_ID;

                if (save.ownedAccessoryIds != null)
                {
                    foreach (var acc in accessoryCatalog)
                    {
                        acc.isOwned = save.ownedAccessoryIds.Contains(acc.accessoryId);
                    }
                }

                ownedAuraIds = save.ownedAuraIds != null
                    ? new List<string>(save.ownedAuraIds)
                    : new List<string>();

                ownedCompanionIds = save.ownedCompanionIds != null
                    ? new List<string>(save.ownedCompanionIds)
                    : new List<string>();

                placedCorals = save.placedCorals != null
                    ? new List<PlacedCoralSaveData>(save.placedCorals)
                    : new List<PlacedCoralSaveData>();

                SanitizeSelectedAccessoryIfUnowned(syncToServer: false);
                SanitizeSelectedAuraIfUnowned();
            }
            else
            {
                activeDonorId = "";
                points = OfflineDummyData.DEFAULT_STARTING_POINTS;
                playerFish.selectedAccessoryId = null;
                playerFish.selectedAuraId = AuraCatalogConfig.DEFAULT_AURA_ID;
            }
        }
        catch (Exception)
        {
            activeDonorId = "";
            points = OfflineDummyData.DEFAULT_STARTING_POINTS;
            playerFish.selectedAccessoryId = null;
            playerFish.selectedAuraId = AuraCatalogConfig.DEFAULT_AURA_ID;
        }
    }

    private static void Save()
    {
        var save = new PlayerSaveData
        {
            donorId = activeDonorId,
            points = points,
            tier = playerFish.tier,
            colorVariant = playerFish.colorVariant,
            selectedAccessoryId = playerFish.selectedAccessoryId,
            selectedAuraId = !string.IsNullOrEmpty(playerFish.selectedAuraId)
                ? playerFish.selectedAuraId
                : AuraCatalogConfig.DEFAULT_AURA_ID,
            ownedAccessoryIds = new List<string>(),
            ownedAuraIds = ownedAuraIds != null ? new List<string>(ownedAuraIds) : new List<string>(),
            ownedCompanionIds = ownedCompanionIds != null ? new List<string>(ownedCompanionIds) : new List<string>(),
            placedCorals = placedCorals != null ? new List<PlacedCoralSaveData>(placedCorals) : new List<PlacedCoralSaveData>()
        };

        foreach (var acc in accessoryCatalog)
        {
            if (acc.isOwned)
            {
                save.ownedAccessoryIds.Add(acc.accessoryId);
            }
        }

        string json = JsonUtility.ToJson(save);
        PlayerPrefs.SetString(SAVE_KEY, json);
        PlayerPrefs.Save();
    }

    public static int GetPoints()
    {
        EnsureInitialized();
        return points;
    }

    public static void AddPoints(int amount)
    {
        EnsureInitialized();
        points = Mathf.Max(0, points + amount);
        Save();
        OnPointsUpdated?.Invoke(points);

        if (amount != 0 && BackendApiClient.Instance.HasBearerToken)
        {
            pendingPointSyncCount++;
            BackendApiClient.Instance.AddInventoryPointsDelta(amount, (inv, err) =>
            {
                pendingPointSyncCount = Mathf.Max(0, pendingPointSyncCount - 1);
                if (inv != null)
                {
                    if (pendingPointSyncCount == 0)
                    {
                        points = Mathf.Max(0, inv.points);
                        Save();
                        OnPointsUpdated?.Invoke(points);
                    }
                }
                else if (err != null && err.code != "NETWORK_UNREACHABLE")
                {
                    Debug.LogWarning($"[PlayerDataRepository] Gagal simpan poin ke server ({err.code}): {err.message}");
                }
            });
        }
    }

    public static void SetPoints(int amount)
    {
        EnsureInitialized();
        points = Mathf.Max(0, amount);
        Save();
        OnPointsUpdated?.Invoke(points);

        if (BackendApiClient.Instance.HasBearerToken)
        {
            pendingPointSyncCount++;
            BackendApiClient.Instance.SetInventoryPoints(points, (inv, err) =>
            {
                pendingPointSyncCount = Mathf.Max(0, pendingPointSyncCount - 1);
                if (inv != null)
                {
                    if (pendingPointSyncCount == 0)
                    {
                        points = Mathf.Max(0, inv.points);
                        Save();
                        OnPointsUpdated?.Invoke(points);
                    }
                }
                else if (err != null && err.code != "NETWORK_UNREACHABLE")
                {
                    Debug.LogWarning($"[PlayerDataRepository] Gagal set poin ke server ({err.code}): {err.message}");
                }
            });
        }
    }

    public static FishData GetPlayerFish()
    {
        EnsureInitialized();
        return playerFish;
    }

    /// <summary>
    /// Applies donor identity and tier right after /api/v1/auth/nik succeeds.
    /// Resets cached donor state if switching to a different donor NIK.
    /// </summary>
    public static void ApplyLoginProfile(DonorProfileDTO donor)
    {
        EnsureInitialized();
        if (donor == null) return;

        string incomingId = donor.EffectiveId ?? "";
        if (!string.IsNullOrEmpty(incomingId) &&
            !string.Equals(activeDonorId, incomingId, StringComparison.OrdinalIgnoreCase))
        {
            activeDonorId = incomingId;
            points = 0;
            playerFish.fishId = "";
            playerFish.colorVariant = OfflineDummyData.DEFAULT_PLAYER_COLOR;
            playerFish.selectedAccessoryId = null;
            playerFish.selectedAuraId = AuraCatalogConfig.DEFAULT_AURA_ID;
            ownedAuraIds.Clear();
            ownedCompanionIds.Clear();
            placedCorals.Clear();
            foreach (var acc in accessoryCatalog)
            {
                acc.isOwned = false;
            }
        }

        if (!string.IsNullOrEmpty(donor.tierCode))
        {
            playerFish.tier = BackendContractMapper.ToClientTier(donor.tierCode);
        }

        Save();
    }

    /// <summary>
    /// Synchronizes local playerFish and inventory state from GET /api/v1/me/aquarium and GET /api/v1/me/inventory.
    /// Automatically falls back to local PlayerPrefs state when server is offline.
    /// </summary>
    public static void SyncFromBackend(Action onSynced = null, bool syncInventoryPoints = false)
    {
        EnsureInitialized();

        if (!BackendApiClient.Instance.HasBearerToken)
        {
            onSynced?.Invoke();
            return;
        }

        string sessionDonorId = BackendApiClient.Instance.DonorExternalId;
        bool donorChanged = !string.IsNullOrEmpty(sessionDonorId) &&
                            !BackendApiClient.Instance.IsGuest &&
                            !string.Equals(activeDonorId, sessionDonorId, StringComparison.OrdinalIgnoreCase);

        if (donorChanged)
        {
            activeDonorId = sessionDonorId;
            points = 0;
            ownedAuraIds.Clear();
            ownedCompanionIds.Clear();
            placedCorals.Clear();
            playerFish.selectedAuraId = AuraCatalogConfig.DEFAULT_AURA_ID;
            foreach (var acc in accessoryCatalog)
            {
                acc.isOwned = false;
            }
        }

        int pendingRequests = 2;
        bool inventorySynced = false;

        void CompleteOne()
        {
            pendingRequests--;
            if (pendingRequests <= 0)
            {
                if (inventorySynced)
                {
                    SanitizeSelectedAccessoryIfUnowned(syncToServer: true);
                }
                SanitizeSelectedAuraIfUnowned();
                Save();
                OnInventoryUpdated?.Invoke();
                onSynced?.Invoke();
            }
        }

        BackendApiClient.Instance.GetPersonalAquarium((aquarium, error) =>
        {
            if (aquarium != null && aquarium.fish != null && aquarium.fish.Count > 0)
            {
                PersonalFishDTO remoteFish = aquarium.fish.Find(f => f.state != null && f.state.isActive)
                                             ?? aquarium.fish[0];

                if (remoteFish != null)
                {
                    playerFish.fishId = remoteFish.id;
                    if (!string.IsNullOrEmpty(remoteFish.speciesCode))
                        playerFish.species = remoteFish.speciesCode;
                    if (!string.IsNullOrEmpty(remoteFish.tierCode))
                        playerFish.tier = BackendContractMapper.ToClientTier(remoteFish.tierCode);

                    if (remoteFish.appearance != null)
                    {
                        if (!string.IsNullOrEmpty(remoteFish.appearance.colorCode))
                            playerFish.colorVariant = BackendContractMapper.ToClientColorVariant(remoteFish.appearance.colorCode);

                        playerFish.selectedAccessoryId = BackendContractMapper.ToClientAccessoryId(remoteFish.appearance.accessoryCode);
                    }
                }
            }

            CompleteOne();
        });

        BackendApiClient.Instance.GetMyInventory((inventory, error) =>
        {
            if (inventory != null)
            {
                inventorySynced = true;
                if (pendingPointSyncCount == 0)
                {
                    points = Mathf.Max(0, inventory.points);
                }

                ApplyOwnedAccessoriesFromServer(inventory.ownedAccessories, replaceExisting: true);
                OnPointsUpdated?.Invoke(points);
            }

            CompleteOne();
        });
    }

    private static void ApplyOwnedAccessoriesFromServer(List<string> rawIds, bool replaceExisting)
    {
        if (rawIds == null) return;

        if (replaceExisting)
        {
            foreach (var acc in accessoryCatalog)
            {
                acc.isOwned = false;
            }
        }

        foreach (string rawId in rawIds)
        {
            if (string.IsNullOrEmpty(rawId)) continue;
            string normalizedId = BackendContractMapper.ToClientAccessoryId(rawId);
            AccessoryData match = FindAccessoryInternal(normalizedId) ?? FindAccessoryInternal(rawId);
            if (match != null)
            {
                match.isOwned = true;
            }
        }
    }

    /// <summary>
    /// Applies personal aquarium data received during login so playerFish is immediately up-to-date.
    /// </summary>
    public static void ApplyLoginAquariumData(PersonalAquariumDataDTO aquarium)
    {
        EnsureInitialized();
        if (aquarium == null || aquarium.fish == null || aquarium.fish.Count == 0) return;

        PersonalFishDTO active = aquarium.fish.Find(f => f.state != null && f.state.isActive)
                                 ?? aquarium.fish[0];

        if (active != null)
        {
            playerFish.fishId = active.id;
            if (!string.IsNullOrEmpty(active.speciesCode))
                playerFish.species = active.speciesCode;
            if (!string.IsNullOrEmpty(active.tierCode))
                playerFish.tier = BackendContractMapper.ToClientTier(active.tierCode);

            if (active.appearance != null)
            {
                if (!string.IsNullOrEmpty(active.appearance.colorCode))
                    playerFish.colorVariant = BackendContractMapper.ToClientColorVariant(active.appearance.colorCode);

                playerFish.selectedAccessoryId = BackendContractMapper.ToClientAccessoryId(active.appearance.accessoryCode);
            }

            Save();
        }
    }

    public static void SaveFishColor(string colorVariant)
    {
        EnsureInitialized();
        playerFish.colorVariant = colorVariant;
        Save();

        BackendApiClient.Instance.UpdateFishAppearance(
            playerFish.fishId,
            playerFish.colorVariant,
            playerFish.selectedAccessoryId,
            (updatedFish, err) =>
            {
                if (err != null && err.code != "NETWORK_UNREACHABLE")
                {
                    Debug.LogWarning($"[PlayerDataRepository] Gagal simpan warna ke server ({err.code}): {err.message}");
                }
            });
    }

    public static bool IsAccessoryOwned(string accessoryId)
    {
        EnsureInitialized();
        if (string.IsNullOrEmpty(accessoryId)) return true;

        string trimmed = accessoryId.Trim();
        if (string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase)) return true;

        string normalizedId = BackendContractMapper.ToClientAccessoryId(trimmed);
        AccessoryData acc = FindAccessory(normalizedId) ?? FindAccessory(trimmed);
        return acc != null && acc.isOwned;
    }

    private static void SanitizeSelectedAccessoryIfUnowned(bool syncToServer)
    {
        if (playerFish == null || string.IsNullOrEmpty(playerFish.selectedAccessoryId)) return;
        if (string.Equals(playerFish.selectedAccessoryId, "none", StringComparison.OrdinalIgnoreCase))
        {
            playerFish.selectedAccessoryId = null;
            return;
        }

        string normalizedId = BackendContractMapper.ToClientAccessoryId(playerFish.selectedAccessoryId);
        AccessoryData acc = FindAccessoryInternal(normalizedId) ?? FindAccessoryInternal(playerFish.selectedAccessoryId);
        if (acc == null || !acc.isOwned)
        {
            playerFish.selectedAccessoryId = null;
            if (syncToServer && BackendApiClient.Instance.HasBearerToken && !string.IsNullOrEmpty(playerFish.fishId))
            {
                BackendApiClient.Instance.UpdateFishAppearance(
                    playerFish.fishId,
                    playerFish.colorVariant,
                    null,
                    null);
            }
        }
    }

    public static void SaveSelectedAccessory(string accessoryId)
    {
        EnsureInitialized();

        if (!IsAccessoryOwned(accessoryId))
        {
            Debug.LogWarning($"[PlayerDataRepository] Aksesoris '{accessoryId}' belum dibeli di Store dan tidak bisa dipakai.");
            return;
        }

        string cleanId = (!string.IsNullOrEmpty(accessoryId) && !string.Equals(accessoryId.Trim(), "none", StringComparison.OrdinalIgnoreCase))
            ? accessoryId.Trim()
            : null;

        playerFish.selectedAccessoryId = cleanId;
        Save();
        OnInventoryUpdated?.Invoke();

        BackendApiClient.Instance.UpdateFishAppearance(
            playerFish.fishId,
            playerFish.colorVariant,
            playerFish.selectedAccessoryId,
            (updatedFish, err) =>
            {
                if (err != null && err.code != "NETWORK_UNREACHABLE")
                {
                    Debug.LogWarning($"[PlayerDataRepository] Gagal simpan aksesoris ke server ({err.code}): {err.message}");
                }
            });
    }

    public static void SimulateDonation(string tier, Action onComplete = null)
    {
        EnsureInitialized();
        playerFish.tier = tier;
        Save();

        string preservedColor = playerFish.colorVariant;
        string preservedAccessory = playerFish.selectedAccessoryId;

        BackendApiClient.Instance.SimulateTierDonation(tier, (success, result) =>
        {
            if (success)
            {
                SyncFromBackend(() =>
                {
                    BackendApiClient.Instance.UpdateFishAppearance(
                        playerFish.fishId,
                        preservedColor,
                        preservedAccessory,
                        (updatedFish, err) =>
                        {
                            onComplete?.Invoke();
                        });
                });
            }
            else
            {
                onComplete?.Invoke();
            }
        });
    }

    public static List<AccessoryData> GetAccessories()
    {
        EnsureInitialized();
        return accessoryCatalog;
    }

    public static AccessoryData FindAccessory(string accessoryId)
    {
        EnsureInitialized();
        return FindAccessoryInternal(accessoryId);
    }

    private static AccessoryData FindAccessoryInternal(string accessoryId)
    {
        if (string.IsNullOrEmpty(accessoryId) || accessoryCatalog == null) return null;
        foreach (var acc in accessoryCatalog)
        {
            if (string.Equals(acc.accessoryId, accessoryId, StringComparison.OrdinalIgnoreCase))
            {
                return acc;
            }
        }
        return null;
    }

    public static PurchaseResult PurchaseAccessory(string accessoryId)
    {
        EnsureInitialized();

        AccessoryData acc = FindAccessory(accessoryId);
        if (acc == null) return PurchaseResult.NotFound;
        if (acc.isOwned) return PurchaseResult.AlreadyOwned;
        if (points < acc.price) return PurchaseResult.InsufficientPoints;

        points -= acc.price;
        acc.isOwned = true;
        Save();
        OnPointsUpdated?.Invoke(points);
        OnInventoryUpdated?.Invoke();

        return PurchaseResult.Success;
    }

    /// <summary>
    /// Purchases an accessory via POST /api/v1/me/inventory/purchase when online & authenticated,
    /// falling back to local offline purchase when server is unreachable or in Guest mode.
    /// </summary>
    public static void PurchaseAccessoryAsync(string accessoryId, Action<PurchaseResult, string> onComplete)
    {
        EnsureInitialized();

        AccessoryData acc = FindAccessory(accessoryId);
        if (acc == null)
        {
            onComplete?.Invoke(PurchaseResult.NotFound, "Aksesoris tidak ditemukan.");
            return;
        }
        if (acc.isOwned)
        {
            onComplete?.Invoke(PurchaseResult.AlreadyOwned, "Aksesoris ini sudah kamu miliki!");
            return;
        }
        if (points < acc.price)
        {
            onComplete?.Invoke(PurchaseResult.InsufficientPoints, "Points tidak cukup!");
            return;
        }

        if (!BackendApiClient.Instance.HasBearerToken)
        {
            PurchaseResult offlineRes = PurchaseAccessory(accessoryId);
            onComplete?.Invoke(offlineRes, null);
            return;
        }

        BackendApiClient.Instance.PurchaseInventoryAccessory(acc.accessoryId, acc.price, (inv, err, statusCode) =>
        {
            if (inv != null)
            {
                points = Mathf.Max(0, inv.points);
                ApplyOwnedAccessoriesFromServer(inv.ownedAccessories, replaceExisting: true);
                acc.isOwned = true;
                Save();
                OnPointsUpdated?.Invoke(points);
                OnInventoryUpdated?.Invoke();
                onComplete?.Invoke(PurchaseResult.Success, null);
                return;
            }

            if (err != null && err.code == "NETWORK_UNREACHABLE")
            {
                PurchaseResult fallbackRes = PurchaseAccessory(accessoryId);
                onComplete?.Invoke(fallbackRes, null);
                return;
            }

            if (err != null && err.code == "INSUFFICIENT_POINTS")
            {
                SyncFromBackend(() => onComplete?.Invoke(PurchaseResult.InsufficientPoints, err.message));
                return;
            }

            if (err != null && err.code == "ACCESSORY_ALREADY_OWNED")
            {
                acc.isOwned = true;
                Save();
                onComplete?.Invoke(PurchaseResult.AlreadyOwned, err.message);
                return;
            }

            string errMsg = err != null && !string.IsNullOrEmpty(err.message)
                ? err.message
                : "Pembelian gagal di server.";
            Debug.LogWarning($"[PlayerDataRepository] Purchase gagal ({err?.code}): {errMsg}");
            onComplete?.Invoke(PurchaseResult.ServerError, errMsg);
        });
    }

    public static void ResetAllData()
    {
        PlayerPrefs.DeleteKey(SAVE_KEY);
        PlayerPrefs.Save();
        ownedAuraIds = new List<string>();
        ownedCompanionIds = new List<string>();
        placedCorals = new List<PlacedCoralSaveData>();
        initialized = false;
        EnsureInitialized();
        OnInventoryUpdated?.Invoke();
    }

    // ───────────────────────────── Aura Persistence & Economy ─────────────────────────────

    public static string GetSelectedAuraId()
    {
        EnsureInitialized();
        if (playerFish == null || string.IsNullOrEmpty(playerFish.selectedAuraId))
        {
            return AuraCatalogConfig.DEFAULT_AURA_ID;
        }
        return playerFish.selectedAuraId;
    }

    public static bool IsAuraOwned(string auraId)
    {
        EnsureInitialized();
        if (string.IsNullOrEmpty(auraId) ||
            string.Equals(auraId.Trim(), AuraCatalogConfig.DEFAULT_AURA_ID, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(auraId.Trim(), "none", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (ownedAuraIds == null) return false;
        for (int i = 0; i < ownedAuraIds.Count; i++)
        {
            if (string.Equals(ownedAuraIds[i], auraId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static List<string> GetOwnedAuraIds()
    {
        EnsureInitialized();
        if (ownedAuraIds == null) ownedAuraIds = new List<string>();
        return ownedAuraIds;
    }

    private static void SanitizeSelectedAuraIfUnowned()
    {
        if (playerFish == null) return;
        if (string.IsNullOrEmpty(playerFish.selectedAuraId) ||
            !IsAuraOwned(playerFish.selectedAuraId))
        {
            playerFish.selectedAuraId = AuraCatalogConfig.DEFAULT_AURA_ID;
        }
    }

    public static void SaveSelectedAura(string auraId)
    {
        EnsureInitialized();
        string normalized = string.IsNullOrEmpty(auraId) ? AuraCatalogConfig.DEFAULT_AURA_ID : auraId.Trim();
        if (!IsAuraOwned(normalized))
        {
            Debug.LogWarning($"[PlayerDataRepository] Aura '{normalized}' belum dibeli di Store dan tidak bisa dipakai.");
            return;
        }

        playerFish.selectedAuraId = string.Equals(normalized, AuraCatalogConfig.DEFAULT_AURA_ID, StringComparison.OrdinalIgnoreCase)
            ? AuraCatalogConfig.DEFAULT_AURA_ID
            : normalized;

        Save();
        OnInventoryUpdated?.Invoke();
    }

    public static PurchaseResult PurchaseAura(string auraId, out AuraCatalogItem purchasedAura)
    {
        EnsureInitialized();
        purchasedAura = AuraCatalogConfig.Instance != null ? AuraCatalogConfig.Instance.FindById(auraId) : null;
        if (purchasedAura == null) return PurchaseResult.NotFound;
        if (IsAuraOwned(purchasedAura.auraId)) return PurchaseResult.AlreadyOwned;
        if (points < purchasedAura.price) return PurchaseResult.InsufficientPoints;

        if (ownedAuraIds == null) ownedAuraIds = new List<string>();
        ownedAuraIds.Add(purchasedAura.auraId);
        // Automatically equip newly purchased aura onto the player's fish
        playerFish.selectedAuraId = purchasedAura.auraId;

        AddPoints(-purchasedAura.price);
        Save();
        OnInventoryUpdated?.Invoke();
        return PurchaseResult.Success;
    }

    // ───────────────────────────── Companion Persistence & Economy ─────────────────────────────

    public static List<string> GetOwnedCompanionIds()
    {
        EnsureInitialized();
        if (ownedCompanionIds == null) ownedCompanionIds = new List<string>();
        return ownedCompanionIds;
    }

    public static int GetCompanionOwnedCount(string companionId)
    {
        EnsureInitialized();
        if (string.IsNullOrEmpty(companionId) || ownedCompanionIds == null) return 0;
        int count = 0;
        for (int i = 0; i < ownedCompanionIds.Count; i++)
        {
            if (string.Equals(ownedCompanionIds[i], companionId, StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }
        }
        return count;
    }

    public static bool IsCompanionMaxOwned(CompanionCatalogItem item)
    {
        if (item == null) return true;
        return GetCompanionOwnedCount(item.companionId) >= MAX_COMPANION_COUNT;
    }

    public static PurchaseResult PurchaseCompanion(string companionId, out CompanionCatalogItem purchasedCompanion)
    {
        return ApplyCompanionQuantityDelta(companionId, 1, out purchasedCompanion, out _) ;
    }

    public static PurchaseResult ApplyCompanionQuantityDelta(
        string companionId,
        int delta,
        out CompanionCatalogItem item,
        out int coinDelta)
    {
        EnsureInitialized();
        coinDelta = 0;
        item = CompanionCatalogConfig.Instance != null
            ? CompanionCatalogConfig.Instance.FindById(companionId)
            : null;

        if (item == null) return PurchaseResult.NotFound;
        if (ownedCompanionIds == null) ownedCompanionIds = new List<string>();

        int ownedCount = GetCompanionOwnedCount(item.companionId);

        if (delta > 0)
        {
            int allowedAdd = Mathf.Min(delta, MAX_COMPANION_COUNT - ownedCount);
            if (allowedAdd <= 0) return PurchaseResult.AlreadyOwned;

            int totalCost = allowedAdd * item.price;
            if (points < totalCost) return PurchaseResult.InsufficientPoints;

            for (int i = 0; i < allowedAdd; i++)
            {
                ownedCompanionIds.Add(item.companionId);
            }

            AddPoints(-totalCost);
            coinDelta = -totalCost;
            Save();
            OnInventoryUpdated?.Invoke();
            return PurchaseResult.Success;
        }

        if (delta < 0)
        {
            int removeCount = Mathf.Min(ownedCount, -delta);
            if (removeCount <= 0) return PurchaseResult.NotFound;

            int unitRefund = Mathf.Max(0, Mathf.RoundToInt(item.price * 0.8f));
            int totalRefund = removeCount * unitRefund;

            int removed = 0;
            for (int i = ownedCompanionIds.Count - 1; i >= 0 && removed < removeCount; i--)
            {
                if (string.Equals(ownedCompanionIds[i], item.companionId, StringComparison.OrdinalIgnoreCase))
                {
                    ownedCompanionIds.RemoveAt(i);
                    removed++;
                }
            }

            if (totalRefund > 0)
            {
                AddPoints(totalRefund);
            }
            coinDelta = totalRefund;
            Save();
            OnInventoryUpdated?.Invoke();
            return PurchaseResult.Success;
        }

        return PurchaseResult.Success;
    }

    // ───────────────────────────── Placed Environment (Corals/Benthic) Persistence & Economy ─────────────────────────────

    public static List<PlacedCoralSaveData> GetPlacedCorals()
    {
        EnsureInitialized();
        if (placedCorals == null) placedCorals = new List<PlacedCoralSaveData>();
        return placedCorals;
    }

    public static void UpsertPlacedCoral(PlacedCoralSaveData data)
    {
        EnsureInitialized();
        if (data == null || string.IsNullOrEmpty(data.instanceId)) return;
        if (placedCorals == null) placedCorals = new List<PlacedCoralSaveData>();

        for (int i = 0; i < placedCorals.Count; i++)
        {
            if (placedCorals[i] != null && placedCorals[i].instanceId == data.instanceId)
            {
                placedCorals[i] = data;
                Save();
                return;
            }
        }

        placedCorals.Add(data);
        Save();
    }

    public static int RemoveAndRefundPlacedCoral(string instanceId, float refundRatio = 0.8f)
    {
        EnsureInitialized();
        if (placedCorals == null || string.IsNullOrEmpty(instanceId)) return 0;

        for (int i = 0; i < placedCorals.Count; i++)
        {
            var entry = placedCorals[i];
            if (entry != null && entry.instanceId == instanceId)
            {
                int refund = Mathf.Max(0, Mathf.RoundToInt(entry.purchasePrice * refundRatio));
                placedCorals.RemoveAt(i);
                Save();
                if (refund > 0)
                {
                    AddPoints(refund);
                }
                return refund;
            }
        }

        return 0;
    }

    public static PurchaseResult PurchaseCoral(string coralId, out CoralCatalogItem purchasedItem)
    {
        EnsureInitialized();
        purchasedItem = CoralCatalogConfig.Instance != null ? CoralCatalogConfig.Instance.FindById(coralId) : null;
        if (purchasedItem == null) return PurchaseResult.NotFound;
        if (points < purchasedItem.price) return PurchaseResult.InsufficientPoints;

        AddPoints(-purchasedItem.price);
        OnInventoryUpdated?.Invoke();
        return PurchaseResult.Success;
    }
}
