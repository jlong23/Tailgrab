using Tailgrab.Models;

namespace Tailgrab.Events.Internal
{
    public class PrintAIEvaluationEvent : IInternalEvent
    {
        public TailgrabEventType EventType => TailgrabEventType.Internal;
        public InternalEventType InternalType => InternalEventType.PrintAIEvaluation;
        public string PrintId { get; set; } = string.Empty;
        public ImageEvaluation EvaluationResult { get; set; } = new ImageEvaluation();
        public DateTime EvaluatedAt { get; set; } = DateTime.Now;

        public PrintAIEvaluationEvent(string printId, ImageEvaluation evaluationResult, DateTime evaluatedAt)
        {
            PrintId = printId;
            EvaluationResult = evaluationResult;
            EvaluatedAt = evaluatedAt;
        }

    }
}
