using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Doodle.Characters;
using Doodle.Core;
using Doodle.Farm;

namespace Doodle.AI
{
    /// <summary>
    /// Always-on KRAFTON Raon-1-nano LLM brain for Droplet (English-native for optimal model fluency).
    /// Tracks live Energy, Mood, Bond, multi-turn conversation history, spontaneous autonomous
    /// thoughts, and rich action execution.
    /// </summary>
    [RequireComponent(typeof(CreatureWorker))]
    public class CreatureLlmBrain : MonoBehaviour, ITalkableNpc
    {
        [Header("Persona")]
        [TextArea(2, 5)]
        public string personalityPrompt =
            "You are Droplet, a cheerful, curious water creature helping on a cozy sunlit farm. Speak warm, natural, playful English in 1-2 short sentences.";

        [Header("References")]
        public CreatureSpeechBubble speechBubble;
        public float talkRange = 3.2f;

        [Header("Living Needs")]
        [Range(0f, 100f)] public float energy = 92f;
        [Range(0f, 100f)] public float bond = 35f;

        public string DisplayName => _worker != null ? _worker.creatureName : "Droplet";
        public string RoleSubtitle => $"Water Companion • Energy {Mathf.RoundToInt(energy)}% • Mood: {CurrentMood} • Bond {Mathf.RoundToInt(bond)}%";
        public Transform TalkTransform => transform;
        public float TalkRange => talkRange;
        public bool IsThinking { get; private set; }
        public string CurrentMood => energy < 28f ? "Sleepy" : (_worker != null && _worker.State == CreatureState.Watering ? "Focused" : (bond >= 60f ? "Delighted" : "Cheerful"));
        public string[] QuickPrompts => new[] { "Water all dry plots!", "Follow me around!", "How are you feeling?", "Take a little rest" };
        public IReadOnlyList<ChatLogEntry> History => _history;

        public string LastAction { get; private set; } = "idle";
        public string LastSpeech { get; private set; } = string.Empty;
        public bool LastResponseFromLlm { get; private set; }

        private CreatureWorker _worker;
        private readonly List<RaonChatMessage> _memory = new List<RaonChatMessage>();
        private readonly List<ChatLogEntry> _history = new List<ChatLogEntry>();
        private const int MaxMemoryTurns = 8;
        private float _nextAutonomousThinkTime;

        private void Awake()
        {
            _worker = GetComponent<CreatureWorker>();
            _nextAutonomousThinkTime = Time.time + 12f;
            _history.Add(new ChatLogEntry(
                DisplayName,
                "Splash! I'm Droplet! Chat with me anytime or tell me which crops you'd like me to water!",
                isPlayer: false,
                fromLlm: false));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing) return;

            if (_worker.State == CreatureState.Watering || _worker.State == CreatureState.MovingToPlot)
            {
                energy = Mathf.Clamp(energy - dt * 1.4f, 5f, 100f);
            }
            else if (_worker.State == CreatureState.Resting || _worker.State == CreatureState.Idle)
            {
                energy = Mathf.Clamp(energy + dt * 4.5f, 5f, 100f);
            }

            if (gm.IsChatOpen) return;
            if (gm.raonClient == null || !gm.raonClient.LlmEnabled || !gm.raonClient.IsOnline) return;
            if (gm.raonClient.config != null && !gm.raonClient.config.enableAutonomousThoughts) return;
            if (IsThinking || gm.raonClient.IsRequestInFlight) return;

            if (Time.time >= _nextAutonomousThinkTime)
            {
                float interval = gm.raonClient.config != null ? gm.raonClient.config.autonomousThinkIntervalSeconds : 24f;
                _nextAutonomousThinkTime = Time.time + interval + Random.Range(0f, 5f);
                _ = ThinkAutonomouslyAsync();
            }
        }

        public void OnConversationStarted(Transform listener)
        {
            _worker?.BeginListening(listener);
            bond = Mathf.Clamp(bond + 2f, 0f, 100f);
        }

        public void OnConversationEnded()
        {
            _worker?.EndListening();
        }

        public async Task<string> SendPlayerMessageAsync(string playerMessage)
        {
            var dec = await HandlePlayerMessageAsync(playerMessage);
            return dec.speech;
        }

        public async Task<RaonDecision> HandlePlayerMessageAsync(string playerMessage)
        {
            if (string.IsNullOrWhiteSpace(playerMessage))
            {
                return new RaonDecision { fromLlm = false, action = "idle", plotX = -1, plotY = -1, speech = "Splash?" };
            }

            _history.Add(new ChatLogEntry("You", playerMessage.Trim(), isPlayer: true, fromLlm: false));
            bond = Mathf.Clamp(bond + 4f, 0f, 100f);

            IsThinking = true;
            speechBubble?.Show(DisplayName, "...", false, 10f);

            try
            {
                var gm = GameManager.Instance;
                RaonDecision? llmDecision = null;

                if (gm != null && gm.raonClient != null && gm.raonClient.LlmEnabled)
                {
                    var messages = BuildPromptMessages(playerMessage, isAutonomous: false);
                    llmDecision = await gm.raonClient.RequestCreatureDecisionAsync(messages);
                }

                RaonDecision finalDecision = llmDecision ?? EvaluateOfflineFallback(playerMessage);
                RecordMemory(playerMessage, finalDecision.speech);
                _history.Add(new ChatLogEntry(DisplayName, finalDecision.speech, isPlayer: false, fromLlm: finalDecision.fromLlm, actionTag: finalDecision.action));
                TrimHistory();

                ApplyDecision(finalDecision);
                return finalDecision;
            }
            finally
            {
                IsThinking = false;
            }
        }

