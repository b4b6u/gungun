using System.Diagnostics;
using System.Net.Http;

namespace Gungun.Services;

/// <summary>
/// Watches every <see cref="HttpClient"/> request the process starts and logs a warning when the
/// destination is not a calendar provider, the support feed or the release page the updater reads. Gungun is local-only by design;
/// this makes an accidental telemetry, update or analytics call visible in gungun.log instead of
/// silent.
///
/// It is a tripwire, not a firewall: the request is not blocked. Blocking here would break the
/// calendar silently, while a warning names the host and keeps the unexpected call diagnosable.
/// </summary>
internal static class NetworkGuard
{
    /// <summary>Exactly the hosts the app is allowed to use; no suffix or wildcard matching.</summary>
    private static readonly string[] AllowedHosts =
    {
        "accounts.google.com",
        "oauth2.googleapis.com",
        "www.googleapis.com",
        "login.microsoftonline.com",
        "graph.microsoft.com",

        // The support page's figures: one static file the project's own site publishes. It
        // carries a month, a percentage and the public names Ko-fi already shows; nothing about
        // this machine leaves it.
        "getgungun.pages.dev",

        // The updater: GitHub's own API for "the newest release" and the assets it points at. A
        // download link is followed to whatever host GitHub redirects it to. Nothing about this
        // machine is sent beyond the user agent the check has always carried.
        "api.github.com",
        "github.com",
        "objects.githubusercontent.com",    };

    private static readonly object Gate = new();

    private static bool _started;
    private static Action<string> _warn = AppLogger.Log;

    /// <summary>
    /// Every HTTP listener in the process, subscribed once each. A process can hold more than one -
    /// the handler's own, and one a test creates to prove the wiring - and each carries only the
    /// events written to it, so keeping the newest alone meant a request written on the other went
    /// unseen. The subscriptions are not kept: the guard lives as long as the process, so nothing
    /// would ever dispose them.
    /// </summary>
    private static readonly HashSet<DiagnosticListener> Listeners = new();

    /// <summary>
    /// Subscribes once per process. Safe to call before any HttpClient exists: AllListeners
    /// replays existing listeners to a new subscriber. A sink given here is the one that is kept -
    /// App calls this once and pays for nothing else, and a later call asking for a different sink
    /// would make the guard's output depend on who started it last.
    /// </summary>
    internal static void Start(Action<string>? warn = null)
    {
        lock (Gate)
        {
            if (_started)
            {
                return;
            }

            _started = true;

            if (warn is not null)
            {
                _warn = warn;
            }

            DiagnosticListener.AllListeners.Subscribe(new ListenerObserver());
        }
    }

    /// <summary>True only for https requests to a calendar provider, the support feed or GitHub.</summary>
    internal static bool IsAllowed(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);

    internal static void Inspect(object? payload)
    {
        var request = payload as HttpRequestMessage ?? ReadRequest(payload);
        if (request?.RequestUri is not { } uri || IsAllowed(uri))
        {
            return;
        }

        // Host only: a URL can carry a query string, and this line goes to disk.
        _warn($"Network guard: unexpected request to {uri.Scheme}://{uri.Host} — only calendar providers and the support feed should be contacted.");
    }

    /// <summary>HttpClient's diagnostic payload is an anonymous <c>{ Request }</c> object.</summary>
    private static HttpRequestMessage? ReadRequest(object? payload)
    {
        if (payload is null)
        {
            return null;
        }

        try
        {
            return payload.GetType().GetProperty("Request")?.GetValue(payload) as HttpRequestMessage;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private sealed class ListenerObserver : IObserver<DiagnosticListener>
    {
        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name != "HttpHandlerDiagnosticListener")
            {
                return;
            }

            lock (Gate)
            {
                // Subscribed once per listener: OnNext can arrive twice for the same one, and a
                // second subscription would warn about the same request twice.
                if (Listeners.Add(listener))
                {
                    listener.Subscribe(new RequestObserver());
                }
            }
        }

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }

    private sealed class RequestObserver : IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (value.Key == "System.Net.Http.HttpRequestOut.Start")
            {
                Inspect(value.Value);
            }
        }

        public void OnError(Exception error)
        {
        }

        public void OnCompleted()
        {
        }
    }
}
