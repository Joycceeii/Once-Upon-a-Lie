// Opening case file for the Wuzhuang garden case: an old-paper panel with the story and the three rules, with the
// intro video. Questioning is locked until the player closes it (A / X on a controller, Space or Enter on the keyboard).
//   text : StreamingAssets/WhoseStory/<textFile>   first line = title, then the English body; the Chinese version follows
//          inside a <size=..> block (only one language is shown at a time; C switches)
//   film : first the full-screen opening film (IntroFilm: wuzhuang_intro.mp4 with sound + bilingual subtitles, any button
//          skips); the case file opens when it ends. IsOpen is already true while the film runs.
//   still: StreamingAssets/WhoseStory/<stillFile>  picture in the video column (2026-12-08: the film is no longer
//          replayed here); when it is missing, <videoFile> plays silently there as before
//   voice: StreamingAssets/WhoseStory/<narrationFile> (.wav/.mp3/.ogg) optional narration, played once;
//          <narrationFile>_zh.* is played in Chinese mode when it exists (otherwise the English one)
//   language: GameLanguage (C, the top-right button, or right B in the headset switch it everywhere; LanguageSwitch)
//   rules: StreamingAssets/WhoseStory/<rulesFile>  after closing, a small note keeps the rules in view (only when there is no sidebar)
// Flat screen (no headset): drawn straight on the screen (crisp text, video on the left, text on the right, scrollable).
// Headset: a world-space panel in front of the eyes (text rasterised at a higher resolution).
// In batch mode (captures) it closes itself unless the environment variable CASEFILE_KEEP=1 is set.
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;
using WhoseStory;

public class CaseFilePanel : MonoBehaviour
{
    public string textFile = "wuzhuang_casefile.txt";
    public string videoFile = "wuzhuang_intro.mp4";
    public string narrationFile = "wuzhuang_casefile_narration";   // extension .wav, .mp3 or .ogg
    public string rulesFile = "wuzhuang_rules.txt";
    public string stillFile = "wuzhuang_casefile_still.jpg";
    public float distance = 1.35f;
    public string titleZh = "五庄观 · 人参果树";

    public static bool IsOpen { get; private set; }

    static readonly Color Ink = new Color32(0x2b, 0x1a, 0x10, 0xff), Red = new Color32(0x73, 0x1f, 0x14, 0xff),
                          Paper = new Color32(0xf1, 0xe8, 0xd4, 0xff), Hint = new Color32(0x6b, 0x2a, 0x18, 0xff);

    InterrogationManager manager;
    Canvas canvas; RectTransform panel; Text title, body, hint;
    RectTransform bodyContent, bodyViewport; float scroll;
    RawImage videoImage; VideoPlayer player; RenderTexture videoRT;
    InputAction close;
    bool snap = true, overlay;
    string narrationPath;   // the file now playing
    string titleEn = "", textEn = "", textZh = "";
    RectTransform rules; bool rulesSnap = true;
    AudioSource narration;
    bool closed; IntroFilm film;
    /// <summary>the opening film now playing (null once it is over)</summary>
    public IntroFilm Film => film;

