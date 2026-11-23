namespace Tailgrab.Events.VRChat
{
    public class PlayerNetworkEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PlayerNetwork;
        public string DisplayName { get; init; }
        public int NetworkId { get; init; }

        public PlayerNetworkEvent(string displayName, int networkId = 0)
        {
            DisplayName = displayName;
            NetworkId = networkId;
        }
    }
}
