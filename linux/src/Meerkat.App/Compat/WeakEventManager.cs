// The one helper of WPF the shared page of the machines asks for.
using System.Reflection;

namespace System.Windows;

/// <summary>
/// Subscribes to an event without keeping the subscriber alive: the machines live as long as Meerkat, the
/// page that listens to them only as long as the settings window.
/// </summary>
internal static class WeakEventManager<TEventSource, TEventArgs>
    where TEventSource : class
    where TEventArgs : EventArgs
{
    public static void AddHandler(TEventSource source, string eventName, EventHandler<TEventArgs> handler)
    {
        var @event = typeof(TEventSource).GetEvent(eventName)
            ?? throw new ArgumentException($"There is no event '{eventName}'.", nameof(eventName));
        var subscription = new Subscription(source, @event, handler);
        @event.AddEventHandler(source, subscription.Delegate);
    }

    private sealed class Subscription
    {
        private readonly WeakReference<object> _subscriber;
        private readonly MethodInfo _method;
        private readonly TEventSource _source;
        private readonly EventInfo _event;

        public Subscription(TEventSource source, EventInfo @event, EventHandler<TEventArgs> handler)
        {
            ArgumentNullException.ThrowIfNull(handler.Target);
            _subscriber = new WeakReference<object>(handler.Target);
            _method = handler.Method;
            _source = source;
            _event = @event;
            Delegate = Delegate.CreateDelegate(@event.EventHandlerType!, this, nameof(OnRaised));
        }

        public Delegate Delegate { get; }

        private void OnRaised(object? sender, TEventArgs e)
        {
            if (_subscriber.TryGetTarget(out var subscriber))
            {
                _method.Invoke(subscriber, BindingFlags.DoNotWrapExceptions, binder: null, [sender, e], culture: null);
            }
            else
            {
                _event.RemoveEventHandler(_source, Delegate);
            }
        }
    }
}
