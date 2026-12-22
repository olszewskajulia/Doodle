using UnityEngine;

namespace Doodle.AI
{
    /// <summary>
    /// Configuration asset for connecting creatures & tutorial NPC to KRAFTON Raon-1-nano.
    /// Defaults to the embedded in-game Raon server, with optional external OpenAI-compatible override.
    /// </summary>
    [CreateAssetMenu(fileName = "RaonLlmConfig", menuName = "Doodle/Raon LLM Config")]
    public class RaonLlmConfig : ScriptableObject
    {
        public const string DefaultEmbeddedUrl = "http://127.0.0.1:18080/v1/chat/completions";
        public const string DefaultLlamaCppUrl = "http://127.0.0.1:8080/v1/chat/completions";
        public const string DefaultOllamaUrl = "http://127.0.0.1:11434/v1/chat/completions";
        public const string DefaultModelName = "Raon-1-nano";

        [Header("Connection")]
        public bool enableLlm = true;
        public bool preferEmbeddedServer = true;
        public string endpointUrl = DefaultEmbeddedUrl;
        public string modelName = DefaultModelName;
        public string apiKey = string.Empty;
        [Range(4f, 60f)] public float requestTimeoutSeconds = 25f;

        [Header("Generation (KRAFTON Raon-1-nano defaults)")]
        [Range(0f, 1.5f)] public float temperature = 0.25f;
        [Range(0f, 2f)] public float presencePenalty = 1.2f;
        [Range(40, 512)] public int maxTokens = 180;

        [Header("Autonomous Thinking")]
        public bool enableAutonomousThoughts = true;
        [Range(10f, 90f)] public float autonomousThinkIntervalSeconds = 24f;
    }
}
