using System;
using System.Globalization;

namespace Gungun.Services.Updates;

/// <summary>
/// A release number as GitHub writes it, and as the assembly reports it. Four numeric parts,
    /// because a build version is a build version; a trailing pre-release suffix is remembered so a
/// beta tag can be recognised and left alone.
/// </summary>
/// <remarks>
/// The comparison is numeric per part, not lexical: 1.10.0 is newer than 1.9.9, which a string
/// comparison gets wrong and a person notices. It lives in its own type, away from the window, so
/// the ordering can be proven in tests rather than trusted in a click handler.
/// </remarks>
public readonly record struct UpdateVersion(int Major, int Minor, int Patch, int Revision, bool IsPrerelease)
: IComparable<UpdateVersion>
{
    /// <summary>
    /// Reads <c>v1.2.0</c>, <c>1.2</c>, <c>1.2.0.4</c> or <c>1.2.0-beta.1</c>. A tag that is not a
    /// version at all - "nightly", or an empty string - is rejected rather than guessed at.
    /// </summary>
    public static bool TryParse(string? tag, out UpdateVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

    var text = tag.Trim();

    // GitHub's own tags carry the prefix; the assembly never does. Both spellings are the same
    // version, so one stripping point is enough.
    if (text[0] is 'v' or 'V')
    {
        text = text[1..];
    }

// Build metadata (+sha) is not part of the ordering, and GitHub appends it to some tags.
var plus = text.IndexOf('+');
if (plus >= 0)
{
    text = text[..plus];
}

var prerelease = false;
var dash = text.IndexOf('-');
if (dash >= 0)
{
    prerelease = dash < text.Length - 1;
    if (!prerelease)
    {
        return false;
    }

text = text[..dash];
}

var parts = text.Split('.');
if (parts.Length is < 1 or > 4)
{
    return false;
}

var numbers = new int[4];
for (var i = 0; i < parts.Length; i++)
{
    // NumberStyles.None rejects a sign, whitespace and a decimal point in one go: "1.x" and
    // "-1" are both not versions.
    if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
    {
        return false;
    }
}

version = new UpdateVersion(numbers[0], numbers[1], numbers[2], numbers[3], prerelease);
return true;
}

/// <summary>An assembly version, padded to four parts by <see cref="Version"/> already.</summary>
public static UpdateVersion From(Version? version)
{
    if (version is null)
    {
        return default;
    }

return new UpdateVersion(
    Math.Max(0, version.Major),
    Math.Max(0, version.Minor),
    Math.Max(0, Math.Max(0, version.Build)),
    Math.Max(0, Math.Max(0, version.Revision)),
    false);
}

/// <summary>Ordering only: a pre-release sorts below the release it leads to.</summary>
public int CompareTo(UpdateVersion other)
{
    var mine = (Major, Minor, Patch, Revision);
    var theirs = (other.Major, other.Minor, other.Patch, other.Revision);
    var comparison = mine.CompareTo(theirs);
    if (comparison != 0)
    {
        return comparison;
    }

if (IsPrerelease == other.IsPrerelease)
{
    return 0;
}

return IsPrerelease ? -1 : 1;
}

public static bool operator >(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) > 0;

public static bool operator <(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) < 0;

public static bool operator >=(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) >= 0;

public static bool operator <=(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) <= 0;

/// <summary>Three parts for the interface; a fourth only when a build actually set one.</summary>
public override string ToString() =>
    Revision > 0 ? $"{Major}.{Minor}.{Patch}.{Revision}" : $"{Major}.{Minor}.{Patch}";
}