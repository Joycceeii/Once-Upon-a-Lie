// Connects the WhoseStory interrogation (question -> OpenAI reply -> speech) to the Journey-to-the-West characters:
//  - tells (review 2026-12-07) fire mainly on lies and on key evidence: when a question is put while one of the suspect's
//    key pieces is held up (SuspectTells.keyEvidence), he reacts at once; a reply marked lied == true fires the tell when
//    it starts (with its first voice clip, or when the text-only answer arrives). Sensitive words in the question only
//    count when SuspectTells.keywordTells is on.
//  - when the suspect starts speaking the reply, the clip is handed to CharacterVoice so uLipSync moves the mouth
//  - asked again: a question close to an earlier one (or pressing) carries that earlier reply to the model, so it is not
//    repeated word for word (RepeatNote, through InterrogationManager.QuestionContext)
// Used by Assets/Scenes/Interrogation_Garden.unity (built by InterrogationGardenSetup). The original Interrogation.unity is untouched.
using UnityEngine;
using WhoseStory;

public class GardenInterrogationBridge : MonoBehaviour
{
    public InterrogationCharacter[] characters;

    void OnEnable() { InterrogationManager.QuestionPut += OnQuestion; InterrogationManager.AnswerGiven += OnAnswer; }

    // The accusation (AccusationController, auto-attached by the original game) now reads the garden case from
    // StreamingAssets/WhoseStory/wuzhuang_case.json through the AccusationCase component, so it is kept here.
    void OnDisable() { InterrogationManager.QuestionPut -= OnQuestion; InterrogationManager.AnswerGiven -= OnAnswer; }

    public void OnQuestion(InterrogationCharacter c, string question)
    {
        var tells = c ? c.GetComponent<SuspectTells>() : null;
        var shown = EvidenceManager.Instance ? EvidenceManager.Instance.Current : null;
        bool fired = tells && shown && tells.OnEvidenceShown(shown.id);
        if (tells && !fired && tells.keywordTells) fired = tells.OnPlayerQuestion(question);
        Debug.Log($"[GardenInterrogation] question to {c?.characterName}: \"{question}\"{(shown ? $" (showing {shown.id})" : "")} -> tell {(fired ? tells.LastMatch : "none")}");
    }

    // ---- asked again (review 2026-12-07): the model kept repeating its earlier reply word for word, although the prompts say
    // not to. When a question is the same as, or close to, an earlier one to the same suspect (or presses: "are you sure",
    // "确定"...), a short note with that earlier reply goes to the model with the question, asking for the same facts in new
    // words. The note goes through InterrogationManager.QuestionContext, after the evidence context (if a piece is shown).
    readonly System.Collections.Generic.Dictionary<InterrogationCharacter, System.Collections.Generic.List<(string q, string a)>> asked =
        new System.Collections.Generic.Dictionary<InterrogationCharacter, System.Collections.Generic.List<(string, string)>>();
    static readonly string[] Pressing = { "sure", "again", "really", "honest", "truth", "确定", "再问", "到底", "真的", "老实", "直说", "再说" };

    void Start()
    {
        var inner = InterrogationManager.QuestionContext;   // EvidenceManager's (set in its Awake)
        InterrogationManager.QuestionContext = (c, q) =>
        {
            string withEvidence = inner?.Invoke(c, q);
            return RepeatNote(c, q, string.IsNullOrEmpty(withEvidence) ? q : withEvidence);
        };
    }

    static string Norm(string s) => System.Text.RegularExpressions.Regex.Replace((s ?? "").ToLowerInvariant(), @"[\s\p{P}\p{S}]", "");
    static float Similar(string a, string b)
    {
        a = Norm(a); b = Norm(b);
        if (a.Length < 2 || b.Length < 2) return a == b ? 1 : 0;
        var x = new System.Collections.Generic.HashSet<string>(); var y = new System.Collections.Generic.HashSet<string>();
        for (int i = 0; i + 1 < a.Length; i++) x.Add(a.Substring(i, 2));
        for (int i = 0; i + 1 < b.Length; i++) y.Add(b.Substring(i, 2));
        int both = 0; foreach (var g in x) if (y.Contains(g)) both++;
        return both / (float)(x.Count + y.Count - both);
    }

    string RepeatNote(InterrogationCharacter c, string question, string toModel)
    {
        if (!c || !asked.TryGetValue(c, out var list) || list.Count == 0) return toModel;
        string earlier = null; float best = 0.5f;
        foreach (var (q, a) in list) { float s = Similar(q, question); if (s >= best) { best = s; earlier = a; } }
        string lower = question.ToLowerInvariant();
        if (earlier == null && System.Array.Exists(Pressing, w => lower.Contains(w))) earlier = list[list.Count - 1].a;
        if (string.IsNullOrEmpty(earlier)) return toModel;
        foreach (string f in c.alwaysTrueLines) if (!string.IsNullOrEmpty(f) && earlier.Contains(f)) return toModel;   // fixed lines stay word for word
        if (earlier.Contains("那夜没有这回事") || earlier.Contains("请问那夜的事")) return toModel;
        Debug.Log($"[GardenInterrogation] {c.characterName}: asked again, earlier reply passed on so it is not repeated");
        return toModel + "\n[Game note, not words of the player: you already answered this with \"" + earlier +
               "\". Answer again by your rule with the same facts, in different words and with your feeling; do not repeat that reply.]";
    }

    void OnAnswer(InterrogationCharacter c, string question, string reply, bool lied)
    {
        Debug.Log($"[GardenInterrogation] {c.characterName} answered (lied={lied}): {reply}");
        if (c && !string.IsNullOrWhiteSpace(reply) && reply != InterrogationCharacter.NoAnswerLine)
        {
            if (!asked.TryGetValue(c, out var list)) asked[c] = list = new System.Collections.Generic.List<(string, string)>();
            list.Add((question, reply));
        }
        // text only (no voice clip came): the lie tell fires when the answer is in
        if (lied && (!told.TryGetValue(c, out int r) || r != c.ReplyCount)) { told[c] = c.ReplyCount; c.GetComponent<SuspectTells>()?.OnLie(); }
    }

    // each reply clip is handed to the lip sync once (never replayed: replaying it at its end looped the line forever)
    readonly System.Collections.Generic.Dictionary<InterrogationCharacter, AudioClip> handed = new System.Collections.Generic.Dictionary<InterrogationCharacter, AudioClip>();

    readonly System.Collections.Generic.Dictionary<InterrogationCharacter, int> told = new System.Collections.Generic.Dictionary<InterrogationCharacter, int>();

    void Update()
    {
        if (characters == null) return;
        foreach (var c in characters)
        {
            if (!c) continue;
            var src = c.GetComponent<AudioSource>(); var voice = c.GetComponent<CharacterVoice>();
            if (!src || !voice || !src.isPlaying || !src.clip) continue;
            if (handed.TryGetValue(c, out var last) && last == src.clip) continue;
            // a new reply clip started on the suspect's AudioSource: drive the mouth from it, without restarting the sound
            handed[c] = src.clip;
            voice.Follow(src.clip);
            // a reply may come as several sentence clips: the tell fires once per reply, on its first clip
            if (c.LastLied && (!told.TryGetValue(c, out int r) || r != c.ReplyCount)) { told[c] = c.ReplyCount; c.GetComponent<SuspectTells>()?.OnLie(); }
        }
    }
}
