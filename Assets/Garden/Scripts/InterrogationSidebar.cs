// Left-side "interrogation notes" sidebar for the garden case (world-space, follows the head with a lag, never over the suspects).
//  - logs every question the player puts and every answer, with the speaker, in order; scrollable (mouse wheel / left stick)
//  - collapsed by default to a narrow tab; L, or the left controller's Y / menu button, toggles it
//  - "your three questions" (what the accusation asks) sit at the top, open by default (G folds them)
//  - the three rules sit in a foldable section under them (R toggles it)
//  - the bottom row is the "End questioning, prepare to accuse" button: Tab, or hold A for 1 s (handled by AccusationController)
//  - evidence progress (review 2026-12-07): "Evidence found n/4" / "已发现物证 n/4" under the title and on the collapsed tab
//  - every line is also appended to <persistentDataPath>/wuzhuang_transcripts/transcript_<time>.txt
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WhoseStory;

public class InterrogationSidebar : MonoBehaviour
{
    public string rulesFile = "wuzhuang_rules.txt";
    public bool startExpanded = false;

    public static InterrogationSidebar Instance { get; private set; }
    public bool Expanded { get; private set; }
    public int LineCount => lines.Count;

    readonly List<string> lines = new List<string>();
    string rulesEn = "", rulesZh = "";   // "English.  中文" lines of the rules file, split by language
    bool rulesOpen = false;  // folded to one line by default
    bool goalsOpen = true;   // the three questions to answer: shown from the start
    float scroll;            // distance scrolled down from the oldest line (canvas units)
    bool pinned = true;      // follow the newest line
    bool snap = true;
    string logPath;

    RectTransform root, full, tab, content, viewport;
    GameObject canvasGo; bool overlay;
    Text body, rulesLabel, tabLabel, endLabel, titleLabel, goalsLabel;
    InputAction toggle, toggleY, rulesKey, goalsKey, stick;

    const float H = 900, Scale = 0.0006f;   // headset: 0.37 m x 0.54 m when expanded
    float W = 620;                           // flat screen: 440 (about 22 % of the width)

    void Awake() { Instance = this; }

    void OnEnable() { InterrogationManager.QuestionPut += OnQuestion; InterrogationManager.AnswerGiven += OnAnswer; GameLanguage.Changed += Refresh; }
    void OnDisable() { InterrogationManager.QuestionPut -= OnQuestion; InterrogationManager.AnswerGiven -= OnAnswer; GameLanguage.Changed -= Refresh; }

    static string L(string en, string zh) => GameLanguage.T(en, zh);

    /// <summary>"English text.  中文" -> (English, 中文): splits at the first Chinese character</summary>
    public static (string en, string zh) SplitBilingual(string line)
    {
        for (int i = 0; i < line.Length; i++)
            if (line[i] >= 0x2E80 && line[i] != 0x3000) return (line.Substring(0, i).TrimEnd(), line.Substring(i).Trim());
        return (line.TrimEnd(), "");
    }

    void Start()
    {
        string rp = Path.Combine(Application.streamingAssetsPath, "WhoseStory", rulesFile);
        if (File.Exists(rp))
        {
            var rl = File.ReadAllText(rp).Replace("\r\n", "\n").Trim().Split('\n');
            var en = new StringBuilder(); var zh = new StringBuilder();
            for (int i = 1; i < rl.Length; i++)
            {
                if (rl[i].Contains("Press A")) continue;
                var (e, z) = SplitBilingual(rl[i]);
                en.AppendLine(e); zh.AppendLine(z.Length > 0 ? "•  " + z : e);
            }
            rulesEn = en.ToString().TrimEnd(); rulesZh = zh.ToString().TrimEnd();
        }
        string dir = Path.Combine(Application.persistentDataPath, "wuzhuang_transcripts");
        Directory.CreateDirectory(dir);
        logPath = Path.Combine(dir, $"transcript_{System.DateTime.Now:yyyyMMdd_HHmmss}.txt");

        toggle = new InputAction("NotesToggle", InputActionType.Button);
        toggle.AddBinding("<Keyboard>/l"); toggle.AddBinding("<XRController>{LeftHand}/menuButton"); toggle.Enable();
        toggleY = new InputAction("NotesToggleY", InputActionType.Button);
        toggleY.AddBinding("<XRController>{LeftHand}/secondaryButton"); toggleY.Enable();   // Y; ignored while the accusation uses it as "back"
        rulesKey = new InputAction("NotesRules", InputActionType.Button);
        rulesKey.AddBinding("<Keyboard>/r"); rulesKey.Enable();
        goalsKey = new InputAction("NotesGoals", InputActionType.Button);
        goalsKey.AddBinding("<Keyboard>/g"); goalsKey.Enable();
        stick = new InputAction("NotesScroll", InputActionType.Value);
        stick.AddBinding("<XRController>{LeftHand}/primary2DAxis"); stick.Enable();

        Build();
        SetExpanded(startExpanded);
    }

