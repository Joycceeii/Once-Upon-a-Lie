// Screenshots and checks for the evidence-required accusation (2026-12-08): the "who knocked the fruit down" and
// "who felled the tree" steps now ask for a suspect AND the piece of evidence that proves it (AccusationController
// kind "pickEvidence"). Batch Play mode, flat-screen camera, no API calls.
//   set ACCUSE_SHOTS_DIR=<folder>
//   Unity -batchmode -force-d3d12 -projectPath <WuzhuangCase> -executeMethod AccusationEvidenceShots.Run
// Writes NN_name.jpg + accuse_log.txt (PASS / FAIL lines) into that folder; deletes nothing.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WhoseStory;

[InitializeOnLoad]
public static class AccusationEvidenceShots
{
    const string Key = "AccusationEvidenceShots.active";
    static AccusationEvidenceShots() { EditorApplication.update += Tick; }

    public static void Run()
    {
        ShaderUtil.allowAsyncCompilation = false;
        System.Environment.SetEnvironmentVariable("CASEFILE_KEEP", "1");
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static int step = -1, wait = 60, shotNo, pass, fail; static bool init;
    static string outDir; static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static readonly List<System.Action> plan = new List<System.Action>();
    static readonly List<string> logs = new List<string>();

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(fail == 0 ? 0 : 1); }
            return;
        }
        Time.captureFramerate = 30;
        var cam = Camera.main; var em = EvidenceManager.Instance; var acc = Object.FindFirstObjectByType<AccusationController>();
        if (!cam || !em || !acc) return;
        if (!init)
        {
            init = true;
            Application.logMessageReceived += (m, st, type) => logs.Add($"[{type}] {m.Split('\n')[0]}");
            outDir = System.Environment.GetEnvironmentVariable("ACCUSE_SHOTS_DIR");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "_detail_photos", System.DateTime.Now.ToString("yyyyMMdd_HHmm") + "_accuse_evidence"));
            Directory.CreateDirectory(outDir);
            Build(cam, em, acc);
        }
        if (wait > 0) { wait--; return; }
        step++;
        if (step >= plan.Count)
        {
            log.AppendLine(); log.AppendLine($"PASS {pass}, FAIL {fail}");
            log.AppendLine("Log lines of interest:");
            foreach (var l in logs.Where(l => l.StartsWith("[Error]") || l.StartsWith("[Exception]") || l.Contains("verdict"))) log.AppendLine("  " + l);
            File.WriteAllText(Path.Combine(outDir, "accuse_log.txt"), log.ToString(), new System.Text.UTF8Encoding(false));
            SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode(); return;
        }
        try { plan[step](); } catch (System.Exception e) { fail++; log.AppendLine("FAIL step " + step + " threw " + e); Debug.LogError(e); }
    }

    static void Check(bool ok, string what) { if (ok) pass++; else fail++; log.AppendLine((ok ? "PASS " : "FAIL ") + what); }

    static void SetCloseUp(EvidenceManager em, EvidenceItem it) =>
        typeof(EvidenceManager).GetMethod("CloseUp", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(em, new object[] { it });

    static void GoTo(AccusationController acc, string stage)
    {
        var st = typeof(AccusationController).GetNestedType("Stage", BindingFlags.NonPublic);
        typeof(AccusationController).GetMethod("GoTo", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(acc, new[] { System.Enum.Parse(st, stage) });
    }

    static string Label(AccusationController acc)
    {
        var f = typeof(AccusationController).GetField("label", BindingFlags.NonPublic | BindingFlags.Instance);
        var t = (UnityEngine.UI.Text)f.GetValue(acc);
        return t ? Plain(t.text) : "";
    }

    static void Shot(Camera cam, string name)
    {
        Canvas.ForceUpdateCanvases();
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
        log.AppendLine($"{file}: lang {(GameLanguage.Chinese ? "zh" : "en")}");
    }

    static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]+>", "");

    static void Build(Camera cam, EvidenceManager em, AccusationController acc)
    {
        var mgr = Object.FindFirstObjectByType<InterrogationManager>();
        EvidenceItem Item(string id) => em.items.First(i => i && i.id == id);
        void Then(System.Action a, int frames = 3) { plan.Add(() => { a(); wait = frames; }); }
        void Look(int who) { var c = mgr.characters[who]; cam.transform.rotation = Quaternion.LookRotation(c.transform.position + Vector3.up * 0.3f - cam.transform.position); }
        void Panel(string name) { acc.DebugRefresh(); log.AppendLine($"  [{name}] {Label(acc).Replace("\n", " | ")}"); }
        var choicesF = typeof(AccusationController).GetField("choices", BindingFlags.NonPublic | BindingFlags.Instance);
        var evF = typeof(AccusationController).GetField("evidenceChoices", BindingFlags.NonPublic | BindingFlags.Instance);

        Then(() =>
        {
            GameLanguage.Set(false); Object.FindFirstObjectByType<CaseFilePanel>()?.Close();
            log.AppendLine($"accusation evidence capture {System.DateTime.Now:yyyy-MM-dd HH:mm}");
        }, 20);

        // ---------- A. a player who found no evidence (questioning only)
        Then(() =>
        {
            var t = GameObject.Find("EvidenceHint"); if (t) t.SetActive(false);
            foreach (var it in em.items) if (it) it.Found = false;
            acc.DebugRequestEnd(); acc.DebugConfirmEnd();
            foreach (int pick in new[] { 2, 1, 0, 1 }) acc.DebugPick(pick);
            Check(acc.StageName == "Choosing step 4 fruit", "after the rule and idea steps the fruit step comes next: " + acc.StageName);
            Look(0);
        }, 5);
        Then(() => { Panel("fruit, choose suspect"); Shot(cam, "A1_fruit_choose_suspect_en"); });
        Then(() =>
        {
            acc.DebugPick(0);
            Check(acc.InSupportPhase && AccusationController.PickingEvidence, "picking Wukong opens the evidence question (" + acc.StageName + ")");
            Check(!acc.DebugPickEvidence("striker"), "an evidence piece not found cannot be chosen");
        }, 3);
        Then(() => { Panel("fruit evidence, none found"); Shot(cam, "A2_fruit_no_evidence_en"); });
        Then(() => { GameLanguage.Set(true); }, 3);
        Then(() => { Panel("fruit evidence, none found (zh)"); Shot(cam, "A3_fruit_no_evidence_zh"); });
        Then(() =>
        {
            GameLanguage.Set(false);
            Check(acc.DebugPickEvidence(""), "continue without evidence");
            Check(acc.StageName == "Choosing step 5 tree", "tree step next: " + acc.StageName);
            acc.DebugPick(0); acc.DebugPickEvidence("");
            Check(acc.StageName.StartsWith("Ending"), "ending reached: " + acc.StageName);
            string kind = acc.EndingKind();
            Check(kind == "partly", "all suspects right but no evidence -> 'partly' (got " + kind + ")");
            InterrogationSidebar.Instance.SetExpanded(false);
        }, 45);
        Then(() => { Panel("ending, no evidence"); Shot(cam, "A4_ending_no_evidence_en"); });

        // ---------- B. a player who examined three of the four pieces
        Then(() =>
        {
            GoTo(acc, "Interrogating");
            foreach (var id in new[] { "striker", "tunic", "lantern" }) { SetCloseUp(em, Item(id)); SetCloseUp(em, null); }
            acc.DebugOpen();
            foreach (int pick in new[] { 2, 1, 0, 1 }) acc.DebugPick(pick);
            Look(0);
        }, 5);
        Then(() => { acc.DebugPick(0); }, 3);
        Then(() => { Panel("fruit evidence, 3 of 4 found"); Shot(cam, "B1_fruit_evidence_list_en"); });
        Then(() => { GameLanguage.Set(true); }, 3);
        Then(() => { Panel("fruit evidence, 3 of 4 found (zh)"); Shot(cam, "B2_fruit_evidence_list_zh"); });
        Then(() =>
        {
            GameLanguage.Set(false);
            Check(!acc.DebugPickEvidence("rake"), "the rake was not examined, so it cannot be chosen");
            Check(acc.DebugPickEvidence("tunic"), "tunic chosen for the fruit");
            Look(0);
        }, 3);
        Then(() => { acc.DebugPick(0); }, 3);
        Then(() => { Panel("tree evidence"); Shot(cam, "B3_tree_evidence_list_en"); });
        Then(() =>
        {
            Check(acc.DebugPickEvidence("lantern"), "lantern chosen for the tree");
            Check(acc.EndingKind() == "correct", "every step right with the tunic + lantern -> correct (got " + acc.EndingKind() + ")");
            InterrogationSidebar.Instance.SetExpanded(false);
        }, 45);
        Then(() => { Panel("ending correct"); Shot(cam, "B4_ending_correct_en"); });
        Then(() => { GameLanguage.Set(true); }, 3);
        Then(() => { Panel("ending correct (zh)"); Shot(cam, "B5_ending_correct_zh"); });

        // ---------- C. logic of the other choices (behind the ending panel)
        Then(() =>
        {
            GameLanguage.Set(false);
            var ev = (Dictionary<string, string>)evF.GetValue(acc);
            var ch = (Dictionary<string, InterrogationCharacter>)choicesF.GetValue(acc);
            var keepEv = new Dictionary<string, string>(ev); var keepCh = new Dictionary<string, InterrogationCharacter>(ch);
            void Try(string what, System.Action set, string expect)
            {
                ev.Clear(); foreach (var kv in keepEv) ev[kv.Key] = kv.Value; ch.Clear(); foreach (var kv in keepCh) ch[kv.Key] = kv.Value;
                set(); string k = acc.EndingKind(); Check(k == expect, $"{what} -> {expect} (got {k})");
            }
            Try("fruit proved by the striker", () => ev["fruit"] = "striker", "correct");
            Try("fruit 'proved' by the rake", () => ev["fruit"] = "rake", "partly");
            Try("fruit 'proved' by the lantern", () => ev["fruit"] = "lantern", "partly");
            Try("tree 'proved' by the rake", () => ev["tree"] = "rake", "partly");
            Try("tree 'proved' by the tunic", () => ev["tree"] = "tunic", "partly");
            Try("tree 'proved' by the striker", () => ev["tree"] = "striker", "partly");
            Try("tree pinned on Bajie with the lantern", () => ch["tree"] = mgr.characters[1], "wrong");
            Try("fruit pinned on Bajie with the tunic", () => ch["fruit"] = mgr.characters[1], "partly");
            Try("idea pinned on Wukong", () => ch["idea"] = mgr.characters[0], "partly");
            ev.Clear(); foreach (var kv in keepEv) ev[kv.Key] = kv.Value; ch.Clear(); foreach (var kv in keepCh) ch[kv.Key] = kv.Value;
            // a wrong-evidence ending as the player would see it
            ev["tree"] = "rake"; acc.DebugRefresh();
        }, 5);
        Then(() => { Panel("ending, tree proved by the rake"); Shot(cam, "C1_ending_rake_partly_en"); });

        // ---------- D. back from the evidence question returns to the suspect choice
        Then(() =>
        {
            GoTo(acc, "Interrogating"); acc.DebugOpen();
            foreach (int pick in new[] { 2, 1, 0, 1 }) acc.DebugPick(pick);
            acc.DebugPick(1);
            var m = typeof(AccusationController).GetMethod("PrevCaseStep", BindingFlags.NonPublic | BindingFlags.Instance);
            m.Invoke(acc, null);
            Check(acc.StageName == "Choosing step 4 fruit" && !acc.InSupportPhase, "B from the evidence question goes back to choosing the suspect: " + acc.StageName);
            m.Invoke(acc, null);
            Check(acc.StageName == "Choosing step 3 idea", "B again goes back to the idea step: " + acc.StageName);
        }, 3);
    }
}
