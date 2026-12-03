using System;

namespace Gungun.Localization;

/// <summary>
/// The WinUI-free way to ask for a string when the English is already in code.
/// </summary>
/// <remarks>
/// The settings catalogue, the search index and the support copy are data tables: they hold their
/// English text so tests can read them and the search index can match what people type. Their
/// display form is a key with that English as the fallback, which is what this hands back - the
/// translated line when the active file has one, the table's own English when it does not.
///
/// <see cref="LocalizationService"/> installs the lookup when it is created; anything asked before
/// then (a unit test, a designer) simply gets the English it passed in.
/// </remarks>
public static class Strings
{
    private static Func<string, string?> _lookup = _ => null;

    /// <summary>The service's dictionary lookup, or null while the app is not running.</summary>
    internal static Func<string, string?> Lookup
    {
        get => _lookup;
        set => _lookup = value ?? (_ => null);
    }

    /// <summary>A translated line if one exists, otherwise the caller's own English.</summary>
    public static string Get(string key, string english)
    {
        try
        {
            var translated = _lookup(key);
            return string.IsNullOrEmpty(translated) ? english : translated;
        }
        catch (Exception)
        {
            // A language switch mid-render must not take a table down with it.
            return english;
        }
    }

    /// <summary>
    /// The same line with its placeholders filled, for the tables that count something out loud.
    /// The substitution runs after the lookup, so it lands on the translation and on the English
    /// floor alike and a language file never has to carry a formatted number.
    /// </summary>
    public static string Get(string key, string english, params (string Name, string Value)[] values)
    {
        var text = Get(key, english);
        foreach (var (name, value) in values)
        {
            text = text.Replace("{" + name + "}", value);
        }

        return text;
    }
}
