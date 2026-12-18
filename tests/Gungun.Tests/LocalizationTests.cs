using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Gungun.Localization;
using Gungun.Services.Backup;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The language rules: which bundled locale an OS tag resolves to, and how a key becomes a line of
/// text. The files themselves are validated by <c>scripts/validate-locales.ps1</c>, because the
/// check that matters there is parity across thirty-two files rather than a property of one.
/// </summary>
public sealed class LocalizationTests
{
    private static string LocalesFolder
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, "locales", "registry.json");

                if (File.Exists(candidate))
                {
                    return Path.Combine(directory.FullName, "locales");
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("Could not find the locales folder above the test output.");
        }
    }

    static LocalizationTests() => LocaleRegistry.Load(LocalesFolder);

    [Fact]
    public void The_registry_ships_thirty_two_languages_starting_with_english()
    {
        Assert.Equal(32, LocaleRegistry.All.Count);
        Assert.Equal("en-US", LocaleRegistry.All[0].Code);
        Assert.Equal(32, LocaleRegistry.All.Select(locale => locale.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Traditional_chinese_is_listed_before_simplified()
    {
        // Matching walks the registry in order, so the bare "zh" prefix must come after the
        // Traditional prefixes or every Traditional tag would land on Simplified.
        var codes = LocaleRegistry.All.Select(locale => locale.Code).ToList();

        Assert.True(codes.IndexOf("zh-TW") < codes.IndexOf("zh-CN"));
    }

    [Theory]
    [InlineData("te-IN", "te-IN")]
    [InlineData("TE-in", "te-IN")]
    [InlineData("te", "te-IN")]
    [InlineData("bn-BD", "bn-IN")]
    [InlineData("ta-SG", "ta-IN")]
    [InlineData("ta-LK", "ta-IN")]
    [InlineData("de-AT", "de-DE")]
    [InlineData("es-MX", "es-419")]
    [InlineData("zh-Hant-HK", "zh-TW")]
    [InlineData("zh-HK", "zh-TW")]
    [InlineData("zh-MO", "zh-TW")]
    [InlineData("zh-SG", "zh-CN")]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("zh", "zh-CN")]
    [InlineData("in-ID", "id-ID")]
    [InlineData("nb-NO", "nb-NO")]
    [InlineData("no-NO", "nb-NO")]
    [InlineData("sw-KE", "en-US")]
    [InlineData("", "en-US")]
    [InlineData(null, "en-US")]
    [InlineData("te_IN", "te-IN")]
    public void Os_tags_land_on_a_bundled_language(string? tag, string expected)
    {
        Assert.Equal(expected, LocaleRegistry.Match(tag));
    }

    [Fact]
    public void A_prefix_only_matches_on_a_boundary()
    {
        // "in" is an Indonesian prefix, but it must not swallow a tag that merely starts with those
        // letters; the match is equality or the hyphen that follows a language subtag.
        Assert.Equal("en-US", LocaleRegistry.Match("inuit-CA"));
        Assert.Equal("id-ID", LocaleRegistry.Match("in-ID"));
    }

    [Fact]
    public void The_seven_indic_languages_ask_for_zero_letter_spacing()
    {
        var indic = LocaleRegistry.All.Where(locale => locale.ZeroLetterSpacing).Select(locale => locale.Code).OrderBy(code => code);
        Assert.Equal(new[] { "bn-IN", "hi-IN", "kn-IN", "ml-IN", "mr-IN", "ta-IN", "te-IN" }, indic);
    }

    [Fact]
    public void Every_registry_entry_has_a_file_and_a_native_name()
    {
        foreach (var locale in LocaleRegistry.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(locale.NativeName), locale.Code);
            Assert.True(File.Exists(Path.Combine(LocalesFolder, locale.Code + ".json")), locale.Code + ".json");
        }
    }

    [Fact]
    public void The_english_file_has_no_empty_values_and_no_duplicate_keys()
    {
        var json = File.ReadAllText(Path.Combine(LocalesFolder, "en-US.json"));
        var strings = LocaleFile.Parse(json);

        Assert.True(strings.Count > 200, $"only {strings.Count} keys");
        Assert.All(strings, pair => Assert.False(string.IsNullOrWhiteSpace(pair.Value), pair.Key));

        // A duplicate key in JSON silently keeps the last one; count them from the raw text.
        using var document = JsonDocument.Parse(json);
        var keys = document.RootElement.EnumerateObject().Select(property => property.Name).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Placeholders_are_filled_and_unknown_ones_survive()
    {
        var values = new Dictionary<string, string> { ["minutes"] = "5", ["name"] = "Gungun", ["count"] = "3" };

        Assert.Equal("Focus in 5 minutes", PlaceholderFormat.Apply("Focus in {minutes} minutes", values));
        Assert.Equal("Gungun has 3 clips", PlaceholderFormat.Apply("{name} has {count} clips", values));
        Assert.Equal("{minutes}", PlaceholderFormat.Apply("{minutes}", new Dictionary<string, string>()));
        Assert.Equal("100% {not-a-placeholder}", PlaceholderFormat.Apply("100% {not-a-placeholder}", values));
    }

    [Fact]
    public void Placeholder_names_are_found_in_order_without_duplicates()
    {
        Assert.Equal(new[] { "count", "name" }, PlaceholderFormat.Names("{count} and {name} and {count}"));
        Assert.Empty(PlaceholderFormat.Names("no placeholders"));
    }

    [Fact]
    public void A_missing_translation_falls_back_to_the_english_it_was_written_with()
    {
        Strings.Lookup = _ => null;
        Assert.Equal("Save", Strings.Get("common.save", "Save"));

        Strings.Lookup = key => key == "common.save" ? "Sichern" : null;
        Assert.Equal("Sichern", Strings.Get("common.save", "Save"));
        Assert.Equal("Cancel", Strings.Get("common.cancel", "Cancel"));
    }

    [Fact]
    public void Settings_accept_only_a_shipped_language_or_auto()
    {
        // Explicit, so the answer does not depend on which test touched the registry first: this is
        // the check the startup repair makes, and it has to see the shipped list to be meaningful.
        LocaleRegistry.Load(LocalesFolder);

        var settings = new Gungun.Settings.WorkspaceSettings { Language = "mr-IN" };
        settings.Normalize();
        Assert.Equal("mr-IN", settings.Language);

        settings.Language = "kl-GL";
        settings.Normalize();
        Assert.Equal("auto", settings.Language);
    }

    [Fact]
    public void Asking_about_a_tag_reads_the_shipped_registry_without_being_told_to()
    {
        // The settings repair runs before anything calls Load(), so the registry has to load itself
        // on first use; otherwise a saved "de-DE" looks unsupported and the startup pass quietly
        // resets it to auto, which is how the first frame came up English with German on disk.
        LocaleRegistry.Load(LocalesFolder);

        Assert.True(LocaleRegistry.IsSupported("de-DE"));
        Assert.Equal("de-DE", LocaleRegistry.Match("de-DE"));
        Assert.Equal("Heutige Aufgaben", LocaleFile.Read(Path.Combine(LocalesFolder, "de-DE.json"))["mainwindow.today-s-tasks"]);
    }

    [Fact]
    public void Every_key_the_windows_ask_for_is_in_the_English_file()
    {
        // The one gap a translator cannot see: a key typed into XAML or into a call site that no file
        // carries. On screen it shows the English the call site passed, so nothing looks broken until
        // someone switches language and that one line stays English. Walk the source instead.
        LocaleRegistry.Load(LocalesFolder);
        var english = LocaleFile.Read(Path.Combine(LocalesFolder, "en-US.json"));

        var missing = new List<string>();

        var markup = new System.Text.RegularExpressions.Regex(
            @"loc:Loc\.(?:Text|Content|Header|Placeholder|Name|ToolTip)=""([^""]+)""");

        var code = new System.Text.RegularExpressions.Regex(
            @"(?:Loc\.T|Instance\.Text|Strings\.Get)\(\s*""([^""]+)""");

        foreach (var file in SourceFiles("*.xaml"))
        {
            Collect(markup, File.ReadAllText(file), Path.GetFileName(file), english, missing);
        }

        foreach (var file in SourceFiles("*.cs"))
        {
            Collect(code, File.ReadAllText(file), Path.GetFileName(file), english, missing);
        }

        Assert.True(
            missing.Count == 0,
            "Keys with no English line:" + Environment.NewLine + string.Join(Environment.NewLine, missing.Distinct()));
    }

    private static void Collect(
        System.Text.RegularExpressions.Regex pattern,
        string text,
        string file,
        IReadOnlyDictionary<string, string> english,
        List<string> missing)
    {
        foreach (System.Text.RegularExpressions.Match match in pattern.Matches(text))
        {
            var key = match.Groups[1].Value;

            if (!english.ContainsKey(key))
            {
                missing.Add($"{file}: {key}");
            }
        }
    }

    /// <summary>The app's own source, found above the test output rather than copied into it.</summary>
    private static IEnumerable<string> SourceFiles(string pattern)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gungun", "Gungun.csproj")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new DirectoryNotFoundException("Could not find the Gungun project above the test output.");
        }

        return Directory
            .EnumerateFiles(Path.Combine(directory.FullName, "Gungun"), pattern, SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Conflict_column_names_use_the_active_language()
    {
        var previous = Strings.Lookup;
        try
        {
            Strings.Lookup = key => key switch
            {
                "settingswindow.sync-column-title" => "Titre",
                "settingswindow.sync-column-priority" => "Priorité",
                _ => null,
            };

            Assert.Equal("Titre: B title", CloudBackup.LocalizeColumnSummary("Title: B title"));
            Assert.Equal(
                "Titre: B title · Priorité: 2",
                CloudBackup.LocalizeColumnSummary("Title: B title · Priority: 2"));
            Assert.Equal(
                "Titre: B title · unknown: 1",
                CloudBackup.LocalizeColumnSummary("Title: B title · unknown: 1"));
        }
        finally
        {
            Strings.Lookup = previous;
        }
    }

    [Fact]
    public void Conflict_notice_uses_the_singular_line_for_one_conflict()
    {
        var previous = Strings.Lookup;
        try
        {
            Strings.Lookup = key => key switch
            {
                "settingswindow.sync-conflicts-found-one" =>
                    "La synchronisation a trouvé 1 conflit. Ouvrez Cloud Sync pour le résoudre.",
                "settingswindow.sync-conflicts-found" =>
                    "La synchronisation a trouvé {count} conflits. Ouvrez Cloud Sync pour les résoudre.",
                _ => null,
            };

            Assert.Equal(
                "La synchronisation a trouvé 1 conflit. Ouvrez Cloud Sync pour le résoudre.",
                BackupAutomation.ConflictNotice(1));
            Assert.Equal(
                "La synchronisation a trouvé 2 conflits. Ouvrez Cloud Sync pour les résoudre.",
                BackupAutomation.ConflictNotice(2));
        }
        finally
        {
            Strings.Lookup = previous;
        }
    }

    [Fact]
    public void Every_language_writes_dates_in_its_own_order()
    {
        // "23 Nov" on a Japanese screen is the giveaway that the date was formatted with whatever the
        // machine was set to rather than the language the person chose. The pattern is per language in
        // the registry, and the culture the month and weekday names come from travels with it.
        LocaleRegistry.Load(LocalesFolder);

        var when = new DateTime(2026, 11, 23, 15, 5, 0);

        Assert.Equal("Nov 23", LocaleRegistry.Find("en-US")!.Formats.Format(DateShape.DayMonth, when));
        Assert.Equal("23. Nov.", LocaleRegistry.Find("de-DE")!.Formats.Format(DateShape.DayMonth, when));
        Assert.Equal("11月23日", LocaleRegistry.Find("ja-JP")!.Formats.Format(DateShape.DayMonth, when));
        Assert.Equal("11月23日", LocaleRegistry.Find("zh-CN")!.Formats.Format(DateShape.DayMonth, when));

        // A 24-hour language does not borrow "PM" from English, and English keeps its own.
        Assert.Equal("15:05", LocaleRegistry.Find("de-DE")!.Formats.Format(DateShape.Time, when));
        Assert.Equal("15:05", LocaleRegistry.Find("ja-JP")!.Formats.Format(DateShape.Time, when));
        Assert.Equal("3:05 PM", LocaleRegistry.Find("en-US")!.Formats.Format(DateShape.Time, when));
    }

    [Fact]
    public void Every_shipped_language_names_a_date_shape()
    {
        // A missing pattern would silently fall back to English and look like a translation gap.
        LocaleRegistry.Load(LocalesFolder);

        foreach (var locale in LocaleRegistry.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.Culture), locale.Code);
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.LongDate), locale.Code);
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.WeekdayDate), locale.Code);
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.FullDate), locale.Code);
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.DayMonth), locale.Code);
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.Weekday), locale.Code);
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.Time), locale.Code);
            Assert.False(string.IsNullOrWhiteSpace(locale.Formats.HourOnly), locale.Code);
        }
    }
}
