using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.UI.Xaml;

namespace Gungun.Localization;

/// <summary>
/// The running language: the English fallback, the one active locale, and every piece of text that
/// has to change when the language does.
/// </summary>
/// <remarks>
/// Two dictionaries, never thirty-two. English is loaded once and kept because it is the floor
/// every other file is measured against; the active locale is loaded beside it and swapped. With
/// roughly a thousand strings per file that is well under half a megabyte resident, which is the
/// point of not merging every language into one table at startup.
///
/// Live switching is a list, not a tree walk. Every element that asks for a key registers itself
/// with the dependency property it wants filled; a language change re-fills those properties in
/// place. No window is rebuilt, no binding is torn down, and state - an open text box, a slider
/// being dragged, the notch mid-animation - survives untouched. Entries hold weak references, so a
/// flyout that is collected does not keep its key alive.
/// </remarks>
public sealed class LocalizationService : INotifyPropertyChanged
{
    private const string FolderName = "locales";

    private readonly List<Entry> _tracked = new();

    private Dictionary<string, string> _fallback = new(StringComparer.Ordinal);
    private Dictionary<string, string> _active = new(StringComparer.Ordinal);
    private bool _loaded;

    private LocalizationService()
    {
        // The script rules are part of the language, not of any one page: every registered window
        // follows the change, whether or not it is the one being looked at.
        LanguageChanged += (_, _) => ScriptTypography.ApplyAll();

        // Data tables in the settings layer hold English and ask for a translation by key; this is
        // the one door they use, so they stay free of WinUI and of this class.
        Strings.Lookup = key =>
        {
            if (_active.TryGetValue(key, out var localized) && localized.Length > 0)
            {
                return localized;
            }

            return _fallback.TryGetValue(key, out var english) && english.Length > 0 ? english : null;
        };
    }

    /// <summary>
    /// Registers a window's root so its text follows the Indic layout rules, and applies them now.
    /// Called once per window, after its tree is built.
    /// </summary>
    public void RegisterRoot(FrameworkElement root) => ScriptTypography.Attach(root);

    /// <summary>There is one language for the process, so there is one of these.</summary>
    public static LocalizationService Instance { get; } = new();

    /// <summary>What the person chose: a tag, or "auto" to follow Windows.</summary>
    public string RequestedCode { get; private set; } = LocaleRegistry.AutoCode;

    /// <summary>The file actually on screen. Equal to <see cref="RequestedCode"/> unless that is auto.</summary>
    public string ActiveCode { get; private set; } = LocaleRegistry.FallbackCode;

    /// <summary>The active language's own name, in its own script.</summary>
    public string ActiveNativeName => LocaleRegistry.NativeNameOf(ActiveCode);

