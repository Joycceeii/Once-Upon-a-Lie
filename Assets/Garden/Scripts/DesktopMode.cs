// Flat-screen play (no headset): when no XR display is running, the mouse turns the view.
//  - a bar at the bottom shows the three suspects: click a name, or press Left / Right, to turn to that suspect
//    (questions go to the one you face); hold the right mouse button to look around freely
//  - a small dot marks the middle of the screen: that is who you are "looking at" (questions and accusations go there)
//  - F1 shows / hides the developer panels (typed questions, status); they are hidden in a built game by default
//  - in a built game: highest quality level and 4x MSAA
// Command line (for checks): -mute (no sound), -autoshot <png> <seconds> (screenshot, then quit),
//   -autoshot2 <png> <seconds> (close the case file, fill the notes with made-up lines, open them, screenshot, quit)
//   -autoshot4 <png> <seconds> (as -autoshot2, then the "end the questioning?" dialog);  -lang zh|en: language for this run only
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using WhoseStory;

public class DesktopMode : MonoBehaviour
{
    public float mouseSpeed = 0.12f, keySpeed = 70f;
    public static bool IsDesktop { get; private set; }
    /// <summary>true while the question box has the keyboard (other panels ignore their keys)</summary>
    public static bool Typing { get; private set; }
    Transform yawT, pitchT; float yaw, pitch;
    bool desktop, mute, devPanels; string shotPath; float shotAt = -1; bool shotNotes, shotConfirm, shotEnding, shotChoose, shotReview;

