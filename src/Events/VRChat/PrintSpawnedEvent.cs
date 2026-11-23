using Tailgrab.Models;

namespace Tailgrab.Events.VRChat
{
    public class PrintSpawnedEvent : IVRChatEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.VRChat;
        public VRChatEventType VRChatEventType => VRChatEventType.PrintSpawned;
        public string PrintId { get; init; }
        public DateTime SpawnedAt { get; init; }
        public ImageEvaluation ImageEvaluation { get; set; } = new ImageEvaluation();

        public PrintSpawnedEvent(string printId, DateTime spawnedAt)
        {
            PrintId = printId;
            SpawnedAt = spawnedAt;
        }
    }
}
