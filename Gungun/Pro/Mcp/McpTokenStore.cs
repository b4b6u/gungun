using Gungun.Interop;
using Gungun.Services;

namespace Gungun.Pro.Mcp;

/// <summary>
/// Where the MCP access token lives. It is the only thing between any local process and write
/// access to the task list, so it is sealed with DPAPI for the current Windows account instead of
/// sitting in settings.json as readable text.
///
/// Older builds wrote the token into settings.json in the clear. That value is adopted once, sealed,
/// and then blanked out of the settings file, so an upgrade keeps every configured client working
/// without keeping the secret in a text file.
/// </summary>
internal static class McpTokenStore
{
    internal static string FilePath => AppData.File("mcp.token");

    /// <summary>The sealed token, minting one when there is none to read.</summary>
    internal static string Load() => Load(null).Token;

    /// <summary>
    /// Reads the sealed token. <paramref name="legacyPlaintext"/> is whatever the settings file still
    /// holds; it is used only to seed the sealed copy and is reported back as adopted.
    /// </summary>
    internal static (string Token, bool Adopted) Load(string? legacyPlaintext)
    {
        var stored = ReadSealed();
        if (McpToken.IsUsable(stored))
        {
            return (stored!, false);
        }

        var candidate = McpToken.IsUsable(legacyPlaintext)
            ? legacyPlaintext!.Trim()
            : McpToken.Ensure(null);

        Seal(candidate);
        return (candidate, McpToken.IsUsable(legacyPlaintext));
    }

    /// <summary>Replaces the token and returns the new one. Every configured client must be updated.</summary>
    internal static string Rotate()
    {
        var token = McpToken.Create();
        Seal(token);
        return token;
    }

    private static string? ReadSealed()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            var json = DataProtection.Unprotect(File.ReadAllBytes(FilePath));
            return json is null ? null : System.Text.Encoding.UTF8.GetString(json);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The MCP token could not be read", ex);
            return null;
        }
    }

    private static void Seal(string token)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var sealedBytes = DataProtection.Protect(System.Text.Encoding.UTF8.GetBytes(token), "Gungun MCP token");
            if (sealedBytes is null)
            {
                AppLogger.Log("The MCP token could not be sealed; it was not written.");
                return;
            }

            AtomicFile.WriteAllBytes(FilePath, sealedBytes);
        }
        catch (Exception ex)
        {
            AppLogger.Log("The MCP token could not be saved", ex);
        }
    }
}
