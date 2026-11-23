using System;
using System.Collections.Generic;
using System.Text;

namespace Tailgrab.Events
{
    public interface ITailgrabEvent
    {
        public abstract TailgrabEventType EventType { get; }
    }

    public enum TailgrabEventType
    {
        VRChat,
        OSC,
        Audio,
        TTS,
        Internal
    }

}
