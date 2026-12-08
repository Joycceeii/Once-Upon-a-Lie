// Automated (batch-mode) Play runs must never make sound on the owner's speakers: voice clips, narration and
// intro videos played during captures and walkthroughs are silenced here. Interactive editor sessions are untouched.
// 2026-12-07 (Duwen: "电脑时不时响哒哒两声"): every batch Play run also started the OpenXR runtime (Oculus / Meta Link),
// which brings the Link audio / headset devices up and down, and Windows plays its device connect / disconnect sound.
// Batch Play runs now leave XR off ("Initialize XR on Startup" is switched off only for that run, in memory, and put back
// when Play mode ends; the asset is never saved). Set WHOSESTORY_BATCH_XR=1 to keep XR for a batch run that needs it.
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.XR.Management;

[InitializeOnLoad]
public static class SilentBatchPlay
{
    static bool restoreXr;

    static SilentBatchPlay()
    {
        if (!Application.isBatchMode) return;
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.ExitingEditMode) XrOff();
            if (s == PlayModeStateChange.EnteredPlayMode) AudioListener.volume = 0f;
            if (s == PlayModeStateChange.EnteredEditMode) XrRestore();
        };
        EditorApplication.update += () => { if (EditorApplication.isPlaying && AudioListener.volume != 0f) AudioListener.volume = 0f; };
        EditorApplication.quitting += XrRestore;
    }

    static XRGeneralSettings Standalone() => XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);

    static void XrOff()
    {
        if (System.Environment.GetEnvironmentVariable("WHOSESTORY_BATCH_XR") == "1") return;
        var s = Standalone();
        if (s == null || !s.InitManagerOnStart) return;
        s.InitManagerOnStart = false; restoreXr = true;
        Debug.Log("[SilentBatchPlay] batch Play run: XR not started (no OpenXR runtime, no device sounds)");
    }

    static void XrRestore()
    {
        if (!restoreXr) return;
        restoreXr = false;
        var s = Standalone();
        if (s != null) s.InitManagerOnStart = true;
    }
}
