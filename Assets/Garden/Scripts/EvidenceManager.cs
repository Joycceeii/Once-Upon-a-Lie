// Evidence search for the Wuzhuang garden case (minimum version).
//  - look at a piece of evidence (the centre of the view; flat screen: the centre dot) and its name shows above it
//  - examine: grip (either controller), E on the keyboard, or a left click on it (flat screen) -> a close-up floats in
//    front of the eyes (the object turning slowly + what can be seen on it); the first time, it is written in the notes
//  - show it: while the close-up is open, every question put to a suspect carries "[The player holds up ...]" in front,
//    so "whose is this?" works (InterrogationManager.QuestionContext); the notes mark the question as shown evidence
//  - put it down: grip / E / click again
//  VR controllers (2026-12-07, Duwen "把物证做上手柄的交互键"; works with any OpenXR controller and the XRI simulator):
//    point at a piece with either controller (a short ray from the hand) or look at it -> it brightens, a ring glows under
//    it and its name floats over it with the button to press
//    grip (either hand)            : pick up / examine the piece pointed or looked at; grip again: put it down
//    trigger (either hand)         : pick up the piece the ray points at (that press does not start a question);
//                                    while holding one, the trigger asks as before (push to talk) and shows it
//    A / X (primary)               : while holding a piece, hold to show it to the suspect you face and ask (push to talk)
//    B / Y (secondary)             : while holding a piece, put it down (not language / notes then)
//    right stick                   : while holding a piece, turn it (left/right) and tip it (up/down); snap turn waits
//  Keyboard and mouse: E / click examine and put down, Space / Enter ask. While a piece is held (2026-12-08, Duwen
//  "加上VR的"): A / D or Left / Right turn it, W / S or Up / Down tip it, at the right stick's speed (Q / E, R / F are
//  taken: E examines, R the rules, F Wukong's flight). Walking (W A S D) and the arrow keys' suspect switch wait meanwhile.
//  - after the opening case file closes, a short note says where the apprentices laid the evidence (dismissed when a piece is
//    picked up; never shown while one is held)
//  Close-up backdrop (2026-12-07, Duwen "这啥情况好诡异的场景": the crushed lantern looked stuck in the fallen crown, leaves through
//  it and the card): while a piece is held the whole view is dimmed (head-locked vignette) and a soft dark panel sits
//  behind the model and its card. The panel is drawn over everything (ZTest Always) and resets the depth there, and the
//  model and card are drawn after it, so no leaf, branch or trunk can cut into them, in the headset or on a flat screen.
//  Shader: Resources/EvidenceBackdrop.shader.
// The accusation's "evidence" step (AccusationController) lists the pieces found here.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WhoseStory;

[DefaultExecutionOrder(-50)]   // before InterrogationManager, LanguageSwitch and the notes: a press used here is not used there too
public class EvidenceManager : MonoBehaviour
{
    public EvidenceItem[] items;
    [Tooltip("close-up distance in front of the eyes (m)")]
    public float inspectDistance = 0.55f;
    [Tooltip("largest side of the close-up model (m)")]
    public float inspectSize = 0.26f;
    [Tooltip("note shown once after the case file closes")]
    [TextArea(2, 4)] public string hintEn = "Qingfeng and Mingyue searched the temple. What they found in the rooms lies on the stone bench under the east corridor; what was under the ginseng tree is still where it was. Walk over and look.";
    [TextArea(2, 4)] public string hintZh = "清风、明月把观里搜了一遍：各房里找到的东西放在东边廊下的石案上，果树底下的东西还留在原处。走过去看看吧。";

    public static EvidenceManager Instance { get; private set; }
    /// <summary>the piece in the close-up (shown with every question while open), or null</summary>
    public EvidenceItem Current { get; private set; }

    static string L(string en, string zh) => GameLanguage.T(en, zh);

    InputAction examine, triggerBtn, showBtn, downBtn, turnStick, turnKeys;
    public const float TurnSpeed = 140f, TipSpeed = 90f;   // deg/s at full stick (or a held key)
    /// <summary>a trigger press that picked a piece up: no question is recorded until it is released</summary>
    bool triggerOwned;
    int putDownFrame = -1;
    bool manualTurn;
    EvidenceItem pointed, lit;
    class Hand { public string side; public Transform t; public bool valid; public GameObject rayGo; public RectTransform ray; public Image rayImg; }
    readonly Hand[] hands = { new Hand { side = "LeftHand" }, new Hand { side = "RightHand" } };
    GameObject ringGo; RectTransform ring; Image ringImg;
    MaterialPropertyBlock mpb;

