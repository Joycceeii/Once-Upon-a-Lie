// Opening film check (2026-12-08): batch Play of the garden scene with the full-screen IntroFilm.
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod IntroFilmTest.Run        film plays to the end
//   ... -executeMethod IntroFilmTest.RunSkip                                                         Space at ~10 s skips it
// Checks: the film starts before the case file, has an audio track routed to an AudioSource, music / ambience are silent
// under it, subtitles show the right cue (Chinese + English) at sample times, the case file opens after the film (and is
// not closed by the skip press), the next press starts the game; the skip run also checks a gamepad button and Esc on a
// fresh IntroFilm. No LLM calls, no XR (SilentBatchPlay), no sound (AudioListener muted in batch).
// Output: <WuzhuangCase>/_detail_photos/<yyyyMMdd_HHmm>_intro_film[_skip]/ (results.txt + NN_name.jpg). Exit code 1 on any FAIL.
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhoseStory;

[InitializeOnLoad]
public static class IntroFilmTest
{
    const string Key = "IntroFilmTest.active", SkipKey = "IntroFilmTest.skip";
    static IntroFilmTest() { EditorApplication.update += Tick; }

    public static void Run() => Start(false);
    public static void RunSkip() => Start(true);

    static void Start(bool skip)
    {
        ShaderUtil.allowAsyncCompilation = false;
        System.Environment.SetEnvironmentVariable("INTRO_FILM", "1");
        System.Environment.SetEnvironmentVariable("CASEFILE_KEEP", "1");
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true); SessionState.SetBool(SkipKey, skip);
        EditorApplication.EnterPlaymode();
    }

    static int phase, frame, shotNo, pass, fail, sampleIx; static float phaseT; static bool skipRun;
    static string outDir; static readonly System.Text.StringBuilder res = new System.Text.StringBuilder();
    static Keyboard kb; static Gamepad pad; static IntroFilm film, extra;
    static List<(float t, string name)> samples;
    static InputSettings.EditorInputBehaviorInPlayMode oldBehaviour; static InputSettings.BackgroundBehavior oldBg;

    static void Check(string what, bool ok) { if (ok) pass++; else fail++; res.AppendLine((ok ? "PASS  " : "FAIL  ") + what); Debug.Log("[IntroFilmTest] " + (ok ? "PASS " : "FAIL ") + what); }
    static AudioSource Src(object o, string f) => o == null ? null : (AudioSource)o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(o);
    static void Key1(UnityEngine.InputSystem.Key k, bool down) => InputSystem.QueueStateEvent(kb, down ? new KeyboardState(k) : new KeyboardState());
    static Canvas CaseCanvas() { foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.name == "CaseFilePanel") return c; return null; }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false))
            {
                SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done");
                InputSystem.settings.editorInputBehaviorInPlayMode = oldBehaviour; InputSystem.settings.backgroundBehavior = oldBg;
                EditorApplication.Exit(fail == 0 ? 0 : 1);
            }
            return;
        }
        Time.captureFramerate = 30;
        var cam = Camera.main; if (!cam) return;
        frame++;
        if (phase == 0)
        {
            skipRun = SessionState.GetBool(SkipKey, false);
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_detail_photos", System.DateTime.Now.ToString("yyyyMMdd_HHmm") + (skipRun ? "_intro_film_skip" : "_intro_film")));
            Directory.CreateDirectory(outDir);
            oldBehaviour = InputSystem.settings.editorInputBehaviorInPlayMode; oldBg = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            kb = InputSystem.AddDevice<Keyboard>("IntroTestKeyboard"); pad = InputSystem.AddDevice<Gamepad>("IntroTestGamepad");
            samples = new List<(float, string)> { (9.5f, "sub_title"), (23.5f, "sub_monkey"), (40.0f, "sub_pigsy"), (56.0f, "sub_demons"),
                (66.0f, "sub_chapters"), (80.5f, "sub_apprentices"), (92.0f, "sub_fruit"), (99.5f, "sub_night"), (107.0f, "sub_tree"),
                (114.0f, "sub_three"), (118.0f, "sub_judge") };   // v_F film (120.0 s), 2026-12-08
            phase = 1; phaseT = Time.time;
        }
        else if (phase == 1)   // the film appears first
        {
            film = Object.FindAnyObjectByType<IntroFilm>();
            if (!film) { if (Time.time - phaseT > 5f) { Check("IntroFilm created at start", false); phase = 90; } return; }
            Check("IntroFilm created at start, case file locked behind it (IsOpen, no case-file canvas yet)", CaseFilePanel.IsOpen && IntroFilm.Playing && CaseCanvas() == null);
            phase = 2; phaseT = Time.time;
        }
        else if (phase == 2)   // wait until it plays
        {
            if (!film.Player || !film.Player.isPlaying) { if (Time.time - phaseT > 20f) { Check("film started within 20 s", false); phase = 90; } return; }
            Check($"film playing: {film.Length:F1} s, {film.Player.width}x{film.Player.height}, audio tracks {film.Player.audioTrackCount}", film.Length > 70 && film.Player.width >= 1280);
            Check($"film audio routed to an AudioSource (mode {film.Player.audioOutputMode}, source playing {film.Audio && film.Audio.isPlaying})",
                  film.Player.audioTrackCount >= 1 && film.Player.audioOutputMode == UnityEngine.Video.VideoAudioOutputMode.AudioSource && film.Player.GetTargetAudioSource(0) == film.Audio);
            phase = 3; phaseT = Time.time; sampleIx = 0;
        }
        else if (phase == 3)
        {
            float t = (float)film.Time;
            if (t > 4f && t < 6f && frame % 30 == 0 && sampleIx == 0 && !mutedChecked)
            {
                mutedChecked = true;
                var ms = Src(Object.FindAnyObjectByType<BackgroundMusic>(), "src"); var amb = Object.FindAnyObjectByType<GardenAmbience>();
                var bed = Src(amb, "bed"); var water = Src(amb, "water");
                Check($"music / ambience / water silent under the film ({(ms ? ms.volume : -1):F3}, {(bed ? bed.volume : -1):F3}, {(water ? water.volume : -1):F3})",
                      (!ms || ms.volume < 0.01f) && (!bed || bed.volume < 0.01f) && (!water || water.volume < 0.01f));
            }
            if (skipRun && t >= 10f)
            {
                Shot(cam, "before_skip");
                Key1(UnityEngine.InputSystem.Key.Space, true); phase = 20; phaseT = Time.time; return;
            }
            if (sampleIx < samples.Count && t >= samples[sampleIx].t)
            {
                var exp = Expected(film, t);
                Check($"t={t:F1}s subtitle zh='{film.CurrentZh}' en='{film.CurrentEn}'", exp != null && film.CurrentZh == exp.zh && film.CurrentEn == exp.en);
                Shot(cam, samples[sampleIx].name); sampleIx++;
            }
            if (!film || film.Done)
            {
                Check($"film ended by itself after the last sample ({sampleIx}/{samples.Count} samples)", sampleIx == samples.Count && !film.Skipped);
                phase = 10; phaseT = Time.time;
            }
        }
        else if (phase == 10 || phase == 21)   // the case file follows
        {
            if (handR < 0) handR = Time.realtimeSinceStartup;
            if (Time.time - phaseT < 1.5f || Time.realtimeSinceStartup - handR < 1.5f) return;   // CaseFilePanel waits in real time
            handR = -1;
            var cv = CaseCanvas();
            Check($"after the film: case file open (IsOpen {CaseFilePanel.IsOpen}, canvas {(cv ? "yes" : "no")}), film gone, music no longer forced silent", CaseFilePanel.IsOpen && cv && !IntroFilm.Playing && !Object.FindAnyObjectByType<IntroFilm>());
            var still = cv ? cv.transform.Find("Mount/Paper/Video")?.GetComponent<UnityEngine.UI.RawImage>() : null;
            Check($"case file left column shows the still frame ({(still && still.texture ? still.texture.GetType().Name + " " + still.texture.width + "x" + still.texture.height : "none")}), no video player", still && still.texture is Texture2D && !Object.FindAnyObjectByType<CaseFilePanel>().GetComponent<UnityEngine.Video.VideoPlayer>());
            Shot(cam, "handoff_casefile");
            Key1(UnityEngine.InputSystem.Key.Space, true); phase = 11; phaseT = Time.time;
        }
        else if (phase == 11)
        {
            if (Time.time - phaseT < 0.2f) return;
            Key1(UnityEngine.InputSystem.Key.Space, false);
            if (Time.time - phaseT < 2f) return;
            var mgr = Object.FindAnyObjectByType<InterrogationManager>();
            Check($"second Space closes the case file and the game starts (IsOpen {CaseFilePanel.IsOpen}, questioning enabled {mgr && mgr.enabled})", !CaseFilePanel.IsOpen && mgr && mgr.enabled);
            Shot(cam, "game_started");
            phase = skipRun ? 30 : 90;
        }
        else if (phase == 20)   // skip run: Space at 10 s
        {
            if (Time.time - phaseT < 0.2f) return;
            Key1(UnityEngine.InputSystem.Key.Space, false);
            Check($"Space skipped the film (done {film == null || film.Done}, skipped {film == null || film.Skipped}, Playing {IntroFilm.Playing})", (film == null || (film.Done && film.Skipped)) && !IntroFilm.Playing);
            phase = 21; phaseT = Time.time;
        }
        else if (phase == 30)   // skip run: other buttons on a fresh film
        {
            extra = IntroFilm.Create(); phase = 31; phaseT = Time.time;
        }
        else if (phase == 31)
        {
            if (handR < 0) handR = Time.realtimeSinceStartup;
            if (Time.time - phaseT < 1.0f || Time.realtimeSinceStartup - handR < 0.8f) return;   // IntroFilm ignores presses in its first 0.4 s (real time)
            handR = -1;
            InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.South)); phase = 32; phaseT = Time.time;
        }
        else if (phase == 32)
        {
            if (Time.time - phaseT < 0.2f) return;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            Check($"gamepad A (south) skips the film (done {extra.Done})", extra.Done && extra.Skipped);
            extra = IntroFilm.Create(); phase = 33; phaseT = Time.time;
        }
        else if (phase == 33)
        {
            if (handR < 0) handR = Time.realtimeSinceStartup;
            if (Time.time - phaseT < 1.0f || Time.realtimeSinceStartup - handR < 0.8f) return;   // IntroFilm ignores presses in its first 0.4 s (real time)
            handR = -1;
            Key1(UnityEngine.InputSystem.Key.Escape, true); phase = 34; phaseT = Time.time;
        }
        else if (phase == 34)
        {
            if (Time.time - phaseT < 0.2f) return;
            Key1(UnityEngine.InputSystem.Key.Escape, false);
            Check($"Esc skips the film (done {extra.Done})", extra.Done && extra.Skipped);
            phase = 90;
        }
        if (phase == 90)
        {
            res.AppendLine($"\n{pass} passed, {fail} failed");
            File.WriteAllText(Path.Combine(outDir, "results.txt"), res.ToString());
            Debug.Log("[IntroFilmTest]\n" + res);
            SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); phase = 91;
        }
    }
    static bool mutedChecked; static float handR = -1;

    static IntroFilm.Cue Expected(IntroFilm f, float t)
    {
        var cues = (IntroFilm.Cue[])typeof(IntroFilm).GetField("cues", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
        foreach (var c in cues) if (t >= c.start && t < c.end) return c;
        return new IntroFilm.Cue { zh = "", en = "" };
    }

    // screen-overlay canvases are not drawn by Camera.Render: show them on this camera for the shot
    static void Shot(Camera cam, string name)
    {
        var changed = new List<Canvas>();
        foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.02f; changed.Add(c); }
        const int W = 1600, H = 900;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
        cam.targetTexture = rt; Canvas.ForceUpdateCanvases(); cam.Render(); cam.targetTexture = null;
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(outDir, $"{++shotNo:00}_{name}.jpg"), tex.EncodeToJPG(90)); Object.DestroyImmediate(tex);
        foreach (var c in changed) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
    }
}
