using System.IO;
using UnityEngine;

namespace WhoseStory
{
    [CreateAssetMenu(fileName = "OpenAiSettings", menuName = "Whose Story/OpenAI Settings")]
    public class OpenAiSettings : ScriptableObject
    {
        [Header("模型")]
        public string chatModel = "gpt-4o-mini-2024-07-18";
        public string transcribeModel = "gpt-4o-mini-transcribe";
        public string speechModel = "gpt-4o-mini-tts";

        [Header("生成参数")]
        [Range(0f, 2f)] public float temperature = 0.7f;
        public int maxTokens = 400;
        [Tooltip("less word-for-word repetition (gpt-4o / gpt-4.1 family; reasoning models ignore it)")]
        [Range(0f, 2f)] public float frequencyPenalty = 0.4f;
        [Range(0f, 2f)] public float presencePenalty = 0.3f;
        [Tooltip("reasoning models (gpt-5 family, o-series): reasoning_effort. \"none\" = fastest (gpt-5.1 and later; gpt-5 / 5-mini get \"minimal\", o-series \"low\" instead)")]
        public string reasoningEffort = "none";

        /// <summary>reasoningEffort, mapped to the lowest value the active model accepts when it does not know "none" / "minimal"</summary>
        public string EffectiveReasoningEffort
        {
            get
            {
                string e = string.IsNullOrEmpty(reasoningEffort) ? "none" : reasoningEffort, m = ActiveModel;
                bool gpt5Original = m == "gpt-5" || m.StartsWith("gpt-5-");   // gpt-5, gpt-5-mini, gpt-5-nano: minimal, no none
                bool oSeries = m.StartsWith("o1") || m.StartsWith("o3") || m.StartsWith("o4");
                if (oSeries && (e == "none" || e == "minimal")) return "low";
                if (gpt5Original && e == "none") return "minimal";
                if (!gpt5Original && e == "minimal") return "none";   // gpt-5.1+ dropped minimal
                return e;
            }
        }

        /// <summary>gpt-5 family and o-series take reasoning_effort and max_completion_tokens instead of temperature / penalties</summary>
        public bool IsReasoningModel { get { string m = ActiveModel; return ActiveProvider.id == "openai" && (m.StartsWith("gpt-5") || m.StartsWith("o1") || m.StartsWith("o3") || m.StartsWith("o4")); } }

        // ---------- which company answers the suspects' questions ----------
        // Default: OpenAI with chatModel. A one-line file chat_model.txt ("deepseek deepseek-chat", "claude claude-sonnet-4-5", ...)
        // in <game folder>/keys/ or %USERPROFILE%/WhoseStoryKeys/ switches it; a company is only used when its key file exists.
        // Speech recognition and voices are unchanged (OpenAI / MiniMax).
        public class Provider
        {
            public string id, chatUrl, defaultModel; public string[] keyFiles; public bool jsonSchema, anthropic;
        }
        public static readonly Provider[] Providers =
        {
            new Provider { id = "openai",   chatUrl = "https://api.openai.com/v1/chat/completions", defaultModel = "gpt-4o-mini-2024-07-18", keyFiles = new[] { "openai_key.txt" }, jsonSchema = true },
            new Provider { id = "deepseek", chatUrl = "https://api.deepseek.com/chat/completions", defaultModel = "deepseek-chat", keyFiles = new[] { "deepseek_key.txt" } },
            new Provider { id = "qwen",     chatUrl = "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions", defaultModel = "qwen-plus", keyFiles = new[] { "qwen_key.txt" } },
            new Provider { id = "kimi",     chatUrl = "https://api.moonshot.cn/v1/chat/completions", defaultModel = "kimi-k2-turbo-preview", keyFiles = new[] { "kimi_key.txt" } },
            new Provider { id = "gemini",   chatUrl = "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", defaultModel = "gemini-2.5-flash", keyFiles = new[] { "gemini_key.txt" }, jsonSchema = true },
            new Provider { id = "minimax",  chatUrl = "https://api.minimaxi.com/v1/chat/completions", defaultModel = "MiniMax-M2", keyFiles = new[] { "minimax_key.txt" } },
            new Provider { id = "claude",   chatUrl = "https://api.anthropic.com/v1/messages", defaultModel = "claude-sonnet-4-5", keyFiles = new[] { "claude_key.txt", "anthropic_key.txt" }, anthropic = true },
        };

