// Screenshots and checks for the review fixes (2026-12-07): evidence progress in the notes, the "not all evidence found"
// reminder when ending the questioning, the ending panel with Master Zhenyuan's closing line (EN + ZH, and the text of all
// three endings), and the missing / placeholder API key message. Batch Play mode, flat-screen camera; screen-space
// panels are switched to the camera for the shot so they show in the picture. No API calls are made.
//   set REVIEW_SHOTS_DIR=<folder>
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod ReviewCapture.Run
// Writes new jpgs and review_log.txt into that folder; deletes nothing.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WhoseStory;

[InitializeOnLoad]
public static class ReviewCapture
{
    const string Key = "ReviewCapture.active";
    static ReviewCapture() { EditorApplication.update += Tick; }

    public static void Run()
    {
        ShaderUtil.allowAsyncCompilation = false;
        System.Environment.SetEnvironmentVariable("CASEFILE_KEEP", "1");
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step = -1, wait = 60, shotNo; static bool init;
    static string outDir; static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static readonly List<System.Action> plan = new List<System.Action>();
    static readonly List<string> logs = new List<string>();

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(0); }
            return;
        }
        Time.captureFramerate = 30;
        var cam = Camera.main; var em = EvidenceManager.Instance; var acc = Object.FindFirstObjectByType<AccusationController>();
        if (!cam || !em || !acc) return;
        if (!init)
        {
            init = true;
            Application.logMessageReceived += (m, st, type) => logs.Add($"[{type}] {m.Split('\n')[0]}");
            outDir = System.Environment.GetEnvironmentVariable("REVIEW_SHOTS_DIR");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_detail_photos", System.DateTime.Now.ToString("yyyyMMdd_HHmm") + "_review"));
            Directory.CreateDirectory(outDir);
            Build(cam, em, acc);
        }
        if (wait > 0) { wait--; return; }
        step++;
        if (step >= plan.Count)
        {
            log.AppendLine(); log.AppendLine("Log lines of interest:");
            foreach (var l in logs.Where(l => l.Contains("[KeyCheck]") || l.Contains("closing line") || l.Contains("[Music]") || l.StartsWith("[Error]") || l.StartsWith("[Exception]"))) log.AppendLine("  " + l);
            File.WriteAllText(Path.Combine(outDir, "review_log.txt"), log.ToString(), new System.Text.UTF8Encoding(false));
            SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        try { plan[step](); } catch (System.Exception e) { log.AppendLine("step " + step + " threw " + e); Debug.LogError(e); }
    }

    static void SetCloseUp(EvidenceManager em, EvidenceItem it) =>
        typeof(EvidenceManager).GetMethod("CloseUp", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(em, new object[] { it });

    static void GoTo(AccusationController acc, string stage)
    {
        var st = typeof(AccusationController).GetNestedType("Stage", BindingFlags.NonPublic);
        typeof(AccusationController).GetMethod("GoTo", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(acc, new[] { System.Enum.Parse(st, stage) });
    }

    static void Shot(Camera cam, string name)
    {
        Canvas.ForceUpdateCanvases();
        // screen-space overlay panels do not draw into a camera texture: hand them to the camera for this shot
        var moved = new List<Canvas>();
        foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (cv.isRootCanvas && cv.enabled && cv.gameObject.activeInHierarchy && cv.renderMode == RenderMode.ScreenSpaceOverlay)
            { cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = cam; cv.planeDistance = cam.nearClipPlane + 0.05f + 0.001f * (500 - cv.sortingOrder); moved.Add(cv); }
        Canvas.ForceUpdateCanvases();
        const int W = 1920, H = 1080;
        var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(W, H, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
        var prevT = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prevT;
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
        RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
        foreach (var cv in moved) cv.renderMode = RenderMode.ScreenSpaceOverlay;
        string file = $"{++shotNo:00}_{name}.jpg";
        File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToJPG(92)); Object.DestroyImmediate(tex);
        log.AppendLine($"{file}: t={Time.timeSinceLevelLoad:F1}s, lang {(GameLanguage.Chinese ? "zh" : "en")}");
    }

    static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]+>", "");

    static void Build(Camera cam, EvidenceManager em, AccusationController acc)
    {
        var mgr = Object.FindFirstObjectByType<InterrogationManager>();
        EvidenceItem Item(string id) => em.items.First(i => i && i.id == id);
        void Then(System.Action a, int frames = 3) { plan.Add(() => { a(); wait = frames; }); }

        Then(() => { GameLanguage.Set(false); Object.FindFirstObjectByType<CaseFilePanel>()?.Close(); log.AppendLine($"review capture {System.DateTime.Now:yyyy-MM-dd HH:mm}; key message at start: '{Plain(KeyCheck.Instance ? KeyCheck.Instance.Message : "(no KeyCheck)")}'"); }, 20);
        // 1. two pieces examined: the notes show 2/4
        Then(() =>
        {
            SetCloseUp(em, Item("striker")); SetCloseUp(em, null); SetCloseUp(em, Item("tunic")); SetCloseUp(em, null);
            var t = GameObject.Find("EvidenceHint"); if (t) t.SetActive(false);
            InterrogationSidebar.Instance.SetExpanded(true);
            log.AppendLine($"progress after 2 pieces: {InterrogationSidebar.EvidenceProgress()}");
        }, 5);
        Then(() => Shot(cam, "evidence_progress_2of4_en"));
        Then(() => GameLanguage.Set(true));
        Then(() => Shot(cam, "evidence_progress_2of4_zh"));
        // 2. ending the questioning with 2 of 4: the gentle reminder (going back is still possible)
        Then(() => { GameLanguage.Set(false); acc.DebugRequestEnd(); acc.DebugRefresh(); log.AppendLine("reminder (en): " + Plain(AccusationController.EvidenceReminder())); }, 5);
        Then(() => Shot(cam, "accuse_reminder_2of4_en"));
        Then(() => { GameLanguage.Set(true); acc.DebugRefresh(); log.AppendLine("reminder (zh): " + Plain(AccusationController.EvidenceReminder())); }, 5);
        Then(() => Shot(cam, "accuse_reminder_2of4_zh"));
        Then(() => { GoTo(acc, "Interrogating"); log.AppendLine("back to questioning: stage " + acc.StageName); }, 5);
        // 3. all four: 4/4, no reminder
        Then(() => { SetCloseUp(em, Item("lantern")); SetCloseUp(em, null); SetCloseUp(em, Item("rake")); SetCloseUp(em, null); GameLanguage.Set(false); log.AppendLine($"progress after 4 pieces: {InterrogationSidebar.EvidenceProgress()}; reminder now '{AccusationController.EvidenceReminder()}'"); }, 5);
        Then(() => Shot(cam, "evidence_progress_4of4_en"));
        // 4. accusation -> ending (correct), closing line
        Then(() =>
        {
            acc.DebugRequestEnd(); acc.DebugConfirmEnd();
            foreach (int pick in new[] { 2, 1, 0, 1 }) acc.DebugPick(pick);
            acc.DebugPick(0); acc.DebugPickEvidence("striker");   // fruit: Wukong, proved by the striker (2026-12-08)
            acc.DebugPick(0); acc.DebugPickEvidence("lantern");   // tree: Wukong, proved by the lantern
            InterrogationSidebar.Instance.SetExpanded(false);
        }, 45);
        Then(() => { acc.DebugRefresh(); log.AppendLine($"stage {acc.StageName}; ending kind {acc.EndingKind()}; closing line audio: {acc.LastEndingAudio}; music ducked by narration: {BackgroundMusic.Narrating}"); }, 3);
        Then(() => Shot(cam, "ending_correct_en"));
        Then(() => { GameLanguage.Set(true); acc.DebugRefresh(); }, 3);
        Then(() => Shot(cam, "ending_correct_zh"));
        // the other two endings (text only): change the picks behind the panel
        Then(() =>
        {
            var choices = (Dictionary<string, InterrogationCharacter>)typeof(AccusationController).GetField("choices", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(acc);
            var ending = typeof(AccusationController).GetMethod("CaseEndingText", BindingFlags.NonPublic | BindingFlags.Instance);
            var keep = new Dictionary<string, InterrogationCharacter>(choices);
            foreach (bool zh in new[] { false, true })
            {
                GameLanguage.Set(zh);
                choices["idea"] = mgr.characters[0];                       // idea wrong, tree right -> partly
                log.AppendLine($"[{(zh ? "zh" : "en")}] {acc.EndingKind()}: " + Plain((string)ending.Invoke(acc, null)).Split('\n').Take(3).Aggregate((a, b) => a + " / " + b));
                choices["tree"] = mgr.characters[1];                       // tree wrong -> wrong
                log.AppendLine($"[{(zh ? "zh" : "en")}] {acc.EndingKind()}: " + Plain((string)ending.Invoke(acc, null)).Split('\n').Take(3).Aggregate((a, b) => a + " / " + b));
                choices.Clear(); foreach (var kv in keep) choices[kv.Key] = kv.Value;
            }
            GameLanguage.Set(false); acc.DebugRefresh();
        }, 3);
        // 5. missing / placeholder key message
        Then(() => { GoTo(acc, "Interrogating"); System.Environment.SetEnvironmentVariable("WHOSESTORY_KEYCHECK_TEST", "missing"); KeyCheck.Instance.Check(); KeyCheck.Instance.Show(true); log.AppendLine("missing: " + Plain(KeyCheck.Instance.Message).Replace("\n", " | ")); }, 5);
        Then(() => Shot(cam, "keycheck_missing_en"));
        Then(() => { GameLanguage.Set(true); }, 5);
        Then(() => Shot(cam, "keycheck_missing_zh"));
        Then(() => { GameLanguage.Set(false); System.Environment.SetEnvironmentVariable("WHOSESTORY_KEYCHECK_TEST", "placeholder"); KeyCheck.Instance.Check(); KeyCheck.Instance.Show(true); log.AppendLine("placeholder: " + Plain(KeyCheck.Instance.Message).Replace("\n", " | ")); }, 5);
        Then(() => Shot(cam, "keycheck_placeholder_en"));
        Then(() => { System.Environment.SetEnvironmentVariable("WHOSESTORY_KEYCHECK_TEST", null); KeyCheck.Instance.Check(); log.AppendLine($"real keys: message '{Plain(KeyCheck.Instance.Message)}'"); });
    }
}
