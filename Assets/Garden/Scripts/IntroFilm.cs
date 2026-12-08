// Full-screen opening film (2026-12-08, Duwen: the shadow-puppet film plays first, with sound, bilingual subtitles,
// any controller button skips it, then the game starts). Created by CaseFilePanel before the case file opens.
//   film     : StreamingAssets/WhoseStory/wuzhuang_intro.mp4 (picture + narration + music, no burned-in subtitles)
//   subtitles: StreamingAssets/WhoseStory/wuzhuang_intro_subs.json  { "cues": [ { "start", "end", "zh", "en" } ] }
//              drawn by Unity: Chinese on top, English below
//   flat screen: a screen overlay (black, picture letterboxed); headset: a big world screen ~3 m in front of the player
//              that follows the head slowly (not glued to it)
//   skip     : any controller button (A/B/X/Y, trigger, grip, menu, stick click; gamepad buttons) or Space / Enter / Esc
//   while it plays CaseFilePanel.IsOpen is true (questioning, walking and pick-up stay locked) and Playing is true
//   (BackgroundMusic and GardenAmbience go silent)
// Batch runs skip it unless INTRO_FILM=1 (so captures and tests start in the garden as before).
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

public class IntroFilm : MonoBehaviour
{
    public const string FilmFile = "wuzhuang_intro.mp4", SubsFile = "wuzhuang_intro_subs.json";
    /// <summary>true from creation until the film ends or is skipped</summary>
    public static bool Playing { get; private set; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { Playing = false; }

    public bool Done { get; private set; }
    public bool Skipped { get; private set; }
    public double Time => player ? player.time : 0;
    public double Length => player && player.length > 0 ? player.length : 0;
    public string CurrentZh => zhText ? zhText.text : "";
    public string CurrentEn => enText ? enText.text : "";
    public VideoPlayer Player => player;
    public AudioSource Audio => audioSrc;
    public float distance = 3.0f, screenWidth = 3.4f;   // headset screen (metres)

    [System.Serializable] public class Cue { public float start, end; public string zh, en; }
    [System.Serializable] class CueFile { public Cue[] cues; }

    Cue[] cues = new Cue[0];
    VideoPlayer player; AudioSource audioSrc; RenderTexture rt;
    Canvas canvas; RectTransform root; RawImage picture; Text zhText, enText, hint; Image subBox;
    InputAction skip; bool overlay, snap = true, started; float t0;

    /// <summary>should the film play now? (file present; batch runs only with INTRO_FILM=1)</summary>
    public static bool ShouldPlay()
    {
        string env = System.Environment.GetEnvironmentVariable("INTRO_FILM");
        if (env == "0") return false;
        if (Application.isBatchMode && env != "1") return false;
        return File.Exists(Path.Combine(Application.streamingAssetsPath, "WhoseStory", FilmFile));
    }

    public static IntroFilm Create() => new GameObject("IntroFilm").AddComponent<IntroFilm>();

    void Awake()
    {
        Playing = true; t0 = UnityEngine.Time.realtimeSinceStartup;
        string folder = Path.Combine(Application.streamingAssetsPath, "WhoseStory");
        string subs = Path.Combine(folder, SubsFile);
        if (File.Exists(subs))
        {
            try { cues = JsonUtility.FromJson<CueFile>(File.ReadAllText(subs)).cues ?? new Cue[0]; }
            catch (System.Exception e) { Debug.LogWarning("[IntroFilm] subtitles: " + e.Message); }
        }
        overlay = !UnityEngine.XR.XRSettings.isDeviceActive;
        if (overlay) BuildOverlay(); else BuildWorld();

        rt = new RenderTexture(1920, 1080, 0); picture.texture = rt;
        audioSrc = gameObject.AddComponent<AudioSource>(); audioSrc.spatialBlend = 0f; audioSrc.playOnAwake = false;
        player = gameObject.AddComponent<VideoPlayer>();
        player.playOnAwake = false; player.source = VideoSource.Url; player.url = Path.Combine(folder, FilmFile);
        player.renderMode = VideoRenderMode.RenderTexture; player.targetTexture = rt; player.isLooping = false;
        player.audioOutputMode = VideoAudioOutputMode.AudioSource; player.controlledAudioTrackCount = 1;
        player.EnableAudioTrack(0, true); player.SetTargetAudioSource(0, audioSrc);
        if (Application.isBatchMode) player.timeUpdateMode = VideoTimeUpdateMode.GameTime;   // captures run on a fixed frame rate
        player.loopPointReached += _ => Finish(false);
        player.errorReceived += (_, msg) => { Debug.LogWarning("[IntroFilm] " + msg); Finish(false); };
        player.prepareCompleted += vp => { started = true; picture.color = Color.white; vp.Play(); Debug.Log($"[IntroFilm] playing {FilmFile}, {vp.length:F1} s, audio tracks {vp.audioTrackCount}, {cues.Length} subtitle cues"); };
        player.Prepare();

        skip = new InputAction("SkipIntroFilm", InputActionType.Button);
        foreach (var b in new[] {
            "<XRController>/primaryButton", "<XRController>/secondaryButton", "<XRController>/triggerPressed", "<XRController>/gripPressed",
            "<XRController>/menuButton", "<XRController>/primary2DAxisClick", "<XRController>/thumbstickClicked",
            "<Gamepad>/buttonSouth", "<Gamepad>/buttonEast", "<Gamepad>/buttonWest", "<Gamepad>/buttonNorth", "<Gamepad>/start",
            "<Gamepad>/rightTrigger", "<Gamepad>/leftTrigger",
            "<Keyboard>/space", "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Keyboard>/escape" })
            skip.AddBinding(b);
        skip.Enable();
    }

    // ---------- flat screen: black full screen, picture letterboxed, subtitles at the bottom
    void BuildOverlay()
    {
        var go = new GameObject("IntroFilmCanvas"); go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1000;
        var scaler = go.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;
        root = (RectTransform)go.transform;
        Img(root, "Black", Color.black, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        picture = new GameObject("Picture").AddComponent<RawImage>(); picture.transform.SetParent(root, false);
        picture.color = Color.black; picture.raycastTarget = false;
        Rect(picture.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fit = picture.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 16f / 9f;
        Subtitles(root, 46, 34, 40);
        hint = Txt(root, "SkipHint", "按任意键跳过  ·  Press any button to skip", 22, new Color(1, 1, 1, 0.55f), TextAnchor.UpperRight);
        Rect(hint.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -64), new Vector2(-36, -20));
    }

    // ---------- headset: a large world screen in front of the player (1 unit = 1 mm)
    void BuildWorld()
    {
        var go = new GameObject("IntroFilmCanvas"); go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 1000;
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
        root = (RectTransform)go.transform; root.localScale = Vector3.one * 0.001f;
        float w = screenWidth * 1000f, h = w * 9f / 16f, below = 560f;
        root.sizeDelta = new Vector2(w + 160, h + 160 + below);
        Img(root, "Backdrop", Color.black, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        picture = new GameObject("Picture").AddComponent<RawImage>(); picture.transform.SetParent(root, false);
        picture.color = Color.black; picture.raycastTarget = false;
        Rect(picture.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(80, -80 - h), new Vector2(-80, -80));
        var subArea = new GameObject("SubArea", typeof(RectTransform)).GetComponent<RectTransform>(); subArea.SetParent(root, false);
        Rect(subArea, Vector2.zero, new Vector2(1, 0), new Vector2(80, 60), new Vector2(-80, 60 + below));
        Subtitles(subArea, 120, 88, 20);
        hint = Txt(root, "SkipHint", "按任意键跳过  ·  Press any button to skip", 60, new Color(1, 1, 1, 0.6f), TextAnchor.UpperRight);
        Rect(hint.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(80, 0), new Vector2(-80, 70));
    }

    void Subtitles(RectTransform parent, int zhSize, int enSize, float bottom)
    {
        subBox = Img(parent, "SubBox", new Color(0, 0, 0, 0.55f), new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, Vector2.zero);
        subBox.rectTransform.pivot = new Vector2(0.5f, 0); subBox.enabled = false;
        zhText = Txt(parent, "SubZh", "", zhSize, Color.white, TextAnchor.LowerCenter);
        enText = Txt(parent, "SubEn", "", enSize, new Color(0.93f, 0.90f, 0.82f), TextAnchor.LowerCenter);
        float enH = enSize * 1.45f, zhH = zhSize * 1.45f;
        Rect(enText.rectTransform, Vector2.zero, new Vector2(1, 0), new Vector2(60, bottom), new Vector2(-60, bottom + enH));
        Rect(zhText.rectTransform, Vector2.zero, new Vector2(1, 0), new Vector2(60, bottom + enH + 4), new Vector2(-60, bottom + enH + 4 + zhH));
        foreach (var t in new[] { zhText, enText }) { var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.85f); o.effectDistance = new Vector2(2, -2); }
        subBox.rectTransform.anchoredPosition = new Vector2(0, bottom - 14);
        subBox.rectTransform.sizeDelta = new Vector2(0, enH + zhH + 32);
    }

    void Update()
    {
        if (Done) return;
        float t = player && started ? (float)player.time : 0f;
        Cue c = null; foreach (var q in cues) if (t >= q.start && t < q.end) { c = q; break; }
        string zh = c != null ? c.zh : "", en = c != null ? c.en : "";
        if (zhText.text != zh) zhText.text = zh;
        if (enText.text != en) enText.text = en;
        if (c != null)
        {
            float w = Mathf.Max(zhText.preferredWidth, enText.preferredWidth) + 56;
            subBox.rectTransform.sizeDelta = new Vector2(w, subBox.rectTransform.sizeDelta.y);
        }
        subBox.enabled = c != null;
        float since = UnityEngine.Time.realtimeSinceStartup - t0;
        hint.color = new Color(1, 1, 1, since < 6f ? 0.6f : 0.3f);
        if (skip.WasPressedThisFrame() && since > 0.4f) { Debug.Log($"[IntroFilm] skipped at {t:F1} s"); Finish(true); return; }
        if (!started && since > 15f) { Debug.LogWarning("[IntroFilm] film did not start within 15 s"); Finish(false); }
    }

    void LateUpdate()
    {
        if (overlay || !root) return;
        var cam = Camera.main; if (!cam) return;
        Transform h = cam.transform;
        Vector3 fwd = Vector3.ProjectOnPlane(h.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
        Vector3 target = h.position + fwd * distance + Vector3.down * 0.25f;
        float k = snap ? 1f : 1f - Mathf.Exp(-1.2f * UnityEngine.Time.deltaTime);
        root.position = Vector3.Lerp(root.position, target, k);
        root.rotation = Quaternion.LookRotation(root.position - h.position, Vector3.up);
        snap = false;
    }

    /// <summary>end the film now (skip = the player pressed a button)</summary>
    public void Finish(bool skipped)
    {
        if (Done) return;
        Done = true; Skipped = skipped; Playing = false;
        if (player) player.Stop();
        if (audioSrc) audioSrc.Stop();
        skip?.Disable();
        if (canvas) canvas.gameObject.SetActive(false);
        Destroy(gameObject, 0.1f);
    }

    void OnDestroy()
    {
        Playing = false; skip?.Dispose();
        if (rt) { rt.Release(); Destroy(rt); }
    }

    static Image Img(Transform parent, string name, Color c, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    {
        var img = new GameObject(name).AddComponent<Image>(); img.transform.SetParent(parent, false); img.color = c; img.raycastTarget = false;
        Rect(img.rectTransform, aMin, aMax, offMin, offMax); return img;
    }

    static Text Txt(Transform parent, string name, string s, int size, Color c, TextAnchor a)
    {
        var t = new GameObject(name).AddComponent<Text>(); t.transform.SetParent(parent, false);
        t.font = CaseFilePanel.UiFont(); t.text = s; t.fontSize = size; t.color = c; t.alignment = a; t.supportRichText = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        return t;
    }

    static void Rect(RectTransform r, Vector2 aMin, Vector2 aMax, Vector2 offMin, Vector2 offMax)
    { r.anchorMin = aMin; r.anchorMax = aMax; r.offsetMin = offMin; r.offsetMax = offMax; }
}
