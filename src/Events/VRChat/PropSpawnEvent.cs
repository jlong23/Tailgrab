using Tailgrab.Models;

namespace Tailgrab.Events.VRChat
{
    public class PropSpawnedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PropSpawned;
        public string PropId { get; init; }
        public string UserId { get; init; }
        public DateTime SpawnedAt { get; init; }
        public ImageEvaluation ImageEvaluation { get; set; } = new ImageEvaluation();

        public PropSpawnedEvent(string propId, string userId, DateTime spawnedAt)
        {
            PropId = propId  ;
            UserId = userId;
            SpawnedAt = spawnedAt;
        }
    }
}