        public static Provider FindProvider(string id) { foreach (var p in Providers) if (p.id == id) return p; return null; }

        /// <summary>the key file of this company, without reading it; null when none is there</summary>
        public static string FindKeyFile(Provider p)
        {
            foreach (string f in p.keyFiles) { try { return KeyPath(f); } catch (FileNotFoundException) { } }
            return null;
        }

        // the models the player can pick in the game (top-right button / F4); the choice is remembered
        public static readonly (string label, string provider, string model)[] Choices =
        {
            ("GPT-5.4 mini", "openai", "gpt-5.4-mini"),
            ("MiniMax M3", "minimax", "MiniMax-M3"),
        };
        const string PrefKey = "WhoseStory.ChatModel";
        public static event System.Action ModelChanged;
        /// <summary>set when the wanted model has no key file and another one is used instead (shown next to the button)</summary>
        public string FallbackNote { get; private set; } = "";

        public int ChoiceIndex
        {
            get
            {
                for (int i = 0; i < Choices.Length; i++) if (Choices[i].provider == ActiveProvider.id && Choices[i].model == ActiveModel) return i;
                return -1;
            }
        }

        /// <summary>pick the next model (button / F4)</summary>
        public void CycleModel()
        {
            int n = (ChoiceIndex + 1) % Choices.Length;
            PlayerPrefs.SetString(PrefKey, Choices[n].provider + " " + Choices[n].model); PlayerPrefs.Save();
            choiceRead = false; cachedChatKey = null;
            ReadChoice();
            ModelChanged?.Invoke();
        }

        bool choiceRead; Provider chosen; string chosenModel;
        void ReadChoice()
        {
            if (choiceRead) return;
            choiceRead = true;
            FallbackNote = "";
            string saved = PlayerPrefs.GetString(PrefKey, "");
            if (saved.Length > 0)
            {
                string[] sp = saved.Split(new[] { ' ' }, 2);
                var want = FindProvider(sp[0]);
                if (want != null && sp.Length > 1)
                {
                    if (FindKeyFile(want) != null) { chosen = want; chosenModel = sp[1]; Debug.Log($"[WhoseStory] suspects answered by {chosen.id} {chosenModel}"); return; }
                    // no key for the wanted model: use the first model that has one, and say so
                    foreach (var c in Choices)
                    {
                        var p2 = FindProvider(c.provider);
                        if (FindKeyFile(p2) == null) continue;
                        chosen = p2; chosenModel = c.model;
                        FallbackNote = GameLanguage.T($"No {want.keyFiles[0]} found: using {c.label}", $"没有找到 {want.keyFiles[0]}，先用 {c.label} 回答");
                        Debug.LogWarning($"[WhoseStory] {FallbackNote}"); return;
                    }
                }
            }
            chosen = Providers[0]; chosenModel = chatModel;
            if (FindKeyFile(chosen) == null)   // no OpenAI key on this computer: use the first choice that has one
                foreach (var c in Choices)
                {
                    var p2 = FindProvider(c.provider);
                    if (FindKeyFile(p2) == null) continue;
                    chosen = p2; chosenModel = c.model;
                    FallbackNote = GameLanguage.T($"No openai_key.txt found: using {c.label}", $"没有找到 openai_key.txt，先用 {c.label} 回答");
                    break;
                }
            string path = null;
            try { path = KeyPath("chat_model.txt"); } catch (FileNotFoundException) { }
            if (path == null) return;
            string[] parts = File.ReadAllText(path).Trim().Split(new[] { ' ', '\t', '/' }, 2, System.StringSplitOptions.RemoveEmptyEntries);
            var p = parts.Length > 0 ? FindProvider(parts[0].Trim().ToLowerInvariant()) : null;
            if (p == null) { Debug.LogWarning($"[WhoseStory] chat_model.txt: unknown company, using OpenAI {chatModel}"); return; }
            if (FindKeyFile(p) == null) { Debug.LogWarning($"[WhoseStory] chat_model.txt asks for {p.id} but there is no {p.keyFiles[0]}; using OpenAI {chatModel}"); return; }
            chosen = p; chosenModel = parts.Length > 1 ? parts[1].Trim() : (p.id == "openai" ? chatModel : p.defaultModel);
            Debug.Log($"[WhoseStory] suspects answered by {chosen.id} {chosenModel}");
        }

