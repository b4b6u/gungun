using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// A diagnostic log is the one file people paste into a bug report, so it must describe the fault
/// without describing the person. The roots are given explicitly here so the test does not depend on
/// where the runner's profile happens to be.
/// </summary>
public sealed class LogScrubTests
{
    private static readonly (string Root, string Token)[] Roots =
    {
        (@"C:\Users\Alex\AppData\Local\Temp", "%TEMP%"),
        (@"C:\Users\Alex\AppData\Local", "%LOCALAPPDATA%"),
        (@"C:\Users\Alex", "%USERPROFILE%"),
    };

    [Fact]
    public void TheProfileBecomesAToken()
    {
        var line = @"2026-11-21  Could not open C:\Users\Alex\Documents\notes.txt";

        var scrubbed = LogScrub.Scrub(line, Roots);

        Assert.DoesNotContain("Alex", scrubbed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%USERPROFILE%\Documents\notes.txt", scrubbed);
    }

    [Fact]
    public void TheTempFolderUsesItsOwnToken()
    {
        // Replacing the app-data root first would leave %LOCALAPPDATA%\Temp behind, which is still a
        // disclosure of nothing useful but is a worse description than the real folder.
        var line = @"A temporary clip file could not be removed: C:\Users\Alex\AppData\Local\Temp\gungun-clip-1.png";

        var scrubbed = LogScrub.Scrub(line, Roots);

        Assert.Contains(@"%TEMP%\gungun-clip-1.png", scrubbed);
        Assert.DoesNotContain("Alex", scrubbed, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheAppDataFoldersUseTheirToken()
    {
        var scrubbed = LogScrub.Scrub(@"C:\Users\Alex\AppData\Local\Gungun\gungun.log", Roots);

        Assert.Equal(@"%LOCALAPPDATA%\Gungun\gungun.log", scrubbed);
    }

    [Fact]
    public void CaseDoesNotMatter()
    {
        var scrubbed = LogScrub.Scrub(@"c:\users\alex\documents\a.txt", Roots);

        Assert.Contains("%USERPROFILE%", scrubbed);
    }

    [Fact]
    public void APathOutsideTheTokensIsLeftAlone()
    {
        var line = @"D:\canopy\pro\Gungun\MainWindow.xaml.cs:441";

        Assert.Equal(line, LogScrub.Scrub(line, Roots));
    }

    [Fact]
    public void EmptyAndBlankTextSurvive()
    {
        Assert.Equal(string.Empty, LogScrub.Scrub(string.Empty, Roots));
        Assert.Equal(" ", LogScrub.Scrub(" ", Roots));
    }

    [Fact]
    public void AStackFrameKeepsItsFrameAndLosesTheProfile()
    {
        // crashlog.txt is what a user hands over for support, so the frames' source paths go through
        // the same scrub as a log line: the frame stays readable, the account name does not.
        var frame = @"   at Gungun.Services.SystemAppearanceService.Attach(DispatcherQueue dispatcher) in C:\Users\Alex\AppData\Local\Gungun\Services\SystemAppearance.cs:line 61";

        var scrubbed = LogScrub.Scrub(frame, Roots);

        Assert.DoesNotContain("Alex", scrubbed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"in %LOCALAPPDATA%\Gungun\Services\SystemAppearance.cs:line 61", scrubbed);
    }

    [Fact]
    public void ATokenIsNotInTheMiddleOfAnUnrelatedWord()
    {
        // The match is on the root, not on a fragment, so a message that merely mentions a user name
        // in prose is not rewritten.
        var line = "The user Alex chose a theme.";

        Assert.Equal(line, LogScrub.Scrub(line, Roots));
    }
}
