using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace WhoseStory
{
    // 三个接口的调用：语音识别、对话、语音合成。
    // 出错就地抛出，不捕获也不退化，这样问题停在发生的地方。
    public class OpenAiClient : MonoBehaviour
    {
        static string ChatUrl => Test("https://api.openai.com/v1/chat/completions");
        static string TranscribeUrl => Test("https://api.openai.com/v1/audio/transcriptions");
        static string SpeechUrl => Test("https://api.openai.com/v1/audio/speech");
        const string ElevenSpeechUrl = "https://api.elevenlabs.io/v1/text-to-speech/";

        public OpenAiSettings settings;

        /// <summary>words the speech recogniser should expect (set by the case; empty = none)</summary>
        public static string TranscribeHint = "";

        /// <summary>seconds before a request gives up (it then fails like any other error, so nobody waits forever)</summary>
        public static int RequestTimeout => TestTimeout > 0 ? TestTimeout : 25;

        // editor-only test hook: WHOSESTORY_TEST_SERVER=http://127.0.0.1:port sends every request to a local fake server
        // (WHOSESTORY_TEST_TIMEOUT shortens the timeout). Built games always use the real services.
#if UNITY_EDITOR
        static string TestServer => System.Environment.GetEnvironmentVariable("WHOSESTORY_TEST_SERVER");
        static int TestTimeout => int.TryParse(System.Environment.GetEnvironmentVariable("WHOSESTORY_TEST_TIMEOUT"), out int s) ? s : 0;
#else
        static string TestServer => null;
        static int TestTimeout => 0;
#endif
        static string Test(string url) => string.IsNullOrEmpty(TestServer) ? url : TestServer.TrimEnd('/') + new Uri(url).AbsolutePath;

        // 回答的 JSON 结构约束。lied 排在 reply 前面：strict 模式按 schema 顺序输出，流式时先拿到 lied
        // （决定语气、鼻子、破绽），之后 reply 逐句到达就能逐句配音
        static JObject BuildSchema()
        {
            return JObject.Parse(@"{
              ""name"": ""character_reply"",
              ""strict"": true,
              ""schema"": {
                ""type"": ""object"",
                ""properties"": {
                  ""lied"": { ""type"": ""boolean"" },
                  ""reply"": { ""type"": ""string"" }
                },
                ""additionalProperties"": false,
                ""required"": [""lied"", ""reply""]
              }
            }");
        }

        /// <summary>realtimeSinceStartup when the last transcription request was sent (= trigger release) and answered; -1 = none</summary>
        public static float LastTranscribeStart = -1, LastTranscribeDone = -1;

        public IEnumerator Transcribe(byte[] wavBytes, Action<string> onDone)
        {
            LastTranscribeStart = Time.realtimeSinceStartup; LastTranscribeDone = -1;
            var form = new List<IMultipartFormSection>
            {
                new MultipartFormDataSection("model", settings.transcribeModel),
                new MultipartFormFileSection("file", wavBytes, "speech.wav", "audio/wav")
            };
            if (GameLanguage.Chinese) form.Add(new MultipartFormDataSection("language", "zh"));   // English mode stays on auto-detect (players may still ask in Chinese)
            if (!string.IsNullOrEmpty(TranscribeHint)) form.Add(new MultipartFormDataSection("prompt", TranscribeHint));   // the case's own names, so 金击子 is not heard as 金鸡子

            using UnityWebRequest request = UnityWebRequest.Post(TranscribeUrl, form);
            request.SetRequestHeader("Authorization", "Bearer " + settings.ApiKey);
            request.timeout = RequestTimeout; yield return request.SendWebRequest();
            RequireSuccess(request, "transcription");

            JObject body = JObject.Parse(request.downloadHandler.text);
            LastTranscribeDone = Time.realtimeSinceStartup;
            onDone(body["text"].Value<string>());
        }

        /// <summary>the whole reply at once (same request as ChatStream, the text is only handed over at the end)</summary>
        public IEnumerator Chat(List<JObject> messages, Action<CharacterReply> onDone, string cacheKey = null)
        {
            string content = null;
            yield return ChatStream(messages, null, c => content = c, cacheKey);
            onDone(ParseReply(content));
        }

        /// <summary>usage of the last chat request (prompt_tokens_details.cached_tokens shows whether the prompt cache was hit); may be null</summary>
        public JObject LastUsage { get; private set; }

        /// <summary>
        /// Streams the reply (SSE): onContent gets the raw model text so far each time more arrived (may be null),
        /// onDone the whole raw text (JSON) at the end. A server that answers without streaming (the offline fake API)
        /// works too: everything then arrives at once. Claude is asked without streaming.
        /// </summary>
        public IEnumerator ChatStream(List<JObject> messages, Action<string> onContent, Action<string> onDone, string cacheKey = null)
        {
            var provider = settings.ActiveProvider;
            if (provider.anthropic)
            {
                string text = null;
                yield return ChatClaude(messages, r => text = JsonConvert.SerializeObject(new JObject { ["lied"] = r.Lied, ["reply"] = r.Reply }));
                onContent?.Invoke(text);
                onDone(text);
                yield break;
            }
            var payload = new JObject
            {
                ["model"] = settings.ActiveModel,
                ["messages"] = new JArray(messages),
                ["stream"] = true,
                ["response_format"] = new JObject
                {
                    ["type"] = "json_schema",
                    ["json_schema"] = BuildSchema()
                }
            };
            if (!provider.jsonSchema) payload["response_format"] = new JObject { ["type"] = "json_object" };   // the output contract already asks for this JSON
            if (provider.id == "openai")
            {
                payload["stream_options"] = new JObject { ["include_usage"] = true };
                // the long system prompt is the unchanging first message, so it is cached; the key keeps one suspect's turns on the same cache
                if (!string.IsNullOrEmpty(cacheKey)) payload["prompt_cache_key"] = cacheKey;
            }
            if (settings.IsReasoningModel)
            {
                // reasoning models: no temperature or penalties; the token limit also covers their hidden reasoning
                payload["reasoning_effort"] = settings.EffectiveReasoningEffort;
                payload["max_completion_tokens"] = Math.Max(settings.maxTokens, 2000);
            }
            else
            {
                if (provider.id != "kimi") payload["temperature"] = settings.temperature;   // Kimi K3 only accepts its default
                payload["max_tokens"] = provider.id == "openai" ? settings.maxTokens : Math.Max(settings.maxTokens, 2000);   // thinking models spend part of it before answering
                if (provider.id == "openai" || provider.id == "deepseek")
                {
                    payload["frequency_penalty"] = settings.frequencyPenalty;
                    payload["presence_penalty"] = settings.presencePenalty;
                }
            }

            byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));

            LastUsage = null;
            var sse = new SseDownloadHandler();
            using UnityWebRequest request = new UnityWebRequest(provider.id == "openai" ? ChatUrl : Test(provider.chatUrl), "POST");
            request.uploadHandler = new UploadHandlerRaw(bytes);
            request.downloadHandler = sse;
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Accept", "text/event-stream");
            request.SetRequestHeader("Authorization", "Bearer " + settings.ChatApiKey);
            request.timeout = RequestTimeout;
            var op = request.SendWebRequest();
            int handed = 0;
            while (!op.isDone)
            {
                if (sse.Content.Length != handed) { handed = sse.Content.Length; onContent?.Invoke(sse.Content.ToString()); }
                yield return null;
            }
            RequireSuccess(request, "chat completion");
            sse.Flush();
            LastUsage = sse.Usage;

            string content;
            if (sse.SawEvents) content = sse.Content.ToString();
            else
            {
                // not a stream: a plain chat completion body
                JObject body = JObject.Parse(sse.Raw.ToString());
                content = body["choices"][0]["message"]["content"].Value<string>();
                LastUsage = body["usage"] as JObject;
            }
            if (content.Length != handed) onContent?.Invoke(content);
            onDone(content);
        }

        // Server-sent events of a streamed chat completion, read as they arrive (ReceiveData runs on the main thread)
        class SseDownloadHandler : DownloadHandlerScript
        {
            public readonly StringBuilder Raw = new();
            public readonly StringBuilder Content = new();
            public bool SawEvents;
            public JObject Usage;
            readonly StringBuilder line = new();
            readonly Decoder utf8 = Encoding.UTF8.GetDecoder();   // a character split across two packets stays whole
            readonly char[] chars = new char[32768];

            public SseDownloadHandler() : base(new byte[16384]) { }

            protected override bool ReceiveData(byte[] data, int dataLength)
            {
                if (data == null || dataLength <= 0) return true;
                int offset = 0;
                while (offset < dataLength)
                {
                    int take = Math.Min(dataLength - offset, 8192);
                    int n = utf8.GetChars(data, offset, take, chars, 0, false);
                    offset += take;
                    for (int i = 0; i < n; i++)
                    {
                        char c = chars[i];
                        Raw.Append(c);
                        if (c == '\n') { Line(line.ToString()); line.Clear(); }
                        else line.Append(c);
                    }
                }
                return true;
            }

            public void Flush() { if (line.Length > 0) { Line(line.ToString()); line.Clear(); } }

            void Line(string l)
            {
                l = l.TrimEnd('\r');
                if (!l.StartsWith("data:")) return;
                string json = l.Substring(5).Trim();
                if (json.Length == 0 || json == "[DONE]") { SawEvents = true; return; }
                JObject ev;
                try { ev = JObject.Parse(json); } catch (JsonException) { return; }
                SawEvents = true;
                if (ev["usage"] is JObject u) Usage = u;
                var choices = ev["choices"] as JArray;
                if (choices == null || choices.Count == 0) return;
                var piece = choices[0]?["delta"]?["content"];
                if (piece != null && piece.Type == JTokenType.String) Content.Append(piece.Value<string>());
            }

            protected override string GetText() => Raw.ToString();
            protected override byte[] GetData() => Encoding.UTF8.GetBytes(Raw.ToString());
        }

        // the reply JSON, also when a model wraps it in a code fence or adds a thinking block before it
        public static CharacterReply ParseReply(string content)
        {
            content = System.Text.RegularExpressions.Regex.Replace(content ?? "", "<think>[\\s\\S]*?</think>", "").Trim();
            int a = content.IndexOf('{'), b = content.LastIndexOf('}');
            if (a >= 0 && b > a) content = content.Substring(a, b - a + 1);
            return JsonConvert.DeserializeObject<CharacterReply>(content);
        }

        // Anthropic Messages API: system text apart, user / assistant turns alternating
        IEnumerator ChatClaude(List<JObject> messages, Action<CharacterReply> onDone)
        {
            var system = new StringBuilder();
            var turns = new JArray();
            foreach (JObject m in messages)
            {
                string role = m["role"].Value<string>(), text = m["content"].Value<string>();
                if (role == "system") { system.Append(text).Append("\n\n"); continue; }
                if (turns.Count > 0 && turns[turns.Count - 1]["role"].Value<string>() == role)
                    turns[turns.Count - 1]["content"] = turns[turns.Count - 1]["content"].Value<string>() + "\n" + text;
                else turns.Add(new JObject { ["role"] = role, ["content"] = text });
            }
            var payload = new JObject
            {
                ["model"] = settings.ActiveModel,
                ["max_tokens"] = Math.Max(settings.maxTokens, 2000),   // newer Claude models reject a temperature
                ["system"] = system.ToString().Trim() + "\n\nReply with the JSON object only.",
                ["messages"] = turns
            };
            byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
            using UnityWebRequest request = new UnityWebRequest(Test(settings.ActiveProvider.chatUrl), "POST");
            request.uploadHandler = new UploadHandlerRaw(bytes);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("x-api-key", settings.ChatApiKey);
            request.SetRequestHeader("anthropic-version", "2023-06-01");
            request.timeout = RequestTimeout; yield return request.SendWebRequest();
            RequireSuccess(request, "chat completion (Claude)");
            JObject body = JObject.Parse(request.downloadHandler.text);
            string content = "";
            foreach (JObject block in body["content"]) if (block["type"]?.Value<string>() == "text") content += block["text"].Value<string>();
            onDone(ParseReply(content));
        }

        public IEnumerator Speak(string text, string voice, string instructions, Action<AudioClip> onDone, Action onResponse = null)
        {
            var payload = new JObject
            {
                ["model"] = settings.speechModel,
                ["voice"] = voice,
                ["input"] = text,
                ["response_format"] = "mp3"
            };
            // 语气、语速、情绪的说明，只有 gpt-4o-mini-tts 系列支持
            if (!string.IsNullOrWhiteSpace(instructions))
            {
                payload["instructions"] = instructions;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));

            byte[] audio;
            using (UnityWebRequest request = new UnityWebRequest(SpeechUrl, "POST"))
            {
                request.uploadHandler = new UploadHandlerRaw(bytes);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Authorization", "Bearer " + settings.ApiKey);
                request.timeout = RequestTimeout; yield return request.SendWebRequest();
                RequireSuccess(request, "speech synthesis");
                audio = request.downloadHandler.data;
                onResponse?.Invoke();
            }

            yield return DecodeMp3(audio, onDone);
        }

        // ElevenLabs 语音合成：音色在 ElevenLabs 网页上设计好，这里只传 voice id
        public IEnumerator SpeakElevenLabs(string text, string voiceId, Action<AudioClip> onDone, Action onResponse = null)
        {
            var payload = new JObject
            {
                ["text"] = text,
                ["model_id"] = settings.elevenModel
            };

            byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));

            byte[] audio;
            string url = ElevenSpeechUrl + voiceId + "?output_format=mp3_44100_128";
            using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
            {
                request.uploadHandler = new UploadHandlerRaw(bytes);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("xi-api-key", settings.ElevenApiKey);
                request.timeout = RequestTimeout; yield return request.SendWebRequest();
                RequireSuccess(request, "ElevenLabs speech synthesis");
                audio = request.downloadHandler.data;
                onResponse?.Invoke();
            }

            yield return DecodeMp3(audio, onDone);
        }

        // MiniMax 语音合成（t2a_v2，非流式，音频以 hex 返回）：音色用 MiniMax 语音设计生成的 voice_id
        public IEnumerator SpeakMiniMax(string text, string voiceId, float speed, int pitch, string emotion,
            string language, Action<AudioClip> onDone, Action onResponse = null)
        {
            var voice = new JObject { ["voice_id"] = voiceId, ["speed"] = speed, ["vol"] = 1.0, ["pitch"] = pitch };
            if (!string.IsNullOrWhiteSpace(emotion))
            {
                voice["emotion"] = emotion;
            }
            var payload = new JObject
            {
                ["model"] = settings.minimaxModel,
                ["text"] = text,
                ["stream"] = false,
                ["voice_setting"] = voice,
                ["audio_setting"] = new JObject { ["sample_rate"] = 32000, ["bitrate"] = 128000, ["format"] = "mp3", ["channel"] = 1 },
                ["output_format"] = "hex"
            };
            if (!string.IsNullOrWhiteSpace(language))
            {
                payload["language_boost"] = language;
            }

            byte[] audio;
            using (UnityWebRequest request = MiniMaxPost("/v1/t2a_v2", payload))
            {
                request.timeout = RequestTimeout; yield return request.SendWebRequest();
                RequireSuccess(request, "MiniMax speech synthesis");
                JObject body = JObject.Parse(request.downloadHandler.text);
                RequireMiniMaxOk(body, "MiniMax speech synthesis");
                audio = HexToBytes(body["data"]?["audio"]?.Value<string>());
                onResponse?.Invoke();
            }

            yield return DecodeMp3(audio, onDone);
        }

        // MiniMax 语音设计：用一段文字描述生成新音色，返回 voice_id 和试听音频（hex）。只在编辑器工具里调用。
        public static UnityWebRequest MiniMaxDesignRequest(OpenAiSettings settings, string prompt, string previewText)
        {
            var payload = new JObject { ["prompt"] = prompt, ["preview_text"] = previewText };
            return MiniMaxPost(settings, "/v1/voice_design", payload);
        }

        UnityWebRequest MiniMaxPost(string path, JObject payload) => MiniMaxPost(settings, path, payload);

        static UnityWebRequest MiniMaxPost(OpenAiSettings s, string path, JObject payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
            var request = new UnityWebRequest(Test(s.minimaxHost.TrimEnd('/') + path), "POST");
            request.uploadHandler = new UploadHandlerRaw(bytes);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + s.MiniMaxApiKey);
            return request;
        }

        public static void RequireMiniMaxOk(JObject body, string what)
        {
            int code = body["base_resp"]?["status_code"]?.Value<int>() ?? -1;
            if (code != 0)
            {
                throw new Exception($"{what} failed: MiniMax status {code} {body["base_resp"]?["status_msg"]}");
            }
        }

        public static byte[] HexToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            {
                throw new Exception("MiniMax returned no audio");
            }
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
            }
            return bytes;
        }

        static int decodeCounter;

        IEnumerator DecodeMp3(byte[] audio, Action<AudioClip> onDone)
        {
            // 交给 Unity 自己的解码器，不自行解析音频容器
            // one file per line: the sentences of a reply are synthesised side by side
            string path = Path.Combine(Application.temporaryCachePath, $"line_{++decodeCounter % 64}.mp3");
            File.WriteAllBytes(path, audio);

            using UnityWebRequest load = UnityWebRequestMultimedia.GetAudioClip(
                "file://" + path, AudioType.MPEG);
            load.timeout = RequestTimeout; yield return load.SendWebRequest();
            RequireSuccess(load, "audio decode");

            onDone(DownloadHandlerAudioClip.GetContent(load));
        }

        static void RequireSuccess(UnityWebRequest request, string what)
        {
            if (request.result != UnityWebRequest.Result.Success)
            {
                throw new Exception(
                    $"{what} failed: {request.responseCode} {request.error}\n{request.downloadHandler?.text}");
            }
        }
    }
}
