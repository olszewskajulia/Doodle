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
    /// Interactive Tutorial Guide NPC ("Guide Rowan") powered by the embedded KRAFTON Raon-1-nano LLM.
    /// Knows all controls, farming rules, Droplet commands, and real-time player progress.
    /// </summary>
    public class TutorialNpcBrain : MonoBehaviour, ITalkableNpc
    {
        [Header("Identity")]
        public string npcName = "Guide Rowan";
        public float talkRange = 3.2f;

        [Header("Visuals")]
        public ProceduralMotion motion;
        public CreatureSpeechBubble speechBubble;
        public Transform guideIconRoot;
        public GameObject highlightRing;

        public string DisplayName => npcName;
        public string RoleSubtitle => "Clearing Mentor • Ask me anything about the farm";
        public Transform TalkTransform => transform;
        public float TalkRange => talkRange;
        public bool IsThinking { get; private set; }
        public string[] QuickPrompts => new[]
        {
            "What should I do next?",
            "How do Droplet & Sproutling work?",
            "How do crops & chest work?"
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
                "Welcome to Sunberry Clearing! I'm Rowan — ask me anytime about controls, growing crops, or commanding Droplet and Sproutling.",
                isPlayer: false,
                fromLlm: false));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            motion?.TickMotion(0f, 0f, dt);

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

            _history.Add(new ChatLogEntry("You", playerMessage.Trim(), isPlayer: true, fromLlm: false));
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
                    reply = await gm.raonClient.RequestTextReplyAsync(messages, maxTokensOverride: 160);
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
                while (_history.Count > 40) _history.RemoveAt(0);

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
            sys.AppendLine("You are Guide Rowan, a warm, friendly mentor and tutorial NPC in the cozy 3D farming game 'Doodle: Sunberry Clearing'.");
            sys.AppendLine("Reply in natural, clear, friendly English (2-3 concise sentences, plain text only, no markdown or JSON).");
            sys.AppendLine("Exact game rules you know:");
            sys.AppendLine("- Controls: WASD or Arrow keys to move. Press E, Space, or Left Click to till/plant/water/harvest plots, store crops in the chest, or talk when standing close to Droplet, Sproutling, or Rowan. Press T to chat nearby. Press ESC to close chat or pause.");
            sys.AppendLine("- Crop lifecycle: Empty grass -> Tilled soil -> Planted seeds -> Watered dark soil -> Ripe golden Sunberries -> Stored in the wooden Storage Chest.");
            sys.AppendLine("- Both companion creatures are strictly command-only: they wait peacefully until you walk up, open chat, and give them an order!");
            sys.AppendLine("- Droplet (blue water companion): waters dry planted plots on command ('water the left plot', 'water all plots', 'follow me', 'go to the chest', 'rest').");
            sys.AppendLine("- Sproutling (green harvest companion): plants seeds on tilled or empty plots and harvests ripe Sunberries straight into the wooden Storage Chest on command ('plant all plots', 'harvest all ripe Sunberries', 'plant and harvest everything', 'follow me').");
            sys.AppendLine("- Phase 1 Goal: store 6 ripe Sunberries in the wooden Storage Chest on the right side of the garden bed.");
            list.Add(new RaonChatMessage("system", sys.ToString()));

            list.Add(new RaonChatMessage("user", "[PROGRESS: chest=0/6, basket=0, empty=6, tilled=2, dry_planted=2, watered=0, ripe=2]\n[QUESTION] What should I do next?"));
            list.Add(new RaonChatMessage("assistant", "You have two helpful companions waiting for orders! Tell Sproutling to plant the tilled plots or harvest the ripe Sunberries straight into the chest, and ask Droplet to water your dry planted plots. You can also tend any plot yourself with E."));
            list.Add(new RaonChatMessage("user", "[PROGRESS: chest=2/6, basket=2, empty=6, tilled=2, dry_planted=0, watered=2, ripe=2]\n[QUESTION] What do I do with the crops in my basket?"));
            list.Add(new RaonChatMessage("assistant", "You're carrying 2 Sunberries right now! Walk over to the wooden Storage Chest on the right side of the garden and press E to store them — or ask Sproutling to harvest the remaining ripe berries for you."));

            for (int i = 0; i < _memory.Count; i++)
            {
                list.Add(_memory[i]);
            }

            list.Add(new RaonChatMessage("user", $"{BuildProgressSnapshot()}\n[QUESTION] {question}"));
            return list;
        }

        private string BuildProgressSnapshot()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.farmGrid == null) return "[PROGRESS: unknown]";

            int empty = gm.farmGrid.CountPlotsInState(PlotState.Empty);
            int tilled = gm.farmGrid.CountPlotsInState(PlotState.Tilled);
            int planted = gm.farmGrid.CountPlotsInState(PlotState.Planted);
            int watered = gm.farmGrid.CountPlotsInState(PlotState.Watered);
            int mature = gm.farmGrid.CountPlotsInState(PlotState.Mature);
            return $"[PROGRESS: chest={gm.StoredCrops}/{gm.goalCrops}, basket={gm.CarriedCrops}, empty={empty}, tilled={tilled}, dry_planted={planted}, watered={watered}, ripe={mature}]";
        }

        private string EvaluateOfflineGuideAnswer(string q)
        {
            string low = q.ToLowerInvariant();
            var gm = GameManager.Instance;

            if (low.Contains("control") || low.Contains("key") || low.Contains("move"))
            {
                return "Use WASD or Arrow keys to move. Press E (or Left Click) to tend plots, store crops in the chest, or start a chat when standing near Droplet, Sproutling, or me. Press T to chat nearby and ESC to close chat or pause.";
            }

            if (low.Contains("sprout") || low.Contains("plant") || low.Contains("harvest") || low.Contains("droplet") || low.Contains("creature") || low.Contains("command"))
            {
                return "Both companions wait for your orders! Tell Droplet to water dry planted plots, and tell Sproutling to plant seeds or harvest ripe Sunberries straight into the wooden Storage Chest. Walk up to either one and press E or T to chat.";
            }

            if (low.Contains("chest") || low.Contains("crop") || low.Contains("farm") || low.Contains("sunberr"))
            {
                return "Each plot goes through 5 stages: Empty -> Tilled -> Planted -> Watered -> Ripe golden Sunberries! You can do it yourself with E, or command Sproutling to plant & harvest into the chest while Droplet handles watering.";
            }

            if (gm != null && gm.CarriedCrops > 0)
            {
                return $"You're carrying {gm.CarriedCrops} Sunberries in your basket! Walk over to the wooden Storage Chest on the right side of the garden and press E to store them ({gm.StoredCrops}/{gm.goalCrops}).";
            }

            if (gm != null && gm.farmGrid != null && gm.farmGrid.CountPlotsInState(PlotState.Mature) > 0)
            {
                return "Golden Sunberries are ripe in the garden! Harvest them yourself with E, or walk over to Sproutling and tell him to harvest them straight into the Storage Chest.";
            }

            return "Walk up to Sproutling to order planting or harvesting, and tell Droplet to water dry planted plots! Both companions stay idle until you give them a command — store 6 Sunberries in the chest to complete Phase 1.";
        }

        private static string ShortenForBubble(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "...";
            return text.Length > 115 ? text.Substring(0, 112) + "..." : text;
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