    void OnDestroy()
    {
        toggle?.Dispose(); toggleY?.Dispose(); rulesKey?.Dispose(); goalsKey?.Dispose(); stick?.Dispose();
        if (canvasGo) Destroy(canvasGo);
        if (Instance == this) Instance = null;
    }

    // ---------------- log
    static string Who(InterrogationCharacter c)
    {
        string id = c ? c.characterName.Split(' ')[0] : "";
        return id == "Wukong" ? L("Wukong", "悟空") : id == "Bajie" ? L("Bajie", "八戒") : id == "Shaseng" ? L("Sha Wujing", "沙僧") : (c ? c.characterName : "?");
    }
    void OnQuestion(InterrogationCharacter c, string q) => AddQuestion(c, q);
    void OnAnswer(InterrogationCharacter c, string q, string reply, bool lied) => AddAnswer(c, reply);

    public void AddQuestion(InterrogationCharacter c, string q) => Add($"<color=#6b4a32><b>{L("You", "你")} → {Who(c)}</b></color>  {q}", $"You -> {Who(c)}: {q}");
    public void AddAnswer(InterrogationCharacter c, string reply) => Add($"<b>{Who(c)}</b>  {reply}", $"{Who(c)}: {reply}");
    public void AddNote(string rich, string plain) => Add(rich, plain);

    void Add(string rich, string plain)
    {
        lines.Add(rich);
        pinned = true;   // jump to the newest line
        try { File.AppendAllText(logPath, $"[{System.DateTime.Now:HH:mm:ss}] {plain}\n", Encoding.UTF8); } catch (System.Exception e) { Debug.LogWarning("[Notes] " + e.Message); }
        Refresh();
    }