    /// <summary>VR controllers: while a piece is held, B / Y and the right stick belong to it (LanguageSwitch, the notes and
    /// PlayerLocomotion leave them alone); also in the frame it is put down</summary>
    public static bool BlocksFaceButtons => Instance && (Instance.Current || Instance.putDownFrame == Time.frameCount);
    public static bool HoldingWithController => Instance && Instance.Current && !Instance.desktop;
    /// <summary>flat screen: a piece is held, so W A S D and the arrow keys turn it (PlayerLocomotion and DesktopMode leave them)</summary>
    public static bool HoldingOnDesktop => Instance && Instance.Current && Instance.desktop;
    /// <summary>true while the trigger press that picked the piece up is still held (InterrogationManager does not record)</summary>
    public static bool TalkBlocked => Instance && Instance.triggerOwned;
    /// <summary>A / X held while holding a piece: push to talk, like the trigger</summary>
    public static bool ShowHeld => Instance && Instance.Current && Instance.showBtn != null && Instance.showBtn.IsPressed() && !DesktopMode.Typing;
    EvidenceItem gazed;
    Transform holder; GameObject clone; float spin;
    GameObject cardGo; RectTransform card; Text cardText;
    GameObject labelGo; RectTransform label; Text labelText;
    GameObject toastGo; RectTransform toast; Text toastText; float toastUntil = -1; bool hintShown, caseFileSeen;
    // close-up backdrop: whole-view dim (child of the camera) and the panel behind the model and card
    GameObject dimGo, panelGo; Material dimMat, panelMat;
    readonly List<Material> cloneMats = new List<Material>();
    const int PanelQueue = 3900, CloneQueue = 3901, CardQueue = 3950;       // drawn after everything else in the transparent pass
    const int DimOrder = 100, PanelOrder = 165, CloneOrder = 166;         // sorting order (the card canvas is 170)
    const float PanelDist = 0.85f;                                          // panel distance (m): farther than any part of the model
    float groupShift;                                                       // model + card moved together to centre the pair
    bool desktop;

    void Awake()
    {
        Instance = this;
        InterrogationManager.QuestionContext = Context;
    }

    void OnDestroy()
    {
        if (InterrogationManager.QuestionContext == (System.Func<InterrogationCharacter, string, string>)Context) InterrogationManager.QuestionContext = null;
        examine?.Dispose(); triggerBtn?.Dispose(); showBtn?.Dispose(); downBtn?.Dispose(); turnStick?.Dispose(); turnKeys?.Dispose();
        SetLit(null);
        foreach (var h in hands) if (h.t) Destroy(h.t.gameObject);
        if (ringGo) Destroy(ringGo);
        CloseUp(null);
        foreach (var g in new[] { cardGo, labelGo, toastGo, dimGo, panelGo }) if (g) Destroy(g);
        if (dimMat) Destroy(dimMat); if (panelMat) Destroy(panelMat);
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (items == null || items.Length == 0) items = FindObjectsByType<EvidenceItem>(FindObjectsSortMode.None);
        desktop = !UnityEngine.XR.XRSettings.isDeviceActive;
        examine = new InputAction("Examine", InputActionType.Button);
        examine.AddBinding("<XRController>{LeftHand}/{GripButton}");
        examine.AddBinding("<XRController>{RightHand}/{GripButton}");
        examine.AddBinding("<Keyboard>/e");
        examine.Enable();
        triggerBtn = new InputAction("EvidencePickTrigger", InputActionType.Button);
        triggerBtn.AddBinding("<XRController>{LeftHand}/{TriggerButton}"); triggerBtn.AddBinding("<XRController>{RightHand}/{TriggerButton}");
        triggerBtn.Enable();
        showBtn = new InputAction("EvidenceShow", InputActionType.Button);
        showBtn.AddBinding("<XRController>{LeftHand}/primaryButton"); showBtn.AddBinding("<XRController>{RightHand}/primaryButton");
        showBtn.Enable();
        downBtn = new InputAction("EvidencePutDown", InputActionType.Button);
        downBtn.AddBinding("<XRController>{LeftHand}/secondaryButton"); downBtn.AddBinding("<XRController>{RightHand}/secondaryButton");
        downBtn.Enable();
        turnStick = new InputAction("EvidenceTurn", InputActionType.Value);
        turnStick.AddBinding("<XRController>{RightHand}/primary2DAxis");
        turnStick.Enable();
        turnKeys = new InputAction("EvidenceTurnKeys", InputActionType.Value);
        turnKeys.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        turnKeys.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        turnKeys.Enable();
        InterrogationManager.TalkBlocked = () => TalkBlocked;
        InterrogationManager.TalkExtra = () => ShowHeld;
        mpb = new MaterialPropertyBlock();
        Font font = CaseFilePanel.UiFont();
        (labelGo, label, labelText) = Panel("EvidenceLabel", font, new Vector2(360, 70), 26, new Color(0.10f, 0.06f, 0.04f, 0.78f), new Color(1f, 0.95f, 0.85f));
        (cardGo, card, cardText) = Panel("EvidenceCard", font, new Vector2(520, 380), 22, new Color(0.94f, 0.90f, 0.80f, 0.95f), new Color(0.12f, 0.09f, 0.07f));
        (toastGo, toast, toastText) = Panel("EvidenceHint", font, new Vector2(820, 150), 26, new Color(0.10f, 0.06f, 0.04f, 0.82f), new Color(1f, 0.95f, 0.85f));
        cardText.alignment = TextAnchor.UpperLeft;
        // the card is drawn after the backdrop panel (and after the close-up model)
        foreach (var g in cardGo.GetComponentsInChildren<Graphic>())
        {
            var m = new Material(g.defaultMaterial) { renderQueue = CardQueue }; g.material = m;
        }
        BuildBackdrop();
        labelGo.SetActive(false); cardGo.SetActive(false); toastGo.SetActive(false);
        // pointer rays (one per hand) and the ring under the piece pointed or looked at: world-space UI, so no extra shader
        foreach (var h in hands)
        {
            h.t = new GameObject("Evidence pointer " + h.side).transform;
            Image img; (h.rayGo, h.ray, img) = Quad("Ray", new Vector2(1000, 4), RaySprite());
            h.ray.SetParent(h.t, false); h.ray.pivot = new Vector2(0, 0.5f); h.rayImg = img; h.rayGo.SetActive(false);
        }
        (ringGo, ring, ringImg) = Quad("EvidenceRing", new Vector2(1000, 1000), RingSprite());
        ringGo.SetActive(false);
    }

