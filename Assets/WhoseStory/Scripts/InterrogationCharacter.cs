using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace WhoseStory
{
    // 一个角色一份对话历史。系统提示词由三段拼成：
    // 共用的开头、这个角色自己的部分、共用的输出约定。
    [RequireComponent(typeof(AudioSource))]
    public class InterrogationCharacter : MonoBehaviour
    {
        [Header("身份")]
        public string characterName = "Snow White";

        [Tooltip("StreamingAssets/WhoseStory 下的文件名")]
        public string promptFileName = "snow_white.txt";

        [Tooltip("StreamingAssets/WhoseStory 下的共用开头；默认 preamble.txt（镜子案），五庄观后园用 wuzhuang_preamble.txt")]
        public string preambleFileName = "preamble.txt";
        [Tooltip("StreamingAssets/WhoseStory 下的输出格式说明；默认 output_contract.txt（镜子案），五庄观后园用 wuzhuang_output_contract.txt")]
        public string contractFileName = "output_contract.txt";
        [Tooltip("五庄观搜证：在共用开头后接 <preamble>_evidence.txt，在角色说明后接 <prompt>_evidence.txt（文件存在时）")]
        public bool useEvidence;
        [Tooltip("固定句：回复只由这些句子组成时一律算没说谎（模型偶尔把它们标成 lied=true）。镜子案留空。")]
        public string[] alwaysTrueLines = new string[0];

        [Tooltip("语音合成的音色")]
        public string voice = "shimmer";

        [Tooltip("播放语音时的音高（1 = 原声）。大于 1 更高，同时也会略快")]
        [Range(0.5f, 2f)] public float voicePitch = 1f;

        [Tooltip("填了就改用 ElevenLabs 的这个声音（在 ElevenLabs 网页上设计好后复制 voice id）；留空则用 OpenAI")]
        public string elevenLabsVoiceId = "";

        [Header("MiniMax（填了 voice id 就优先用 MiniMax 发声）")]
        [Tooltip("MiniMax 语音设计生成的 voice_id（Tools > Garden > Design MiniMax voices）；留空则不用 MiniMax")]
        public string minimaxVoiceId = "";
        [Range(0.5f, 2f)] public float minimaxSpeed = 1f;
        [Range(-12, 12)] public int minimaxPitch = 0;
        [Tooltip("happy / sad / angry / fearful / disgusted / surprised / calm；留空 = 模型自己判断")]
        public string minimaxEmotion = "";
        [Tooltip("撒谎那一句用的情绪（留空 = 同上）")]
        public string minimaxLyingEmotion = "";
        [Tooltip("MiniMax language_boost，例如 English / Chinese / auto")]
        public string minimaxLanguage = "English";

        [Tooltip("StreamingAssets/WhoseStory 下的语气说明文件；留空则按 prompt 文件名加 _voice 自动查找")]
        public string voiceFileName = "";

        [Header("表现")]
        public NoseGrower nose;

        [Header("延迟")]
        [Tooltip("边生成边说：回复的第一句一通过校验就开始配音（之后每句同样）。关掉 = 等整条回复生成并校验完才开口（与旧流程一样，但仍逐句并行配音）")]
        public bool speakWhileGenerating = true;

        AudioSource audioSource;
        readonly List<JObject> history = new();

        public bool IsBusy { get; private set; }
        /// <summary>the reply's voice is playing (also in the short gaps between its sentences)</summary>
        public bool IsSpeaking => audioSource.isPlaying || queuePlaying;
        /// <summary>counts the questions put to this suspect (one tell per reply, however many sentence clips it has)</summary>
        public int ReplyCount { get; private set; }

        bool queuePlaying;      // the sentence clips of the current reply are being played one after another
        int speakGeneration;    // StopSpeaking bumps it: queued sentences of the cut-off reply are not played
        public string LastReply { get; private set; } = "";
        public bool LastLied { get; private set; }

        // 语气说明分两段：平时怎么说，以及撒谎/否认那一句怎么说（用 [lying] 一行隔开）
        string voiceNormal = "";
        string voiceLying = "";

        void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            audioSource.pitch = voicePitch;
            history.Add(new JObject
            {
                ["role"] = "system",
                ["content"] = BuildSystemPrompt()
            });
            LoadVoiceInstructions();
            GameLanguage.Changed += OnLanguageChanged;
        }

        void OnDestroy() { GameLanguage.Changed -= OnLanguageChanged; }

        // the reply language lives in the system prompt: rebuild it (the earlier turns stay as they were)
        void OnLanguageChanged() { if (history.Count > 0) history[0]["content"] = BuildSystemPrompt(); }

        /// <summary>true when this case has per-language prompt files (<preamble>_lang_en.txt / _lang_zh.txt)</summary>
        bool HasLanguageFiles => File.Exists(LanguageFile(true));
        string LanguageFile(bool zh) => Path.Combine(Application.streamingAssetsPath, "WhoseStory",
            Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(preambleFileName) ? "preamble.txt" : preambleFileName) + (zh ? "_lang_zh.txt" : "_lang_en.txt"));
        string MiniMaxLanguage => HasLanguageFiles ? (GameLanguage.Chinese ? "Chinese" : "English") : minimaxLanguage;

        void LoadVoiceInstructions()
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "WhoseStory");
            string file = string.IsNullOrEmpty(voiceFileName)
                ? Path.GetFileNameWithoutExtension(promptFileName) + "_voice.txt"
                : voiceFileName;
            string path = Path.Combine(folder, file);
            if (!File.Exists(path))
            {
                return;
            }
            string text = File.ReadAllText(path).Replace("\r\n", "\n");
            int split = text.IndexOf("[lying]");
            if (split < 0)
            {
                voiceNormal = text.Trim();
                voiceLying = voiceNormal;
            }
            else
            {
                voiceNormal = text.Substring(0, split).Trim();
                voiceLying = (voiceNormal + "\n\n" + text.Substring(split + "[lying]".Length).Trim()).Trim();
            }
        }

        // letters and digits only, lower case: punctuation and spacing (also full-width) do not matter when comparing
        static string Bare(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s) if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        bool OnlyFixedLines(string text)
        {
            var fixedLines = new List<string>(alwaysTrueLines ?? new string[0]);
            if (fixedLines.Count == 0 || string.IsNullOrWhiteSpace(text)) return false;
            fixedLines.AddRange(languageFixedLines);   // the Chinese wordings of the same lines
            string rest = Bare(text);
            foreach (string line in fixedLines)
                if (!string.IsNullOrWhiteSpace(line)) rest = rest.Replace(Bare(line), "");
            return rest.Length == 0;   // nothing left besides the fixed lines
        }

        readonly List<string> languageFixedLines = new();

        // ---------- reply check (verifier) ----------
        // <prompt file>_check.txt (optional): "self:", "negation:", "deed:", "allow:" word lists; a sentence about the speaker that
        // names a true deed of his without a negation admits it, which his rule forbids. For every case with fixed lines:
        // a fixed line (or a sentence of one) inside a longer reply is not allowed either.
        string[] checkSelf, checkNeg, checkDeed, checkAllow;
        // "lied:" in <prompt>_check.txt: the lie mark comes from the speaker's rule instead of the model's flag
        //   self  = a reply is a lie exactly when a sentence mentions the speaker (a "self" word): Wukong, whose every sentence
        //           about himself is false and every sentence only about others / objects is true
        //   never = never a lie (Sha Wujing, who only tells the truth)
        string lieRule;
        readonly List<System.Text.RegularExpressions.Regex> leakPatterns = new();   // <preamble>_leaks.txt: sentences that give a rule away
        bool checkLoaded;

        void LoadCheck()
        {
            checkLoaded = true;
            string leaks = Path.Combine(Application.streamingAssetsPath, "WhoseStory",
                Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(preambleFileName) ? "preamble.txt" : preambleFileName) + "_leaks.txt");
            if (File.Exists(leaks))
                foreach (string l in File.ReadAllLines(leaks))
                    if (l.Trim().Length > 0 && !l.StartsWith("#"))
                        leakPatterns.Add(new System.Text.RegularExpressions.Regex(l.Trim(), System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            string path = Path.Combine(Application.streamingAssetsPath, "WhoseStory", Path.GetFileNameWithoutExtension(promptFileName) + "_check.txt");
            if (!File.Exists(path)) return;
            foreach (string raw in File.ReadAllLines(path))
            {
                if (raw.StartsWith("#")) continue;
                int c = raw.IndexOf(':'); if (c < 0) continue;
                string key = raw.Substring(0, c).Trim(), rest = raw.Substring(c + 1).Trim();
                // English phrases are written with spaces; keep "old monkey" / "went out" together
                var words = new List<string>();
                foreach (string w in System.Text.RegularExpressions.Regex.Split(rest, "\\s+"))
                {
                    if (w.Length == 0) continue;
                    if (words.Count > 0 && IsAscii(w) && IsAscii(words[words.Count - 1]) && (w == "monkey" || w == "out")) words[words.Count - 1] += " " + w;
                    else words.Add(w.ToLowerInvariant());
                }
                if (key == "self") checkSelf = words.ToArray();
                else if (key == "negation") checkNeg = words.ToArray();
                else if (key == "deed") checkDeed = words.ToArray();
                else if (key == "allow") checkAllow = words.ToArray();
                else if (key == "lied") lieRule = rest.Trim().ToLowerInvariant();
            }
        }

        static bool IsAscii(string s) { foreach (char ch in s) if (ch > 127) return false; return true; }

        // Chinese words match anywhere; English words match as whole words ("n't" matches as an ending)
        static bool Has(string sentence, string[] words)
        {
            if (words == null) return false;
            string low = sentence.ToLowerInvariant();
            foreach (string w in words)
            {
                if (!IsAscii(w)) { if (low.Contains(w)) return true; continue; }
                if (w.StartsWith("n'")) { if (low.Contains(w)) return true; continue; }
                if (System.Text.RegularExpressions.Regex.IsMatch(low, "\\b" + System.Text.RegularExpressions.Regex.Escape(w) + "\\b")) return true;
            }
            return false;
        }

        static List<string> Sentences(string text)
        {
            var list = new List<string>();
            foreach (string s in System.Text.RegularExpressions.Regex.Split(text ?? "", "(?<=[。！？!?\\.])"))
                if (Bare(s).Length > 0) list.Add(s.Trim());
            return list;
        }

        List<string> AllFixedLines()
        {
            var all = new List<string>();
            if (alwaysTrueLines != null) foreach (string l in alwaysTrueLines) if (!string.IsNullOrWhiteSpace(l)) all.Add(l);
            all.AddRange(languageFixedLines);
            return all;
        }

        // a sentence that is (part of) a fixed line
        bool IsLeak(string sentence)
        {
            if (!checkLoaded) LoadCheck();
            foreach (var r in leakPatterns) if (r.IsMatch(sentence)) return true;
            return false;
        }

        bool IsFixedPiece(string sentence)
        {
            string b = Bare(sentence);
            if (b.Length == 0) return false;
            foreach (string l in AllFixedLines())
                foreach (string piece in Sentences(l))
                {
                    string pb = Bare(piece);   // the same sentence, or a longer sentence with a whole fixed sentence inside it
                    if (pb == b || (pb.Length >= 6 && b.Contains(pb))) return true;
                }
            return false;
        }

        /// <summary>null when the reply keeps the rules the code can check; otherwise what is wrong (sent back to the model)</summary>
        public string CheckReply(string text)
        {
            if (!checkLoaded) LoadCheck();
            if (string.IsNullOrWhiteSpace(text)) return "the reply was empty";
            var sentences = Sentences(text);
            bool wholeFixed = false;
            foreach (string l in AllFixedLines()) if (Bare(l) == Bare(text)) wholeFixed = true;
            if (wholeFixed) return null;
            foreach (string s in sentences)
                if (IsFixedPiece(s))
                    return "the fixed line \"" + s + "\" was added to another answer; a fixed line is only ever said whole and alone";
            foreach (string s in sentences)
                if (IsLeak(s))
                    return "\"" + s + "\" gives your rule away; never talk about how you answer, whether you lie or what your rule is, just answer";
            if (checkSelf != null && checkDeed != null)
                foreach (string s in sentences)
                    if (Has(s, checkSelf) && Has(s, checkDeed) && !Has(s, checkNeg) && !Has(s, checkAllow))
                        return "\"" + s + "\" admits something you really did; every sentence about yourself must be false (deny it)";
            return null;
        }

        // "ask me about last night" and the like: the player found it nagging, so it is dropped from any longer reply
        static bool IsInvitation(string s)
        {
            string b = Bare(s);
            if (b.Contains("问我") && (b.Contains("昨夜") || b.Contains("昨晚") || b.Contains("那夜") || b.Contains("那晚"))) return true;
            if (b.StartsWith("请问") && b.Contains("那夜")) return true;
            return b.StartsWith("askmeabout") || b.StartsWith("askaboutthatnight") || b.StartsWith("askaboutlastnight");
        }

        /// <summary>drops invitations and fixed-line pieces from a reply that also says something else (keeps lied)</summary>
        public CharacterReply Tidy(CharacterReply r)
        {
            if (!checkLoaded) LoadCheck();
            if (r == null || string.IsNullOrWhiteSpace(r.Reply)) return r;
            foreach (string l in AllFixedLines()) if (Bare(l) == Bare(r.Reply)) return r;   // a whole fixed line stays
            var all = Sentences(r.Reply);
            var keep = new List<string>();
            foreach (string s in all) if (!IsInvitation(s) && !IsFixedPiece(s)) keep.Add(s);
            if (keep.Count == 0 || keep.Count == all.Count) return r;
            string text = string.Join(GameLanguage.Chinese ? "" : " ", keep);
            Debug.Log($"[WhoseStory] {characterName}: tidied \"{r.Reply}\" -> \"{text}\"");
            return new CharacterReply { Reply = text, Lied = r.Lied };
        }

        // after a failed regeneration: drop the fixed-line pieces if the rest is fine, otherwise the rule line
        CharacterReply Fallback(CharacterReply bad)
        {
            var keep = new List<string>();
            foreach (string s in Sentences(bad.Reply)) if (!IsFixedPiece(s) && !IsLeak(s)) keep.Add(s);
            string rest = string.Join(GameLanguage.Chinese ? "" : " ", keep);
            if (keep.Count > 0 && CheckReply(rest) == null) return new CharacterReply { Reply = rest, Lied = bad.Lied };
            string rule = GameLanguage.Chinese && languageFixedLines.Count > 0 ? languageFixedLines[0]
                        : (alwaysTrueLines != null && alwaysTrueLines.Length > 0 ? alwaysTrueLines[0] : bad.Reply);
            return new CharacterReply { Reply = rule, Lied = false };
        }

        string BuildSystemPrompt()
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "WhoseStory");
            string preamble = File.ReadAllText(Path.Combine(folder, string.IsNullOrEmpty(preambleFileName) ? "preamble.txt" : preambleFileName)).TrimEnd();
            string part = File.ReadAllText(Path.Combine(folder, promptFileName)).TrimEnd();
            string contract = File.ReadAllText(Path.Combine(folder, string.IsNullOrEmpty(contractFileName) ? "output_contract.txt" : contractFileName)).TrimEnd();
            if (preamble.Contains("{{LANGUAGE}}"))
            {
                // the reply-language rule comes from <preamble>_lang_en.txt or _lang_zh.txt; "#fixed:" lines there are the
                // fixed lines in that language (never lies), they are not sent to the model
                languageFixedLines.Clear();
                foreach (bool zh in new[] { false, true })
                    if (File.Exists(LanguageFile(zh)))
                        foreach (string l in File.ReadAllLines(LanguageFile(zh)))
                            if (l.StartsWith("#fixed:")) languageFixedLines.Add(l.Substring(7).Trim());
                string file = LanguageFile(GameLanguage.Chinese);
                if (!File.Exists(file)) file = LanguageFile(false);
                string rule = "";
                if (File.Exists(file))
                    foreach (string l in File.ReadAllLines(file)) if (!l.StartsWith("#")) rule += l + "\n";
                preamble = preamble.Replace("{{LANGUAGE}}", rule.Trim());
            }
            if (useEvidence)
            {
                string shared = Path.Combine(folder, Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(preambleFileName) ? "preamble.txt" : preambleFileName) + "_evidence.txt");
                string own = Path.Combine(folder, Path.GetFileNameWithoutExtension(promptFileName) + "_evidence.txt");
                if (File.Exists(shared)) preamble += "\n\n" + File.ReadAllText(shared).Replace("\r\n", "\n").TrimEnd();
                if (File.Exists(own)) part += "\n\n" + File.ReadAllText(own).Replace("\r\n", "\n").TrimEnd();
            }
            return preamble + "\n\n" + part + "\n\n" + contract;
        }

        /// <summary>shown (not spoken) when no answer came back: network error, timeout, no key</summary>
        public static string NoAnswerLine => GameLanguage.T("(He did not answer. Please ask again.)", "（他没有回答，请再问一次）");

        // runs a nested coroutine and catches its exceptions (OpenAiClient throws on any failed request)
        public static IEnumerator Guarded(IEnumerator inner, System.Action<string> onError)
        {
            while (true)
            {
                object current;
                try
                {
                    if (!inner.MoveNext()) yield break;
                    current = inner.Current;
                }
                catch (System.Exception e)
                {
                    onError(e.Message);
                    yield break;
                }
                yield return current;
            }
        }

        /// <summary>stop speaking now (another suspect was picked)</summary>
        public void StopSpeaking()
        {
            speakGeneration++; queuePlaying = false;
            if (audioSource.isPlaying) audioSource.Stop();
            var v = GetComponent<CharacterVoice>();   // lip sync (garden characters)
            if (v != null) v.Stop();
        }

        // ---------- one question: streamed reply, checked sentence by sentence, each sentence voiced as soon as it passes ----------
        //
        // The reply JSON comes as {"lied": ..., "reply": "..."} (lied first, see OpenAiClient.BuildSchema), so the lie mark (tone,
        // nose, tell) is known before the first word. Every finished sentence of "reply" goes through the same rules as before:
        //   - "ask me about last night" invitations and pieces of a fixed line are held back; when a real sentence is spoken they are
        //     dropped (what Tidy did), when the reply turns out to be nothing else the whole reply goes the old way (below)
        //   - a sentence that gives a rule away or admits a true deed (CheckReply) is never spoken:
        //       * nothing spoken yet  -> the stream is read to the end and the old path runs unchanged: Tidy, CheckReply,
        //                                one regeneration with the problem named, Fallback, fixed-line lied correction
        //       * something spoken    -> the reply is cut before that sentence (the spoken part already passed every check);
        //                                no regeneration, since the spoken sentences cannot be taken back
        // Sentences that arrive together (a server that does not stream, a fast burst) are checked together before any is spoken,
        // so a non-streamed reply behaves exactly like before.

        class VoiceLine
        {
            public string text;
            public AudioClip clip;
            public bool done;
            public float sent = -1, responded = -1, ready = -1;
        }

        // what the stream has shown so far
        class LiveReply
        {
            public bool liedKnown, lied;
            public int consumed;                                  // finished pieces of the reply already looked at
            public readonly List<string> spoken = new();          // accepted, sent to the voice
            public readonly List<string> held = new();            // invitations / fixed-line pieces waiting for the end
            public readonly List<string> dropped = new();         // held pieces dropped because a real sentence was spoken
            public bool deferred;                                 // a rule was broken before anything was spoken: old path at the end
            public string cutProblem, cutSentence;                // a rule was broken after something was spoken: reply cut there
            public bool Stopped => deferred || cutProblem != null;
        }

        class TurnTimes
        {
            public float release = -1, sttDone = -1, ask, firstToken = -1, firstSentence = -1, llmDone = -1, regenStart = -1, regenDone = -1, firstPlay = -1;
            public VoiceLine first;
        }

        static float Now => Time.realtimeSinceStartup;

        // pieces of a reply, split after 。！？!?. like Sentences(); "9.30" / "..." stay whole (a "." followed by a non-space)
        static List<string> Pieces(string text)
        {
            var list = new List<string>();
            foreach (string p in System.Text.RegularExpressions.Regex.Split(text ?? "", "(?<=[。！？!?\\.])"))
            {
                string rest = p;
                // a closing quote / bracket right after the stop belongs to the sentence before
                while (list.Count > 0 && rest.Length > 0 && "\"”’'」』）)".IndexOf(rest[0]) >= 0) { list[list.Count - 1] += rest[0]; rest = rest.Substring(1); }
                if (rest.Length == 0) continue;
                if (list.Count > 0 && list[list.Count - 1].EndsWith(".") && !char.IsWhiteSpace(rest[0])) list[list.Count - 1] += rest;
                else list.Add(rest);
            }
            return list;
        }

        // reads {"lied": .., "reply": ".."} while it is still being written: lied (when there), the reply text so far, and whether it is closed
        static void PeekReply(string content, out bool? lied, out string reply, out bool closed)
        {
            lied = null; reply = null; closed = false;
            content = System.Text.RegularExpressions.Regex.Replace(content ?? "", "<think>[\\s\\S]*?</think>", "");
            if (content.Contains("<think>")) return;   // still thinking
            var m = System.Text.RegularExpressions.Regex.Match(content, "\"reply\"\\s*:\\s*\"");
            string outside = content;
            if (m.Success)
            {
                var sb = new System.Text.StringBuilder();
                int i = m.Index + m.Length;
                while (i < content.Length)
                {
                    char c = content[i];
                    if (c == '"') { closed = true; i++; break; }
                    if (c == '\\')
                    {
                        if (i + 1 >= content.Length) break;   // the escape is cut off: wait for the rest
                        char e = content[i + 1];
                        if (e == 'u')
                        {
                            if (i + 6 > content.Length) break;
                            if (int.TryParse(content.Substring(i + 2, 4), System.Globalization.NumberStyles.HexNumber, null, out int code)) sb.Append((char)code);
                            i += 6; continue;
                        }
                        sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
                        i += 2; continue;
                    }
                    sb.Append(c); i++;
                }
                reply = sb.ToString();
                outside = content.Substring(0, m.Index) + (closed ? content.Substring(i) : "");
            }
            var l = System.Text.RegularExpressions.Regex.Match(outside, "\"lied\"\\s*:\\s*(true|false)");
            if (l.Success) lied = l.Groups[1].Value == "true";
        }

        /// <summary>the sentence-level part of CheckReply (rule given away, true deed admitted); null when fine</summary>
        bool HasLieRule { get { if (!checkLoaded) LoadCheck(); return lieRule == "never" || (lieRule == "self" && checkSelf != null); } }

        /// <summary>by the speaker's rule: does this text (one or more sentences) contain a lie? Fixed lines never do</summary>
        bool RuleLies(string text)
        {
            if (lieRule != "self" || checkSelf == null || OnlyFixedLines(text)) return false;
            foreach (string s in Sentences(text)) if (!IsFixedPiece(s) && Has(s, checkSelf)) return true;
            return false;
        }

        string CheckSentence(string s)
        {
            if (!checkLoaded) LoadCheck();
            if (IsLeak(s)) return "\"" + s + "\" gives your rule away; never talk about how you answer, whether you lie or what your rule is, just answer";
            if (checkSelf != null && checkDeed != null && Has(s, checkSelf) && Has(s, checkDeed) && !Has(s, checkNeg) && !Has(s, checkAllow))
                return "\"" + s + "\" admits something you really did; every sentence about yourself must be false (deny it)";
            return null;
        }

        // sentences back into one text: a space after an English sentence, none after a Chinese one
        static string JoinSentences(IEnumerable<string> parts)
        {
            var sb = new System.Text.StringBuilder();
            foreach (string p in parts)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (sb.Length > 0 && sb[sb.Length - 1] < 128 && !char.IsWhiteSpace(sb[sb.Length - 1])) sb.Append(' ');
                sb.Append(p);
            }
            return sb.ToString();
        }

        // looks at the finished sentences that arrived since the last call; returns the voice lines to start now
        List<string> Feed(LiveReply live, string content, bool final)
        {
            var start = new List<string>();
            if (live.Stopped) return start;
            PeekReply(content, out bool? lied, out string reply, out bool closed);
            if (lied.HasValue && !live.liedKnown) { live.liedKnown = true; live.lied = lied.Value; }
            if (reply == null) { if (final) live.deferred = live.spoken.Count == 0; return start; }
            if (!live.liedKnown) { if (final) live.deferred = live.spoken.Count == 0; return start; }   // the tone needs the lie mark first
            var pieces = Pieces(reply);
            int complete = closed || final ? pieces.Count : pieces.Count - 1;
            var batch = new List<string>();
            var batchDropped = new List<string>();
            for (; live.consumed < complete; live.consumed++)
            {
                var parts = Sentences(pieces[live.consumed]);
                var accepted = new List<string>();
                foreach (string sub in parts)
                {
                    if (IsInvitation(sub) || IsFixedPiece(sub)) { live.held.Add(sub); continue; }
                    string problem = CheckSentence(sub);
                    if (problem != null)
                    {
                        if (live.spoken.Count == 0) live.deferred = true;
                        else { live.cutProblem = problem; live.cutSentence = sub; }
                        return start;   // nothing of this batch is spoken
                    }
                    batchDropped.AddRange(live.held); live.held.Clear();   // a real sentence: the held pieces are dropped
                    accepted.Add(sub);
                }
                if (accepted.Count == 0) continue;
                batch.Add(accepted.Count == parts.Count ? pieces[live.consumed].Trim() : JoinSentences(accepted));
            }
            live.dropped.AddRange(batchDropped);
            live.spoken.AddRange(batch);
            start.AddRange(batch);
            return start;
        }

        IEnumerator Synthesize(OpenAiClient client, VoiceLine line, bool lied)
        {
            line.sent = Now;
            AudioClip clip = null;
            string speechError = null;
            System.Action responded = () => line.responded = Now;
            string tone = lied ? voiceLying : voiceNormal;
            if (!string.IsNullOrEmpty(minimaxVoiceId))
            {
                string emotion = lied && !string.IsNullOrEmpty(minimaxLyingEmotion) ? minimaxLyingEmotion : minimaxEmotion;
                yield return Guarded(client.SpeakMiniMax(line.text, minimaxVoiceId, minimaxSpeed, minimaxPitch, emotion, MiniMaxLanguage, c => clip = c, responded), e => speechError = e);
            }
            else if (!string.IsNullOrEmpty(elevenLabsVoiceId))
            {
                yield return Guarded(client.SpeakElevenLabs(line.text, elevenLabsVoiceId, c => clip = c, responded), e => speechError = e);
            }
            else
            {
                yield return Guarded(client.Speak(line.text, voice, tone, c => clip = c, responded), e => speechError = e);
            }
            // speech: a failure only costs the voice of this sentence, the answer still shows in the notes
            if (speechError != null) Debug.LogWarning($"[WhoseStory] {characterName}: speech failed, text only ({speechError})");
            line.clip = clip; line.ready = Now; line.done = true;
        }

        // plays the sentence clips in order, each as soon as it is ready and the one before has ended
        IEnumerator PlayLines(List<VoiceLine> lines, System.Func<bool> moreComing, int gen, TurnTimes times, System.Action finished)
        {
            int i = 0;
            while (gen == speakGeneration)
            {
                if (i >= lines.Count) { if (!moreComing()) break; yield return null; continue; }
                var line = lines[i];
                float giveUp = Now + 2 * OpenAiClient.RequestTimeout + 5;   // never wait forever for one sentence
                while (!line.done && gen == speakGeneration && Now < giveUp) yield return null;
                if (gen != speakGeneration) break;
                i++;
                if (line.clip == null) continue;
                audioSource.loop = false;
                audioSource.clip = line.clip;
                audioSource.Play();
                queuePlaying = true;
                if (times.firstPlay < 0) times.firstPlay = Now;
                // never longer than the clip itself (plus a little): a restarted or stuck source cannot hold the game
                float until = Now + line.clip.length + 1.5f;
                while (audioSource.isPlaying && gen == speakGeneration && Now < until) yield return null;
                if (gen == speakGeneration && audioSource.isPlaying) { Debug.LogWarning($"[WhoseStory] {characterName}: voice still playing after the clip length, stopped"); StopSpeaking(); break; }
            }
            if (gen == speakGeneration) queuePlaying = false;
            finished();
        }

        public IEnumerator Ask(OpenAiClient client, string question)
        {
            // whatever happens below (errors, timeouts, no key), the suspect is free again at the end
            IsBusy = true;
            ReplyCount++;
            var times = new TurnTimes { ask = Now };
            if (OpenAiClient.LastTranscribeDone > 0 && OpenAiClient.LastTranscribeStart > 0)
            {
                // the spoken question this turn came from (typed questions have none)
                times.release = OpenAiClient.LastTranscribeStart; times.sttDone = OpenAiClient.LastTranscribeDone;
                OpenAiClient.LastTranscribeStart = OpenAiClient.LastTranscribeDone = -1;
            }
            history.Add(new JObject { ["role"] = "user", ["content"] = question });

            int gen = ++speakGeneration;
            var lines = new List<VoiceLine>();
            bool generating = true, playing = false, announced = false, lieAnnounced = false;
            var live = new LiveReply();
            bool rule = HasLieRule;
            bool ruleLied = false;   // with a rule: has a spoken sentence been a lie so far
            if (rule) { live.liedKnown = true; live.lied = false; }   // no need to wait for the model's flag
            string cacheKey = "whosestory-" + Path.GetFileNameWithoutExtension(promptFileName);

            void Announce(bool lied)
            {
                // before the sound: the bridge's tell and the nose read LastLied when a clip starts. With a lie rule the
                // first lying sentence may come after true ones: the nose / tell then react on that sentence.
                if (!announced) { announced = true; LastLied = lied; }
                if (lied && !lieAnnounced) { lieAnnounced = true; LastLied = true; if (nose != null) nose.OnLie(); }
            }

            // each sentence with its lie mark: the model's flag for the whole reply, or (rule) lying from the first lying sentence on
            void Say(List<string> texts, bool modelLied)
            {
                foreach (string text in texts)
                {
                    if (rule) ruleLied |= RuleLies(text);
                    StartLines(new List<string> { text }, rule ? ruleLied : modelLied);
                }
            }

            void StartLines(List<string> texts, bool lied)
            {
                if (texts.Count == 0) return;
                Announce(lied);
                if (times.firstSentence < 0) times.firstSentence = Now;
                if (gen != speakGeneration) return;   // cut off (another suspect was picked): no voice for the rest
                foreach (string text in texts)
                {
                    var line = new VoiceLine { text = text };
                    if (times.first == null) times.first = line;
                    lines.Add(line);
                    StartCoroutine(Synthesize(client, line, lied));
                }
                if (!playing)
                {
                    playing = true;
                    StartCoroutine(PlayLines(lines, () => generating, gen, times, () => playing = false));
                }
            }

            string error = null;
            string content = null;
            System.Action<string> onContent = c =>
            {
                if (times.firstToken < 0) times.firstToken = Now;
                if (speakWhileGenerating) Say(Feed(live, c, false), live.lied);
            };
            yield return Guarded(client.ChatStream(history, onContent, c => content = c, cacheKey), e => error = e);
            times.llmDone = Now;
            var usage = client.LastUsage;

            CharacterReply reply = null;
            string mode;
            if (content != null && speakWhileGenerating) Say(Feed(live, content, true), live.lied);
            bool? modelLied = null;
            if (content != null) { PeekReply(content, out modelLied, out _, out _); }

            if (live.spoken.Count > 0)
            {
                // spoken while it was generated: the reply is what was said
                mode = live.cutProblem != null ? "streamed-cut" : "streamed";
                reply = new CharacterReply { Reply = JoinSentences(live.spoken), Lied = rule ? ruleLied : live.lied };
                if (live.dropped.Count > 0 || live.held.Count > 0)
                    Debug.Log($"[WhoseStory] {characterName}: tidied, dropped \"{string.Join(" ", live.dropped)}{(live.held.Count > 0 ? " " + string.Join(" ", live.held) : "")}\"");
                if (live.cutProblem != null)
                    Debug.Log($"[WhoseStory] {characterName}: reply cut before a sentence that breaks the rules ({live.cutProblem}); said: {reply.Reply}");
                if (error != null) Debug.LogWarning($"[WhoseStory] {characterName}: reply broke off ({error}); keeping what was said");
            }
            else
            {
                // nothing said yet: the whole reply, the old way
                mode = "full";
                if (content != null)
                {
                    try { reply = OpenAiClient.ParseReply(content); }
                    catch (System.Exception e) { error = "unreadable reply: " + e.Message; }
                }

                // tidy first (drop "ask me about last night" and fixed-line pieces stuck onto a real answer, no extra call),
                // then the code-side check of the speaker's rule: one regeneration with the problem named, then a safe fallback
                if (reply != null) reply = Tidy(reply);
                string problem = reply != null ? CheckReply(reply.Reply) : null;
                if (problem != null)
                {
                    mode = "regenerated";
                    Debug.Log($"[WhoseStory] {characterName}: reply rejected ({problem}): {reply.Reply}");
                    var retry = new List<JObject>(history)
                    {
                        new JObject
                        {
                            ["role"] = "system",
                            ["content"] = "Your draft reply was: " + reply.Reply + "\nIt breaks the rules: " + problem +
                                          "\nReply to the same question again, correctly, in the same language."
                        }
                    };
                    CharacterReply second = null;
                    times.regenStart = Now;
                    yield return Guarded(client.Chat(retry, r => second = r, cacheKey), e => Debug.LogWarning($"[WhoseStory] {characterName}: regeneration failed: {e}"));
                    times.regenDone = Now;
                    if (second != null) second = Tidy(second);
                    if (second != null && CheckReply(second.Reply) == null) reply = second;
                    else { reply = Fallback(reply); mode = "fallback"; }
                    Debug.Log($"[WhoseStory] {characterName}: used instead: {reply.Reply} (lied={reply.Lied})");
                }

                if (reply != null && reply.Lied && OnlyFixedLines(reply.Reply))
                {
                    Debug.Log($"[WhoseStory] {characterName}: fixed line marked as a lie by the model; corrected to lied=false");
                    reply.Lied = false;
                }
                if (reply != null && rule) reply.Lied = RuleLies(reply.Reply);
                if (reply != null && !string.IsNullOrWhiteSpace(reply.Reply))
                {
                    var texts = new List<string>();
                    foreach (string p in Pieces(reply.Reply)) if (Bare(p).Length > 0) texts.Add(p.Trim());
                    Say(texts, reply.Lied);
                }
            }
            generating = false;

            if (reply == null || string.IsNullOrWhiteSpace(reply.Reply))
            {
                // no answer: drop the question from the history (the next turn starts clean) and say so in the notes
                history.RemoveAt(history.Count - 1);
                LastReply = NoAnswerLine; LastLied = false;
                Debug.LogWarning($"[WhoseStory] {characterName}: no answer ({error ?? "empty reply"})");
                IsBusy = false;
                yield break;
            }

            // 原样回填，下一轮模型看到的历史与它自己产出的一致（与 schema 同序：lied 在前）
            history.Add(new JObject
            {
                ["role"] = "assistant",
                ["content"] = new JObject
                {
                    ["lied"] = reply.Lied,
                    ["reply"] = reply.Reply
                }.ToString(Newtonsoft.Json.Formatting.None)
            });

            LastReply = reply.Reply;
            LastLied = reply.Lied;
            if (rule && modelLied.HasValue && modelLied.Value != reply.Lied)
                Debug.Log($"[WhoseStory] {characterName}: model marked lied={modelLied.Value}; by the rule ({lieRule}) it is lied={reply.Lied}");
            Debug.Log($"[WhoseStory] {characterName} | lied={reply.Lied} | {reply.Reply}");

            while (playing) yield return null;

            var t = Timings(times, mode, lines.Count, usage);
            if (modelLied.HasValue) t["model_lied"] = modelLied.Value;
            if (rule) t["lied_rule"] = lieRule;
            Debug.Log($"[WhoseStory] {characterName} timings: {t.ToString(Newtonsoft.Json.Formatting.None)}");
            try { TranscriptLogger.Instance?.Write(characterName, question, reply.Reply, reply.Lied, times.llmDone - times.ask, t); }
            catch (System.Exception e) { Debug.LogWarning("[WhoseStory] transcript: " + e.Message); }

            IsBusy = false;
        }

        // per-stage milliseconds of one turn; "release" is the trigger release (= transcription sent), "ask" the question sent to the model
        static JObject Timings(TurnTimes x, string mode, int sentences, JObject usage)
        {
            JToken Ms(float from, float to) => from >= 0 && to >= 0 ? (JToken)Mathf.RoundToInt((to - from) * 1000f) : JValue.CreateNull();
            float origin = x.release >= 0 ? x.release : x.ask;
            var o = new JObject
            {
                ["mode"] = mode,
                ["sentences"] = sentences,
                ["stt_ms"] = Ms(x.release, x.sttDone),                       // release -> transcription back
                ["stt_to_ask_ms"] = Ms(x.sttDone, x.ask),                    // review / correction of the heard question
                ["llm_first_token_ms"] = Ms(x.ask, x.firstToken),
                ["llm_first_sentence_ms"] = Ms(x.ask, x.firstSentence),      // first sentence sent to the voice
                ["llm_done_ms"] = Ms(x.ask, x.llmDone),
                ["regen_ms"] = Ms(x.regenStart, x.regenDone),
                ["tts_first_response_ms"] = Ms(x.ask, x.first != null ? x.first.responded : -1),   // first sentence's audio received
                ["tts_first_request_ms"] = Ms(x.first != null ? x.first.sent : -1, x.first != null ? x.first.responded : -1),
                ["tts_first_ready_ms"] = Ms(x.ask, x.first != null ? x.first.ready : -1),        // decoded, playable
                ["playback_start_ms"] = Ms(x.ask, x.firstPlay),
                ["total_ms"] = Ms(origin, x.firstPlay),                      // release (or question) -> first sound
                ["from_release"] = x.release >= 0
            };
            var cached = usage?["prompt_tokens_details"]?["cached_tokens"];
            if (usage?["prompt_tokens"] != null) o["prompt_tokens"] = usage["prompt_tokens"];
            if (cached != null) o["cached_tokens"] = cached;
            return o;
        }
    }
}
