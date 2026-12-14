using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Generates and caches runtime 3D thumbnail sprites for Environment, Companion, and Aura prefabs in the Store grid.
/// </summary>
public static class CoralPreviewGenerator
{
    private static readonly Dictionary<string, Sprite> cachedSprites = new Dictionary<string, Sprite>();

    public static Sprite GetOrCreatePreview(CoralCatalogItem item)
    {
        if (item == null || item.prefab == null || string.IsNullOrEmpty(item.coralId))
            return null;

        string key = "env_" + item.coralId;
        if (cachedSprites.TryGetValue(key, out Sprite existing) && existing != null)
            return existing;

        Sprite sprite = Render3DModelPreview(
            item.prefab,
            Quaternion.Euler(0f, 30f, 0f) * item.prefab.transform.localRotation,
            item.prefab.transform.localScale,
            isParticleSchool: false);

        if (sprite != null)
        {
            cachedSprites[key] = sprite;
        }
        return sprite;
    }

    public static Sprite GetOrCreateCompanionPreview(CompanionCatalogItem item)
    {
        if (item == null || item.prefab == null || string.IsNullOrEmpty(item.companionId))
            return null;

        string key = "comp_" + item.companionId;
        if (cachedSprites.TryGetValue(key, out Sprite existing) && existing != null)
            return existing;

        bool isPS = item.behaviorType == CompanionBehaviorType.ParticleSchool;
        Quaternion rot = isPS
            ? Quaternion.identity
            : Quaternion.Euler(0f, 55f + item.modelYawOffsetDeg, 0f) * item.prefab.transform.localRotation;

        Sprite sprite = Render3DModelPreview(
            item.prefab,
            rot,
            isPS ? Vector3.one : item.prefab.transform.localScale,
            isParticleSchool: isPS,
            particleMeshSize: item.targetWorldSize);

        if (sprite != null)
        {
            cachedSprites[key] = sprite;
        }
        return sprite;
    }

    public static Sprite GetOrCreateAuraPreview(AuraCatalogItem item)
    {
        string auraId = item != null && !string.IsNullOrEmpty(item.auraId)
            ? item.auraId
            : AuraCatalogConfig.DEFAULT_AURA_ID;

        string key = "aura_" + auraId;
        if (cachedSprites.TryGetValue(key, out Sprite existing) && existing != null)
            return existing;

        Color accent = item != null ? item.accentColor : new Color(0.35f, 0.88f, 1.0f, 1f);
        Sprite sprite = null;

        if (item != null && item.prefab != null)
        {
            sprite = RenderAuraParticlePreview(item.prefab, accent);
        }

        if (sprite == null)
        {
            sprite = CreateProceduralAuraBadgeSprite(accent);
        }

        cachedSprites[key] = sprite;
        return sprite;
    }

