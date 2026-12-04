using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The repository is meant to hold one application project. A second tree was once kept beside
/// <c>Gungun/</c>, and a release was packaged from its stale output while the live site pointed at a
/// different copy entirely — so the layout itself is now under test. If this file starts failing, the
/// fix is to delete the duplicate, not to loosen the assertion.
/// </summary>
public sealed class RepositoryLayoutTests
{
    /// <summary>
    /// The working directory during a test run is the build output folder (for example
    /// <c>tests/Gungun.Tests/bin/Debug/net8.0</c>), so <c>Directory.GetFiles(".")</c> would search the
    /// wrong tree. Walk up to the folder that holds the solution instead.
    /// </summary>
    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Gungun.sln")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException(
            $"No Gungun.sln above {AppContext.BaseDirectory}; the test cannot locate the repository.");
    }

    /// <summary>Build output, dependencies and VCS metadata are not source projects.</summary>
    private static bool IsSourcePath(string path)
    {
        var normalised = path.Replace('\\', '/');

        return !normalised.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
            && !normalised.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
            && !normalised.Contains("/node_modules/", StringComparison.OrdinalIgnoreCase)
            && !normalised.Contains("/.git/", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ThereIsExactlyOneApplicationProject()
    {
        var root = RepositoryRoot();

        var projects = Directory
            .GetFiles(root, "*Gungun.csproj", SearchOption.AllDirectories)
            .Where(IsSourcePath)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            projects.Length == 1,
            $"Expected exactly one *Gungun.csproj, found {projects.Length}: {string.Join(", ", projects)}");

        Assert.Equal("Gungun/Gungun.csproj", projects[0]);
    }

    [Fact]
    public void TheSolutionHoldsOnlyTheAppAndItsTests()
    {
        var root = RepositoryRoot();
        var solution = Path.Combine(root, "Gungun.sln");

        Assert.True(File.Exists(solution), "The repository root should carry Gungun.sln.");

        var referenced = File
            .ReadAllLines(solution)
            .Where(line => line.StartsWith("Project(", StringComparison.Ordinal))
            .Select(line => line.Split(','))
            .Where(parts => parts.Length >= 2)
            .Select(parts => parts[1].Trim().Trim('"').Replace('\\', '/'))
            // Folder nodes ("tests") carry the same shape as a project; they are not projects.
            .Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            new[] { "Gungun/Gungun.csproj", "tests/Gungun.Tests/Gungun.Tests.csproj" },
            referenced);
    }
}
