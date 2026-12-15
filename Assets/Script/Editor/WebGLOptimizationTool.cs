#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WebGLOptimizationTool
{
    [MenuItem("Tools/Endowment/Apply WebGL Optimizations")]
    public static void ApplyWebGLOptimizations()
    {
        int texUpdated = OptimizeTextures();
        int meshUpdated = OptimizeMeshes();
        int audioUpdated = OptimizeAudio();
        OptimizePlayerSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[WebGLOpt] Done. Textures={texUpdated}, Meshes={meshUpdated}, Audio={audioUpdated}");
    }

    public static void ApplyAndBuildWebGL()
    {
        ApplyWebGLOptimizations();
        BuildWebGLOnly();
    }

    public static void BuildWebGLOnly()
    {
        AssetDatabase.Refresh();
        string[] scenes = new string[]
        {
            "Assets/Scene/Login.unity",
            "Assets/Scene/MainMenu.unity",
            "Assets/Scene/Aquarium.unity",
            "Assets/Scene/Store.unity",
            "Assets/Scene/BigAquarium.unity"
        };

        string outDir = Path.GetFullPath("Builds/WebGL");
        Directory.CreateDirectory(outDir);

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        BuildSummary summary = report.summary;
        Debug.Log($"[WebGLOpt] Build result={summary.result}, totalSize={summary.totalSize / (1024f * 1024f):F2} MB, errors={summary.totalErrors}, warnings={summary.totalWarnings}");

        if (summary.result != BuildResult.Succeeded)
        {
            throw new Exception($"WebGL build failed with {summary.totalErrors} errors.");
        }
    }

    private static int OptimizeTextures()
    {
        int count = 0;
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;

            // Skip TMP / IndieFlower font atlases
            if (path.IndexOf("TextMesh Pro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/Fonts/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) continue;

            int targetMaxSize = 1024;
            string lower = path.ToLowerInvariant();
            if (lower.Contains("normal") || lower.Contains("bump") || lower.Contains("rough") ||
                lower.Contains("metallic") || lower.Contains("spec") || lower.Contains("ao.") ||
                lower.Contains("/corals/") || lower.Contains("/vfx/") || lower.Contains("aura") ||
                lower.Contains("algae"))
            {
                targetMaxSize = 512;
            }

            TextureImporterPlatformSettings webgl = ti.GetPlatformTextureSettings("WebGL");
            bool changed = !webgl.overridden ||
                           webgl.maxTextureSize > targetMaxSize ||
                           webgl.textureCompression != TextureImporterCompression.Compressed ||
                           !webgl.crunchedCompression ||
                           webgl.compressionQuality != 50;

            if (changed)
            {
                webgl.name = "WebGL";
                webgl.overridden = true;
                webgl.maxTextureSize = Mathf.Min(webgl.maxTextureSize > 0 ? webgl.maxTextureSize : 2048, targetMaxSize);
                webgl.textureCompression = TextureImporterCompression.Compressed;
                webgl.crunchedCompression = true;
                webgl.compressionQuality = 50;
                ti.SetPlatformTextureSettings(webgl);
                ti.SaveAndReimport();
                count++;
            }
        }
        return count;
    }

    private static int OptimizeMeshes()
    {
        int count = 0;
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;

            ModelImporter mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) continue;

            bool isRock = path.IndexOf("CoralRock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                          path.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0;

            bool changed = false;
            if (!isRock && mi.isReadable)
            {
                mi.isReadable = false;
                changed = true;
            }
            if (mi.meshCompression == ModelImporterMeshCompression.Off)
            {
                mi.meshCompression = ModelImporterMeshCompression.Medium;
                changed = true;
            }
            if (changed)
            {
                mi.SaveAndReimport();
                count++;
            }
        }
        return count;
    }

    private static int OptimizeAudio()
    {
        int count = 0;
        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;

            AudioImporter ai = AssetImporter.GetAtPath(path) as AudioImporter;
            if (ai == null) continue;

            FileInfo fi = new FileInfo(path);
            bool isLongClip = fi.Exists && fi.Length > 100 * 1024;

            AudioImporterSampleSettings ss = ai.defaultSampleSettings;
            AudioClipLoadType desiredLoad = isLongClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;

            bool changed = !ai.forceToMono ||
                           ss.loadType != desiredLoad ||
                           ss.compressionFormat != AudioCompressionFormat.Vorbis ||
                           Mathf.Abs(ss.quality - 0.45f) > 0.05f;

            if (changed)
            {
                ai.forceToMono = true;
                ss.loadType = desiredLoad;
                ss.compressionFormat = AudioCompressionFormat.Vorbis;
                ss.quality = 0.45f;
                ai.defaultSampleSettings = ss;
                ai.SaveAndReimport();
                count++;
            }
        }
        return count;
    }

    private static void OptimizePlayerSettings()
    {
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.initialMemorySize = 256;
        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
        PlayerSettings.stripUnusedMeshComponents = true;
    }
}
#endif
