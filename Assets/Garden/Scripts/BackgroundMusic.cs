// Background music for the garden (created by CaseFilePanel when the scene starts).
//  - plays StreamingAssets/WhoseStory/wuzhuang_music.ogg (or .mp3 / .wav) in a loop; silent when the file is not there
//  - gets quieter while someone speaks, while the player talks, and while the case file narration or another voice-over
//    (Narrating, e.g. Master Zhenyuan's closing line) plays: ducked to duckShare of its volume (review 2026-12-07:
//    50-70 % quieter), with a smooth fade down (duckFade s) and back up (releaseFade s)
//  - silent while the opening film (IntroFilm) plays
//  - M turns it on / off (remembered); ignored while the question box is open
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using WhoseStory;

public class BackgroundMusic : MonoBehaviour
{
    public float volume = 0.32f;
    [Tooltip("share of the volume kept while someone talks (0.35 = 65 % quieter)")]
    [Range(0.3f, 0.5f)] public float duckShare = 0.35f;
    public float duckFade = 0.35f, releaseFade = 1.2f;
    /// <summary>set by other voice-overs (ending line, ...) while they play: music and ambience duck as for a suspect</summary>
    public static int Narrating;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() { Narrating = 0; }
    float level;
    const string PrefKey = "WhoseStory.Music";
    AudioSource src; bool on = true; InputAction key;

    System.Collections.IEnumerator Start()
    {
        on = PlayerPrefs.GetInt(PrefKey, 1) == 1;
        key = new InputAction("MusicKey", InputActionType.Button); key.AddBinding("<Keyboard>/m"); key.Enable();
        string folder = Path.Combine(Application.streamingAssetsPath, "WhoseStory");
        foreach (var (ext, type) in new[] { (".ogg", AudioType.OGGVORBIS), (".mp3", AudioType.MPEG), (".wav", AudioType.WAV) })
        {
            string path = Path.Combine(folder, "wuzhuang_music" + ext);
            if (!File.Exists(path)) continue;
            using (var req = UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace("\\", "/"), type))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[Music] " + req.error); yield break; }
                src = gameObject.AddComponent<AudioSource>(); src.spatialBlend = 0f; src.loop = true; src.volume = 0f;
                src.clip = DownloadHandlerAudioClip.GetContent(req); src.Play();
                Debug.Log($"[Music] playing {Path.GetFileName(path)}, {src.clip.length:F1} s loop");
            }
            yield break;
        }
        Debug.Log("[Music] no music file (StreamingAssets/WhoseStory/wuzhuang_music.ogg/.mp3/.wav)");
    }

    void OnDestroy() { key?.Dispose(); }

    void Update()
    {
        if (!src) return;
        if (!DesktopMode.Typing && key.WasPressedThisFrame())
        {
            on = !on; PlayerPrefs.SetInt(PrefKey, on ? 1 : 0); PlayerPrefs.Save();
            Debug.Log($"[Music] {(on ? "on" : "off")}");
        }
        float target = !on || IntroFilm.Playing ? 0f : SomeoneTalking() ? volume * duckShare : volume;
        level = Fade(level, target, target < level ? duckFade : releaseFade);
        src.volume = level;
    }

    /// <summary>smooth exponential fade towards target; 'seconds' is roughly the time to get 95 % of the way</summary>
    public static float Fade(float from, float to, float seconds) =>
        Mathf.Lerp(from, to, 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime / Mathf.Max(0.01f, seconds)));

    public static bool SomeoneTalking()
    {
        if (CaseFilePanel.IsOpen || Narrating > 0) return true;   // the case file narration, other voice-overs
        foreach (var m in FindObjectsByType<InterrogationManager>(FindObjectsSortMode.None))
        {
            if (m.microphone != null && m.microphone.IsRecording) return true;
            if (m.characters != null) foreach (var c in m.characters) if (c && c.IsSpeaking) return true;
        }
        return false;
    }
}
