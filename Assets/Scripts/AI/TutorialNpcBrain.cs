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
    /// Interactive Tutorial Guide NPC ("Przewodnik Bartek") powered by the embedded KRAFTON Raon LLM.
    /// Knows all game mechanics, controls, Kroplik commands, and live farm progress so players can
    /// walk up to him at any time and ask questions naturally in Polish.
    /// </summary>
    public class TutorialNpcBrain : MonoBehaviour, ITalkableNpc
    {
        [Header("Identity")]
        public string npcName = "Przewodnik Bartek";
        public float talkRange = 3.2f;

        [Header("Visuals")]
        public ProceduralMotion motion;
        public CreatureSpeechBubble speechBubble;
        public Transform guideIconRoot;
        public GameObject highlightRing;

        public string DisplayName => npcName;
        public string RoleSubtitle => "Mentor polany • Zapytaj o dowolną mechanikę gry";
        public Transform TalkTransform => transform;
        public float TalkRange => talkRange;
        public bool IsThinking { get; private set; }
        public string[] QuickPrompts => new[]
        {
            "Co mam teraz zrobić?",
            "Jak wydawać polecenia Kroplikowi?",
            "Jak działa uprawa i skrzynia?"
        };
        public IReadOnlyList<ChatLogEntry> History => _history;

        public string LastReply { get; private set; } = string.Empty;
        public bool LastResponseFromLlm { get; private set; }

        private readonly List<RaonChatMessage> _memory = new List<RaonChatMessage>();
        private readonly List<ChatLogEntry> _history = new List<ChatLogEntry>();
        private const int MaxMemoryTurns = 8;
        private Transform _lookTarget;

        private void Awake()
        {
            SetHighlighted(false);
            _history.Add(new ChatLogEntry(
                npcName,
                "Witaj na słonecznej polanie! Jestem Bartek — możesz mnie w każdej chwili zapytać o uprawę, sterowanie albo jak rozmawiać z Kroplikiem.",
                isPlayer: false,
                fromLlm: false));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            motion?.TickMotion(0f, 0f, dt);

            // Gently face nearby player or active conversation partner
            Transform target = _lookTarget;
            if (target == null && GameManager.Instance != null && GameManager.Instance.player != null)
            {
                float dist = Vector3.Distance(transform.position, GameManager.Instance.player.transform.position);
                if (dist <= 5.5f) target = GameManager.Instance.player.transform;
            }

            if (target != null)
            {
                Vector3 dir = target.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized), 5f * dt);
                }
            }

            if (guideIconRoot != null && Camera.main != null)
            {
                guideIconRoot.forward = Camera.main.transform.forward;
                float bob = Mathf.Sin(Time.time * 2.6f) * 0.06f;
                Vector3 p = guideIconRoot.localPosition;
                guideIconRoot.localPosition = new Vector3(p.x, 2.05f + bob, p.z);
            }
        }

        public void SetHighlighted(bool active)
        {
            if (highlightRing != null && highlightRing.activeSelf != active)
            {
                highlightRing.SetActive(active);
            }
        }

        public void OnConversationStarted(Transform listener)
        {
            _lookTarget = listener;
            motion?.TriggerActionPop(0.75f);
        }

        public void OnConversationEnded()
        {
            _lookTarget = null;
        }

        public async Task<string> SendPlayerMessageAsync(string playerMessage)
        {
            if (string.IsNullOrWhiteSpace(playerMessage)) return string.Empty;

            _history.Add(new ChatLogEntry("Ty", playerMessage.Trim(), isPlayer: true, fromLlm: false));
            IsThinking = true;
            speechBubble?.Show(npcName, "...", false, 10f);

            try
            {
                var gm = GameManager.Instance;
                string reply = null;
                bool fromLlm = false;

                if (gm != null && gm.raonClient != null && gm.raonClient.LlmEnabled)
                {
                    var messages = BuildPromptMessages(playerMessage);
                    reply = await gm.raonClient.RequestTextReplyAsync(messages, maxTokensOverride: 170);
                    fromLlm = !string.IsNullOrWhiteSpace(reply);
                }

                if (string.IsNullOrWhiteSpace(reply))
                {
                    reply = EvaluateOfflineGuideAnswer(playerMessage);
                    fromLlm = false;
                }

                LastReply = reply;
                LastResponseFromLlm = fromLlm;

                RecordMemory(playerMessage, reply);
                _history.Add(new ChatLogEntry(npcName, reply, isPlayer: false, fromLlm: fromLlm));
                while (_history.Count > 24) _history.RemoveAt(0);

                motion?.TriggerActionPop(0.8f);
                speechBubble?.Show(npcName, ShortenForBubble(reply), fromLlm, 5.5f);
                gm?.cozyAudio?.PlayUiClick();
                return reply;
            }
            finally
            {
                IsThinking = false;
            }
        }

        private List<RaonChatMessage> BuildPromptMessages(string question)
        {
            var list = new List<RaonChatMessage>(MaxMemoryTurns * 2 + 5);
            var sys = new StringBuilder();
            sys.AppendLine("Jesteś Przewodnik Bartek — serdeczny, doświadczony mentor i samouczek w grze 'Doodle: Polana Stworków'.");
            sys.AppendLine("Odpowiadaj wyłącznie po polsku, naturalnie, pomocnie i zwięźle (2–3 krótkie zdania, bez JSON i bez markdown).");
            sys.AppendLine("Zasady gry, które znasz na pamięć:");
            sys.AppendLine("- Ruch: WASD lub strzałki. Interakcja z grządką/skrzynią/NPC: E, Spacja lub lewy klik.");
            sys.AppendLine("- Rozmowa: podejdź do Kroplika lub Bartka i naciśnij E lub T (albo kliknij postać). ESC zamyka czat lub otwiera pauzę.");
            sys.AppendLine("- Cykl grządki: Puste (trawa) -> Zaorane -> Zasiane (nasionka) -> Podlane (ciemna ziemia, rośnie automatycznie) -> Dojrzałe (złote Słoneczki do zbioru).");
            sys.AppendLine("- Kroplik to Twój autonomiczny stworek wodny: sam podlewa suche zasiane grządki, ma energię i nastrój. W czacie możesz mu kazać np. podlać lewą stronę, podlać wszystkie, chodzić za Tobą, pokazać skrzynię albo odpocząć.");
            sys.AppendLine("- Cel Fazy 1: zbierz 6 dojrzałych Słoneczek do koszyka i złóż je w drewnianej Skrzyni na plony po prawej stronie polany.");
            list.Add(new RaonChatMessage("system", sys.ToString()));

            // Few-shot examples to anchor warm, concise Polish tutorial guidance
            list.Add(new RaonChatMessage("user", "[POSTĘP: skrzynia=0/6, koszyk=0, puste=8, zaorane=1, suche_zasiane=2, podlane=1, dojrzałe=0]\n[PYTANIE] Co mam teraz zrobić?"));
            list.Add(new RaonChatMessage("assistant", "Podejdź do grządki i naciśnij E, aby zaorać i zasiać Słoneczki — Kroplik sam podleje suche zasiane pola! Gdy urosną złote owoce, zbierz je klawiszem E i zanieś do drewnianej skrzyni po prawej."));
            list.Add(new RaonChatMessage("user", "[POSTĘP: skrzynia=2/6, koszyk=2, puste=6, zaorane=2, suche_zasiane=0, podlane=2, dojrzałe=2]\n[PYTANIE] Co mam zrobić z owocami w koszyku?"));
            list.Add(new RaonChatMessage("assistant", "Masz już 2 Słoneczki w koszyku! Podejdź do drewnianej Skrzyni na plony po prawej stronie polany i naciśnij E, żeby je zmagazynować — brakuje Ci już tylko 4 do celu Fazy 1."));

            for (int i = 0; i < _memory.Count; i++)
            {
                list.Add(_memory[i]);
            }

            list.Add(new RaonChatMessage("user", $"{BuildProgressSnapshot()}\n[PYTANIE] {question}"));
            return list;
        }

        private string BuildProgressSnapshot()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.farmGrid == null) return "[POSTĘP: brak danych]";

            int empty = gm.farmGrid.CountPlotsInState(PlotState.Empty);
            int tilled = gm.farmGrid.CountPlotsInState(PlotState.Tilled);
            int planted = gm.farmGrid.CountPlotsInState(PlotState.Planted);
            int watered = gm.farmGrid.CountPlotsInState(PlotState.Watered);
            int mature = gm.farmGrid.CountPlotsInState(PlotState.Mature);
            return $"[POSTĘP: skrzynia={gm.StoredCrops}/{gm.goalCrops}, koszyk={gm.CarriedCrops}, puste={empty}, zaorane={tilled}, suche_zasiane={planted}, podlane={watered}, dojrzałe={mature}]";
        }

        private string EvaluateOfflineGuideAnswer(string q)
        {
            string low = q.ToLowerInvariant();
            var gm = GameManager.Instance;

            if (low.Contains("sterow") || low.Contains("klawisz") || low.Contains("jak chodz") || low.Contains("control"))
            {
                return "Poruszasz się WASD lub strzałkami. Klawisz E (lub klik) służy do pracy na grządce, włożenia plonów do skrzyni oraz rozmowy, gdy stoisz blisko mnie lub Kroplika. T również otwiera czat, a ESC go zamyka lub włącza pauzę.";
            }

            if (low.Contains("kroplik") || low.Contains("stworek") || low.Contains("stwork") || low.Contains("polecen") || low.Contains("komend"))
            {
                return "Kroplik to Twój wodny pomocnik! Sam podlewa zasiane grządki, a gdy podejdziesz do niego i otworzysz czat (E lub T), możesz kazać mu np. podlać lewą stronę, podlać wszystkie grządki, chodzić za Tobą, pokazać skrzynię albo odpocząć.";
            }

            if (low.Contains("skrzyn") || low.Contains("plon") || low.Contains("upraw") || low.Contains("grządk") || low.Contains("słonecz"))
            {
                return "Każda grządka przechodzi etapy: Pusta → Zaorana (E) → Zasiana (E) → Podlana (robi to Kroplik lub Ty klawiszem E) → Dojrzała Słoneczka! Zbierz dojrzałe owoce i zanieś je do drewnianej skrzyni po prawej — cel Fazy 1 to 6 plonów.";
            }

            if (gm != null && gm.CarriedCrops > 0)
            {
                return $"Masz teraz {gm.CarriedCrops} Słoneczki w koszyku! Podejdź do drewnianej skrzyni po prawej stronie grządek i naciśnij E, aby je zmagazynować ({gm.StoredCrops}/{gm.goalCrops}).";
            }

            if (gm != null && gm.farmGrid != null && gm.farmGrid.CountPlotsInState(PlotState.Mature) > 0)
            {
                return "Na polanie dojrzały już złote Słoneczki! Podejdź do nich, zbierz je klawiszem E i zanieś do skrzyni po prawej.";
            }

            return "Podejdź do pustej lub zaoranej grządki i naciśnij E, żeby zaorać i zasiać Słoneczki. Kroplik sam je podleje, a gdy urosną, zbierz je i wrzuć do skrzyni po prawej (cel: 6 plonów)!";
        }

        private static string ShortenForBubble(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "...";
            return text.Length > 110 ? text.Substring(0, 107) + "..." : text;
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
