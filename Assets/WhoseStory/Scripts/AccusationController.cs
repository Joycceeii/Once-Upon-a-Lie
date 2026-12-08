using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace WhoseStory
{
    // 指控与结局。审讯中按 A/X（编辑器里 Tab）进入指控：
    //   1. 看向一个角色，按 A 选定（编辑器里也可按 1/2/3）
    //   2. 按住扳机说出理由，松开后转成文字；不满意可以再按住重录
    //   3. 按 A 确认，指控对象和理由写进本局 JSONL 日志（event = "verdict"），然后显示结局
    //   4. 结局里按 A 重新开始（会开一个新的日志文件）
    // B/Y（编辑器里 Backspace）返回上一步。
    // 场景里有 InterrogationManager 就会自动挂上本组件，不需要改场景生成脚本。
    public class AccusationController : MonoBehaviour
    {
        [Tooltip("真正打碎镜子的人，对应 InterrogationCharacter.characterName")]
        public string culpritName = "Snow White";

        /// <summary>set by another panel (e.g. an opening case file) to hide this one and ignore its buttons</summary>
        public static bool ExternalBlock;

        /// <summary>hide the small 'ready to judge?' hint while questioning (a flat-screen bar shows the keys instead)</summary>
        public static bool HideIdleHint;

        /// <summary>true while the accusation / ending panels are up (other panels can step aside)</summary>
        public static bool Active { get; private set; }

        /// <summary>true during an "evidence" step of the accusation (choosing a piece of evidence, not a suspect)</summary>
        public static bool PickingEvidence => current != null && current.stage == Stage.Choosing && current.caseData != null
            && current.stepIndex < current.caseData.steps.Length
            && (current.caseData.steps[current.stepIndex].kind == "evidence" || current.supportPhase);
        // "pickEvidence" step (2026-12-08, evidence required): pick a suspect, then the piece of evidence that backs the charge;
        // both must be right for the step to count. supportPhase = the suspect is chosen, now choosing the evidence.
        bool supportPhase;
        static AccusationController current;
        readonly System.Collections.Generic.Dictionary<string, string> evidenceChoices = new System.Collections.Generic.Dictionary<string, string>();
        InputAction[] evPickKeys; InputAction evStick; int evCursor; Vector2 lastStick;

        // ---- optional case file (StreamingAssets/WhoseStory/<AccusationCase.caseFile>): multi-step accusation.
        // Without an AccusationCase component in the scene the original mirror-case flow is used unchanged.
        // support: for kind "pickEvidence", the evidence ids that back the charge ("striker|tunic" = either one); supportPrompt: the question for it
        [System.Serializable] public class CaseStep { public string id, kind, title, prompt, answer, support, supportPrompt, label; }
        [System.Serializable] public class CaseEndings { public string correct, partly, wrong, voiceCorrect, voicePartly, voiceWrong; }   // voice*: Master Zhenyuan's spoken closing line
        [System.Serializable] public class CaseSuspect { public string id, name; }
        [System.Serializable] public class CaseData
        {
            public string idleHint, busyHint, decisiveStep, truth; public bool askReason;
            public CaseStep[] steps; public CaseEndings endings; public CaseSuspect[] suspects;
        }
        CaseData caseEn, caseZh;   // <caseFile> and <caseFile>_zh.json (same steps and answers, Chinese text)
        CaseData caseData => GameLanguage.Chinese && caseZh != null ? caseZh : caseEn;
        static string L(string en, string zh) => GameLanguage.T(en, zh);
        int stepIndex;
        readonly System.Collections.Generic.Dictionary<string, InterrogationCharacter> choices = new System.Collections.Generic.Dictionary<string, InterrogationCharacter>();

        [Header("面板摆放")]
        public float panelDistance = 1.2f;

        enum Stage { Interrogating, Confirm, Choosing, Reason, Ending }

        Stage stage = Stage.Interrogating;
        InterrogationManager manager;
        InterrogationCharacter facing;
        InterrogationCharacter accused;

        bool recording;
        bool transcribing;
        string reason = "";
        string reasonNote = "";

        InputAction openAction;
        InputAction confirmAction;
        InputAction backAction;
        InputAction recordAction;
        InputAction[] pickKeys;

        Canvas canvas;
        RectTransform panel;
        Text label;
        Transform marker;
        float panelDown;
        bool snapPanel;

        // 自动挂载：每次加载场景都检查一遍，重开一局后也照样生效
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var found = FindFirstObjectByType<InterrogationManager>();
            if (found != null && found.GetComponent<AccusationController>() == null
                && FindFirstObjectByType<AccusationController>() == null)
            {
                found.gameObject.AddComponent<AccusationController>();
            }
        }

        static InputAction MakeButton(string name, params string[] bindings)
        {
            var action = new InputAction(name, InputActionType.Button);
            foreach (string b in bindings)
            {
                action.AddBinding(b);
            }
            action.Enable();
            return action;
        }

        void Awake()
        {
            manager = GetComponent<InterrogationManager>();
            QuestioningClosed = false; Active = false; current = this;
            if (manager == null)
            {
                manager = FindFirstObjectByType<InterrogationManager>();
            }

            openAction = MakeButton("Accuse",
                "<XRController>{RightHand}/primaryButton", "<XRController>{LeftHand}/primaryButton",
                "<Keyboard>/tab");
            confirmAction = MakeButton("Confirm",
                "<XRController>{RightHand}/primaryButton", "<XRController>{LeftHand}/primaryButton",
                "<Keyboard>/enter", "<Keyboard>/numpadEnter");
            backAction = MakeButton("Back",
                "<XRController>{RightHand}/secondaryButton", "<XRController>{LeftHand}/secondaryButton",
                "<Keyboard>/backspace", "<Keyboard>/escape");
            recordAction = MakeButton("RecordReason",
                "<XRController>{RightHand}/{TriggerButton}", "<XRController>{LeftHand}/{TriggerButton}",
                "<XRController>{RightHand}/trigger", "<XRController>{LeftHand}/trigger",
                "<Keyboard>/space");
            pickKeys = new[]
            {
                MakeButton("Pick1", "<Keyboard>/1", "<Keyboard>/numpad1"),
                MakeButton("Pick2", "<Keyboard>/2", "<Keyboard>/numpad2"),
                MakeButton("Pick3", "<Keyboard>/3", "<Keyboard>/numpad3"),
            };
            evPickKeys = new[]
            {
                MakeButton("Ev1", "<Keyboard>/1", "<Keyboard>/numpad1"), MakeButton("Ev2", "<Keyboard>/2", "<Keyboard>/numpad2"),
                MakeButton("Ev3", "<Keyboard>/3", "<Keyboard>/numpad3"), MakeButton("Ev4", "<Keyboard>/4", "<Keyboard>/numpad4"),
            };
            evStick = new InputAction("EvidenceStick", InputActionType.Value);
            evStick.AddBinding("<XRController>{RightHand}/primary2DAxis"); evStick.Enable();

            BuildPanel();
            BuildMarker();
            snapPanel = true;
        }

        void OnDestroy()
        {
            ReleaseNarration();
            openAction?.Dispose();
            confirmAction?.Dispose();
            backAction?.Dispose();
            recordAction?.Dispose();
            if (pickKeys != null)
            {
                foreach (InputAction a in pickKeys) a.Dispose();
            if (evPickKeys != null) foreach (InputAction a in evPickKeys) a.Dispose();
            evStick?.Dispose();
            if (current == this) current = null;
            }
        }

        Transform Head => manager != null && manager.playerHead != null
            ? manager.playerHead
            : (Camera.main != null ? Camera.main.transform : transform);

        bool InterrogationIdle()
        {
            if (manager == null) return false;
            if (manager.microphone != null && manager.microphone.IsRecording) return false;
            foreach (InterrogationCharacter c in manager.characters)
            {
                if (c != null && c.IsBusy) return false;
            }
            return true;
        }

        void Start()
        {
            var cfg = FindFirstObjectByType<AccusationCase>();
            if (cfg != null && !string.IsNullOrEmpty(cfg.caseFile))
            {
                string path = System.IO.Path.Combine(Application.streamingAssetsPath, "WhoseStory", cfg.caseFile);
                if (System.IO.File.Exists(path))
                {
                    caseEn = JsonUtility.FromJson<CaseData>(System.IO.File.ReadAllText(path));
                    string zhPath = System.IO.Path.ChangeExtension(path, null) + "_zh.json";
                    if (System.IO.File.Exists(zhPath)) caseZh = JsonUtility.FromJson<CaseData>(System.IO.File.ReadAllText(zhPath));
                    if (label != null) label.font = UiFont();   // Chinese glyphs from one OS font (crisper than the fallback)
                    if (!UnityEngine.XR.XRSettings.isDeviceActive && panel != null) MakeOverlay();   // flat screen: crisp, on the screen itself
                    Debug.Log($"[WhoseStory] accusation case file {cfg.caseFile}: {caseData.steps.Length} steps");
                    if (canvas != null && canvas.GetComponent<CanvasScaler>() == null) canvas.gameObject.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;   // sharper text
                }
                else Debug.LogWarning($"[WhoseStory] case file {path} missing; using the mirror case");
            }
        }

        static string SuspectId(InterrogationCharacter c) => c == null ? "" : c.characterName.Split(' ')[0];

        string DisplayName(InterrogationCharacter c)
        {
            if (c == null) return "";
            if (caseData?.suspects != null)
                foreach (var s in caseData.suspects) if (s.id == SuspectId(c)) return s.name;
            return c.characterName;
        }

        void Update()
        {
            if (manager == null) return;
            if (canvas != null) canvas.enabled = !ExternalBlock;
            if (ExternalBlock) { PlaceMarker(null); return; }

            // 每帧只做一次状态切换，避免同一下 A 键既打开指控又选定角色
            switch (stage)
            {
                case Stage.Interrogating: UpdateInterrogating(); break;
                case Stage.Confirm: UpdateConfirm(); break;
                case Stage.Choosing: UpdateChoosing(); break;
                case Stage.Reason: UpdateReason(); break;
                case Stage.Ending: UpdateEnding(); break;
            }

            FollowHead();
        }

        void UpdateInterrogating()
        {
            // 审讯模式下松开扳机之后才把审讯交还给 InterrogationManager，免得返回时误触录音
            if (!manager.enabled && !recordAction.IsPressed())
            {
                manager.enabled = true;
            }

            bool idle = manager.enabled && InterrogationIdle();
            if (canvas != null) canvas.enabled = !HideIdleHint;
            ShowPanel(idle
                    ? (caseData != null ? caseData.idleHint : "Ready to name the culprit?  Press <b>A</b> to accuse.")
                    : (caseData != null ? caseData.busyHint : "<color=#bbbbbb>Press <b>A</b> to accuse once they finish speaking.</color>"),
                700, 70, 28, 0.55f);

            if (caseData != null)
            {
                // case file: Tab, or holding A for one second, asks to end the questioning first (confirm panel)
                bool tab = Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
                openHeld = openAction.IsPressed() ? openHeld + Time.deltaTime : 0f;
                if (idle && (tab || openHeld >= 1f)) { openHeld = 0f; confirmArmed = false; manager.enabled = false; GoTo(Stage.Confirm); }
                return;
            }

            if (idle && openAction.WasPressedThisFrame())
            {
                manager.enabled = false;
                stepIndex = 0; supportPhase = false; choices.Clear(); evidenceChoices.Clear();
                GoTo(Stage.Choosing);
            }
        }

        // ---- "end the questioning?" confirmation (case file only) ----
        float openHeld;
        bool confirmArmed;
        bool questioningClosed;
        /// <summary>true once the player has confirmed the end of the questioning (other panels show it)</summary>
        public static bool QuestioningClosed { get; private set; }

        // review 2026-12-07: a gentle reminder when not every piece of evidence has been examined (continuing is still allowed)
        public static string EvidenceReminder()
        {
            var em = EvidenceManager.Instance;
            if (em == null || em.items == null) return "";
            int total = 0; foreach (var it in em.items) if (it) total++;
            int found = em.FoundItems().Count;
            if (total == 0 || found >= total) return "";
            return L($"<size=24><color=#ffd27a>Evidence found {found}/{total}.\nYou may want to search the courtyard first: the stone bench under the east corridor and the fallen ginseng tree.</color></size>\n\n",
                     $"<size=24><color=#ffd27a>已发现物证 {found}/{total}。\n建议先在院子里再找找：东边廊下的石案，还有倒下的人参果树。</color></size>\n\n");
        }

        void UpdateConfirm()
        {
            string reminder = EvidenceReminder();
            ShowPanel(L("<b>End the questioning?</b>\n\n" + reminder + "<size=26>You cannot ask any more questions after this.</size>\n\n" +
                        "<b>A</b> / Enter: end questioning and judge\n<b>B</b> / Backspace: keep questioning",
                        "<b>结束问讯？</b>\n\n" + reminder + "<size=26>结束后就不能再问话了。</size>\n\n" +
                        "<b>A</b> / 回车：结束问讯，开始指认\n<b>B</b> / Backspace：继续问话"),
                880, reminder.Length > 0 ? 520 : 400, 30, 0.6f);
            if (!openAction.IsPressed() && !confirmAction.IsPressed()) confirmArmed = true;   // the press that opened this panel must be released first
            if (confirmArmed && confirmAction.WasPressedThisFrame()) { EndQuestioning(); return; }
            if (backAction.WasPressedThisFrame()) GoTo(Stage.Interrogating);
        }

        void EndQuestioning()
        {
            questioningClosed = true; QuestioningClosed = true;
            manager.enabled = false;
            stepIndex = 0; supportPhase = false; choices.Clear(); evidenceChoices.Clear();
            Debug.Log("[WhoseStory] questioning closed by the player; accusation begins");
            GoTo(Stage.Choosing);
        }

        // ---- multi-step accusation from the case file ----
        void UpdateCaseStep()
        {
            CaseStep step = caseData.steps[stepIndex];
            string header = $"<size=24><color=#bbbbbb>{step.title}</color></size>\n<b>{step.prompt}</b>\n\n";
            string footer = L("\n\n<size=24><color=#bbbbbb>B: back</color></size>", "\n\n<size=24><color=#bbbbbb>B：返回</color></size>");
            if (step.kind == "evidence") { UpdateEvidenceStep(step, header, footer); return; }
            if (step.kind == "pickEvidence" && supportPhase)
            {
                choices.TryGetValue(step.id, out var named);
                string sh = $"<size=24><color=#bbbbbb>{step.title}</color></size>\n<b>{step.prompt}</b>  <b><color=#ffd27a>{DisplayName(named)}</color></b>\n\n<b>{step.supportPrompt}</b>\n\n";
                UpdateEvidenceStep(step, sh, footer);
                return;
            }

            if (step.kind == "auto")
            {
                InterrogationCharacter rest = AutoRuleHolder();
                choices[step.id] = rest;
                PlaceMarker(rest);
                ShowPanel(header + $"<size=44><b>{DisplayName(rest)}</b></size>\n\n" + L("Press <b>A</b> to continue.", "按 <b>A</b> 继续。") + footer, 820, 400, 30, 0.6f);
                if (confirmAction.WasPressedThisFrame()) NextCaseStep();
                else if (backAction.WasPressedThisFrame()) PrevCaseStep();
                return;
            }

            facing = Gazed();
            bool taken = step.kind == "rule" && facing != null && RuleTaken(facing);
            PlaceMarker(facing);
            string who = facing == null ? L("<color=#bbbbbb>Look at one of the three suspects.</color>", "<color=#bbbbbb>看向三个嫌疑人中的一个。</color>")
                : taken ? $"<size=40><b>{DisplayName(facing)}</b></size>\n" + L("<color=#ffcc66>already holds another rule</color>", "<color=#ffcc66>已经分到别的规矩了</color>")
                : $"<size=44><b>{DisplayName(facing)}</b></size>\n\n" + L("Press <b>A</b> to choose.", "按 <b>A</b> 选他。");
            ShowPanel(header + who + footer, 820, 420, 30, 0.6f);

            for (int i = 0; i < pickKeys.Length && i < manager.characters.Length; i++)
            {
                if (!pickKeys[i].WasPressedThisFrame()) continue;
                var c = manager.characters[i];
                if (step.kind == "rule" && RuleTaken(c)) return;
                PickSuspect(step, c); return;
            }
            if (facing != null && !taken && confirmAction.WasPressedThisFrame()) { PickSuspect(step, facing); return; }
            if (backAction.WasPressedThisFrame()) PrevCaseStep();
        }

        /// <summary>a suspect is chosen for the step: a "pickEvidence" step then asks for the supporting evidence</summary>
        void PickSuspect(CaseStep step, InterrogationCharacter c)
        {
            choices[step.id] = c;
            if (step.kind == "pickEvidence") { supportPhase = true; evCursor = 0; snapPanel = true; PlaceMarker(null); return; }
            NextCaseStep();
        }

        void ChooseEvidence(CaseStep step, string id)
        {
            evidenceChoices[step.id] = id;
            supportPhase = false;
            NextCaseStep();
        }

        static bool Supports(CaseStep s, string evidenceId)
        {
            if (string.IsNullOrEmpty(evidenceId)) return false;
            string accepted = s.kind == "evidence" ? s.answer : s.support;
            if (string.IsNullOrEmpty(accepted)) return false;
            foreach (string a in accepted.Split('|', ',')) if (a.Trim() == evidenceId) return true;
            return false;
        }

        InterrogationCharacter AutoRuleHolder()
        {
            foreach (var c in manager.characters)
                if (c != null && !RuleTaken(c)) return c;
            return null;
        }

        bool RuleTaken(InterrogationCharacter c)
        {
            for (int i = 0; i < stepIndex; i++)
            {
                var s = caseData.steps[i];
                if ((s.kind == "rule" || s.kind == "auto") && choices.TryGetValue(s.id, out var who) && who == c) return true;
            }
            return false;
        }

        void NextCaseStep()
        {
            snapPanel = true;
            if (++stepIndex < caseData.steps.Length) return;
            accused = choices.TryGetValue(caseData.decisiveStep, out var d) ? d : null;
            if (caseData.askReason) { reason = ""; reasonNote = ""; GoTo(Stage.Reason); }
            else { reason = CaseSummary(false); Commit(); }
        }

        void PrevCaseStep()
        {
            snapPanel = true;
            if (supportPhase)   // back from the evidence question of a "pickEvidence" step: choose the suspect again
            {
                supportPhase = false;
                var cur = caseData.steps[stepIndex];
                choices.Remove(cur.id); evidenceChoices.Remove(cur.id);
                return;
            }
            if (stepIndex == 0) { if (questioningClosed) return; PlaceMarker(null); GoTo(Stage.Interrogating); return; }
            stepIndex--;
            if (caseData.steps[stepIndex].kind == "auto" && stepIndex > 0) { choices.Remove(caseData.steps[stepIndex].id); stepIndex--; }   // the automatic step has nothing to undo
            choices.Remove(caseData.steps[stepIndex].id); evidenceChoices.Remove(caseData.steps[stepIndex].id);
        }

        // "evidence" step: the pieces examined are listed; up / down (right stick) and A, or 1-4
        void UpdateEvidenceStep(CaseStep step, string header, string footer)
        {
            PlaceMarker(null);
            var found = EvidenceManager.Instance != null ? EvidenceManager.Instance.FoundItems() : new System.Collections.Generic.List<EvidenceItem>();
            if (found.Count == 0)
            {
                ShowPanel(header + L("<color=#ffd27a>You examined no evidence, so there is nothing to back this charge.\nWithout proof it will not stand.</color>\n\nPress <b>A</b> to continue.",
                                     "<color=#ffd27a>你还没检查过任何物证，拿不出东西来支持这条指认。\n没有物证，这一条站不住。</color>\n\n按 <b>A</b> 继续。") + footer, 820, 460, 30, 0.6f);
                if (confirmAction.WasPressedThisFrame()) ChooseEvidence(step, "");
                else if (backAction.WasPressedThisFrame()) PrevCaseStep();
                return;
            }
            int move = 0; var k = Keyboard.current;
            if (k != null && (k.upArrowKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame)) move = -1;
            if (k != null && (k.downArrowKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame)) move = 1;
            Vector2 st = evStick.ReadValue<Vector2>();
            if (Mathf.Abs(st.y) > 0.6f && Mathf.Abs(lastStick.y) <= 0.6f) move = st.y > 0 ? -1 : 1;
            lastStick = st;
            evCursor = ((Mathf.Clamp(evCursor, 0, found.Count - 1) + move) % found.Count + found.Count) % found.Count;
            for (int i = 0; i < evPickKeys.Length && i < found.Count; i++)
                if (evPickKeys[i].WasPressedThisFrame()) { ChooseEvidence(step, found[i].id); return; }
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < found.Count; i++)
                sb.Append(i == evCursor ? $"<color=#ffd27a><b>▶ {i + 1}. {found[i].DisplayName}</b></color>\n" : $"    {i + 1}. {found[i].DisplayName}\n");
            int total = 0; if (EvidenceManager.Instance != null && EvidenceManager.Instance.items != null) foreach (var it in EvidenceManager.Instance.items) if (it) total++;
            string missing = total > found.Count
                ? L($"\n<size=22><color=#ffd27a>Only the evidence you examined is listed ({found.Count}/{total}).</color></size>", $"\n<size=22><color=#ffd27a>这里只列出你检查过的物证（{found.Count}/{total}）。</color></size>")
                : "";
            ShowPanel(header + sb + missing + L("\n<size=24>Up / down (right stick), then <b>A</b> to choose.</size>", "\n<size=24>上下（右摇杆）移动，按 <b>A</b> 选定。</size>") + footer, 860, 560, 30, 0.6f);
            if (confirmAction.WasPressedThisFrame()) { ChooseEvidence(step, found[evCursor].id); return; }
            if (backAction.WasPressedThisFrame()) PrevCaseStep();
        }

        bool SuspectOk(CaseStep s, InterrogationCharacter c) => s.kind != "evidence" && c != null && SuspectId(c) == s.answer;
        bool EvidenceOk(CaseStep s) => evidenceChoices.TryGetValue(s.id, out var e) && Supports(s, e);
        bool StepOk(CaseStep s, InterrogationCharacter c) =>
            s.kind == "evidence" ? EvidenceOk(s) : s.kind == "pickEvidence" ? SuspectOk(s, c) && EvidenceOk(s) : SuspectOk(s, c);
        string ChosenEvidence(CaseStep s) => evidenceChoices.TryGetValue(s.id, out var e) && !string.IsNullOrEmpty(e) ? EvidenceName(e) : L("(no evidence)", "（没有物证）");
        string ChoiceName(CaseStep s, InterrogationCharacter c) =>
            s.kind == "evidence" ? ChosenEvidence(s) : s.kind == "pickEvidence" ? DisplayName(c) + L(", shown by ", "，物证：") + ChosenEvidence(s) : DisplayName(c);
        string StepAnswerName(CaseStep s)
        {
            if (s.kind == "evidence") return EvidenceName(s.answer);
            if (s.kind != "pickEvidence" || string.IsNullOrEmpty(s.support)) return AnswerName(s.answer);
            var names = new System.Collections.Generic.List<string>();
            foreach (string a in s.support.Split('|', ',')) names.Add(EvidenceName(a.Trim()));
            return AnswerName(s.answer) + L(", shown by ", "，物证：") + string.Join(L(" or ", "或"), names);
        }
        static string EvidenceName(string id) => EvidenceManager.Instance != null ? EvidenceManager.Instance.NameOf(id) : id;

        string CaseSummary(bool marks)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var s in caseData.steps)
            {
                choices.TryGetValue(s.id, out var c);
                bool ok = StepOk(s, c);
                if (marks) sb.Append(ok ? "<color=#7ddc7d>✓</color> " : "<color=#ff8a7a>✗</color> ");
                sb.Append(StepLabel(s)).Append(L(": ", "：")).Append(ChoiceName(s, c));
                if (marks && !ok) sb.Append(L($"  <color=#bbbbbb>(it was {StepAnswerName(s)})</color>", $"  <color=#bbbbbb>（其实是{StepAnswerName(s)}）</color>"));
                sb.Append(marks ? "\n" : "; ");
            }
            return sb.ToString();
        }

        static string StepLabel(CaseStep s) =>
            !string.IsNullOrEmpty(s.label) ? s.label
            : s.id == "fruit" ? L("Knocked the fruit down", "打下了果子")
            : s.id == "eyewitness" ? L("Never lies", "从不说谎") : s.id == "food" ? L("Lies about food", "说到吃的就说谎") : s.id == "self" ? L("Lies about himself", "说自己就说谎")
            : s.id == "idea" ? L("Planned the theft", "出的偷果主意") : s.id == "tree" ? L("Felled the tree", "推倒了果树") : s.id == "when" ? L("Shows when the tree fell", "说明树何时倒下") : s.id;

        string AnswerName(string id)
        {
            if (caseData?.suspects != null) foreach (var s in caseData.suspects) if (s.id == id) return s.name;
            return id;
        }

        /// <summary>"correct" (every step right, evidence included), "partly" (the decisive step's suspect right) or "wrong"</summary>
        public string EndingKind()
        {
            bool all = true, decisive = false;
            foreach (var s in caseData.steps)
            {
                choices.TryGetValue(s.id, out var c);
                bool ok = StepOk(s, c);
                all &= ok;
                if (s.id == caseData.decisiveStep) decisive = s.kind == "pickEvidence" ? SuspectOk(s, c) : ok;   // the right hand without the proof is still "partly"
            }
            return all ? "correct" : decisive ? "partly" : "wrong";
        }

        string ClosingLine(string kind) => caseData.endings == null ? null
            : kind == "correct" ? caseData.endings.voiceCorrect : kind == "partly" ? caseData.endings.voicePartly : caseData.endings.voiceWrong;

        string CaseEndingText()
        {
            string kind = EndingKind();
            string head = kind == "correct" ? caseData.endings.correct : kind == "partly" ? caseData.endings.partly : caseData.endings.wrong;
            string line = ClosingLine(kind);
            if (!string.IsNullOrEmpty(line))
                head += L($"\n<size=28><i><color=#e8d39a>Master Zhenyuan: “{line}”</color></i></size>", $"\n<size=28><i><color=#e8d39a>镇元大仙：“{line}”</color></i></size>");
            return head + L("\n\n<size=24><b>Your judgement</b>\n", "\n\n<size=24><b>你的判断</b>\n") + CaseSummary(true) + "\n" + caseData.truth + "</size>\n\n"
                + L("<color=#bbbbbb>Press <b>A</b> to play again.</color>", "<color=#bbbbbb>按 <b>A</b> 再玩一次。</color>");
        }

        // ---- Master Zhenyuan's closing line on the ending panel (review 2026-12-07)
        // 1. StreamingAssets/WhoseStory/zhenyuan_<kind>[_zh].(mp3|wav|ogg) when the file is there
        // 2. else OpenAI speech (the game's own TTS path, voice endingVoice) when it answers
        // 3. else a short temple-bell cue made in code
        [Header("结局：镇元大仙的收尾台词")]
        public string endingVoice = "onyx";
        public string endingVoiceInstructions = "An old, dignified Taoist immortal, master of a mountain temple. Slow, deep, calm, with quiet authority.";
        /// <summary>how the last closing line was played: "file", "tts", "cue" (tests read it)</summary>
        public string LastEndingAudio { get; private set; } = "";
        AudioSource endingSource; Coroutine endingRoutine; bool narratingHeld;
        void ReleaseNarration() { if (narratingHeld) { narratingHeld = false; BackgroundMusic.Narrating = Mathf.Max(0, BackgroundMusic.Narrating - 1); } }

        IEnumerator PlayClosingLine()
        {
            string kind = EndingKind();
            string line = ClosingLine(kind);
            if (endingSource == null) { endingSource = gameObject.AddComponent<AudioSource>(); endingSource.spatialBlend = 0f; endingSource.playOnAwake = false; }
            AudioClip clip = null; string how = "cue";
            string folder = System.IO.Path.Combine(Application.streamingAssetsPath, "WhoseStory");
            foreach (string name in GameLanguage.Chinese ? new[] { $"zhenyuan_{kind}_zh", $"zhenyuan_{kind}" } : new[] { $"zhenyuan_{kind}" })
            {
                foreach (var (ext, type) in new[] { (".mp3", AudioType.MPEG), (".wav", AudioType.WAV), (".ogg", AudioType.OGGVORBIS) })
                {
                    string path = System.IO.Path.Combine(folder, name + ext);
                    if (!System.IO.File.Exists(path)) continue;
                    using (var req = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace("\\", "/"), type))
                    {
                        yield return req.SendWebRequest();
                        if (req.result == UnityEngine.Networking.UnityWebRequest.Result.Success) { clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req); how = "file"; }
                    }
                    break;
                }
                if (clip != null) break;
            }
            if (clip == null && !string.IsNullOrEmpty(line) && manager != null && manager.client != null && !Application.isBatchMode)
            {
                string err = null;
                yield return Guarded(manager.client.Speak(line, endingVoice, endingVoiceInstructions, c => clip = c), e => err = e);
                if (clip != null) how = "tts"; else Debug.LogWarning("[WhoseStory] closing line speech failed, playing the cue instead: " + err);
            }
            if (stage != Stage.Ending) yield break;
            if (clip == null) clip = BellCue(kind);
            LastEndingAudio = how;
            Debug.Log($"[WhoseStory] ending {kind}: Master Zhenyuan's closing line via {how}: {line}");
            endingSource.clip = clip; endingSource.volume = how == "cue" ? 0.7f : 1f; endingSource.Play();
            BackgroundMusic.Narrating++; narratingHeld = true;
            while (endingSource != null && endingSource.isPlaying && stage == Stage.Ending) yield return null;
            ReleaseNarration();
        }

        /// <summary>a temple bell made in code: a few inharmonic partials with a slow decay (lower and darker when wrong)</summary>
        static AudioClip BellCue(string kind)
        {
            const int rate = 44100; float seconds = 3.2f;
            float f0 = kind == "correct" ? 392f : kind == "partly" ? 330f : 220f;
            float[] ratios = { 1f, 2.0f, 2.76f, 5.4f }, amps = { 0.55f, 0.25f, 0.14f, 0.06f }, decays = { 1.1f, 1.6f, 2.4f, 4f };
            var data = new float[(int)(rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate, v = 0;
                for (int k = 0; k < ratios.Length; k++) v += amps[k] * Mathf.Sin(2 * Mathf.PI * f0 * ratios[k] * t) * Mathf.Exp(-decays[k] * t);
                data[i] = v * Mathf.Clamp01(t / 0.004f) * 0.8f;
            }
            var c = AudioClip.Create("ending_bell_" + kind, data.Length, 1, rate, false); c.SetData(data, 0);
            return c;
        }

        // test hooks for scripted walkthroughs (no input devices in batch mode)
        public string StageName => stage.ToString() + (stage == Stage.Choosing && caseData != null ? $" step {stepIndex} {caseData.steps[stepIndex].id}{(supportPhase ? " evidence" : "")}" : "");
        public bool HasCaseFile => caseData != null;
        public void DebugOpen() { manager.enabled = false; stepIndex = 0; supportPhase = false; choices.Clear(); evidenceChoices.Clear(); GoTo(Stage.Choosing); }
        public void DebugRequestEnd() { confirmArmed = false; GoTo(Stage.Confirm); }
        public void DebugConfirmEnd() { EndQuestioning(); }
        public void DebugPick(int suspectIndex)
        {
            if (caseData == null || stage != Stage.Choosing) return;
            var step = caseData.steps[stepIndex];
            if (supportPhase || step.kind == "evidence") return;   // evidence is chosen with DebugPickEvidence
            if (step.kind == "auto") { choices[step.id] = AutoRuleHolder(); NextCaseStep(); return; }
            PickSuspect(step, manager.characters[suspectIndex]);
        }
        /// <summary>test hook: choose a piece of evidence (by id; "" = none) for the current evidence question.
        /// Only pieces the player has found can be chosen, as in the game; returns false otherwise.</summary>
        public bool DebugPickEvidence(string id)
        {
            if (caseData == null || stage != Stage.Choosing) return false;
            var step = caseData.steps[stepIndex];
            if (!(supportPhase || step.kind == "evidence")) return false;
            if (!string.IsNullOrEmpty(id))
            {
                bool ok = false;
                if (EvidenceManager.Instance != null) foreach (var it in EvidenceManager.Instance.FoundItems()) if (it.id == id) ok = true;
                if (!ok) return false;
            }
            ChooseEvidence(step, id);
            return true;
        }
        public bool InSupportPhase => supportPhase;
        /// <summary>flat screen: choose the suspect the view is on (a second click on him), as Enter does</summary>
        public void ConfirmFacing()
        {
            if (stage != Stage.Choosing || caseData == null) return;
            var step = caseData.steps[stepIndex];
            if (step.kind == "auto") { NextCaseStep(); return; }
            var f = Gazed();
            if (supportPhase || step.kind == "evidence") return;
            if (f == null || (step.kind == "rule" && RuleTaken(f))) return;
            PickSuspect(step, f);
        }

        public void DebugRefresh() { snapPanel = true; if (stage == Stage.Confirm) UpdateConfirm(); else if (stage == Stage.Choosing && caseData != null) { UpdateCaseStep(); } else if (stage == Stage.Ending) UpdateEnding(); FollowHead(); }

        void UpdateChoosing()
        {
            if (caseData != null) { UpdateCaseStep(); return; }
            facing = Gazed();
            PlaceMarker(facing);

            string who = facing != null
                ? $"<size=44><b>{facing.characterName}</b></size>\n\nPress <b>A</b> to accuse them."
                : "<color=#bbbbbb>Look at one of the three suspects.</color>";
            ShowPanel("<b>Who broke the mirror?</b>\n\n" + who + "\n\n<size=24><color=#bbbbbb>B: back to questioning</color></size>",
                760, 380, 30, 0.6f);

            for (int i = 0; i < pickKeys.Length && i < manager.characters.Length; i++)
            {
                if (pickKeys[i].WasPressedThisFrame())
                {
                    facing = manager.characters[i];
                    Choose();
                    return;
                }
            }

            if (facing != null && confirmAction.WasPressedThisFrame())
            {
                Choose();
                return;
            }

            if (backAction.WasPressedThisFrame())
            {
                PlaceMarker(null);
                GoTo(Stage.Interrogating);
            }
        }

        void Choose()
        {
            accused = facing;
            reason = "";
            reasonNote = "";
            PlaceMarker(accused);
            GoTo(Stage.Reason);
        }

        void UpdateReason()
        {
            MicrophoneCapture mic = manager.microphone;
            bool held = recordAction.IsPressed();

            if (held && !recording && !transcribing)
            {
                mic.Begin();
                recording = true;
                reasonNote = "";
            }
            else if (!held && recording)
            {
                recording = false;
                byte[] wav = mic.End();
                if (wav == null)
                {
                    reasonNote = "Too short. Hold the trigger while you speak.";
                }
                else
                {
                    StartCoroutine(TranscribeReason(wav));
                }
            }

            string body;
            if (recording)
            {
                body = "<color=#ff6666><b>● Recording…</b></color>\nRelease the trigger when you are done.";
            }
            else if (transcribing)
            {
                body = "<color=#bbbbbb>Listening back…</color>";
            }
            else if (!string.IsNullOrWhiteSpace(reason))
            {
                body = $"<i>\"{reason}\"</i>\n\nPress <b>A</b> to confirm.\n<size=24><color=#bbbbbb>Hold the trigger to say it again.</color></size>";
            }
            else
            {
                body = "Hold the <b>trigger</b> and say why.";
            }

            if (reasonNote.Length > 0)
            {
                body += $"\n<size=24><color=#ffcc66>{reasonNote}</color></size>";
            }

            ShowPanel($"You accuse <b>{accused.characterName}</b>.\n\n{body}\n\n<size=24><color=#bbbbbb>B: choose someone else</color></size>",
                820, 440, 30, 0.6f);

            if (recording || transcribing) return;

            if (confirmAction.WasPressedThisFrame())
            {
                if (string.IsNullOrWhiteSpace(reason))
                {
                    reasonNote = "Give a reason first.";
                    return;
                }
                Commit();
                return;
            }

            if (backAction.WasPressedThisFrame())
            {
                GoTo(Stage.Choosing);
            }
        }

        IEnumerator TranscribeReason(byte[] wav)
        {
            transcribing = true;
            string text = null;
            string error = null;
            yield return Guarded(manager.client.Transcribe(wav, t => text = t), e => error = e);
            transcribing = false;

            if (error != null)
            {
                Debug.LogWarning($"[WhoseStory] reason transcription failed: {error}");
                reasonNote = "Couldn't reach the speech service. Try again.";
                yield break;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                reasonNote = "Didn't catch that. Try again.";
            }
            else
            {
                reason = text.Trim();
            }
        }

        // OpenAiClient 出错时直接抛异常；这里逐步推进它并接住异常，免得指控界面卡在“转写中”
        static IEnumerator Guarded(IEnumerator inner, System.Action<string> onError)
        {
            while (true)
            {
                object current;
                try
                {
                    if (!inner.MoveNext()) yield break;
                    current = inner.Current;
                }
                catch (System.Exception e)
                {
                    onError(e.Message);
                    yield break;
                }
                yield return current;
            }
        }

        void Commit()
        {
            if (TranscriptLogger.Instance != null)
            {
                TranscriptLogger.Instance.WriteVerdict(accused != null ? accused.characterName : "", reason);
            }
            Debug.Log($"[WhoseStory] verdict: {(accused != null ? accused.characterName : "")} | {reason}");
            GoTo(Stage.Ending);
        }

        void UpdateEnding()
        {
            ShowPanel(caseData != null ? CaseEndingText() : EndingText(accused.characterName), 1100, caseData != null ? 1000 : 820, 28, 0.15f);

            if (confirmAction.WasPressedThisFrame())
            {
                Restart();
            }
        }

        const string Truth =
            "<b>What really happened</b>\n" +
            "At ten past nine the Queen took the mirror down to clean it and left it leaning on a chair. " +
            "She is sure she hung it back. She never did.\n" +
            "At half past nine Snow White came down the stairs with a basket, caught her foot on that chair, " +
            "and the mirror fell and broke. She told no one.\n" +
            "Pinocchio came in through the kitchen at nine in muddy boots, saw the Queen with the mirror, " +
            "heard someone on the stairs, and walked past the broken glass. Then he denied all of it.\n\n" +
            "<b>Their rules</b>\n" +
            "Pinocchio: every fact he gives about last night is false.\n" +
            "The Queen: always sincere, but wrong about the mirror.\n" +
            "Snow White: tells the truth, except for one moment she hides and denies.";

        string EndingText(string name)
        {
            bool correct = name == culpritName;
            string headline;
            if (correct)
            {
                headline = "<size=48><color=#7ddc7d><b>Case closed.</b></color></size>\n" +
                           "Snow White broke the mirror. It was an accident, and she was too frightened to say so.";
            }
            else if (name == "Queen")
            {
                headline = "<size=48><color=#ff8a7a><b>Wrong suspect.</b></color></size>\n" +
                           "The Queen did take the mirror down, and she believes every word she told you. But she did not break it.";
            }
            else if (name == "Pinocchio")
            {
                headline = "<size=48><color=#ff8a7a><b>Wrong suspect.</b></color></size>\n" +
                           "Pinocchio lied about everything, but lying is not breaking. He only walked past the glass.";
            }
            else
            {
                headline = $"<size=48><color=#ff8a7a><b>Wrong suspect.</b></color></size>\n{name} did not break the mirror.";
            }

            return headline + "\n\n<size=24>" + Truth + "</size>\n\n<color=#bbbbbb>Press <b>A</b> to play again.</color>";
        }

        void Restart()
        {
            Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
            else SceneManager.LoadScene(scene.name);
#endif
        }

        void GoTo(Stage next)
        {
            stage = next;
            if (canvas != null) canvas.enabled = true;
            Active = next != Stage.Interrogating;
            snapPanel = true;
            if (next != Stage.Reason)
            {
                reasonNote = "";
            }
            if (next == Stage.Ending || next == Stage.Interrogating)
            {
                PlaceMarker(next == Stage.Ending ? accused : null);
            }
            if (next == Stage.Ending && caseData != null)
            {
                if (endingRoutine != null) StopCoroutine(endingRoutine);
                endingRoutine = StartCoroutine(PlayClosingLine());
            }
        }

        // 与 InterrogationManager 一样用视线夹角判断在看谁
        InterrogationCharacter Gazed()
        {
            InterrogationCharacter best = null;
            float bestAngle = manager.maxAngle;
            Transform head = Head;

            foreach (InterrogationCharacter c in manager.characters)
            {
                if (c == null) continue;
                float angle = Vector3.Angle(head.forward, c.transform.position - head.position);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = c;
                }
            }
            return best;
        }

        // ---------- 头显里看得见的面板 ----------

        static Font uiFont;
        static Font UiFont()
        {
            if (uiFont == null)
            {
                try { uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 32); } catch { }
                if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return uiFont;
        }

        void BuildPanel()
        {
            var go = new GameObject("AccusationPanel");
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 100;
            panel = (RectTransform)go.transform;
            panel.localScale = Vector3.one * 0.001f;

            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.04f, 0.06f, 0.82f);
            bg.raycastTarget = false;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            label = textGo.AddComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = true;
            label.color = Color.white;
            label.raycastTarget = false;
            var rt = (RectTransform)textGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(30, 20);
            rt.offsetMax = new Vector2(-30, -20);
        }

        // keyboard names on a flat screen: A -> Enter, B -> Esc (the headset keeps A / B)
        static string ForKeyboard(string s) => s
            .Replace("<b>A</b> / Enter", "<b>Enter</b>").Replace("<b>A</b> / 回车", "<b>回车</b>")
            .Replace("<b>B</b> / Backspace", "<b>Esc</b>")
            .Replace("<b>A</b>", GameLanguage.T("<b>Enter</b>", "<b>回车</b>"))
            .Replace("B：返回", "Esc：返回").Replace("B: back", "Esc: back");

        void ShowPanel(string text, float width, float height, int fontSize, float down)
        {
            if (overlayPanel)
            {
                text = ForKeyboard(text);
                if (stage == Stage.Choosing && caseData != null && caseData.steps[stepIndex].kind != "auto" && caseData.steps[stepIndex].kind != "evidence" && !supportPhase)
                    text = text.Replace(GameLanguage.T("Press <b>Enter</b> to choose.", "按 <b>回车</b> 选他。"),
                        GameLanguage.T("<b>Enter</b> or click him again to choose", "按 <b>回车</b> 或再点他一下选定")) +
                        GameLanguage.T("\n<size=22><color=#bbbbbb>Click a suspect or a name below, or ◀ ▶, to turn to him; 1 / 2 / 3 picks directly</color></size>",
                                       "\n<size=22><color=#bbbbbb>点人或下方名字、或按 ◀ ▶ 换人；1 / 2 / 3 直接选</color></size>");
            }
            label.text = text;
            label.fontSize = fontSize;
            panel.sizeDelta = new Vector2(width, height);
            panelDown = down;
        }

        // 面板慢慢跟着头转，停在视线下方，不挡住角色
        // flat screen: the panel moves under a screen-space canvas (a world-space panel is soft on a monitor)
        bool overlayPanel;
        void MakeOverlay()
        {
            var ov = new GameObject("AccusationOverlay");
            var oc = ov.AddComponent<Canvas>(); oc.renderMode = RenderMode.ScreenSpaceOverlay; oc.sortingOrder = 180;
            var sc = ov.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
            var old = panel.GetComponent<CanvasScaler>(); if (old) Destroy(old);
            panel.SetParent(ov.transform, false);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            panel.localRotation = Quaternion.identity; panel.localScale = Vector3.one * 0.92f;
            overlayPanel = true;
        }

        void FollowHead()
        {
            if (overlayPanel) { panel.anchoredPosition3D = new Vector3(0, -panelDown * 260f, 0); return; }
            Transform head = Head;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = head.up;
            forward.Normalize();

            Vector3 target = head.position + forward * panelDistance + Vector3.down * panelDown;
            float k = snapPanel ? 1f : 1f - Mathf.Exp(-3f * Time.deltaTime);
            panel.position = Vector3.Lerp(panel.position, target, k);
            panel.rotation = Quaternion.LookRotation(panel.position - head.position, Vector3.up);
            snapPanel = false;
        }

        // 被看着或被指控的角色脚下一圈红环
        void BuildMarker()
        {
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "AccusationMarker";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.localScale = new Vector3(0.9f, 0.005f, 0.9f);
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                var mat = new Material(unlit);
                mat.SetColor("_BaseColor", new Color(0.9f, 0.15f, 0.15f));
                ring.GetComponent<MeshRenderer>().sharedMaterial = mat;
            }
            marker = ring.transform;
            ring.SetActive(false);
        }

        void PlaceMarker(InterrogationCharacter who)
        {
            if (who == null)
            {
                marker.gameObject.SetActive(false);
                return;
            }
            marker.gameObject.SetActive(true);
            // 角色根物体在胸口高度，脚底约低 1 米
            Vector3 p = who.transform.position;
            marker.position = new Vector3(p.x, p.y - 1f + 0.01f, p.z);
        }
    }
}
