using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds the Windows game to Builds/Windows/DrivingPermit.exe.
/// Menu: Driving Permit > Build Windows game. Batch: -executeMethod PlayerBuild.BuildWindows.
/// Run the built game with -autoplay to make it drive a short self-test tour (see AutoplayTour).
/// </summary>
public static class PlayerBuild
{
    const string Out = "Builds/Windows/DrivingPermit.exe";

    [MenuItem("Driving Permit/Build Windows game")]
    public static void BuildWindows()
    {
        PlayerSettings.productName = "Driving Permit";
        PlayerSettings.runInBackground = true;                       // keeps running when the window loses focus
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.defaultScreenWidth = 1920;
        PlayerSettings.defaultScreenHeight = 1080;
        Directory.CreateDirectory(Path.GetDirectoryName(Out));
        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Town.unity" },
            locationPathName = Out,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary s = report.summary;
        Debug.Log($"[PlayerBuild] {s.result}: {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors, {s.totalTime.TotalSeconds:0} s -> {Out}");
        if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
    }
}