    System.Collections.IEnumerator Start()
    {
        string folder = Path.Combine(Application.streamingAssetsPath, "WhoseStory");
        string path = Path.Combine(folder, textFile);
        if (!File.Exists(path)) { Debug.LogWarning($"[CaseFile] {path} missing, no opening case file"); enabled = false; yield break; }
        string[] lines = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');
        titleEn = lines.Length > 0 ? lines[0].Trim() : "";
        string all = string.Join("\n", lines, 1, Mathf.Max(0, lines.Length - 1)).Trim();
        int zh = all.IndexOf("<size=");
        textEn = (zh >= 0 ? all.Substring(0, zh) : all).Trim();
        textZh = zh >= 0 ? Regex.Replace(all.Substring(zh), "<[^>]+>", "").Trim() : "";

        overlay = !UnityEngine.XR.XRSettings.isDeviceActive;   // flat screen
        manager = FindFirstObjectByType<InterrogationManager>();
        if (manager) manager.enabled = false;
        IsOpen = true; AccusationController.ExternalBlock = true;
        if (FindFirstObjectByType<LanguageSwitch>() == null) new GameObject("LanguageSwitch").AddComponent<LanguageSwitch>();
        if (FindFirstObjectByType<ModelSwitch>() == null) new GameObject("ModelSwitch").AddComponent<ModelSwitch>();
        if (FindFirstObjectByType<BackgroundMusic>() == null) new GameObject("BackgroundMusic").AddComponent<BackgroundMusic>();
        KeyCheck.Ensure();   // missing / placeholder API key: tell the player where to put it
        GameLanguage.Changed += OnLanguageChanged;
        SetTranscribeHint();

        // the opening film first (full screen, with sound); the case file and its narration follow
        if (IntroFilm.ShouldPlay())
        {
            film = IntroFilm.Create();
            while (film && !film.Done && !closed) yield return null;
            if (film && !film.Done) film.Finish(true);
            film = null;
            if (closed) yield break;
            // the skip press (Space / Enter / A) must not also close the case file: wait until it is released
            float until = Time.realtimeSinceStartup + 0.35f;
            while (Time.realtimeSinceStartup < until || (Keyboard.current != null && (Keyboard.current.spaceKey.isPressed || Keyboard.current.enterKey.isPressed)))
                yield return null;
            if (closed) yield break;
        }
        StartCoroutine(PlayNarration(folder));

        string videoPath = Path.Combine(folder, videoFile), stillPath = Path.Combine(folder, stillFile);
        bool hasStill = !string.IsNullOrEmpty(stillFile) && File.Exists(stillPath);
        bool hasVideo = hasStill || File.Exists(videoPath);
        if (overlay) BuildOverlay(hasVideo); else BuildWorld(hasVideo);
        ShowLanguage();
        if (hasStill) ShowStill(stillPath); else if (hasVideo) PlayVideo(videoPath);

        close = new InputAction("CloseCaseFile", InputActionType.Button);
        foreach (var b in new[] { "<XRController>{RightHand}/primaryButton", "<XRController>{LeftHand}/primaryButton",
                                  "<Keyboard>/space", "<Keyboard>/enter", "<Keyboard>/numpadEnter" })
            close.AddBinding(b);
        close.Enable();

        if (Application.isBatchMode && System.Environment.GetEnvironmentVariable("CASEFILE_KEEP") != "1") Close();
    }

