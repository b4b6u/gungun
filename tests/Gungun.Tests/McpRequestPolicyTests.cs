using Gungun.Pro.Mcp;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The Host and Origin rules on their own. The socket test proves the gate is wired in front of the
/// listener; these prove what the gate decides, including the answers http.sys sometimes makes
/// unreachable over a connection (a foreign Host can be refused before the handler sees it).
/// </summary>
public sealed class McpRequestPolicyTests
{
    [Theory]
    [InlineData("127.0.0.1:8765")]
    [InlineData("127.0.0.1")]
    [InlineData("localhost:8765")]
    [InlineData("LOCALHOST")]
    [InlineData("[::1]:8765")]
    public void AHostOfThisMachineIsAccepted(string host)
    {
        Assert.True(McpProtocol.IsLocalHost(host), host);
    }

    [Theory]
    [InlineData("gungun.example.com")]
    [InlineData("evil.example:8765")]
    [InlineData("192.168.1.20:8765")]
    [InlineData("127.0.0.1.evil.example")]
    [InlineData("")]
    [InlineData(null)]
    public void AnyOtherHostIsRefused(string? host)
    {
        Assert.False(McpProtocol.IsLocalHost(host), host ?? "(null)");
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://localhost.evil.example")]
    [InlineData("null")]
    public void AForeignOriginIsRefused(string origin)
    {
        Assert.False(McpProtocol.IsAllowedOrigin(origin), origin);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8765")]
    [InlineData("http://localhost:3000")]
    [InlineData("https://127.0.0.1")]
    [InlineData(null)]
    public void AnOriginOfThisMachineOrNoneAtAllIsAllowed(string? origin)
    {
        Assert.True(McpProtocol.IsAllowedOrigin(origin), origin ?? "(null)");
    }
}
