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
    /// Hybrid LLM brain powered by KRAFTON Raon (via RaonLlmClient) for a CreatureWorker.
    /// Supports natural-language player chat/orders, periodic autonomous thoughts,
    /// structured JSON action dispatch, and graceful Polish offline fallback.
    /// </summary>
    [RequireComponent(typeof(CreatureWorker))]
    public class CreatureLlmBrain : MonoBehaviour
    {
        [Header("Persona")]
        [TextArea(2, 5)]
        public string personalityPrompt =
            "Jesteś Kroplik — ciepły, energiczny wodny stworek-pomocnik na przytulnej farmie. Lubisz podlewać suche grządki i kibicować graczowi.";

        [Header("References")]
        public CreatureSpeechBubble speechBubble;

        public string LastAction { get; private set; } = "idle";
        public string LastSpeech { get; private set; } = string.Empty;
        public bool LastResponseFromLlm { get; private set; }
        public bool IsThinking { get; private set; }

        private CreatureWorker _worker;
        private readonly List<RaonChatMessage> _memory = new List<RaonChatMessage>();
        private const int MaxMemoryTurns = 6;
        private float _nextAutonomousThinkTime;

        private void Awake()
        {
            _worker = GetComponent<CreatureWorker>();
            _nextAutonomousThinkTime = Time.time + Random.Range(10f, 18f);
        }

        private void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing) return;
            if (gm.raonClient == null || !gm.raonClient.LlmEnabled || !gm.raonClient.IsOnline) return;
            if (gm.raonClient.config != null && !gm.raonClient.config.enableAutonomousThoughts) return;
            if (IsThinking || gm.raonClient.IsRequestInFlight) return;

            if (Time.time >= _nextAutonomousThinkTime)
            {
                float interval = gm.raonClient.config != null ? gm.raonClient.config.autonomousThinkIntervalSeconds : 20f;
                _nextAutonomousThinkTime = Time.time + interval + Random.Range(0f, 6f);
                _ = ThinkAutonomouslyAsync();
            }
        }

        public async Task<RaonDecision> HandlePlayerMessageAsync(string playerMessage)
        {
            if (string.IsNullOrWhiteSpace(playerMessage))
            {
                return new RaonDecision { fromLlm = false, action = "idle", plotX = -1, plotY = -1, speech = "Plum?" };
            }

            IsThinking = true;
            speechBubble?.Show(_worker.creatureName, "...", false, 8f);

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
            if (_worker.State == CreatureState.Watering || _worker.State == CreatureState.FollowingPlayer) return;

            IsThinking = true;
            try
            {
                var messages = BuildPromptMessages("Zdecyduj, co chcesz teraz zrobić na farmie i powiedz krótką myśl.", isAutonomous: true);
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
            var list = new List<RaonChatMessage>(MaxMemoryTurns + 3);
            var sys = new StringBuilder();
            sys.AppendLine(personalityPrompt);
            sys.AppendLine("Odpowiadaj WYŁĄCZNIE poprawnym JSON bez dodatkowego tekstu:");
            sys.AppendLine("{\"action\":\"water_nearest|water_plot|follow_player|rest|celebrate|idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Krótka odpowiedź po polsku, max 80 znaków\"}");
            sys.AppendLine("Dostępne akcje:");
            sys.AppendLine("- water_nearest: podlej najbliższą suchą zasianą grządkę");
            sys.AppendLine("- water_plot: podlej konkretną grządkę (plotX: 0..3 od lewej, plotY: 0..2 od dołu)");
            sys.AppendLine("- follow_player: chodź radośnie za graczem");
            sys.AppendLine("- rest: zrób krótką przerwę i odpocznij");
            sys.AppendLine("- celebrate: podskocz z radości i pokaż serduszko");
            sys.AppendLine("- idle: zwykła rozmowa bez zmiany zadania");
            list.Add(new RaonChatMessage("system", sys.ToString()));

            for (int i = 0; i < _memory.Count; i++)
            {
                list.Add(_memory[i]);
            }

            string stateSnapshot = BuildFarmSnapshot();
            string prefix = isAutonomous ? "[AUTONOMIA] " : "[GRACZ] ";
            list.Add(new RaonChatMessage("user", $"{stateSnapshot}\n{prefix}{userText}"));
            return list;
        }

        private string BuildFarmSnapshot()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.farmGrid == null) return "[FARMA: brak danych]";

            var sb = new StringBuilder();
            sb.Append($"[STAN: ja={_worker.creatureName}, tryb={_worker.State}, skrzynia={gm.StoredCrops}/{gm.goalCrops}, koszyk={gm.CarriedCrops}");

            int dryCount = 0;
            var dryCoords = new List<string>();
            foreach (var p in gm.farmGrid.plots)
            {
                if (p != null && p.NeedsWatering)
                {
                    dryCount++;
                    if (dryCoords.Count < 4)
                        dryCoords.Add($"({p.gridX},{p.gridY})");
                }
            }

            sb.Append($", suche_zasiane={dryCount}");
            if (dryCoords.Count > 0)
            {
                sb.Append(" [" + string.Join(",", dryCoords) + "]");
            }
            sb.Append(']');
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
                    {
                        _worker.OrderWaterNearest();
                    }
                    break;
                case "water_nearest":
                    _worker.OrderWaterNearest();
                    break;
                case "follow_player":
                    _worker.OrderFollowPlayer(14f);
                    break;
                case "rest":
                    _worker.OrderRest(10f);
                    break;
                case "celebrate":
                    _worker.OrderCelebrate();
                    break;
                default:
                    _worker.motion?.TriggerActionPop(0.75f);
                    break;
            }

            speechBubble?.Show(_worker.creatureName, decision.speech, decision.fromLlm, 4.8f);
            GameManager.Instance?.cozyAudio?.PlayPlant(transform.position);
        }

        private RaonDecision EvaluateOfflineFallback(string msg)
        {
            string low = msg.ToLowerInvariant();

            if (low.Contains("podlej") || low.Contains("woda") || low.Contains("wodę") || low.Contains("prac") || low.Contains("water"))
            {
                int targetX = -1;
                int targetY = -1;
                if (low.Contains("lew") || low.Contains("left")) { targetX = 0; targetY = 0; }
                else if (low.Contains("praw") || low.Contains("right")) { targetX = 3; targetY = 0; }

                bool hasDry = GameManager.Instance != null && GameManager.Instance.farmGrid != null &&
                              GameManager.Instance.farmGrid.CountPlotsInState(PlotState.Planted) > 0;
                if (!hasDry)
                {
                    return new RaonDecision
                    {
                        fromLlm = false,
                        action = "celebrate",
                        plotX = -1,
                        plotY = -1,
                        speech = "Wszystkie zasiane grządki są już mokre! Plum!"
                    };
                }

                return new RaonDecision
                {
                    fromLlm = false,
                    action = targetX >= 0 ? "water_plot" : "water_nearest",
                    plotX = targetX,
                    plotY = targetY,
                    speech = targetX == 0 ? "Biegnę podlać lewą stronę!" :
                             targetX == 3 ? "Już lecę na prawą stronę!" :
                                            "Plum! Już biegnę podlewać grządki!"
                };
            }

            if (low.Contains("chodź") || low.Contains("chodz") || low.Contains("za mną") || low.Contains("za mna") || low.Contains("follow"))
            {
                return new RaonDecision
                {
                    fromLlm = false,
                    action = "follow_player",
                    plotX = -1,
                    plotY = -1,
                    speech = "Tuż za Tobą! Prowadź na polanę!"
                };
            }

            if (low.Contains("odpocz") || low.Contains("stój") || low.Contains("stoj") || low.Contains("śpij") || low.Contains("spij") || low.Contains("rest"))
            {
                return new RaonDecision
                {
                    fromLlm = false,
                    action = "rest",
                    plotX = -1,
                    plotY = -1,
                    speech = "Uff, mała drzemka na słonecznej trawie..."
                };
            }

            if (low.Contains("brawo") || low.Contains("super") || low.Contains("dobry") || low.Contains("święt") || low.Contains("kocham") || low.Contains("dzięk"))
            {
                return new RaonDecision
                {
                    fromLlm = false,
                    action = "celebrate",
                    plotX = -1,
                    plotY = -1,
                    speech = "Jej! Dziękuję! Najlepsza polana na świecie!"
                };
            }

            return new RaonDecision
            {
                fromLlm = false,
                action = "idle",
                plotX = -1,
                plotY = -1,
                speech = $"Plum! Jestem {_worker.creatureName}. Powiedz: podlej, chodź lub odpocznij!"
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
