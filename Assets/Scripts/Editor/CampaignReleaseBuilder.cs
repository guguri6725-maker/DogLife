using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
public static class CampaignReleaseBuilder
{
    public const string Output = "Builds/DogLife_Campaign_20261025";
    [MenuItem("DogLife/Build/Windows Campaign (no exhibition features)")]
    public static void Build()
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output+"/build-status.txt","Building");
        try
        {
            var report = BuildPlayer(Output);
            File.WriteAllText(Output+"/build-status.txt",report.summary.result+"; errors="+report.summary.totalErrors+"; warnings="+report.summary.totalWarnings+"; bytes="+report.summary.totalSize+"; duration="+report.summary.totalTime);
            File.WriteAllText(Output+"/build-messages.txt",string.Join("\n",report.steps.SelectMany(s=>s.messages).Where(m=>m.type==UnityEngine.LogType.Error||m.type==UnityEngine.LogType.Exception).Select(m=>m.content)));
        }
        catch(Exception e){File.WriteAllText(Output+"/build-status.txt","Failed: "+e);throw;}
    }

    [MenuItem("DogLife/Build/Windows Campaign to Folder...")]
    public static void BuildToSelectedFolder()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var folder = EditorUtility.OpenFolderPanel("DogLife Windows 빌드 폴더 선택", desktop, "");
        if (string.IsNullOrEmpty(folder)) return;
        var report = BuildPlayer(folder);
        if (report.summary.result == BuildResult.Succeeded)
            EditorUtility.RevealInFinder(report.summary.outputPath);
    }

    private static BuildReport BuildPlayer(string folder)
    {
        var scenes = EditorBuildSettings.scenes
            .Where(scene => scene.enabled && !scene.path.StartsWith("Assets/Scenes/SpringValley/", StringComparison.Ordinal))
            .Select(scene => scene.path)
            .ToArray();
        if (scenes.FirstOrDefault() != "Assets/Scenes/Title.unity")
            throw new InvalidOperationException("The DogLife campaign must start in Assets/Scenes/Title.unity.");

        return BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = Path.Combine(folder, "DogLife.exe"),
            target = BuildTarget.StandaloneWindows64,
            subtarget = (int)StandaloneBuildSubtarget.Player,
            options = BuildOptions.None,
            extraScriptingDefines = new[] { "DOGLIFE_CAMPAIGN_BUILD" }
        });
    }
}