        public Provider ActiveProvider { get { ReadChoice(); return chosen; } }
        public string ActiveModel { get { ReadChoice(); return chosenModel; } }

        string cachedChatKey;
        /// <summary>key of the company that answers the questions (OpenAI's key when it is OpenAI)</summary>
        public string ChatApiKey
        {
            get
            {
                if (ActiveProvider.id == "openai") return ApiKey;
                if (string.IsNullOrEmpty(cachedChatKey)) cachedChatKey = File.ReadAllLines(FindKeyFile(ActiveProvider))[0].Trim();
                return cachedChatKey;
            }
        }

        [Header("密钥")]
        [Tooltip("StreamingAssets/WhoseStory 下的文件名，内容只有一行 key。该文件不进版本库。")]
        public string keyFileName = "openai_key.txt";

        [Header("ElevenLabs（可选，只给填了 voice id 的角色用）")]
        [Tooltip("eleven_flash_v2_5 延迟低、支持中文；eleven_multilingual_v2 音质更好但更慢")]
        public string elevenModel = "eleven_flash_v2_5";
        [Tooltip("StreamingAssets/WhoseStory 下的文件名，内容只有一行 ElevenLabs key。该文件不进版本库。")]
        public string elevenKeyFileName = "elevenlabs_key.txt";

        [Header("MiniMax（可选，只给填了 MiniMax voice id 的角色用；人民币充值）")]
        [Tooltip("MiniMax 开放平台接口地址（国内）")]
        public string minimaxHost = "https://api.minimaxi.com";
        [Tooltip("speech-2.8-hd 音质最好；speech-2.8-turbo 更快更便宜")]
        public string minimaxModel = "speech-2.8-hd";
        [Tooltip("StreamingAssets/WhoseStory 下的文件名：第一行 API key（第二行可留 GroupId，当前接口不需要）。该文件不进版本库、不进构建。")]
        public string minimaxKeyFileName = "minimax_key.txt";

        string cachedKey;

        /// <summary>
        /// Where a key file is read from. Builds never contain key files, so a player build looks next to the game:
        /// StreamingAssets/WhoseStory (editor), then &lt;game folder&gt;/keys/, then %USERPROFILE%/WhoseStoryKeys/.
        /// </summary>
        public static string KeyPath(string fileName)
        {
            string gameDir = Path.GetDirectoryName(Application.dataPath);
            string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
            string[] candidates =
            {
                Path.Combine(Application.streamingAssetsPath, "WhoseStory", fileName),
                Path.Combine(gameDir ?? "", "keys", fileName),
                Path.Combine(home ?? "", "WhoseStoryKeys", fileName),
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            throw new FileNotFoundException($"API key file {fileName} not found. Put it in {candidates[1]} or {candidates[2]}.");
        }
        string cachedElevenKey;
        string cachedMiniMaxKey;

        public string MiniMaxApiKey
        {
            get
            {
                if (!string.IsNullOrEmpty(cachedMiniMaxKey))
                {
                    return cachedMiniMaxKey;
                }

                string path = KeyPath(minimaxKeyFileName);
                string[] lines = File.ReadAllLines(path);
                cachedMiniMaxKey = lines.Length > 0 ? lines[0].Trim() : "";
                return cachedMiniMaxKey;
            }
        }

        public string ElevenApiKey
        {
            get
            {
                if (!string.IsNullOrEmpty(cachedElevenKey))
                {
                    return cachedElevenKey;
                }

                string path = KeyPath(elevenKeyFileName);
                cachedElevenKey = File.ReadAllText(path).Trim();
                return cachedElevenKey;
            }
        }

        public string ApiKey
        {
            get
            {
                if (!string.IsNullOrEmpty(cachedKey))
                {
                    return cachedKey;
                }

                string path = KeyPath(keyFileName);
                cachedKey = File.ReadAllText(path).Trim();
                return cachedKey;
            }
        }
    }
}
