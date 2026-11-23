using Tailgrab.Clients.Ollama;
using Tailgrab.Models;

namespace Tailgrab.Events.Internal
{
    public class EmojiAIEvaluationEvent : IInternalEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.Internal;
        public InternalEventType InternalType => InternalEventType.EmojiAIEvaluation;
        public ImageReference ImageReference { get; set; } = new ImageReference();
        public ImageEvaluation EvaluationResult { get; set; } = new ImageEvaluation();
        public DateTime EvaluatedAt { get; set; } = DateTime.Now;

        public EmojiAIEvaluationEvent(ImageReference imageReference, ImageEvaluation evaluationResult, DateTime evaluatedAt)
        {
            ImageReference = imageReference;
            EvaluationResult = evaluationResult;
            EvaluatedAt = evaluatedAt;
        }
    }
}
