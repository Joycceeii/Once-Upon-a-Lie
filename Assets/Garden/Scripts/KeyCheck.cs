// Missing or placeholder API keys (review 2026-12-07): instead of silent 401 errors, the player is told which key file is
// missing and exactly where to put it, in English and Chinese.
//  - checked when the scene starts (created by CaseFilePanel) and again when a question is put
//  - a key file counts as missing when it is not in any of the places OpenAiSettings.KeyPath looks, when only an
//    "<name>.example.txt" is there, or when its first line is empty or a placeholder (YOUR_KEY_HERE, "paste your key", ...)
//  - a request refused with 401 / "invalid api key" in the log shows the message as well ("the key was refused")
//  Which keys: the OpenAI key (speech recognition, voices), the key of the company that answers the suspects
//  (OpenAiSettings.ActiveProvider), and minimax_key.txt when a suspect speaks with a MiniMax voice.
//  Flat screen: a panel on the screen; headset: a panel in front of the eyes. Hidden with K (or A / X on a controller);
//  it comes back on the next question while the problem is still there.
//  Editor-only test hook: WHOSESTORY_KEYCHECK_TEST=missing | placeholder | refused simulates the problem (screenshots).
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WhoseStory;

public class KeyCheck : MonoBehaviour
{
    public static KeyCheck Instance { get; private set; }
    /// <summary>the current message (empty when every key is in place)</summary>
    public string Message { get; private set; } = "";
    public bool Visible => canvasGo && canvasGo.activeSelf;

    static readonly Regex Placeholder = new Regex(@"YOUR[_\- ]?(API[_\- ]?)?KEY|PASTE|REPLACE|INSERT|<[^>]*>|^sk-\.\.\.|^x{6,}|^\.\.\.$|密钥|填在这里|在此填写",
                                                  RegexOptions.IgnoreCase);
    static string L(string en, string zh) => GameLanguage.T(en, zh);

    OpenAiSettings settings;
    GameObject canvasGo; RectTransform panel; Text text; bool overlay, snap = true;
    InputAction hide;
    bool refused; string refusedWhat = "";
    struct Problem { public string file, kind, where, example; }
    readonly List<Problem> problems = new List<Problem>();

    public static void Ensure()
    {
        if (Instance == null) new GameObject("KeyCheck").AddComponent<KeyCheck>();
    }

    void Awake() { Instance = this; }

    void OnEnable()
    {
        InterrogationManager.QuestionPut += OnQuestion;
        Application.logMessageReceived += OnLog;
        GameLanguage.Changed += Refresh;
    }

    void OnDisable()
    {
        InterrogationManager.QuestionPut -= OnQuestion;
        Application.logMessageReceived -= OnLog;
        GameLanguage.Changed -= Refresh;
    }

    void OnDestroy() { hide?.Dispose(); if (canvasGo) Destroy(canvasGo); if (Instance == this) Instance = null; }

    void Start()
    {
        var client = FindFirstObjectByType<OpenAiClient>();
        settings = client ? client.settings : null;
        hide = new InputAction("HideKeyMessage", InputActionType.Button);
        hide.AddBinding("<Keyboard>/k");
        hide.AddBinding("<XRController>{RightHand}/primaryButton"); hide.AddBinding("<XRController>{LeftHand}/primaryButton");
        hide.Enable();
#if UNITY_EDITOR
        if (System.Environment.GetEnvironmentVariable("WHOSESTORY_KEYCHECK_TEST") == "refused") { refused = true; refusedWhat = "OpenAI (401 Unauthorized)"; }
#endif
        Check();
        Show(Message.Length > 0);
    }

    void OnQuestion(InterrogationCharacter c, string q) { Check(); if (Message.Length > 0) Show(true); }

    void OnLog(string msg, string stack, LogType type)
    {
        if (type != LogType.Error && type != LogType.Warning && type != LogType.Exception) return;
        if (msg.StartsWith("[KeyCheck]")) return;
        if (!(Regex.IsMatch(msg, @"(?<!\d)401(?!\d)") || msg.IndexOf("invalid api key", System.StringComparison.OrdinalIgnoreCase) >= 0
              || msg.IndexOf("Incorrect API key", System.StringComparison.OrdinalIgnoreCase) >= 0
              || msg.IndexOf("invalid_api_key", System.StringComparison.OrdinalIgnoreCase) >= 0)) return;
        refused = true;
        refusedWhat = msg.Length > 140 ? msg.Substring(0, 140) + "…" : msg;
        Check(); Show(true);
    }

