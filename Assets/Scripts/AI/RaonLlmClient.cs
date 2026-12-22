using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Doodle.AI
{
    [Serializable]
    public struct RaonChatMessage
    {
        public string role;
        public string content;

        public RaonChatMessage(string role, string content)
        {
            this.role = role;
            this.content = content;
        }
    }

    [Serializable]
    public struct RaonDecision
    {
        public bool fromLlm;
        public string action;
        public int plotX;
        public int plotY;
        public string speech;
    }

    /// <summary>
    /// Async OpenAI-compatible HTTP client for KRAFTON Raon-1-nano.
    /// Automatically binds to EmbeddedRaonHost when bundled inside StreamingAssets/Raon,
    /// or connects to a custom local/remote endpoint.
    /// </summary>
    public class RaonLlmClient : MonoBehaviour
    {
        private const string PrefUrlKey = "Doodle_Raon_EndpointUrl_v2";
        private const string PrefModelKey = "Doodle_Raon_ModelName_v2";
        private const string PrefEnabledKey = "Doodle_Raon_Enabled_v2";

        public RaonLlmConfig config;
        public EmbeddedRaonHost embeddedHost;

        public bool IsOnline { get; private set; }
        public bool IsUsingEmbedded => embeddedHost != null && embeddedHost.IsBundledAvailable &&
                                       (config == null || config.preferEmbeddedServer) &&
                                       EndpointUrl.Contains($":{embeddedHost.port}/");
        public bool IsRequestInFlight { get; private set; }
        public string StatusSummary { get; private set; } = "Loading Raon...";

        public event Action StatusChanged;

        private string _runtimeUrl;
        private string _runtimeModel;
        private bool _runtimeEnabled;

        public string EndpointUrl => string.IsNullOrWhiteSpace(_runtimeUrl)
            ? (config != null ? config.endpointUrl : RaonLlmConfig.DefaultEmbeddedUrl)
            : _runtimeUrl;

        public string ModelName => string.IsNullOrWhiteSpace(_runtimeModel)
            ? (config != null ? config.modelName : RaonLlmConfig.DefaultModelName)
            : _runtimeModel;

        public bool LlmEnabled => _runtimeEnabled;

        private void Awake()
        {
            if (embeddedHost == null) embeddedHost = GetComponent<EmbeddedRaonHost>();
            LoadRuntimeSettings();
            if (embeddedHost != null)
            {
                embeddedHost.ReadyStateChanged += OnEmbeddedHostStateChanged;
            }
        }

        private void OnDestroy()
        {
            if (embeddedHost != null)
            {
                embeddedHost.ReadyStateChanged -= OnEmbeddedHostStateChanged;
            }
        }

        private async void Start()
        {
            if (!_runtimeEnabled)
            {
                IsOnline = false;
                StatusSummary = "Disabled (Local Mode)";
                StatusChanged?.Invoke();
                return;
            }

            if (embeddedHost != null && embeddedHost.IsBundledAvailable && (config == null || config.preferEmbeddedServer))
            {
                _runtimeUrl = embeddedHost.EmbeddedChatUrl;
                StatusSummary = embeddedHost.IsReady ? "Raon Online (Embedded)" : "Loading Raon-1-nano...";
                StatusChanged?.Invoke();
                bool ready = await embeddedHost.EnsureStartedAsync();
                IsOnline = ready;
                StatusSummary = ready ? "Raon Online (Embedded)" : "Offline (Local Mode)";
                StatusChanged?.Invoke();
            }
            else
            {
                await CheckConnectionAsync();
            }
        }

        private void OnEmbeddedHostStateChanged()
        {
            if (!IsUsingEmbedded) return;
            IsOnline = embeddedHost.IsReady;
            StatusSummary = embeddedHost.StatusMessage;
            StatusChanged?.Invoke();
        }

        public void LoadRuntimeSettings()
        {
            string defaultUrl = config != null ? config.endpointUrl : RaonLlmConfig.DefaultEmbeddedUrl;
            string defaultModel = config != null ? config.modelName : RaonLlmConfig.DefaultModelName;
            bool defaultEnabled = config == null || config.enableLlm;

            _runtimeUrl = PlayerPrefs.GetString(PrefUrlKey, defaultUrl);
            _runtimeModel = PlayerPrefs.GetString(PrefModelKey, defaultModel);
            _runtimeEnabled = PlayerPrefs.GetInt(PrefEnabledKey, defaultEnabled ? 1 : 0) == 1;
        }

        public void UpdateRuntimeSettings(string endpointUrl, string modelName, bool enabled)
        {
            _runtimeUrl = string.IsNullOrWhiteSpace(endpointUrl) ? RaonLlmConfig.DefaultEmbeddedUrl : endpointUrl.Trim();
            _runtimeModel = string.IsNullOrWhiteSpace(modelName) ? RaonLlmConfig.DefaultModelName : modelName.Trim();
            _runtimeEnabled = enabled;

            PlayerPrefs.SetString(PrefUrlKey, _runtimeUrl);
            PlayerPrefs.SetString(PrefModelKey, _runtimeModel);
            PlayerPrefs.SetInt(PrefEnabledKey, _runtimeEnabled ? 1 : 0);
            PlayerPrefs.Save();

            if (!_runtimeEnabled)
            {
                IsOnline = false;
                StatusSummary = "Disabled (Local Mode)";
            }
            StatusChanged?.Invoke();
        }

        public async Task<bool> CheckConnectionAsync()
        {
            if (!_runtimeEnabled)
            {
                IsOnline = false;
                StatusSummary = "Disabled (Local Mode)";
                StatusChanged?.Invoke();
                return false;
            }

            if (IsUsingEmbedded && embeddedHost != null && !embeddedHost.IsReady)
            {
                bool started = await embeddedHost.EnsureStartedAsync();
                IsOnline = started;
                StatusSummary = started ? "Raon Online (Embedded)" : "Offline (Local Mode)";
                StatusChanged?.Invoke();
                return started;
            }

            string modelsUrl = DeriveModelsUrl(EndpointUrl);
            using (var req = UnityWebRequest.Get(modelsUrl))
            {
                req.timeout = 3;
                if (config != null && !string.IsNullOrWhiteSpace(config.apiKey))
                {
                    req.SetRequestHeader("Authorization", "Bearer " + config.apiKey.Trim());
                }

                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    await Task.Yield();
                }

                bool reachable = req.result == UnityWebRequest.Result.Success ||
                                 (req.responseCode >= 200 && req.responseCode < 500 && req.responseCode != 0);

                IsOnline = reachable;
                StatusSummary = reachable
                    ? (IsUsingEmbedded ? "Raon Online (Embedded)" : "Raon Online")
                    : "Offline (Local Mode)";
                StatusChanged?.Invoke();
                return reachable;
            }
        }

        public async Task<RaonDecision?> RequestCreatureDecisionAsync(List<RaonChatMessage> messages)
        {
            string assistantContent = await SendChatRequestAsync(messages, maxTokensOverride: 160);
            if (string.IsNullOrWhiteSpace(assistantContent)) return null;
            return ParseDecision(assistantContent);
        }

        public async Task<string> RequestTextReplyAsync(List<RaonChatMessage> messages, int maxTokensOverride = 180)
        {
            string assistantContent = await SendChatRequestAsync(messages, maxTokensOverride);
            if (string.IsNullOrWhiteSpace(assistantContent)) return null;
            string cleaned = StripThinking(assistantContent);
            return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
        }

        private async Task<string> SendChatRequestAsync(List<RaonChatMessage> messages, int maxTokensOverride)
        {
            if (!_runtimeEnabled || messages == null || messages.Count == 0)
            {
                return null;
            }

            // Wait briefly if embedded host is mid-startup
            if (IsUsingEmbedded && embeddedHost != null && !embeddedHost.IsReady)
            {
                if (embeddedHost.IsStarting)
                {
                    float waitUntil = Time.realtimeSinceStartup + 10f;
                    while (embeddedHost.IsStarting && !embeddedHost.IsReady && Time.realtimeSinceStartup < waitUntil)
                    {
                        await Task.Delay(200);
                    }
                }
                if (!embeddedHost.IsReady)
                {
                    return null;
                }
            }

            // Serialize requests cleanly for single-slot local CPU inference
            float queueUntil = Time.realtimeSinceStartup + 12f;
            while (IsRequestInFlight && Time.realtimeSinceStartup < queueUntil)
            {
                await Task.Delay(80);
            }

            string payload = BuildRequestJson(messages, maxTokensOverride);
            int timeoutSec = config != null ? Mathf.RoundToInt(config.requestTimeoutSeconds) : 25;

            IsRequestInFlight = true;
            try
            {
                using (var req = new UnityWebRequest(EndpointUrl, UnityWebRequest.kHttpVerbPOST))
                {
                    byte[] bodyBytes = Encoding.UTF8.GetBytes(payload);
                    req.uploadHandler = new UploadHandlerRaw(bodyBytes);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    if (config != null && !string.IsNullOrWhiteSpace(config.apiKey))
                    {
                        req.SetRequestHeader("Authorization", "Bearer " + config.apiKey.Trim());
                    }
                    req.timeout = Mathf.Clamp(timeoutSec, 4, 60);

                    var op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        await Task.Yield();
                    }

                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        IsOnline = false;
                        StatusSummary = "Offline (Local Mode)";
                        StatusChanged?.Invoke();
                        return null;
                    }

                    IsOnline = true;
                    StatusSummary = IsUsingEmbedded ? "Raon Online (Embedded)" : "Raon Online";
                    StatusChanged?.Invoke();

                    return ExtractAssistantContent(req.downloadHandler.text);
                }
            }
            catch
            {
                IsOnline = false;
                StatusSummary = "Offline (Local Mode)";
                StatusChanged?.Invoke();
                return null;
            }
            finally
            {
                IsRequestInFlight = false;
            }
        }

        private string BuildRequestJson(List<RaonChatMessage> messages, int maxTokensOverride)
        {
            float temp = config != null ? config.temperature : 0.25f;
            float pres = config != null ? config.presencePenalty : 1.2f;
            int maxTok = maxTokensOverride > 0 ? maxTokensOverride : (config != null ? config.maxTokens : 180);

            var sb = new StringBuilder(640);
            sb.Append("{\"model\":\"");
            sb.Append(EscapeJson(ModelName));
            sb.Append("\",\"temperature\":");
            sb.Append(temp.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append(",\"presence_penalty\":");
            sb.Append(pres.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append(",\"max_tokens\":");
            sb.Append(maxTok);
            sb.Append(",\"stream\":false,\"chat_template_kwargs\":{\"enable_thinking\":false},\"messages\":[");

            for (int i = 0; i < messages.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"role\":\"");
                sb.Append(EscapeJson(messages[i].role));
                sb.Append("\",\"content\":\"");
                sb.Append(EscapeJson(messages[i].content));
                sb.Append("\"}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static string DeriveModelsUrl(string chatCompletionsUrl)
        {
            if (string.IsNullOrWhiteSpace(chatCompletionsUrl))
                return "http://127.0.0.1:18080/v1/models";

            int idx = chatCompletionsUrl.IndexOf("/v1/chat/completions", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return chatCompletionsUrl.Substring(0, idx) + "/v1/models";
            }
            return chatCompletionsUrl.TrimEnd('/') + "/models";
        }

        public static string StripThinking(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string cleaned = Regex.Replace(text, "<think>[\\s\\S]*?</think>", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "^```(?:json)?\\s*", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "\\s*```$", string.Empty);
            return cleaned.Trim();
        }

        public static string ExtractAssistantContent(string openAiJson)
        {
            if (string.IsNullOrWhiteSpace(openAiJson)) return string.Empty;
            try
            {
                var wrapper = JsonUtility.FromJson<OpenAiResponse>(openAiJson);
                if (wrapper != null && wrapper.choices != null && wrapper.choices.Length > 0 && wrapper.choices[0].message != null)
                {
                    return wrapper.choices[0].message.content ?? string.Empty;
                }
            }
            catch
            {
                // Regex fallback
            }

            var match = Regex.Match(openAiJson, "\"content\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (match.Success)
            {
                return Regex.Unescape(match.Groups[1].Value);
            }
            return string.Empty;
        }

        public static RaonDecision ParseDecision(string assistantText)
        {
            string cleaned = StripThinking(assistantText);

            int firstBrace = cleaned.IndexOf('{');
            int lastBrace = cleaned.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
            {
                string jsonSlice = cleaned.Substring(firstBrace, lastBrace - firstBrace + 1);
                try
                {
                    var dto = JsonUtility.FromJson<RaonDecisionDto>(jsonSlice);
                    if (dto != null)
                    {
                        return new RaonDecision
                        {
                            fromLlm = true,
                            action = NormalizeAction(dto.action),
                            plotX = dto.plotX,
                            plotY = dto.plotY,
                            speech = TrimSpeech(string.IsNullOrWhiteSpace(dto.speech) ? "Splash!" : dto.speech)
                        };
                    }
                }
                catch
                {
                    // Fall through to plain speech
                }
            }

            return new RaonDecision
            {
                fromLlm = true,
                action = "idle",
                plotX = -1,
                plotY = -1,
                speech = TrimSpeech(cleaned)
            };
        }

        private static string NormalizeAction(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "idle";
            string lower = raw.Trim().ToLowerInvariant();
            switch (lower)
            {
                case "water_nearest":
                case "water_all":
                case "water_plot":
                case "plant_nearest":
                case "plant_all":
                case "plant_plot":
                case "harvest_nearest":
                case "harvest_all":
                case "tend_all":
                case "follow_player":
                case "goto_chest":
                case "goto_guide":
                case "rest":
                case "celebrate":
                case "idle":
                    return lower;
                default:
                    if (lower.Contains("tend")) return "tend_all";
                    if (lower.Contains("all") && lower.Contains("harvest")) return "harvest_all";
                    if (lower.Contains("harvest") || lower.Contains("pick") || lower.Contains("collect")) return "harvest_nearest";
                    if (lower.Contains("all") && (lower.Contains("plant") || lower.Contains("sow") || lower.Contains("seed"))) return "plant_all";
                    if (lower.Contains("plant") || lower.Contains("sow") || lower.Contains("seed")) return "plant_nearest";
                    if (lower.Contains("all") && lower.Contains("water")) return "water_all";
                    if (lower.Contains("water")) return "water_nearest";
                    if (lower.Contains("follow")) return "follow_player";
                    if (lower.Contains("chest")) return "goto_chest";
                    if (lower.Contains("guide") || lower.Contains("rowan")) return "goto_guide";
                    if (lower.Contains("rest") || lower.Contains("sleep")) return "rest";
                    if (lower.Contains("celebrat") || lower.Contains("happy")) return "celebrate";
                    return "idle";
            }
        }

        private static string TrimSpeech(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "Splash!";
            string singleLine = Regex.Replace(text.Trim(), "\\s+", " ");
            return singleLine.Length > 130 ? singleLine.Substring(0, 127) + "..." : singleLine;
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append(' ');
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        [Serializable]
        private class OpenAiResponse
        {
            public OpenAiChoice[] choices;
        }

        [Serializable]
        private class OpenAiChoice
        {
            public OpenAiMessage message;
        }

        [Serializable]
        private class OpenAiMessage
        {
            public string role;
            public string content;
        }

        [Serializable]
        private class RaonDecisionDto
        {
            public string action = "idle";
            public int plotX = -1;
            public int plotY = -1;
            public string speech = string.Empty;
        }
    }
}
