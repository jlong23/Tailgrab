namespace Tailgrab.Events.VRChat
{
    public class PlayerSelectedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerSelected;
        public string UserId { get; init; }
        public string DisplayName { get; init; }

        public PlayerSelectedEvent(string userId, string displayName)
        {
            UserId = userId;
            DisplayName = displayName;
        }
    }
}
