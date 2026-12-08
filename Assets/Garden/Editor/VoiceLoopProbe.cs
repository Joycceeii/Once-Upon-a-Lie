// Diagnostic for the "suspect repeats his line forever" bug: plays a real MiniMax reply clip on Bajie's AudioSource the
// way InterrogationCharacter.Ask does (silent, batch mode) and logs whether the clip restarts.
//   Unity -batchmode -projectPath <WuzhuangCase> -executeMethod VoiceLoopProbe.Run   (env PROBE_MP3 = mp3 path)
// Report: _models/courtyard_atlas/voice_loop_probe.txt
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using WhoseStory;

[InitializeOnLoad]
public static class VoiceLoopProbe
{
    const string Key = "VoiceLoopProbe.active";
    static VoiceLoopProbe() { EditorApplication.update += Tick; }
    static readonly StringBuilder log = new StringBuilder();
    static double t0; static int phase; static UnityWebRequest req; static AudioSource src; static AudioClip clip;
    static float lastTime; static int restarts, frames; static double playAt;

    public static void Run()
    {
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying) { if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(0); } return; }
        if (t0 == 0) t0 = EditorApplication.timeSinceStartup;
        double t = EditorApplication.timeSinceStartup - t0;
        if (phase == 0 && t > 4)
        {
            var cf = Object.FindFirstObjectByType<CaseFilePanel>(); if (cf && CaseFilePanel.IsOpen) cf.Close();
            string mp3 = System.Environment.GetEnvironmentVariable("PROBE_MP3");
            req = UnityWebRequestMultimedia.GetAudioClip("file://" + mp3, AudioType.MPEG); req.SendWebRequest(); phase = 1;
        }
        else if (phase == 1 && req.isDone)
        {
            clip = DownloadHandlerAudioClip.GetContent(req);
            var mgr = Object.FindFirstObjectByType<InterrogationManager>();
            var c = mgr.characters[1];
            src = c.GetComponent<AudioSource>();
            log.AppendLine($"clip length={clip.length:F3}s samples={clip.samples} freq={clip.frequency} ch={clip.channels} loadType={clip.loadType} loop={src.loop}");
            src.clip = clip; src.Play(); playAt = t; phase = 2;   // as InterrogationCharacter.Ask
        }
        else if (phase == 2)
        {
            frames++;
            var voice = src.GetComponent<CharacterVoice>();
            if (src.isPlaying && src.time + 0.2f < lastTime) { restarts++; log.AppendLine($"  t={t - playAt:F2}s RESTART (time {lastTime:F2} -> {src.time:F2}) voiceClip={(voice ? voice.CurrentClip : null)}"); }
            if (frames % 30 == 0) log.AppendLine($"  t={t - playAt:F2}s playing={src.isPlaying} time={src.time:F2} voiceSpeaking={(voice ? voice.IsSpeaking : false)}");
            lastTime = src.isPlaying ? src.time : 0;
            if (t - playAt > 30)
            {
                log.AppendLine($"restarts={restarts} stillPlaying={src.isPlaying}");
                File.WriteAllText(Path.Combine(GardenSetup.AtlasDir, "voice_loop_probe.txt"), log.ToString());
                phase = 3; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode();
            }
        }
    }
}
