using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Gungun.Localization;

/// <summary>One bundled language: its tag, the names it is listed under, and its script's rules.</summary>
public sealed record LocaleInfo(
    string Code,
    string Name,
    string NativeName,
    IReadOnlyList<string> FallbackPrefixes,
    bool ZeroLetterSpacing)
{
    /// <summary>"తెలుగు — Telugu", the way the picker lists it.</summary>
    public string Display => $"{NativeName} — {Name}";

    /// <summary>
    /// How this language writes a date, or the English shapes when the registry says nothing. Every
    /// locale shipped today names its own, so the fallback is for a hand-written entry in a test.
    /// </summary>
    public DateFormats Formats { get; init; } = DateFormats.English;
}

/// <summary>
/// The 32 languages this build ships and the rules for choosing one from a tag the OS hands us.
/// </summary>
/// <remarks>
/// <c>locales/registry.json</c> is the single source of truth - it ships beside the locale files and
/// is read once at startup, so adding a language is a data change rather than a code change. The
/// order in that file is meaningful: matching walks it in order, which is what makes Traditional
/// Chinese's "zh-Hant"/"zh-HK" prefixes win over Simplified Chinese's bare "zh".
///
/// If the registry cannot be read the app still runs: English is built in as the one fallback, and
/// the picker degrades to a single row rather than to an empty page.
/// </remarks>
public static class LocaleRegistry
{
    /// <summary>The language every other one falls back to, and the only one guaranteed complete.</summary>
    public const string FallbackCode = "en-US";

    /// <summary>The setting that means "follow Windows", rather than a tag of its own.</summary>
    public const string AutoCode = "auto";

    private static readonly LocaleInfo EnglishOnly = new(
        FallbackCode,
        "English",
        "English",
        new[] { "en" },
        ZeroLetterSpacing: false);

    /// <summary>
    /// The language on screen, for the rules that have no window to ask: date shapes, priority flags,
    /// sort labels. Written only by <see cref="LocalizationService"/> when the language changes.
    /// </summary>
    public static LocaleInfo Active { get; private set; } = EnglishOnly;

    /// <summary>Records the language on screen. A tag with no entry leaves English standing.</summary>
    public static void SetActive(string? code) => Active = Find(code) ?? EnglishOnly;

    private static IReadOnlyList<LocaleInfo> _all = new[] { EnglishOnly };
    private static bool _loaded;

    /// <summary>
    /// Every bundled language, in registry order. Reading this loads the registry on first touch, so
    /// anything that asks a question about a tag - the settings repair at startup, the picker, the
    /// matcher - sees the shipped list without having to know that <see cref="Load"/> exists.
    /// </summary>
    public static IReadOnlyList<LocaleInfo> All
    {
        get
        {
            Load();
            return _all;
        }
    }

    /// <summary>Where the files live: next to the executable, in <c>locales/</c>.</summary>
    public static string Directory => Path.Combine(AppContext.BaseDirectory, "locales");

    /// <summary>
    /// Reads <c>registry.json</c> from the running app's folder. Idempotent, because the answer cannot
    /// change while the app runs; an explicit directory always re-reads, which is what the tests use.
    /// </summary>
    public static void Load(string? directory = null)
    {
        if (_loaded && directory is null)
        {
            return;
        }

        var folder = directory ?? Directory;

        try
        {
            var path = Path.Combine(folder, "registry.json");
            var json = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<RegistryFile>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            });

            var locales = parsed?.Locales?
                .Where(locale => !string.IsNullOrWhiteSpace(locale.Code))
                .Select(locale => new LocaleInfo(
                    locale.Code!.Trim(),
                    locale.Name ?? locale.Code!,
                    string.IsNullOrWhiteSpace(locale.NativeName) ? locale.Code! : locale.NativeName,
                    (locale.FallbackPrefixes ?? Array.Empty<string>())
                        .Where(prefix => !string.IsNullOrWhiteSpace(prefix))
                        .ToArray(),
                    locale.ZeroLetterSpacing)
                {
                    Formats = locale.DateFormats?.ToFormats(locale.Culture ?? locale.Code!.Trim()) ?? DateFormats.English,
                })
                .ToList();

            if (locales is { Count: > 0 })
            {
                _all = locales;
            }
            else
            {
                Services.AppLogger.Log($"The locale registry at {path} listed no languages.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Services.AppLogger.Log($"The locale registry could not be read from {folder}", ex);
        }

        _loaded = true;
    }

