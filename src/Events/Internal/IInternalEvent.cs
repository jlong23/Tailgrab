namespace Tailgrab.Events.Internal
{
    public interface IInternalEvent : ITailgrabEvent
    {        
        public abstract InternalEventType InternalType { get; }
    }

    public enum InternalEventType
    {
        PrintAIEvaluation,
        StickerAIEvaluation,
        EmojiAIEvaluation,
        UserBIOAIEvaluation,
        UserLoadedFully
    }
}
