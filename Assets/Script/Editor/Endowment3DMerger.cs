using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class Endowment3DMerger
{
    private const string OpenScenePath = "Assets/Scene/Open This Scene.unity";
    private const string UrpAssetPath = "Assets/Shader and Settings/Settings/URP_WebGL_PipelineAsset.asset";
    private const string VolumeProfilePath = "Assets/Shader and Settings/Settings/Underwater_URP_VolumeProfile.asset";

    private static readonly string[] BuildScenePaths =
    {
        "Assets/Scene/Login.unity",
        "Assets/Scene/MainMenu.unity",
        "Assets/Scene/Aquarium.unity",
        "Assets/Scene/Store.unity",
        "Assets/Scene/BigAquarium.unity"
    };

    [MenuItem("Tools/Endowment 3D/Run Full 3D Merge & Verification")]
    public static void RunMergeAndVerify()
    {
        Debug.Log("=== [Endowment3DMerger] Starting Full 3D Merge & Verification ===");

        EnsureUrpPipelineActive();
        FixBrokenAndHdrpMaterials();
        EnsureSchoolFishBrightUnderwaterLit();
        EnsureAudioManagerResource();

        UpgradeAquarium3DScene("Assets/Scene/Aquarium.unity");
        UpgradeBigAquarium3DScene("Assets/Scene/BigAquarium.unity");

        ValidateAndSaveStandardScene("Assets/Scene/Login.unity");
        ValidateAndSaveStandardScene("Assets/Scene/MainMenu.unity");
        ValidateAndSaveStandardScene("Assets/Scene/Store.unity");

        ConfigureBuildSettingsAndWebGL();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        VerifyAllScenesAndRenderScreenshots();

        Debug.Log("=== [Endowment3DMerger] Full 3D Merge & Verification Completed Successfully ===");
    }

    private static void EnsureUrpPipelineActive()
    {
        var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urpAsset == null)
        {
            throw new Exception($"Missing URP Pipeline Asset at {UrpAssetPath}");
        }

        GraphicsSettings.defaultRenderPipeline = urpAsset;
        int currentQuality = QualitySettings.GetQualityLevel();
        string[] names = QualitySettings.names;
        for (int i = 0; i < names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = urpAsset;
        }
        if (currentQuality >= 0 && currentQuality < names.Length)
        {
            QualitySettings.SetQualityLevel(currentQuality, false);
        }

        Debug.Log("[Endowment3DMerger] Verified URP WebGL Pipeline Asset across Graphics & Quality settings.");
    }

    private static void FixBrokenAndHdrpMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        int fixedCount = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;

            string shaderName = mat.shader != null ? mat.shader.name : "NULL";
            if (mat.shader == null || shaderName == "Hidden/InternalErrorShader" || shaderName.StartsWith("HDRP/"))
            {
                mat.shader = urpLit;
                mat.renderQueue = -1;
                EditorUtility.SetDirty(mat);
                fixedCount++;
            }
            else if (mat.renderQueue == 2225)
            {
                mat.renderQueue = -1;
                EditorUtility.SetDirty(mat);
            }
        }

        if (fixedCount > 0)
        {
            AssetDatabase.SaveAssets();
        }
        Debug.Log($"[Endowment3DMerger] Checked all materials in Assets/. Fixed broken/HDRP materials: {fixedCount}");
    }

    private static void EnsureAudioManagerResource()
    {
        GameObject existing = Resources.Load<GameObject>("AudioManager");
        if (existing != null && existing.GetComponent<AudioManager>() != null)
        {
            Debug.Log("[Endowment3DMerger] Verified Resources/AudioManager.prefab exists.");
            return;
        }

        SetupAudioTool.SetupAudio();
        AssetDatabase.SaveAssets();
    }

    private static void UpgradeAquarium3DScene(string scenePath)
    {
        Scene targetScene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        PrepareSceneFor3DUnderwater(targetScene);

        CloneUnderwaterEnvironmentIntoScene(targetScene, out Camera mainCam, out Light sunLight, out UnderwaterAtmosphere atm);

        // Configure Personal Aquarium 3D Camera (framed nicely toward sunken boat, treasure, kelp, & center swim zone)
        if (mainCam != null)
        {
            mainCam.transform.position = new Vector3(-2.65f, -0.32f, -2.18f);
            mainCam.transform.rotation = Quaternion.Euler(13.5f, 48.5f, 0f);
            mainCam.fieldOfView = 75f;
            mainCam.nearClipPlane = 0.08f;
            mainCam.farClipPlane = 100f;
            mainCam.cullingMask = -1;
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.045f, 0.28f, 0.42f, 1f);
            mainCam.allowHDR = true;
            mainCam.allowMSAA = true;

            var camData = mainCam.GetComponent<UniversalAdditionalCameraData>() ?? mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var raycaster = mainCam.GetComponent<PhysicsRaycaster>() ?? mainCam.gameObject.AddComponent<PhysicsRaycaster>();
            raycaster.eventMask = -1;

            var zoom = mainCam.GetComponent<CameraZoomTransition>() ?? mainCam.gameObject.AddComponent<CameraZoomTransition>();
            zoom.use3DPerspectiveMode = true;
            zoom.zoomOutPos3D = new Vector3(-3.85f, 0.12f, -3.35f);
            zoom.zoomOutRotEuler3D = new Vector3(14.5f, 48.5f, 0f);
            zoom.zoomOutFov3D = 76f;

            EditorUtility.SetDirty(mainCam.gameObject);
        }

        if (atm != null)
        {
            atm.sunLight = sunLight;
            atm.ApplyAtmosphere();
            EditorUtility.SetDirty(atm.gameObject);
        }

        // Disable opaque 2D Canvas backdrop so the 3D Underwater World fills the viewport
        Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        if (canvas != null)
        {
            Transform bg = canvas.transform.Find("background");
            if (bg != null)
            {
                bg.gameObject.SetActive(false);
                EditorUtility.SetDirty(bg.gameObject);
            }

            Transform smallBtn = canvas.transform.Find("Btn_smallAquarium");
            if (smallBtn != null)
            {
                smallBtn.gameObject.SetActive(false);
                EditorUtility.SetDirty(smallBtn.gameObject);
            }
        }

        // Configure player fish components for native 3D underwater swimming
        FishMovement fishMov = UnityEngine.Object.FindFirstObjectByType<FishMovement>(FindObjectsInactive.Include);
        if (fishMov != null)
        {
            var img = fishMov.GetComponent<Image>();
            if (img != null)
            {
                img.enabled = false;
                img.raycastTarget = false;
            }

            var soMov = new SerializedObject(fishMov);
            SetBool(soMov, "useFull3DWorldMode", true);
            SetVector3(soMov, "swimVolumeCenter3D", new Vector3(-0.30f, -0.25f, 0.25f));
            SetVector3(soMov, "swimVolumeSize3D", new Vector3(4.6f, 1.65f, 4.0f));
            SetFloat(soMov, "moveSpeedMin3D", 0.52f);
            SetFloat(soMov, "moveSpeedMax3D", 1.18f);
            SetFloat(soMov, "terrainClearance3D", 0.42f);
            SetFloat(soMov, "maxWaterY3D", 1.55f);
            soMov.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fishMov);
        }

        Fish3DView fishView = UnityEngine.Object.FindFirstObjectByType<Fish3DView>(FindObjectsInactive.Include);
        if (fishView != null)
        {
            fishView.useFull3DWorldMode = true;
            fishView.world3DScaleFactor = 0.0095f;
            EditorUtility.SetDirty(fishView);
        }

        // Configure AlgaeSpawner for clickable 3D seabed algae
        AlgaeSpawner algaeSpawner = UnityEngine.Object.FindFirstObjectByType<AlgaeSpawner>(FindObjectsInactive.Include);
        if (algaeSpawner != null)
        {
            algaeSpawner.useFull3DWorldMode = true;
            algaeSpawner.seabedSpawnCenter3D = new Vector3(-0.55f, -1.55f, -0.20f);
            algaeSpawner.seabedSpawnAreaXZ = new Vector2(3.6f, 2.6f);
            algaeSpawner.clumpScale3D = 0.44f;
            EditorUtility.SetDirty(algaeSpawner);
        }

        EnsureEventSystemPresent(targetScene);
        EditorSceneManager.MarkSceneDirty(targetScene);
        EditorSceneManager.SaveScene(targetScene);
        Debug.Log($"[Endowment3DMerger] Upgraded & saved 3D Personal Aquarium: {scenePath}");
    }

    private static void UpgradeBigAquarium3DScene(string scenePath)
    {
        Scene targetScene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        PrepareSceneFor3DUnderwater(targetScene);

        CloneUnderwaterEnvironmentIntoScene(targetScene, out Camera mainCam, out Light sunLight, out UnderwaterAtmosphere atm);

        // Panoramic 3D reef view for 15 communal donor fish
        if (mainCam != null)
        {
            mainCam.transform.position = new Vector3(-3.85f, 0.12f, -3.35f);
            mainCam.transform.rotation = Quaternion.Euler(14.5f, 48.5f, 0f);
            mainCam.fieldOfView = 76f;
            mainCam.nearClipPlane = 0.08f;
            mainCam.farClipPlane = 110f;
            mainCam.cullingMask = -1;
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.045f, 0.28f, 0.42f, 1f);
            mainCam.allowHDR = true;
            mainCam.allowMSAA = true;

            var camData = mainCam.GetComponent<UniversalAdditionalCameraData>() ?? mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            EditorUtility.SetDirty(mainCam.gameObject);
        }

        if (atm != null)
        {
            atm.sunLight = sunLight;
            atm.fogDensity = 0.036f; // Slightly clearer distant visibility for 15 communal fish
            atm.ApplyAtmosphere();
            EditorUtility.SetDirty(atm.gameObject);
        }

        // Disable opaque 2D fullscreen backdrop under Canvas if present
        Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        if (canvas != null)
        {
            Transform bgImg = canvas.transform.Find("Image");
            if (bgImg != null)
            {
                bgImg.gameObject.SetActive(false);
                EditorUtility.SetDirty(bgImg.gameObject);
            }
        }

        BigAquariumManager mgr = UnityEngine.Object.FindFirstObjectByType<BigAquariumManager>(FindObjectsInactive.Include);
        if (mgr != null)
        {
            mgr.useFull3DWorldMode = true;
            mgr.swimVolumeCenter3D = new Vector3(0.30f, -0.15f, 1.00f);
            mgr.swimVolumeSize3D = new Vector3(9.2f, 2.15f, 7.4f);
            mgr.fishScale3D = 0.0068f;
            EditorUtility.SetDirty(mgr);
        }

        BigAquariumSearchController searchCtrl = UnityEngine.Object.FindFirstObjectByType<BigAquariumSearchController>(FindObjectsInactive.Include);
        if (searchCtrl != null)
        {
            searchCtrl.useFull3DWorldMode = true;
            searchCtrl.cam3D = mainCam;
            searchCtrl.overviewFov3D = 76f;
            searchCtrl.inspectFov3D = 55f;
            searchCtrl.inspectDistance3D = 1.65f;
            EditorUtility.SetDirty(searchCtrl);
        }

        EnsureEventSystemPresent(targetScene);
        EditorSceneManager.MarkSceneDirty(targetScene);
        EditorSceneManager.SaveScene(targetScene);
        Debug.Log($"[Endowment3DMerger] Upgraded & saved 3D Big Aquarium: {scenePath}");
    }

    private static void ValidateAndSaveStandardScene(string scenePath)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        StripMissingComponentsInScene(scene);

        foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var data = c.GetComponent<UniversalAdditionalCameraData>() ?? c.gameObject.AddComponent<UniversalAdditionalCameraData>();
            data.SetRenderer(0);
            EditorUtility.SetDirty(c.gameObject);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void EnsureSchoolFishBrightUnderwaterLit()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>("Assets/Material/Environment/MyAsset/urp_webgl/Materials/MAT_URP_SchoolFish.mat");
        if (m != null)
        {
            m.SetColor("_BaseColor", new Color(0.95f, 0.99f, 1.0f, 1f));
            m.SetColor("_EmissionColor", new Color(0.22f, 0.42f, 0.48f, 1f));
            m.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
        }
    }

    private static void PrepareSceneFor3DUnderwater(Scene scene)
    {
        StripMissingComponentsInScene(scene);

        List<GameObject> roots = new List<GameObject>(scene.GetRootGameObjects());
        foreach (var go in roots)
        {
            if (go == null) continue;
            string n = go.name;
            if (n == "PrototypeEnvironment" ||
                n == "2d camera" ||
                n == "3d camera" ||
                n == "Main Camera" ||
                n == "Global Light 2D" ||
                n == "Underwater3DWorld")
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }

    private static void CloneUnderwaterEnvironmentIntoScene(Scene targetScene, out Camera mainCam, out Light sunLight, out UnderwaterAtmosphere atmosphere)
    {
        mainCam = null;
        sunLight = null;
        atmosphere = null;

        Scene srcScene = EditorSceneManager.OpenScene(OpenScenePath, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(targetScene);

        GameObject envRoot = new GameObject("Underwater3DWorld");
        SceneManager.MoveGameObjectToScene(envRoot, targetScene);

        VolumeProfile volumeProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

        foreach (GameObject srcRoot in srcScene.GetRootGameObjects())
        {
            if (srcRoot == null) continue;
            string n = srcRoot.name;

            // Skip demo UI, legacy standalone fish, and disabled HDRP helper volumes from Open This Scene
            if (n == "Canvas" ||
                n == "EventSystem" ||
                n == "ColorPicker" ||
                n == "blue powder t3ang" ||
                n == "Fish" ||
                n == "Cube" ||
                n == "Waterline Custom Pass Post Process" ||
                n == "Water Sample Description" ||
                n == "Local Volume" ||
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
                continue;
            }

            GameObject clone = UnityEngine.Object.Instantiate(srcRoot);
            clone.name = srcRoot.name;
            SceneManager.MoveGameObjectToScene(clone, targetScene);
            clone.transform.SetParent(envRoot.transform, true);

            // Detect directional sun light & global volume atmosphere inside cloned hierarchy
            foreach (Light l in clone.GetComponentsInChildren<Light>(true))
            {
                if (l.type == LightType.Directional && l.gameObject.name != "Underwater Fill Light" && sunLight == null)
                {
                    sunLight = l;
                }
            }

            foreach (UnderwaterAtmosphere a in clone.GetComponentsInChildren<UnderwaterAtmosphere>(true))
            {
                atmosphere = a;
            }

            foreach (Volume v in clone.GetComponentsInChildren<Volume>(true))
            {
                if (volumeProfile != null)
                {
                    v.isGlobal = true;
                    v.sharedProfile = volumeProfile;
                    v.weight = 1f;
                }
            }
        }

        // Re-link UnderwaterAtmosphere.sunLight to cloned light in targetScene (not Open This Scene!)
        if (atmosphere != null && sunLight != null)
        {
            atmosphere.sunLight = sunLight;
            atmosphere.ApplyAtmosphere();
        }

        // Strip any missing scripts inside cloned hierarchy as well
        StripMissingComponentsInScene(targetScene);
        // If cloned Prefabs still carry missing scripts at asset/instance level, unpack prefab root cleanly
        foreach (Transform child in envRoot.transform)
        {
            StripMissingOrUnpackIfNeeded(child.gameObject);
        }

        EditorSceneManager.CloseScene(srcScene, true);
        SceneManager.SetActiveScene(targetScene);
    }

    private static void StripMissingOrUnpackIfNeeded(GameObject go)
    {
        if (go == null) return;
        int count = CountMissingRecursive(go.transform);
        if (count > 0)
        {
            if (PrefabUtility.IsPartOfAnyPrefab(go))
            {
                GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
                if (root != null) PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
            StripRecursive(go.transform);
        }
    }

    private static int CountMissingRecursive(Transform t)
    {
        int c = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
        for (int i = 0; i < t.childCount; i++) c += CountMissingRecursive(t.GetChild(i));
        return c;
    }

    private static void EnsureEventSystemPresent(Scene scene)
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

    private static void StripMissingComponentsInScene(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            StripRecursive(root.transform);
        }
    }

    private static void StripRecursive(Transform t)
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
            StripRecursive(t.GetChild(i));
        }
    }

    private static void ConfigureBuildSettingsAndWebGL()
    {
        var list = new List<EditorBuildSettingsScene>();
        foreach (string path in BuildScenePaths)
        {
            list.Add(new EditorBuildSettingsScene(path, true));
        }
        list.Add(new EditorBuildSettingsScene(OpenScenePath, false));
        EditorBuildSettings.scenes = list.ToArray();

        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
        PlayerSettings.runInBackground = true;

        Debug.Log("[Endowment3DMerger] Configured 6-scene BuildSettings & WebGL Linear/Wasm/Gzip settings.");
    }

    private static void VerifyAllScenesAndRenderScreenshots()
    {
        int totalErrors = 0;

        foreach (string scenePath in BuildScenePaths)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            int renderers = 0;
            int uiGraphics = 0;
            int pinkErrors = 0;
            int missingScripts = 0;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                VerifyRecursive(root.transform, ref renderers, ref uiGraphics, ref pinkErrors, ref missingScripts);
            }

            Debug.Log($"[VERIFY SUMMARY] Scene '{scene.name}': Renderers={renderers}, UIGraphics={uiGraphics}, Pink/ErrorShaders={pinkErrors}, MissingScripts={missingScripts}");
            totalErrors += pinkErrors + missingScripts;

            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                RenderScenePreviewPng(scene);
            }
        }

        if (totalErrors > 0)
        {
            throw new Exception($"Scene verification failed with {totalErrors} pink/error shaders or missing scripts!");
        }
    }

    private static void VerifyRecursive(Transform t, ref int renderers, ref int uiGraphics, ref int pinkErrors, ref int missingScripts)
    {
        int mCount = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
        if (mCount > 0)
        {
            Debug.LogError($"[VERIFY FAIL] MissingScript x{mCount} on '{GetHierarchyPath(t)}'");
            missingScripts += mCount;
        }

        Renderer r = t.GetComponent<Renderer>();
        if (r != null)
        {
            renderers++;
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader")
                {
                    Debug.LogError($"[VERIFY FAIL] Renderer '{t.name}' has broken/pink material shader.");
                    pinkErrors++;
                }
            }
        }

        Graphic g = t.GetComponent<Graphic>();
        if (g != null && g.material != null && (g.material.shader == null || g.material.shader.name == "Hidden/InternalErrorShader"))
        {
            Debug.LogError($"[VERIFY FAIL] UI Graphic '{t.name}' has broken/pink shader.");
            pinkErrors++;
        }
        else if (g != null)
        {
            uiGraphics++;
        }

        for (int i = 0; i < t.childCount; i++)
        {
            VerifyRecursive(t.GetChild(i), ref renderers, ref uiGraphics, ref pinkErrors, ref missingScripts);
        }
    }

    private static void RenderScenePreviewPng(Scene scene)
    {
        if (scene.name == "Aquarium")
        {
            RenderAquarium3DPreview();
            return;
        }
        if (scene.name == "BigAquarium")
        {
            RenderBigAquarium3DPreview();
            return;
        }
        if (scene.name == "Collection")
        {
            RenderCollection3DPreview();
            return;
        }

        Camera cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>(FindObjectsInactive.Exclude);
        if (cam == null) return;

        RenderWithOverlayCanvas(cam, Path.GetFullPath($"Temp/verify_{scene.name}.png"), 1280, 720);
    }

    private static void RenderAquarium3DPreview()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            ps.Simulate(2.5f, true, true);
        }

        FishVisualConfig cfg = FishVisualConfig.Instance;
        var tempObjects = new List<GameObject>();

        // 1. Spawn preview Legendary Marlin & Cowboy Hat directly in front of camera in 3D underwater scene
        if (cfg != null && cfg.tier4FishPrefab != null)
        {
            GameObject previewFish = UnityEngine.Object.Instantiate(cfg.tier4FishPrefab);
            previewFish.transform.position = new Vector3(-0.35f, -0.15f, 0.20f);
            previewFish.transform.rotation = Quaternion.Euler(-4f, 118f, 0f);
            Transform model = previewFish.transform.Find("Model") ?? previewFish.transform;
            float s = cfg.GetScaleForTier("Legendary") * 0.0095f;
            model.localScale = Vector3.one * s;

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

        // 2. Spawn preview sinking 3D Pellet
        GameObject pelletPrefab = Resources.Load<GameObject>("Food/FoodPellet3D");
        if (pelletPrefab != null)
        {
            GameObject pellet = UnityEngine.Object.Instantiate(pelletPrefab);
            pellet.transform.position = new Vector3(0.45f, 0.45f, -0.05f);
            pellet.transform.localScale = Vector3.one * 0.09f;
            tempObjects.Add(pellet);
        }

        // 3. Spawn 3 preview seabed clickable 3D dirty algae clumps
        AlgaeSpawner spawner = UnityEngine.Object.FindFirstObjectByType<AlgaeSpawner>();
        if (spawner != null)
        {
            Terrain t = Terrain.activeTerrain;
            Vector3[] spots =
            {
                new Vector3(-0.85f, -1.6f, -0.95f),
                new Vector3(0.25f, -1.6f, -0.55f),
                new Vector3(-1.65f, -1.6f, 0.15f)
            };
            Texture tex = null;
            if (spawner.algaePrefab != null && spawner.algaePrefab.GetComponent<Image>()?.sprite != null)
            {
                tex = spawner.algaePrefab.GetComponent<Image>().sprite.texture;
            }
            Shader sUnlit = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = new Material(sUnlit);
            mat.mainTexture = tex != null ? tex : Texture2D.whiteTexture;
            mat.color = new Color(0.75f, 0.98f, 0.72f, 1f);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mat.mainTexture);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.75f, 0.98f, 0.72f, 1f));

            foreach (Vector3 spot in spots)
            {
                Vector3 p = spot;
                if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y - 0.02f;
                GameObject clump = new GameObject("PreviewAlgae3D");
                clump.transform.position = p;
                clump.transform.localScale = Vector3.one * 0.44f;
                for (int i = 0; i < 3; i++)
                {
                    GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    q.transform.SetParent(clump.transform, false);
                    q.transform.localPosition = new Vector3(0f, 0.44f, 0f);
                    q.transform.localRotation = Quaternion.Euler(8f, i * 60f, 0f);
                    q.GetComponent<MeshRenderer>().sharedMaterial = mat;
                }
                tempObjects.Add(clump);
            }
        }

        RenderWithOverlayCanvas(cam, Path.GetFullPath("Temp/verify_Aquarium3D.png"), 1280, 720);

        foreach (var go in tempObjects)
        {
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }
    }

    private static void RenderBigAquarium3DPreview()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            ps.Simulate(2.5f, true, true);
        }

        FishVisualConfig cfg = FishVisualConfig.Instance;
        var tempObjects = new List<GameObject>();

        if (cfg != null)
        {
            GameObject[] tierPrefabs = { cfg.tier1FishPrefab, cfg.tier2FishPrefab, cfg.tier3FishPrefab, cfg.tier4FishPrefab };
            string[] tiers = { "Common", "Rare", "Epic", "Legendary" };
            Vector3[] positions =
            {
                new Vector3(-1.4f, 0.1f, 0.2f), new Vector3(-0.3f, 0.5f, 1.2f), new Vector3(1.1f, -0.2f, 0.6f),
                new Vector3(0.4f, 0.2f, -0.4f), new Vector3(-2.1f, 0.4f, 1.8f), new Vector3(2.2f, 0.3f, 1.9f),
                new Vector3(0.1f, -0.5f, 2.3f), new Vector3(-0.9f, 0.8f, 2.6f), new Vector3(1.5f, 0.7f, 2.9f),
                new Vector3(-2.6f, -0.1f, 0.9f), new Vector3(2.8f, -0.2f, 0.4f), new Vector3(0.7f, 0.9f, 1.1f),
                new Vector3(-1.1f, -0.4f, 3.2f), new Vector3(1.8f, 0.1f, 3.5f), new Vector3(0.0f, 0.25f, 0.5f)
            };

            for (int i = 0; i < 15; i++)
            {
                int tierIdx = i % 4;
                GameObject pf = tierPrefabs[tierIdx] ?? cfg.activeFish3DPrefab;
                if (pf == null) continue;
                GameObject f = UnityEngine.Object.Instantiate(pf);
                f.transform.position = positions[i];
                f.transform.rotation = Quaternion.Euler(0f, (i % 2 == 0) ? 75f : -105f, 0f);
                Transform m = f.transform.Find("Model") ?? f.transform;
                m.localScale = Vector3.one * (cfg.GetScaleForTier(tiers[tierIdx]) * 0.0068f);
                tempObjects.Add(f);
            }
        }

        RenderWithOverlayCanvas(cam, Path.GetFullPath("Temp/verify_BigAquarium3D.png"), 1280, 720);

        foreach (var go in tempObjects)
        {
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }
    }

    private static string GetHierarchyPath(Transform t)
    {
        if (t == null) return "";
        return t.parent == null ? t.name : GetHierarchyPath(t.parent) + "/" + t.name;
    }

    private static void RenderCollection3DPreview()
    {
        Camera cam2D = GameObject.Find("2d camera")?.GetComponent<Camera>() ?? Camera.main;
        Camera cam3D = GameObject.Find("3d camera")?.GetComponent<Camera>();
        FishVisualConfig cfg = FishVisualConfig.Instance;
        GameObject tempFish = null;

        if (cfg != null && cfg.tier3FishPrefab != null && cam3D != null)
        {
            tempFish = UnityEngine.Object.Instantiate(cfg.tier3FishPrefab);
            tempFish.layer = 7;
            SetLayerRec(tempFish.transform, 7);
            tempFish.transform.position = cam3D.transform.position + cam3D.transform.forward * 103.3f + cam3D.transform.up * 16f;
            tempFish.transform.rotation = Quaternion.Euler(0f, 110f, 0f);
            Transform model = tempFish.transform.Find("Model") ?? tempFish.transform;
            model.localScale = Vector3.one * cfg.GetScaleForTier("Epic");

            if (cfg.bigTopHatPrefab != null)
            {
                foreach (Transform t in tempFish.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "HatSocket")
                    {
                        GameObject hat = UnityEngine.Object.Instantiate(cfg.bigTopHatPrefab, t, false);
                        hat.transform.localPosition = Vector3.zero;
                        hat.transform.localRotation = Quaternion.identity;
                        hat.transform.localScale = Vector3.one;
                        SetLayerRec(hat.transform, 7);
                        break;
                    }
                }
            }
        }

        // Render background camera to its RenderTexture first if assigned, then render Display / composite camera
        foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (c.targetTexture != null) c.Render();
        }

        Camera mainDisplayCam = Camera.main ?? cam2D;
        if (mainDisplayCam != null)
        {
            RenderWithOverlayCanvas(mainDisplayCam, Path.GetFullPath("Temp/verify_Collection3D.png"), 1280, 720, cam3D);
        }

        if (tempFish != null) UnityEngine.Object.DestroyImmediate(tempFish);
    }

    private static void SetLayerRec(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++) SetLayerRec(root.GetChild(i), layer);
    }

    private static void RenderWithOverlayCanvas(Camera cam, string outPath, int width, int height, Camera extraCam = null)
    {
        var canvasStates = new List<(Canvas canvas, RenderMode prevMode, Camera prevCam, float prevPlaneDist)>();
        foreach (Canvas c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            canvasStates.Add((c, c.renderMode, c.worldCamera, c.planeDistance));
            if (c.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = extraCam != null ? extraCam : cam;
                c.planeDistance = 0.5f;
            }
        }

        Canvas.ForceUpdateCanvases();

        foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (c != cam && c != extraCam && c.targetTexture != null)
            {
                c.Render();
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        var prevTarget = cam.targetTexture;
        var prevActive = RenderTexture.active;

        cam.targetTexture = rt;
        cam.Render();

        if (extraCam != null && extraCam != cam)
        {
            var prevExtraTarget = extraCam.targetTexture;
            extraCam.targetTexture = rt;
            extraCam.Render();
            extraCam.targetTexture = prevExtraTarget;
        }

        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();

        cam.targetTexture = prevTarget;
        RenderTexture.active = prevActive;
        UnityEngine.Object.DestroyImmediate(rt);

        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        Debug.Log($"[VERIFY RENDER] Saved preview screenshot: {outPath}");

        foreach (var s in canvasStates)
        {
            s.canvas.renderMode = s.prevMode;
            s.canvas.worldCamera = s.prevCam;
            s.canvas.planeDistance = s.prevPlaneDist;
        }
    }

    private static void SetBool(SerializedObject so, string name, bool v)
    {
        var p = so.FindProperty(name);
        if (p != null) p.boolValue = v;
    }

    private static void SetFloat(SerializedObject so, string name, float v)
    {
        var p = so.FindProperty(name);
        if (p != null) p.floatValue = v;
    }

    private static void SetVector3(SerializedObject so, string name, Vector3 v)
    {
        var p = so.FindProperty(name);
        if (p != null) p.vector3Value = v;
    }
}
