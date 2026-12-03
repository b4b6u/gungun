using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Gungun.Services.Updates;

/// <summary>One file attached to a release, as GitHub describes it.</summary>
public sealed record UpdateAsset(string Name, string Url, long Size);

/// <summary>
/// One published release, reduced to the parts the updater acts on: the version, the notes a
/// person reads, the page it lives on, and the installer with its checksum sidecar.
/// </summary>
/// <remarks>
/// Parsing is a pure function over the JSON text so it can be tested with a fixture instead of a
/// network call. Everything a caller might trip over - a draft, a pre-release, a release with no
/// Windows installer, a body that is null - is answered here rather than in a click handler.
/// </remarks>
public sealed class UpdateInfo
{
    /// <summary>The stable file name every release republishes, per scripts/package-installer.ps1.</summary>
    public const string InstallerName = "Gungun-Setup.exe";

    /// <summary>The sidecar names the release workflow may publish, most specific first.</summary>
    private static readonly string[] ChecksumNames =
        {
        InstallerName + ".sha256",
            "SHA256SUMS.txt",
            "Gungun-Setup.exe.sha256.txt",
    };

public required string Version { get; init; }

public required UpdateVersion Parsed { get; init; }

public string TagName { get; init; } = string.Empty;

/// <summary>Markdown release notes, as written on GitHub.</summary>
public string Notes { get; init; } = string.Empty;

public string HtmlUrl { get; init; } = string.Empty;

public UpdateAsset? Installer { get; init; }

/// <summary>The published hash, when the release carries one. Null means unverified.</summary>
public UpdateAsset? Checksum { get; init; }

/// <summary>
/// Reads a release payload. Returns null - with a reason for the log - when the release is not
/// something a person should be offered: a draft, a pre-release, or a release with no setup exe.
/// </summary>
public static UpdateInfo? Parse(string? json, out string? failure)
{
    failure = null;
    if (string.IsNullOrWhiteSpace(json))
    {
        failure = "The release payload was empty.";
        return null;
    }

try
{
    using var document = JsonDocument.Parse(json);
    var root = document.RootElement;
    if (root.ValueKind != JsonValueKind.Object)
    {
        failure = "The release payload was not an object.";
        return null;
    }

if (ReadBool(root, "draft") || ReadBool(root, "prerelease"))
{
    failure = "The release is a draft or a pre-release.";
    return null;
}

var tag = ReadString(root, "tag_name");
if (!UpdateVersion.TryParse(tag, out var parsed))
{
    failure = $"The release tag '{tag}' is not a version.";
    return null;
}

// A beta tag on a release that did not set GitHub's pre-release flag is still a beta.
if (parsed.IsPrerelease)
{
    failure = "The release is a pre-release.";
    return null;
}

var assets = ReadAssets(root);
var installer = assets.FirstOrDefault(asset =>
    string.Equals(asset.Name, InstallerName, StringComparison.OrdinalIgnoreCase));

if (installer is null)
{
    failure = "The release has no " + InstallerName + ".";
    return null;
}

var checksum = FindChecksum(assets, installer);

return new UpdateInfo
{
    Version = parsed.ToString(),
        Parsed = parsed,
        TagName = tag!,
        Notes = ReadString(root, "body") ?? string.Empty,
        HtmlUrl = ReadString(root, "html_url") ?? string.Empty,
        Installer = installer,
        Checksum = checksum,
};
}
catch (JsonException ex)
{
    failure = "The release payload could not be read: " + ex.Message;
    return null;
}
}

/// <summary>
/// The hash sidecar for a release's installer. The exact name wins; a shared SHA256SUMS.txt
/// is next, because one file listing every asset is the other common convention.
/// </summary>
private static UpdateAsset? FindChecksum(IReadOnlyList<UpdateAsset> assets, UpdateAsset installer)
{
    foreach (var name in ChecksumNames)
    {
        var match = assets.FirstOrDefault(asset =>
            string.Equals(asset.Name, name, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return match;
        }
}

// A sidecar named after the installer but with another suffix (.sha256.txt, .sha).
return assets.FirstOrDefault(asset =>
    asset.Name.StartsWith(installer.Name, StringComparison.OrdinalIgnoreCase) &&
    asset.Name.Contains("sha", StringComparison.OrdinalIgnoreCase));
}

private static List<UpdateAsset> ReadAssets(JsonElement root)
{
    var assets = new List<UpdateAsset>();
    if (!root.TryGetProperty("assets", out var array) || array.ValueKind != JsonValueKind.Array)
    {
        return assets;
    }

foreach (var item in array.EnumerateArray())
{
    if (item.ValueKind != JsonValueKind.Object)
    {
        continue;
    }

var name = ReadString(item, "name");
var url = ReadString(item, "browser_download_url");
if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url))
{
    continue;
}

long size = 0;
if (item.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var value))
{
    size = value;
}

assets.Add(new UpdateAsset(name, url, size));
}

return assets;
}

private static string? ReadString(JsonElement element, string name) =>
    element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
? value.GetString()
: null;

private static bool ReadBool(JsonElement element, string name) =>
    element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}