using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using TMPro;

/// <summary>
/// Globally applies IndieFlower.ttf across all TextMeshPro and uGUI Text elements
/// in every scene, prefab instance, and runtime-generated UI widget.
/// </summary>
public class GlobalFontManager : MonoBehaviour
{
    private const string FONT_RESOURCE_PATH = "Fonts/IndieFlower";
    private const string SDF_RESOURCE_PATH = "Fonts/IndieFlower SDF";

    private static GlobalFontManager instance;
    private static Font indieTrueTypeFont;
    private static TMP_FontAsset indieTmpFont;
    private static bool fontAssetsInitialized = false;

    public static Font IndieTrueTypeFont
    {
        get
        {
            EnsureFontAssets();
            return indieTrueTypeFont;
        }
    }

    public static TMP_FontAsset IndieTMPFont
    {
        get
        {
            EnsureFontAssets();
            return indieTmpFont;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        EnsureFontAssets();
        if (instance != null) return;

        GameObject go = new GameObject("GlobalFontManager");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GlobalFontManager>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        EnsureFontAssets();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        ApplyGlobalFontsNow();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyGlobalFontsNow();
    }

    private void OnSceneUnloaded(Scene scene)
    {
        ApplyGlobalFontsNow();
    }

    // Periodic 0.25s Update() scene-wide FindObjectsByType sweep removed for WebGL CPU performance.
    // ApplyGlobalFontsNow() runs on OnEnable, sceneLoaded, and sceneUnloaded, and can be called explicitly after dynamic UI creation.

    public static void EnsureFontAssets()
    {
        if (fontAssetsInitialized && indieTmpFont != null) return;

        if (indieTrueTypeFont == null)
        {
            indieTrueTypeFont = Resources.Load<Font>(FONT_RESOURCE_PATH);
        }

        if (indieTmpFont == null)
        {
            indieTmpFont = Resources.Load<TMP_FontAsset>(SDF_RESOURCE_PATH);
        }

        if (indieTmpFont == null && indieTrueTypeFont != null)
        {
            indieTmpFont = TMP_FontAsset.CreateFontAsset(
                indieTrueTypeFont,
                48,
                6,
                GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                true);

            if (indieTmpFont != null)
            {
                indieTmpFont.name = "IndieFlower SDF Runtime";
                DontDestroyOnLoad(indieTmpFont);
            }
        }

        if (indieTmpFont != null)
        {
            TMP_FontAsset prevDefault = TMP_Settings.defaultFontAsset;
            if (prevDefault != null && prevDefault != indieTmpFont)
            {
                if (indieTmpFont.fallbackFontAssetTable == null)
                {
                    indieTmpFont.fallbackFontAssetTable = new List<TMP_FontAsset>();
                }
                if (!indieTmpFont.fallbackFontAssetTable.Contains(prevDefault))
                {
                    indieTmpFont.fallbackFontAssetTable.Add(prevDefault);
                }
            }
        }

        fontAssetsInitialized = indieTmpFont != null || indieTrueTypeFont != null;
    }

    public static void ApplyGlobalFontsNow()
    {
        EnsureFontAssets();
        if (indieTmpFont == null && indieTrueTypeFont == null) return;

        if (indieTmpFont != null)
        {
            TMP_Text[] allTmp = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allTmp.Length; i++)
            {
                TMP_Text t = allTmp[i];
                if (t == null) continue;
                if (!ReferenceEquals(t.font, indieTmpFont))
                {
                    t.font = indieTmpFont;
                }
            }

            TMP_InputField[] allInputs = FindObjectsByType<TMP_InputField>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allInputs.Length; i++)
            {
                TMP_InputField inp = allInputs[i];
                if (inp == null) continue;
                if (!ReferenceEquals(inp.fontAsset, indieTmpFont))
                {
                    inp.fontAsset = indieTmpFont;
                }
            }
        }

        if (indieTrueTypeFont != null)
        {
            UnityEngine.UI.Text[] allUiText = FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allUiText.Length; i++)
            {
                UnityEngine.UI.Text uiTxt = allUiText[i];
                if (uiTxt == null) continue;
                if (!ReferenceEquals(uiTxt.font, indieTrueTypeFont))
                {
                    uiTxt.font = indieTrueTypeFont;
                }
            }
        }
    }
}