    /// <summary>True when the person has not picked a language and the OS is deciding.</summary>
    public bool IsFollowingSystem => string.Equals(RequestedCode, LocaleRegistry.AutoCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>The metadata for the language on screen: code, names, and its script rules.</summary>
    public LocaleInfo CurrentLocale =>
        LocaleRegistry.Find(ActiveCode) ?? LocaleRegistry.All[0];

    /// <summary>Zero letter-spacing and generous lines are required by the Indic scripts.</summary>
    public bool IsIndic => CurrentLocale.ZeroLetterSpacing;

    /// <summary>Raised after the dictionaries and every tracked property have been updated.</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>The indexer, so a source-level binding can ask for <c>[some.key]</c>.</summary>
    public string this[string key] => Text(key);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Where the bundled files live: next to the executable, in <c>locales/</c>.</summary>
    public static string LocalesDirectory => Path.Combine(AppContext.BaseDirectory, FolderName);

    /// <summary>Loads English once and then the requested language. Safe to call twice.</summary>
    public void Initialize(string? requested)
    {
        LocaleRegistry.Load();

        if (!_loaded)
        {
            _fallback = LocaleFile.Read(Path.Combine(LocalesDirectory, LocaleRegistry.FallbackCode + ".json"));
            _loaded = true;

            if (_fallback.Count == 0)
            {
                // Missing English is a packaging bug, not a user problem: say so once, in the log the
                // support bundle includes, and keep going with keys humanised on screen.
                Services.AppLogger.Log($"The English locale file was not found in {LocalesDirectory}.");
            }
        }

        SetLanguage(requested);
    }

    /// <summary>
    /// Switches language. <c>auto</c> resolves against Windows, an explicit tag is taken as given,
    /// and an unsupported tag resolves to English through the same matcher the OS detection uses.
    /// </summary>
    public void SetLanguage(string? requested)
    {
        var wanted = string.IsNullOrWhiteSpace(requested) ? LocaleRegistry.AutoCode : requested.Trim();
        var resolved = string.Equals(wanted, LocaleRegistry.AutoCode, StringComparison.OrdinalIgnoreCase)
            ? DetectSystemLanguage()
            : LocaleRegistry.Match(wanted);

        var changed = !string.Equals(resolved, ActiveCode, StringComparison.OrdinalIgnoreCase) || RequestedCode != wanted;

        RequestedCode = string.Equals(wanted, LocaleRegistry.AutoCode, StringComparison.OrdinalIgnoreCase)
            ? LocaleRegistry.AutoCode
            : LocaleRegistry.Match(wanted);
        ActiveCode = resolved;
        LocaleRegistry.SetActive(resolved);

        _active = string.Equals(resolved, LocaleRegistry.FallbackCode, StringComparison.OrdinalIgnoreCase)
            ? _fallback
            : LocaleFile.Read(Path.Combine(LocalesDirectory, resolved + ".json"));

        if (_active.Count == 0)
        {
            // A locale that is listed but not shipped: English stands in, and the picker still shows
            // the choice that was made rather than silently forgetting it.
            _active = _fallback;
        }

        if (!changed)
        {
            return;
        }

        RefillTracked();
        LanguageChanged?.Invoke(this, EventArgs.Empty);

        // One line per switch, in the log the support bundle includes: which tag was asked for, which
        // file answered, and how many strings it held. A locale that fell back reads as it did.
        Services.AppLogger.Log($"Language: {RequestedCode} asked for, {ActiveCode} showing ({_active.Count} strings).");

        // A source with no tracked dependency property (a view model bound with x:Bind) hears about
        // the change through this, which is the only notification a plain property can raise for
        // "everything I return has a new value".
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    /// <summary>The string for a key: active file, then English, then a readable last resort.</summary>
    public string Text(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        if (_active.TryGetValue(key, out var localized) && localized.Length > 0)
        {
            return localized;
        }

        if (_fallback.TryGetValue(key, out var english) && english.Length > 0)
        {
            return english;
        }

        // Neither file has it: that is a code or packaging bug. Humanising the tail keeps the screen
        // readable ("Glass clarity", not "shellpage.glass-clarity") and the log names the real key.
        Services.AppLogger.Log($"Missing localization key: {key}");
        return Humanize(key);
    }

    /// <summary>Looks a key up and fills its <c>{placeholders}</c> from an anonymous object.</summary>
    public string Text(string key, object? values)
    {
        var template = Text(key);
        return values is null ? template : PlaceholderFormat.Apply(template, Pairs(values));
    }

    /// <summary>An English fallback and <c>{placeholders}</c> filled from an anonymous object.</summary>
    public string Text(string key, string english, object? values)
    {
        var template = Strings.Get(key, english) ?? english;
        return values is null ? template : PlaceholderFormat.Apply(template, Pairs(values));
    }

    /// <summary>Looks a key up and fills the named placeholders.</summary>
    public string Text(string key, params (string Name, object? Value)[] values)
    {
        var template = Text(key);

        if (values.Length == 0)
        {
            return template;
        }

        var map = new Dictionary<string, string>(values.Length, StringComparer.Ordinal);

        foreach (var (name, value) in values)
        {
            map[name] = Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
        }

        return PlaceholderFormat.Apply(template, map);
    }

    /// <summary>
    /// Ties a dependency property to a key. The property is filled now and re-filled on every
    /// language change; the element is held weakly, so this cannot keep a closed window alive.
    /// </summary>
    public void Bind(DependencyObject target, DependencyProperty property, string key)
    {
        if (target is null || property is null || string.IsNullOrEmpty(key))
        {
            return;
        }

        var entry = new Entry(new WeakReference<DependencyObject>(target), property, key);

        lock (_tracked)
        {
            _tracked.Add(entry);
        }

        Fill(entry);
    }

    /// <summary>
    /// The language Windows is set to, resolved to one of ours.
    /// </summary>
    /// <remarks>
    /// The ranked list first - it is what the user arranged in Settings, region variants included -
    /// and the .NET cultures after it as a second opinion for frameworks where the WinRT list is
    /// empty. Anything unrecognised ends at English, which is the same answer as "not translated".
    /// </remarks>
    public static string DetectSystemLanguage()
    {
        foreach (var tag in SystemTags())
        {
            // The ranked list can hold a language we do not ship first and one we do second (a
            // Swahili-then-English machine, say). Only a tag whose own language is one of ours stops
            // the search; the rest are skipped rather than being answered with English.
            if (SpeaksOneOfOurs(tag))
            {
                return LocaleRegistry.Match(tag);
            }
        }

        return LocaleRegistry.FallbackCode;
    }

    /// <summary>
    /// Whether a tag names a language this build ships, by code, primary language or a registry
    /// prefix. Used only to walk the OS's ranked list, not to choose the answer.
    /// </summary>
    private static bool SpeaksOneOfOurs(string? tag)
    {
        var normalized = LocaleRegistry.Normalize(tag);

        if (normalized.Length == 0)
        {
            return false;
        }

        var primary = normalized.Split('-')[0];

        return LocaleRegistry.All.Any(locale =>
            LocaleRegistry.Normalize(locale.Code) == normalized ||
            LocaleRegistry.Normalize(locale.Code).Split('-')[0] == primary ||
            locale.FallbackPrefixes.Any(prefix =>
            {
                var candidate = LocaleRegistry.Normalize(prefix);
                return candidate.Length > 0 &&
                       (normalized == candidate || normalized.StartsWith(candidate + "-", StringComparison.Ordinal));
            }));
    }

    /// <summary>The best guess at the OS language's own name, for the "System Default" row.</summary>
    public static string DetectSystemNativeName() => LocaleRegistry.NativeNameOf(DetectSystemLanguage());

    private static IEnumerable<string> SystemTags()
    {
        IEnumerable<string> ranked = Array.Empty<string>();

        try
        {
            ranked = global::Windows.Globalization.ApplicationLanguages.Languages;
        }
        catch (Exception ex)
        {
            Services.AppLogger.Log("The Windows language list could not be read", ex);
        }

        foreach (var tag in ranked)
        {
            yield return tag;
        }

        yield return CultureInfo.CurrentUICulture.Name;
        yield return CultureInfo.InstalledUICulture.Name;
    }

    private static Dictionary<string, string> Pairs(object values)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var property in values.GetType().GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0))
        {
            if (property.GetValue(values) is { } value)
            {
                map[property.Name] = Convert.ToString(value, CultureInfo.CurrentCulture) ?? string.Empty;
            }
        }

