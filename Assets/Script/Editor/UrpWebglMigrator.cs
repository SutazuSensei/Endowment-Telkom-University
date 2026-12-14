using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class UrpWebglMigrator
{
    private const string SettingsDir = "Assets/Shader and Settings/Settings";
    private const string CustomDir = "Assets/Shader and Settings/Shaders/Custom/MyAsset/urp_webgl";
    private const string CustomMatDir = "Assets/Material/Environment/MyAsset/urp_webgl/Materials";

    [MenuItem("Tools/URP WebGL/Run Full Migration & Verification")]
    public static void RunAll()
    {
        Debug.Log("=== [URP WebGL Migrator] Starting Full Migration ===");

        EnsureFolders();

        // 1. Setup URP Pipeline Asset & Quality/Graphics Settings
        UniversalRenderPipelineAsset urpAsset = SetupUrpPipeline();

        // 2. Convert all HDRP/broken materials across Assets/ to URP/Lit
        ConvertAllMaterials();

        // 3. Prepare Underwater WebGL Materials & TerrainLayer
        UnderwaterAssets uwAssets = CreateUnderwaterAssets();

        // 4. Clean OutdoorsScene and fully upgrade Open This Scene
        CleanSecondaryScene("Assets/Scene/Demos/Etc/OutdoorsScene.unity");
        UpgradeMainScene("Assets/Scene/Open This Scene.unity", uwAssets);

        // 5. Configure Build Settings & WebGL PlayerSettings
        ConfigureBuildAndWebGLSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 6. Verify all scene renderers & render camera screenshots
        VerifyAndRenderScreenshots("Assets/Scene/Open This Scene.unity");

        Debug.Log("=== [URP WebGL Migrator] Migration & Verification Completed Successfully ===");
    }

    private static void EnsureFolders()
    {
        Directory.CreateDirectory(SettingsDir);
        Directory.CreateDirectory(CustomDir);
        Directory.CreateDirectory(CustomMatDir);
        AssetDatabase.Refresh();
    }

    private static UniversalRenderPipelineAsset SetupUrpPipeline()
    {
        string rendererPath = $"{SettingsDir}/URP_WebGL_Renderer.asset";
        string pipelinePath = $"{SettingsDir}/URP_WebGL_PipelineAsset.asset";

        AssetDatabase.DeleteAsset(rendererPath);
        AssetDatabase.DeleteAsset(pipelinePath);

        var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
        ResourceReloader.ReloadAllNullIn(rendererData, UniversalRenderPipelineAsset.packagePath);
        AssetDatabase.CreateAsset(rendererData, rendererPath);

        var urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
        urpAsset.supportsHDR = true;
        urpAsset.msaaSampleCount = 4;
        urpAsset.shadowDistance = 42f;
        urpAsset.useSRPBatcher = true;
        AssetDatabase.CreateAsset(urpAsset, pipelinePath);

        // Configure shadows and light cookies via SerializedObject for URP 17 compatibility
        var so = new SerializedObject(urpAsset);
        SetBoolProp(so, "m_MainLightShadowsSupported", true);
        SetIntProp(so, "m_MainLightShadowmapResolution", 2048);
        SetBoolProp(so, "m_SoftShadowsSupported", true);
        SetBoolProp(so, "m_SupportsLightCookies", true);
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(rendererData);
        EditorUtility.SetDirty(urpAsset);

        GraphicsSettings.defaultRenderPipeline = urpAsset;

        int currentQuality = QualitySettings.GetQualityLevel();
        string[] qualityNames = QualitySettings.names;
        for (int i = 0; i < qualityNames.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = urpAsset;
        }
        if (currentQuality >= 0 && currentQuality < qualityNames.Length)
        {
            QualitySettings.SetQualityLevel(currentQuality, false);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[URP WebGL Migrator] Created & assigned URP Pipeline Asset at {pipelinePath}");
        return urpAsset;
    }

    private static void SetBoolProp(SerializedObject so, string name, bool val)
    {
        var p = so.FindProperty(name);
        if (p != null) p.boolValue = val;
    }

    private static void SetIntProp(SerializedObject so, string name, int val)
    {
        var p = so.FindProperty(name);
        if (p != null) p.intValue = val;
    }

    private struct SavedTexInfo
    {
        public Texture texture;
        public Vector2 scale;
        public Vector2 offset;
    }

    private static void ConvertAllMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            throw new Exception("Could not find 'Universal Render Pipeline/Lit' shader!");
        }

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        int convertedCount = 0;
        int keptCount = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            string shaderName = mat.shader != null ? mat.shader.name : "NULL";
            bool isBrokenOrHdrp = mat.shader == null
                                  || shaderName == "Hidden/InternalErrorShader"
                                  || shaderName.StartsWith("HDRP/");

            if (!isBrokenOrHdrp)
            {
                // Reset leftover HDRP custom opaque queue (2225) on custom ShaderGraph materials like MAT_Fish_Custom
                if (mat.renderQueue == 2225)
                {
                    mat.renderQueue = -1;
                    EditorUtility.SetDirty(mat);
                }
                keptCount++;
                continue;
            }

            // Extract serialized saved properties BEFORE changing shader
            var so = new SerializedObject(mat);
            var savedProps = so.FindProperty("m_SavedProperties");

            var texDict = ReadSavedTextures(savedProps?.FindPropertyRelative("m_TexEnvs"));
            var floatDict = ReadSavedFloats(savedProps?.FindPropertyRelative("m_Floats"));
            var colorDict = ReadSavedColors(savedProps?.FindPropertyRelative("m_Colors"));

            SavedTexInfo baseTex = default;
            bool hasBaseTex = texDict.TryGetValue("_BaseColorMap", out baseTex) && baseTex.texture != null;
            if (!hasBaseTex)
            {
                hasBaseTex = texDict.TryGetValue("_MainTex", out baseTex) && baseTex.texture != null;
            }

            texDict.TryGetValue("_NormalMap", out SavedTexInfo normalTex);
            texDict.TryGetValue("_MaskMap", out SavedTexInfo maskTex);
            texDict.TryGetValue("_EmissiveColorMap", out SavedTexInfo emissiveTex);

            Color baseColor = Color.white;
            if (colorDict.TryGetValue("_BaseColor", out Color bc)) baseColor = bc;
            else if (colorDict.TryGetValue("_Color", out Color c)) baseColor = c;

            float metallic = GetFloat(floatDict, "_Metallic", 0f);
            float smoothness = GetFloat(floatDict, "_Smoothness", 0.35f);
            float metallicRemapMax = GetFloat(floatDict, "_MetallicRemapMax", 1f);
            float smoothnessRemapMax = GetFloat(floatDict, "_SmoothnessRemapMax", 1f);
            float normalScale = GetFloat(floatDict, "_NormalScale", 1f);
            float alphaCutoffEnable = GetFloat(floatDict, "_AlphaCutoffEnable", 0f);
            float alphaCutoff = GetFloat(floatDict, "_AlphaCutoff", 0.5f);
            float doubleSided = GetFloat(floatDict, "_DoubleSidedEnable", 0f);

            // Switch to URP Lit
            mat.shader = urpLit;
            mat.renderQueue = -1;
            mat.shaderKeywords = Array.Empty<string>();

            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);

            if (hasBaseTex)
            {
                mat.SetTexture("_BaseMap", baseTex.texture);
                mat.SetTextureScale("_BaseMap", baseTex.scale);
                mat.SetTextureOffset("_BaseMap", baseTex.offset);
                mat.SetTexture("_MainTex", baseTex.texture);
                mat.SetTextureScale("_MainTex", baseTex.scale);
                mat.SetTextureOffset("_MainTex", baseTex.offset);
            }

            if (normalTex.texture != null)
            {
                mat.SetTexture("_BumpMap", normalTex.texture);
                mat.SetTextureScale("_BumpMap", hasBaseTex ? baseTex.scale : normalTex.scale);
                mat.SetTextureOffset("_BumpMap", hasBaseTex ? baseTex.offset : normalTex.offset);
                mat.SetFloat("_BumpScale", normalScale);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (maskTex.texture != null)
            {
                // HDRP MaskMap channel G = AO, R = Metallic, A = Smoothness (matches URP Occlusion G and MetallicGloss R+A)
                mat.SetTexture("_OcclusionMap", maskTex.texture);
                mat.SetTextureScale("_OcclusionMap", hasBaseTex ? baseTex.scale : maskTex.scale);
                mat.SetTextureOffset("_OcclusionMap", hasBaseTex ? baseTex.offset : maskTex.offset);
                mat.SetFloat("_OcclusionStrength", 1f);
                mat.EnableKeyword("_OCCLUSIONMAP");

                if (metallicRemapMax > 0.05f)
                {
                    mat.SetTexture("_MetallicGlossMap", maskTex.texture);
                    mat.SetTextureScale("_MetallicGlossMap", hasBaseTex ? baseTex.scale : maskTex.scale);
                    mat.SetTextureOffset("_MetallicGlossMap", hasBaseTex ? baseTex.offset : maskTex.offset);
                    mat.SetFloat("_Smoothness", Mathf.Clamp01(smoothnessRemapMax));
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                else
                {
                    mat.SetTexture("_MetallicGlossMap", null);
                    mat.SetFloat("_Metallic", 0f);
                    mat.SetFloat("_Smoothness", Mathf.Clamp(0.25f * smoothnessRemapMax, 0.05f, 0.65f));
                }
            }
            else
            {
                mat.SetFloat("_Metallic", Mathf.Clamp01(metallic));
                mat.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
            }

            if (colorDict.TryGetValue("_EmissiveColor", out Color emCol) && (emCol.r > 0.01f || emCol.g > 0.01f || emCol.b > 0.01f))
            {
                mat.SetColor("_EmissionColor", emCol);
                if (emissiveTex.texture != null)
                {
                    mat.SetTexture("_EmissionMap", emissiveTex.texture);
                }
                mat.EnableKeyword("_EMISSION");
            }

            if (alphaCutoffEnable > 0.5f)
            {
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", alphaCutoff);
                mat.EnableKeyword("_ALPHATEST_ON");
            }

            if (doubleSided > 0.5f)
            {
                mat.SetFloat("_Cull", 0f); // Render Both faces
            }

            EditorUtility.SetDirty(mat);
            convertedCount++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[URP WebGL Migrator] Materials processed: {convertedCount} converted to URP/Lit, {keptCount} already valid URP/ShaderGraph/UI.");
    }

    private static float GetFloat(Dictionary<string, float> dict, string key, float fallback)
    {
        return dict.TryGetValue(key, out float v) ? v : fallback;
    }

    private static Dictionary<string, SavedTexInfo> ReadSavedTextures(SerializedProperty prop)
    {
        var result = new Dictionary<string, SavedTexInfo>();
        if (prop == null || !prop.isArray) return result;
        for (int i = 0; i < prop.arraySize; i++)
        {
            var elem = prop.GetArrayElementAtIndex(i);
            string key = elem.FindPropertyRelative("first")?.stringValue;
            var second = elem.FindPropertyRelative("second");
            if (string.IsNullOrEmpty(key) || second == null) continue;
            var tex = second.FindPropertyRelative("m_Texture")?.objectReferenceValue as Texture;
            var scale = second.FindPropertyRelative("m_Scale")?.vector2Value ?? Vector2.one;
            var offset = second.FindPropertyRelative("m_Offset")?.vector2Value ?? Vector2.zero;
            result[key] = new SavedTexInfo { texture = tex, scale = scale, offset = offset };
        }
        return result;
    }

    private static Dictionary<string, float> ReadSavedFloats(SerializedProperty prop)
    {
        var result = new Dictionary<string, float>();
        if (prop == null || !prop.isArray) return result;
        for (int i = 0; i < prop.arraySize; i++)
        {
            var elem = prop.GetArrayElementAtIndex(i);
            string key = elem.FindPropertyRelative("first")?.stringValue;
            var second = elem.FindPropertyRelative("second");
            if (!string.IsNullOrEmpty(key) && second != null)
            {
                result[key] = second.floatValue;
            }
        }
        return result;
    }

    private static Dictionary<string, Color> ReadSavedColors(SerializedProperty prop)
    {
        var result = new Dictionary<string, Color>();
        if (prop == null || !prop.isArray) return result;
        for (int i = 0; i < prop.arraySize; i++)
        {
            var elem = prop.GetArrayElementAtIndex(i);
            string key = elem.FindPropertyRelative("first")?.stringValue;
            var second = elem.FindPropertyRelative("second");
            if (!string.IsNullOrEmpty(key) && second != null)
            {
                result[key] = second.colorValue;
            }
        }
        return result;
    }

    private class UnderwaterAssets
    {
        public Material waterSurfaceMat;
        public Material[] kelpMats;
        public Material bubbleMat;
        public Material schoolFishMat;
        public Material terrainMat;
        public TerrainLayer sandTerrainLayer;
        public VolumeProfile volumeProfile;
        public Texture2D causticsTex;
        public Mesh algaMesh;
        public Mesh schoolFishMesh;
    }

    private static UnderwaterAssets CreateUnderwaterAssets()
    {
        var assets = new UnderwaterAssets();
        string wsRoot = "Assets/Etc/Samples/High Definition Render Pipeline/17.0.4/Water Samples";

        // Generate seamless cellular underwater caustics cookie texture (avoids dark black borders from glacier mask)
        string causticsPath = $"{CustomDir}/ProceduralCaustics.png";
        GenerateSeamlessCausticsPng(causticsPath, 256);
        AssetDatabase.ImportAsset(causticsPath, ImportAssetOptions.ForceUpdate);
        ConfigureRepeatTexture(causticsPath);
        assets.causticsTex = AssetDatabase.LoadAssetAtPath<Texture2D>(causticsPath);

        Texture2D kelpTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{wsRoot}/Textures/Underwater/Kelp/Kelp_basecolor.png");
        Texture2D bubbleTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{wsRoot}/VFX/Textures/Bubble.png");
        Texture2D fishTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{wsRoot}/VFX/Textures/Fish_output.png");
        Texture2D fishNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{wsRoot}/VFX/Textures/Fish_normal.png");
        Texture2D sandBase = AssetDatabase.LoadAssetAtPath<Texture2D>($"{wsRoot}/Textures/Underwater/Sand/Sand_basecolor.png");
        Texture2D sandNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{wsRoot}/Textures/Underwater/Sand/Sand_normal.png");

        assets.algaMesh = LoadFirstMeshFromFbx($"{wsRoot}/VFX/Models/ST_Alga.fbx");
        assets.schoolFishMesh = LoadFirstMeshFromFbx($"{wsRoot}/VFX/Models/Fish_BC.fbx");

        // 1. Water Surface Material
        Shader waterShader = Shader.Find("Custom/URPWebGL/UnderwaterSurface");
        assets.waterSurfaceMat = CreateOrReplaceMaterial($"{CustomMatDir}/MAT_URP_UnderwaterSurface.mat", waterShader);
        if (assets.causticsTex != null) assets.waterSurfaceMat.SetTexture("_RippleTex", assets.causticsTex);

        // 2. Kelp / Alga Materials using converted original SG_Alga_URP.shadergraph (360-degree helical leaf twist)
        string sgAlgaPath = $"{CustomDir}/SG_Alga_URP.shadergraph";
        AssetDatabase.ImportAsset(sgAlgaPath, ImportAssetOptions.ForceUpdate);
        Shader kelpShader = AssetDatabase.LoadAssetAtPath<Shader>(sgAlgaPath);
        if (kelpShader == null)
        {
            kelpShader = Shader.Find("Shader Graphs/SG_Alga_URP") ?? Shader.Find("Custom/URPWebGL/UnderwaterKelp");
        }

        const int phaseVariants = 8;
        assets.kelpMats = new Material[phaseVariants];
        for (int i = 0; i < phaseVariants; i++)
        {
            Material m = CreateOrReplaceMaterial($"{CustomMatDir}/MAT_URP_UnderwaterKelp_{i}.mat", kelpShader);
            // Exact VFXG_Alga.vfx parameters for helical leaf spiral around stem & underwater wave motion
            m.SetFloat("_Rot_Around_Up", 6.95f);
            m.SetFloat("_Rot_Up", 0.06f);
            m.SetFloat("_Noise", 0.1f);
            m.SetFloat("_Noise_Speed", 0.01f);
            m.SetFloat("_Noise_Scale", 2.0f);
            m.SetFloat("_SinFreq", 2.0f);
            m.SetFloat("_Sin_Strength", 0.15f);
            m.SetFloat("_Sin_Offset", i * (73.1f / phaseVariants));
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            assets.kelpMats[i] = m;
        }

        // 3. Bubble Particle Material
        Shader bubbleShader = Shader.Find("Custom/URPWebGL/UnderwaterBubble");
        assets.bubbleMat = CreateOrReplaceMaterial($"{CustomMatDir}/MAT_URP_UnderwaterBubble.mat", bubbleShader);
        if (bubbleTex != null) assets.bubbleMat.SetTexture("_BaseMap", bubbleTex);

        // 4. Schooling Fish Material
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        assets.schoolFishMat = CreateOrReplaceMaterial($"{CustomMatDir}/MAT_URP_SchoolFish.mat", urpLit);
        assets.schoolFishMat.SetColor("_BaseColor", new Color(0.88f, 0.95f, 1.0f, 1f));
        if (fishTex != null) assets.schoolFishMat.SetTexture("_BaseMap", fishTex);
        if (fishNormal != null)
        {
            assets.schoolFishMat.SetTexture("_BumpMap", fishNormal);
            assets.schoolFishMat.EnableKeyword("_NORMALMAP");
        }
        assets.schoolFishMat.SetFloat("_Smoothness", 0.65f);
        assets.schoolFishMat.enableInstancing = true;

        // 5. Terrain Material & Sand TerrainLayer
        Shader terrainLit = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        assets.terrainMat = CreateOrReplaceMaterial($"{CustomMatDir}/MAT_URP_TerrainLit.mat", terrainLit != null ? terrainLit : urpLit);

        string layerPath = $"{CustomMatDir}/Sand_URP.terrainlayer";
        AssetDatabase.DeleteAsset(layerPath);
        var layer = new TerrainLayer
        {
            diffuseTexture = sandBase,
            normalMapTexture = sandNormal,
            tileSize = new Vector2(4f, 4f),
            normalScale = 1f,
            smoothness = 0.18f,
            metallic = 0f
        };
        AssetDatabase.CreateAsset(layer, layerPath);
        assets.sandTerrainLayer = layer;

        // 6. URP Underwater Post-Processing Volume Profile
        string profilePath = $"{SettingsDir}/Underwater_URP_VolumeProfile.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.95f);
        bloom.intensity.Override(0.32f);
        bloom.scatter.Override(0.65f);

        var colorAdj = profile.Add<ColorAdjustments>(true);
        colorAdj.postExposure.Override(0.15f);
        colorAdj.contrast.Override(12f);
        colorAdj.saturation.Override(14f);

        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.2f);
        vignette.smoothness.Override(0.45f);

        EditorUtility.SetDirty(profile);
        assets.volumeProfile = profile;

        AssetDatabase.SaveAssets();
        return assets;
    }

    private static void GenerateSeamlessCausticsPng(string assetPath, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        const int cellGrid = 5;
        Vector2[,] pts = new Vector2[cellGrid, cellGrid];
        for (int cy = 0; cy < cellGrid; cy++)
        {
            for (int cx = 0; cx < cellGrid; cx++)
            {
                float seed = cx * 12.9898f + cy * 78.233f + 3.1f;
                float jx = Mathf.Abs(Mathf.Sin(seed) * 43758.5453f) % 1f;
                float jy = Mathf.Abs(Mathf.Sin(seed * 1.73f) * 23421.631f) % 1f;
                pts[cx, cy] = new Vector2(cx + 0.15f + jx * 0.7f, cy + 0.15f + jy * 0.7f);
            }
        }

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float gx = (x / (float)size) * cellGrid;
                float gy = (y / (float)size) * cellGrid;

                float d1 = 99f;
                float d2 = 99f;
                int ix = Mathf.FloorToInt(gx);
                int iy = Mathf.FloorToInt(gy);

                for (int oy = -1; oy <= 1; oy++)
                {
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        int wx = (ix + ox + cellGrid) % cellGrid;
                        int wy = (iy + oy + cellGrid) % cellGrid;
                        Vector2 p = pts[wx, wy] + new Vector2((ix + ox) - wx, (iy + oy) - wy);
                        float d = Vector2.Distance(new Vector2(gx, gy), p);
                        if (d < d1) { d2 = d1; d1 = d; }
                        else if (d < d2) { d2 = d; }
                    }
                }

                // Bright caustic ridge along Voronoi cell boundaries (d2 - d1 near 0), soft lit base 0.65..1.0
                float edge = Mathf.Clamp01(1f - (d2 - d1) * 2.6f);
                float ridge = Mathf.Pow(edge, 2.4f);
                float val = Mathf.Lerp(0.64f, 1.0f, ridge);
                tex.SetPixel(x, y, new Color(val, val, val, val));
            }
        }

        tex.Apply();
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    private static void ConfigureRepeatTexture(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null && importer.wrapMode != TextureWrapMode.Repeat)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
        }
    }

    private static Mesh LoadFirstMeshFromFbx(string fbxPath)
    {
        UnityEngine.Object[] all = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        foreach (var obj in all)
        {
            if (obj is Mesh m && !m.name.StartsWith("__preview"))
            {
                return m;
            }
        }
        return AssetDatabase.LoadAssetAtPath<Mesh>(fbxPath);
    }

    private static Material CreateOrReplaceMaterial(string path, Shader shader)
    {
        AssetDatabase.DeleteAsset(path);
        var mat = new Material(shader);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private static void CleanSecondaryScene(string scenePath)
    {
        if (!File.Exists(scenePath)) return;
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        StripMissingAndHdrpComponentsInScene(scene);

        foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (l.type == LightType.Directional && l.intensity > 10f)
            {
                l.intensity = 1.5f;
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void UpgradeMainScene(string scenePath, UnderwaterAssets uwAssets)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        StripMissingAndHdrpComponentsInScene(scene);

        List<GameObject> allObjects = GetAllSceneObjects(scene);

        // 1. Configure Directional Light with Underwater Sunlight + Caustics Cookie
        Light sunLight = null;
        foreach (var go in allObjects)
        {
            if (go.name == "Underwater Fill Light") continue;
            var l = go.GetComponent<Light>();
            if (l != null && l.type == LightType.Directional)
            {
                sunLight = l;
                l.useColorTemperature = false;
                l.color = new Color(0.82f, 0.97f, 1.0f, 1f);
                l.intensity = 1.75f;
                l.shadows = LightShadows.Soft;
                l.shadowStrength = 0.58f;

                var lightData = go.GetComponent<UniversalAdditionalLightData>();
                if (lightData == null) lightData = go.AddComponent<UniversalAdditionalLightData>();

                if (uwAssets.causticsTex != null)
                {
                    l.cookie = uwAssets.causticsTex;
                    lightData.lightCookieSize = new Vector2(6.5f, 6.5f);
                }
                EditorUtility.SetDirty(go);
                break;
            }
        }

        // Add soft camera-side underwater water-scatter fill light so fish colors & rocks aren't backlit-dark
        GameObject fillGo = GameObject.Find("Underwater Fill Light");
        if (fillGo == null)
        {
            fillGo = new GameObject("Underwater Fill Light");
            if (sunLight != null && sunLight.transform.parent != null)
            {
                fillGo.transform.SetParent(sunLight.transform.parent, false);
            }
        }
        fillGo.transform.rotation = Quaternion.Euler(36f, 42f, 0f);
        var fillLight = fillGo.GetComponent<Light>();
        if (fillLight == null) fillLight = fillGo.AddComponent<Light>();
        fillLight.type = LightType.Directional;
        fillLight.useColorTemperature = false;
        fillLight.color = new Color(0.48f, 0.84f, 0.96f, 1f);
        fillLight.intensity = 0.75f;
        fillLight.shadows = LightShadows.None;
        if (fillGo.GetComponent<UniversalAdditionalLightData>() == null)
        {
            fillGo.AddComponent<UniversalAdditionalLightData>();
        }
        EditorUtility.SetDirty(fillGo);

        // Disable leftover HDRP reflection probes whose baked HDRP cubemaps can darken metallic/rock surfaces
        foreach (var go in allObjects)
        {
            var rp = go.GetComponent<ReflectionProbe>();
            if (rp != null)
            {
                rp.mode = ReflectionProbeMode.Realtime;
                rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                rp.intensity = 0.75f;
                EditorUtility.SetDirty(rp);
            }
        }

        // 2. Configure Main Camera for URP Underwater
        Color fogColor = new Color(0.045f, 0.28f, 0.42f, 1f);
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = fogColor;
            mainCam.allowHDR = true;
            mainCam.allowMSAA = true;

            var camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            EditorUtility.SetDirty(mainCam.gameObject);
        }

        // 3. Configure URP Global Volume & UnderwaterAtmosphere controller
        bool configuredGlobalVolume = false;
        foreach (var go in allObjects)
        {
            if (go.name == "Waterline Custom Pass Post Process" || go.name == "Water Sample Description" || go.name == "Local Volume")
            {
                go.SetActive(false);
                continue;
            }

            var vol = go.GetComponent<Volume>();
            if (vol != null && !configuredGlobalVolume)
            {
                vol.isGlobal = true;
                vol.sharedProfile = uwAssets.volumeProfile;
                vol.weight = 1f;
                configuredGlobalVolume = true;

                var atm = go.GetComponent<UnderwaterAtmosphere>();
                if (atm == null) atm = go.AddComponent<UnderwaterAtmosphere>();
                atm.underwaterFogColor = fogColor;
                atm.fogDensity = 0.042f;
                atm.sunLight = sunLight;
                atm.ApplyAtmosphere();
                EditorUtility.SetDirty(go);
            }
        }

        // 4. Configure Overhead Water Surface Plane (visible from underwater)
        foreach (var go in allObjects)
        {
            if (go.name == "Water")
            {
                Vector3 pos = go.transform.position;
                go.transform.position = new Vector3(0f, pos.y, 0f);
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = new Vector3(14f, 1f, 14f); // 140m x 140m Unity Plane

                var col = go.GetComponent<Collider>();
                if (col != null) col.enabled = false;

                var mf = go.GetComponent<MeshFilter>();
                if (mf == null) mf = go.AddComponent<MeshFilter>();
                GameObject tempPlane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                mf.sharedMesh = tempPlane.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.DestroyImmediate(tempPlane);

                var mr = go.GetComponent<MeshRenderer>();
                if (mr == null) mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = uwAssets.waterSurfaceMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                EditorUtility.SetDirty(go);
            }
        }

        // 5. Configure Seabed Terrain with URP Terrain/Lit + Sand TerrainLayer
        foreach (var go in allObjects)
        {
            var terrain = go.GetComponent<Terrain>();
            if (terrain != null)
            {
                terrain.materialTemplate = uwAssets.terrainMat;
                if (terrain.terrainData != null && uwAssets.sandTerrainLayer != null)
                {
                    terrain.terrainData.terrainLayers = new[] { uwAssets.sandTerrainLayer };
                    EditorUtility.SetDirty(terrain.terrainData);
                }
                EditorUtility.SetDirty(terrain);
            }
        }

        // 6. Replace 5 VFX_BubblesStream objects with WebGL-compatible ParticleSystems
        foreach (var go in allObjects)
        {
            if (go == null) continue;
            if (go.name.StartsWith("VFX_BubblesStream"))
            {
                ClearChildren(go.transform);
                SetupBubbleParticleSystem(go, uwAssets.bubbleMat);
                EditorUtility.SetDirty(go);
            }
        }

        // 7. Replace 3 VFXG_Alga objects with exact HDRP VFXG_Alga helical 3D Kelp patches
        foreach (var go in allObjects)
        {
            if (go == null) continue;
            if (go.name.StartsWith("VFXG_Alga"))
            {
                ClearChildren(go.transform);
                SetupKelpCluster(go, uwAssets.algaMesh, uwAssets.kelpMats);
                EditorUtility.SetDirty(go);
            }
        }

        // 8. Replace 2 VFXG_FakeBoids_Fish objects with CPU-animated WebGL Fish Schools
        int schoolIdx = 0;
        foreach (var go in allObjects)
        {
            if (go == null) continue;
            if (go.name.StartsWith("VFXG_FakeBoids_Fish"))
            {
                ClearChildren(go.transform);
                SetupFishSchool(go, uwAssets.schoolFishMesh, uwAssets.schoolFishMat, schoolIdx++);
                EditorUtility.SetDirty(go);
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[URP WebGL Migrator] Upgraded & saved main scene: {scenePath}");
    }

    private static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.DestroyImmediate(parent.GetChild(i).gameObject);
        }
    }

    private static void SetupBubbleParticleSystem(GameObject go, Material bubbleMat)
    {
        go.transform.localScale = Vector3.one;

        var ps = go.GetComponent<ParticleSystem>();
        if (ps == null) ps = go.AddComponent<ParticleSystem>();

        var psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = bubbleMat;
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.shadowCastingMode = ShadowCastingMode.Off;
        psr.receiveShadows = false;

        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 4.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.095f);
        main.gravityModifier = -0.07f; // gentle upward buoyancy
        main.maxParticles = 90;

        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 14f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 7f;
        shape.radius = 0.12f;
        // Point cone straight upward in world/local Y (ParticleSystem default cone points along local +Z, so rotate -90 X)
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.85f;
        noise.scrollSpeed = 0.4f;
        noise.quality = ParticleSystemNoiseQuality.Medium;

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.85f, 0.12f),
                new GradientAlphaKey(0.8f, 0.82f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colLife.color = new ParticleSystem.MinMaxGradient(grad);
    }

    private static void SetupKelpCluster(GameObject go, Mesh algaMesh, Material[] kelpMats)
    {
        if (algaMesh == null || kelpMats == null || kelpMats.Length == 0) return;

        // Restore exact original VFXG_Alga parent transform scale from HDRP Open This Scene.unity
        go.transform.localScale = new Vector3(0.47f, 0.4947369f, 0.47f);

        Terrain activeTerrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
        Physics.SyncTransforms();

        // VFXG_Alga.vfx spawns 100 stems inside a 10x0x10 local box, projected onto seabed/props,
        // with scale = (0.4, Random(1.0, 1.8), 0.4) * size where size = Random(0.25, 1.0), angleY = Random(-180, 180)
        int stemCount = 90;
        uint rngState = (uint)(Mathf.Abs(Mathf.RoundToInt(go.transform.position.x * 1000f + go.transform.position.z * 3137f)) + 155);

        for (int i = 0; i < stemCount; i++)
        {
            float rx = NextHash01(ref rngState);
            float rz = NextHash01(ref rngState);
            float rSize = NextHash01(ref rngState);
            float rScaleY = NextHash01(ref rngState);
            float rYaw = NextHash01(ref rngState);

            // Local position inside [-5, +5] x [-5, +5] OrientedBox from VFXG_Alga.vfx
            float localX = Mathf.Lerp(-5f, 5f, rx);
            float localZ = Mathf.Lerp(-5f, 5f, rz);

            Vector3 worldCandidate = go.transform.TransformPoint(new Vector3(localX, 0f, localZ));
            float groundY = worldCandidate.y;

            if (activeTerrain != null)
            {
                groundY = activeTerrain.SampleHeight(worldCandidate) + activeTerrain.transform.position.y;
            }

            Vector3 snappedLocal = go.transform.InverseTransformPoint(new Vector3(worldCandidate.x, groundY - 0.015f, worldCandidate.z));

            var child = new GameObject($"KelpStem_{i}");
            child.transform.SetParent(go.transform, false);
            child.transform.localPosition = snappedLocal;

            float yaw = Mathf.Lerp(-180f, 180f, rYaw);
            child.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

            float size = Mathf.Lerp(0.25f, 1.0f, rSize);
            float scaleY = Mathf.Lerp(1.0f, 1.8f, rScaleY);
            child.transform.localScale = new Vector3(0.4f * size, scaleY * size, 0.4f * size);

            var mf = child.AddComponent<MeshFilter>();
            mf.sharedMesh = algaMesh;
            var mr = child.AddComponent<MeshRenderer>();
            mr.sharedMaterial = kelpMats[i % kelpMats.Length];
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private static float NextHash01(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0x00FFFFFFu) / (float)0x01000000u;
    }

    private static void SetupFishSchool(GameObject go, Mesh fishMesh, Material fishMat, int schoolIdx)
    {
        if (fishMesh == null) return;

        go.transform.localScale = Vector3.one;
        float maxDim = Mathf.Max(0.01f, Mathf.Max(fishMesh.bounds.size.x, Mathf.Max(fishMesh.bounds.size.y, fishMesh.bounds.size.z)));
        float normalizedScale = 0.14f / maxDim;

        var school = go.GetComponent<UnderwaterFishSchool>();
        if (school == null) school = go.AddComponent<UnderwaterFishSchool>();
        school.radiusX = 1.45f + schoolIdx * 0.35f;
        school.radiusZ = 1.25f + schoolIdx * 0.25f;
        school.verticalRange = 0.45f;
        school.swimSpeed = 0.52f;
        school.clockwise = (schoolIdx % 2 == 0) ? 1f : -1f;

        int fishCount = 14;
        for (int i = 0; i < fishCount; i++)
        {
            float seed = (i + 1) * 1.6180339f;
            float phase = (i / (float)fishCount) * Mathf.PI * 2f + Mathf.Sin(seed) * 0.4f;
            float rMult = 0.55f + (Mathf.Sin(seed * 2.3f) * 0.5f + 0.5f) * 0.5f;
            float yOff = Mathf.Cos(seed * 3.1f) * school.verticalRange;

            float rx = school.radiusX * rMult;
            float rz = school.radiusZ * rMult;

            var child = new GameObject($"SchoolFish_{i}");
            child.transform.SetParent(go.transform, false);
            child.transform.localPosition = new Vector3(Mathf.Cos(phase) * rx, yOff, Mathf.Sin(phase) * rz);

            Vector3 tangent = new Vector3(-Mathf.Sin(phase) * rx * school.clockwise, 0f, Mathf.Cos(phase) * rz * school.clockwise);
            if (tangent.sqrMagnitude > 0.0001f)
            {
                child.transform.localRotation = Quaternion.LookRotation(tangent.normalized, Vector3.up);
            }

            float sizeVar = normalizedScale * (0.82f + (Mathf.Sin(seed * 5.1f) * 0.5f + 0.5f) * 0.36f);
            child.transform.localScale = new Vector3(sizeVar, sizeVar, sizeVar);

            var mf = child.AddComponent<MeshFilter>();
            mf.sharedMesh = fishMesh;
            var mr = child.AddComponent<MeshRenderer>();
            mr.sharedMaterial = fishMat;
        }
    }

    private static void StripMissingAndHdrpComponentsInScene(Scene scene)
    {
        List<GameObject> all = GetAllSceneObjects(scene);
        int strippedMissing = 0;
        int strippedVfx = 0;

        foreach (var go in all)
        {
            strippedMissing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);

            // Also remove any VisualEffect / VFXRenderer components if VFX Graph assembly is still loaded
            Component[] comps = go.GetComponents<Component>();
            for (int i = comps.Length - 1; i >= 0; i--)
            {
                var c = comps[i];
                if (c == null) continue;
                string fullName = c.GetType().FullName ?? "";
                if (fullName.Contains("VFX") || fullName.Contains("VisualEffect") || fullName.Contains("HighDefinition"))
                {
                    UnityEngine.Object.DestroyImmediate(c);
                    strippedVfx++;
                }
            }
        }

        // Repeat once in case removing VFXRenderer after VisualEffect had dependency order
        foreach (var go in all)
        {
            strippedMissing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);

            // Replace any null material slots (e.g. former DefaultHDMaterial on disabled boundary Cube) with URP default material
            var r = go.GetComponent<Renderer>();
            if (r != null && GraphicsSettings.defaultRenderPipeline != null && GraphicsSettings.defaultRenderPipeline.defaultMaterial != null)
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null)
                    {
                        mats[i] = GraphicsSettings.defaultRenderPipeline.defaultMaterial;
                        changed = true;
                    }
                }
                if (changed)
                {
                    r.sharedMaterials = mats;
                    EditorUtility.SetDirty(r);
                }
            }
        }

        Debug.Log($"[URP WebGL Migrator] Scene '{scene.name}' cleaned: {strippedMissing} missing components removed, {strippedVfx} VFX/HDRP components removed.");
    }

    private static List<GameObject> GetAllSceneObjects(Scene scene)
    {
        var list = new List<GameObject>();
        foreach (var root in scene.GetRootGameObjects())
        {
            CollectRecursive(root.transform, list);
        }
        return list;
    }

    private static void CollectRecursive(Transform t, List<GameObject> list)
    {
        list.Add(t.gameObject);
        for (int i = 0; i < t.childCount; i++)
        {
            CollectRecursive(t.GetChild(i), list);
        }
    }

    private static void ConfigureBuildAndWebGLSettings()
    {
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene("Assets/Scene/Open This Scene.unity", true),
            new EditorBuildSettingsScene("Assets/Scene/Demos/Etc/OutdoorsScene.unity", false)
        };

        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
        PlayerSettings.runInBackground = true;

        Debug.Log("[URP WebGL Migrator] Updated EditorBuildSettings (Open This Scene = primary) & WebGL PlayerSettings.");
    }

    private static void VerifyAndRenderScreenshots(string scenePath)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        List<GameObject> all = GetAllSceneObjects(scene);

        int rendererCount = 0;
        int errorShaderCount = 0;
        int missingComponentCount = 0;

        foreach (var go in all)
        {
            missingComponentCount += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);

            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                rendererCount++;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader")
                    {
                        string sName = (m != null && m.shader != null) ? m.shader.name : "NULL_MATERIAL_OR_SHADER";
                        Debug.LogError($"[VERIFY FAIL] Pink/Error shader on '{go.name}': {sName}");
                        errorShaderCount++;
                    }
                }
            }
        }

        Debug.Log($"[VERIFY SUMMARY] Total Renderers in '{scene.name}': {rendererCount}, Pink/Error Shaders: {errorShaderCount}, Missing Scripts: {missingComponentCount}");

        if (errorShaderCount > 0)
        {
            throw new Exception($"Verification failed: {errorShaderCount} materials still have pink/error shaders!");
        }

        // Simulate prewarmed bubbles so they are visible in static verification render too
        foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            ps.Simulate(2.5f, true, true);
        }

        // Render Main Camera screenshot
        Camera mainCam = Camera.main;
        if (mainCam != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
        {
            string outMain = Path.GetFullPath("Temp/urp_verify_maincam.png");
            RenderCameraToPng(mainCam, outMain, 1280, 720);
            Debug.Log($"[VERIFY RENDER] Saved Main Camera screenshot to: {outMain}");

            // Also render a close-up of the custom Powder Blue Tang fish to verify fishmask.shadergraph
            var cp = UnityEngine.Object.FindFirstObjectByType<ColorPicker>(FindObjectsInactive.Include);
            if (cp != null && cp.fishRenderer != null)
            {
                // Apply vivid cyan-gold test color via MaterialPropertyBlock just like ColorPicker.Start()
                var mpb = new MaterialPropertyBlock();
                cp.fishRenderer.GetPropertyBlock(mpb);
                mpb.SetColor("_FishColor", new Color(1.0f, 0.45f, 0.15f, 1f));
                cp.fishRenderer.SetPropertyBlock(mpb);

                Bounds b = cp.fishRenderer.bounds;
                var tempCamGo = new GameObject("__VerifyFishCam");
                var tempCam = tempCamGo.AddComponent<Camera>();
                tempCam.CopyFrom(mainCam);
                tempCam.fieldOfView = 45f;

                Vector3 offset = (cp.fishRenderer.transform.right * 0.85f) + (Vector3.up * 0.22f) + (cp.fishRenderer.transform.forward * 0.35f);
                if (offset.sqrMagnitude < 0.1f) offset = new Vector3(0.85f, 0.25f, -0.5f);
                tempCam.transform.position = b.center + offset.normalized * Mathf.Max(0.95f, b.extents.magnitude * 2.3f);
                tempCam.transform.LookAt(b.center);

                var addData = tempCamGo.AddComponent<UniversalAdditionalCameraData>();
                addData.renderPostProcessing = true;

                string outFish = Path.GetFullPath("Temp/urp_verify_fish_closeup.png");
                RenderCameraToPng(tempCam, outFish, 1280, 720);
                Debug.Log($"[VERIFY RENDER] Saved Fish Close-up screenshot to: {outFish}");

                UnityEngine.Object.DestroyImmediate(tempCamGo);
            }

            // Also render a close-up of the Sunken Boat & Algae stems to verify 360-degree helical leaf spiral
            GameObject boatGo = GameObject.Find("Sunken Boat");
            if (boatGo != null)
            {
                var kelpCamGo = new GameObject("__VerifyKelpCam");
                var kelpCam = kelpCamGo.AddComponent<Camera>();
                kelpCam.CopyFrom(mainCam);
                kelpCam.fieldOfView = 42f;
                kelpCam.transform.position = boatGo.transform.position + new Vector3(-0.75f, 0.72f, -0.85f);
                kelpCam.transform.LookAt(boatGo.transform.position + new Vector3(0.15f, 0.15f, 0.1f));
                var addData = kelpCamGo.AddComponent<UniversalAdditionalCameraData>();
                addData.renderPostProcessing = true;

                string outKelp = Path.GetFullPath("Temp/urp_verify_kelp_closeup.png");
                RenderCameraToPng(kelpCam, outKelp, 960, 720);
                Debug.Log($"[VERIFY RENDER] Saved Kelp Close-up screenshot to: {outKelp}");

                UnityEngine.Object.DestroyImmediate(kelpCamGo);
            }
        }
    }

    private static void RenderCameraToPng(Camera cam, string outPath, int width, int height)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        var prevTarget = cam.targetTexture;
        var prevActive = RenderTexture.active;

        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();

        cam.targetTexture = prevTarget;
        RenderTexture.active = prevActive;
        UnityEngine.Object.DestroyImmediate(rt);

        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }
}
