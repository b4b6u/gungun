using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// crashlog.txt is the file a user hands over for support, so what it contains is a privacy promise:
/// the report has to describe the fault without describing the person. These assert on the file that
/// is actually written, not on LogScrub, which has tests of its own.
/// </summary>
public sealed class CrashReporterTests : IDisposable
{
    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "gungun-crash-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void AReportOnDiskCarriesNoProfilePath()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "crashlog.txt");
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Exception failure;
        try
        {
            throw new InvalidOperationException($@"The shelf file {profile}\Documents\shelf.json could not be opened.");
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        CrashReporter.WriteTo(path, $@"Shelf load from {_folder}", failure);

        var written = File.ReadAllText(path);

        // Still a report: the header, the context and the exception survive the scrub.
        Assert.Contains("context : Shelf load from %TEMP%", written);
        Assert.Contains("InvalidOperationException", written);

        // And the account name does not, in the message, the stack frame or the context line.
        Assert.Contains("%USERPROFILE%", written);
        Assert.DoesNotContain($@"Users\{Environment.UserName}", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(profile, written, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temp folder is not worth failing a test run over.
        }
    }
}