    private static Sprite Render3DModelPreview(
        GameObject prefab,
        Quaternion localRot,
        Vector3 localScale,
        bool isParticleSchool,
        float particleMeshSize = 0.32f)
    {
        const int size = 128;
        Vector3 stageOrigin = new Vector3(-5000f, -5000f, -5000f);

        GameObject root = new GameObject("StorePreviewStage_Temp");
        root.transform.position = stageOrigin;

        GameObject model = Object.Instantiate(prefab, root.transform);
        StripUnsafePreviewComponents(model);
        SetLayerRecursively(model.transform, 0);

        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = localRot;
        model.transform.localScale = localScale;

        Bounds bounds;
        if (isParticleSchool)
        {
            ParticleSystem[] systems = model.GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem ps in systems)
            {
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.startSize = Mathf.Clamp(particleMeshSize, 0.20f, 0.50f);
                main.startSpeed = 0.05f;
                main.maxParticles = 18;
                var emission = ps.emission;
                emission.rateOverTime = 8f;
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(0.95f, 0.55f, 0.45f);
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.25f;
                ps.Simulate(3.0f, withChildren: true, restart: true, fixedTimeStep: false);
            }
            bounds = new Bounds(stageOrigin, new Vector3(1.15f, 0.85f, 0.85f));
        }
        else
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                Object.Destroy(root);
                return null;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }
        }

        float maxExtent = Mathf.Max(0.05f, Mathf.Max(bounds.extents.x, Mathf.Max(bounds.extents.y, bounds.extents.z)));

        GameObject lightObj = new GameObject("PreviewLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
        Light light = lightObj.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.4f;
        light.color = Color.white;

        GameObject camObj = new GameObject("PreviewCam");
        camObj.transform.SetParent(root.transform, false);
        Camera cam = camObj.AddComponent<Camera>();
        cam.cameraType = CameraType.Preview;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.orthographic = true;
        cam.orthographicSize = maxExtent * 1.18f;
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = maxExtent * 12f + 12f;

        Vector3 camDir = new Vector3(0f, 0.30f, -1f).normalized;
        camObj.transform.position = bounds.center + camDir * (maxExtent * 3.5f + 1.2f);
        camObj.transform.LookAt(bounds.center);

        Texture2D tex = CaptureCameraToTexture(cam, size);
        Object.Destroy(root);

        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite RenderAuraParticlePreview(GameObject auraPrefab, Color accentColor)
    {
        const int size = 128;
        Vector3 stageOrigin = new Vector3(-5500f, -5000f, -5000f);

        GameObject root = new GameObject("AuraPreviewStage_Temp");
        root.transform.position = stageOrigin;

        GameObject aura = Object.Instantiate(auraPrefab, root.transform);
        SetLayerRecursively(aura.transform, 0);
        float demoOffsetY = Fish3DView.GetDemoScenePivotOffsetY(auraPrefab != null ? auraPrefab.name : "");
        aura.transform.localPosition = new Vector3(0f, demoOffsetY, 0f);
        aura.transform.localRotation = Quaternion.identity;
        aura.transform.localScale = Vector3.one;

        ParticleSystem[] systems = aura.GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem ps in systems)
        {
            if (ps == null) continue;
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }

        if (systems.Length > 0 && systems[0] != null)
        {
            systems[0].Simulate(1.35f, withChildren: true, restart: true, fixedTimeStep: false);
        }

        Vector3 focus = stageOrigin;
        GameObject camObj = new GameObject("AuraPreviewCam");
        camObj.transform.SetParent(root.transform, false);
        Camera cam = camObj.AddComponent<Camera>();
        cam.cameraType = CameraType.Preview;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.orthographic = true;
        cam.orthographicSize = 1.15f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 20f;
        camObj.transform.position = focus + new Vector3(0f, 0.45f, -3.2f);
        camObj.transform.LookAt(focus);

        Texture2D tex = CaptureCameraToTexture(cam, size);
        Object.Destroy(root);

        // Reinforce a soft radial rim glow so dark/subtle auras remain crisp on Store cards
        OverlaySoftAuraRing(tex, accentColor);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Texture2D CaptureCameraToTexture(Camera cam, int size)
    {
        RenderTexture rt = RenderTexture.GetTemporary(size, size, 16, RenderTextureFormat.ARGB32);
        RenderTexture prevActive = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        tex.Apply();

        cam.targetTexture = null;
        RenderTexture.active = prevActive;
        RenderTexture.ReleaseTemporary(rt);
        return tex;
    }

    private static void OverlaySoftAuraRing(Texture2D tex, Color accent)
    {
        int w = tex.width;
        int h = tex.height;
        float cx = (w - 1) * 0.5f;
        float cy = (h - 1) * 0.5f;
        float maxR = w * 0.46f;

        Color[] pixels = tex.GetPixels();
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dx = x - cx;
                float dy = y - cy;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / maxR;
                float ring = Mathf.Exp(-Mathf.Pow((r - 0.72f) * 5.2f, 2f)) * 0.42f;
                float core = Mathf.Clamp01(1f - r * 1.35f) * 0.18f;
                float add = ring + core;
                int idx = y * w + x;
                Color c = pixels[idx];
                c.r = Mathf.Clamp01(c.r + accent.r * add);
                c.g = Mathf.Clamp01(c.g + accent.g * add);
                c.b = Mathf.Clamp01(c.b + accent.b * add);
                float lum = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                float radialMask = Mathf.Clamp01((1.02f - r) * 3.2f);
                c.a = Mathf.Clamp01(Mathf.Max(c.a, lum * 1.25f) * radialMask);
                pixels[idx] = c;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
    }

    private static Sprite CreateProceduralAuraBadgeSprite(Color accent)
    {
        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        Color bg = new Color(0.07f, 0.17f, 0.27f, 1f);
        float cx = (size - 1) * 0.5f;
        float cy = (size - 1) * 0.5f;
        float maxR = size * 0.45f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - cx;
                float dy = y - cy;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / maxR;
                float ring1 = Mathf.Exp(-Mathf.Pow((r - 0.68f) * 6.5f, 2f)) * 0.85f;
                float ring2 = Mathf.Exp(-Mathf.Pow((r - 0.38f) * 5.5f, 2f)) * 0.55f;
                float glow = Mathf.Clamp01(1f - r) * 0.30f;
                float t = Mathf.Clamp01(ring1 + ring2 + glow);
                Color c = accent;
                c.a = t * Mathf.Clamp01((1.05f - r) * 3.0f);
                pixels[y * size + x] = c;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static void StripUnsafePreviewComponents(GameObject model)
    {
        if (model == null) return;
        SplineWalker[] walkers = model.GetComponentsInChildren<SplineWalker>(true);
        for (int i = 0; i < walkers.Length; i++)
        {
            if (walkers[i] != null)
            {
                walkers[i].enabled = false;
                Object.DestroyImmediate(walkers[i]);
            }
        }
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        if (root == null) return;
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
        {
            SetLayerRecursively(root.GetChild(i), layer);
        }
    }
}
