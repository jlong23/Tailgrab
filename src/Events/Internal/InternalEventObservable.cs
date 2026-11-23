using System;
using System.Collections.Generic;
using System.Text;

namespace Tailgrab.Events.Internal
{
    public class InternalEventObservable : IObservable<IInternalEvent>
    {
        private readonly List<IObserver<IInternalEvent>> _observers;

        public InternalEventObservable()
        {
            _observers = new List<IObserver<IInternalEvent>>();
        }

        public IDisposable Subscribe(IObserver<IInternalEvent> observer)
        {
            if (!_observers.Contains(observer))
            {
                _observers.Add(observer);
            }
            return new Unsubscriber(_observers, observer);
        }

        public void Notify(IInternalEvent internalEvent)
        {
            foreach (var observer in _observers)
            {
                observer.OnNext(internalEvent);
            }
        }

        private class Unsubscriber : IDisposable
        {
            private readonly List<IObserver<IInternalEvent>> _observers;
            private readonly IObserver<IInternalEvent> _observer;
            public Unsubscriber(List<IObserver<IInternalEvent>> observers, IObserver<IInternalEvent> observer)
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
