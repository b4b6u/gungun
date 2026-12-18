using Gungun.Services.Updates;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The short note after an update: when a launch counts as an update, and where its release
/// notes live. The window itself only paints what these rules decide.
/// </summary>
public sealed class WhatsNewTests
{
    [Fact]
    public void AnUpdateToANewerBuildIsNoticed()
    {
        Assert.Equal("1.0.1", UpdateNotice.PreviousVersion("1.0.1", "1.1.0"));
        Assert.Equal("1.0.1", UpdateNotice.PreviousVersion("v1.0.1", "1.0.2"));
    }

    [Fact]
    public void TheSameBuildOrAnOlderOneShowsNoNote()
    {
        Assert.Null(UpdateNotice.PreviousVersion("1.1.0", "1.1.0"));
        Assert.Null(UpdateNotice.PreviousVersion("1.2.0", "1.1.0"));
    }

    [Fact]
    public void AProfileWithNoUsableRecordedVersionShowsNoNote()
    {
        Assert.Null(UpdateNotice.PreviousVersion("", "1.1.0"));
        Assert.Null(UpdateNotice.PreviousVersion(null, "1.1.0"));
        Assert.Null(UpdateNotice.PreviousVersion("nightly", "1.1.0"));
    }

    [Fact]
    public void TheNoteLinksToThatVersionsReleasePage()
    {
        Assert.Equal(
            "https://github.com/b4b6u/gungun/releases/tag/v1.1.0",
            UpdateNotice.ReleaseNotesUrl("1.1.0"));
    }
}
