// Offline robustness test of the question -> answer -> voice flow against a local fake API (_models/story/fake_api_server.py).
// No paid calls: OpenAiClient sends everything to WHOSESTORY_TEST_SERVER (editor only). Silent (batch mode).
// Scenarios, one after another: normal answer, MiniMax failure, OpenAI timeout, verifier rewrite, switching suspect mid-answer.
// Each must end with the suspect free again (not busy, not speaking), the voice played at most once, a line in the notes.
//   Unity -batchmode -projectPath <WuzhuangCase> -executeMethod AskFlowProbe.Run
// Report: _models/courtyard_atlas/ask_flow_probe.txt
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Networking;
using WhoseStory;

[InitializeOnLoad]
public static class AskFlowProbe
{
    const string Key = "AskFlowProbe.active";
    static AskFlowProbe() { EditorApplication.update += Tick; }

    public static void Run()
    {
        EditorSceneManager.OpenScene(InterrogationGardenSetup.ScenePath);
        SessionState.SetBool(Key, true);
        EditorApplication.EnterPlaymode();
    }

    static readonly (string name, int who, string q, bool failTts, bool switchAway)[] Cases =
    {
        ("正常回答", 1, "NORMAL 八戒，你偷吃人参果了吗？", false, false),
        ("配音失败", 1, "NORMAL 八戒，你饿不饿？", true, false),
        ("OpenAI 超时", 2, "TIMEOUT 沙僧，那晚你看到什么？", false, false),
        ("校验触发重写", 0, "VERIFY 悟空，树是不是你推倒的？", false, false),
        ("回答中途换人", 1, "NORMAL 八戒，悟空回来带了什么？", false, true),
    };

    static readonly StringBuilder log = new StringBuilder();
    static double t0, caseStart; static int phase, idx = -1, restarts, plays; static float lastTime; static bool sawBusy, switched;
    static int notesBefore; static AudioClip lastClip;

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (SessionState.GetBool(Key + ".done", false)) { SessionState.EraseBool(Key); SessionState.EraseBool(Key + ".done"); EditorApplication.Exit(0); }
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        if (t0 == 0) { t0 = now; Application.logMessageReceived += (m, st, type) => { if (m.Contains("[WhoseStory]") || type == LogType.Exception || type == LogType.Error) log.AppendLine($"    log[{type}]: {m.Split('\n')[0]}"); }; }
        var mgr = Object.FindFirstObjectByType<InterrogationManager>();
        if (!mgr) return;
        if (phase == 0)
        {
            if (now - t0 < 4) return;
            var cf = Object.FindFirstObjectByType<CaseFilePanel>(); if (cf && CaseFilePanel.IsOpen) cf.Close();
            phase = 1; caseStart = now; return;
        }
        if (phase == 1)   // start the next case after a short pause
        {
            if (now - caseStart < 1.5) return;
            idx++;
            if (idx >= Cases.Length) { Finish(); return; }
            var c = Cases[idx];
            if (c.failTts) UnityWebRequest.Get(System.Environment.GetEnvironmentVariable("WHOSESTORY_TEST_SERVER") + "/fail_next_tts").SendWebRequest();
            restarts = 0; plays = 0; lastTime = 0; lastClip = null; sawBusy = false; switched = false;
            notesBefore = InterrogationSidebar.Instance ? InterrogationSidebar.Instance.LineCount : 0;
            var target = mgr.characters[c.who];
            if (!mgr.enabled) mgr.enabled = true;
            mgr.AskText(c.q, target);
            log.AppendLine($"== {idx + 1}. {c.name}: ask {target.characterName}: {c.q}");
            caseStart = now; phase = 2; return;
        }
        if (phase == 2)
        {
            var c = Cases[idx]; var ch = mgr.characters[c.who]; var src = ch.GetComponent<AudioSource>();
            double t = now - caseStart;
            if (ch.IsBusy) sawBusy = true;
            // a reply may be several sentence clips in a row: a new clip is a new play, the same clip jumping back is a restart
            if (src.isPlaying && (plays == 0 || src.clip != lastClip)) { plays++; lastClip = src.clip; lastTime = 0; }
            else if (src.isPlaying && src.time + 0.2f < lastTime) { plays++; restarts++; }
            lastTime = src.isPlaying ? src.time : lastTime;
            if (c.switchAway && !switched && src.isPlaying && src.time > 1.5f)
            {
                switched = true; var dm = Object.FindFirstObjectByType<DesktopMode>();
                if (dm) dm.Aim(2, true); else ch.StopSpeaking();
                log.AppendLine($"    t={t:F1}s switched to Sha Wujing while Bajie was speaking (desktop mode {(dm ? "yes" : "no")})");
            }
            bool done = sawBusy && !ch.IsBusy && !ch.IsSpeaking;
            if (done || t > 45)
            {
                int notes = InterrogationSidebar.Instance ? InterrogationSidebar.Instance.LineCount : -1;
                bool ok = done && restarts == 0 && notes >= notesBefore + 2;   // the question and the answer (or the no-answer line)
                log.AppendLine($"    finished after {t:F1}s: busy={ch.IsBusy} speaking={ch.IsSpeaking} voicePlays={plays} restarts={restarts} notes +{notes - notesBefore}");
                log.AppendLine($"    answer shown: {ch.LastReply} (lied={ch.LastLied})");
                log.AppendLine($"    RESULT: {(ok ? "PASS" : "FAIL")}");
                caseStart = now; phase = 1;
            }
        }
    }

    static void Finish()
    {
        File.WriteAllText(Path.Combine(GardenSetup.AtlasDir, "ask_flow_probe.txt"), log.ToString());
        phase = 9; SessionState.SetBool(Key + ".done", true); EditorApplication.ExitPlaymode();
    }
}
