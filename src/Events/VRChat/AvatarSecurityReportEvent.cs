namespace Tailgrab.Events.VRChat
{
    public class AvatarSecurityReportEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.AvatarSecurityChange;

        public string SecurityURI { get; init; }

        public AvatarSecurityReportEvent(string securityURI)
        {
            SecurityURI = securityURI;
        }
    }
}
