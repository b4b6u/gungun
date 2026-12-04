using System.Net;
using System.Text;
using Gungun.Services;

namespace Gungun.Pro.Mcp;

/// <summary>
/// The socket half of the MCP server: one loopback prefix, and the gates in front of the tools -
/// route, host, origin, token, method, body size - plus a deadline per request and a cap on how many
/// may be in flight.
/// </summary>
/// <remarks>
/// It knows nothing about tasks: <c>handle</c> is the JSON-RPC dispatcher it hands a body to. That
/// separation is the point - a test can start this on a spare port with a stub handler and speak to
/// it over a real connection, which is the only way to know the gates are really in front.
///
/// HttpListener rather than a socket with a hand-rolled parser: it binds a 127.0.0.1 prefix without
/// a URL reservation or elevation, and it does the request parsing properly.
/// </remarks>
internal sealed class McpHttpListener : IDisposable
{
    /// <summary>Largest body accepted, so a chunked upload cannot grow without bound.</summary>
    internal const int MaxBodyBytes = 1 << 20;

    private const string TooLargeResponse = "{\"error\":\"request body is too large\"}";

    /// <summary>How many requests may be in flight at once, so a local loop cannot pin the window.</summary>
    private const int MaxConcurrentRequests = 8;

    /// <summary>Longest a single request may take, including the wait for the dispatcher.</summary>
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Most of a refused body that is read and dropped before the connection closes. Enough to cover
    /// an ordinary overshoot; past it the connection is reset, which is the right answer for a sender
    /// that size.
    /// </summary>
    private const long MaxDrainBytes = MaxBodyBytes * 8L;

    private readonly Func<string, CancellationToken, Task<string>> _handle;
    private readonly string _token;
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots = new(MaxConcurrentRequests, MaxConcurrentRequests);

    private bool _disposed;

