namespace Tailgrab.Events.VRChat
{
    public class PlayerGroupModerationEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerGroupModeration;
        public string DisplayName { get; init; }
        public string ModerationType { get; init; }

        public PlayerGroupModerationEvent(string displayName, string moderationType)
        {
            DisplayName = displayName;
            ModerationType = moderationType;
        }
    }
}
