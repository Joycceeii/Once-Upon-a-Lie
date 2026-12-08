// Background music + courtyard ambience check (2026-12-08, Seed-Audio 1.5 clips): batch Play of the garden scene;
// checks that wuzhuang_music / wuzhuang_ambience / wuzhuang_water load and loop, and that music and ambience duck while
// someone talks (BackgroundMusic.Narrating) and come back up after.
//   Unity -batchmode -projectPath <WuzhuangCase> -executeMethod AudioCheck.Run
// Writes nothing; PASS / FAIL lines go to the log ("[AudioCheck]"). Exit code 1 on any FAIL.
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class AudioCheck
{
    const string Key = "AudioCheck.active";
    static AudioCheck() { EditorApplication.update += Tick; }

    public static void Run()
    {
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int frame, phase, fail, pass; static float m0, b0, w0, startT;
    static void Check(string what, bool ok) { if (ok) pass++; else fail++; Debug.Log("[AudioCheck] " + (ok ? "PASS " : "FAIL ") + what); }
    static AudioSource Src(object o, string f) => o == null ? null : (AudioSource)o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(fail == 0 ? 0 : 1); }
            return;
        }
        Time.captureFramerate = 30;
        var music = Object.FindAnyObjectByType<BackgroundMusic>(); var amb = Object.FindAnyObjectByType<GardenAmbience>();
        var ms = Src(music, "src"); var bed = Src(amb, "bed"); var water = Src(amb, "water");
        frame++;
        if (phase == 0)
        {
            // wait for the clips to load and the case file to close (it ducks everything while open)
            bool ready = ms && bed && water && !CaseFilePanel.IsOpen;
            if (!ready && frame < 20000) return;
            Check($"music loaded ({(ms && ms.clip ? ms.clip.length.ToString("F1") : "-")} s, loop {ms && ms.loop}, playing {ms && ms.isPlaying})", ms && ms.clip && ms.clip.length > 60f && ms.loop && ms.isPlaying);
            Check($"ambience bed loaded ({(bed && bed.clip ? bed.clip.length.ToString("F1") : "-")} s, 2D, loop)", bed && bed.clip && bed.clip.length > 20f && bed.loop && bed.isPlaying && bed.spatialBlend == 0f);
            Check($"pond water loaded ({(water && water.clip ? water.clip.length.ToString("F1") : "-")} s, 3D at the pond, loop)", water && water.clip && water.clip.length > 20f && water.loop && water.isPlaying && water.spatialBlend == 1f);
            if (!(ms && bed && water)) { phase = 9; return; }
            phase = 1; startT = Time.realtimeSinceStartup;
        }
        else if (phase == 1 && Time.realtimeSinceStartup - startT > 3f)   // settled at full level
        {
            m0 = ms.volume; b0 = bed.volume; w0 = water.volume;
            Check($"music at its level when nobody talks ({m0:F3})", m0 > 0.2f || !PlayerPrefs.HasKey("WhoseStory.Music") || PlayerPrefs.GetInt("WhoseStory.Music", 1) == 0);
            BackgroundMusic.Narrating++; phase = 2; startT = Time.realtimeSinceStartup;
        }
        else if (phase == 2 && Time.realtimeSinceStartup - startT > 2f)
        {
            Check($"someone talking: music ducks ({m0:F3} -> {ms.volume:F3})", ms.volume < m0 * 0.5f);
            Check($"someone talking: ambience bed ducks ({b0:F3} -> {bed.volume:F3})", bed.volume < b0 * 0.6f);
            Check($"someone talking: pond water ducks ({w0:F3} -> {water.volume:F3})", water.volume < w0 * 0.6f);
            BackgroundMusic.Narrating--; phase = 3; startT = Time.realtimeSinceStartup;
        }
        else if (phase == 3 && Time.realtimeSinceStartup - startT > 4f)
        {
            Check($"talk over: music back up ({ms.volume:F3})", ms.volume > m0 * 0.9f);
            Check($"talk over: ambience back up ({bed.volume:F3}, {water.volume:F3})", bed.volume > b0 * 0.9f && water.volume > w0 * 0.9f);
            phase = 9;
        }
        if (phase == 9)
        {
            Debug.Log($"[AudioCheck] {pass} passed, {fail} failed");
            SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode();
        }
    }
}
