using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class WindowsBuild
{
    [MenuItem("Build/打 Windows 包")]
    public static void Build()
    {
        string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath),
            "Builds/Windows-" + DateTime.Now.ToString("yyyyMMdd-HHmm"));
        Directory.CreateDirectory(folder);
        var options = new BuildPlayerOptions {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            locationPathName = Path.Combine(folder, "来练球吧.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Windows build failed: " + report.summary.result);
        Debug.Log("WINDOWS BUILD OK " + folder + " size=" + (report.summary.totalSize / (1024 * 1024)) + "MB");
    }
}
