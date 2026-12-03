using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Gungun.Services.Updates;

/// <summary>
/// Reading and checking a published SHA-256 sidecar. Pure, so the accept and the reject paths are
/// both provable in a test without a download and without a network.
/// </summary>
/// <remarks>
/// The sidecar formats seen in the wild are all "hash, then something": <c>sha256sum</c> writes two
/// spaces and a file name, some tools write a space and a leading <c>*</c>, and a release that
/// carries one file often writes the bare digest. The hash is therefore taken as the first
/// sixty-four hex characters of the file, which every one of those forms satisfies.
/// </remarks>
public static class UpdateChecksum
{
    /// <summary>How many hex characters a SHA-256 digest has.</summary>
    public const int Sha256HexLength = 64;

    /// <summary>The digest from a sidecar's text, or null when it holds none.</summary>
    public static string? Parse(string? sidecar)
    {
        if (string.IsNullOrWhiteSpace(sidecar))
        {
            return null;
        }

    foreach (var line in sidecar.Split('\n'))
    {
        var digest = Normalize(line);
        if (digest is not null)
        {
            return digest;
        }
}

return null;
}

/// <summary>
/// The digest a sidecar gives for one specific file name - the line of a SHA256SUMS.txt that
/// names the installer - or null when no line names it.
/// </summary>
public static string? ParseFor(string? sidecar, string fileName)
{
    if (string.IsNullOrWhiteSpace(sidecar))
    {
        return null;
    }

foreach (var line in sidecar.Split('\n'))
{
    var trimmed = line.Trim();
    if (trimmed.Length <= Sha256HexLength)
    {
        continue;
    }

// "HASH  *name" and "HASH  name": the name is everything after the digest and its
// separator, with the binary marker star removed.
var name = trimmed[Sha256HexLength..].TrimStart(' ', '\t').TrimStart('*').Trim();
if (string.Equals(Path.GetFileName(name), fileName, StringComparison.OrdinalIgnoreCase))
{
    return Normalize(trimmed[..Sha256HexLength]);
}
}

return null;
}

/// <summary>Lower-cased hex of a file's SHA-256, streamed so a 90 MB installer costs no memory.</summary>
public static async Task<string> HashFileAsync(string path, CancellationToken cancellationToken = default)
{
    await using var stream = new FileStream(
        path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read,
        bufferSize: 81920,
        useAsync: true);

    var digest = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
    return Convert.ToHexString(digest).ToLowerInvariant();
}

/// <summary>
/// Whether a downloaded file is the published one. A sidecar that names no digest is a
/// mismatch, not a pass: an unreadable checksum must not read as a verified download.
/// </summary>
public static async Task<bool> MatchesAsync(
    string path,
    string? sidecar,
    CancellationToken cancellationToken = default)
{
    var expected = Parse(sidecar);
    if (expected is null || !File.Exists(path))
    {
        return false;
    }

var actual = await HashFileAsync(path, cancellationToken).ConfigureAwait(false);
return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
}

private static string? Normalize(string line)
{
    var trimmed = line.Trim();
    if (trimmed.Length < Sha256HexLength)
    {
        return null;
    }

var digest = trimmed[..Sha256HexLength];
foreach (var character in digest)
{
    if (!Uri.IsHexDigit(character))
    {
        return null;
    }
}

// A longer run of hex would not be a SHA-256 at all (a SHA-512 line, say), and taking its
// first sixty-four characters would compare two different digests.
if (trimmed.Length > Sha256HexLength &&
    Uri.IsHexDigit(trimmed[Sha256HexLength]) &&
    !char.IsWhiteSpace(trimmed[Sha256HexLength]) &&
    trimmed[Sha256HexLength] != '*')
{
    return null;
}

return digest.ToLowerInvariant();
}
}