        public async Task ThinkAutonomouslyAsync()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.raonClient == null || !gm.raonClient.IsOnline) return;
            if (_worker.State == CreatureState.Watering || _worker.State == CreatureState.FollowingPlayer || _worker.State == CreatureState.Listening) return;

            IsThinking = true;
            try
            {
                var messages = BuildPromptMessages(
                    "Look at the current farm state and your energy. Decide what you want to do next and share a short cozy thought.",
                    isAutonomous: true);
                RaonDecision? llmDecision = await gm.raonClient.RequestCreatureDecisionAsync(messages);
                if (llmDecision.HasValue)
                {
                    ApplyDecision(llmDecision.Value);
                }
            }
            finally
            {
                IsThinking = false;
            }
        }

        private List<RaonChatMessage> BuildPromptMessages(string userText, bool isAutonomous)
        {
            var list = new List<RaonChatMessage>(MaxMemoryTurns * 2 + 5);
            var sys = new StringBuilder();
            sys.AppendLine(personalityPrompt);
            sys.AppendLine("ALWAYS respond with ONLY a valid JSON object and nothing else:");
            sys.AppendLine("{\"action\":\"water_nearest|water_all|water_plot|follow_player|goto_chest|goto_guide|rest|celebrate|idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Short cozy English reply under 100 chars\"}");
            sys.AppendLine("Available actions:");
            sys.AppendLine("- water_nearest: water the nearest dry planted plot");
            sys.AppendLine("- water_all: water every dry planted plot one by one");
            sys.AppendLine("- water_plot: water a specific plot (plotX: 0..3 left-to-right, plotY: 0..2 bottom-to-top)");
            sys.AppendLine("- follow_player: happily follow the farmer around");
            sys.AppendLine("- goto_chest: run over to the storage chest");
            sys.AppendLine("- goto_guide: hop over to greet Guide Rowan");
            sys.AppendLine("- rest: take a quick nap to recover energy");
            sys.AppendLine("- celebrate: hop with joy and sparkles");
            sys.AppendLine("- idle: friendly conversation without changing task");
            list.Add(new RaonChatMessage("system", sys.ToString()));

            list.Add(new RaonChatMessage("user", "[STATE: energy=90%, mood=Cheerful, dry_planted=2 [(0,0),(1,0)]]\n[PLAYER] Please water the left side!"));
            list.Add(new RaonChatMessage("assistant", "{\"action\":\"water_plot\",\"plotX\":0,\"plotY\":0,\"speech\":\"Splash! Running straight to water the left plot!\"}"));
            list.Add(new RaonChatMessage("user", "[STATE: energy=85%, mood=Cheerful, dry_planted=0, ripe=2]\n[PLAYER] How are you feeling today?"));
            list.Add(new RaonChatMessage("assistant", "{\"action\":\"idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Feeling bubbly and bright! Look, two golden Sunberries are ready to pick!\"}"));

            for (int i = 0; i < _memory.Count; i++)
            {
                list.Add(_memory[i]);
            }

            string stateSnapshot = BuildFarmSnapshot();
            string prefix = isAutonomous ? "[AUTONOMOUS] " : "[PLAYER] ";
            list.Add(new RaonChatMessage("user", $"{stateSnapshot}\n{prefix}{userText}"));
            return list;
        }

        private string BuildFarmSnapshot()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.farmGrid == null) return "[STATE: unknown]";

            int dryCount = 0;
            int matureCount = 0;
            var dryCoords = new List<string>();
            foreach (var p in gm.farmGrid.plots)
            {
                if (p == null) continue;
                if (p.NeedsWatering)
                {
                    dryCount++;
                    if (dryCoords.Count < 4) dryCoords.Add($"({p.gridX},{p.gridY})");
                }
                else if (p.State == PlotState.Mature)
                {
                    matureCount++;
                }
            }

            var sb = new StringBuilder();
            sb.Append($"[STATE: energy={Mathf.RoundToInt(energy)}%, mood={CurrentMood}, bond={Mathf.RoundToInt(bond)}%, ");
            sb.Append($"chest={gm.StoredCrops}/{gm.goalCrops}, basket={gm.CarriedCrops}, ");
            sb.Append($"dry_planted={dryCount}");
            if (dryCoords.Count > 0) sb.Append(" [" + string.Join(",", dryCoords) + "]");
            sb.Append($", ripe={matureCount}]");
            return sb.ToString();
        }

        private void ApplyDecision(RaonDecision decision)
        {
            LastAction = decision.action;
            LastSpeech = decision.speech;
            LastResponseFromLlm = decision.fromLlm;

            switch (decision.action)
            {
                case "water_plot":
                    if (!_worker.OrderWaterPlot(decision.plotX, decision.plotY))
                        _worker.OrderWaterNearest();
                    break;
                case "water_all":
                    _worker.OrderWaterAll();
                    break;
                case "water_nearest":
                    _worker.OrderWaterNearest();
                    break;
                case "follow_player":
                    _worker.OrderFollowPlayer(18f);
                    break;
                case "goto_chest":
                    _worker.OrderGoToChest();
                    break;
                case "goto_guide":
                    _worker.OrderGoToGuide();
                    break;
                case "rest":
                    _worker.OrderRest(12f);
                    break;
                case "celebrate":
                    _worker.OrderCelebrate();
                    break;
                default:
                    _worker.motion?.TriggerActionPop(0.7f);
                    break;
            }

            speechBubble?.Show(DisplayName, decision.speech, decision.fromLlm, 5.2f);
            GameManager.Instance?.cozyAudio?.PlayPlant(transform.position);
        }

        private RaonDecision EvaluateOfflineFallback(string msg)
        {
            string low = msg.ToLowerInvariant();

            if (low.Contains("all") && (low.Contains("water") || low.Contains("plot")))
            {
                return new RaonDecision { fromLlm = false, action = "water_all", plotX = -1, plotY = -1, speech = "Splash! I'll water every dry plot in the garden!" };
            }

            if (low.Contains("water") || low.Contains("work") || low.Contains("plot"))
            {
                int targetX = -1;
                int targetY = -1;
                if (low.Contains("left")) { targetX = 0; targetY = 0; }
                else if (low.Contains("right")) { targetX = 3; targetY = 0; }

                bool hasDry = GameManager.Instance != null && GameManager.Instance.farmGrid != null &&
                              GameManager.Instance.farmGrid.CountPlotsInState(PlotState.Planted) > 0;
                if (!hasDry)
                {
                    return new RaonDecision { fromLlm = false, action = "celebrate", plotX = -1, plotY = -1, speech = "All planted plots are already nice and wet! Plant more and I'll splash them!" };
                }

                return new RaonDecision
                {
                    fromLlm = false,
                    action = targetX >= 0 ? "water_plot" : "water_nearest",
                    plotX = targetX,
                    plotY = targetY,
                    speech = targetX == 0 ? "Zooming over to water the left side!" :
                             targetX == 3 ? "Heading over to the right side!" :
                                            "Splash! On my way to water the crops!"
                };
            }

            if (low.Contains("chest") || low.Contains("store"))
            {
                return new RaonDecision { fromLlm = false, action = "goto_chest", plotX = -1, plotY = -1, speech = "I'll show you the Storage Chest right over here!" };
            }

            if (low.Contains("rowan") || low.Contains("guide") || low.Contains("tutorial"))
            {
                return new RaonDecision { fromLlm = false, action = "goto_guide", plotX = -1, plotY = -1, speech = "Hopping over to say hi to Guide Rowan!" };
            }

            if (low.Contains("follow") || low.Contains("come") || low.Contains("with me"))
            {
                return new RaonDecision { fromLlm = false, action = "follow_player", plotX = -1, plotY = -1, speech = "Right behind you! Lead the way around the clearing!" };
            }

            if (low.Contains("rest") || low.Contains("sleep") || low.Contains("nap") || low.Contains("stop"))
            {
                return new RaonDecision { fromLlm = false, action = "rest", plotX = -1, plotY = -1, speech = "Phew! Taking a cozy little nap in the grass..." };
            }

            if (low.Contains("good") || low.Contains("great") || low.Contains("thank") || low.Contains("love") || low.Contains("celebrate"))
            {
                return new RaonDecision { fromLlm = false, action = "celebrate", plotX = -1, plotY = -1, speech = "Yay! Thank you! Farming with you is the best!" };
            }

            return new RaonDecision
            {
                fromLlm = false,
                action = "idle",
                plotX = -1,
                plotY = -1,
                speech = $"Splash! Energy is at {Mathf.RoundToInt(energy)}% and I'm feeling {CurrentMood.ToLowerInvariant()}. How can I help?"
            };
        }

        private void RecordMemory(string userMsg, string reply)
        {
            _memory.Add(new RaonChatMessage("user", userMsg));
            _memory.Add(new RaonChatMessage("assistant", reply));
            while (_memory.Count > MaxMemoryTurns * 2)
            {
                _memory.RemoveAt(0);
            }
        }

        private void TrimHistory()
        {
            while (_history.Count > 40)
            {
                _history.RemoveAt(0);
            }
        }
    }
}
