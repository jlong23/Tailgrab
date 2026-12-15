namespace Tailgrab.Events.VRChat
{
    public class VTKInitiatedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.VTKInitiated;
        public string DisplayName { get; init; }

        public VTKInitiatedEvent(string displayName)
        {
            DisplayName = displayName;
        }
    }
}
