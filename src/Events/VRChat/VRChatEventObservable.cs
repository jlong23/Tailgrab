namespace Tailgrab.Events.VRChat
{
    public class VRChatEventObservable : IObservable<IVRChatEvent>
    {
        private readonly List<IObserver<IVRChatEvent>> _observers;
        public VRChatEventObservable()
        {
            _observers = new List<IObserver<IVRChatEvent>>();
        }

        public IDisposable Subscribe(IObserver<IVRChatEvent> observer)
        {
            if (!_observers.Contains(observer))
            {
                _observers.Add(observer);
            }
            return new Unsubscriber(_observers, observer);
        }

        public void Notify(IVRChatEvent vrChatEvent)
        {
            foreach (var observer in _observers)
            {
                observer.OnNext(vrChatEvent);
            }
        }

        private class Unsubscriber : IDisposable
        {
            private readonly List<IObserver<IVRChatEvent>> _observers;
            private readonly IObserver<IVRChatEvent> _observer;
            public Unsubscriber(List<IObserver<IVRChatEvent>> observers, IObserver<IVRChatEvent> observer)
            {
                _observers = observers;
                _observer = observer;
            }
            public void Dispose()
            {
                if (_observer != null && _observers.Contains(_observer))
                {
                    _observers.Remove(_observer);
                }
            }
        }
    }
}
