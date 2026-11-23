namespace Tailgrab.Events.VRChat
{
    public class PlayerAvatarUnpackEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerAvatarUnpack;
        public string AvatarName { get; init; }
        public string AuthorDisplayName { get; init; }

        public PlayerAvatarUnpackEvent(string authorDisplayName, string avatarName)
        {
            AvatarName = avatarName;
            AuthorDisplayName = authorDisplayName;
        }
    }
}
