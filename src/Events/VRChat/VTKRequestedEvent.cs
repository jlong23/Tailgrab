namespace Tailgrab.Events.VRChat
{
    public class VTKRequestedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.VTKRequested;
        public string DisplayName { get; init; }

        public VTKRequestedEvent(string displayName)
        {
            DisplayName = displayName;
        }
    }
}
