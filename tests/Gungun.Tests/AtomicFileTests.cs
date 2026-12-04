using Gungun.Services;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// State files go through a temporary sibling so a crash or a full disk leaves the previous file
/// intact. The temporary name is unique per process and per write, which is what lets a licence
/// refresh and an activation write the same file without deleting each other's work.
/// </summary>
public sealed class AtomicFileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"gungun-atomic-{Guid.NewGuid():N}");

    public AtomicFileTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is not worth failing the suite over.
        }
    }

    private string Target => Path.Combine(_root, "state.json");

    private string[] Temps() => Directory.GetFiles(_root, "*.tmp");

    [Fact]
    public void ConcurrentWritersLeaveOneCompleteFileAndNoTemps()
    {
        // Two writers used to share one "{path}.tmp": whoever moved second failed, and either could
        // delete the other's file. Same target, sixteen writers.
        var contents = Enumerable.Range(0, 16).Select(index => $"writer {index}").ToArray();

        Parallel.ForEach(contents, text => AtomicFile.WriteAllText(Target, text));

        Assert.Contains(File.ReadAllText(Target), contents);
        Assert.Empty(Temps());
    }

    [Fact]
    public void AFailedReplaceKeepsTheOldFileAndClearsItsTemp()
    {
        File.WriteAllText(Target, "the old contents");

        // Hold the target open: the replace cannot land, so the write has to fail loudly and delete
        // the temp it already wrote rather than leaving a stray copy of the credential next to it.
        // Windows answers a locked destination with UnauthorizedAccessException, a full disk with
        // IOException; either way the write fails and the cleanup has to run.
        using (new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var failure = Record.Exception(() => AtomicFile.WriteAllText(Target, "the new contents"));
            Assert.True(failure is IOException or UnauthorizedAccessException, failure?.ToString());
        }

        Assert.Equal("the old contents", File.ReadAllText(Target));
        Assert.Empty(Temps());
    }
}