        return map;
    }

    private void RefillTracked()
    {
        var live = new List<Entry>(_tracked.Count);

        lock (_tracked)
        {
            foreach (var entry in _tracked)
            {
                if (entry.Target.TryGetTarget(out var target))
                {
                    Fill(entry, target);
                    live.Add(entry);
                }
            }

            _tracked.Clear();
            _tracked.AddRange(live);
        }
    }

    private void Fill(Entry entry)
    {
        if (entry.Target.TryGetTarget(out var target))
        {
            Fill(entry, target);
        }
    }

    private void Fill(Entry entry, DependencyObject target)
    {
        try
        {
            target.SetValue(entry.Property, Text(entry.Key));
        }
        catch (Exception ex)
        {
            // A property that has since been given a non-string value (or a closed element mid-teardown)
            // is not worth an exception on the UI thread.
            Services.AppLogger.Log($"Could not set a tracked property for {entry.Key}", ex);
        }
    }

    /// <summary>
    /// "shellpage.glass-clarity" becomes "Glass clarity". Only used when a key is genuinely absent
    /// from both files, so it is a debug-screen fallback rather than a rendering path.
    /// </summary>
    private static string Humanize(string key)
    {
        var tail = key[(key.LastIndexOf('.') + 1)..].Replace('-', ' ').Replace('_', ' ').Trim();
        return tail.Length == 0 ? key : char.ToUpperInvariant(tail[0]) + tail[1..];
    }

    private sealed record Entry(WeakReference<DependencyObject> Target, DependencyProperty Property, string Key)
    {
        // Records compare by value; the list only ever stores and reads, but overriding keeps a
        // future Remove from removing every entry that happens to share a key.
        public override int GetHashCode() => HashCode.Combine(Property, Key);
    }
}
