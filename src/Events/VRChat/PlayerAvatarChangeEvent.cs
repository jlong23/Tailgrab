namespace Tailgrab.Events.VRChat
{
    public class PlayerAvatarChangeEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerAvatarChange;
        public string DisplayName { get; init; }
        public string AvatarName { get; init; }

        public PlayerAvatarChangeEvent(string displayName, string avatarName)
        {
            DisplayName = displayName;
            AvatarName = avatarName;
        }
    }
}
