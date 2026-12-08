// Windows flat-screen build of the garden case (keyboard + mouse, no headset).
//   Unity -batchmode -quit -projectPath <WuzhuangCase> -executeMethod DesktopBuild.BatchBuild
// Output: E:\Unity\Builds\WhoseStory_Wuzhuang_Desktop\WhoseStory_Wuzhuang.exe
//  - only Interrogation_Garden is included
//  - OpenXR is not started automatically in this build (flat mode); the editor setting is restored afterwards
//  - no API key file ends up in the build: any *key*.txt copied into StreamingAssets is deleted from the output,
//    and the build fails loudly if one is still there. At run time the game reads keys from <game folder>\keys\ or
//    %USERPROFILE%\WhoseStoryKeys\ (OpenAiSettings.KeyPath).
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;

public static class DesktopBuild
{
    public static string OutDir => System.Environment.GetEnvironmentVariable("DESKTOP_OUT") ?? @"E:\Unity\Builds\WhoseStory_Wuzhuang_Desktop";   // DESKTOP_OUT: build somewhere else while the game is running
    public const string Exe = "WhoseStory_Wuzhuang.exe";

    [MenuItem("Tools/Garden/Build Windows desktop (flat) version")]
    public static void BatchBuild()
    {
        var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        bool oldInit = xr != null && xr.InitManagerOnStart;
        if (xr != null) { xr.InitManagerOnStart = false; EditorUtility.SetDirty(xr); AssetDatabase.SaveAssets(); }
        var oldMode = PlayerSettings.fullScreenMode; bool oldNative = PlayerSettings.defaultIsNativeResolution;
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow; PlayerSettings.defaultIsNativeResolution = true;   // full screen at the monitor's own resolution
        BuildReport report = null;
        try
        {
            Directory.CreateDirectory(OutDir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { InterrogationGardenSetup.ScenePath },
                locationPathName = Path.Combine(OutDir, Exe),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };
            report = BuildPipeline.BuildPlayer(opts);
        }
        finally
        {
            if (xr != null) { xr.InitManagerOnStart = oldInit; EditorUtility.SetDirty(xr); AssetDatabase.SaveAssets(); }
            PlayerSettings.fullScreenMode = oldMode; PlayerSettings.defaultIsNativeResolution = oldNative;
        }
        // scrub key files from the output, then check
        string data = Path.Combine(OutDir, Path.GetFileNameWithoutExtension(Exe) + "_Data");
        int scrubbed = 0;
        if (Directory.Exists(OutDir))
            foreach (var f in Directory.GetFiles(OutDir, "*key*.txt*", SearchOption.AllDirectories)) { File.Delete(f); scrubbed++; }
        var left = Directory.Exists(OutDir) ? Directory.GetFiles(OutDir, "*key*", SearchOption.AllDirectories).Where(f => f.EndsWith(".txt") || f.EndsWith(".txt.meta")).ToArray() : new string[0];
        long size = Directory.Exists(OutDir) ? Directory.GetFiles(OutDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;
        string summary = $"result={report?.summary.result} errors={report?.summary.totalErrors} size={size / 1048576.0:F0} MB scrubbed_key_files={scrubbed} key_files_left={left.Length} xr_init_restored={oldInit}";
        Debug.Log("[DesktopBuild] " + summary);
        File.WriteAllText(Path.Combine(GardenSetup.AtlasDir, "desktop_build_report.txt"), summary);
        if (Application.isBatchMode) EditorApplication.Exit(report != null && report.summary.result == BuildResult.Succeeded && left.Length == 0 ? 0 : 1);
    }
}
