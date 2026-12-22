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
    /// Advanced always-on KRAFTON Raon LLM brain for Kroplik.
    /// Tracks live Energy, Mood, Bond, multi-turn conversation history, spontaneous autonomous
    /// thoughts, and rich action execution (water_nearest, water_all, water_plot, follow_player,
    /// goto_chest, goto_guide, rest, celebrate, idle).
    /// </summary>
    [RequireComponent(typeof(CreatureWorker))]
    public class CreatureLlmBrain : MonoBehaviour, ITalkableNpc
    {
        [Header("Persona")]
        [TextArea(2, 5)]
        public string personalityPrompt =
            "Jesteś Kroplik — uroczy, ciekawy świata wodny stworek-pomocnik na słonecznej polanie. Mówisz wyłącznie naturalnie po polsku, ciepło i zwięźle (1–2 krótkie zdania).";

        [Header("References")]
        public CreatureSpeechBubble speechBubble;
        public float talkRange = 3.2f;

        [Header("Living Needs")]
        [Range(0f, 100f)] public float energy = 92f;
        [Range(0f, 100f)] public float bond = 35f;

        public string DisplayName => _worker != null ? _worker.creatureName : "Kroplik";
        public string RoleSubtitle => $"Wodny pomocnik • Energia {Mathf.RoundToInt(energy)}% • Nastrój: {CurrentMood} • Więź {Mathf.RoundToInt(bond)}%";
        public Transform TalkTransform => transform;
        public float TalkRange => talkRange;
        public bool IsThinking { get; private set; }
        public string CurrentMood => energy < 28f ? "Zmęczony" : (_worker != null && _worker.State == CreatureState.Watering ? "Skupiony" : (bond >= 60f ? "Zachwycony" : "Wesoły"));
        public string[] QuickPrompts => new[] { "Podlej wszystkie suche grządki!", "Chodź za mną!", "Jak się dzisiaj czujesz?", "Odpocznij chwilę" };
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
                "Plum! Jestem Kroplik! Podejdź bliżej, możemy pogadać albo wydaj mi polecenie na polanie!",
                isPlayer: false,
                fromLlm: false));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            var gm = GameManager.Instance;
            if (gm == null || gm.State != GameState.Playing) return;

            // Update living energy continuously
            if (_worker.State == CreatureState.Watering || _worker.State == CreatureState.MovingToPlot)
            {
                energy = Mathf.Clamp(energy - dt * 1.4f, 5f, 100f);
            }
            else if (_worker.State == CreatureState.Resting || _worker.State == CreatureState.Idle)
            {
                energy = Mathf.Clamp(energy + dt * 4.5f, 5f, 100f);
            }

            // Continuous autonomous Raon thinking when online & not currently in player conversation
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
                return new RaonDecision { fromLlm = false, action = "idle", plotX = -1, plotY = -1, speech = "Plum?" };
            }

            _history.Add(new ChatLogEntry("Ty", playerMessage.Trim(), isPlayer: true, fromLlm: false));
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

                ApplyDecision(finalDecision, keepListeningIfIdle: gm != null && gm.ActiveTalkTarget == (ITalkableNpc)this);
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
                    "Spójrz na aktualny stan polany i swoją energię. Zdecyduj, co teraz zrobisz i powiedz krótką, uroczą myśl po polsku.",
                    isAutonomous: true);
                RaonDecision? llmDecision = await gm.raonClient.RequestCreatureDecisionAsync(messages);
                if (llmDecision.HasValue)
                {
                    ApplyDecision(llmDecision.Value, keepListeningIfIdle: false);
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
            sys.AppendLine("Zawsze odpowiadaj WYŁĄCZNIE poprawnym obiektem JSON bez żadnego tekstu przed ani po:");
            sys.AppendLine("{\"action\":\"water_nearest|water_all|water_plot|follow_player|goto_chest|goto_guide|rest|celebrate|idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Krótka naturalna odpowiedź po polsku\"}");
            sys.AppendLine("Akcje:");
            sys.AppendLine("- water_nearest: podlej najbliższą suchą zasianą grządkę");
            sys.AppendLine("- water_all: podlej po kolei wszystkie suche zasiane grządki");
            sys.AppendLine("- water_plot: podlej konkretną grządkę (plotX: 0..3 od lewej, plotY: 0..2 od dołu)");
            sys.AppendLine("- follow_player: chodź radośnie za graczem");
            sys.AppendLine("- goto_chest: pobiegnij do skrzyni na plony");
            sys.AppendLine("- goto_guide: pobiegnij przywitać się z Przewodnikiem Bartkiem");
            sys.AppendLine("- rest: zrób krótką drzemkę i zregeneruj energię");
            sys.AppendLine("- celebrate: podskocz z radości i pokaż serduszko");
            sys.AppendLine("- idle: zwykła rozmowa bez zmiany zadania");
            list.Add(new RaonChatMessage("system", sys.ToString()));

            // Concise Polish few-shot examples to anchor natural Polish + strict JSON on Raon-1-nano
            list.Add(new RaonChatMessage("user", "[STAN: energia=90%, suche_zasiane=2 [(0,0),(1,0)]]\n[GRACZ] Podlej lewą stronę, proszę!"));
            list.Add(new RaonChatMessage("assistant", "{\"action\":\"water_plot\",\"plotX\":0,\"plotY\":0,\"speech\":\"Plum! Już biegnę podlać lewą grządkę!\"}"));
            list.Add(new RaonChatMessage("user", "[STAN: energia=85%, suche_zasiane=0]\n[GRACZ] Jak się dzisiaj czujesz, Kropliku?"));
            list.Add(new RaonChatMessage("assistant", "{\"action\":\"idle\",\"plotX\":-1,\"plotY\":-1,\"speech\":\"Czuję się świetnie! Słońce grzeje, a nasze grządki pięknie rosną!\"}"));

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
            if (gm == null || gm.farmGrid == null) return "[STAN: brak danych]";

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
            sb.Append($"[STAN: energia={Mathf.RoundToInt(energy)}%, nastrój={CurrentMood}, więź={Mathf.RoundToInt(bond)}%, ");
            sb.Append($"skrzynia={gm.StoredCrops}/{gm.goalCrops}, koszyk={gm.CarriedCrops}, ");
            sb.Append($"suche_zasiane={dryCount}");
            if (dryCoords.Count > 0) sb.Append(" [" + string.Join(",", dryCoords) + "]");
            sb.Append($", dojrzałe={matureCount}]");
            return sb.ToString();
        }

        private void ApplyDecision(RaonDecision decision, bool keepListeningIfIdle)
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
                    if (!keepListeningIfIdle)
                    {
                        _worker.motion?.TriggerActionPop(0.75f);
                    }
                    else
                    {
                        _worker.motion?.TriggerActionPop(0.65f);
                    }
                    break;
            }

            speechBubble?.Show(DisplayName, decision.speech, decision.fromLlm, 5.2f);
            GameManager.Instance?.cozyAudio?.PlayPlant(transform.position);
        }

        private RaonDecision EvaluateOfflineFallback(string msg)
        {
            string low = msg.ToLowerInvariant();

            if (low.Contains("wszystk") && (low.Contains("podlej") || low.Contains("grządk") || low.Contains("wod")))
            {
                return new RaonDecision { fromLlm = false, action = "water_all", plotX = -1, plotY = -1, speech = "Plum! Zrobię obchód i podleję wszystkie suche grządki!" };
            }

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
                    return new RaonDecision { fromLlm = false, action = "celebrate", plotX = -1, plotY = -1, speech = "Wszystkie zasiane grządki są już mokre! Zasiej nowe, a pomogę!" };
                }

                return new RaonDecision
                {
                    fromLlm = false,
                    action = targetX >= 0 ? "water_plot" : "water_nearest",
                    plotX = targetX,
                    plotY = targetY,
                    speech = targetX == 0 ? "Biegnę podlać lewą stronę!" :
                             targetX == 3 ? "Już lecę na prawą stronę!" :
                                            "Plum! Już biegnę podlewać!"
                };
            }

            if (low.Contains("skrzyn") || low.Contains("chest"))
            {
                return new RaonDecision { fromLlm = false, action = "goto_chest", plotX = -1, plotY = -1, speech = "Pokażę Ci skrzynię na plony! Chodź!" };
            }

            if (low.Contains("bart") || low.Contains("przewodnik") || low.Contains("tutorial") || low.Contains("npc"))
            {
                return new RaonDecision { fromLlm = false, action = "goto_guide", plotX = -1, plotY = -1, speech = "Biegnę przywitać się z Przewodnikiem Bartkiem!" };
            }

            if (low.Contains("chodź") || low.Contains("chodz") || low.Contains("za mną") || low.Contains("za mna") || low.Contains("follow"))
            {
                return new RaonDecision { fromLlm = false, action = "follow_player", plotX = -1, plotY = -1, speech = "Tuż za Tobą! Prowadź na polanę!" };
            }

            if (low.Contains("odpocz") || low.Contains("stój") || low.Contains("stoj") || low.Contains("śpij") || low.Contains("rest"))
            {
                return new RaonDecision { fromLlm = false, action = "rest", plotX = -1, plotY = -1, speech = "Uff, krótka drzemka na ciepłej trawie..." };
            }

            if (low.Contains("brawo") || low.Contains("super") || low.Contains("dobry") || low.Contains("święt") || low.Contains("kocham") || low.Contains("dzięk"))
            {
                return new RaonDecision { fromLlm = false, action = "celebrate", plotX = -1, plotY = -1, speech = "Jej! Dziękuję! Bardzo lubię pracować z Tobą!" };
            }

            return new RaonDecision
            {
                fromLlm = false,
                action = "idle",
                plotX = -1,
                plotY = -1,
                speech = $"Plum! Mam {Mathf.RoundToInt(energy)}% energii i jestem {CurrentMood.ToLowerInvariant()}. Powiedz, w czym pomóc!"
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
            while (_history.Count > 24)
            {
                _history.RemoveAt(0);
            }
        }
    }
}
