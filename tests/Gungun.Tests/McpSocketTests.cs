using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Gungun.Pro.Mcp;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The MCP gates, exercised through a real socket rather than by calling the handler directly, since
/// the question is whether they are actually in front of the listener. The dispatcher is a stub: these
/// tests are about route, host, origin, token and method, not about the tools.
/// </summary>
public sealed class McpSocketTests
{
    private const string Token = "test-token-0123456789abcdef";

    private const string StubAnswer = "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"served\":true}}";

    [Fact]
    public async Task ARequestWithoutTheTokenIsRefused()
    {
        using var server = new RunningServer();

        using var response = await server.Client.GetAsync("/mcp");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Unauthorized", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ARequestWithTheTokenIsServed()
    {
        using var server = new RunningServer();

        using var response = await server.PostAsync("/mcp", Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("served", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HealthIsBehindTheSameToken()
    {
        using var server = new RunningServer();

        using var withoutToken = await server.Client.GetAsync("/health");
        using var withToken = await server.GetAsync("/health", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.OK, withToken.StatusCode);
        Assert.Contains("gungun", await withToken.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/healthcheck")]
    [InlineData("/mcp/anything")]
    [InlineData("/")]
    public async Task AnUnknownRouteIsNotFoundEvenWithTheToken(string path)
    {
        using var server = new RunningServer();

        using var response = await server.GetAsync(path, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AGETOnTheMcpRouteIsMethodNotAllowed()
    {
        using var server = new RunningServer();

        // The token first: an unauthenticated GET is a 401, not a description of the route.
        using var anonymous = await server.Client.GetAsync("/mcp");
        using var response = await server.GetAsync("/mcp", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Contains("POST", response.Content.Headers.Allow);
        Assert.DoesNotContain("served", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ABodyOverTheLimitIsRefusedWithoutBeingRead()
    {
        using var server = new RunningServer();

        using var request = server.Request("/mcp", Token);
        request.Content = new StringContent(new string('x', McpHttpListener.MaxBodyBytes + 1));

        // The gate answers on the declared length, before the body arrives, so the client has to be
        // willing to hear an answer instead of a 100-continue - otherwise it is still writing a
        // megabyte into a closed socket when the refusal lands.
        //
        // 413 here is the outcome, not the route to it: the declared-length check and the streaming
        // cap both answer exactly this way, so this test does not pin which one did the answering.
        request.Headers.ExpectContinue = true;

        using var response = await server.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Contains("too large", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("served", string.Join("\n", server.Log));
    }

    [Fact]
    public async Task ABodyOverTheLimitIsRefusedToAClientThatDoesNotAskFirst()
    {
        using var server = new RunningServer();

        using var request = server.Request("/mcp", Token);

        // Four times the limit, no Expect, and sent slowly enough that the upload is still running
        // when the gate answers on the declared length - which is the case where closing without
        // taking the body off the socket turns the refusal into a reset the client reports as a
        // failed request instead of a 413.
        request.Content = new SlowContent(McpHttpListener.MaxBodyBytes * 4);
        request.Headers.ExpectContinue = false;

        using var response = await server.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Contains("too large", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AForeignOriginIsRefusedBeforeTheTokenIsJudged()
    {
        using var server = new RunningServer();

        using var request = server.Request("/mcp", Token);
        request.Headers.Add("Origin", "https://example.com");
        using var response = await server.Client.SendAsync(request);

        // No token at all, and still 403 rather than 401: the origin is judged before the secret,
        // so a page on another site cannot learn from the status whether its guess was close.
        using var anonymous = server.Request("/mcp");
        anonymous.Headers.Add("Origin", "https://example.com");
        using var anonymousResponse = await server.Client.SendAsync(anonymous);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, anonymousResponse.StatusCode);
        Assert.Contains("Host or Origin", string.Join("\n", server.Log));
    }

    [Fact]
    public async Task AnOriginOfThisMachineIsAllowed()
    {
        using var server = new RunningServer();

        using var request = server.Request("/mcp", Token);
        request.Headers.Add("Origin", $"http://127.0.0.1:{server.Port}");
        using var response = await server.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task TheRefusalReachesAClientThatIsStillUploading()
    {
        using var server = new RunningServer();
        using var socket = new TcpClient();
        await socket.ConnectAsync(IPAddress.Loopback, server.Port);
        await using var stream = socket.GetStream();

        var total = McpHttpListener.MaxBodyBytes * 4;
        var header = Encoding.ASCII.GetBytes(
            $"POST /mcp HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nAuthorization: Bearer {Token}\r\n" +
            $"Content-Type: application/json\r\nContent-Length: {total}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header);

        // No Expect, so this keeps going whatever the server says: the bytes have to be taken off
        // the socket for the answer to survive the close.
        var chunk = new byte[64 * 1024];
        var reset = false;
        try
        {
            for (var sent = 0; sent < total; sent += chunk.Length)
            {
                await stream.WriteAsync(chunk);
                await Task.Delay(2);
            }
        }
        catch (IOException)
        {
            reset = true;
        }

        var buffer = new byte[8192];
        var read = 0;
        try
        {
            read = await stream.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception)
        {
            // A reset here is the failure this test exists for.
        }

        var answer = Encoding.ASCII.GetString(buffer, 0, Math.Max(read, 0));

        Assert.False(reset, "the upload was reset before it finished");
        Assert.Contains("413", answer);
    }

    /// <summary>
    /// A body that is still being written when the server has already answered, which a megabyte
    /// dropped onto loopback at once is not.
    /// </summary>
    private sealed class SlowContent : HttpContent
    {
        private readonly int _length;

        internal SlowContent(int length) => _length = length;

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var chunk = new byte[64 * 1024];

            for (var sent = 0; sent < _length; sent += chunk.Length)
            {
                await stream.WriteAsync(chunk).ConfigureAwait(false);
                await Task.Delay(5).ConfigureAwait(false);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _length;
            return true;
        }
    }

    private sealed class RunningServer : IDisposable
    {
        private readonly McpHttpListener _listener;

        internal RunningServer()
        {
            // The port probe closes its socket before this listener opens one, so another process
            // can win the race; retrying is cheaper than a test that fails once in a hundred runs.
            for (var attempt = 0; attempt < 5; attempt++)
            {
                Port = FreePort();
                _listener = new McpHttpListener(Port, Token, (_, _) => Task.FromResult(StubAnswer));
                _listener.Logged += (_, line) => Log.Add(line);
                _listener.Start();

                if (Log.Any(line => line.StartsWith("Server started", StringComparison.Ordinal)))
                {
                    Client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{Port}") };
                    return;
                }

                _listener.Dispose();
                Log.Clear();
            }

            throw new InvalidOperationException("no port could be bound for the MCP test listener");
        }

        internal int Port { get; }

        internal HttpClient Client { get; private set; } = null!;

        internal List<string> Log { get; } = new();

        internal HttpRequestMessage Request(string path, string? token = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", Encoding.UTF8, "application/json"),
            };

            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return request;
        }

        internal Task<HttpResponseMessage> PostAsync(string path, string? token = null) =>
            Client.SendAsync(Request(path, token));

        internal Task<HttpResponseMessage> GetAsync(string path, string? token = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return Client.SendAsync(request);
        }

        public void Dispose()
        {
            Client.Dispose();
            _listener.Dispose();
        }

        private static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
    }
}
