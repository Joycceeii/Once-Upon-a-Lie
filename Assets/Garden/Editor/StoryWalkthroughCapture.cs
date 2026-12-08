// Scripted walkthrough of the garden case in Play mode (batch, no paid API):
//   opening case file -> rules note -> one offline question (pre-made reply clip) -> three-step accusation -> correct ending.
// Screenshots: _models/courtyard_atlas/capture/story/NN_name.jpg, log: story/walkthrough_log.txt
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod StoryWalkthroughCapture.BatchRun
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WhoseStory;

[InitializeOnLoad]
public static class StoryWalkthroughCapture
{
    const string Key = "StoryWalkthroughCapture.active";
    static string Out => Path.Combine(GardenSetup.AtlasDir, "capture", "story");
    static StoryWalkthroughCapture() { EditorApplication.update += Tick; }

    public static void BatchRun()
    {
        Directory.CreateDirectory(Out);
        System.Environment.SetEnvironmentVariable("CASEFILE_KEEP", "1");   // keep the opening panel open in batch mode
        ShaderUtil.allowAsyncCompilation = false;
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step, wait; static float t0 = -1; static bool done; static Vector3 p0; static Quaternion r0;
    static readonly StringBuilder log = new StringBuilder();

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false))
            {
                SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done");
                File.WriteAllText(Path.Combine(Out, "walkthrough_log.txt"), log.ToString());
                EditorApplication.Exit(0);
            }
            return;
        }
        Time.captureFramerate = 30;
        if (done) return;
        var cam = Camera.main; var mgr = Object.FindAnyObjectByType<InterrogationManager>();
        var panel = Object.FindAnyObjectByType<CaseFilePanel>(); var acc = Object.FindAnyObjectByType<AccusationController>();
        var bridge = Object.FindAnyObjectByType<GardenInterrogationBridge>();
        if (!cam || !mgr || !panel || !acc) return;
        if (t0 < 0) { t0 = Time.time; p0 = cam.transform.position; r0 = cam.transform.rotation; log.AppendLine($"scene ready; case file open={CaseFilePanel.IsOpen}, accusation case file={acc.HasCaseFile}"); }
        if (wait > 0) { wait--; return; }
        if (System.Environment.GetEnvironmentVariable("STORY_INTRO_ONLY") == "1") { IntroShots(cam, panel); return; }
        if (System.Environment.GetEnvironmentVariable("STORY_DEMO") == "1") { DemoFrames(cam, panel, mgr); return; }
        if (System.Environment.GetEnvironmentVariable("STORY_SIDEBAR") == "1") { SidebarShots(cam, panel, mgr, acc); return; }
        var c = mgr.characters;   // 0 Wukong, 1 Bajie, 2 Sha Wujing
        void Look(Vector3 at, float fov) { cam.fieldOfView = fov; cam.transform.SetPositionAndRotation(p0, Quaternion.LookRotation(at - p0)); }
        Vector3 Chest(int i) => c[i].transform.position + Vector3.up * 0.75f;
        switch (step)
        {
            case 0: wait = 20; break;   // let the scene and the panel settle
            case 1: Look(p0 + r0 * Vector3.forward * 3f, 50f); panel.Snap(); Shot(cam, "01_casefile"); break;
            case 2: panel.Close(); log.AppendLine("case file closed (A)"); wait = 6; break;
            case 3: Look(p0 + (r0 * Vector3.forward) * 3f + Vector3.down * 0.9f, 60f); panel.Snap(); Shot(cam, "02_rules_note"); break;
            case 4:
            {
                // one offline exchange: the same bridge call InterrogationManager makes, and a pre-made reply clip
                string q = "Sha Wujing, did Wukong leave the room last night?";
                log.AppendLine($"Q to {c[2].characterName}: {q}");
                if (bridge) bridge.OnQuestion(c[2], q);
                var src = c[2].GetComponent<AudioSource>();
                src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Test/en/shaseng_line_en.wav"); src.Play();
                log.AppendLine("reply (offline clip): \"I stayed with the luggage all evening. Big brother went out around the second watch.\"");
                wait = 25; break;
            }
            case 5: Look(Chest(2), 40f); panel.Snap(); Shot(cam, "03_question_sha"); break;
            case 6: acc.DebugOpen(); log.AppendLine("A: accusation opened -> " + acc.StageName); wait = 2; break;
            case 7: Look(Chest(2), 50f); acc.DebugRefresh(); Shot(cam, "04_accuse_rule1_eyewitness"); acc.DebugPick(2); log.AppendLine("rule 1 (never lies) -> Sha Wujing; now " + acc.StageName); break;
            case 8: Look(Chest(1), 50f); acc.DebugRefresh(); Shot(cam, "05_accuse_rule2_food"); acc.DebugPick(1); log.AppendLine("rule 2 (food liar) -> Bajie; now " + acc.StageName); break;
            case 9: Look(Chest(0), 50f); acc.DebugRefresh(); Shot(cam, "06_accuse_rule3_auto"); acc.DebugPick(0); log.AppendLine("rule 3 filled automatically; now " + acc.StageName); break;
            case 10: Look(Chest(1), 50f); acc.DebugRefresh(); Shot(cam, "07_accuse_idea"); acc.DebugPick(1); log.AppendLine("idea of the theft -> Bajie; now " + acc.StageName); break;
            case 11: Look(Chest(0), 50f); acc.DebugRefresh(); Shot(cam, "08_accuse_fruit"); acc.DebugPick(0); acc.DebugPickEvidence(EvidenceFound("striker")); acc.DebugPick(0); acc.DebugPickEvidence(EvidenceFound("lantern")); log.AppendLine("fruit + tree -> Wukong, each with its evidence when found (2026-12-08); now " + acc.StageName); wait = 2; break;
            case 12: Look(p0 + r0 * Vector3.forward * 3f, 60f); acc.DebugRefresh(); Shot(cam, "09_ending_correct"); break;
            default:
                done = true; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        step++;
    }

    static string EvidenceFound(string id) { var em = EvidenceManager.Instance; return em != null && em.FoundItems().Exists(i => i.id == id) ? id : ""; }

    // case file with the intro video playing: three shots at video times 2 s, 9 s and 16 s
    static readonly float[] IntroTimes = { 2f, 9f, 16f };
    static int introShot; static float introStart = -1;
    static void IntroShots(Camera cam, CaseFilePanel panel)
    {
        var vp = panel.GetComponent<UnityEngine.Video.VideoPlayer>();
        if (introStart < 0) { introStart = Time.realtimeSinceStartup; log.AppendLine("intro: video " + (vp ? vp.url : "missing")); }
        double vt = vp ? vp.time : 0;
        bool timeout = Time.realtimeSinceStartup - introStart > 60f;
        if (introShot < IntroTimes.Length && (vt >= IntroTimes[introShot] || timeout))
        {
            cam.fieldOfView = 55f; cam.transform.SetPositionAndRotation(p0, r0);
            panel.Snap();
            Shot(cam, $"intro_{introShot + 1}");
            log.AppendLine($"intro shot {introShot + 1} at video time {vt:F2}s (playing={vp && vp.isPlaying}, length={(vp ? vp.length : 0):F2}s)");
            introShot++;
        }
        if (introShot >= IntroTimes.Length) { done = true; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); }
    }

    // ~40 s demo at 30 fps: case file with the intro video (0-21 s), close it, walk up to Bajie (22-34 s), hold
    static int demoFrame;
    static void DemoFrames(Camera cam, CaseFilePanel panel, InterrogationManager mgr)
    {
        const int Total = 1200; float t = demoFrame / 30f;
        string dir = Path.Combine(Out, "demo_frames"); Directory.CreateDirectory(dir);
        if (demoFrame == 0) log.AppendLine("demo: start");
        if (t >= 21.5f && CaseFilePanel.IsOpen) { panel.Close(); log.AppendLine($"demo: case file closed at {t:F1}s"); }
        var bajie = mgr.characters[1].transform;
        Vector3 head = bajie.position + Vector3.up * 1.05f;
        Vector3 toCam = Vector3.ProjectOnPlane(p0 - bajie.position, Vector3.up).normalized;
        Vector3 near = bajie.position + toCam * 1.6f; near.y = p0.y;
        float u = Mathf.Clamp01((t - 22.5f) / 11f); u = u * u * (3 - 2 * u);
        Vector3 pos = Vector3.Lerp(p0, near, u);
        Quaternion look0 = r0, look1 = Quaternion.LookRotation(head - near);
        cam.fieldOfView = 55f;
        cam.transform.SetPositionAndRotation(pos, Quaternion.Slerp(look0, look1, Mathf.Clamp01((t - 22f) / 6f)));
        panel.Snap();
        foreach (var bb in Object.FindObjectsByType<YBillboard>(FindObjectsSortMode.None)) bb.Face(cam);
        Canvas.ForceUpdateCanvases();
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(1280, 720, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(dir, $"{demoFrame:0000}.jpg"), tex.EncodeToJPG(90)); Object.DestroyImmediate(tex);
        if (++demoFrame >= Total) { log.AppendLine($"demo: {Total} frames"); done = true; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); }
    }

    // sidebar test: close the case file, fill the notes with a made-up exchange (no API), then shoot
    // collapsed -> expanded -> "end the questioning?" -> accusation with the notes still open
    static int sbStep;
    static readonly (int who, bool q, string text)[] FakeTalk =
    {
        (0, true, "Did you eat a ginseng fruit last night?"), (0, false, "I ate nothing."),
        (1, true, "Did Wukong go out at the second watch?"), (1, false, "Wukong went out at the second watch, before midnight."),
        (1, true, "What did Wukong bring back with him?"), (1, false, "He came back empty-handed."),
        (2, true, "Did Wukong leave the room last night?"), (2, false, "Wukong went out twice. The first time was at the second watch, before midnight. The second time was after the scolding."),
        (2, true, "Who felled the tree?"), (2, false, "I did not see the tree fall. After the scolding I dozed off by the luggage and saw nothing more."),
    };
    static void SidebarShots(Camera cam, CaseFilePanel panel, InterrogationManager mgr, AccusationController acc)
    {
        var sb = InterrogationSidebar.Instance; if (!sb) return;
        var c = mgr.characters;
        void View() { cam.fieldOfView = 70f; cam.transform.SetPositionAndRotation(p0, r0); sb.Snap(); }
        switch (sbStep)
        {
            case 0: panel.Close(); log.AppendLine("sidebar: case file closed"); wait = 6; break;
            case 1:
                foreach (var (who, q, text) in FakeTalk) { if (q) sb.AddQuestion(c[who], text); else sb.AddAnswer(c[who], text); }
                log.AppendLine($"sidebar: {sb.LineCount} made-up lines added (no API)"); wait = 2; break;
            case 2: View(); Shot(cam, "sidebar_1_collapsed"); break;
            case 3: sb.SetExpanded(true); wait = 2; break;
            case 4: View(); Shot(cam, "sidebar_2_expanded"); break;
            case 5: acc.DebugRequestEnd(); wait = 2; break;
            case 6: View(); acc.DebugRefresh(); Shot(cam, "sidebar_3_confirm"); break;
            case 7: acc.DebugConfirmEnd(); wait = 2; break;
            case 8: cam.fieldOfView = 70f; cam.transform.SetPositionAndRotation(p0, Quaternion.LookRotation(c[2].transform.position + Vector3.up * 0.75f - p0)); sb.Snap(); acc.DebugRefresh(); Shot(cam, "sidebar_4_accuse"); log.AppendLine("sidebar: accusation stage " + acc.StageName); break;
            default: done = true; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        sbStep++;
    }

    static void Shot(Camera cam, string name)
    {
        Canvas.ForceUpdateCanvases();
        const int W = 1920, H = 1080;
        var big = RenderTexture.GetTemporary(new RenderTextureDescriptor(W * 2, H * 2, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
        cam.targetTexture = big; cam.Render(); cam.targetTexture = null;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 0) { sRGB = true });
        big.filterMode = FilterMode.Bilinear; Graphics.Blit(big, rt); RenderTexture.ReleaseTemporary(big);
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(Out, name + ((name.StartsWith("intro_") || name.StartsWith("sidebar_")) ? ".png" : ".jpg")), (name.StartsWith("intro_") || name.StartsWith("sidebar_")) ? tex.EncodeToPNG() : tex.EncodeToJPG(92)); Object.DestroyImmediate(tex);
        log.AppendLine("shot " + name);
    }
}
