namespace Tailgrab.Events.VRChat
{
    public class PlayerDeselectedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerDeselected;

        public string UserId { get; init; }
        public string DisplayName { get; init; }

        public PlayerDeselectedEvent(string userId, string displayName)
        {
            UserId = userId;
            DisplayName = displayName;
        }
    }
}
