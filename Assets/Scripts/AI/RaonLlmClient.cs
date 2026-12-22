using System;
using System.Collections.Generic;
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
    /// Async OpenAI-compatible HTTP client for KRAFTON Raon (llama-server / Ollama / LM Studio).
    /// Handles <think>...</think> reasoning blocks and falls back silently when offline.
    /// </summary>
    public class RaonLlmClient : MonoBehaviour
    {
        private const string PrefUrlKey = "Doodle_Raon_EndpointUrl";
        private const string PrefModelKey = "Doodle_Raon_ModelName";
        private const string PrefEnabledKey = "Doodle_Raon_Enabled";

        public RaonLlmConfig config;

        public bool IsOnline { get; private set; }
        public bool IsRequestInFlight { get; private set; }
        public string StatusSummary { get; private set; } = "Sprawdzanie...";

        public event Action StatusChanged;

        private string _runtimeUrl;
        private string _runtimeModel;
        private bool _runtimeEnabled;

        public string EndpointUrl => string.IsNullOrWhiteSpace(_runtimeUrl)
            ? (config != null ? config.endpointUrl : RaonLlmConfig.DefaultLlamaCppUrl)
            : _runtimeUrl;

        public string ModelName => string.IsNullOrWhiteSpace(_runtimeModel)
            ? (config != null ? config.modelName : RaonLlmConfig.DefaultModelName)
            : _runtimeModel;

        public bool LlmEnabled => _runtimeEnabled;

        private void Awake()
        {
            LoadRuntimeSettings();
        }

        private async void Start()
        {
            if (_runtimeEnabled)
            {
                await CheckConnectionAsync();
            }
            else
            {
                IsOnline = false;
                StatusSummary = "Wyłączony (tryb lokalny)";
                StatusChanged?.Invoke();
            }
        }

        public void LoadRuntimeSettings()
        {
            string defaultUrl = config != null ? config.endpointUrl : RaonLlmConfig.DefaultLlamaCppUrl;
            string defaultModel = config != null ? config.modelName : RaonLlmConfig.DefaultModelName;
            bool defaultEnabled = config == null || config.enableLlm;

            _runtimeUrl = PlayerPrefs.GetString(PrefUrlKey, defaultUrl);
            _runtimeModel = PlayerPrefs.GetString(PrefModelKey, defaultModel);
            _runtimeEnabled = PlayerPrefs.GetInt(PrefEnabledKey, defaultEnabled ? 1 : 0) == 1;
        }

        public void UpdateRuntimeSettings(string endpointUrl, string modelName, bool enabled)
        {
            _runtimeUrl = string.IsNullOrWhiteSpace(endpointUrl) ? RaonLlmConfig.DefaultLlamaCppUrl : endpointUrl.Trim();
            _runtimeModel = string.IsNullOrWhiteSpace(modelName) ? RaonLlmConfig.DefaultModelName : modelName.Trim();
            _runtimeEnabled = enabled;

            PlayerPrefs.SetString(PrefUrlKey, _runtimeUrl);
            PlayerPrefs.SetString(PrefModelKey, _runtimeModel);
            PlayerPrefs.SetInt(PrefEnabledKey, _runtimeEnabled ? 1 : 0);
            PlayerPrefs.Save();

            if (!_runtimeEnabled)
            {
                IsOnline = false;
                StatusSummary = "Wyłączony (tryb lokalny)";
            }
            StatusChanged?.Invoke();
        }

        public async Task<bool> CheckConnectionAsync()
        {
            if (!_runtimeEnabled)
            {
                IsOnline = false;
                StatusSummary = "Wyłączony (tryb lokalny)";
                StatusChanged?.Invoke();
                return false;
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

                // Any 2xx (or 401/404 from an OpenAI server root) indicates a reachable server;
                // connection refused / DNS error means offline.
                bool reachable = req.result == UnityWebRequest.Result.Success ||
                                 (req.responseCode >= 200 && req.responseCode < 500 && req.responseCode != 0);

                IsOnline = reachable;
                StatusSummary = reachable
                    ? "Raon Online"
                    : "Offline (tryb lokalny)";
                StatusChanged?.Invoke();
                return reachable;
            }
        }

        public async Task<RaonDecision?> RequestCreatureDecisionAsync(List<RaonChatMessage> messages)
        {
            if (!_runtimeEnabled || messages == null || messages.Count == 0)
            {
                return null;
            }

            string payload = BuildRequestJson(messages);
            int timeoutSec = config != null ? Mathf.RoundToInt(config.requestTimeoutSeconds) : 12;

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
                    req.timeout = Mathf.Clamp(timeoutSec, 2, 45);

                    var op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        await Task.Yield();
                    }

                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        IsOnline = false;
                        StatusSummary = "Offline (tryb lokalny)";
                        StatusChanged?.Invoke();
                        return null;
                    }

                    IsOnline = true;
                    StatusSummary = "Raon Online";
                    StatusChanged?.Invoke();

                    string rawBody = req.downloadHandler.text;
                    string assistantContent = ExtractAssistantContent(rawBody);
                    if (string.IsNullOrWhiteSpace(assistantContent))
                    {
                        return null;
                    }

                    return ParseDecision(assistantContent);
                }
            }
            catch
            {
                IsOnline = false;
                StatusSummary = "Offline (tryb lokalny)";
                StatusChanged?.Invoke();
                return null;
            }
            finally
            {
                IsRequestInFlight = false;
            }
        }

        private string BuildRequestJson(List<RaonChatMessage> messages)
        {
            float temp = config != null ? config.temperature : 0.65f;
            int maxTok = config != null ? config.maxTokens : 160;

            var sb = new StringBuilder(512);
            sb.Append("{\"model\":\"");
            sb.Append(EscapeJson(ModelName));
            sb.Append("\",\"temperature\":");
            sb.Append(temp.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(",\"max_tokens\":");
            sb.Append(maxTok);
            sb.Append(",\"stream\":false,\"messages\":[");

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
                return "http://127.0.0.1:8080/v1/models";

            int idx = chatCompletionsUrl.IndexOf("/v1/chat/completions", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return chatCompletionsUrl.Substring(0, idx) + "/v1/models";
            }
            return chatCompletionsUrl.TrimEnd('/') + "/models";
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
                // Fall back to regex extraction below if server includes extra fields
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
            // Strip optional <think>...</think> reasoning block emitted by Raon reasoning modes
            string cleaned = Regex.Replace(assistantText ?? string.Empty, "<think>[\\s\\S]*?</think>", string.Empty, RegexOptions.IgnoreCase).Trim();

            // Strip markdown code fences if present
            cleaned = Regex.Replace(cleaned, "^```(?:json)?\\s*", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, "\\s*```$", string.Empty);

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
                            speech = TrimSpeech(string.IsNullOrWhiteSpace(dto.speech) ? "..." : dto.speech)
                        };
                    }
                }
                catch
                {
                    // Fall through to plain speech wrapper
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
                case "water_plot":
                case "follow_player":
                case "rest":
                case "celebrate":
                case "idle":
                    return lower;
                default:
                    if (lower.Contains("water")) return "water_nearest";
                    if (lower.Contains("follow")) return "follow_player";
                    if (lower.Contains("rest") || lower.Contains("sleep")) return "rest";
                    if (lower.Contains("celebrat") || lower.Contains("happy")) return "celebrate";
                    return "idle";
            }
        }

        private static string TrimSpeech(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "Plum!";
            string singleLine = Regex.Replace(text.Trim(), "\\s+", " ");
            return singleLine.Length > 105 ? singleLine.Substring(0, 102) + "..." : singleLine;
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
