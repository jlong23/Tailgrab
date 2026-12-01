using Tailgrab.Clients.Ollama;
using Tailgrab.Models;

namespace Tailgrab.Events.Internal
{
    public class UserLoadedFullyEvent : IInternalEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.Internal;
        public InternalEventType InternalType => InternalEventType.UserLoadedFully;
        public string UserId { get; set; }

        public UserLoadedFullyEvent(string userId)
        {
            UserId = userId;
        }
    }
}
