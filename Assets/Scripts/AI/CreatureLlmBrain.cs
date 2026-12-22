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
    /// Command-driven KRAFTON Raon-1-nano LLM brain for a CreatureWorker.
    /// Waits patiently for the player's command (never performs farm work uninvited),
    /// adapts its prompt & actions to Waterer (Droplet) vs PlanterHarvester (Sproutling),
    /// and maintains a multi-turn conversation history with Energy, Mood, and Bond.
    /// </summary>
    [RequireComponent(typeof(CreatureWorker))]
    public class CreatureLlmBrain : MonoBehaviour, ITalkableNpc
    {
        [Header("Persona")]
        [TextArea(2, 5)]
        public string personalityPrompt =
            "You are Droplet, a cheerful water creature helping on a cozy sunlit farm. Speak warm, natural, playful English in 1-2 short sentences.";

        [Header("References")]
        public CreatureSpeechBubble speechBubble;
        public float talkRange = 3.2f;

        [Header("Living Needs")]
        [Range(0f, 100f)] public float energy = 92f;
        [Range(0f, 100f)] public float bond = 35f;

        public string DisplayName => _worker != null ? _worker.creatureName : "Droplet";
        public string RoleSubtitle
        {
            get
            {
                string roleTag = _worker != null && _worker.role == CreatureRole.PlanterHarvester
                    ? "Planter & Harvester"
                    : "Water Companion";
                return $"{roleTag} • Energy {Mathf.RoundToInt(energy)}% • Mood: {CurrentMood} • Bond {Mathf.RoundToInt(bond)}%";
            }
        }
        public Transform TalkTransform => transform;
        public float TalkRange => talkRange;
        public bool IsThinking { get; private set; }
        public string CurrentMood => energy < 28f ? "Sleepy" : (IsWorking ? "Focused" : (bond >= 60f ? "Delighted" : "Ready"));

        public string[] QuickPrompts => _worker != null && _worker.role == CreatureRole.PlanterHarvester
            ? new[] { "Plant all tilled plots!", "Harvest all ripe crops!", "Harvest and plant everything!" }
            : new[] { "Water all dry plots!", "Follow me around!", "How are you feeling?" };

        public IReadOnlyList<ChatLogEntry> History => _history;

        public string LastAction { get; private set; } = "idle";
        public string LastSpeech { get; private set; } = string.Empty;
        public bool LastResponseFromLlm { get; private set; }

        private bool IsWorking => _worker != null && (
            _worker.State == CreatureState.Watering ||
            _worker.State == CreatureState.Planting ||
            _worker.State == CreatureState.Harvesting ||
            _worker.State == CreatureState.DeliveringToChest ||
            _worker.State == CreatureState.MovingToPlot);

        private CreatureWorker _worker;
        private readonly List<RaonChatMessage> _memory = new List<RaonChatMessage>();
        private readonly List<ChatLogEntry> _history = new List<ChatLogEntry>();
        private const int MaxMemoryTurns = 8;

        private void Awake()
        {
            _worker = GetComponent<CreatureWorker>();
            string greeting = _worker != null && _worker.role == CreatureRole.PlanterHarvester
                ? $"Rustle! I'm {DisplayName}! I wait for your orders — tell me when to plant seeds or harvest ripe Sunberries into the chest!"
                : $"Splash! I'm {DisplayName}! I'm waiting for your command — tell me whenever you want me to water dry plots!";

            _history.Add(new ChatLogEntry(DisplayName, greeting, isPlayer: false, fromLlm: false));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing) return;

            if (IsWorking)
            {
                energy = Mathf.Clamp(energy - dt * 1.3f, 5f, 100f);
            }
            else if (_worker.State == CreatureState.Resting || _worker.State == CreatureState.Idle)
            {
                energy = Mathf.Clamp(energy + dt * 4.5f, 5f, 100f);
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
                return new RaonDecision { fromLlm = false, action = "idle", plotX = -1, plotY = -1, speech = "Ready for orders!" };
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
                    var messages = BuildPromptMessages(playerMessage);
                    llmDecision = await gm.raonClient.RequestCreatureDecisionAsync(messages);
                }

                RaonDecision finalDecision = llmDecision ?? EvaluateOfflineFallback(playerMessage);
                RecordMemory(playerMessage, finalDecision.speech);
                _history.Add(new ChatLogEntry(DisplayName, finalDecision.speech, isPlayer: false, fromLlm: finalDecision.fromLlm, actionTag: finalDecision.action));
                while (_history.Count > 40) _history.RemoveAt(0);

                ApplyDecision(finalDecision);
                return finalDecision;
            }
            finally
            {
                IsThinking = false;
            }
        }

        private List<RaonChatMessage> BuildPromptMessages(string userText)
        {
            bool isPlanter = _worker != null && _worker.role == CreatureRole.PlanterHarvester;
            var list = new List<RaonChatMessage>(MaxMemoryTurns * 2 + 5);
            var sys = new StringBuilder();
            sys.AppendLine(personalityPrompt);
            sys.AppendLine("You ONLY perform farm tasks when the player explicitly asks you to.");
            sys.AppendLine("ALWAYS respond with ONLY a valid JSON object and nothing else:");

            if (isPlanter)
            {
                sys.AppendLine("{\"action\":\"plant_nearest|plant_all|plant_plot|harvest_nearest|harvest_all|tend_all|follow_player|goto_chest|goto_guide|rest|celebrate|idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Short cozy English reply under 100 chars\"}");
                sys.AppendLine("Your specialty is PLANTING seeds and HARVESTING ripe Sunberries (and delivering them to the chest). You cannot water — remind the player that Droplet waters plots.");
                sys.AppendLine("Available actions:");
                sys.AppendLine("- plant_nearest: plant Sunberry seeds in the nearest tilled or empty plot");
                sys.AppendLine("- plant_all: plant Sunberry seeds across all tilled/empty plots");
                sys.AppendLine("- plant_plot: plant a specific plot (plotX: 0..3 left-to-right, plotY: 0..2 bottom-to-top)");
                sys.AppendLine("- harvest_nearest: harvest the nearest ripe Sunberry and carry it to the chest");
                sys.AppendLine("- harvest_all: harvest every ripe Sunberry and deliver them all to the chest");
                sys.AppendLine("- tend_all: harvest all ripe Sunberries first, then plant tilled plots");
                sys.AppendLine("- follow_player, goto_chest, goto_guide, rest, celebrate, idle");
                list.Add(new RaonChatMessage("system", sys.ToString()));

                list.Add(new RaonChatMessage("user", "[STATE: energy=95%, tilled=2, ripe=2, dry_planted=1]\n[PLAYER] Please harvest the ripe Sunberries!"));
                list.Add(new RaonChatMessage("assistant", "{\"action\":\"harvest_all\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Rustle! Harvesting all ripe Sunberries and carrying them to the chest!\"}"));
                list.Add(new RaonChatMessage("user", "[STATE: energy=90%, tilled=2, ripe=0, empty=4]\n[PLAYER] Sow seeds on the tilled plots!"));
                list.Add(new RaonChatMessage("assistant", "{\"action\":\"plant_all\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"On it! Planting fresh Sunberry seeds right now!\"}"));
            }
            else
            {
                sys.AppendLine("{\"action\":\"water_nearest|water_all|water_plot|follow_player|goto_chest|goto_guide|rest|celebrate|idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Short cozy English reply under 100 chars\"}");
                sys.AppendLine("Your specialty is WATERING dry planted plots. You cannot plant or harvest — remind the player that Sproutling plants and harvests crops.");
                sys.AppendLine("Available actions:");
                sys.AppendLine("- water_nearest: water the nearest dry planted plot");
                sys.AppendLine("- water_all: water every dry planted plot one by one");
                sys.AppendLine("- water_plot: water a specific plot (plotX: 0..3 left-to-right, plotY: 0..2 bottom-to-top)");
                sys.AppendLine("- follow_player, goto_chest, goto_guide, rest, celebrate, idle");
                list.Add(new RaonChatMessage("system", sys.ToString()));

                list.Add(new RaonChatMessage("user", "[STATE: energy=90%, mood=Ready, dry_planted=2 [(0,0),(1,0)]]\n[PLAYER] Please water the left side!"));
                list.Add(new RaonChatMessage("assistant", "{\"action\":\"water_plot\",\"plotX\":0,\"plotY\":0,\"speech\":\"Splash! Running straight to water the left plot!\"}"));
                list.Add(new RaonChatMessage("user", "[STATE: energy=85%, mood=Ready, dry_planted=0, ripe=2]\n[PLAYER] How are you feeling today?"));
                list.Add(new RaonChatMessage("assistant", "{\"action\":\"idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Feeling bubbly and ready! Just say the word whenever plots need water!\"}"));
            }

            for (int i = 0; i < _memory.Count; i++)
            {
                list.Add(_memory[i]);
            }

            list.Add(new RaonChatMessage("user", $"{BuildFarmSnapshot()}\n[PLAYER] {userText}"));
            return list;
        }

        private string BuildFarmSnapshot()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.farmGrid == null) return "[STATE: unknown]";

            int empty = 0, tilled = 0, dryCount = 0, matureCount = 0;
            var dryCoords = new List<string>();
            foreach (var p in gm.farmGrid.plots)
            {
                if (p == null) continue;
                if (p.State == PlotState.Empty) empty++;
                else if (p.State == PlotState.Tilled) tilled++;
                else if (p.NeedsWatering)
                {
                    dryCount++;
                    if (dryCoords.Count < 4) dryCoords.Add($"({p.gridX},{p.gridY})");
                }
                else if (p.State == PlotState.Mature) matureCount++;
            }

            var sb = new StringBuilder();
            sb.Append($"[STATE: energy={Mathf.RoundToInt(energy)}%, mood={CurrentMood}, bond={Mathf.RoundToInt(bond)}%, ");
            sb.Append($"chest={gm.StoredCrops}/{gm.goalCrops}, empty={empty}, tilled={tilled}, dry_planted={dryCount}");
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
                case "plant_plot":
                    if (!_worker.OrderPlantPlot(decision.plotX, decision.plotY))
                        _worker.OrderPlantNearest();
                    break;
                case "plant_all":
                    _worker.OrderPlantAll();
                    break;
                case "plant_nearest":
                    _worker.OrderPlantNearest();
                    break;
                case "harvest_all":
                    _worker.OrderHarvestAll();
                    break;
                case "harvest_nearest":
                    _worker.OrderHarvestNearest();
                    break;
                case "tend_all":
                    _worker.OrderTendAll();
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
            bool isPlanter = _worker != null && _worker.role == CreatureRole.PlanterHarvester;

            if (isPlanter)
            {
                if ((low.Contains("harvest") || low.Contains("pick")) && (low.Contains("plant") || low.Contains("sow")))
                    return new RaonDecision { fromLlm = false, action = "tend_all", plotX = -1, plotY = -1, speech = "Rustle! I'll harvest ripe Sunberries and plant fresh seeds!" };

                if (low.Contains("harvest") || low.Contains("pick") || low.Contains("collect") || low.Contains("ripe"))
                {
                    string act = low.Contains("all") ? "harvest_all" : "harvest_nearest";
                    return new RaonDecision { fromLlm = false, action = act, plotX = -1, plotY = -1, speech = "Rustle! Harvesting ripe Sunberries for the Storage Chest!" };
                }

                if (low.Contains("plant") || low.Contains("sow") || low.Contains("seed"))
                {
                    string act = low.Contains("all") ? "plant_all" : "plant_nearest";
                    return new RaonDecision { fromLlm = false, action = act, plotX = -1, plotY = -1, speech = "On it! Sowing fresh Sunberry seeds in the garden!" };
                }

                if (low.Contains("water"))
                    return new RaonDecision { fromLlm = false, action = "idle", plotX = -1, plotY = -1, speech = "Watering is Droplet's job! Ask me to plant seeds or harvest Sunberries!" };
            }
            else
            {
                if (low.Contains("all") && low.Contains("water"))
                    return new RaonDecision { fromLlm = false, action = "water_all", plotX = -1, plotY = -1, speech = "Splash! I'll water every dry plot in the garden!" };

                if (low.Contains("water") || low.Contains("plot"))
                {
                    int targetX = low.Contains("left") ? 0 : (low.Contains("right") ? 3 : -1);
                    return new RaonDecision
                    {
                        fromLlm = false,
                        action = targetX >= 0 ? "water_plot" : "water_nearest",
                        plotX = targetX,
                        plotY = targetX >= 0 ? 0 : -1,
                        speech = targetX == 0 ? "Splash! Watering the left plot!" : "Splash! On my way to water dry crops!"
                    };
                }

                if (low.Contains("plant") || low.Contains("sow") || low.Contains("harvest"))
                    return new RaonDecision { fromLlm = false, action = "idle", plotX = -1, plotY = -1, speech = "Ask Sproutling for planting and harvesting — I'm your watering buddy!" };
            }

            if (low.Contains("chest"))
                return new RaonDecision { fromLlm = false, action = "goto_chest", plotX = -1, plotY = -1, speech = "Heading over to the Storage Chest!" };
            if (low.Contains("rowan") || low.Contains("guide"))
                return new RaonDecision { fromLlm = false, action = "goto_guide", plotX = -1, plotY = -1, speech = "Hopping over to visit Guide Rowan!" };
            if (low.Contains("follow") || low.Contains("come"))
                return new RaonDecision { fromLlm = false, action = "follow_player", plotX = -1, plotY = -1, speech = "Right behind you! Lead the way!" };
            if (low.Contains("rest") || low.Contains("sleep") || low.Contains("stop"))
                return new RaonDecision { fromLlm = false, action = "rest", plotX = -1, plotY = -1, speech = "Taking a cozy little break..." };
            if (low.Contains("good") || low.Contains("thank") || low.Contains("celebrate"))
                return new RaonDecision { fromLlm = false, action = "celebrate", plotX = -1, plotY = -1, speech = "Yay! Always happy to help!" };

            return new RaonDecision
            {
                fromLlm = false,
                action = "idle",
                plotX = -1,
                plotY = -1,
                speech = isPlanter
                    ? "Rustle! Waiting for your command — ask me to plant or harvest!"
                    : "Splash! Waiting for your command — ask me to water any dry plots!"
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
    }
}