    // ---------------- per frame
    void Update()
    {
        var cam = Camera.main;
        bool open = cam && !CaseFilePanel.IsOpen && !AccusationController.Active && !AccusationController.QuestioningClosed;
        if (CaseFilePanel.IsOpen) caseFileSeen = true;
        if (!open)
        {
            if (Current) CloseUp(null);
            gazed = null; labelGo.SetActive(false);
            if (toastGo.activeSelf && (AccusationController.Active || AccusationController.QuestioningClosed)) toastGo.SetActive(false);
            return;
        }

        if (!hintShown && !Current && (caseFileSeen || Time.timeSinceLevelLoad > 1f))
        {
            hintShown = true; toastUntil = Time.time + 12f; toastGo.SetActive(true);
            Note(L("<color=#731f14><b>[Evidence]</b></color> " + hintEn, "<color=#731f14><b>【物证】</b></color>" + hintZh), "Evidence hint shown");
        }
        if (Current && toastGo.activeSelf) toastGo.SetActive(false);   // never over the close-up card
        if (toastGo.activeSelf)
        {
            toastText.text = L(hintEn, hintZh) + "\n<size=20><color=#d8c8a8>" + ExamineKeys() + "</color></size>";
            Follow(toast, cam.transform, 1.3f, -0.05f, 0f, true);
            if (Time.time > toastUntil) toastGo.SetActive(false);
        }

        bool typing = DesktopMode.Typing;
        desktop = !UnityEngine.XR.XRSettings.isDeviceActive && UnityEngine.InputSystem.XR.XRController.leftHand == null && UnityEngine.InputSystem.XR.XRController.rightHand == null;
        gazed = Gaze(cam);
        pointed = desktop ? null : Point(cam);
        EvidenceItem target = pointed ? pointed : gazed;
        if (!triggerBtn.IsPressed()) triggerOwned = false;
        if (!typing && examine.WasPressedThisFrame())
        {
            if (Current) PutDown();
            else if (target) CloseUp(target);
        }
        else if (!typing && !desktop && !Current && pointed && triggerBtn.WasPressedThisFrame())
        {
            CloseUp(pointed); triggerOwned = true;   // this press picks it up; it does not start a question
        }
        else if (!typing && Current && downBtn.WasPressedThisFrame()) PutDown();

        // right stick turns the piece in the hand (PlayerLocomotion skips snap turn meanwhile); on a flat screen the
        // arrow keys and W A S D do the same (walking and the suspect switch wait while a piece is held)
        if (Current && (!desktop || !typing))
        {
            Vector2 v = desktop ? Vector2.ClampMagnitude(turnKeys.ReadValue<Vector2>(), 1f) : turnStick.ReadValue<Vector2>();
            if (v.sqrMagnitude > 0.04f)
            {
                manualTurn = true;
                spin += v.x * TurnSpeed * Time.deltaTime;
                tilt = Mathf.Clamp(tilt - v.y * TipSpeed * Time.deltaTime, -30f, 85f);
            }
        }

        // highlight: the piece pointed or looked at brightens and a ring glows under it
        EvidenceItem hi = target && !Current ? target : null;   // nothing else is highlighted while a piece is held
        SetLit(hi);
        ringGo.SetActive(hi);
        if (hi)
        {
            var rb = BoundsOf(hi);
            float size = Mathf.Max(rb.size.x, rb.size.z) + 0.16f;
            ring.position = new Vector3(rb.center.x, rb.min.y + 0.006f, rb.center.z);
            ring.rotation = Quaternion.Euler(90, Time.time * 20f, 0);
            ring.localScale = Vector3.one * size * 0.001f * (1f + 0.04f * Mathf.Sin(Time.time * 4f));
            ringImg.color = new Color(1f, 0.85f, 0.45f, 0.55f + 0.25f * Mathf.Sin(Time.time * 4f));
        }
        UpdateRays(cam);

        // name over the piece being looked at or pointed at (not over the one already in the close-up)
        bool showLabel = hi;
        labelGo.SetActive(showLabel);
        if (showLabel)
        {
            Vector3 c = hi.Center;
            float d = Vector3.Distance(cam.transform.position, c);
            label.position = c + Vector3.up * (hi.radius + 0.06f * Mathf.Max(1f, d));
            label.rotation = Quaternion.LookRotation(label.position - cam.transform.position, Vector3.up);
            label.localScale = Vector3.one * 0.0007f * Mathf.Max(0.8f, d);
            labelText.text = $"<b>{hi.DisplayName}</b>" + (hi.Found ? L("  <color=#bbbbbb>(examined)</color>", "  <color=#bbbbbb>（已检查）</color>") : "")
                             + "\n<size=18>" + PickKeys() + "</size>";
        }

        if (Current) UpdateCloseUp(cam.transform);
    }

