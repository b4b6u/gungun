using System;

namespace Gungun.Services.Updates;

/// <summary>
/// The short "What's new" note a launch shows after an update: whether this build is newer than
/// the one the profile last ran, and where that build's release notes live.
/// </summary>
internal static class UpdateNotice
{
    /// <summary>GitHub release pages for this repository, with the leading "v" of the tag.</summary>
    internal const string ReleasePageBase = "https://github.com/" + UpdateService.Repository + "/releases/tag/v";

    /// <summary>
    /// The version the profile last ran, when the running build is newer than it. An empty or
    /// unreadable record means the profile predates the record, so it gets no note.
    /// </summary>
    internal static string? PreviousVersion(string? lastRunVersion, string currentVersion)
    {
        if (!UpdateVersion.TryParse(lastRunVersion, out var previous) ||
            !UpdateVersion.TryParse(currentVersion, out var current))
        {
            return null;
        }

        return previous < current ? previous.ToString() : null;
    }

    /// <summary>The release notes page for one version, such as "1.0.1".</summary>
    internal static string ReleaseNotesUrl(string version) => ReleasePageBase + version;
}
