using Microsoft.UI.Dispatching;

namespace Gungun.Services.Hardware;

/// <summary>
/// A very small message bus for hardware level changes: publishers send a
/// <see cref="HardwareLevelChangedMessage"/>, subscribers are told on the UI thread.
/// </summary>
/// <remarks>
/// The app does not take a dependency on CommunityToolkit.Mvvm just for this, so this is the same
/// idea in one file: subscriptions are held by weak reference, so a window that forgets to
/// unsubscribe is collected rather than kept alive by the bus. Delivery is marshalled, because the
/// sender is the raw-input thread and the only subscriber is the notch.
/// </remarks>
internal sealed class HardwareLevelMessenger
{
    private readonly List<Subscription> _subscriptions = new();
    private readonly DispatcherQueue _dispatcher;

    internal HardwareLevelMessenger(DispatcherQueue dispatcher) => _dispatcher = dispatcher;

    /// <summary>Adds a handler for <paramref name="recipient"/>; a second call replaces the first.</summary>
    internal void Subscribe(object recipient, Action<HardwareLevelChangedMessage> handler)
    {
        lock (_subscriptions)
        {
            _subscriptions.RemoveAll(s => !s.IsAlive || ReferenceEquals(s.Recipient, recipient));
            _subscriptions.Add(new Subscription(recipient, handler));
        }
    }

    internal void Unsubscribe(object recipient)
    {
        lock (_subscriptions)
        {
            _subscriptions.RemoveAll(s => !s.IsAlive || ReferenceEquals(s.Recipient, recipient));
        }
    }

    /// <summary>Posts the message to every live subscriber, on the UI thread.</summary>
    internal void Send(HardwareLevelChangedMessage message)
    {
        var live = new List<Action<HardwareLevelChangedMessage>>();

        lock (_subscriptions)
        {
            _subscriptions.RemoveAll(s => !s.IsAlive);
            foreach (var subscription in _subscriptions)
            {
                live.Add(subscription.Handler);
            }
        }

        if (live.Count == 0)
        {
            return;
        }

        UiThread.Post(_dispatcher, () =>
        {
            foreach (var handler in live)
            {
                handler(message);
            }
        }, "hardware level changed");
    }

    private sealed class Subscription
    {
        private readonly WeakReference _recipient;

        internal Subscription(object recipient, Action<HardwareLevelChangedMessage> handler)
        {
            _recipient = new WeakReference(recipient);
            Handler = handler;
        }

        internal object? Recipient => _recipient.Target;

        internal bool IsAlive => _recipient.IsAlive;

        internal Action<HardwareLevelChangedMessage> Handler { get; }
    }
}
