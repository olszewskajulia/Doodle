using UnityEngine;

namespace Doodle.AI
{
    /// <summary>
    /// Configuration asset for connecting creatures to a local or remote KRAFTON Raon LLM
    /// via an OpenAI-compatible /v1/chat/completions endpoint (llama.cpp, Ollama, LM Studio).
    /// </summary>
    [CreateAssetMenu(fileName = "RaonLlmConfig", menuName = "Doodle/Raon LLM Config")]
    public class RaonLlmConfig : ScriptableObject
    {
        public const string DefaultLlamaCppUrl = "http://127.0.0.1:8080/v1/chat/completions";
        public const string DefaultOllamaUrl = "http://127.0.0.1:11434/v1/chat/completions";
        public const string DefaultModelName = "KRAFTON/Raon-1-nano-gguf:Q4_K_M";

        [Header("Connection")]
        public bool enableLlm = true;
        public string endpointUrl = DefaultLlamaCppUrl;
        public string modelName = DefaultModelName;
        public string apiKey = string.Empty;
        [Range(2f, 45f)] public float requestTimeoutSeconds = 12f;

        [Header("Generation")]
        [Range(0f, 1.5f)] public float temperature = 0.65f;
        [Range(40, 512)] public int maxTokens = 160;

        [Header("Autonomous Thinking")]
        public bool enableAutonomousThoughts = true;
        [Range(8f, 90f)] public float autonomousThinkIntervalSeconds = 20f;
    }
}