    internal McpHttpListener(int port, string token, Func<string, CancellationToken, Task<string>> handle)
    {
        _handle = handle;
        _token = token;
        Port = port;

        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

    internal int Port { get; }

    internal string Endpoint => $"http://127.0.0.1:{Port}/mcp";

    internal event EventHandler<string>? StatusChanged;

    /// <summary>One line per request, for the execution log in the card.</summary>
    internal event EventHandler<string>? Logged;

    internal void Start()
    {
        try
        {
            _listener.Start();
            StatusChanged?.Invoke(this, $"Listening on {Endpoint}");
            Logged?.Invoke(this, $"Server started on port {Port}");
            _ = AcceptLoopAsync(_stop.Token);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(this, $"Could not listen on port {Port}: {ex.Message}");
            Logged?.Invoke(this, $"The MCP server did not start: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Cancel();

        try
        {
            _listener.Stop();
            _listener.Close();
        }
        catch (Exception)
        {
            // Nothing to do: the listener is going away either way.
        }
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Logged?.Invoke(this, $"Accept failed: {ex.Message}");
                continue;
            }

            if (!_slots.Wait(0))
            {
                // Every slot is busy. Answer instead of queueing, so a local loop cannot grow a
                // backlog of contexts that each hold a body buffer.
                _ = RejectBusyAsync(context);
                continue;
            }

            _ = ServeAsync(context, token);
        }
    }

    private async Task RejectBusyAsync(HttpListenerContext context)
    {
        try
        {
            await WriteAsync(
                context.Response, 503, "{\"error\":\"busy\"}", CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The client may have gone; the slot was never taken, so there is nothing to release.
        }
        finally
        {
            try
            {
                context.Response.Close();
            }
            catch (Exception)
            {
                // Already closed.
            }
        }
    }

    private async Task ServeAsync(HttpListenerContext context, CancellationToken token)
    {
        var request = context.Request;
        var response = context.Response;

        // One deadline per request, so a client that opens a socket and stalls, or a dispatcher that
        // never runs the call, finishes with an answer instead of holding a slot forever.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(RequestTimeout);
        var requestToken = deadline.Token;

        try
        {
            var route = McpProtocol.RouteOf(request.Url?.AbsolutePath);

            if (route == McpProtocol.McpRoute.Unknown)
            {
                await WriteAsync(response, 404, "{\"error\":\"use POST /mcp\"}", requestToken).ConfigureAwait(false);
                return;
            }

            // Loopback is not the only boundary. A browser on any site can post to 127.0.0.1, and a
            // name that resolves here can arrive with a Host that is not this machine. Both halves
            // are refused before the token is looked at, so a page cannot probe for it - though for
            // a foreign Host http.sys usually refuses first, which makes this the second line rather
            // than the first.
            if (!McpProtocol.IsLocalHost(request.Headers["Host"]) ||
                !McpProtocol.IsAllowedOrigin(request.Headers["Origin"]))
            {
                Logged?.Invoke(this, "Refused a request whose Host or Origin was not this machine");
                var forbidden = McpProtocol
                    .Error(null, McpProtocol.ForbiddenCode, "Forbidden: this server answers this machine only")
                    .ToJsonString();
                await WriteAsync(response, 403, forbidden, requestToken).ConfigureAwait(false);
                return;
            }

            // Loopback is not access control: any process on the machine can open this socket, so
            // without the shared secret it could rewrite the task list through tools/call. Health is
            // behind the same gate: an unauthenticated route is a way to learn that Gungun is running.
            if (!McpToken.Matches(_token, McpToken.FromAuthorization(request.Headers["Authorization"])))
            {
                Logged?.Invoke(this, "Refused a request without the access token");
                var denied = McpProtocol
                    .Error(null, McpProtocol.UnauthorizedCode, "Unauthorized: send Authorization: Bearer <token>")
                    .ToJsonString();
                await WriteAsync(response, 401, denied, requestToken).ConfigureAwait(false);
                return;
            }

            if (route == McpProtocol.McpRoute.Health)
            {
                await WriteAsync(response, 200, McpProtocol.Health().ToJsonString(), requestToken)
                    .ConfigureAwait(false);
                return;
            }

            if (!string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
            {
                await WriteAsync(response, 405, "{\"error\":\"use POST /mcp\"}", requestToken).ConfigureAwait(false);
                return;
            }

            if (request.ContentLength64 > MaxBodyBytes)
            {
                await WriteAsync(response, 413, TooLargeResponse, requestToken)
                    .ConfigureAwait(false);

                // The answer goes first, then what the client is still sending comes off the socket.
                // Closing while request data is still arriving is what turns this refusal into a
                // reset the client reports as a failed request instead of a 413; the bytes drained
                // here are dropped rather than built into a body, and the amount is capped.
                await DrainAsync(request, requestToken).ConfigureAwait(false);
                return;
            }

            string? body;
            try
            {
                // The read itself gets a deadline too: a client that sends headers and then stalls
                // holds an HttpListenerContext, and cancelling the token alone does not interrupt
                // that stream. Waiting on the task bounds it; Abort tears the connection down so the
                // read cannot outlive the answer.
                body = await ReadBodyAsync(request, requestToken).WaitAsync(RequestTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                Logged?.Invoke(this, "A client stopped sending its body; the connection was closed");
                response.Abort();
                return;
            }

            if (body is null)
            {
                await WriteAsync(response, 413, TooLargeResponse, requestToken)
                    .ConfigureAwait(false);
                await DrainAsync(request, requestToken).ConfigureAwait(false);
                return;
            }

            await WriteAsync(response, 200, await _handle(body, requestToken).ConfigureAwait(false), requestToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AppLogger.Log("MCP request failed", ex);
            Logged?.Invoke(this, $"Request failed: {ex.Message}");

            // The deadline may be what failed; the error still has to reach the client.
            try
            {
                await WriteAsync(
                    response,
                    500,
                    McpProtocol.Error(null, McpProtocol.InternalErrorCode, "The request did not finish").ToJsonString(),
                    CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The connection is already gone.
            }
        }
        finally
        {
            _slots.Release();

            try
            {
                response.Close();
            }
            catch (Exception)
            {
                // The client may have gone before the reply landed.
            }
        }
    }

    /// <summary>
    /// Reads and drops what is left of a body that has already been refused, so the close that
    /// follows is an end of stream rather than a reset.
    /// </summary>
    /// <remarks>
    /// A client that asked with <c>Expect: 100-continue</c> is waiting for this answer and has
    /// nothing in flight, so it gets a moment and no more. One that did not ask is already sending
    /// and needs the time to finish. Either way the bytes are discarded as they arrive: none of them
    /// is added to a body, and the count stops at <see cref="MaxDrainBytes"/> so a declared size of
    /// gigabytes costs a bounded read.
    /// </remarks>
    private static async Task DrainAsync(HttpListenerRequest request, CancellationToken token)
    {
        if (!request.HasEntityBody)
        {
            return;
        }

        var waiting = request.Headers["Expect"]?.Contains(
            "100-continue", StringComparison.OrdinalIgnoreCase) == true;

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.CancelAfter(waiting ? TimeSpan.FromMilliseconds(50) : TimeSpan.FromSeconds(2));

        var chunk = new byte[8192];
        var budget = MaxDrainBytes;

        try
        {
            while (budget > 0)
            {
                var read = await request.InputStream
                    .ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, budget)), stop.Token)
                    .ConfigureAwait(false);

                if (read == 0)
                {
                    return;
                }

                budget -= read;
            }
        }
        catch (Exception)
        {
            // The sender stopped, or the moment ran out. The refusal is already written and the
            // connection is going away either way.
        }
    }

    /// <summary>Reads the body; null means it grew past <see cref="MaxBodyBytes"/>.</summary>
    private static async Task<string?> ReadBodyAsync(HttpListenerRequest request, CancellationToken token)
    {
        if (!request.HasEntityBody)
        {
            return string.Empty;
        }

        var buffer = new MemoryStream();
        var chunk = new byte[8192];

        int read;
        while ((read = await request.InputStream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static async Task WriteAsync(
        HttpListenerResponse response, int status, string body, CancellationToken token)
    {
        var payload = Encoding.UTF8.GetBytes(body);

        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = payload.Length;
        response.KeepAlive = false;

        if (status == 401)
        {
            response.AddHeader("WWW-Authenticate", "Bearer");
        }

        // A 405 has to name what the route does accept; without this a client has to guess, and a
        // guessed retry on the wrong verb is how a support thread starts.
        if (status == 405)
        {
            response.AddHeader("Allow", "POST");
        }

        await response.OutputStream.WriteAsync(payload, token).ConfigureAwait(false);
    }
}
