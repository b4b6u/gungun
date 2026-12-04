using Gungun.Pro.Mcp;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The MCP server sits on loopback, which every process on the machine can reach. The token is the
/// only thing standing between a random local program and the task list, so the rules around it -
/// minted once, kept, and compared in fixed time - are worth pinning down.
/// </summary>
public sealed class McpTokenTests
{
    [Fact]
    public void ANewTokenIsLongAndUrlSafe()
    {
        var token = McpToken.Create();

        Assert.Equal(43, token.Length);
        Assert.All(token, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }

    [Fact]
    public void EveryTokenIsDifferent()
    {
        var tokens = Enumerable.Range(0, 200).Select(_ => McpToken.Create()).ToHashSet();

        Assert.Equal(200, tokens.Count);
    }

    [Fact]
    public void AnExistingTokenIsKept()
    {
        var first = McpToken.Create();

        Assert.Equal(first, McpToken.Ensure(first));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short")]
    [InlineData("has spaces in it which a header would split")]
    public void AUsableTokenIsMintedWhenTheStoredOneIsJunk(string? stored)
    {
        var token = McpToken.Ensure(stored);

        Assert.True(McpToken.IsUsable(token));
        Assert.Equal(43, token.Length);
        Assert.NotEqual(stored, token);
    }

    [Fact]
    public void AHandEditedTokenWithStraySpaceStillWorks()
    {
        var good = McpToken.Create();

        Assert.Equal(good, McpToken.Ensure($"  {good}  "));
    }

    [Theory]
    [InlineData("Bearer abc123")]
    [InlineData("bearer abc123")]
    [InlineData("  Bearer   abc123  ")]
    [InlineData("abc123")]
    public void TheHeaderCanBeBearerOrABareToken(string header) =>
        Assert.Equal("abc123", McpToken.FromAuthorization(header));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Bearer ")]
    [InlineData("Bearer    ")]
    public void AMissingHeaderYieldsNothing(string? header) =>
        Assert.Null(McpToken.FromAuthorization(header));

    [Fact]
    public void OnlyTheExactTokenMatches()
    {
        var token = McpToken.Create();

        Assert.True(McpToken.Matches(token, token));
        Assert.False(McpToken.Matches(token, token[..^1]));
        Assert.False(McpToken.Matches(token, token + "x"));
        Assert.False(McpToken.Matches(token, token.ToUpperInvariant()));
        Assert.False(McpToken.Matches(token, McpToken.Create()));
    }

    [Fact]
    public void ResettingTheWorkspaceKeepsTheToken()
    {
        var settings = new Gungun.Settings.WorkspaceSettings { McpToken = McpToken.Create(), Theme = "sunset" };

        settings.Reset();

        // Reset is for the look. If it cleared the secret, the next launch would mint a new one and
        // every configured client would silently stop working - while the port stayed open.
        Assert.True(McpToken.IsUsable(settings.McpToken));
    }

    [Fact]
    public void AnEmptyExpectationNeverMatches()
    {
        Assert.False(McpToken.Matches(string.Empty, string.Empty));
        Assert.False(McpToken.Matches(string.Empty, McpToken.Create()));
        Assert.False(McpToken.Matches(McpToken.Create(), null));
    }
}
