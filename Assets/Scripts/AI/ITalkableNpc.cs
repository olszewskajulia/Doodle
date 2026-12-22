using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Doodle.AI
{
    [Serializable]
    public struct ChatLogEntry
    {
        public string speaker;
        public string message;
        public bool isPlayer;
        public bool fromLlm;
        public string actionTag;

        public ChatLogEntry(string speaker, string message, bool isPlayer, bool fromLlm, string actionTag = "")
        {
            this.speaker = speaker;
            this.message = message;
            this.isPlayer = isPlayer;
            this.fromLlm = fromLlm;
            this.actionTag = actionTag;
        }
    }

    public interface ITalkableNpc
    {
        string DisplayName { get; }
        string RoleSubtitle { get; }
        Transform TalkTransform { get; }
        float TalkRange { get; }
        bool IsThinking { get; }
        string[] QuickPrompts { get; }
        IReadOnlyList<ChatLogEntry> History { get; }

        void OnConversationStarted(Transform listener);
        void OnConversationEnded();
        Task<string> SendPlayerMessageAsync(string message);
    }
}
