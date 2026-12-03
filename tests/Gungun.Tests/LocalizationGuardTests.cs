using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Three gates that keep thirty-two language files level with the code and with each other.
/// </summary>
/// <remarks>
/// The failure being guarded against is quiet. A new key lands in <c>en-US.json</c> and nowhere else
/// and one line reads English in every other language; or an English line is reworded and the key
/// still matches everywhere, so thirty-one files now say something the interface no longer says.
/// Neither shows up as a crash and neither is visible in a diff of a 500-key file.
///
/// So: parity and placeholder shape come from the files themselves, staleness comes from
/// <c>scripts/locale-source-hashes.json</c> (a short SHA-256 of each English value, refreshed only
/// when every translation has been updated), and the markup and code are scanned for literals that
/// never went through a locale file at all.
///
/// <c>scripts/locale-sync.py</c> is the tool that fixes what these tests report.
/// </remarks>
public sealed class LocalizationGuardTests
{
    private const string Source = "en-US";

    /// <summary>Words that carry no meaning of their own: brand and technical tokens, spelled as shipped.</summary>
    private static readonly HashSet<string> Untranslated = new(StringComparer.OrdinalIgnoreCase)
    {
        "Gungun", "MCP", "SQLCipher", "Dodo", "Ctrl", "Alt", "Shift", "Win", "Esc", "TTF", "OTF",
        "Bearer", "Authorization", "PR", "common", "JSON", "API", "URL", "GitHub", "Windows",
        "OAuth", "Android", "Pro", "Free", "OK", "ID", "PC", "iPhone", "Google", "Microsoft",
        "Enter", "HUD", "NLP", "TLS", "TCP", "USB", "HID", "OCR", "PDF", "PNG", "SVG", "ICO",
        "EXE", "MSIX", "DPI", "GPU", "CPU", "RAM", "vercel", "app",
    };

    private static readonly Regex Placeholder = new(@"\{([A-Za-z0-9_.]+)\}", RegexOptions.Compiled);

    /// <summary>Visible text properties in markup. <c>loc:Loc.*</c> is excluded: those already are keys.</summary>
    private static readonly Regex MarkupText = new(
        "(?<![\\w.:])(?:Text|Content|Header|Description|PlaceholderText|Subtitle|Title|OffContent|OnContent"
        + "|ToolTipService\\.ToolTip|AutomationProperties\\.Name)=\"([^\"]*)\"",
        RegexOptions.Compiled);

    /// <summary>The same properties, and the accessibility setters, as assigned from C#.</summary>
    private static readonly Regex CodeText = new(
        "(?:(?:^|[^\\w.])(?:Text|Content|Header|PlaceholderText|Title|Description|Subtitle)\\s*=\\s*"
        + "|(?:SetName|SetHelpText|SetToolTip|SetFullDescription)\\s*\\([^,]+,\\s*)(\\$?)\"((?:[^\"\\\\]|\\\\.)*)\"",
        RegexOptions.Compiled);

    // ------------------------------------------------------------------ the corpus

