namespace Tailgrab.Events.VRChat
{
    public class VTKGroupModerationEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.VTKGroupModeration;
        public string DisplayName { get; init; }
        public string InitiatedByDisplayName { get; init; }

        public VTKGroupModerationEvent(string displayName, string initiatedByDisplayName)
        {
            DisplayName = displayName;
            InitiatedByDisplayName = initiatedByDisplayName;
        }
    }
}
