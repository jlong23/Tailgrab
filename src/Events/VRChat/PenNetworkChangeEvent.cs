namespace Tailgrab.Events.VRChat
{
    public class PenNetworkChangeEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PenNetworkChange;
        public string DisplayName { get; init; }
        public string PenColor { get; init; }
        public bool IsFrom { get; init; }


        public PenNetworkChangeEvent(string displayName, string penColor, bool from )
        {
            DisplayName = displayName;
            PenColor = penColor;
            IsFrom = from;
        }
    }
}
