using System;
using System.Collections.Generic;
using System.IO;
using Endowment.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class LiquidGlassSetupTool
{
    private const string RendererAssetPath = "Assets/Shader and Settings/Settings/URP_WebGL_Renderer.asset";
    private const string OpenScenePath = "Assets/Scene/Open This Scene.unity";
    private const string VolumeProfilePath = "Assets/Shader and Settings/Settings/Underwater_URP_VolumeProfile.asset";
    private const string TestScenePath = "Assets/Scene/LiquidGlassTest.unity";
    private const string AquariumScenePath = "Assets/Scene/Aquarium.unity";

    [MenuItem("Tools/Liquid Glass/3. Run All & Verify")]
    public static void RunAllAndVerify()
    {
        BuildAndVerifyTestScene();
        ApplyLiquidGlassToAquariumAndVerify();
    }

    [MenuItem("Tools/Liquid Glass/1. Build & Verify Test Scene")]
    public static void BuildAndVerifyTestScene()
    {
        Debug.Log("=== [LiquidGlassSetupTool] Phase A: Building & Verifying LiquidGlassTest.unity ===");
        EnsureBackdropFeatureOnRenderer();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Clone3DUnderwaterIntoScene(scene, out Camera mainCam);

        // Add preview 3D fish right behind the glass showcase panels so refraction is unmistakable
        FishVisualConfig cfg = FishVisualConfig.Instance;
        if (cfg != null)
        {
            if (cfg.tier4FishPrefab != null)
            {
                GameObject marlin = UnityEngine.Object.Instantiate(cfg.tier4FishPrefab);
                marlin.name = "DemoFish_Marlin";
                marlin.transform.position = new Vector3(-0.35f, -0.05f, 0.25f);
                marlin.transform.rotation = Quaternion.Euler(-4f, 118f, 0f);
                Transform m = marlin.transform.Find("Model") ?? marlin.transform;
                m.localScale = Vector3.one * (cfg.GetScaleForTier("Legendary") * 0.011f);
            }
            if (cfg.tier2FishPrefab != null)
            {
                GameObject dori = UnityEngine.Object.Instantiate(cfg.tier2FishPrefab);
                dori.name = "DemoFish_Dori";
                dori.transform.position = new Vector3(0.95f, -0.22f, -0.15f);
                dori.transform.rotation = Quaternion.Euler(2f, -105f, 0f);
                Transform m = dori.transform.Find("Model") ?? dori.transform;
                m.localScale = Vector3.one * (cfg.GetScaleForTier("Rare") * 0.011f);
            }
        }

        // Create Showcase Canvas + Master Inspector Playground
        GameObject canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        var playground = canvasGo.AddComponent<LiquidGlassPlayground>();
        playground.LoadPreset(LiquidGlassUI.GlassPreset.RegularGlass);

        TMP_FontAsset font = LoadDefaultSansFont();

        // 1. Top Playground Pill (exact Playground screenshot preset: blur = 0.25)
        var topPill = CreateGlassWidget(canvasGo.transform, "PlaygroundPill", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -72f), new Vector2(300f, 92f), LiquidGlassUI.GlassPreset.PlaygroundDefault);
        CreateLabel(topPill.transform, "Label", "Glass  (Playground 0.25)", font, 21f, FontStyles.Bold);

        // 2. Three ybouane/liquidglass Presets side-by-side: Regular Glass | Frosted Glass | Dark Glass
        var regularCard = CreateGlassWidget(canvasGo.transform, "Preset_RegularGlass", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-410f, 10f), new Vector2(360f, 170f), LiquidGlassUI.GlassPreset.RegularGlass);
        regularCard.floating = true;
        CreateLabel(regularCard.transform, "Title", "Regular Glass\n<size=58%><alpha=#DD>Clear optical lens  •  blur 0.00</size>", font, 28f, FontStyles.Bold);

        var frostedCard = CreateGlassWidget(canvasGo.transform, "Preset_FrostedGlass", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(360f, 170f), LiquidGlassUI.GlassPreset.FrostedGlass);
        frostedCard.floating = true;
        CreateLabel(frostedCard.transform, "Title", "Frosted Glass\n<size=58%><alpha=#DD>Gaussian frost  •  blur 0.50</size>", font, 28f, FontStyles.Bold);

        var darkCard = CreateGlassWidget(canvasGo.transform, "Preset_DarkGlass", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(410f, 10f), new Vector2(360f, 170f), LiquidGlassUI.GlassPreset.DarkGlass);
        darkCard.floating = true;
        CreateLabel(darkCard.transform, "Title", "Dark Glass\n<size=58%><alpha=#DD>blur 0.40  •  brightness -0.30</size>", font, 28f, FontStyles.Bold);

        // 3. Bottom Minimalist Text-Only Pill Dock (Regular Glass active by default)
        string[] dockLabels = { "Feed", "Collection", "Store" };
        float[] dockX = { -196f, 0f, 196f };
        for (int i = 0; i < dockLabels.Length; i++)
        {
            var btnGlass = CreateGlassWidget(canvasGo.transform, $"PillButton_{dockLabels[i]}", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(dockX[i], 76f), new Vector2(174f, 70f), LiquidGlassUI.GlassPreset.RegularGlass);
            btnGlass.buttonInteraction = true;
            btnGlass.gameObject.AddComponent<Button>().targetGraphic = btnGlass.GetComponent<Image>();
            CreateLabel(btnGlass.transform, "Label", dockLabels[i], font, 24f, FontStyles.Bold);
        }

        EnsureEventSystem(scene);
        EditorSceneManager.SaveScene(scene, TestScenePath);

        VerifySceneClean(scene);
        RenderTwoPassLiquidGlassScreenshot(mainCam, canvas, Path.GetFullPath("Temp/verify_LiquidGlassTest.png"), 1280, 720);
        Debug.Log("=== [LiquidGlassSetupTool] Phase A Completed Successfully ===");
    }

    [MenuItem("Tools/Liquid Glass/2. Apply Minimalist Liquid Glass UI to Aquarium")]
    public static void ApplyLiquidGlassToAquariumAndVerify()
    {
        Debug.Log("=== [LiquidGlassSetupTool] Phase B: Applying Regular Glass Minimalist UI to Aquarium.unity ===");
        EnsureBackdropFeatureOnRenderer();

        Scene scene = EditorSceneManager.OpenScene(AquariumScenePath, OpenSceneMode.Single);
        Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        if (canvas == null) throw new Exception("Canvas not found in Aquarium.unity!");

        var playground = canvas.GetComponent<LiquidGlassPlayground>() ?? canvas.gameObject.AddComponent<LiquidGlassPlayground>();
        playground.LoadPreset(LiquidGlassUI.GlassPreset.RegularGlass);

        TMP_FontAsset font = LoadDefaultSansFont();

        // 1. Button_Back (Top-Left) - Regular Glass active by default
        Transform backTf = canvas.transform.Find("Button_Back");
        if (backTf != null)
        {
            ConfigureMinimalistGlassButton(backTf, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -32f), new Vector2(132f, 66f), "<  Back", font, 22f);
        }

        // 2. Logo (Top-Left beside Back)
        Transform logoTf = canvas.transform.Find("Logo");
        if (logoTf != null)
        {
            ConfigureMinimalistGlassPill(logoTf, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(178f, -32f), new Vector2(360f, 66f), "Endowment Fund  •  Tel-U", font, 20f);
        }

        // 3. BtnDonasi (Top-Right)
        Transform donasiTf = canvas.transform.Find("BtnDonasi");
        if (donasiTf != null)
        {
            ConfigureMinimalistGlassButton(donasiTf, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -32f), new Vector2(172f, 66f), "Donate", font, 23f);
        }

        // 4. PointsUI (Bottom-Left)
        Transform pointsTf = canvas.transform.Find("PointsUI");
        if (pointsTf != null)
        {
            var rt = pointsTf as RectTransform;
            SetAnchors(rt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 34f), new Vector2(280f, 70f));
            ApplyGlassToExistingGraphic(pointsTf.gameObject, LiquidGlassUI.GlassPreset.RegularGlass);
            foreach (Transform child in pointsTf)
            {
                var tmp = child.GetComponent<TextMeshProUGUI>();
                if (tmp != null)
                {
                    StyleMinimalistText(tmp, font, 24f, FontStyles.Bold);
                    var trt = tmp.rectTransform;
                    trt.anchorMin = Vector2.zero;
                    trt.anchorMax = Vector2.one;
                    trt.offsetMin = new Vector2(16f, 6f);
                    trt.offsetMax = new Vector2(-16f, -6f);
                }
                else
                {
                    var img = child.GetComponent<Image>();
                    if (img != null) child.gameObject.SetActive(false);
                }
            }
        }

        // 5. Bottom-Right Minimalist Text-Only Dock: Feed, Collection, Store
        Transform storeTf = canvas.transform.Find("Store_Button");
        if (storeTf != null)
        {
            ConfigureMinimalistGlassButton(storeTf, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 34f), new Vector2(162f, 70f), "Store", font, 23f);
        }

        Transform collTf = canvas.transform.Find("BtnCollection");
        if (collTf != null)
        {
            ConfigureMinimalistGlassButton(collTf, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-208f, 34f), new Vector2(174f, 70f), "Collection", font, 23f);
        }

        Transform feedTf = canvas.transform.Find("Feed_Button");
        if (feedTf != null)
        {
            ConfigureMinimalistGlassButton(feedTf, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-400f, 34f), new Vector2(162f, 70f), "Feed", font, 23f);
        }

        // 6. DonationPanel Modal Card & Tier Buttons (Regular Glass active by default)
        Transform donationPanelTf = canvas.transform.Find("DonationPanel");
        if (donationPanelTf != null)
        {
            Transform bgCard = donationPanelTf.Find("background") ?? donationPanelTf.Find("Image");
            if (bgCard != null && bgCard.GetComponent<Image>() != null)
            {
                ApplyGlassToExistingGraphic(bgCard.gameObject, LiquidGlassUI.GlassPreset.RegularGlass);
            }
            else if (donationPanelTf.GetComponent<Image>() != null)
            {
                ApplyGlassToExistingGraphic(donationPanelTf.gameObject, LiquidGlassUI.GlassPreset.RegularGlass);
            }

            foreach (Button btn in donationPanelTf.GetComponentsInChildren<Button>(true))
            {
                if (btn.GetComponent<Image>() != null)
                {
                    var g = ApplyGlassToExistingGraphic(btn.gameObject, LiquidGlassUI.GlassPreset.RegularGlass);
                    g.buttonInteraction = true;
                    g.SyncMaterialProperties();
                }
                foreach (TextMeshProUGUI tmp in btn.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    StyleMinimalistText(tmp, font, tmp.fontSize > 10f ? tmp.fontSize : 22f, FontStyles.Bold);
                }
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        VerifySceneClean(scene);
        RenderAquariumLiquidGlassPreview(scene, canvas);

        Debug.Log("=== [LiquidGlassSetupTool] Phase B Completed Successfully ===");
    }

    private static void EnsureBackdropFeatureOnRenderer()
    {
        var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
        if (rendererData == null) throw new Exception($"Missing renderer asset at {RendererAssetPath}");

        Shader blurShader = Shader.Find("Hidden/Endowment/LiquidGlassBlur");
        if (blurShader == null) throw new Exception("Could not find shader 'Hidden/Endowment/LiquidGlassBlur'");

        // Remove any old LiquidGlassBackdropFeature instances so setup is idempotent
        var toRemove = new List<ScriptableRendererFeature>();
        foreach (var f in rendererData.rendererFeatures)
        {
            if (f is LiquidGlassBackdropFeature || f == null) toRemove.Add(f);
        }

        var so = new SerializedObject(rendererData);
        var featuresProp = so.FindProperty("m_RendererFeatures");
        var mapProp = so.FindProperty("m_RendererFeatureMap");

        for (int i = featuresProp.arraySize - 1; i >= 0; i--)
        {
            var objRef = featuresProp.GetArrayElementAtIndex(i).objectReferenceValue;
            if (objRef == null || objRef is LiquidGlassBackdropFeature)
            {
                featuresProp.DeleteArrayElementAtIndex(i);
                if (mapProp != null && i < mapProp.arraySize) mapProp.DeleteArrayElementAtIndex(i);
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        foreach (var f in toRemove)
        {
            if (f != null) UnityEngine.Object.DestroyImmediate(f, true);
        }

        var feature = ScriptableObject.CreateInstance<LiquidGlassBackdropFeature>();
        feature.name = "LiquidGlassBackdropFeature";
        feature.settings.blurShader = blurShader;
        feature.settings.renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        feature.settings.downsample = 2;
        feature.settings.blurIterations = 4;
        feature.settings.blurSpread = 1.85f;
        feature.settings.flipVertical = false;

        AssetDatabase.AddObjectToAsset(feature, rendererData);
        AssetDatabase.SaveAssets();

        so.Update();
        int newIdx = featuresProp.arraySize;
        featuresProp.InsertArrayElementAtIndex(newIdx);
        featuresProp.GetArrayElementAtIndex(newIdx).objectReferenceValue = feature;
        if (mapProp != null)
        {
            mapProp.InsertArrayElementAtIndex(newIdx);
            mapProp.GetArrayElementAtIndex(newIdx).longValue = feature.GetInstanceID();
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        rendererData.SetDirty();
        EditorUtility.SetDirty(rendererData);
        AssetDatabase.SaveAssets();
        Debug.Log("[LiquidGlassSetupTool] Registered LiquidGlassBackdropFeature on URP_WebGL_Renderer.asset");
    }

    private static LiquidGlassUI ConfigureMinimalistGlassButton(Transform tf, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, string label, TMP_FontAsset font, float fontSize)
    {
        RectTransform rt = tf as RectTransform;
        SetAnchors(rt, anchorMin, anchorMax, pivot, pos, size);

        var glass = ApplyGlassToExistingGraphic(tf.gameObject, LiquidGlassUI.GlassPreset.RegularGlass);
        glass.buttonInteraction = true;
        glass.SyncMaterialProperties();

        HideChildImages(tf);
        SetOrCreateMinimalistLabel(tf, label, font, fontSize);
        EditorUtility.SetDirty(tf.gameObject);
        return glass;
    }

    private static LiquidGlassUI ConfigureMinimalistGlassPill(Transform tf, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, string label, TMP_FontAsset font, float fontSize)
    {
        RectTransform rt = tf as RectTransform;
        SetAnchors(rt, anchorMin, anchorMax, pivot, pos, size);

        var glass = ApplyGlassToExistingGraphic(tf.gameObject, LiquidGlassUI.GlassPreset.RegularGlass);
        HideChildImages(tf);
        SetOrCreateMinimalistLabel(tf, label, font, fontSize);
        EditorUtility.SetDirty(tf.gameObject);
        return glass;
    }

    private static LiquidGlassUI ApplyGlassToExistingGraphic(GameObject go, LiquidGlassUI.GlassPreset preset)
    {
        Image img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
        img.sprite = null;
        img.type = Image.Type.Simple;
        img.color = Color.white;
        img.enabled = true;

        LiquidGlassUI glass = go.GetComponent<LiquidGlassUI>() ?? go.AddComponent<LiquidGlassUI>();
        glass.ApplyPreset(preset);
        return glass;
    }

    private static void HideChildImages(Transform parent)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.GetComponent<TextMeshProUGUI>() != null) continue;
            Image img = child.GetComponent<Image>();
            if (img != null) child.gameObject.SetActive(false);
        }
    }

    private static void SetOrCreateMinimalistLabel(Transform parent, string text, TMP_FontAsset font, float fontSize)
    {
        TextMeshProUGUI existing = parent.GetComponentInChildren<TextMeshProUGUI>(true);
        if (existing != null)
        {
            // Disable extra sibling TMPs if Logo had multiple texts
            foreach (var t in parent.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (t != existing) t.gameObject.SetActive(false);
            }
            existing.gameObject.SetActive(true);
            existing.text = text;
            existing.margin = Vector4.zero;
            StyleMinimalistText(existing, font, fontSize, FontStyles.Bold);
            var trt = existing.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = Vector2.zero;
            trt.offsetMin = new Vector2(14f, 4f);
            trt.offsetMax = new Vector2(-14f, -4f);
            trt.localScale = Vector3.one;
        }
        else
        {
            CreateLabel(parent, "Label_TMP", text, font, fontSize, FontStyles.Bold);
        }
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, TMP_FontAsset font, float fontSize, FontStyles style)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(14f, 4f);
        rt.offsetMax = new Vector2(-14f, -4f);

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        StyleMinimalistText(tmp, font, fontSize, style);
        return tmp;
    }

    private static void StyleMinimalistText(TextMeshProUGUI tmp, TMP_FontAsset font, float fontSize, FontStyles style)
    {
        if (font != null) tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.color = new Color(1f, 1f, 1f, 0.96f);
        if (tmp.gameObject.activeInHierarchy && tmp.fontSharedMaterial != null)
        {
            tmp.outlineWidth = 0.14f;
            tmp.outlineColor = new Color32(10, 26, 42, 165);
        }
        tmp.raycastTarget = false;
    }

    private static LiquidGlassUI CreateGlassWidget(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size, LiquidGlassUI.GlassPreset preset)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LiquidGlassUI));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        LiquidGlassUI glass = go.GetComponent<LiquidGlassUI>();
        glass.ApplyPreset(preset);
        return glass;
    }

    private static void SetAnchors(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        if (rt == null) return;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localScale = Vector3.one;
    }

    private static TMP_FontAsset LoadDefaultSansFont()
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Etc/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        if (font == null) font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        return font;
    }

    private static void Clone3DUnderwaterIntoScene(Scene targetScene, out Camera mainCam)
    {
        mainCam = null;
        Scene srcScene = EditorSceneManager.OpenScene(OpenScenePath, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(targetScene);

        GameObject envRoot = new GameObject("Underwater3DWorld");
        SceneManager.MoveGameObjectToScene(envRoot, targetScene);
        VolumeProfile volumeProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

        Light sunLight = null;
        UnderwaterAtmosphere atm = null;

        foreach (GameObject srcRoot in srcScene.GetRootGameObjects())
        {
            if (srcRoot == null) continue;
            string n = srcRoot.name;
            if (n == "Canvas" || n == "EventSystem" || n == "ColorPicker" || n == "blue powder t3ang" ||
                n == "Fish" || n == "Cube" || n == "Waterline Custom Pass Post Process" ||
                n == "Water Sample Description" || n == "Local Volume" ||
                srcRoot.GetComponentInChildren<RandomFishMovement>(true) != null)
            {
                continue;
            }

            if (n == "Main Camera")
            {
                GameObject camClone = UnityEngine.Object.Instantiate(srcRoot);
                camClone.name = "Main Camera";
                SceneManager.MoveGameObjectToScene(camClone, targetScene);
                mainCam = camClone.GetComponent<Camera>();
                mainCam.transform.position = new Vector3(-2.65f, -0.32f, -2.18f);
                mainCam.transform.rotation = Quaternion.Euler(13.5f, 48.5f, 0f);
                mainCam.fieldOfView = 75f;
                var camData = mainCam.GetComponent<UniversalAdditionalCameraData>() ?? mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                camData.renderPostProcessing = true;
                camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                continue;
            }

            GameObject clone = UnityEngine.Object.Instantiate(srcRoot);
            clone.name = srcRoot.name;
            SceneManager.MoveGameObjectToScene(clone, targetScene);
            clone.transform.SetParent(envRoot.transform, true);

            foreach (Light l in clone.GetComponentsInChildren<Light>(true))
            {
                if (l.type == LightType.Directional && l.gameObject.name != "Underwater Fill Light" && sunLight == null)
                    sunLight = l;
            }
            foreach (UnderwaterAtmosphere a in clone.GetComponentsInChildren<UnderwaterAtmosphere>(true))
                atm = a;
            foreach (Volume v in clone.GetComponentsInChildren<Volume>(true))
            {
                if (volumeProfile != null) { v.isGlobal = true; v.sharedProfile = volumeProfile; v.weight = 1f; }
            }
        }

        if (atm != null && sunLight != null)
        {
            atm.sunLight = sunLight;
            atm.ApplyAtmosphere();
        }

        EditorSceneManager.CloseScene(srcScene, true);
        SceneManager.SetActiveScene(targetScene);
        StripAllMissingScriptsInScene(targetScene);
    }

    private static void StripAllMissingScriptsInScene(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            StripMissingRecursive(root.transform);
        }
    }

    private static void StripMissingRecursive(Transform t)
    {
        int removed = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        if (removed == 0 && GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0 && PrefabUtility.IsPartOfAnyPrefab(t.gameObject))
        {
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject);
            if (root != null)
            {
                PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            }
        }
        for (int i = 0; i < t.childCount; i++)
        {
            StripMissingRecursive(t.GetChild(i));
        }
    }

    private static void EnsureEventSystem(Scene scene)
    {
        EventSystem es = UnityEngine.Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include);
        if (es == null)
        {
            GameObject esGo = new GameObject("EventSystem");
            SceneManager.MoveGameObjectToScene(esGo, scene);
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }
    }

    private static void VerifySceneClean(Scene scene)
    {
        int missing = 0;
        int pink = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            VerifyRec(root.transform, ref missing, ref pink);
        }
        Debug.Log($"[LiquidGlass VERIFY] Scene '{scene.name}': Pink/ErrorShaders={pink}, MissingScripts={missing}");
        if (missing > 0 || pink > 0)
        {
            throw new Exception($"Verification failed on '{scene.name}': Pink={pink}, Missing={missing}");
        }
    }

    private static void VerifyRec(Transform t, ref int missing, ref int pink)
    {
        missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
        var r = t.GetComponent<Renderer>();
        if (r != null)
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader") pink++;
            }
        }
        var g = t.GetComponent<Graphic>();
        if (g != null && g.material != null && (g.material.shader == null || g.material.shader.name == "Hidden/InternalErrorShader")) pink++;
        for (int i = 0; i < t.childCount; i++) VerifyRec(t.GetChild(i), ref missing, ref pink);
    }

    private static void RenderAquariumLiquidGlassPreview(Scene scene, Canvas canvas)
    {
        Camera mainCam = Camera.main;
        if (mainCam == null) return;

        foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            ps.Simulate(2.5f, true, true);
        }

        FishVisualConfig cfg = FishVisualConfig.Instance;
        var tempObjects = new List<GameObject>();
        if (cfg != null && cfg.tier4FishPrefab != null)
        {
            GameObject previewFish = UnityEngine.Object.Instantiate(cfg.tier4FishPrefab);
            previewFish.transform.position = new Vector3(-0.35f, -0.15f, 0.20f);
            previewFish.transform.rotation = Quaternion.Euler(-4f, 118f, 0f);
            Transform model = previewFish.transform.Find("Model") ?? previewFish.transform;
            model.localScale = Vector3.one * (cfg.GetScaleForTier("Legendary") * 0.0095f);

            if (cfg.cowboyHatPrefab != null)
            {
                foreach (Transform t in previewFish.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "HatSocket")
                    {
                        GameObject hat = UnityEngine.Object.Instantiate(cfg.cowboyHatPrefab, t, false);
                        hat.transform.localPosition = Vector3.zero;
                        hat.transform.localRotation = Quaternion.identity;
                        hat.transform.localScale = Vector3.one;
                        break;
                    }
                }
            }
            tempObjects.Add(previewFish);
        }

        RenderTwoPassLiquidGlassScreenshot(mainCam, canvas, Path.GetFullPath("Temp/verify_Aquarium_LiquidGlass.png"), 1280, 720);

        foreach (var go in tempObjects)
        {
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }
    }

    private static void RenderTwoPassLiquidGlassScreenshot(Camera mainCam, Canvas canvas, string outPath, int width, int height)
    {
        if (mainCam == null || canvas == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;

        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        var rtScene = new RenderTexture(width, height, 24, RenderTextureFormat.Default);
        var rtUI = new RenderTexture(width, height, 24, RenderTextureFormat.Default);
        var prevTarget = mainCam.targetTexture;
        var prevActive = RenderTexture.active;

        bool prevCanvasActive = canvas.gameObject.activeSelf;
        var prevMode = canvas.renderMode;
        var prevWorldCam = canvas.worldCamera;
        var prevPlaneDist = canvas.planeDistance;
        int prevCanvasLayer = canvas.gameObject.layer;

        // Pass 1: Render 3D scene ONLY (Canvas hidden) so LiquidGlassBackdropFeature populates _LiquidGlassBgTex & Blur1/2/3 pyramid
        canvas.gameObject.SetActive(false);
        mainCam.targetTexture = rtScene;
        mainCam.Render();
        mainCam.targetTexture = prevTarget;

        // Pass 2: Render UI ONLY into transparent rtUI (clear = 0,0,0,0).
        // GPU Blend SrcAlpha OneMinusSrcAlpha writes premultiplied (srcRGB * srcA) into rtUI.
        GameObject uiCamGo = new GameObject("__TempUIOverlayCam");
        Camera uiCam = uiCamGo.AddComponent<Camera>();
        uiCam.orthographic = true;
        uiCam.orthographicSize = 5f;
        uiCam.aspect = (float)width / height;
        uiCam.nearClipPlane = 0.1f;
        uiCam.farClipPlane = 100f;
        uiCam.clearFlags = CameraClearFlags.SolidColor;
        uiCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        uiCam.cullingMask = LayerMask.GetMask("UI");
        var uiCamData = uiCamGo.AddComponent<UniversalAdditionalCameraData>();
        uiCamData.renderType = CameraRenderType.Base;
        uiCamData.renderPostProcessing = false;

        canvas.gameObject.SetActive(true);
        canvas.gameObject.layer = LayerMask.NameToLayer("UI");
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = uiCam;
        canvas.planeDistance = 1f;
        Canvas.ForceUpdateCanvases();

        foreach (var glass in UnityEngine.Object.FindObjectsByType<LiquidGlassUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            glass.SyncMaterialProperties();
        }

        uiCam.targetTexture = rtUI;
        uiCam.Render();
        uiCam.targetTexture = null;

        RenderTexture.active = rtScene;
        var texScene = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texScene.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        texScene.Apply();

        RenderTexture.active = rtUI;
        var texUI = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texUI.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        texUI.Apply();

        Color32[] bgPx = texScene.GetPixels32();
        Color32[] uiPx = texUI.GetPixels32();
        for (int i = 0; i < bgPx.Length; i++)
        {
            float a = uiPx[i].a / 255f;
            if (a <= 0.001f) continue;
            float invA = 1f - a;
            bgPx[i].r = (byte)Mathf.Clamp(Mathf.RoundToInt(uiPx[i].r + bgPx[i].r * invA), 0, 255);
            bgPx[i].g = (byte)Mathf.Clamp(Mathf.RoundToInt(uiPx[i].g + bgPx[i].g * invA), 0, 255);
            bgPx[i].b = (byte)Mathf.Clamp(Mathf.RoundToInt(uiPx[i].b + bgPx[i].b * invA), 0, 255);
            bgPx[i].a = 255;
        }
        texScene.SetPixels32(bgPx);
        texScene.Apply();

        RenderTexture.active = prevActive;
        UnityEngine.Object.DestroyImmediate(rtScene);
        UnityEngine.Object.DestroyImmediate(rtUI);
        UnityEngine.Object.DestroyImmediate(texUI);
        UnityEngine.Object.DestroyImmediate(uiCamGo);

        canvas.gameObject.layer = prevCanvasLayer;
        canvas.renderMode = prevMode;
        canvas.worldCamera = prevWorldCam;
        canvas.planeDistance = prevPlaneDist;
        canvas.gameObject.SetActive(prevCanvasActive);

        File.WriteAllBytes(outPath, texScene.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texScene);
        Debug.Log($"[LiquidGlass RENDER] Saved screenshot: {outPath}");
    }
}
