namespace Tailgrab.Events.VRChat
{
    public class PlayerModerationEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerModeration;
        public string UserId { get; init; }
        public string ModerationType { get; init; }

        public PlayerModerationEvent(string userId, string moderationType)
        {
            UserId = userId;
            ModerationType = moderationType;
        }
    }
}