    /// <summary>The locale for a code, or null. Case-insensitive, because tags arrive from many places.</summary>
    public static LocaleInfo? Find(string? code) =>
        string.IsNullOrWhiteSpace(code)
            ? null
            : All.FirstOrDefault(locale => string.Equals(locale.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a stored setting names a language this build has a file for.</summary>
    public static bool IsSupported(string? code) => Find(code) is not null;

    /// <summary>
    /// Resolves an OS or user tag to one of the bundled languages.
    /// </summary>
    /// <remarks>
    /// Three passes, in this order:
    /// 1. the exact code, so "te-IN" is Telugu and not the first locale whose prefix is "te";
    /// 2. registry order with boundary-safe prefixes - the tag equals a prefix or starts with it
    ///    followed by a hyphen. "bn-BD" reaches Bengali, "ta-SG" and "ta-LK" reach Tamil, "zh-Hant-HK"
    ///    reaches Traditional Chinese before Simplified Chinese's bare "zh" is considered. The
    ///    hyphen check is what stops "in" swallowing "id-ID" or "no" matching "nl-NL";
    /// 3. English, which is the promise the fallback makes.
    /// </remarks>
    public static string Match(string? requested)
    {
        var tag = Normalize(requested);

        if (tag.Length == 0)
        {
            return FallbackCode;
        }

        var exact = All.FirstOrDefault(locale => string.Equals(Normalize(locale.Code), tag, StringComparison.Ordinal));

        if (exact is not null)
        {
            return exact.Code;
        }

        foreach (var locale in All)
        {
            foreach (var prefix in locale.FallbackPrefixes)
            {
                var normalized = Normalize(prefix);

                if (normalized.Length > 0 &&
                    (tag.Equals(normalized, StringComparison.Ordinal) || tag.StartsWith(normalized + "-", StringComparison.Ordinal)))
                {
                    return locale.Code;
                }
            }
        }

        return FallbackCode;
    }

    /// <summary>The native name for a code, or English when it is not one of ours.</summary>
    public static string NativeNameOf(string? code) => Find(code)?.NativeName ?? FallbackCode;

    /// <summary>The script rules for a code: true for the seven Indic languages.</summary>
    public static bool ZeroLetterSpacingFor(string? code) => Find(code)?.ZeroLetterSpacing ?? false;

    /// <summary>Lower-cased with underscores folded to hyphens, which is how tags are compared.</summary>
    public static string Normalize(string? tag) =>
        (tag ?? string.Empty).Trim().Replace('_', '-').ToLowerInvariant();

    private sealed class RegistryFile
    {
        public int SchemaVersion { get; set; }

        public string? DefaultLocale { get; set; }

        public List<RegistryEntry>? Locales { get; set; }
    }

    private sealed class RegistryEntry
    {
        public string? Code { get; set; }

        public string? Name { get; set; }

        public string? NativeName { get; set; }

        public string[]? FallbackPrefixes { get; set; }

        public string? Direction { get; set; }

        public bool ZeroLetterSpacing { get; set; }

        public string? Culture { get; set; }

        public DateFormatEntry? DateFormats { get; set; }
    }

    /// <summary>One language's date shapes, as the registry writes them.</summary>
    private sealed class DateFormatEntry
    {
        public string? LongDate { get; set; }

        public string? WeekdayDate { get; set; }

        public string? FullDate { get; set; }

        public string? DayMonth { get; set; }

        public string? Weekday { get; set; }

        public string? WeekdayLong { get; set; }

        public string? Time { get; set; }

        public string? HourOnly { get; set; }

        public string? Month { get; set; }

        /// <summary>A shape the registry leaves out keeps the English pattern rather than a blank.</summary>
        public DateFormats ToFormats(string culture) => new(
            culture,
            LongDate ?? DateFormats.English.LongDate,
            WeekdayDate ?? DateFormats.English.WeekdayDate,
            FullDate ?? DateFormats.English.FullDate,
            DayMonth ?? DateFormats.English.DayMonth,
            Weekday ?? DateFormats.English.Weekday,
            WeekdayLong ?? DateFormats.English.WeekdayLong,
            Time ?? DateFormats.English.Time,
            HourOnly ?? DateFormats.English.HourOnly,
            Month ?? DateFormats.English.Month);
    }
}