    // ---------- flat screen: on the screen itself, video left, text right
    void BuildOverlay(bool withVideo)
    {
        var go = new GameObject("CaseFilePanel");
        canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 200;
        var scaler = go.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
        var dim = MakeImage(go.transform, "Dim", new Color(0, 0, 0, 0.35f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        panel = MakeImage(go.transform, "Mount", Red, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero).rectTransform;
        panel.sizeDelta = new Vector2(1760, 960);
        var paper = MakeImage(panel, "Paper", Paper, Vector2.zero, Vector2.one, new Vector2(12, 12), new Vector2(-12, -12)).rectTransform;
        Font font = UiFont();

        title = MakeText(paper, "Title", font, "", 50, FontStyle.Bold, Red, TextAnchor.MiddleLeft);
        Rect(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(48, -96), new Vector2(-48, -24));
        float leftW = withVideo ? 840 : 0;
        if (withVideo)
        {
            videoImage = new GameObject("Video").AddComponent<RawImage>(); videoImage.transform.SetParent(paper, false);
            videoImage.color = Color.black;
            Rect(videoImage.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -118 - leftW * 9 / 16), new Vector2(48 + leftW, -118));
        }
        // scrollable text column
        bodyViewport = new GameObject("Viewport", typeof(RectTransform)).GetComponent<RectTransform>(); bodyViewport.SetParent(paper, false);
        Rect(bodyViewport, Vector2.zero, Vector2.one, new Vector2(withVideo ? 48 + leftW + 44 : 48, 96), new Vector2(-48, -118));
        bodyViewport.gameObject.AddComponent<RectMask2D>();
        bodyContent = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>(); bodyContent.SetParent(bodyViewport, false);
        bodyContent.anchorMin = new Vector2(0, 1); bodyContent.anchorMax = new Vector2(1, 1); bodyContent.pivot = new Vector2(0.5f, 1);
        body = MakeText(bodyContent, "Body", font, "", 25, FontStyle.Normal, Ink, TextAnchor.UpperLeft); body.lineSpacing = 1.0f;   // the whole English text fits without scrolling
        Rect(body.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        hint = MakeText(paper, "Hint", font, "", 28, FontStyle.Italic, Hint, TextAnchor.MiddleCenter);
        Rect(hint.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(48, 24), new Vector2(-48, 84));
    }

    // ---------- headset: world-space panel in front of the eyes
    void BuildWorld(bool withVideo)
    {
        var go = new GameObject("CaseFilePanel");
        canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 200;
        var scaler = go.AddComponent<CanvasScaler>(); scaler.dynamicPixelsPerUnit = 4f;   // sharper glyphs in the headset
        panel = (RectTransform)go.transform; panel.localScale = Vector3.one * 0.001f;   // 1 unit = 1 mm
        float w = 1000, h = withVideo ? 1360 : 940;
        panel.sizeDelta = new Vector2(w, h);
        var frame = go.AddComponent<Image>(); frame.color = Red; frame.raycastTarget = false;
        var paper = MakeImage(go.transform, "Paper", Paper, Vector2.zero, Vector2.one, new Vector2(12, 12), new Vector2(-12, -12)).rectTransform;
        Font font = UiFont();
        float top = 0;
        if (withVideo)
        {
            videoImage = new GameObject("Video").AddComponent<RawImage>(); videoImage.transform.SetParent(paper, false);
            Rect(videoImage.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -36 - (w - 96) * 9 / 16), new Vector2(-36, -36));
            videoImage.color = Color.black; top = 36 + (w - 96) * 9 / 16;
        }
        title = MakeText(paper, "Title", font, "", 44, FontStyle.Bold, Red, TextAnchor.MiddleCenter);
        Rect(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -top - 100), new Vector2(-40, -top - 30));
        bodyViewport = new GameObject("Viewport", typeof(RectTransform)).GetComponent<RectTransform>(); bodyViewport.SetParent(paper, false);
        Rect(bodyViewport, Vector2.zero, Vector2.one, new Vector2(48, 90), new Vector2(-48, -top - 110));
        bodyViewport.gameObject.AddComponent<RectMask2D>();
        bodyContent = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>(); bodyContent.SetParent(bodyViewport, false);
        bodyContent.anchorMin = new Vector2(0, 1); bodyContent.anchorMax = new Vector2(1, 1); bodyContent.pivot = new Vector2(0.5f, 1);
        body = MakeText(bodyContent, "Body", font, "", 28, FontStyle.Normal, Ink, TextAnchor.UpperLeft);
        Rect(body.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        hint = MakeText(paper, "Hint", font, "", 26, FontStyle.Italic, Hint, TextAnchor.MiddleCenter);
        Rect(hint.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(40, 20), new Vector2(-40, 76));
    }

    void ShowLanguage()
    {
        if (!body) return;
        bool zh = GameLanguage.Chinese && textZh.Length > 0;
        title.text = zh ? titleZh : titleEn;
        // the accusation key is Tab on a keyboard; a no-break space keeps "按 A" on one line
        body.text = zh ? textZh.Replace("\n", "\n\n").Replace("按 A", overlay ? "按\u00A0Tab" : "按\u00A0A")
                       : (overlay ? textEn.Replace("press <b>A</b>", "press <b>Tab</b>") : textEn);
        hint.text = zh ? (overlay ? "按空格开始审讯　·　C：English　·　滚轮：翻页" : "按 <b>A</b> 开始审讯　·　B：English")
                       : (overlay ? "Press Space to begin the questioning  ·  C: 中文  ·  Mouse wheel: scroll" : "Press <b>A</b> to begin the questioning  ·  B: 中文");
        scroll = 0; LayoutBody();
    }

    void LayoutBody()
    {
        if (!bodyContent) return;
        Canvas.ForceUpdateCanvases();
        float h = Mathf.Max(bodyViewport.rect.height, body.preferredHeight + 8);
        bodyContent.sizeDelta = new Vector2(0, h);
        scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, h - bodyViewport.rect.height));
        bodyContent.anchoredPosition = new Vector2(0, scroll);
    }

    // one OS font that has both Latin and Chinese glyphs (the built-in font has no Chinese and relies on fallback)
    static Font uiFont;
    public static Font UiFont()
    {
        if (uiFont == null)
        {
            try { uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 32); } catch { }
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        return uiFont;
    }

    static Image MakeImage(Transform parent, string name, Color c, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        var img = new GameObject(name).AddComponent<Image>(); img.transform.SetParent(parent, false); img.color = c; img.raycastTarget = false;
        var r = (RectTransform)img.transform; r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = offMin; r.offsetMax = offMax;
        return img;
    }

    static Text MakeText(Transform parent, string name, Font f, string s, int size, FontStyle style, Color c, TextAnchor anchor)
    {
        var t = new GameObject(name).AddComponent<Text>(); t.transform.SetParent(parent, false);
        t.font = f; t.text = s; t.fontSize = size; t.fontStyle = style; t.color = c; t.alignment = anchor; t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false; t.lineSpacing = 1.15f;
        return t;
    }

    static void Rect(RectTransform r, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    { r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = offMin; r.offsetMax = offMax; }

    Texture2D still;
    void ShowStill(string path)
    {
        still = new Texture2D(2, 2, TextureFormat.RGB24, false);
        if (!still.LoadImage(File.ReadAllBytes(path))) { Debug.LogWarning("[CaseFile] could not read " + path); return; }
        videoImage.texture = still; videoImage.color = Color.white;
    }

    void PlayVideo(string path)
    {
        videoRT = new RenderTexture(1280, 720, 0); videoImage.texture = videoRT; videoImage.color = Color.white;
        player = gameObject.AddComponent<VideoPlayer>();
        player.source = VideoSource.Url; player.url = path; player.renderMode = VideoRenderMode.RenderTexture; player.targetTexture = videoRT;
        player.isLooping = false; player.playOnAwake = false;
        if (Application.isBatchMode) player.timeUpdateMode = VideoTimeUpdateMode.GameTime;   // recordings: video follows the fixed capture frame rate
        player.audioOutputMode = Application.isBatchMode ? VideoAudioOutputMode.None : VideoAudioOutputMode.Direct;   // automated runs stay silent
        player.loopPointReached += vp => vp.Pause();   // the narration runs longer than the video: hold the last frame, never go black
        player.Play();
    }

    // the narration for the current language: <narrationFile>_zh.* in Chinese when it exists, else the English one
    string NarrationPath(string folder)
    {
        foreach (string name in GameLanguage.Chinese ? new[] { narrationFile + "_zh", narrationFile } : new[] { narrationFile })
            foreach (string ext in new[] { ".wav", ".mp3", ".ogg" })
                if (File.Exists(Path.Combine(folder, name + ext))) return Path.Combine(folder, name + ext);
        return null;
    }

    // names of this case for the speech recogniser (金击子 was heard as 金鸡子 / 金箍子, 沙僧 as 杀神)
    static void SetTranscribeHint() => OpenAiClient.TranscribeHint = GameLanguage.T(
        "Wuzhuang Temple case: Wukong, Bajie, Sha Wujing, the Tang monk, Master Zhenyuan, Qingfeng, Mingyue, the apprentices, the acolytes, ginseng fruit, ginseng tree, golden striker, second watch, back garden. 悟空 八戒 沙僧 人参果 金击子",
        "五庄观审案。人和物：悟空、八戒、沙僧、老孙、老猪、唐僧、镇元大仙、清风、明月、童子、人参果、人参果树、金击子、二更、三更、后园。");

    void OnLanguageChanged()
    {
        SetTranscribeHint();
        ShowLanguage();
        if (!IsOpen) return;
        string folder = Path.Combine(Application.streamingAssetsPath, "WhoseStory");
        if (NarrationPath(folder) == narrationPath) return;   // no narration in that language: keep the one playing
        if (narration) { narration.Stop(); Destroy(narration); narration = null; }
        StartCoroutine(PlayNarration(folder));
    }

    System.Collections.IEnumerator PlayNarration(string folder)
    {
        string found = NarrationPath(folder);
        narrationPath = found;
        foreach (var (ext, type) in new[] { (".wav", AudioType.WAV), (".mp3", AudioType.MPEG), (".ogg", AudioType.OGGVORBIS) })
        {
            if (found == null || !found.EndsWith(ext)) continue;
            string path = found;
            using (var req = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace("\\", "/"), type))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success || !IsOpen || narrationPath != found) yield break;
                narration = gameObject.AddComponent<AudioSource>(); narration.spatialBlend = 0f;
                narration.clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req); narration.Play();
            }
            yield break;
        }
    }

    void BuildRules()
    {
        string path = Path.Combine(Application.streamingAssetsPath, "WhoseStory", rulesFile);
        if (!File.Exists(path)) return;
        string[] lines = File.ReadAllText(path).Replace("\r\n", "\n").Trim().Split('\n');
        var go = new GameObject("CaseRulesPanel");
        var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace; cv.sortingOrder = 150;
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        rules = (RectTransform)go.transform; rules.localScale = Vector3.one * 0.0006f; rules.sizeDelta = new Vector2(760, 250);
        var frame = go.AddComponent<Image>(); frame.color = Red; frame.raycastTarget = false;
        MakeImage(go.transform, "Paper", Paper, Vector2.zero, Vector2.one, new Vector2(8, 8), new Vector2(-8, -8));
        Font font = UiFont();
        var t = MakeText(go.transform, "Rules", font, "<b>" + lines[0] + "</b>\n" + string.Join("\n", lines, 1, lines.Length - 1), 24, FontStyle.Normal, Ink, TextAnchor.MiddleLeft);
        Rect(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(26, 14), new Vector2(-20, -14));
    }

    void FollowRules()
    {
        var cam = Camera.main; if (!rules || !cam) return;
        var rc = rules.GetComponent<Canvas>(); rc.enabled = !AccusationController.Active;   // step aside while the accusation / ending is up
        Transform h = cam.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(h.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
        Vector3 left = Vector3.Cross(fwd, Vector3.up).normalized;
        Vector3 target = h.position + fwd * 0.75f + left * 0.50f + Vector3.down * 0.22f;   // off to the left, like a note held in the left hand
        float k = rulesSnap ? 1f : 1f - Mathf.Exp(-2.5f * Time.deltaTime);
        rules.position = Vector3.Lerp(rules.position, target, k);
        rules.rotation = Quaternion.LookRotation(rules.position - h.position, Vector3.up);
        rulesSnap = false;
    }

    /// <summary>place the floating panels for this camera right now (captures call it after moving the camera)</summary>
    public void Snap() { snap = true; rulesSnap = true; LateUpdate(); }

    /// <summary>switch the game language (the case file follows)</summary>
    public void ToggleLanguage() => GameLanguage.Toggle();

    void LateUpdate()
    {
        FollowRules();
        if (!panel) return;
        if (IsOpen && Mouse.current != null)
        {
            float wheel = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f) { scroll -= wheel * 0.6f; LayoutBody(); }
        }
        if (!overlay)
        {
            var cam = Camera.main;
            if (cam)
            {
                Transform headT = cam.transform;
                Vector3 fwd = Vector3.ProjectOnPlane(headT.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
                Vector3 target = headT.position + fwd * distance + Vector3.down * 0.05f;
                float k = snap ? 1f : 1f - Mathf.Exp(-2.5f * Time.deltaTime);
                panel.position = Vector3.Lerp(panel.position, target, k);
                panel.rotation = Quaternion.LookRotation(panel.position - headT.position, Vector3.up);
                snap = false;
            }
        }
        if (IsOpen && close != null && close.WasPressedThisFrame()) Close();
    }

    /// <summary>close the case file and allow questioning (captures call this too)</summary>
    public void Close()
    {
        if (closed) return;
        closed = true;
        if (film) { film.Finish(true); film = null; }
        if (canvas) Destroy(canvas.gameObject);
        if (player) player.Stop();
        if (narration) narration.Stop();
        if (!rules && InterrogationSidebar.Instance == null) BuildRules();   // the sidebar carries the rules when it is present
        StartCoroutine(Unblock());
        if (videoRT) { videoRT.Release(); Destroy(videoRT); }
        if (still) Destroy(still);
        close?.Disable();
        IsOpen = false;
    }

    // the same A press must not also open the accusation: release the block one frame later
    System.Collections.IEnumerator Unblock()
    {
        // wait until the closing button (Space is also the talk key) is released before questioning starts
        while (Keyboard.current != null && (Keyboard.current.spaceKey.isPressed || Keyboard.current.enterKey.isPressed)) yield return null;
        yield return null; yield return null;
        if (manager) manager.enabled = true;
        AccusationController.ExternalBlock = false;
    }

    void OnDestroy() { GameLanguage.Changed -= OnLanguageChanged; close?.Dispose(); IsOpen = false; AccusationController.ExternalBlock = false; if (rules) Destroy(rules.gameObject); }
}
