using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using TMPro;

/// <summary>
/// Ensures IndieFlower SDF TMP_FontAsset exists next to IndieFlower.ttf and configures
/// TMP_Settings default font asset so all Editor & Runtime scenes share Indie Flower.
/// </summary>
[InitializeOnLoad]
public static class IndieFlowerEditorSync
{
    static IndieFlowerEditorSync()
    {
        EditorApplication.delayCall += EnsureIndieFlowerFontAsset;
    }

    [MenuItem("Tools/UI/Sync IndieFlower Global Font")]
    public static void EnsureIndieFlowerFontAsset()
    {
        Font ttf = Resources.Load<Font>("Fonts/IndieFlower");
        if (ttf == null) return;

        string ttfPath = AssetDatabase.GetAssetPath(ttf);
        if (string.IsNullOrEmpty(ttfPath)) return;

        string dir = Path.GetDirectoryName(ttfPath)?.Replace('\\', '/');
        string sdfPath = $"{dir}/IndieFlower SDF.asset";

        TMP_FontAsset sdf = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(sdfPath);
        if (sdf == null)
        {
            sdf = TMP_FontAsset.CreateFontAsset(
                ttf,
                48,
                6,
                GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                true);

            if (sdf != null)
            {
                sdf.name = "IndieFlower SDF";
                TMP_FontAsset prevDefault = TMP_Settings.defaultFontAsset;
                if (prevDefault != null && prevDefault != sdf)
                {
                    sdf.fallbackFontAssetTable = new List<TMP_FontAsset> { prevDefault };
                }
                AssetDatabase.CreateAsset(sdf, sdfPath);
                if (sdf.material != null)
                {
                    AssetDatabase.AddObjectToAsset(sdf.material, sdf);
                }
                if (sdf.atlasTexture != null)
                {
                    AssetDatabase.AddObjectToAsset(sdf.atlasTexture, sdf);
                }
                AssetDatabase.SaveAssets();
            }
        }
    }
}
