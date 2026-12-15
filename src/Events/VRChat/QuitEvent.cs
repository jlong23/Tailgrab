namespace Tailgrab.Events.VRChat
{
    public class QuitEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.Quit;

        public bool LogChanges { get; init; }

        public QuitEvent(bool logChanges = true)
        {
            LogChanges = logChanges;
        }
    }
}