    [Fact]
    public void Every_language_carries_the_same_keys_as_English()
    {
        var english = ReadJson(Path.Combine(LocalesFolder, "en-US.json"));
        var problems = new List<string>();

        foreach (var code in LocaleCodes())
        {
            if (code == Source)
            {
                continue;
            }

            var data = ReadJson(Path.Combine(LocalesFolder, code + ".json"));
            var missing = english.Keys.Where(key => !data.ContainsKey(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();
            var empty = english.Keys.Where(key => !data.ContainsKey(key) || string.IsNullOrWhiteSpace(data[key])).ToList();
            var extra = data.Keys.Where(key => !english.ContainsKey(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();

            problems.AddRange(missing.Select(key => $"{code}: no value for '{key}' (English: {english[key]})"));
            problems.AddRange(empty.Where(key => !missing.Contains(key)).Select(key => $"{code}: '{key}' is blank"));
            problems.AddRange(extra.Select(key => $"{code}: '{key}' is not a key in en-US.json"));

            foreach (var key in english.Keys.Where(data.ContainsKey))
            {
                var wanted = Placeholders(english[key]);
                var found = Placeholders(data[key]);

                if (!wanted.SequenceEqual(found, StringComparer.Ordinal))
                {
                    problems.Add(
                        $"{code}: '{key}' has placeholders [{string.Join(", ", found)}] but English has "
                        + $"[{string.Join(", ", wanted)}]");
                }
            }
        }

        Assert.True(problems.Count == 0, Build(problems));
    }

    [Fact]
    public void No_translation_sits_on_an_English_the_source_has_moved_past()
    {
        // The hash of each English value is taken when its thirty-one translations are written. If
        // the English has changed since, every other language is now describing the old behaviour.
        var english = ReadJson(Path.Combine(LocalesFolder, "en-US.json"));
        var hashPath = Path.Combine(RepositoryRoot(), "scripts", "locale-source-hashes.json");

        Assert.True(File.Exists(hashPath), "scripts/locale-source-hashes.json is missing; run python scripts/locale-sync.py --seed once every locale is in parity.");

        var recorded = ReadHashFile(hashPath);
        var problems = new List<string>();

        foreach (var key in english.Keys)
        {
            if (!recorded.TryGetValue(key, out var before))
            {
                problems.Add($"'{key}' has no recorded English hash, so a reworded value could not be detected");
                continue;
            }

            var now = Hash(english[key]);

            if (!string.Equals(before, now, StringComparison.Ordinal))
            {
                problems.Add($"'{key}' was translated from different English: recorded {before}, English now {now}");
            }
        }

        foreach (var key in recorded.Keys.Where(key => !english.ContainsKey(key)))
        {
            problems.Add($"'{key}' was deleted from en-US.json but still has a recorded hash");
        }

        Assert.True(problems.Count == 0, Build(problems));
    }

    [Fact]
    public void Every_key_the_views_ask_for_exists_in_English()
    {
        // The English passed in code is the fallback for a missing key, so a stale one there is a
        // second, invisible copy of the string that drifts from the file it is supposed to mirror.
        var english = ReadJson(Path.Combine(LocalesFolder, "en-US.json"));
        var problems = new List<string>();

        foreach (var (path, line, key) in KeysAskedForInMarkup())
        {
            if (!english.ContainsKey(key))
            {
                problems.Add($"{Relative(path)}:{line}: '{key}' is not a key in en-US.json");
            }
        }

        foreach (var (path, line, key, fallback) in KeysAskedForInCode())
        {
            if (!english.TryGetValue(key, out var value))
            {
                problems.Add($"{Relative(path)}:{line}: '{key}' is not a key in en-US.json");
            }
            else if (fallback is not null && !string.Equals(value, fallback, StringComparison.Ordinal))
            {
                problems.Add(
                    $"{Relative(path)}:{line}: '{key}' falls back to \"{fallback}\" but en-US.json says \"{value}\"");
            }
        }

        Assert.True(problems.Count == 0, Build(problems));
    }

    [Fact]
    public void No_markup_or_code_carries_a_hardcoded_ui_string()
    {
        var problems = new List<string>();

        foreach (var path in SourceFiles(".xaml"))
        {
            foreach (var (line, value) in LiteralMarkup(path))
            {
                problems.Add($"{Relative(path)}:{line}: {value}");
            }
        }

        foreach (var path in SourceFiles(".cs"))
        {
            foreach (var (line, value) in LiteralCode(path))
            {
                problems.Add($"{Relative(path)}:{line}: {value}");
            }
        }

        Assert.True(
            problems.Count == 0,
            Build(
                problems,
                "Every line above is user-facing text that never passed through a locale file. Put it behind a key with "
                + "loc:Loc.* in markup or Loc.T(\"key\", \"English\") / Strings.Get in code, add it to all thirty-two "
                + "locale files, or - only for a glyph, a number, a unit or punctuation joining two localized halves - "
                + "mark the line with an l10n-ignore comment."));
    }

    // ------------------------------------------------------------------- scanning

    private static IEnumerable<(string Path, int Line, string Key)> KeysAskedForInMarkup()
    {
        var markup = new Regex("loc:Loc\\.(?:Text|Content|Header|Placeholder|Name|ToolTip)=\"([^\"]+)\"", RegexOptions.Compiled);

        foreach (var path in SourceFiles(".xaml"))
        {
            var lines = File.ReadAllLines(path);

            for (var index = 0; index < lines.Length; index++)
            {
                foreach (Match match in markup.Matches(lines[index]))
                {
                    yield return (path, index + 1, match.Groups[1].Value);
                }
            }
        }
    }

    private static IEnumerable<(string Path, int Line, string Key, string? Fallback)> KeysAskedForInCode()
    {
        var called = new Regex(
            "(?:Loc\\.T|Strings\\.Get|Instance\\.Text|Loc\\.Set)\\s*\\(\\s*(?:[^,\"]+,\\s*[^,\"]+,\\s*)?\"([^\"]+)\"(?:\\s*,\\s*\"((?:[^\"\\\\]|\\\\.)*)\")?",
            RegexOptions.Compiled);

        foreach (var path in SourceFiles(".cs"))
        {
            var lines = File.ReadAllLines(path);
            var text = string.Join("\n", lines);

            foreach (Match match in called.Matches(text))
            {
                var key = match.Groups[1].Value;
                var fallback = match.Groups[2].Success ? Unescape(match.Groups[2].Value) : null;
                var line = text.Take(match.Index).Count(c => c == '\n') + 1;

                // A bare Loc.T("key") has no English to compare against; the file is the only copy.
                yield return (path, line, key, fallback);
            }
        }
    }

    private static IEnumerable<(int Line, string Value)> LiteralMarkup(string path)
    {
        var lines = File.ReadAllLines(path);

        for (var index = 0; index < lines.Length; index++)
        {
            if (Ignored(lines, index))
            {
                continue;
            }

            foreach (Match match in MarkupText.Matches(lines[index]))
            {
                var value = match.Groups[1].Value;

                if (value.StartsWith('{') || CarriesOnlyUntranslatedWords(value))
                {
                    continue;
                }

                yield return (index + 1, value);
            }
        }
    }

    private static IEnumerable<(int Line, string Value)> LiteralCode(string path)
    {
        var lines = File.ReadAllLines(path);

        for (var index = 0; index < lines.Length; index++)
        {
            if (Ignored(lines, index))
            {
                continue;
            }

            foreach (Match match in CodeText.Matches(lines[index]))
            {
                // A "{name} now opens..." string is fine as long as the words around the hole are not
                // English: strip the holes and look at what is left.
                var value = Placeholder.Replace(match.Groups[2].Value, " ");

                if (CarriesOnlyUntranslatedWords(value))
                {
                    continue;
                }

                yield return (index + 1, match.Groups[2].Value);
            }
        }
    }

    /// <summary>An l10n-ignore comment silences its own line and the one after it.</summary>
    private static bool Ignored(string[] lines, int index) =>
        lines[index].Contains("l10n-ignore", StringComparison.Ordinal)
        || (index > 0 && lines[index - 1].Contains("l10n-ignore", StringComparison.Ordinal));

    /// <summary>
    /// True when nothing is left to translate once glyphs, numbers, punctuation and brand tokens are
    /// taken out: "Gungun", "? — 12%", "CRM" and "·" all pass, "Save changes" does not.
    /// </summary>
    private static bool CarriesOnlyUntranslatedWords(string value)
    {
        foreach (Match word in Regex.Matches(value, "[A-Za-z][A-Za-z'\\-]*"))
        {
            if (!Untranslated.Contains(word.Value))
            {
                return false;
            }
        }

        return true;
    }

    private static string Unescape(string value) =>
        value.Replace("\\\"", "\"", StringComparison.Ordinal)
            .Replace("\\n", "\n", StringComparison.Ordinal)
            .Replace("\\\\", "\\", StringComparison.Ordinal);

    private static IEnumerable<string> SourceFiles(string extension) =>
        Directory
            .EnumerateFiles(Path.Combine(RepositoryRoot(), "Gungun"), "*" + extension, SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

    // -------------------------------------------------------------------- helpers

    private static List<string> Placeholders(string value) =>
        Placeholder.Matches(value ?? string.Empty)
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..12].ToLowerInvariant();

    private static string Build(IEnumerable<string> problems, string? advice = null)
    {
        var shown = problems.Take(40).ToList();
        var builder = new StringBuilder();
        builder.AppendLine("The locale files are not level with en-US.json:");
        builder.AppendLine();

        foreach (var problem in shown)
        {
            builder.AppendLine("  " + problem);
        }

        var rest = problems.Count() - shown.Count;

        if (rest > 0)
        {
            builder.AppendLine($"  ... and {rest} more");
        }

        builder.AppendLine();
        builder.AppendLine(advice ?? string.Empty);
        builder.AppendLine("Run `python scripts/locale-sync.py --diff` for the machine-readable list, then `--apply` a delta patch.");
        return builder.ToString();
    }

    private static Dictionary<string, string> ReadJson(string path)
    {
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.String)
            {
                values[property.Name] = property.Value.GetString() ?? string.Empty;
            }
        }

        return values;
    }

    /// <summary>The recorded English hashes, which sit one level down under <c>keys</c>.</summary>
    private static Dictionary<string, string> ReadHashFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var entry in document.RootElement.GetProperty("keys").EnumerateObject())
        {
            values[entry.Name] = entry.Value.GetString() ?? string.Empty;
        }

        return values;
    }

    private static IEnumerable<string> LocaleCodes()
    {
        var registry = File.ReadAllText(Path.Combine(LocalesFolder, "registry.json"));
        using var document = JsonDocument.Parse(registry);

        foreach (var locale in document.RootElement.GetProperty("locales").EnumerateArray())
        {
            yield return locale.GetProperty("code").GetString()!;
        }
    }

    private static string LocalesFolder => Path.Combine(RepositoryRoot(), "locales");

    /// <summary>Walks up from the test binary until it finds the project directory.</summary>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gungun", "Gungun.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.True(directory is not null, "Could not find the Gungun project above the test output.");
        return directory!.FullName;
    }

    private static string Relative(string path) =>
        Path.GetRelativePath(RepositoryRoot(), path).Replace('\\', '/');
}
