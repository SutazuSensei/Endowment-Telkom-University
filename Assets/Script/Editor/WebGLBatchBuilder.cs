using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WebGLBatchBuilder
{
    public static void BuildWebGL()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        string outDir = Path.GetFullPath("Builds/WebGL");
        Directory.CreateDirectory(outDir);

        var enabledScenes = System.Array.FindAll(EditorBuildSettings.scenes, s => s.enabled);
        string[] scenePaths = new string[enabledScenes.Length];
        for (int i = 0; i < enabledScenes.Length; i++)
        {
            scenePaths[i] = enabledScenes[i].path;
        }

        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = scenePaths,
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            options = BuildOptions.CleanBuildCache
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        BuildSummary summary = report.summary;
        Debug.Log($"[WebGLBatchBuilder] Result={summary.result}, Errors={summary.totalErrors}, Warnings={summary.totalWarnings}, Size={summary.totalSize} bytes");
        if (summary.result != BuildResult.Succeeded)
        {
            EditorApplication.Exit(1);
        }
    }
}
