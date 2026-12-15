using Tailgrab.PlayerManagement;

namespace Tailgrab.Events.VRChat
{
    public class WorldChangedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.WorldChanged;
        public WorldInstanceInfo WorldInstanceInfo { get; init; }
        public bool LogChanges { get; init; }

        public WorldChangedEvent(WorldInstanceInfo worldInstanceInfo, bool logChanges = true)
        {
            WorldInstanceInfo = worldInstanceInfo;
            LogChanges = logChanges;
        }
    }
}
