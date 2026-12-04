using System.Security.Cryptography;
using System.Text;

namespace Gungun.Pro.Mcp;

/// <summary>
/// The shared secret every /mcp request must carry. Loopback is not a permission boundary: any
/// process on the machine can open a socket, so without this the task list was writable by anyone.
///
/// 32 random bytes as base64url - no padding, no characters a shell, a JSON string or a header has
/// to escape.
/// </summary>
internal static class McpToken
{
    internal const int ByteLength = 32;

    /// <summary>Shortest token we accept from a settings file before minting a new one.</summary>
    private const int MinimumLength = 20;

    internal static string Create() => Base64Url(RandomNumberGenerator.GetBytes(ByteLength));

    /// <summary>Keeps a usable token, or mints one. Hand-edited junk is replaced, never trusted.</summary>
    internal static string Ensure(string? existing) =>
        IsUsable(existing) ? existing!.Trim() : Create();

    internal static bool IsUsable(string? token) =>
        !string.IsNullOrWhiteSpace(token) &&
        token.Trim().Length >= MinimumLength &&
        token.Trim().All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>
    /// Reads the token out of an Authorization header. "Bearer &lt;token&gt;" is what MCP clients
    /// send; a bare token is accepted too, since that is what people paste into a config by hand.
    /// </summary>
    internal static string? FromAuthorization(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        var value = header.Trim();

        // "Bearer" with nothing after it is not a token, and trimming would otherwise leave the
        // scheme word looking like one.
        if (value.Equals("Bearer", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        const string Bearer = "Bearer ";
        if (value.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase))
        {
            value = value[Bearer.Length..].Trim();
        }

        return value.Length == 0 ? null : value;
    }

    /// <summary>
    /// Fixed-time comparison: a wrong token cannot be recovered one character at a time from how
    /// long the answer takes.
    /// </summary>
    internal static bool Matches(string expected, string? presented)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(presented))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(presented));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
