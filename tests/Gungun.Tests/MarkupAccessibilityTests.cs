using System.Text.RegularExpressions;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Icon-only buttons. A tooltip is a hint for a mouse; Narrator reads the accessible name, and a
/// button whose only content is a glyph has none unless it is set. This scans the markup for the
/// pattern rather than trusting a reviewer to notice a new one.
/// </summary>
public sealed partial class MarkupAccessibilityTests
{
    [Fact]
    public void EveryIconButtonHasAnAccessibleName()
    {
        var offenders = new List<string>();

        foreach (var file in MarkupFiles())
        {
            var markup = File.ReadAllText(file);

            foreach (Match button in ButtonTag().Matches(markup))
            {
                var start = button.Index;
                var end = markup.IndexOf("</Button>", start, StringComparison.Ordinal);
                if (end < 0)
                {
                    continue;
                }

                var block = markup[start..end];
                // A localized name (loc:Loc.Name) is an accessible name too: it fills the same attached
                // property from the active language rather than from the markup.
                if (!block.Contains("<FontIcon", StringComparison.Ordinal) ||
                    block.Contains("AutomationProperties.Name", StringComparison.Ordinal) ||
                    block.Contains("loc:Loc.Name", StringComparison.Ordinal))
                {
                    continue;
                }

                var line = markup.Take(start).Count(c => c == '\n') + 1;
                offenders.Add($"{Path.GetFileName(file)}:{line}");
            }
        }

        Assert.True(
            offenders.Count == 0,
            "These icon-only buttons have no AutomationProperties.Name, so Narrator announces only \"button\": "
                + string.Join(", ", offenders));
    }

    private static IEnumerable<string> MarkupFiles()
    {
        var root = RepositoryRoot();
        return Directory.EnumerateFiles(Path.Combine(root, "Gungun"), "*.xaml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Walks up from the test binary until it finds the project directory.</summary>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gungun", "Gungun.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    [GeneratedRegex("<Button\\s")]
    private static partial Regex ButtonTag();
}
