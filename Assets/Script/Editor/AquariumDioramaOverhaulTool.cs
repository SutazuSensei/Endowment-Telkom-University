using System;
using System.Collections.Generic;
using System.IO;
using Endowment.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class AquariumDioramaOverhaulTool
{
    private const string UrpAssetPath = "Assets/Shader and Settings/Settings/URP_WebGL_PipelineAsset.asset";
    private const string VolumeProfilePath = "Assets/Shader and Settings/Settings/Underwater_URP_VolumeProfile.asset";
    private const string DioramaDir = "Assets/Material/Environment/MyAsset/urp_webgl/Diorama";
    private const string CustomMatDir = "Assets/Material/Environment/MyAsset/urp_webgl/Materials";
    private const string WaterSamplesDir = "Assets/Etc/Samples/High Definition Render Pipeline/17.0.4/Water Samples";

    private const string AquariumScenePath = "Assets/Scene/Aquarium.unity";
    private const string BigAquariumScenePath = "Assets/Scene/BigAquarium.unity";
    private const string LiquidGlassTestScenePath = "Assets/Scene/LiquidGlassTest.unity";

    private sealed class DioramaAssets
    {
        public Mesh sandMesh;
        public Mesh coralSprigMesh;
        public Mesh[] rockMeshes;
        public Mesh algaMesh;
        public GameObject anchorPrefab;

        public Material sandMat;
        public Material rockMat;
        public Material coralPinkMat;
        public Material coralCreamMat;
        public Material backdropMat;
        public Material waterCeilingMat;
        public Material bubbleMat;
        public Material dustMat;
        public Material blackTrimMat;
        public Material[] kelpMats;
        public Texture2D causticsTex;
        public VolumeProfile volumeProfile;
    }

    [MenuItem("Tools/Aquarium Overhaul/Apply Front-On 3D Diorama Overhaul & Verify")]
    public static void RunOverhaulAndVerify()
    {
        Debug.Log("=== [AquariumDioramaOverhaul] Starting Front-On 3D Diorama Overhaul ===");

        Directory.CreateDirectory(DioramaDir);
        EnsureUrpAdditionalLightsEnabled();
        DioramaAssets assets = CreateOrUpdateDioramaAssets();

        // 1. Render unobstructed clean diorama verification shot with 5 multi-depth broadside fish
        RenderCleanDioramaVerificationShot(assets);

        // 2. Overhaul Aquarium.unity (preserving Liquid Glass Regular Glass HUD & gameplay controllers)
        OverhaulAquariumScene(assets);

        // 3. Overhaul BigAquarium.unity (preserving search/inspect & 15-fish communal population)
        OverhaulBigAquariumScene(assets);

        // 4. Overhaul LiquidGlassTest.unity backdrop so glass showcase uses the new diorama
        OverhaulLiquidGlassTestScene(assets);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("=== [AquariumDioramaOverhaul] Overhaul & Verification Completed Successfully ===");
    }

    private static void EnsureUrpAdditionalLightsEnabled()
    {
        var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urpAsset == null) return;

        var so = new SerializedObject(urpAsset);
        var addMode = so.FindProperty("m_AdditionalLightsRenderingMode");
        if (addMode != null) addMode.intValue = (int)LightRenderingMode.PerPixel;
        var maxAdd = so.FindProperty("m_AdditionalLightsPerObjectLimit");
        if (maxAdd != null && maxAdd.intValue < 4) maxAdd.intValue = 4;
        var addShadows = so.FindProperty("m_AdditionalLightShadowsSupported");
        if (addShadows != null) addShadows.boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urpAsset);
    }

    private static DioramaAssets CreateOrUpdateDioramaAssets()
    {
        var a = new DioramaAssets();

        // Persist clean URP VolumeProfile with sub-assets
        a.volumeProfile = CreateOrFixVolumeProfile();

        // Clean up deprecated driftwood, boxy leaf plant, and light shaft assets
        AssetDatabase.DeleteAsset($"{DioramaDir}/AquariumDriftwood.asset");
        AssetDatabase.DeleteAsset($"{DioramaDir}/MAT_AquariumDriftwood.mat");
        AssetDatabase.DeleteAsset($"{DioramaDir}/AquariumLeafPlant.asset");
        AssetDatabase.DeleteAsset($"{DioramaDir}/MAT_PlantBrightGreen.mat");
        AssetDatabase.DeleteAsset($"{DioramaDir}/MAT_AquariumLightShafts.mat");

        // Load existing Water Samples & user assets
        Texture2D sandBase = AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterSamplesDir}/Textures/Underwater/Sand/Sand_basecolor.png");
        Texture2D sandNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{WaterSamplesDir}/Textures/Underwater/Sand/Sand_normal.png");
        a.causticsTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/2D (UI)/Textures/MyAsset/urp_webgl/ProceduralCaustics.png");
        a.algaMesh = LoadMeshesFromFbx($"{WaterSamplesDir}/VFX/Models/ST_Alga.fbx")[0];
        a.rockMeshes = LoadMeshesFromFbx($"{WaterSamplesDir}/Models/Rocks.fbx").ToArray();
        a.anchorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Mesh/Environment/Anchor.fbx");

        // Procedural diorama meshes saved as real .asset files
        a.sandMesh = SaveMeshAsset(BuildSandBedMesh(14f, 7f, 72, 42), $"{DioramaDir}/AquariumSandBed.asset");
        a.coralSprigMesh = SaveMeshAsset(BuildCoralSprigMesh(), $"{DioramaDir}/AquariumCoralSprig.asset");

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");

        // 1. Bright pale beach-sand floor material
        a.sandMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_AquariumSand.mat", urpLit);
        a.sandMat.SetColor("_BaseColor", new Color(0.98f, 0.98f, 0.97f, 1f));
        a.sandMat.SetTexture("_BaseMap", sandBase);
        a.sandMat.SetTextureScale("_BaseMap", new Vector2(4.2f, 2.4f));
        if (sandNormal != null)
        {
            a.sandMat.SetTexture("_BumpMap", sandNormal);
            a.sandMat.SetTextureScale("_BumpMap", new Vector2(4.2f, 2.4f));
            a.sandMat.SetFloat("_BumpScale", 0.60f);
            a.sandMat.EnableKeyword("_NORMALMAP");
        }
        a.sandMat.SetFloat("_Smoothness", 0.08f);
        a.sandMat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(a.sandMat);

        // 2. Rock material
        a.rockMat = AssetDatabase.LoadAssetAtPath<Material>($"{WaterSamplesDir}/Materials/Island/Rocks.mat");
        if (a.rockMat == null)
        {
            a.rockMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_AquariumRock.mat", urpLit);
            a.rockMat.SetColor("_BaseColor", new Color(0.28f, 0.30f, 0.32f, 1f));
            a.rockMat.SetFloat("_Smoothness", 0.10f);
        }

        // 3. Subtle Coral accents
        a.coralPinkMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_CoralPink.mat", urpLit);
        a.coralPinkMat.SetColor("_BaseColor", new Color(0.88f, 0.44f, 0.58f, 1f));
        a.coralPinkMat.SetColor("_EmissionColor", new Color(0.10f, 0.04f, 0.07f, 1f));
        a.coralPinkMat.EnableKeyword("_EMISSION");
        a.coralPinkMat.SetFloat("_Smoothness", 0.20f);
        EditorUtility.SetDirty(a.coralPinkMat);

        a.coralCreamMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_CoralCream.mat", urpLit);
        a.coralCreamMat.SetColor("_BaseColor", new Color(0.92f, 0.88f, 0.72f, 1f));
        a.coralCreamMat.SetColor("_EmissionColor", new Color(0.08f, 0.08f, 0.05f, 1f));
        a.coralCreamMat.EnableKeyword("_EMISSION");
        a.coralCreamMat.SetFloat("_Smoothness", 0.18f);
        EditorUtility.SetDirty(a.coralCreamMat);

        // 4. Calm deep-navy water backdrop & whisper-soft water ceiling
        Shader backdropShader = Shader.Find("Custom/URPWebGL/AquariumTankBackdrop");
        a.backdropMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_AquariumBackdrop.mat", backdropShader);
        a.backdropMat.SetColor("_TopCenterColor", new Color(0.028f, 0.095f, 0.165f, 1f));
        a.backdropMat.SetColor("_MidWaterColor", new Color(0.016f, 0.058f, 0.108f, 1f));
        a.backdropMat.SetColor("_DeepEdgeColor", new Color(0.007f, 0.024f, 0.048f, 1f));
        a.backdropMat.SetVector("_LampUV", new Vector4(0.50f, 0.88f, 0f, 0f));
        a.backdropMat.SetFloat("_ConeSpreadX", 0.52f);
        a.backdropMat.SetFloat("_ConeFalloffY", 1.05f);
        a.backdropMat.SetFloat("_StreakStrength", 0.01f);
        EditorUtility.SetDirty(a.backdropMat);

        Shader ceilingShader = Shader.Find("Custom/URPWebGL/UnderwaterSurface");
        a.waterCeilingMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_AquariumWaterCeiling.mat", ceilingShader);
        a.waterCeilingMat.SetColor("_ShallowColor", new Color(0.055f, 0.145f, 0.225f, 0.36f));
        a.waterCeilingMat.SetColor("_DeepColor", new Color(0.020f, 0.062f, 0.112f, 0.22f));
        a.waterCeilingMat.SetColor("_EdgeDarkColor", new Color(0.007f, 0.024f, 0.048f, 0.04f));
        a.waterCeilingMat.SetColor("_SunGlowColor", new Color(0.18f, 0.32f, 0.44f, 0.45f));
        if (a.causticsTex != null) a.waterCeilingMat.SetTexture("_RippleTex", a.causticsTex);
        a.waterCeilingMat.SetFloat("_WaveSpeed", 0.05f);
        a.waterCeilingMat.SetFloat("_WaveScale", 0.20f);
        a.waterCeilingMat.SetVector("_LampCenterXZ", new Vector4(0f, 0.20f, 0f, 0f));
        a.waterCeilingMat.SetFloat("_LampRadius", 2.60f);
        EditorUtility.SetDirty(a.waterCeilingMat);

        a.blackTrimMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_TankTrimBlack.mat", urpUnlit);
        a.blackTrimMat.SetColor("_BaseColor", new Color(0.005f, 0.008f, 0.012f, 1f));
        EditorUtility.SetDirty(a.blackTrimMat);

        // 5. Particles (fine rising bubbles + abundant underwater micro-particles)
        a.bubbleMat = AssetDatabase.LoadAssetAtPath<Material>($"{CustomMatDir}/MAT_URP_UnderwaterBubble.mat");
        Shader dustShader = Shader.Find("Sprites/Default") ?? urpUnlit;
        a.dustMat = CreateOrUpdateMaterial($"{DioramaDir}/MAT_WaterDustMote.mat", dustShader);
        Texture2D softDot = CreateSoftCirclePng($"{DioramaDir}/WaterDustDot.png", 32);
        a.dustMat.mainTexture = softDot;
        if (a.dustMat.HasProperty("_BaseMap")) a.dustMat.SetTexture("_BaseMap", softDot);
        a.dustMat.color = new Color(0.88f, 0.94f, 1.0f, 0.72f);
        EditorUtility.SetDirty(a.dustMat);

        // 6. Kelp phase materials
        a.kelpMats = new Material[8];
        for (int i = 0; i < 8; i++)
        {
            a.kelpMats[i] = AssetDatabase.LoadAssetAtPath<Material>($"{CustomMatDir}/MAT_URP_UnderwaterKelp_{i}.mat");
        }

        AssetDatabase.SaveAssets();
        return a;
    }

    private static VolumeProfile CreateOrFixVolumeProfile()
    {
        AssetDatabase.DeleteAsset(VolumeProfilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, VolumeProfilePath);

        var bloom = ScriptableObject.CreateInstance<Bloom>();
        bloom.name = "Bloom";
        bloom.threshold.Override(1.05f);
        bloom.intensity.Override(0.18f);
        bloom.scatter.Override(0.60f);
        profile.components.Add(bloom);
        AssetDatabase.AddObjectToAsset(bloom, profile);

        var colorAdj = ScriptableObject.CreateInstance<ColorAdjustments>();
        colorAdj.name = "ColorAdjustments";
        colorAdj.postExposure.Override(0.05f);
        colorAdj.contrast.Override(10f);
        colorAdj.saturation.Override(6f);
        profile.components.Add(colorAdj);
        AssetDatabase.AddObjectToAsset(colorAdj, profile);

        var vignette = ScriptableObject.CreateInstance<Vignette>();
        vignette.name = "Vignette";
        vignette.color.Override(new Color(0.008f, 0.022f, 0.042f, 1f));
        vignette.intensity.Override(0.26f);
        vignette.smoothness.Override(0.55f);
        profile.components.Add(vignette);
        AssetDatabase.AddObjectToAsset(vignette, profile);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    // ───────────────────────────── Procedural Diorama Meshes ─────────────────────────────

    private static Mesh SaveMeshAsset(Mesh mesh, string assetPath)
    {
        AssetDatabase.DeleteAsset(assetPath);
        AssetDatabase.CreateAsset(mesh, assetPath);
        AssetDatabase.SaveAssets();
        return AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
    }

    private static Mesh BuildSandBedMesh(float width, float depth, int segX, int segZ)
    {
        var mesh = new Mesh { name = "AquariumSandBed" };
        int vertsX = segX + 1;
        int vertsZ = segZ + 1;
        var verts = new Vector3[vertsX * vertsZ];
        var uvs = new Vector2[vertsX * vertsZ];
        var tris = new int[segX * segZ * 6];

        for (int z = 0; z < vertsZ; z++)
        {
            float tz = (float)z / segZ;
            float wz = (tz - 0.5f) * depth;
            for (int x = 0; x < vertsX; x++)
            {
                float tx = (float)x / segX;
                float wx = (tx - 0.5f) * width;

                // Subtle sand ripples + slight mounding under right driftwood trunk & left rocks
                float ripple = Mathf.Sin(wx * 2.4f + wz * 1.1f) * 0.016f + Mathf.Cos(wx * 5.1f - wz * 2.2f) * 0.008f;
                float leftRockMound = Mathf.Exp(-((wx + 1.55f) * (wx + 1.55f) * 0.65f + (wz - 0.55f) * (wz - 0.55f) * 0.65f)) * 0.14f;
                float rightTrunkMound = Mathf.Exp(-((wx - 1.75f) * (wx - 1.75f) * 0.55f + (wz - 0.05f) * (wz - 0.05f) * 0.65f)) * 0.10f;
                float slopeBack = Mathf.Clamp01((wz + 1.2f) * 0.18f) * 0.07f;

                int idx = z * vertsX + x;
                verts[idx] = new Vector3(wx, ripple + leftRockMound + rightTrunkMound + slopeBack, wz);
                uvs[idx] = new Vector2(tx, tz);
            }
        }

        int ti = 0;
        for (int z = 0; z < segZ; z++)
        {
            for (int x = 0; x < segX; x++)
            {
                int a = z * vertsX + x;
                int b = a + 1;
                int c = a + vertsX;
                int d = c + 1;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private struct BranchSpec
    {
        public Vector3[] pts;
        public float rStart;
        public float rEnd;
        public int radialSegs;
        public int lenSegs;
        public float barkFlute;
    }

    private static Mesh BuildDriftwoodMesh()
    {
        // Multi-branch organic driftwood modeled after media_1797211974865_172732e0.jpg:
        // Heavy sweeping trunk entering right frame -> dipping onto sand -> reaching central branches up at Z ~ +0.18..+0.36
        var branches = new[]
        {
            // 1. Main sweeping right arch -> floor root (extended past X=+4.4 so even wide BigAquarium framing never clips)
            new BranchSpec
            {
                pts = new[]
                {
                    new Vector3(4.50f, 0.72f, -0.10f),
                    new Vector3(3.45f, 0.48f, -0.05f),
                    new Vector3(2.60f, 0.22f, 0.00f),
                    new Vector3(1.98f, -0.34f, 0.05f),
                    new Vector3(1.42f, -0.92f, 0.11f),
                    new Vector3(0.82f, -1.14f, 0.18f),
                    new Vector3(0.02f, -1.16f, 0.24f),
                    new Vector3(-0.88f, -1.18f, 0.29f)
                },
                rStart = 0.62f, rEnd = 0.045f, radialSegs = 20, lenSegs = 46, barkFlute = 0.065f
            },
            // 2. Tall central spire reaching upward into overhead beam
            new BranchSpec
            {
                pts = new[]
                {
                    new Vector3(0.48f, -1.10f, 0.20f),
                    new Vector3(0.32f, -0.45f, 0.23f),
                    new Vector3(0.35f, 0.22f, 0.25f),
                    new Vector3(0.38f, 0.96f, 0.26f)
                },
                rStart = 0.14f, rEnd = 0.020f, radialSegs = 12, lenSegs = 22, barkFlute = 0.08f
            },
            // 3. Leftward sweeping curved branch (classic silhouette frame)
            new BranchSpec
            {
                pts = new[]
                {
                    new Vector3(0.35f, -0.92f, 0.21f),
                    new Vector3(-0.02f, -0.42f, 0.26f),
                    new Vector3(-0.34f, -0.05f, 0.31f),
                    new Vector3(-0.62f, 0.34f, 0.34f)
                },
                rStart = 0.105f, rEnd = 0.016f, radialSegs = 10, lenSegs = 20, barkFlute = 0.07f
            },
            // 4. Lower horizontal left fork over sand
            new BranchSpec
            {
                pts = new[]
                {
                    new Vector3(0.08f, -0.78f, 0.22f),
                    new Vector3(-0.28f, -0.58f, 0.21f),
                    new Vector3(-0.68f, -0.46f, 0.19f),
                    new Vector3(-0.95f, -0.36f, 0.18f)
                },
                rStart = 0.075f, rEnd = 0.012f, radialSegs = 9, lenSegs = 16, barkFlute = 0.06f
            },
            // 5. Right upper thin spire
            new BranchSpec
            {
                pts = new[]
                {
                    new Vector3(0.68f, -1.04f, 0.20f),
                    new Vector3(0.55f, -0.42f, 0.26f),
                    new Vector3(0.66f, 0.18f, 0.30f),
                    new Vector3(0.84f, 0.62f, 0.31f)
                },
                rStart = 0.085f, rEnd = 0.015f, radialSegs = 10, lenSegs = 18, barkFlute = 0.07f
            },
            // 6. Right foreground root knuckle resting on sand
            new BranchSpec
            {
                pts = new[]
                {
                    new Vector3(1.85f, -0.42f, 0.04f),
                    new Vector3(1.56f, -0.78f, -0.08f),
                    new Vector3(1.30f, -1.16f, -0.12f)
                },
                rStart = 0.18f, rEnd = 0.055f, radialSegs = 12, lenSegs = 14, barkFlute = 0.09f
            }
        };

        return CombineSplineTubes("AquariumDriftwood", branches, true);
    }

    private static Mesh BuildCoralSprigMesh()
    {
        var branches = new[]
        {
            new BranchSpec { pts = new[] { new Vector3(0, 0, 0), new Vector3(0.02f, 0.18f, 0.01f), new Vector3(-0.04f, 0.38f, 0.02f), new Vector3(-0.08f, 0.56f, 0f) }, rStart = 0.036f, rEnd = 0.016f, radialSegs = 8, lenSegs = 10, barkFlute = 0f },
            new BranchSpec { pts = new[] { new Vector3(0.01f, 0.14f, 0), new Vector3(0.11f, 0.27f, -0.03f), new Vector3(0.18f, 0.46f, -0.04f) }, rStart = 0.028f, rEnd = 0.014f, radialSegs = 7, lenSegs = 8, barkFlute = 0f },
            new BranchSpec { pts = new[] { new Vector3(-0.02f, 0.22f, 0.01f), new Vector3(-0.14f, 0.33f, 0.05f), new Vector3(-0.22f, 0.48f, 0.06f) }, rStart = 0.026f, rEnd = 0.014f, radialSegs = 7, lenSegs = 8, barkFlute = 0f },
            new BranchSpec { pts = new[] { new Vector3(0.07f, 0.24f, -0.02f), new Vector3(0.05f, 0.40f, 0.05f), new Vector3(0.08f, 0.54f, 0.07f) }, rStart = 0.022f, rEnd = 0.012f, radialSegs = 7, lenSegs = 7, barkFlute = 0f },
            new BranchSpec { pts = new[] { new Vector3(0, 0.08f, 0), new Vector3(-0.06f, 0.18f, -0.07f), new Vector3(-0.11f, 0.31f, -0.10f) }, rStart = 0.024f, rEnd = 0.013f, radialSegs = 7, lenSegs = 7, barkFlute = 0f }
        };
        return CombineSplineTubes("AquariumCoralSprig", branches, true);
    }

    private static Mesh BuildLeafPlantMesh()
    {
        var mesh = new Mesh { name = "AquariumLeafPlant" };
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        float[] yaws = { -22f, 18f, 65f, 128f, 195f, 255f };
        float[] tilts = { 16f, 24f, 30f, 20f, 28f, 22f };
        float[] heights = { 0.72f, 0.64f, 0.56f, 0.68f, 0.52f, 0.60f };
        float[] widths = { 0.14f, 0.13f, 0.11f, 0.13f, 0.11f, 0.12f };

        for (int b = 0; b < yaws.Length; b++)
        {
            Quaternion rot = Quaternion.Euler(0f, yaws[b], 0f);
            float h = heights[b];
            float wMax = widths[b];
            float tiltRad = tilts[b] * Mathf.Deg2Rad;
            int segs = 10;
            int baseVert = verts.Count;

            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float profileW = wMax * Mathf.Sin(Mathf.Pow(t, 0.65f) * Mathf.PI);
                if (i == segs) profileW = 0.002f;

                float dist = t * h;
                float bendZ = Mathf.Sin(t * Mathf.PI * 0.55f) * dist * Mathf.Sin(tiltRad);
                float posY = dist * Mathf.Cos(tiltRad * 0.65f);
                float waveX = Mathf.Sin(t * 5.0f + b) * 0.015f;

                Vector3 c = rot * new Vector3(waveX, posY, bendZ);
                Vector3 side = rot * Vector3.right * profileW;

                verts.Add(c - side);
                verts.Add(c + side);
                uvs.Add(new Vector2(0f, t));
                uvs.Add(new Vector2(1f, t));
            }

            for (int i = 0; i < segs; i++)
            {
                int i0 = baseVert + i * 2;
                int i1 = i0 + 1;
                int i2 = i0 + 2;
                int i3 = i0 + 3;
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
            }
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CombineSplineTubes(string meshName, BranchSpec[] branches, bool capTips)
    {
        var mesh = new Mesh { name = meshName };
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        for (int bIdx = 0; bIdx < branches.Length; bIdx++)
        {
            BranchSpec b = branches[bIdx];
            int ringVerts = b.radialSegs + 1;
            int startV = verts.Count;

            Vector3 prevTangent = (EvaluateCatmull(b.pts, 0.02f) - EvaluateCatmull(b.pts, 0f)).normalized;
            Vector3 refUp = Mathf.Abs(Vector3.Dot(prevTangent, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 normal = Vector3.Cross(prevTangent, refUp).normalized;

            for (int i = 0; i <= b.lenSegs; i++)
            {
                float t = (float)i / b.lenSegs;
                Vector3 center = EvaluateCatmull(b.pts, t);
                Vector3 pNext = EvaluateCatmull(b.pts, Mathf.Min(1f, t + 0.02f));
                Vector3 pPrev = EvaluateCatmull(b.pts, Mathf.Max(0f, t - 0.02f));
                Vector3 tangent = (pNext - pPrev).normalized;
                if (tangent.sqrMagnitude < 0.0001f) tangent = prevTangent;

                // Parallel transport frame to prevent twisting artifacts
                Quaternion q = Quaternion.FromToRotation(prevTangent, tangent);
                normal = (q * normal).normalized;
                Vector3 binormal = Vector3.Cross(tangent, normal).normalized;
                prevTangent = tangent;

                float radius = Mathf.Lerp(b.rStart, b.rEnd, Mathf.Pow(t, 0.85f));
                for (int r = 0; r <= b.radialSegs; r++)
                {
                    float tr = (float)r / b.radialSegs;
                    float ang = tr * Mathf.PI * 2f;
                    float barkMod = 1f + b.barkFlute * (Mathf.Sin(ang * 5f + t * 8f + bIdx) * 0.6f + Mathf.Cos(ang * 9f - t * 14f) * 0.4f);
                    Vector3 offset = (normal * Mathf.Cos(ang) + binormal * Mathf.Sin(ang)) * (radius * barkMod);

                    verts.Add(center + offset);
                    uvs.Add(new Vector2(tr, t));
                }
            }

            for (int i = 0; i < b.lenSegs; i++)
            {
                for (int r = 0; r < b.radialSegs; r++)
                {
                    int a = startV + i * ringVerts + r;
                    int c = a + ringVerts;
                    tris.Add(a); tris.Add(c); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(c); tris.Add(c + 1);
                }
            }

            if (capTips)
            {
                Vector3 tipCenter = EvaluateCatmull(b.pts, 1f);
                int tipIdx = verts.Count;
                verts.Add(tipCenter);
                uvs.Add(new Vector2(0.5f, 1f));
                int lastRing = startV + b.lenSegs * ringVerts;
                for (int r = 0; r < b.radialSegs; r++)
                {
                    tris.Add(lastRing + r);
                    tris.Add(tipIdx);
                    tris.Add(lastRing + r + 1);
                }
            }
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector3 EvaluateCatmull(Vector3[] pts, float t)
    {
        if (pts == null || pts.Length == 0) return Vector3.zero;
        if (pts.Length == 1) return pts[0];

        int numSegs = pts.Length - 1;
        float scaled = Mathf.Clamp01(t) * numSegs;
        int idx = Mathf.Min(numSegs - 1, Mathf.FloorToInt(scaled));
        float u = scaled - idx;

        Vector3 p0 = pts[Mathf.Max(0, idx - 1)];
        Vector3 p1 = pts[idx];
        Vector3 p2 = pts[idx + 1];
        Vector3 p3 = pts[Mathf.Min(pts.Length - 1, idx + 2)];

        float u2 = u * u;
        float u3 = u2 * u;
        return 0.5f * ((2f * p1) + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
    }

    // ───────────────────────────── Hierarchy Spawning ─────────────────────────────

    private static void BuildDioramaIntoScene(Scene scene, DioramaAssets assets, out Camera mainCam, float fogDensity, bool wideBigTank)
    {
        mainCam = null;

        // Remove legacy environment / camera objects cleanly (never touch Canvas or gameplay UI)
        var roots = new List<GameObject>(scene.GetRootGameObjects());
        foreach (GameObject go in roots)
        {
            if (go == null) continue;
            string n = go.name;
            if (n == "Underwater3DWorld" || n == "AquariumDiorama3D" || n == "Main Camera" ||
                n == "PrototypeEnvironment" || n == "2d camera" || n == "3d camera" || n == "Global Light 2D")
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // 1. Main Camera (level, front-on glass aquarium framing)
        GameObject camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(UniversalAdditionalCameraData));
        camGo.tag = "MainCamera";
        SceneManager.MoveGameObjectToScene(camGo, scene);
        mainCam = camGo.GetComponent<Camera>();
        mainCam.transform.position = wideBigTank ? new Vector3(0f, 0.06f, -5.35f) : new Vector3(0f, 0.04f, -4.60f);
        mainCam.transform.rotation = Quaternion.identity;
        mainCam.fieldOfView = wideBigTank ? 40f : 38f;
        mainCam.nearClipPlane = 0.08f;
        mainCam.farClipPlane = 40f;
        mainCam.cullingMask = -1;
        mainCam.clearFlags = CameraClearFlags.SolidColor;
        mainCam.backgroundColor = new Color(0.011f, 0.038f, 0.072f, 1f);
        mainCam.allowHDR = true;
        mainCam.allowMSAA = true;

        var camData = camGo.GetComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        // 2. Root AquariumDiorama3D container
        GameObject root = new GameObject("AquariumDiorama3D");
        SceneManager.MoveGameObjectToScene(root, scene);

        // 3. TankBackdropWall (calm deep slate-navy gradient)
        GameObject backdrop = CreateMeshObject("TankBackdropWall", root.transform, GetBuiltinQuad(), assets.backdropMat, false);
        backdrop.transform.position = new Vector3(0f, 0.10f, 3.35f);
        backdrop.transform.localScale = new Vector3(16f, 9f, 1f);

        // 4. Sandy Floor Bed (with MeshCollider so FoodController/AlgaeSpawner raycasts land accurately)
        GameObject sand = CreateMeshObject("AquariumSandBed", root.transform, assets.sandMesh, assets.sandMat, true);
        sand.transform.position = new Vector3(0f, -1.28f, 0.65f);
        var sandCol = sand.AddComponent<MeshCollider>();
        sandCol.sharedMesh = assets.sandMesh;

        // 5. Tank Bottom Dark Trim (crisp bottom edge frame)
        GameObject trim = GameObject.CreatePrimitive(PrimitiveType.Cube);
        trim.name = "TankBottomTrim";
        UnityEngine.Object.DestroyImmediate(trim.GetComponent<Collider>());
        trim.transform.SetParent(root.transform, false);
        trim.transform.position = wideBigTank ? new Vector3(0f, -1.60f, -1.00f) : new Vector3(0f, -1.32f, -1.00f);
        trim.transform.localScale = wideBigTank ? new Vector3(14f, 0.48f, 0.14f) : new Vector3(12f, 0.28f, 0.14f);
        var trimMr = trim.GetComponent<MeshRenderer>();
        trimMr.sharedMaterial = assets.blackTrimMat;
        trimMr.shadowCastingMode = ShadowCastingMode.Off;
        trimMr.receiveShadows = false;

        // 6. Subtle whisper-soft water ceiling along the top 4-5% edge
        GameObject waterCeiling = CreateMeshObject("WaterSurfaceCeiling", root.transform, GetBuiltinPlane(), assets.waterCeilingMat, false);
        waterCeiling.transform.position = wideBigTank ? new Vector3(0f, 1.98f, 0.35f) : new Vector3(0f, 1.72f, 0.35f);
        waterCeiling.transform.localScale = wideBigTank ? new Vector3(1.5f, 1f, 0.34f) : new Vector3(1.25f, 1f, 0.32f);

        // 7. User's 3D Anchor centerpiece (replaces driftwood; fish swim in front and behind)
        PlaceUserAnchor(root.transform, assets);

        // 8. Left & Right 3D Rock Clusters (calibrated via Bounds from Rocks.fbx)
        PlaceRocksCluster(root.transform, assets);

        // 9. Helical ST_Alga Kelp & Subtle Corals around rocks & anchor
        PlacePlantsAndCorals(root.transform, assets);

        // 10. Fine Aerator Bubbles (upper right) & Abundant Underwater Micro-Particles
        CreateAeratorBubbles(root.transform, assets.bubbleMat);
        CreateUnderwaterMicroParticles(root.transform, assets.dustMat);

        // 11. Soft Diffused Aquarium Lighting + Calm Navy Atmosphere
        Light sunLight = null;
        GameObject lightRig = new GameObject("AquariumLighting");
        lightRig.transform.SetParent(root.transform, false);

        GameObject sunGo = new GameObject("OverheadCausticsSun");
        sunGo.transform.SetParent(lightRig.transform, false);
        sunGo.transform.position = new Vector3(-0.35f, 4.0f, 0f);
        sunGo.transform.rotation = Quaternion.Euler(68f, 14f, 0f);
        sunLight = sunGo.AddComponent<Light>();
        sunLight.type = LightType.Directional;
        sunLight.color = new Color(0.86f, 0.93f, 1.0f, 1f);
        sunLight.intensity = 0.95f;
        sunLight.shadows = LightShadows.Soft;
        sunLight.shadowStrength = 0.65f;
        sunLight.cookie = null;
        sunGo.AddComponent<UniversalAdditionalLightData>();

        GameObject spotGo = new GameObject("OverheadAquariumSpot");
        spotGo.transform.SetParent(lightRig.transform, false);
        spotGo.transform.position = new Vector3(0f, 3.30f, 0f);
        spotGo.transform.rotation = Quaternion.Euler(88f, 0f, 0f);
        var spotLight = spotGo.AddComponent<Light>();
        spotLight.type = LightType.Spot;
        spotLight.color = new Color(0.90f, 0.95f, 1.0f, 1f);
        spotLight.intensity = 14.0f;
        spotLight.range = 9.0f;
        spotLight.spotAngle = 82f;
        spotLight.innerSpotAngle = 36f;
        spotLight.shadows = LightShadows.Soft;
        spotLight.shadowStrength = 0.55f;
        spotGo.AddComponent<UniversalAdditionalLightData>();

        GameObject fillGo = new GameObject("FrontFishFillLight");
        fillGo.transform.SetParent(lightRig.transform, false);
        fillGo.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
        var fillLight = fillGo.AddComponent<Light>();
        fillLight.type = LightType.Directional;
        fillLight.color = new Color(0.72f, 0.86f, 0.98f, 1f);
        fillLight.intensity = 0.48f;
        fillLight.shadows = LightShadows.None;
        fillGo.AddComponent<UniversalAdditionalLightData>();

        // 12. URP Global Volume + UnderwaterAtmosphere
        GameObject volGo = new GameObject("AquariumAtmosphereVolume");
        volGo.transform.SetParent(root.transform, false);
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = assets.volumeProfile;
        vol.weight = 1f;

        var atm = volGo.AddComponent<UnderwaterAtmosphere>();
        atm.underwaterFogColor = new Color(0.011f, 0.038f, 0.072f, 1f);
        atm.fogDensity = fogDensity;
        atm.skyAquaColor = new Color(0.14f, 0.28f, 0.42f, 1f);
        atm.equatorBlueColor = new Color(0.06f, 0.14f, 0.24f, 1f);
        atm.seabedDarkColor = new Color(0.03f, 0.06f, 0.10f, 1f);
        atm.sunLight = sunLight;
        atm.ApplyAtmosphere();
    }

    private static void PlaceUserAnchor(Transform parent, DioramaAssets assets)
    {
        if (assets.anchorPrefab == null)
        {
            Debug.LogWarning("[AquariumDioramaOverhaul] Missing Assets/Mesh/Environment/Anchor.fbx");
            return;
        }

        GameObject anchorGo = PrefabUtility.InstantiatePrefab(assets.anchorPrefab, parent) as GameObject;
        if (anchorGo == null)
        {
            anchorGo = UnityEngine.Object.Instantiate(assets.anchorPrefab, parent);
        }
        anchorGo.name = "AquariumAnchor";
        anchorGo.transform.position = Vector3.zero;
        anchorGo.transform.rotation = Quaternion.Euler(2f, -48f, -4f);
        anchorGo.transform.localScale = Vector3.one;

        Renderer[] renderers = anchorGo.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds initialBounds = renderers[0].bounds;
            renderers[0].shadowCastingMode = ShadowCastingMode.On;
            renderers[0].receiveShadows = true;
            for (int i = 1; i < renderers.Length; i++)
            {
                initialBounds.Encapsulate(renderers[i].bounds);
                renderers[i].shadowCastingMode = ShadowCastingMode.On;
                renderers[i].receiveShadows = true;
            }

            float height = Mathf.Max(0.1f, initialBounds.size.y);
            float scale = 1.38f / height;
            anchorGo.transform.localScale = Vector3.one * scale;

            // Recompute exact world bounds after uniform scale so center XZ & min.y land accurately inside tank
            Bounds scaledBounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                scaledBounds.Encapsulate(renderers[i].bounds);
            }

            Vector3 targetAnchor = new Vector3(0.42f, -1.26f, 0.42f);
            anchorGo.transform.position += new Vector3(
                targetAnchor.x - scaledBounds.center.x,
                targetAnchor.y - scaledBounds.min.y,
                targetAnchor.z - scaledBounds.center.z
            );
        }
        else
        {
            anchorGo.transform.position = new Vector3(0.42f, -0.55f, 0.42f);
        }
    }

    private static void PlaceRocksCluster(Transform parent, DioramaAssets assets)
    {
        if (assets.rockMeshes == null || assets.rockMeshes.Length == 0) return;

        Transform rocksRoot = new GameObject("RocksGroup").transform;
        rocksRoot.SetParent(parent, false);

        void SpawnRock(int meshIdx, string name, Vector3 pos, Vector3 euler, float targetHeight, float xSquash = 1f)
        {
            Mesh m = assets.rockMeshes[meshIdx % assets.rockMeshes.Length];
            float h = Mathf.Max(0.1f, m.bounds.size.y);
            float s = targetHeight / h;
            float baseSink = -m.bounds.min.y * s;

            GameObject go = CreateMeshObject(name, rocksRoot, m, assets.rockMat, true);
            go.transform.position = new Vector3(pos.x, pos.y + baseSink - 0.08f, pos.z);
            go.transform.rotation = Quaternion.Euler(euler);
            go.transform.localScale = new Vector3(s * xSquash, s, s);
        }

        // Left & right natural rock formations framing the anchor centerpiece
        SpawnRock(0, "Rock_LeftMain", new Vector3(-1.82f, -1.24f, 0.65f), new Vector3(0f, 28f, 4f), 0.78f, 1.15f);
        SpawnRock(1, "Rock_LeftCenter", new Vector3(-1.08f, -1.24f, 0.88f), new Vector3(-3f, 145f, 0f), 0.72f, 1.08f);
        SpawnRock(2, "Rock_LeftFore", new Vector3(-2.35f, -1.26f, 0.22f), new Vector3(0f, -45f, 6f), 0.56f, 1.25f);
        SpawnRock(0, "Rock_LeftDeep", new Vector3(-0.42f, -1.26f, 1.32f), new Vector3(0f, 80f, 0f), 0.48f, 1.15f);

        SpawnRock(1, "Rock_RightBack", new Vector3(1.18f, -1.22f, 0.98f), new Vector3(0f, -110f, -4f), 0.76f, 1.25f);
        SpawnRock(2, "Rock_RightOuter", new Vector3(1.98f, -1.24f, 0.72f), new Vector3(0f, 35f, 0f), 0.68f, 1.18f);
    }

    private static void PlacePlantsAndCorals(Transform parent, DioramaAssets assets)
    {
        Transform floraRoot = new GameObject("PlantsAndCorals").transform;
        floraRoot.SetParent(parent, false);

        void SpawnCoral(string name, Vector3 pos, Vector3 euler, float scale, Material mat)
        {
            GameObject c = CreateMeshObject(name, floraRoot, assets.coralSprigMesh, mat, true);
            c.transform.position = pos;
            c.transform.rotation = Quaternion.Euler(euler);
            c.transform.localScale = Vector3.one * scale;
        }

        // Subtle pink & cream corals nestled near the rocks and anchor
        SpawnCoral("CoralPink_LeftFore", new Vector3(-1.86f, -1.22f, 0.08f), new Vector3(0f, 35f, -4f), 0.54f, assets.coralPinkMat);
        SpawnCoral("CoralPink_RightFore", new Vector3(1.76f, -1.22f, -0.22f), new Vector3(0f, -24f, 3f), 0.52f, assets.coralPinkMat);
        SpawnCoral("CoralCream_LeftRock", new Vector3(-0.98f, -1.22f, 0.14f), new Vector3(3f, -18f, 5f), 0.48f, assets.coralCreamMat);
        SpawnCoral("CoralCream_AnchorBase", new Vector3(0.42f, -1.23f, -0.18f), new Vector3(-4f, 22f, 4f), 0.46f, assets.coralCreamMat);

        // Lush clusters of user's helical ST_Alga kelp around left rocks, anchor base, and right rock
        if (assets.algaMesh != null && assets.kelpMats != null && assets.kelpMats.Length > 0)
        {
            var kelpPlacements = new (Vector3 pos, float scale)[]
            {
                (new Vector3(-1.62f, -1.23f, 0.06f), 0.46f),
                (new Vector3(-1.42f, -1.23f, 0.24f), 0.56f),
                (new Vector3(-1.18f, -1.22f, 0.14f), 0.40f),
                (new Vector3(-0.76f, -1.23f, 0.28f), 0.36f),
                (new Vector3(0.28f, -1.23f, 0.12f), 0.44f),
                (new Vector3(0.68f, -1.22f, 0.04f), 0.50f),
                (new Vector3(0.92f, -1.22f, 0.22f), 0.38f),
                (new Vector3(1.52f, -1.22f, 0.12f), 0.48f),
                (new Vector3(1.70f, -1.22f, 0.32f), 0.54f),
                (new Vector3(2.10f, -1.23f, 0.18f), 0.42f)
            };

            for (int i = 0; i < kelpPlacements.Length; i++)
            {
                Material mat = assets.kelpMats[i % assets.kelpMats.Length];
                if (mat == null) continue;
                GameObject k = CreateMeshObject($"HelicalKelp_{i}", floraRoot, assets.algaMesh, mat, false);
                k.transform.position = kelpPlacements[i].pos;
                k.transform.rotation = Quaternion.Euler(0f, i * 53f, 0f);
                k.transform.localScale = Vector3.one * kelpPlacements[i].scale;
            }
        }
    }

    private static void CreateAeratorBubbles(Transform parent, Material bubbleMat)
    {
        if (bubbleMat == null) return;
        GameObject go = new GameObject("AeratorBubbleStream");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(1.38f, -0.45f, 0.42f);

        var ps = go.AddComponent<ParticleSystem>();
        var psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = bubbleMat;
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.shadowCastingMode = ShadowCastingMode.Off;

        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.007f, 0.020f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.88f, 1.0f, 0.35f), new Color(0.95f, 0.98f, 1.0f, 0.62f));
        main.maxParticles = 200;

        var em = ps.emission;
        em.rateOverTime = 38f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 13f;
        shape.radius = 0.24f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.x = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);
        vel.y = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);

        var limit = ps.sizeOverLifetime;
        limit.enabled = true;
        limit.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.15f));
    }

    private static void CreateUnderwaterMicroParticles(Transform parent, Material dustMat)
    {
        if (dustMat == null) return;

        // Layer 1: Abundant drifting underwater micro-specks across the whole water column
        GameObject ambientGo = new GameObject("MicroParticles_Ambient");
        ambientGo.transform.SetParent(parent, false);
        ambientGo.transform.position = new Vector3(0f, 0.15f, 0.45f);

        var ps1 = ambientGo.AddComponent<ParticleSystem>();
        var psr1 = ambientGo.GetComponent<ParticleSystemRenderer>();
        psr1.sharedMaterial = dustMat;
        psr1.renderMode = ParticleSystemRenderMode.Billboard;
        psr1.shadowCastingMode = ShadowCastingMode.Off;

        var m1 = ps1.main;
        m1.loop = true;
        m1.prewarm = true;
        m1.playOnAwake = true;
        m1.simulationSpace = ParticleSystemSimulationSpace.World;
        m1.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 9.0f);
        m1.startSpeed = new ParticleSystem.MinMaxCurve(0.006f, 0.022f);
        m1.startSize = new ParticleSystem.MinMaxCurve(0.0045f, 0.0135f);
        m1.startColor = new ParticleSystem.MinMaxGradient(new Color(0.65f, 0.80f, 0.95f, 0.24f), new Color(0.92f, 0.96f, 1.0f, 0.58f));
        m1.maxParticles = 340;

        var em1 = ps1.emission;
        em1.rateOverTime = 52f;

        var sh1 = ps1.shape;
        sh1.shapeType = ParticleSystemShapeType.Box;
        sh1.scale = new Vector3(6.2f, 2.7f, 2.8f);

        var noise1 = ps1.noise;
        noise1.enabled = true;
        noise1.strength = 0.035f;
        noise1.frequency = 0.45f;

        // Layer 2: Soft foreground depth-parallax micro-particles near the front glass
        GameObject foreGo = new GameObject("MicroParticles_Foreground");
        foreGo.transform.SetParent(parent, false);
        foreGo.transform.position = new Vector3(0f, 0.10f, -0.35f);

        var ps2 = foreGo.AddComponent<ParticleSystem>();
        var psr2 = foreGo.GetComponent<ParticleSystemRenderer>();
        psr2.sharedMaterial = dustMat;
        psr2.renderMode = ParticleSystemRenderMode.Billboard;
        psr2.shadowCastingMode = ShadowCastingMode.Off;

        var m2 = ps2.main;
        m2.loop = true;
        m2.prewarm = true;
        m2.playOnAwake = true;
        m2.simulationSpace = ParticleSystemSimulationSpace.World;
        m2.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
        m2.startSpeed = new ParticleSystem.MinMaxCurve(0.008f, 0.025f);
        m2.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.016f);
        m2.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.88f, 1.0f, 0.16f), new Color(0.95f, 0.98f, 1.0f, 0.34f));
        m2.maxParticles = 90;

        var em2 = ps2.emission;
        em2.rateOverTime = 14f;

        var sh2 = ps2.shape;
        sh2.shapeType = ParticleSystemShapeType.Box;
        sh2.scale = new Vector3(5.2f, 2.3f, 1.0f);
    }

    // ───────────────────────────── Scene Overhaul Methods ─────────────────────────────

    private static void OverhaulAquariumScene(DioramaAssets assets)
    {
        Scene scene = EditorSceneManager.OpenScene(AquariumScenePath, OpenSceneMode.Single);
        BuildDioramaIntoScene(scene, assets, out Camera mainCam, 0.068f, false);

        var raycaster = mainCam.GetComponent<PhysicsRaycaster>() ?? mainCam.gameObject.AddComponent<PhysicsRaycaster>();
        raycaster.eventMask = -1;

        var zoom = mainCam.GetComponent<CameraZoomTransition>() ?? mainCam.gameObject.AddComponent<CameraZoomTransition>();
        zoom.use3DPerspectiveMode = true;
        zoom.zoomOutPos3D = new Vector3(0f, 0.06f, -5.25f);
        zoom.zoomOutRotEuler3D = Vector3.zero;
        zoom.zoomOutFov3D = 40f;
        EditorUtility.SetDirty(mainCam.gameObject);

        FishMovement fishMov = UnityEngine.Object.FindFirstObjectByType<FishMovement>(FindObjectsInactive.Include);
        if (fishMov != null)
        {
            var soMov = new SerializedObject(fishMov);
            SetBool(soMov, "useFull3DWorldMode", true);
            SetBool(soMov, "use25DTankMode", true);
            SetVector3(soMov, "swimVolumeCenter3D", new Vector3(0f, 0.08f, 0.18f));
            SetVector3(soMov, "swimVolumeSize3D", new Vector3(4.10f, 1.85f, 1.75f));
            SetFloat(soMov, "tankFloorY3D", -1.28f);
            SetFloat(soMov, "minHorizontalLeg3D", 0.95f);
            SetFloat(soMov, "maxDepthStep3D", 0.60f);
            SetFloat(soMov, "moveSpeedMin3D", 0.45f);
            SetFloat(soMov, "moveSpeedMax3D", 1.05f);
            SetFloat(soMov, "terrainClearance3D", 0.30f);
            SetFloat(soMov, "maxWaterY3D", 1.15f);
            soMov.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fishMov);
        }

        Fish3DView fishView = UnityEngine.Object.FindFirstObjectByType<Fish3DView>(FindObjectsInactive.Include);
        if (fishView != null)
        {
            fishView.useFull3DWorldMode = true;
            fishView.lockBroadsideToCamera3D = true;
            fishView.maxDepthYawOffset3D = 14f;
            fishView.world3DScaleFactor = 0.0082f;
            EditorUtility.SetDirty(fishView);
        }

        AlgaeSpawner algaeSpawner = UnityEngine.Object.FindFirstObjectByType<AlgaeSpawner>(FindObjectsInactive.Include);
        if (algaeSpawner != null)
        {
            algaeSpawner.useFull3DWorldMode = true;
            algaeSpawner.seabedSpawnCenter3D = new Vector3(0f, -1.28f, -0.18f);
            algaeSpawner.seabedSpawnAreaXZ = new Vector2(3.4f, 1.1f);
            algaeSpawner.clumpScale3D = 0.38f;
            EditorUtility.SetDirty(algaeSpawner);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        VerifySceneClean(scene);
        Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        var previewFish = SpawnVerificationFishForScene(scene);
        SimulateParticles();
        RenderCompositeScreenshot(mainCam, canvas, Path.GetFullPath("Logs/Verify/verify_Aquarium_Overhaul.png"), 1280, 720);
        DestroyTempObjects(previewFish);
    }

    private static void OverhaulBigAquariumScene(DioramaAssets assets)
    {
        Scene scene = EditorSceneManager.OpenScene(BigAquariumScenePath, OpenSceneMode.Single);
        BuildDioramaIntoScene(scene, assets, out Camera mainCam, 0.062f, true);

        BigAquariumManager mgr = UnityEngine.Object.FindFirstObjectByType<BigAquariumManager>(FindObjectsInactive.Include);
        if (mgr != null)
        {
            mgr.useFull3DWorldMode = true;
            mgr.swimVolumeCenter3D = new Vector3(0f, 0.10f, 0.30f);
            mgr.swimVolumeSize3D = new Vector3(5.00f, 2.05f, 2.10f);
            mgr.fishScale3D = 0.0072f;
            EditorUtility.SetDirty(mgr);
        }

        BigAquariumSearchController searchCtrl = UnityEngine.Object.FindFirstObjectByType<BigAquariumSearchController>(FindObjectsInactive.Include);
        if (searchCtrl != null)
        {
            searchCtrl.useFull3DWorldMode = true;
            searchCtrl.cam3D = mainCam;
            searchCtrl.overviewFov3D = 40f;
            searchCtrl.inspectFov3D = 32f;
            searchCtrl.inspectDistance3D = 1.65f;
            EditorUtility.SetDirty(searchCtrl);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        VerifySceneClean(scene);
        Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
        var previewFish = SpawnVerificationFishForScene(scene);
        SimulateParticles();
        RenderCompositeScreenshot(mainCam, canvas, Path.GetFullPath("Logs/Verify/verify_BigAquarium_Overhaul.png"), 1280, 720);
        DestroyTempObjects(previewFish);
    }

    private static void OverhaulLiquidGlassTestScene(DioramaAssets assets)
    {
        if (!File.Exists(LiquidGlassTestScenePath)) return;
        Scene scene = EditorSceneManager.OpenScene(LiquidGlassTestScenePath, OpenSceneMode.Single);
        BuildDioramaIntoScene(scene, assets, out Camera mainCam, 0.058f, false);

        SimulateParticles();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        VerifySceneClean(scene);
    }

    private static void RenderCleanDioramaVerificationShot(DioramaAssets assets)
    {
        Scene tempScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildDioramaIntoScene(tempScene, assets, out Camera mainCam, 0.058f, false);

        var fishList = SpawnVerificationFishForScene(tempScene);
        SimulateParticles();

        RenderSingleCameraScreenshot(mainCam, Path.GetFullPath("Logs/Verify/verify_Overhaul_DioramaClean.png"), 1280, 720);
        DestroyTempObjects(fishList);
    }

    private static List<GameObject> SpawnVerificationFishForScene(Scene scene)
    {
        var spawned = new List<GameObject>();
        FishVisualConfig cfg = FishVisualConfig.Instance;
        if (cfg == null) return spawned;

        // Place 5 broadside fish at varying Z depths (some IN FRONT of Z=0.42 Anchor, some BEHIND)
        var specs = new[]
        {
            new { prefab = cfg.tier1FishPrefab, tier = "Common", pos = new Vector3(-0.98f, 0.14f, -0.45f), yaw = 82f, col = new Color(0.95f, 0.36f, 0.08f, 1f) },
            new { prefab = cfg.tier2FishPrefab, tier = "Rare", pos = new Vector3(0.32f, 0.22f, 0.72f), yaw = 278f, col = new Color(0.96f, 0.85f, 0.22f, 1f) },
            new { prefab = cfg.tier3FishPrefab, tier = "Epic", pos = new Vector3(0.18f, 0.56f, -0.18f), yaw = 262f, col = new Color(0.75f, 0.82f, 0.96f, 1f) },
            new { prefab = cfg.tier1FishPrefab, tier = "Common", pos = new Vector3(0.55f, 0.04f, 0.02f), yaw = 275f, col = new Color(0.88f, 0.94f, 0.98f, 1f) },
            new { prefab = cfg.tier4FishPrefab, tier = "Legendary", pos = new Vector3(0.92f, 0.66f, 0.72f), yaw = 96f, col = new Color(0.62f, 0.94f, 0.86f, 1f) }
        };

        var pblock = new MaterialPropertyBlock();
        int fishLayer = LayerMask.NameToLayer("fish");
        if (fishLayer < 0) fishLayer = 7;

        for (int i = 0; i < specs.Length; i++)
        {
            var s = specs[i];
            if (s.prefab == null) continue;
            GameObject go = UnityEngine.Object.Instantiate(s.prefab);
            go.name = $"__VerifyFish_{i}";
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = s.pos;
            go.transform.rotation = Quaternion.Euler(0f, s.yaw, 0f);
            Transform model = go.transform.Find("Model") ?? go.transform;
            model.localScale = Vector3.one * (cfg.GetScaleForTier(s.tier) * 0.0082f);

            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.gameObject.layer = fishLayer;
                r.GetPropertyBlock(pblock);
                pblock.SetColor("_FishColor", s.col);
                pblock.SetColor("_BaseColor", s.col);
                r.SetPropertyBlock(pblock);
            }
            spawned.Add(go);
        }
        return spawned;
    }

    // ───────────────────────────── Helpers & Verification ─────────────────────────────

    private static void SimulateParticles()
    {
        foreach (var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            ps.Simulate(6.0f, true, true);
        }
    }

    private static void DestroyTempObjects(List<GameObject> list)
    {
        if (list == null) return;
        foreach (var go in list)
        {
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }
    }

    private static GameObject CreateMeshObject(string name, Transform parent, Mesh mesh, Material mat, bool shadows)
    {
        GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        mr.receiveShadows = true;
        return go;
    }

    private static Mesh GetBuiltinQuad()
    {
        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Mesh m = temp.GetComponent<MeshFilter>().sharedMesh;
        UnityEngine.Object.DestroyImmediate(temp);
        return m;
    }

    private static Mesh GetBuiltinPlane()
    {
        GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Plane);
        Mesh m = temp.GetComponent<MeshFilter>().sharedMesh;
        UnityEngine.Object.DestroyImmediate(temp);
        return m;
    }

    private static Material CreateOrUpdateMaterial(string path, Shader shader)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            if (existing.shader != shader) existing.shader = shader;
            existing.renderQueue = -1;
            return existing;
        }
        Material mat = new Material(shader);
        AssetDatabase.CreateAsset(mat, path);
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    private static Texture2D CreateSoftCirclePng(string assetPath, int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                float a = Mathf.Clamp01(1f - d);
                a = a * a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static List<Mesh> LoadMeshesFromFbx(string fbxPath)
    {
        var result = new List<Mesh>();
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
        {
            if (obj is Mesh m && !m.name.StartsWith("__preview"))
            {
                result.Add(m);
            }
        }
        return result;
    }

    private static void VerifySceneClean(Scene scene)
    {
        int missing = 0;
        int pink = 0;
        foreach (var root in scene.GetRootGameObjects()) VerifyRec(root.transform, ref missing, ref pink);
        Debug.Log($"[AquariumDioramaOverhaul VERIFY] Scene '{scene.name}': Pink/ErrorShaders={pink}, MissingScripts={missing}");
        if (missing > 0 || pink > 0)
        {
            throw new Exception($"Scene '{scene.name}' verification failed: Pink={pink}, Missing={missing}");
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
        for (int i = 0; i < t.childCount; i++) VerifyRec(t.GetChild(i), ref missing, ref pink);
    }

    private static void RenderSingleCameraScreenshot(Camera cam, string outPath, int width, int height)
    {
        if (cam == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(outPath));
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.Default);
        var prev = cam.targetTexture;
        var prevActive = RenderTexture.active;

        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = prev;

        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();

        RenderTexture.active = prevActive;
        UnityEngine.Object.DestroyImmediate(rt);
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        Debug.Log($"[AquariumDioramaOverhaul RENDER] Saved: {outPath}");
    }

    private static void RenderCompositeScreenshot(Camera mainCam, Canvas canvas, string outPath, int width, int height)
    {
        if (mainCam == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        if (canvas == null)
        {
            RenderSingleCameraScreenshot(mainCam, outPath, width, height);
            return;
        }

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

        canvas.gameObject.SetActive(false);
        mainCam.targetTexture = rtScene;
        mainCam.Render();
        mainCam.targetTexture = prevTarget;

        GameObject uiCamGo = new GameObject("__TempOverhaulUICam");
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
        Debug.Log($"[AquariumDioramaOverhaul RENDER] Saved: {outPath}");
    }

    private static void SetBool(SerializedObject so, string propName, bool value)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.boolValue = value;
    }

    private static void SetFloat(SerializedObject so, string propName, float value)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.floatValue = value;
    }

    private static void SetVector3(SerializedObject so, string propName, Vector3 value)
    {
        var p = so.FindProperty(propName);
        if (p != null) p.vector3Value = value;
    }
}
