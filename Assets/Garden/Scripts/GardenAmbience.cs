// Courtyard ambience (owner 2026-12-07 "都改": ambient sound). Added to the scene by EvidenceSetup.
//  - wuzhuang_ambience.(ogg|mp3|wav) in StreamingAssets/WhoseStory: a 2D bed (birds, breeze in the bamboo, crickets), looped
//  - wuzhuang_water.(ogg|mp3|wav): a positional loop at the pond, louder as the player walks up to it
//  Each layer is silent when its file is not there. Both dip a little (not as far as the music) while someone speaks,
//  so the answers stay clear; M (BackgroundMusic's key) does not touch them.
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using WhoseStory;

public class GardenAmbience : MonoBehaviour
{
    public float bedVolume = 0.45f, waterVolume = 0.6f, duck = 0.4f;    // duck: share of the volume kept while someone talks (60 % quieter)
    public Vector3 pond = new Vector3(3.65f, 0.3f, -6.75f);
    public float waterNear = 2.5f, waterFar = 11f;
    AudioSource bed, water; float level = 0f;   // fades in (and stays silent under the opening film)

    System.Collections.IEnumerator Start()
    {
        yield return Load("wuzhuang_ambience", c =>
        {
            bed = gameObject.AddComponent<AudioSource>(); bed.spatialBlend = 0f;
            Setup(bed, c, bedVolume);
        });
        yield return Load("wuzhuang_water", c =>
        {
            var go = new GameObject("Pond water sound"); go.transform.SetParent(transform, false); go.transform.position = pond;
            water = go.AddComponent<AudioSource>(); water.spatialBlend = 1f;
            water.rolloffMode = AudioRolloffMode.Linear; water.minDistance = waterNear; water.maxDistance = waterFar;
            Setup(water, c, waterVolume);
        });
    }

    static void Setup(AudioSource s, AudioClip c, float v)
    {
        s.clip = c; s.loop = true; s.playOnAwake = false; s.volume = v; s.dopplerLevel = 0f;
        s.time = Random.Range(0f, Mathf.Max(0f, c.length - 1f));   // not every start sounds the same
        s.volume = 0f; s.Play();
        Debug.Log($"[Ambience] {c.name}: {c.length:F1} s loop");
    }

    System.Collections.IEnumerator Load(string name, System.Action<AudioClip> done)
    {
        string folder = Path.Combine(Application.streamingAssetsPath, "WhoseStory");
        foreach (var (ext, type) in new[] { (".ogg", AudioType.OGGVORBIS), (".mp3", AudioType.MPEG), (".wav", AudioType.WAV) })
        {
            string path = Path.Combine(folder, name + ext);
            if (!File.Exists(path)) continue;
            using (var req = UnityWebRequestMultimedia.GetAudioClip("file:///" + path.Replace("\\", "/"), type))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[Ambience] " + req.error); yield break; }
                var c = DownloadHandlerAudioClip.GetContent(req); c.name = name; done(c);
            }
            yield break;
        }
        Debug.Log($"[Ambience] no {name} file");
    }

    void Update()
    {
        if (!bed && !water) return;
        float target = IntroFilm.Playing ? 0f : BackgroundMusic.SomeoneTalking() ? duck : 1f;   // silent under the opening film; otherwise the same test as the music (voices, mic, narration)
        level = BackgroundMusic.Fade(level, target, target < level ? 0.35f : 1.2f);
        if (bed) bed.volume = bedVolume * level;
        if (water) water.volume = waterVolume * level;
    }
}
