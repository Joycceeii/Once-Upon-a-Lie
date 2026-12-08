// Global English / 中文 switch for the garden case (created by CaseFilePanel when the scene starts).
//  - flat screen: a "中文 | EN" button in the top-right corner (mouse click), the current language is highlighted
//  - keyboard: C or F2 (ignored while the question box is open);  headset: right controller B (not during the accusation,
//    where B means "back")
//  - the choice is remembered (GameLanguage, PlayerPrefs)
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using WhoseStory;

public class LanguageSwitch : MonoBehaviour
{
    InputAction keys, padB;
    Image zhBg, enBg; Text zhText, enText;

    void Start()
    {
        keys = new InputAction("LanguageKeys", InputActionType.Button);
        keys.AddBinding("<Keyboard>/c"); keys.AddBinding("<Keyboard>/f2"); keys.Enable();
        padB = new InputAction("LanguagePadB", InputActionType.Button);
        padB.AddBinding("<XRController>{RightHand}/secondaryButton"); padB.Enable();
        if (!UnityEngine.XR.XRSettings.isDeviceActive) BuildButton();
        GameLanguage.Changed += Refresh;
        Refresh();
    }

    void OnDestroy() { GameLanguage.Changed -= Refresh; keys?.Dispose(); padB?.Dispose(); }

    void Update()
    {
        if (DesktopMode.Typing) return;   // C is a letter in the question box
        if (keys.WasPressedThisFrame() || (!AccusationController.Active && !EvidenceManager.BlocksFaceButtons && padB.WasPressedThisFrame())) GameLanguage.Toggle();
    }

    void BuildButton()
    {
        if (FindFirstObjectByType<EventSystem>() == null)
        { var es = new GameObject("EventSystem"); es.AddComponent<EventSystem>(); es.AddComponent<InputSystemUIInputModule>(); }
        var cv = gameObject.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 300;   // above the case file
        var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        Font font = CaseFilePanel.UiFont();

        var frame = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>(); frame.SetParent(transform, false);
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(1, 1); frame.anchoredPosition = new Vector2(-24, -20); frame.sizeDelta = new Vector2(196, 54);
        frame.gameObject.AddComponent<Image>().color = new Color32(0x73, 0x1f, 0x14, 0xff);
        var btn = frame.gameObject.AddComponent<Button>(); btn.targetGraphic = frame.GetComponent<Image>();
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        // deselect right away: a selected button would also fire on Space / Enter (the talk and close keys)
        btn.onClick.AddListener(() => { GameLanguage.Toggle(); if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null); });
        (zhBg, zhText) = Half(frame, font, "中文", 0f);
        (enBg, enText) = Half(frame, font, "EN", 0.5f);
    }

    static (Image, Text) Half(RectTransform frame, Font font, string label, float x)
    {
        var r = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(frame, false);
        r.anchorMin = new Vector2(x, 0); r.anchorMax = new Vector2(x + 0.5f, 1); r.offsetMin = new Vector2(x == 0 ? 4 : 2, 4); r.offsetMax = new Vector2(x == 0 ? -2 : -4, -4);
        var img = r.gameObject.AddComponent<Image>(); img.raycastTarget = false;
        var t = new GameObject("Text").AddComponent<Text>(); t.transform.SetParent(r, false);
        t.font = font; t.fontSize = 24; t.alignment = TextAnchor.MiddleCenter; t.text = label; t.raycastTarget = false;
        var tr = t.rectTransform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        return (img, t);
    }

    void Refresh()
    {
        if (!zhBg) return;
        bool zh = GameLanguage.Chinese;
        Color on = new Color(0.96f, 0.92f, 0.82f), off = new Color(0.45f, 0.12f, 0.08f, 0f);
        zhBg.color = zh ? on : off; enBg.color = zh ? off : on;
        zhText.color = zh ? new Color(0.45f, 0.12f, 0.08f) : new Color(1f, 0.93f, 0.85f, 0.75f);
        enText.color = zh ? new Color(1f, 0.93f, 0.85f, 0.75f) : new Color(0.45f, 0.12f, 0.08f);
        zhText.fontStyle = zh ? FontStyle.Bold : FontStyle.Normal; enText.fontStyle = zh ? FontStyle.Normal : FontStyle.Bold;
    }
}