    void Start()
    {
        desktop = IsDesktop = !UnityEngine.XR.XRSettings.isDeviceActive;
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-mute") mute = true;
            if ((args[i] == "-autoshot" || args[i] == "-autoshot2" || args[i] == "-autoshot4" || args[i] == "-autoshot5" || args[i] == "-autoshot6" || args[i] == "-autoshot7") && i + 2 < args.Length)
            { shotPath = args[i + 1]; float.TryParse(args[i + 2], out shotAt); shotNotes = args[i] != "-autoshot"; shotConfirm = args[i] == "-autoshot4" || args[i] == "-autoshot5" || args[i] == "-autoshot6"; shotEnding = args[i] == "-autoshot5"; shotChoose = args[i] == "-autoshot6"; shotReview = args[i] == "-autoshot7"; if (shotReview) shotConfirm = false; }
        }
        var cam = Camera.main;
        if (cam)
        {
            pitchT = cam.transform.parent != null ? cam.transform.parent : cam.transform;          // Camera Offset
            yawT = pitchT.parent != null ? pitchT.parent : pitchT;                                     // XR Origin
            yaw = yawT.eulerAngles.y; pitch = 0;
        }
        if (!Application.isEditor)
        {
            SetDevPanels(false);   // players do not see the developer panels unless they press F1
            if (System.Array.IndexOf(args, "-screen-width") < 0 && System.Array.IndexOf(args, "-screen-fullscreen") < 0)
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);   // full screen, native resolution (also after an earlier windowed run)
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, true);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) urp.msaaSampleCount = 4;
            if (cam) cam.allowMSAA = true;
        }
        if (desktop) InterrogationManager.ReviewQuestion = Review;
        if (desktop && cam) { cam.fieldOfView = 62f; BuildPicker(); Aim(1, true); AccusationController.HideIdleHint = true; }   // start facing the middle suspect
        Debug.Log($"[DesktopMode] desktop={desktop} mute={mute} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} autoshot={(shotPath ?? "-")}");
    }

    void SetDevPanels(bool on)
    {
        devPanels = on;
        foreach (var m in FindObjectsByType<InterrogationManager>(FindObjectsSortMode.None)) m.showOverlay = on;
        foreach (var t in FindObjectsByType<SuspectTells>(FindObjectsSortMode.None)) t.showTestBox = on && t.name.StartsWith("wukong");
    }

    void Update()
    {
        if (mute) AudioListener.volume = 0f;
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame) SetDevPanels(!devPanels);
        if (shotPath != null && shotAt >= 0 && Time.realtimeSinceStartup >= shotAt) { shotAt = -1; StartCoroutine(Shot()); }
        if (!desktop || yawT == null) return;
        var m = Mouse.current; var k = Keyboard.current;
        bool canPick = !CaseFilePanel.IsOpen && !AccusationController.QuestioningClosed && !AccusationController.Active;
        if (!acc) acc = FindFirstObjectByType<AccusationController>();
        choosing = acc && AccusationController.Active && acc.StageName.StartsWith("Choosing") && !AccusationController.PickingEvidence;   // accusation: the same bar picks who
        bool canAim = canPick || choosing;
        if (picker) picker.SetActive(canAim);
        if (boxGo && !Typing) boxGo.SetActive(false);
        UpdateMarker(canPick);
        if (Typing) { if (!reviewing) UpdateTyping(); return; }
        if (canPick && k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) { OpenTyping(); return; }
        if (canAim && k != null && !EvidenceManager.HoldingOnDesktop)   // while a piece is held the arrows turn it
        {
            if (k.leftArrowKey.wasPressedThisFrame) Aim((target + 2) % 3, false);
            if (k.rightArrowKey.wasPressedThisFrame) Aim((target + 1) % 3, false);
        }
        if (canAim && m != null && m.leftButton.wasPressedThisFrame && !OverUi())
        {
            bool used = canPick && EvidenceManager.Instance && EvidenceManager.Instance.TryClick(m.position.ReadValue());   // evidence first
            if (!used) ClickSuspect(m.position.ReadValue());
        }
        Vector2 d = Vector2.zero;
        if (m != null && m.rightButton.isPressed) { d += m.delta.ReadValue() * mouseSpeed; aiming = false; }
        if (aiming)
        {
            float a = 1f - Mathf.Exp(-6f * Time.deltaTime);
            yaw = Mathf.LerpAngle(yaw, aimYaw, a); pitch = Mathf.Lerp(pitch, aimPitch, a);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, aimYaw)) < 0.05f && Mathf.Abs(pitch - aimPitch) < 0.05f) aiming = false;
            Apply();
        }
        else if (d.sqrMagnitude > 0)
        {
            yaw += d.x; pitch = Mathf.Clamp(pitch - d.y, -45f, 45f);
            Apply();
        }
        RefreshPicker();
    }

    AccusationController acc; bool choosing;

    static bool OverUi() => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    // left click on a suspect in the courtyard: turn to him; during the accusation a click on the one already faced chooses him
    void ClickSuspect(Vector2 screen)
    {
        var mgr = FindFirstObjectByType<InterrogationManager>(); var cam = Camera.main;
        if (!mgr || !cam) return;
        int best = -1; float bestD = 170f * Screen.height / 1080f;
        for (int i = 0; i < mgr.characters.Length; i++)
        {
            Vector3 p = cam.WorldToScreenPoint(mgr.characters[i].transform.position + Vector3.up * 0.7f);
            if (p.z <= 0) continue;
            float d = Vector2.Distance(screen, p);
            if (d < bestD) { bestD = d; best = i; }
        }
        if (best < 0) return;
        if (choosing && best == target && !aiming) { acc.ConfirmFacing(); return; }
        Aim(best, false);
    }

    // ---------- suspect picker (flat screen)
    int target = 1; bool aiming; float aimYaw, aimPitch;
    GameObject picker; Button[] buttons; Text pickHint;
    static readonly string[] NamesEn = { "Wukong", "Bajie", "Sha Wujing" }, NamesZh = { "悟空", "八戒", "沙僧" };
    static string NameOf(int i) => GameLanguage.Chinese ? NamesZh[i] : NamesEn[i];

    void Apply() { yawT.rotation = Quaternion.Euler(0, yaw, 0); pitchT.localRotation = Quaternion.Euler(pitch, 0, 0); }

    /// <summary>turn the view to face suspect i (0 Wukong, 1 Bajie, 2 Sha Wujing)</summary>
    public void Aim(int i, bool instant)
    {
        var mgr = FindFirstObjectByType<InterrogationManager>(); var cam = Camera.main;
        if (!mgr || mgr.characters == null || i < 0 || i >= mgr.characters.Length || !cam) return;
        if (i != target) foreach (var c in mgr.characters) if (c && c != mgr.characters[i]) c.StopSpeaking();   // switching cuts the last one off
        target = i;
        Vector3 chest = mgr.characters[i].transform.position + Vector3.up * 0.8f;
        Vector3 dir = chest - cam.transform.position;
        aimYaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(dir, Vector3.up)).eulerAngles.y - (cam.transform.eulerAngles.y - yawT.eulerAngles.y);
        aimPitch = Mathf.Clamp(-Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg, -45f, 45f);
        if (instant) { yaw = aimYaw; pitch = aimPitch; Apply(); aiming = false; } else aiming = true;
        RefreshPicker();
    }

    void BuildPicker()
    {
        if (EventSystem.current == null && FindFirstObjectByType<EventSystem>() == null)
        { var es = new GameObject("EventSystem"); es.AddComponent<EventSystem>(); es.AddComponent<InputSystemUIInputModule>(); }
        picker = new GameObject("SuspectPicker");
        var cv = picker.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 150;
        var sc = picker.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
        picker.AddComponent<GraphicRaycaster>();
        Font font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Arial" }, 28);
        var bar = new GameObject("Bar", typeof(RectTransform)).GetComponent<RectTransform>(); bar.SetParent(picker.transform, false);
        bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0); bar.pivot = new Vector2(0.5f, 0); bar.anchoredPosition = new Vector2(80, 22); bar.sizeDelta = new Vector2(1020, 112);
        var bg = bar.gameObject.AddComponent<Image>(); bg.color = new Color(0.10f, 0.06f, 0.04f, 0.72f);
        buttons = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var b = new GameObject("Ask " + i, typeof(RectTransform)).GetComponent<RectTransform>(); b.SetParent(bar, false);
            b.anchorMin = b.anchorMax = new Vector2(0, 1); b.pivot = new Vector2(0, 1); b.anchoredPosition = new Vector2(16 + i * 332, -12); b.sizeDelta = new Vector2(320, 56);
            var img = b.gameObject.AddComponent<Image>();
            var btn = b.gameObject.AddComponent<Button>(); btn.targetGraphic = img; btn.onClick.AddListener(() => Aim(idx, false));
            var lbl = new GameObject("Label").AddComponent<Text>(); lbl.transform.SetParent(b, false);
            lbl.font = font; lbl.fontSize = 26; lbl.alignment = TextAnchor.MiddleCenter; lbl.text = NameOf(i); lbl.raycastTarget = false;
            var lr = lbl.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.offsetMin = lr.offsetMax = Vector2.zero;
            buttons[i] = btn;
        }
        pickHint = new GameObject("Hint").AddComponent<Text>(); pickHint.transform.SetParent(bar, false);
        pickHint.font = font; pickHint.fontSize = 20; pickHint.alignment = TextAnchor.MiddleCenter; pickHint.color = new Color(0.95f, 0.9f, 0.8f); pickHint.raycastTarget = false;
        var hr = pickHint.rectTransform; hr.anchorMin = new Vector2(0, 0); hr.anchorMax = new Vector2(1, 0); hr.pivot = new Vector2(0.5f, 0); hr.anchoredPosition = new Vector2(0, 6); hr.sizeDelta = new Vector2(0, 34);
        BuildBox(picker.transform, font);
        RefreshPicker();
    }

    // ---------- typed question box (Enter)
    InputField box; GameObject boxGo;
    void BuildBox(Transform parent, Font font)
    {
        boxGo = new GameObject("QuestionBox", typeof(RectTransform)); var r = boxGo.GetComponent<RectTransform>(); r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0); r.pivot = new Vector2(0.5f, 0); r.anchoredPosition = new Vector2(80, 148); r.sizeDelta = new Vector2(1020, 64);
        var img = boxGo.AddComponent<Image>(); img.color = new Color(0.96f, 0.93f, 0.85f, 0.97f);
        Text MakeT(string name, int size, Color c, FontStyle st)
        {
            var tx = new GameObject(name).AddComponent<Text>(); tx.transform.SetParent(r, false); tx.font = font; tx.fontSize = size; tx.color = c; tx.fontStyle = st;
            tx.alignment = TextAnchor.MiddleLeft; tx.supportRichText = false; var tr = tx.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(18, 4); tr.offsetMax = new Vector2(-18, -4);
            return tx;
        }
        var text = MakeT("Text", 26, new Color(0.17f, 0.10f, 0.06f), FontStyle.Normal);
        var ph = MakeT("Placeholder", 24, new Color(0.45f, 0.35f, 0.28f), FontStyle.Italic);
        box = boxGo.AddComponent<InputField>(); box.textComponent = text; box.placeholder = ph; box.targetGraphic = img; box.lineType = InputField.LineType.SingleLine;
        reviewHint = new GameObject("ReviewHint").AddComponent<Text>(); reviewHint.transform.SetParent(r, false);
        reviewHint.font = font; reviewHint.fontSize = 20; reviewHint.color = new Color(1f, 0.95f, 0.85f); reviewHint.alignment = TextAnchor.LowerLeft; reviewHint.raycastTarget = false;
        reviewHint.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
        var hr2 = reviewHint.rectTransform; hr2.anchorMin = new Vector2(0, 1); hr2.anchorMax = new Vector2(1, 1); hr2.pivot = new Vector2(0, 0); hr2.anchoredPosition = new Vector2(4, 6); hr2.sizeDelta = new Vector2(0, 30);
        reviewHint.gameObject.SetActive(false);
        boxGo.SetActive(false);
    }

    // ---------- what the speech recogniser heard: shown in the box for a moment, editable, then sent
    Text reviewHint; bool reviewing;

    IEnumerator Review(string heard, InterrogationCharacter who, System.Action<string> done)
    {
        if (!box) { done(heard); yield break; }
        reviewing = true; Typing = true; AccusationController.ExternalBlock = true;
        box.text = heard; boxGo.SetActive(true); reviewHint.gameObject.SetActive(true);
        box.ActivateInputField(); box.Select();
        yield return null; box.MoveTextEnd(false);
        float left = 2.5f; bool edited = false; string result = null;
        while (true)
        {
            var k = Keyboard.current;
            if (box.text != heard) edited = true;
            if (!edited) left -= Time.unscaledDeltaTime;
            reviewHint.text = edited ? GameLanguage.T("Fix it, then Enter to send  ·  Esc: cancel", "改好后按回车发送  ·  Esc 取消")
                                     : GameLanguage.T($"Heard this. Sending in {Mathf.CeilToInt(left)} s  ·  type to fix  ·  Enter: send now  ·  Esc: cancel",
                                                      $"听到的是这句，{Mathf.CeilToInt(left)} 秒后发送  ·  可以直接改  ·  回车立刻发送  ·  Esc 取消");
            if (k != null && k.escapeKey.wasPressedThisFrame) break;
            if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || (!edited && left <= 0)) { result = box.text.Trim(); break; }
            yield return null;
        }
        box.DeactivateInputField(); boxGo.SetActive(false); reviewHint.gameObject.SetActive(false);
        reviewing = false; Typing = false; StartCoroutine(Unblock());
        done(result);
    }

    void OnDestroy() { if (InterrogationManager.ReviewQuestion == (System.Func<string, InterrogationCharacter, System.Action<string>, IEnumerator>)Review) InterrogationManager.ReviewQuestion = null; }

    void OpenTyping()
    {
        if (!box) return;
        Typing = true; AccusationController.ExternalBlock = true;
        var mgr = FindFirstObjectByType<InterrogationManager>(); if (mgr) mgr.enabled = false;
        ((Text)box.placeholder).text = GameLanguage.T($"Type a question for {NamesEn[target]}, then Enter (Esc: cancel)", $"输入要问{NamesZh[target]}的话，回车发送（Esc 取消）");
        box.text = ""; boxGo.SetActive(true); box.ActivateInputField(); box.Select();
    }

    void UpdateTyping()
    {
        var k = Keyboard.current; if (k == null) return;
        if (k.escapeKey.wasPressedThisFrame) { CloseTyping(); return; }
        if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
        {
            string q = box.text.Trim(); CloseTyping();
            var mgr = FindFirstObjectByType<InterrogationManager>();
            if (mgr && q.Length > 0) { mgr.enabled = true; mgr.AskText(q, mgr.characters[target]); }
        }
    }

    void CloseTyping()
    {
        if (box) { box.DeactivateInputField(); boxGo.SetActive(false); }
        Typing = false; StartCoroutine(Unblock());
    }
    IEnumerator Unblock() { yield return null; AccusationController.ExternalBlock = false; }

    // ---------- small marker over the suspect being questioned
    Transform marker;
    void UpdateMarker(bool show)
    {
        var mgr = FindFirstObjectByType<InterrogationManager>();
        if (!mgr || mgr.characters == null || target >= mgr.characters.Length) return;
        if (!marker)
        {
            // owner 2026-12-07 ("红标"): the red spinning cube became a small gold gem pointing down at the suspect,
            // turning slowly and bobbing; its colour is a little over 1 so the PC bloom gives it a soft glow
            var go = new GameObject("DesktopTargetMarker");
            go.AddComponent<MeshFilter>().sharedMesh = GemMesh();
            var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh) { var m = new Material(sh); m.SetColor("_BaseColor", new Color(1.45f, 1.08f, 0.42f)); mr.material = m; }
            go.transform.localScale = new Vector3(0.075f, 0.11f, 0.075f); marker = go.transform;
        }
        marker.gameObject.SetActive(show);
        if (!show) return;
        var c = mgr.characters[target]; var anim = c.GetComponent<Animator>();
        Transform head = anim ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        Vector3 top = (head ? head.position : c.transform.position + Vector3.up * 1.2f) + Vector3.up * (0.5f + 0.025f * Mathf.Sin(Time.time * 2.2f));
        marker.position = top; marker.rotation = Quaternion.Euler(0, Time.time * 40f, 0);
    }

    static Mesh GemMesh()
    {
        // a long point below, a short one above, four sides (flat shaded: each face its own vertices)
        Vector3 lo = new Vector3(0, -1f, 0), hi = new Vector3(0, 0.45f, 0);
        var ring = new Vector3[4]; for (int i = 0; i < 4; i++) { float a = i * Mathf.PI * 0.5f; ring[i] = new Vector3(Mathf.Cos(a) * 0.5f, 0, Mathf.Sin(a) * 0.5f); }
        var v = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>();
        void Tri(Vector3 a, Vector3 b, Vector3 d) { int n = v.Count; v.Add(a); v.Add(b); v.Add(d); t.Add(n); t.Add(n + 1); t.Add(n + 2); }
        for (int i = 0; i < 4; i++) { var a = ring[i]; var b = ring[(i + 1) % 4]; Tri(hi, b, a); Tri(lo, a, b); }
        var m = new Mesh { name = "MarkerGem" }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    void RefreshPicker()
    {
        if (buttons == null) return;
        for (int i = 0; i < buttons.Length; i++)
        {
            bool on = i == target;
            ((Image)buttons[i].targetGraphic).color = on ? new Color(0.62f, 0.16f, 0.10f, 1f) : new Color(0.93f, 0.88f, 0.76f, 0.95f);
            var lbl = buttons[i].GetComponentInChildren<Text>();
            lbl.color = on ? new Color(1f, 0.96f, 0.88f) : new Color(0.17f, 0.10f, 0.06f); lbl.text = NameOf(i);
        }
        if (pickHint && choosing) pickHint.text = GameLanguage.T("◀ ▶ or click: turn to a suspect  ·  <b>Enter</b> choose  ·  <b>Esc</b> back",
                                                                "◀ ▶ 或点人：换人  ·  <b>回车</b> 选定  ·  <b>Esc</b> 返回");
        else if (pickHint) pickHint.text = GameLanguage.T("◀ ▶ switch suspect  ·  hold <b>Space</b> to speak  ·  <b>Enter</b> to type  ·  L notes  ·  Tab judge  ·  C 中文",
                                                     "◀ ▶ 换人  ·  按住<b>空格</b>说话  ·  <b>回车</b>打字  ·  L 问讯记录  ·  Tab 指认  ·  C English");
    }

    IEnumerator Shot()
    {
        if (shotNotes)
        {
            var cf = FindFirstObjectByType<CaseFilePanel>(); if (cf && CaseFilePanel.IsOpen) cf.Close();
            yield return new WaitForSeconds(0.5f);
            var sb = InterrogationSidebar.Instance; var mgr = FindFirstObjectByType<InterrogationManager>();
            if (sb && mgr)
            {
                var c = mgr.characters;   // made-up lines (no API calls)
                if (GameLanguage.Chinese)
                {
                    sb.AddQuestion(c[2], "沙僧，那晚你看到什么了？"); sb.AddAnswer(c[2], "我听到八戒先求过悟空。悟空说：好吧，我去。我看到悟空出去两次，第二次是挨骂之后，他一个人出去，天亮之前回来了，还在擦手。");
                    sb.AddQuestion(c[1], "是你让悟空拿金击子的吗？"); sb.AddAnswer(c[1], "老猪从没让谁去拿金击子。");
                    sb.AddQuestion(c[0], "你昨晚吃人参果了吗？"); sb.AddAnswer(c[0], "我什么也没吃。");
                    sb.AddQuestion(c[1], "悟空二更天出去过吗？"); sb.AddAnswer(c[1], "悟空二更天，半夜之前出去过。");
                    sb.AddQuestion(c[1], "悟空带回来什么？"); sb.AddAnswer(c[1], "他空着手回来的。");
                    sb.AddQuestion(c[2], "是谁推倒了果树？"); sb.AddAnswer(c[2], "我没看见树倒。挨骂之后，我看见悟空独自出去，天亮前拍着手上的土回来。");
                }
                else
                {
                    sb.AddQuestion(c[0], "Did you eat a ginseng fruit last night?"); sb.AddAnswer(c[0], "I ate nothing.");
                    sb.AddQuestion(c[1], "Did Wukong go out at the second watch?"); sb.AddAnswer(c[1], "Wukong went out at the second watch, before midnight.");
                    sb.AddQuestion(c[1], "What did Wukong bring back with him?"); sb.AddAnswer(c[1], "He came back empty-handed.");
                    sb.AddQuestion(c[2], "Who felled the tree?"); sb.AddAnswer(c[2], "I did not see the tree fall. After the scolding I dozed off by the luggage and saw nothing more.");
                }
                sb.SetExpanded(true);
            }
            yield return new WaitForSeconds(1f);
            if (shotConfirm) { var acc = FindFirstObjectByType<AccusationController>(); if (acc) { acc.DebugRequestEnd(); acc.DebugRefresh(); } yield return new WaitForSeconds(1f);
                if (shotChoose && acc) { acc.DebugConfirmEnd(); yield return new WaitForSeconds(0.5f); Aim(2, false); yield return new WaitForSeconds(2f); }   // -autoshot6: accusation step 1, turned to Sha Wujing
                if (shotEnding && acc)   // the right answers: Sha Wujing, Bajie, (auto) Wukong, Bajie, Wukong
                { acc.DebugConfirmEnd(); foreach (int s in new[] { 2, 1, 0, 1 }) { yield return null; acc.DebugPick(s); }
                  yield return null; acc.DebugPick(0); acc.DebugPickEvidence("striker"); yield return null; acc.DebugPick(0); acc.DebugPickEvidence("lantern");   // fruit + tree, each with its evidence (2026-12-08)
                  yield return new WaitForSeconds(1f); acc.DebugRefresh(); yield return new WaitForSeconds(0.5f); } }
        }
        if (shotReview) { StartCoroutine(Review(GameLanguage.T("What is the golden chicken for?", "那个金鸡子是干什么的？"), null, s => { })); yield return new WaitForSeconds(0.6f); }   // -autoshot7: the heard-question box
        ScreenCapture.CaptureScreenshot(shotPath);
        yield return new WaitForSeconds(2f);
        Application.Quit();
    }

    void OnGUI()
    {
        if (!desktop) return;
        float s = 6; var c = GUI.color; GUI.color = new Color(1, 1, 1, 0.85f);
        GUI.DrawTexture(new Rect(Screen.width / 2f - s / 2, Screen.height / 2f - s / 2, s, s), Texture2D.whiteTexture);
        GUI.color = c;
    }
}