    /// <summary>looks at the key files again; Message is empty when there is nothing to say</summary>
    public void Check()
    {
        problems.Clear();
        var files = new List<string>();
        string openaiFile = settings ? settings.keyFileName : "openai_key.txt";
        files.Add(openaiFile);
        if (settings)
        {
            try
            {
                var p = settings.ActiveProvider;
                if (p != null && p.id != "openai" && p.keyFiles.Length > 0 && !files.Contains(p.keyFiles[0])) files.Add(p.keyFiles[0]);
            }
            catch (System.Exception e) { Debug.LogWarning("[KeyCheck] provider: " + e.Message); }
            bool minimax = false;
            foreach (var c in FindObjectsByType<InterrogationCharacter>(FindObjectsSortMode.None)) if (c && !string.IsNullOrEmpty(c.minimaxVoiceId)) minimax = true;
            if (minimax && !files.Contains(settings.minimaxKeyFileName)) files.Add(settings.minimaxKeyFileName);
        }
        string test = null;
#if UNITY_EDITOR
        test = System.Environment.GetEnvironmentVariable("WHOSESTORY_KEYCHECK_TEST");
#endif
        foreach (string f in files)
        {
            string where = WherePath(f);
            string found = null;
            try { found = OpenAiSettings.KeyPath(f); } catch (FileNotFoundException) { }
            if (test == "missing" && f == openaiFile) found = null;
            string example = ExampleFor(f);
            if (found == null) { problems.Add(new Problem { file = f, kind = "missing", where = where, example = example }); continue; }
            string first = "";
            try { var lines = File.ReadAllLines(found); first = lines.Length > 0 ? lines[0].Trim() : ""; } catch { }
            if (test == "placeholder" && f == openaiFile) first = "YOUR_KEY_HERE";
            if (first.Length < 8 || Placeholder.IsMatch(first)) problems.Add(new Problem { file = f, kind = "placeholder", where = Path.GetFullPath(found) });
        }
        Message = Compose();
        if (Message.Length > 0) Debug.LogWarning("[KeyCheck] " + Regex.Replace(Message, "<[^>]+>", "").Replace("\n", " | "));
        if (text) text.text = Message;
    }

    /// <summary>where the player should put this key file: StreamingAssets/WhoseStory in the editor, &lt;game folder&gt;/keys in a build</summary>
    static string WherePath(string file)
    {
#if UNITY_EDITOR
        return Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, "WhoseStory", file));
