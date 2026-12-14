using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor utility to rebuild or verify Resources/CoralCatalogConfig.asset from Assets/Prefab/Environment/Corals.
/// </summary>
public static class CoralCatalogEditorSync
{
    private const string PrefabsFolder = "Assets/Prefab/Environment/Corals";
    private const string ConfigAssetPath = "Assets/Shader and Settings/Resources/CoralCatalogConfig.asset";

    [MenuItem("Tools/Aquarium/Rebuild Coral Shop Catalog (Random Hundreds)")]
    public static void RebuildCatalogMenu()
    {
        SyncCatalog(randomizePrices: true);
    }

    [MenuItem("Tools/Aquarium/Generate Random Corals in BigAquarium (Preview)")]
    public static void GenerateBigAquariumCoralsInEditor()
    {
        SyncCatalog(randomizePrices: false);
        BigAquariumCoralPopulator populator = Object.FindFirstObjectByType<BigAquariumCoralPopulator>();
        if (populator == null)
        {
            GameObject go = new GameObject("BigAquariumCoralPopulator");
            Undo.RegisterCreatedObjectUndo(go, "Create BigAquariumCoralPopulator");
            populator = go.AddComponent<BigAquariumCoralPopulator>();
        }

        populator.PopulateRandomCorals();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
            UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
    }

    [InitializeOnLoadMethod]
    private static void EnsureCatalogOnEditorLoad()
    {
        EditorApplication.delayCall += () =>
        {
            EnsureCoralTextureAlphaDilation();
            CoralCatalogConfig existing = AssetDatabase.LoadAssetAtPath<CoralCatalogConfig>(ConfigAssetPath);
            if (existing == null || existing.items == null || existing.items.Count == 0)
            {
                SyncCatalog(randomizePrices: false);
            }
        };
    }

    private static void EnsureCoralTextureAlphaDilation()
    {
        const string texDir = "Assets/2D (UI)/Textures/Corals";
        if (!AssetDatabase.IsValidFolder(texDir)) return;

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { texDir });
        foreach (string g in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            if (string.IsNullOrEmpty(path) || !path.EndsWith("_diff.png")) continue;
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null && (!ti.alphaIsTransparency || !ti.mipMapsPreserveCoverage))
            {
                ti.alphaIsTransparency = true;
                ti.mipMapsPreserveCoverage = true;
                ti.alphaTestReferenceValue = 0.68f;
                ti.SaveAndReimport();
            }
        }
    }

    public static void SyncCatalog(bool randomizePrices)
    {
        if (!AssetDatabase.IsValidFolder(PrefabsFolder)) return;

        CoralCatalogConfig config = AssetDatabase.LoadAssetAtPath<CoralCatalogConfig>(ConfigAssetPath);
        bool isNew = false;
        if (config == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Shader and Settings/Resources"))
            {
                AssetDatabase.CreateFolder("Assets/Shader and Settings", "Resources");
            }
            config = ScriptableObject.CreateInstance<CoralCatalogConfig>();
            isNew = true;
        }

        Dictionary<string, int> prevPrices = new Dictionary<string, int>();
        if (!randomizePrices && config.items != null)
        {
            foreach (var it in config.items)
            {
                if (it != null && !string.IsNullOrEmpty(it.coralId) && it.price > 0)
                {
                    prevPrices[it.coralId] = it.price;
                }
            }
        }

        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabsFolder });
        List<CoralCatalogItem> list = new List<CoralCatalogItem>();
        System.Random rng = new System.Random();

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;
            // Only top-level prefabs in Assets/Prefab/Environment/Corals (skip Groups subfolder and CoralRocks)
            if (Path.GetDirectoryName(path)?.Replace('\\', '/') != PrefabsFolder) continue;

            string baseName = Path.GetFileNameWithoutExtension(path);
            if (baseName.ToLowerInvariant().Contains("rock")) continue;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            string coralId = "coral_" + baseName.ToLowerInvariant();
            string disp = baseName == "Seaweed_G"
                ? "Seaweed Green"
                : baseName.Replace("_", " ").Replace("Coral", "Coral ").Replace("  ", " ").Trim();

            int price = prevPrices.TryGetValue(coralId, out int oldPrice)
                ? oldPrice
                : rng.Next(15, 96) * 10;

            list.Add(new CoralCatalogItem
            {
                coralId = coralId,
                displayName = disp,
                price = price,
                prefab = prefab,
                scaleMultiplier = 1f
            });
        }

        // Append benthic marine Environment items (Sea Urchin, Starfish 1 & 2, Oyster)
        (string id, string name, int defaultPrice, string assetPath, float scaleMult)[] extraEnvironment =
        {
            ("env_sea_urchin", "Sea Urchin", 380, "Assets/Prefab/Companion/Sea_urchin_v1_prefab.prefab", 3.2f),
            ("env_starfish_1", "Starfish 1", 320, "Assets/Prefab/Companion/Starfish_v1_prefab.prefab", 1.9f),
            ("env_starfish_2", "Starfish 2", 350, "Assets/Prefab/Companion/Starfish_v2_prefab.prefab", 2.5f),
            ("env_oyster",     "Oyster",     420, "Assets/Prefab/Companion/Oyster_prefab.prefab",     1.6f)
        };

        foreach (var extra in extraEnvironment)
        {
            GameObject extraPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(extra.assetPath);
            if (extraPrefab == null) continue;
            int price = prevPrices.TryGetValue(extra.id, out int oldPrice)
                ? oldPrice
                : (randomizePrices ? rng.Next(15, 96) * 10 : extra.defaultPrice);

            list.Add(new CoralCatalogItem
            {
                coralId = extra.id,
                displayName = extra.name,
                price = price,
                prefab = extraPrefab,
                scaleMultiplier = extra.scaleMult
            });
        }

        config.items = list;
        if (isNew)
        {
            AssetDatabase.CreateAsset(config, ConfigAssetPath);
        }
        else
        {
            EditorUtility.SetDirty(config);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[CoralCatalogEditorSync] Synced {list.Count} corals in {ConfigAssetPath}.");
    }
}