    // ---------------- UI
    void Build()
    {
        var go = new GameObject("InterrogationSidebar");
        var cv = go.AddComponent<Canvas>(); cv.sortingOrder = 160;
        overlay = !UnityEngine.XR.XRSettings.isDeviceActive;   // flat screen: drawn on the screen itself, left edge
        if (overlay)
        {
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
            root = new GameObject("Sidebar", typeof(RectTransform)).GetComponent<RectTransform>(); root.SetParent(go.transform, false);
            root.anchorMin = root.anchorMax = new Vector2(0, 1); root.pivot = new Vector2(0, 1);   // top-left, grows downward with the notes
            W = 440; root.anchoredPosition = new Vector2(20, -90); root.sizeDelta = new Vector2(W, H);
        }
        else
        {
            cv.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;   // sharper glyphs in the headset
            root = (RectTransform)go.transform; root.localScale = Vector3.one * Scale; root.sizeDelta = new Vector2(W, H);
        }
        canvasGo = go;
        Font font = CaseFilePanel.UiFont();
        Color ink = new Color(0.12f, 0.09f, 0.07f), red = new Color(0.45f, 0.12f, 0.08f), paper = new Color(0.94f, 0.90f, 0.80f, 0.88f);

        // expanded panel
        full = Rect(root, "Full", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Img(full, "Mount", red); var inner = Rect(full, "Paper", Vector2.zero, Vector2.one, new Vector2(8, 8), new Vector2(-8, -8)); Img(inner, "", paper, true);
        titleLabel = Label(inner, font, "", overlay ? 22 : 24, ink, TextAnchor.MiddleLeft);
        Place(titleLabel.rectTransform, 0, 52);
        goalsLabel = Label(inner, font, "", 18, ink, TextAnchor.UpperLeft);
        rulesLabel = Label(inner, font, "", 18, ink, TextAnchor.UpperLeft);
        // transcript viewport
        viewport = Rect(inner, "Viewport", new Vector2(0, 0), new Vector2(1, 1), new Vector2(18, 96), new Vector2(-18, -190));
        viewport.gameObject.AddComponent<RectMask2D>();
        content = Rect(viewport, "Content", new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, Vector2.zero);
        content.pivot = new Vector2(0.5f, 1);   // lines run from the top, under the rules
        body = Label(content, font, "", 20, ink, TextAnchor.UpperLeft);
        body.rectTransform.anchorMin = Vector2.zero; body.rectTransform.anchorMax = Vector2.one; body.rectTransform.offsetMin = body.rectTransform.offsetMax = Vector2.zero;
        // end-questioning button
        var btn = Rect(inner, "EndButton", new Vector2(0, 0), new Vector2(1, 0), new Vector2(18, 16), new Vector2(-18, 84));
        Img(btn, "", red, true);
        endLabel = Label(btn, font, "", 21, new Color(0.98f, 0.95f, 0.88f), TextAnchor.MiddleCenter);
        endLabel.rectTransform.anchorMin = Vector2.zero; endLabel.rectTransform.anchorMax = Vector2.one; endLabel.rectTransform.offsetMin = endLabel.rectTransform.offsetMax = Vector2.zero;

        // collapsed tab
        tab = Rect(root, "Tab", new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, Vector2.zero);
        tab.pivot = new Vector2(0, 1); tab.sizeDelta = new Vector2(260, 92); tab.anchoredPosition = Vector2.zero;
        Img(tab, "", red, true); var tabPaper = Rect(tab, "Paper", Vector2.zero, Vector2.one, new Vector2(6, 6), new Vector2(-6, -6)); Img(tabPaper, "", paper, true);
        tabLabel = Label(tabPaper, font, "", 22, ink, TextAnchor.MiddleCenter);
        tabLabel.rectTransform.anchorMin = Vector2.zero; tabLabel.rectTransform.anchorMax = Vector2.one; tabLabel.rectTransform.offsetMin = tabLabel.rectTransform.offsetMax = Vector2.zero;
        Refresh();
    }

    static RectTransform Rect(Transform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
    {
        var g = new GameObject(name, typeof(RectTransform)); g.transform.SetParent(parent, false);
        var r = (RectTransform)g.transform; r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = oMin; r.offsetMax = oMax; return r;
    }
    static void Img(RectTransform r, string _, Color c, bool onSelf = true) { var i = r.gameObject.AddComponent<Image>(); i.color = c; i.raycastTarget = false; }
    static Text Label(Transform parent, Font f, string s, int size, Color c, TextAnchor a)
    {
        var t = new GameObject("Text").AddComponent<Text>(); t.transform.SetParent(parent, false);
        t.font = f; t.text = s; t.fontSize = size; t.color = c; t.alignment = a; t.supportRichText = true; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.lineSpacing = 1.08f;
        return t;
    }
    static void Place(RectTransform r, float fromTop, float h)
    {
        r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(0.5f, 1);
        r.sizeDelta = new Vector2(-36, h); r.anchoredPosition = new Vector2(0, -fromTop);
    }

    void Refresh()
    {
        if (!root) return;
        titleLabel.text = L("<b>Interrogation notes</b>   <size=17><color=#6b4a32>" + (overlay ? "L: hide" : "L / Y: hide") + "</color></size>",
                            "<b>问讯记录</b>   <size=17><color=#6b4a32>" + (overlay ? "L 收起" : "L / Y 收起") + "</color></size>");
        var (found, total) = EvidenceProgress();
        string ev = total > 0 ? L($"Evidence found {found}/{total}", $"已发现物证 {found}/{total}") : "";
        string evColor = found >= total ? "#2f6b2a" : "#731f14";
        if (total > 0) titleLabel.text += $"\n<size=18><color={evColor}><b>{ev}</b></color></size>";
        tabLabel.text = L($"<b>Notes ▸</b>  <size=17>({lines.Count})  L</size>", $"<b>问讯记录 ▸</b>  <size=17>（{lines.Count}）  L</size>")
                        + (total > 0 ? $"\n<size=17><color={evColor}>{ev}</color></size>" : "");
        string rulesHead = L("<color=#6b4a32><b>The three rules</b>", "<color=#6b4a32><b>三条规矩</b>");
        rulesLabel.text = rulesOpen ? rulesHead + "  (R ▾)</color>\n" + L(rulesEn, rulesZh) : rulesHead + "  (R ▸)</color>";
        string goalsHead = L("<color=#731f14><b>Your questions</b>", "<color=#731f14><b>要查明的事</b>");
        goalsLabel.text = goalsOpen
            ? goalsHead + "  (G ▾)</color>\n" + L("1. Which rule does each disciple keep?\n2. Whose idea was the theft?\n3. Who knocked the fruit down? Prove it with evidence.\n4. Who felled the ginseng tree? Prove it with evidence.",
                                                "1. 每个徒弟守的是哪条规矩？\n2. 偷果子是谁出的主意？\n3. 果子是谁打下来的？要拿物证证明。\n4. 是谁推倒了人参果树？要拿物证证明。")
            : goalsHead + "  (G ▸)</color>";
        float goalsH = goalsOpen ? 150 : 30;   // four questions (2026-12-08: the last two need evidence)
        float top = total > 0 ? 80 : 56;   // title + evidence line
        Place(titleLabel.rectTransform, 0, top - 4);
        Place(goalsLabel.rectTransform, top, goalsH);
        float rulesH = rulesOpen ? (overlay ? 150 : 128) : 30;
        Place(rulesLabel.rectTransform, top + goalsH, rulesH);
        rulesH += goalsH;   // everything above the transcript
        viewport.offsetMax = new Vector2(-18, -(top + rulesH + 8));
        body.text = lines.Count == 0 ? L("<color=#6b4a32><i>No questions yet. " + (overlay ? "Pick a suspect below, hold Space to speak or press Enter to type." : "Look at a suspect and hold the trigger to ask.") + "</i></color>",
                                         "<color=#6b4a32><i>还没有问话：" + (overlay ? "在下方选一个嫌疑人，按住空格说话，或按回车打字。" : "看着一个嫌疑人，按住扳机提问。") + "</i></color>")
                                     : string.Join("\n\n", lines);
        bool closed = AccusationController.QuestioningClosed;
        endLabel.text = closed ? L("<b>Questioning closed</b>", "<b>问讯已结束</b>")
                               : L("<b>End questioning, prepare to accuse ▸</b>\n<size=16>" + (overlay ? "Tab" : "Tab, or hold A for 1 s") + "</size>",
                                   "<b>结束问讯，准备指认 ▸</b>\n<size=16>" + (overlay ? "Tab" : "Tab，或按住 A 一秒") + "</size>");
        if (overlay)
        {
            // height follows the content, at most 70 % of the screen (1080 reference)
            float textH = body.cachedTextGenerator.GetPreferredHeight(body.text, body.GetGenerationSettings(new Vector2(W - 36 - 16 - 36, 0))) / body.pixelsPerUnit;
            float want = top + rulesH + 8 + Mathf.Max(60, textH + 12) + 96 + 16;
            root.sizeDelta = new Vector2(W, Mathf.Clamp(want, 300, 756));
            Canvas.ForceUpdateCanvases();
        }
        float h = Mathf.Max(viewport.rect.height, body.preferredHeight + 10);
        content.sizeDelta = new Vector2(0, h);
        float maxScroll = Mathf.Max(0, h - viewport.rect.height);
        if (pinned) scroll = maxScroll;
        scroll = Mathf.Clamp(scroll, 0, maxScroll);
        if (pinned && scroll > 0) scroll = WholeLineTop(scroll);   // never show half a line at the top edge
        content.anchoredPosition = new Vector2(0, scroll);
    }

    /// <summary>(pieces examined, pieces in the scene); (0, 0) without evidence</summary>
    public static (int found, int total) EvidenceProgress()
    {
        var em = EvidenceManager.Instance;
        if (!em || em.items == null) return (0, 0);
        int total = 0; foreach (var it in em.items) if (it) total++;
        return (em.FoundItems().Count, total);
    }

    // the first text line that starts at or below this scroll position (distance from the top of the text)
    float WholeLineTop(float s)
    {
        Canvas.ForceUpdateCanvases();
        var gen = body.cachedTextGenerator;
        if (gen == null || gen.lineCount == 0) return s;
        float ppu = body.pixelsPerUnit, top0 = gen.lines[0].topY;
        for (int i = 0; i < gen.lineCount; i++)
        {
            float y = (top0 - gen.lines[i].topY) / ppu;
            if (y >= s - 0.5f) return y;
        }
        return s;
    }

    public void SetExpanded(bool on) { Expanded = on; if (full) { full.gameObject.SetActive(on); tab.gameObject.SetActive(!on); } snap = true; Refresh(); }

    /// <summary>place the panel for this camera right now (captures call it after moving the camera)</summary>
    public void Snap() { snap = true; LateUpdate(); }

    void LateUpdate()
    {
        if (!root) return;
        bool show = !CaseFilePanel.IsOpen;
        if (canvasGo.activeSelf != show) canvasGo.SetActive(show);
        if (!show) return;

        bool typing = DesktopMode.Typing;   // keys belong to the question box while it is open
        if (!typing && (toggle.WasPressedThisFrame() || (!AccusationController.Active && !EvidenceManager.BlocksFaceButtons && toggleY.WasPressedThisFrame()))) SetExpanded(!Expanded);
        if (!typing && rulesKey.WasPressedThisFrame()) { rulesOpen = !rulesOpen; Refresh(); }
        if (!typing && goalsKey.WasPressedThisFrame()) { goalsOpen = !goalsOpen; Refresh(); }
        if (Expanded)
        {
            float wheel = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
            float st = stick.ReadValue<Vector2>().y;
            if (Mathf.Abs(wheel) > 0.01f || Mathf.Abs(st) > 0.2f)
            {
                float before = scroll; scroll -= wheel * 0.5f + st * 600f * Time.deltaTime;
                pinned = false; Refresh();
                float maxS = Mathf.Max(0, content.sizeDelta.y - viewport.rect.height);
                pinned = scroll >= maxS - 1f;   // back at the newest line: follow again
            }
        }

        if (AccusationController.QuestioningClosed != lastActive) { lastActive = AccusationController.QuestioningClosed; Refresh(); }
        var prog = EvidenceProgress(); if (prog != lastProgress) { lastProgress = prog; Refresh(); }
        if (overlay) return;   // fixed on the screen
        var cam = Camera.main; if (!cam) return;
        Transform h = cam.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(h.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
        Vector3 left = Vector3.Cross(fwd, Vector3.up).normalized;
        // off to the left of the view, at chest height, angled toward the eyes; the collapsed tab sits a bit higher
        Vector3 target = h.position + fwd * 0.8f + left * (Expanded ? 0.58f : 0.62f) + Vector3.down * (Expanded ? 0.12f : 0.05f);
        float k = snap ? 1f : 1f - Mathf.Exp(-2.5f * Time.deltaTime);
        root.position = Vector3.Lerp(root.position, target, k);
        root.rotation = Quaternion.LookRotation(root.position - h.position, Vector3.up);
        snap = false;
        if (AccusationController.QuestioningClosed != lastActive) { lastActive = AccusationController.QuestioningClosed; Refresh(); }
    }
    bool lastActive;
    (int, int) lastProgress = (-1, -1);
}