#else
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", "keys", file));
#endif
    }

    /// <summary>an "&lt;name&gt;.example.txt" next to where the key belongs, or null</summary>
    static string ExampleFor(string file)
    {
        string stem = Path.GetFileNameWithoutExtension(file);
        string gameDir = Path.GetDirectoryName(Application.dataPath) ?? "";
        string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile) ?? "";
        foreach (string dir in new[] { Path.Combine(Application.streamingAssetsPath, "WhoseStory"), Path.Combine(gameDir, "keys"), Path.Combine(home, "WhoseStoryKeys") })
        {
            string ex = Path.Combine(dir, stem + ".example.txt");
            if (File.Exists(ex)) return Path.GetFullPath(ex);
        }
        return null;
    }

    string Compose()
    {
        if (problems.Count == 0 && !refused) return "";
        var en = new System.Text.StringBuilder(); var zh = new System.Text.StringBuilder();
        en.Append("<b><color=#ffd27a>API key needed</color></b>\n<size=22>The suspects cannot answer until the key file is in place.</size>\n");
        zh.Append("<b><color=#ffd27a>需要 API 密钥</color></b>\n<size=22>放好密钥文件之前，嫌疑人无法回答。</size>\n");
        foreach (var p in problems)
        {
            if (p.kind == "missing")
            {
                en.Append($"\n• <b>{p.file}</b> is missing. Create it with your key as the only line:\n  <color=#bfe3ff>{p.where}</color>");
                zh.Append($"\n• 缺少 <b>{p.file}</b>。新建这个文件，只写一行你的密钥：\n  <color=#bfe3ff>{p.where}</color>");
                if (p.example != null)
                {
                    en.Append($"\n  (only the example file is there: {Path.GetFileName(p.example)}. Copy it to {p.file} and paste your key into it.)");
                    zh.Append($"\n  （那里只有示例文件 {Path.GetFileName(p.example)}：复制一份改名为 {p.file}，再把密钥粘贴进去。）");
                }
            }
            else
            {
                en.Append($"\n• <b>{p.file}</b> still holds a placeholder, not a key. Replace its first line with your key:\n  <color=#bfe3ff>{p.where}</color>");
                zh.Append($"\n• <b>{p.file}</b> 里还是占位文字（如 YOUR_KEY_HERE），不是密钥。把第一行换成你的密钥：\n  <color=#bfe3ff>{p.where}</color>");
            }
        }
        if (refused)
        {
            string f = settings ? settings.keyFileName : "openai_key.txt";
            en.Append($"\n• A key was refused by the service (401): check that the key in <b>{f}</b> is correct and still active.\n  <size=18><color=#bbbbbb>{refusedWhat}</color></size>");
            zh.Append($"\n• 服务拒绝了密钥（401）：请检查 <b>{f}</b> 里的密钥是否正确、是否仍然有效。\n  <size=18><color=#bbbbbb>{refusedWhat}</color></size>");
        }
        en.Append("\n\n<size=20><color=#bbbbbb>Restart the game after adding the key.  K / A: hide this message</color></size>");
        zh.Append("\n\n<size=20><color=#bbbbbb>放好密钥后重新启动游戏。  K / A：隐藏此提示</color></size>");
        return L(en.ToString(), zh.ToString());
    }

    void Refresh() { Message = Compose(); if (text) text.text = Message; }

    public void Show(bool on)
    {
        if (on && !canvasGo) Build();
        if (canvasGo) canvasGo.SetActive(on && Message.Length > 0);
        snap = true;
        shownAt = Time.unscaledTime;
    }
    float shownAt;

    void Build()
    {
        overlay = !UnityEngine.XR.XRSettings.isDeviceActive;
        canvasGo = new GameObject("KeyCheckPanel");
        var cv = canvasGo.AddComponent<Canvas>(); cv.sortingOrder = 400;
        if (overlay)
        {
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            var sc = canvasGo.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
        }
        else
        {
            cv.renderMode = RenderMode.WorldSpace;
            canvasGo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            canvasGo.transform.localScale = Vector3.one * 0.0007f;
        }
        panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(canvasGo.transform, false);
        panel.sizeDelta = new Vector2(1180, 470);
        if (overlay) { panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f); panel.pivot = new Vector2(0.5f, 1f); panel.anchoredPosition = new Vector2(0, -40); }
        var border = panel.gameObject.AddComponent<Image>(); border.color = new Color(0.62f, 0.16f, 0.10f, 0.97f); border.raycastTarget = false;
        var inner = new GameObject("Inner", typeof(RectTransform)).GetComponent<RectTransform>(); inner.SetParent(panel, false);
        inner.anchorMin = Vector2.zero; inner.anchorMax = Vector2.one; inner.offsetMin = new Vector2(6, 6); inner.offsetMax = new Vector2(-6, -6);
        var bg = inner.gameObject.AddComponent<Image>(); bg.color = new Color(0.10f, 0.06f, 0.04f, 0.95f); bg.raycastTarget = false;
        text = new GameObject("Text").AddComponent<Text>(); text.transform.SetParent(inner, false);
        var tr = text.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(30, 20); tr.offsetMax = new Vector2(-30, -20);
        text.font = CaseFilePanel.UiFont(); text.fontSize = 26; text.color = new Color(1f, 0.95f, 0.86f); text.supportRichText = true;
        text.alignment = TextAnchor.UpperLeft; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false; text.text = Message;
    }

    void LateUpdate()
    {
        if (!Visible) return;
        if (Time.unscaledTime - shownAt > 0.5f && !DesktopMode.Typing && hide != null && hide.WasPressedThisFrame()) { Show(false); return; }
        // grow the panel with the text
        float h = text.preferredHeight + 50;
        panel.sizeDelta = new Vector2(1180, Mathf.Max(240, h));
        if (overlay) return;
        var cam = Camera.main; if (!cam) return;
        Transform head = cam.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
        Vector3 target = head.position + fwd * 1.1f + Vector3.up * 0.12f;
        float k = snap ? 1f : 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime);
        canvasGo.transform.position = Vector3.Lerp(canvasGo.transform.position, target, k);
        canvasGo.transform.rotation = Quaternion.LookRotation(canvasGo.transform.position - head.position, Vector3.up);
        snap = false;
    }
}