    string ExamineKeys() => desktop ? L("W A S D: walk  ·  click a piece or press E to examine", "WASD 走动  ·  点物证或按 E 检查") : L("Left stick: walk  ·  point at a piece (or look at it), then grip or trigger to pick it up", "左摇杆走动  ·  用手柄指着（或看着）物证，按握把键或扳机拿起来");
    string PickKeys() => desktop ? L("Click or E: examine", "点击或按 E：检查") : L("<b>Grip</b> or <b>trigger</b>: pick up", "<b>握把键</b>或<b>扳机</b>：拿起来");

    void PutDown() { CloseUp(null); putDownFrame = Time.frameCount; }

    static Bounds BoundsOf(EvidenceItem it)
    {
        var rs = it.Model.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(it.transform.position, Vector3.one * 0.2f);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    // ---------------- controllers: pose of each hand (aim pose when the device has one), the piece its ray points at
    void UpdateHand(Hand h, Transform space)
    {
        var d = h.side == "LeftHand" ? UnityEngine.InputSystem.XR.XRController.leftHand : UnityEngine.InputSystem.XR.XRController.rightHand;
        h.valid = false;
        if (d == null || space == null) return;
        var pos = d.TryGetChildControl<UnityEngine.InputSystem.Controls.Vector3Control>("pointerPosition") ?? d.TryGetChildControl<UnityEngine.InputSystem.Controls.Vector3Control>("devicePosition");
        var rot = d.TryGetChildControl<UnityEngine.InputSystem.Controls.QuaternionControl>("pointerRotation") ?? d.TryGetChildControl<UnityEngine.InputSystem.Controls.QuaternionControl>("deviceRotation");
        var tracked = d.TryGetChildControl<UnityEngine.InputSystem.Controls.ButtonControl>("isTracked");
        if (pos == null || rot == null || (tracked != null && !tracked.isPressed)) return;
        Quaternion q = rot.ReadValue(); if (q.x == 0 && q.y == 0 && q.z == 0 && q.w == 0) q = Quaternion.identity;
        h.t.SetPositionAndRotation(space.TransformPoint(pos.ReadValue()), space.rotation * q);
        h.valid = true;
    }

    EvidenceItem Point(Camera cam)
    {
        Transform space = cam.transform.parent;   // Camera Offset: the tracking space of the head and the hands
        EvidenceItem best = null; float bestScore = 1f;
        foreach (var h in hands)
        {
            UpdateHand(h, space);
            if (!h.valid) continue;
            foreach (var it in items)
            {
                if (!it || !it.gameObject.activeInHierarchy || it == Current) continue;
                Vector3 to = it.Center - h.t.position; float d = to.magnitude; if (d < 0.05f || d > 6f) continue;
                float allowed = Mathf.Atan2(it.radius * 1.1f, d) * Mathf.Rad2Deg + 1.5f;
                float score = Vector3.Angle(h.t.forward, to) / allowed;
                if (score < bestScore) { bestScore = score; best = it; }
            }
        }
        return best;
    }

    void UpdateRays(Camera cam)
    {
        foreach (var h in hands)
        {
            bool show = h.valid && !desktop && !Current;
            h.rayGo.SetActive(show);
            if (!show) continue;
            Vector3 o = h.t.position, dir = h.t.forward;
            float len = 0.45f; bool on = false;
            if (pointed)
            {
                Vector3 to = pointed.Center - o;
                if (Vector3.Angle(dir, to) < Mathf.Atan2(pointed.radius * 1.1f, to.magnitude) * Mathf.Rad2Deg + 1.5f) { len = Vector3.Dot(to, dir); on = true; }
            }
            Vector3 mid = o + dir * len * 0.5f;
            Vector3 f = Vector3.ProjectOnPlane(mid - cam.transform.position, dir); if (f.sqrMagnitude < 1e-6f) f = Vector3.up; f.Normalize();
            h.ray.position = o; h.ray.rotation = Quaternion.LookRotation(f, Vector3.Cross(f, dir));
            h.ray.localScale = Vector3.one * 0.001f;
            h.ray.sizeDelta = new Vector2(len * 1000f, on ? 5f : 3f);
            h.rayImg.color = on ? new Color(1f, 0.86f, 0.45f, 0.9f) : new Color(1f, 1f, 1f, 0.35f);
        }
    }

    // brighter colours on the piece pointed or looked at (PainterlyLit's lit and shade colours)
    void SetLit(EvidenceItem it)
    {
        if (it == lit) return;
        if (lit) foreach (var r in lit.Model.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(null);
        lit = it;
        if (!lit) return;
        foreach (var r in lit.Model.GetComponentsInChildren<Renderer>())
        {
            var m = r.sharedMaterial; if (!m) continue;
            r.GetPropertyBlock(mpb);
            if (m.HasProperty("_LitColor")) mpb.SetColor("_LitColor", m.GetColor("_LitColor") * 1.35f);
            if (m.HasProperty("_ShadeColor")) mpb.SetColor("_ShadeColor", m.GetColor("_ShadeColor") * 1.45f);
            if (m.HasProperty("_BaseColor")) mpb.SetColor("_BaseColor", m.GetColor("_BaseColor") * 1.3f);
            r.SetPropertyBlock(mpb);
        }
    }

    static Sprite raySprite, ringSprite;
    static Sprite RaySprite()
    {
        if (raySprite) return raySprite;
        var t = new Texture2D(64, 8, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 8; y++) for (int x = 0; x < 64; x++)
        { float a = (1f - Mathf.Abs(y - 3.5f) / 4f) * Mathf.Clamp01(x / 8f) * Mathf.Clamp01((63 - x) / 4f); t.SetPixel(x, y, new Color(1, 1, 1, a)); }
        t.Apply();
        return raySprite = Sprite.Create(t, new Rect(0, 0, 64, 8), new Vector2(0, 0.5f));
    }
    static Sprite RingSprite()
    {
        if (ringSprite) return ringSprite;
        const int n = 128; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float r = new Vector2(x - n / 2 + 0.5f, y - n / 2 + 0.5f).magnitude / (n / 2f);
            float a = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.07f, 2)) + 0.18f * Mathf.Clamp01(1 - r) * Mathf.Clamp01((r - 0.3f) * 3);
            t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(a)));
        }
        t.Apply();
        return ringSprite = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
    }
    static (GameObject, RectTransform, Image) Quad(string name, Vector2 size, Sprite sprite)
    {
        var go = new GameObject(name);
        var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace; cv.sortingOrder = 160;
        var r = (RectTransform)go.transform; r.sizeDelta = size;
        var img = go.AddComponent<Image>(); img.sprite = sprite; img.raycastTarget = false;
        return (go, r, img);
    }

    EvidenceItem Gaze(Camera cam)
    {
        Transform h = cam.transform; EvidenceItem best = null; float bestScore = 1f;
        foreach (var it in items)
        {
            if (!it || !it.gameObject.activeInHierarchy) continue;
            Vector3 to = it.Center - h.position; float d = to.magnitude; if (d < 0.05f) continue;
            float allowed = Mathf.Atan2(it.radius, d) * Mathf.Rad2Deg + 2f;
            float score = Vector3.Angle(h.forward, to) / allowed;
            if (score < bestScore) { bestScore = score; best = it; }
        }
        return best;
    }

    /// <summary>flat screen: a left click. Returns true when it was used here (on a piece, or to put the close-up down)</summary>
    public bool TryClick(Vector2 screen)
    {
        var cam = Camera.main; if (!cam || CaseFilePanel.IsOpen || AccusationController.Active || AccusationController.QuestioningClosed) return false;
        EvidenceItem hit = null; float bestD = float.MaxValue;
        foreach (var it in items)
        {
            if (!it || !it.gameObject.activeInHierarchy) continue;
            Vector3 c = it.Center; Vector3 p = cam.WorldToScreenPoint(c); if (p.z <= 0) continue;
            Vector3 e = cam.WorldToScreenPoint(c + cam.transform.right * it.radius);
            float r = Mathf.Max(45f * Screen.height / 1080f, Vector2.Distance(p, e));
            float d = Vector2.Distance(screen, p);
            if (d < r && d < bestD) { bestD = d; hit = it; }
        }
        if (hit) { CloseUp(hit == Current ? null : hit); return true; }
        if (Current) { CloseUp(null); return true; }
        return false;
    }

    // ---------------- close-up
    void CloseUp(EvidenceItem item)
    {
        if (clone) Destroy(clone);
        if (holder) Destroy(holder.gameObject);
        foreach (var m in cloneMats) if (m) Destroy(m);
        cloneMats.Clear();
        clone = null; holder = null;
        Current = item;
        if (cardGo) cardGo.SetActive(item);
        ShowBackdrop(item);
        if (!item) return;
        if (toastGo && toastGo.activeSelf) { toastGo.SetActive(false); toastUntil = -1; }   // the hint has done its job

        if (!item.Found)
        {
            item.Found = true;
            Note(L($"<color=#731f14><b>[Evidence] {item.nameEn}</b></color>  {item.descEn}", $"<color=#731f14><b>【物证】{item.nameZh}</b></color>  {item.descZh}"),
                 $"Examined evidence: {item.nameEn}");
        }

        // a copy of the model, scaled to fit, turning slowly in front of the eyes
        var src = item.Model;
        var rs = src.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(src.position, Vector3.one * 0.2f);
        foreach (var r in rs) b.Encapsulate(r.bounds);
        holder = new GameObject("Evidence close-up").transform;
        holder.position = b.center;
        clone = Instantiate(src.gameObject, src.position, src.rotation);
        foreach (var col in clone.GetComponentsInChildren<Collider>()) Destroy(col);
        foreach (var r in clone.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.SetPropertyBlock(null);
            // drawn after the backdrop panel: own material copies in a late queue (opaque parts first, then any transparent ones)
            var ms = r.materials;
            foreach (var m in ms)
            {
                if (!m) continue;
                m.renderQueue = CloneQueue + (m.renderQueue > 2500 ? 2 : m.renderQueue > 2400 ? 1 : 0);
                cloneMats.Add(m);
            }
            r.sortingOrder = CloneOrder;
        }
        clone.transform.SetParent(holder, true);
        if (item.examineSideOn || item.examineFaceUp)
        {
            // side-on: model X (long axis) -> across the view, model up -> up
            // face-up: model up -> toward the eyes (holder -Z), after examineFaceYaw about its own up
            clone.transform.localRotation = item.examineFaceUp ? Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, item.examineFaceYaw, 0f) : Quaternion.identity;
            var cb = default(Bounds); bool any = false;
            foreach (var r in clone.GetComponentsInChildren<Renderer>()) { if (any) cb.Encapsulate(r.bounds); else { cb = r.bounds; any = true; } }
            if (any) { clone.transform.position += holder.position - cb.center; b = cb; }
        }
        // 0.85: a little smaller than before (2026-12-07), so the model and card sit together in the middle of the view
        float scale = 0.85f * inspectSize * Mathf.Max(0.1f, item.examineScale) / Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
        // keep the turning model clear of the card (lantern v3: the long tassel tip swept into the text). The model turns
        // and tips about b.center, so it stays inside a sphere of radius reach (its farthest vertex); parts swinging toward
        // the eye look wider, so reach is scaled by the perspective of a point half of it nearer. The card's left edge is
        // 0.17 m - 520 px * 0.00055 / 2 right of the view line; keep 1.5 cm from it. If that would push the model more than
        // 0.21 m left, the model is shown a little smaller instead.
        float reach = 0f;
        foreach (var mf in clone.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            var m4 = mf.transform.localToWorldMatrix;
            foreach (var v in mf.sharedMesh.vertices) reach = Mathf.Max(reach, (m4.MultiplyPoint3x4(v) - b.center).magnitude);
        }
        if (reach <= 0f) reach = 0.5f * b.size.magnitude;
        float edge = 0.17f - 0.5f * 520f * 0.00055f - 0.015f;
        for (int k = 0; k < 12; k++)
        {
            float rr = reach * scale, persp = inspectDistance / Mathf.Max(0.1f, inspectDistance - 0.5f * rr);
            side = edge - rr * persp;
            if (side >= -0.21f) break;
            scale *= 0.94f;
        }
        side = Mathf.Clamp(side, -0.21f, -0.13f);
        // centre the pair (model + card) in the view
        {
            float rr = reach * scale, persp = inspectDistance / Mathf.Max(0.1f, inspectDistance - 0.5f * rr);
            groupShift = -0.5f * ((side - rr * persp) + (0.17f + 0.5f * 520f * 0.00055f));
        }
        closeReach = reach * scale;
        holder.localScale = Vector3.one * scale;
        // flat pieces (the crushed lantern, the folded tunic) are tipped further toward the eyes, or they are seen edge-on
        float flat = b.size.y / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
        tilt = Mathf.Lerp(55f, 20f, Mathf.Clamp01(flat * 2.5f));
        faceUp = item.examineFaceUp;
        if (faceUp) tilt = item.examineFaceTilt;   // its front a little up, toward eyes that look down on it
        spin = 0f; manualTurn = false; swayT = 0f;
        var cam = Camera.main; if (cam) { snap = true; UpdateCloseUp(cam.transform); }
    }

    bool snap, faceUp; float tilt = 20f, side = -0.13f, closeReach = 0.15f, swayT;
    void UpdateCloseUp(Transform head)
    {
        if (!holder) return;
        // turns by itself until the right stick turns it; a face-up piece only sways, so its front stays toward the eyes
        if (!manualTurn) { if (faceUp) { swayT += Time.deltaTime; spin = 14f * Mathf.Sin(swayT * 0.8f); } else spin += 25f * Time.deltaTime; }
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        float k = snap ? 1f : 1f - Mathf.Exp(-4f * Time.deltaTime);
        Vector3 target = head.position + fwd * inspectDistance + right * (side + groupShift) + Vector3.down * 0.12f;
        holder.position = Vector3.Lerp(holder.position, target, k);
        holder.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(tilt, spin, 0f);

        Vector3 cardTarget = head.position + fwd * inspectDistance + right * (0.17f + groupShift) + Vector3.down * 0.10f;
        card.position = Vector3.Lerp(snap ? cardTarget : card.position, cardTarget, k);
        card.rotation = Quaternion.LookRotation(card.position - head.position, Vector3.up);
        card.localScale = Vector3.one * 0.00055f;
        snap = false;

        string show = desktop ? L("Hold <b>Space</b> or press <b>Enter</b>: show it to the suspect you face and ask", "按住<b>空格</b>或按<b>回车</b>：给你面对的人看，并提问")
                              : L("Look at a suspect and hold <b>A</b> / <b>X</b> (or the <b>trigger</b>): show it and ask", "看着嫌疑人，按住 <b>A</b> / <b>X</b>（或<b>扳机</b>）：给他看，并提问");
        string down = desktop ? L("<b>A</b> / <b>D</b> or <b>Left</b> / <b>Right</b>: turn it\n<b>W</b> / <b>S</b> or <b>Up</b> / <b>Down</b>: tip it\n<b>E</b> or click: put it down",
                                  "<b>A</b> / <b>D</b> 或<b>左右方向键</b>：转动\n<b>W</b> / <b>S</b> 或<b>上下方向键</b>：翻转\n<b>E</b> 或点击：放下")
                              : L("<b>Right stick</b>: turn it  ·  <b>B</b> / <b>Y</b> or <b>grip</b>: put it down", "<b>右摇杆</b>：转动它  ·  <b>B</b> / <b>Y</b> 或<b>握把键</b>：放下");
        cardText.text = $"<size=30><b>{Current.DisplayName}</b></size>\n\n{Current.Description}\n\n<size=19><color=#731f14>{show}\n{down}</color></size>";
        // the card grows to its text (the last hint line used to hang below it)
        card.sizeDelta = new Vector2(520f, Mathf.Max(300f, cardText.preferredHeight + 40f));
        UpdatePanel(head, fwd, right, k);
    }

    // ---------------- close-up backdrop
    void BuildBackdrop()
    {
        var sh = Resources.Load<Shader>("EvidenceBackdrop");
        if (!sh) { Debug.LogWarning("[Evidence] EvidenceBackdrop shader missing: close-up without backdrop"); return; }
        dimMat = new Material(sh) { renderQueue = 2990 };
        dimMat.SetColor("_Color", new Color(0.035f, 0.028f, 0.024f, 1f)); dimMat.SetFloat("_Mode", 1f);
        dimMat.SetVector("_Vignette", new Vector4(0.45f, 0.80f, 0, 0));   // linear-space blend: these read lighter than they look
        dimMat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always); dimMat.SetFloat("_ZWrite", 0f);
        panelMat = new Material(sh) { renderQueue = PanelQueue };
        panelMat.SetColor("_Color", new Color(0.05f, 0.04f, 0.03f, 0.86f)); panelMat.SetFloat("_Mode", 0f);
        panelMat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always); panelMat.SetFloat("_ZWrite", 1f);
        dimGo = BackdropQuad("EvidenceDim", dimMat, DimOrder);
        panelGo = BackdropQuad("EvidencePanel", panelMat, PanelOrder);
    }

    static GameObject BackdropQuad(string name, Material m, int order)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = name;
        var col = go.GetComponent<Collider>(); if (col) Destroy(col);
        var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.sortingOrder = order;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        go.SetActive(false);
        return go;
    }

    void ShowBackdrop(EvidenceItem item)
    {
        if (!dimGo || !panelGo) return;
        var cam = Camera.main;
        bool on = item && cam;
        dimGo.SetActive(on); panelGo.SetActive(on);
        if (!on) return;
        // the dim is locked to the eyes (a child of the camera, so it follows the tracked head with no lag); just past the
        // near plane and wide enough for a headset's field of view
        var t = dimGo.transform;
        if (t.parent != cam.transform) t.SetParent(cam.transform, false);
        float d = Mathf.Max(0.05f, cam.nearClipPlane * 1.5f + 0.02f);
        t.localPosition = new Vector3(0, 0, d); t.localRotation = Quaternion.identity; t.localScale = new Vector3(d * 12f, d * 12f, 1f);
    }

    // the panel behind the model and the card, on a plane PanelDist ahead (seen from the eye it covers both with a margin)
    void UpdatePanel(Transform head, Vector3 fwd, Vector3 right, float k)
    {
        if (!panelGo || !panelGo.activeSelf) return;
        float rr = closeReach, persp = inspectDistance / Mathf.Max(0.1f, inspectDistance - 0.5f * rr);
        float halfH = 0.5f * card.sizeDelta.y * 0.00055f;
        float left = side + groupShift - rr * persp, rightEdge = 0.17f + groupShift + 0.5f * 520f * 0.00055f;
        float bottom = Mathf.Min(-0.12f - rr * persp, -0.10f - halfH), top = Mathf.Max(-0.12f + rr * persp, -0.10f + halfH);
        const float margin = 0.06f, soft = 0.09f;
        float s = PanelDist / inspectDistance;   // the same angle on the farther plane
        float w = (rightEdge - left + 2f * margin) * s + 2f * soft, h = (top - bottom + 2f * margin) * s + 2f * soft;
        Vector3 c = head.position + fwd * PanelDist + right * (0.5f * (left + rightEdge) * s) + Vector3.up * (0.5f * (top + bottom) * s);
        var t = panelGo.transform;
        t.position = Vector3.Lerp(k >= 1f ? c : t.position, c, k);
        t.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        t.localScale = new Vector3(w, h, 1f);
        panelMat.SetVector("_Size", new Vector4(w, h, 0.05f, soft));
    }

    // ---------------- showing it with a question (InterrogationManager.QuestionContext)
    string Context(InterrogationCharacter target, string question)
    {
        if (!Current || target == null) return null;
        Note(L($"<color=#731f14><b>[Shown] {Current.nameEn}</b></color>", $"<color=#731f14><b>【出示】{Current.nameZh}</b></color>"), $"Showed {Current.nameEn}");
        return $"[The player holds up {Current.modelNote} and shows it to you.] {question}";
    }

    // ---------------- accusation helpers
    public List<EvidenceItem> FoundItems()
    {
        var list = new List<EvidenceItem>();
        if (items != null) foreach (var it in items) if (it && it.Found) list.Add(it);
        return list;
    }

    public string NameOf(string id)
    {
        if (items != null) foreach (var it in items) if (it && it.id == id) return it.DisplayName;
        return id;
    }

    // ---------------- helpers
    static void Note(string rich, string plain)
    {
        var sb = InterrogationSidebar.Instance;
        if (sb) sb.AddNote(rich, plain);
        Debug.Log("[Evidence] " + plain);
    }

    static void Follow(RectTransform r, Transform head, float dist, float down, float side, bool now)
    {
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 target = head.position + fwd * dist + right * side + Vector3.up * down;
        r.position = now ? target : Vector3.Lerp(r.position, target, 1f - Mathf.Exp(-3f * Time.deltaTime));
        r.rotation = Quaternion.LookRotation(r.position - head.position, Vector3.up);
        r.localScale = Vector3.one * 0.0006f * dist;
    }

    static (GameObject, RectTransform, Text) Panel(string name, Font font, Vector2 size, int fontSize, Color bg, Color ink)
    {
        var go = new GameObject(name);
        var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace; cv.sortingOrder = 170;
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        var r = (RectTransform)go.transform; r.sizeDelta = size;
        var img = go.AddComponent<Image>(); img.color = bg; img.raycastTarget = false;
        var t = new GameObject("Text").AddComponent<Text>(); t.transform.SetParent(r, false);
        t.font = font; t.fontSize = fontSize; t.color = ink; t.alignment = TextAnchor.MiddleCenter; t.supportRichText = true; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.lineSpacing = 1.1f;
        var tr = t.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(22, 16); tr.offsetMax = new Vector2(-22, -16);
        return (go, r, t);
    }
}
