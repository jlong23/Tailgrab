namespace Tailgrab.Events.VRChat
{
    public class StickerSpawnedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.StickerSpawned;
        public string UserId { get; init; }
        public string InventoryId { get; init; }
        public string ItemName { get; init; }
        public string ItemImageUrl { get; init; }

        public StickerSpawnedEvent(string userId, string inventoryId, string itemName, string itemImageUrl)
        {
            UserId = userId;
            InventoryId = inventoryId;
            ItemName = itemName;
            ItemImageUrl = itemImageUrl;
        }
    }
}
