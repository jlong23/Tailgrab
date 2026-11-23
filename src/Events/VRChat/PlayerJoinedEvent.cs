namespace Tailgrab.Events.VRChat
{
    public class PlayerJoinedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerJoined;
        public string UserId { get; init; }
        public string DisplayName { get; init; }
        public bool LogOutput { get; init; }

        public PlayerJoinedEvent(string userId, string displayName, bool logOutput)
        {
            UserId = userId;
            DisplayName = displayName;
            LogOutput = logOutput;
        }
    }
}
