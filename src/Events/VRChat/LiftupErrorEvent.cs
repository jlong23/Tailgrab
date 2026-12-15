namespace Tailgrab.Events.VRChat
{
    public class LiftupErrorEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.LiftupError;

        public bool LogChanges { get; init; }

        public LiftupErrorEvent(bool logChanges = true)
        {
            LogChanges = logChanges;
        }
    }
}
