// Which AI model answers the suspects (created by CaseFilePanel when the scene starts).
//  - flat screen: a button next to the language button; click it, or press F4, to take the next model
//  - the choice is remembered (PlayerPrefs, OpenAiSettings); a model is only used when its key file is on this computer,
//    otherwise the first model with a key answers and a short note says so
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using WhoseStory;

public class ModelSwitch : MonoBehaviour
{
    OpenAiSettings settings; InputAction key;
    Text label, note; float noteUntil;

    void Start()
    {
        var client = FindFirstObjectByType<OpenAiClient>();
        settings = client ? client.settings : null;
        key = new InputAction("ModelSwitchKey", InputActionType.Button); key.AddBinding("<Keyboard>/f4"); key.Enable();
        if (settings == null) { enabled = false; return; }
        if (!UnityEngine.XR.XRSettings.isDeviceActive) BuildButton();
        OpenAiSettings.ModelChanged += Refresh;
        GameLanguage.Changed += Refresh;
        Refresh();
    }

    void OnDestroy() { OpenAiSettings.ModelChanged -= Refresh; GameLanguage.Changed -= Refresh; key?.Dispose(); }

    void Update()
    {
        if (note) note.enabled = Time.unscaledTime < noteUntil;
        if (!DesktopMode.Typing && key.WasPressedThisFrame()) Next();
    }

    void Next() { if (settings != null) { settings.CycleModel(); if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null); } }

    void BuildButton()
    {
        var cv = gameObject.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 300;
        var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        Font font = CaseFilePanel.UiFont();
        var r = new GameObject("ModelButton", typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(transform, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 1); r.anchoredPosition = new Vector2(-232, -20); r.sizeDelta = new Vector2(300, 54);
        var img = r.gameObject.AddComponent<Image>(); img.color = new Color(0.10f, 0.06f, 0.04f, 0.78f);
        var b = r.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener(Next);
        label = MakeText(r, font, 22, TextAnchor.MiddleCenter, new Color(0.98f, 0.94f, 0.85f));
        note = MakeText(r, font, 18, TextAnchor.UpperRight, new Color(1f, 0.85f, 0.55f));
        note.rectTransform.anchorMin = new Vector2(0, 0); note.rectTransform.anchorMax = new Vector2(1, 0); note.rectTransform.pivot = new Vector2(1, 1);
        note.rectTransform.anchoredPosition = new Vector2(0, -6); note.rectTransform.sizeDelta = new Vector2(0, 28);
        note.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
        note.horizontalOverflow = HorizontalWrapMode.Overflow;
    }

    static Text MakeText(Transform parent, Font font, int size, TextAnchor anchor, Color color)
    {
        var t = new GameObject("Text").AddComponent<Text>(); t.transform.SetParent(parent, false);
        t.font = font; t.fontSize = size; t.alignment = anchor; t.color = color; t.raycastTarget = false;
        var rt = t.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        return t;
    }

    void Refresh()
    {
        if (!label || settings == null) return;
        int i = settings.ChoiceIndex;
        string name = i >= 0 ? OpenAiSettings.Choices[i].label : settings.ActiveProvider.id + " " + settings.ActiveModel;
        label.text = GameLanguage.T($"AI: {name} ▸  F4", $"AI：{name} ▸  F4");
        if (settings.FallbackNote.Length > 0) { note.text = settings.FallbackNote; noteUntil = Time.unscaledTime + 6f; }
        else { note.text = ""; noteUntil = 0; }
    }
}
