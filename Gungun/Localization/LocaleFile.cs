using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Gungun.Localization;

/// <summary>
/// Reading one locale file, and the placeholder syntax its values are allowed to use.
/// </summary>
/// <remarks>
/// A locale file is a flat JSON object of <c>"dotted.key": "text"</c>. Flat because a missing key
/// should be one dictionary miss rather than a walk down a tree, and because a translator can see
/// every string in one scroll. Nothing here needs WinUI, so both halves are tested directly.
/// </remarks>
public static class LocaleFile
{
    /// <summary>UTF-8 with no BOM, which is what the validator writes and what translators save.</summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Parses one file's text into a keyed dictionary.
    /// </summary>
    /// <exception cref="JsonException">The file is not a flat object of strings.</exception>
    public static Dictionary<string, string> Parse(string json)
    {
        var raw = JsonSerializer.Deserialize<Dictionary<string, string?>>(json, Options)
            ?? new Dictionary<string, string?>();

        var strings = new Dictionary<string, string>(raw.Count, StringComparer.Ordinal);

        foreach (var (key, value) in raw)
        {
            // An empty string is a translator choosing to leave a line out, not a bug: the lookup
            // falls back to English rather than drawing nothing.
            strings[key] = value ?? string.Empty;
        }

        return strings;
    }

    /// <summary>Reads a locale file, or returns an empty set so a broken file costs one line, not the app.</summary>
    public static Dictionary<string, string> Read(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Services.AppLogger.Log($"The locale file {Path.GetFileName(path)} could not be read", ex);
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}

/// <summary>
/// <c>{name}</c> substitution, and the scan that finds placeholders without substituting them.
/// </summary>
/// <remarks>
/// One pass, no regular expressions, and a name that has no value is left alone rather than blanked
/// or thrown over: a missing argument should show up on screen as <c>{minutes}</c> in a build, which
/// is a bug report, instead of "in  minutes" which reads like a translation mistake. The validator
/// compares placeholder sets between en-US and every locale so it should not survive to a release.
/// </remarks>
public static class PlaceholderFormat
{
    /// <summary>Replaces every <c>{name}</c> that has a value; leaves the rest untouched.</summary>
    public static string Apply(string template, IReadOnlyDictionary<string, string>? values)
    {
        if (string.IsNullOrEmpty(template) || values is null || values.Count == 0 || template.IndexOf('{') < 0)
        {
            return template;
        }

        var builder = new StringBuilder(template.Length + 16);
        var index = 0;

        while (index < template.Length)
        {
            var open = template.IndexOf('{', index);

            if (open < 0)
            {
                builder.Append(template, index, template.Length - index);
                break;
            }

            var close = template.IndexOf('}', open + 1);

            if (close < 0)
            {
                builder.Append(template, index, template.Length - index);
                break;
            }

            builder.Append(template, index, open - index);

            var name = template.Substring(open + 1, close - open - 1);

            if (IsName(name) && values.TryGetValue(name, out var value))
            {
                builder.Append(value);
            }
            else
            {
                // Not a placeholder, or no value for it: keep the braces exactly as written.
                builder.Append(template, open, close - open + 1);
            }

            index = close + 1;
        }

        return builder.ToString();
    }

    /// <summary>The placeholder names in a template, in order, without duplicates.</summary>
    public static IReadOnlyList<string> Names(string? template)
    {
        var names = new List<string>();

        if (string.IsNullOrEmpty(template))
        {
            return names;
        }

        var index = 0;

        while (index < template.Length)
        {
            var open = template.IndexOf('{', index);

            if (open < 0)
            {
                break;
            }

            var close = template.IndexOf('}', open + 1);

            if (close < 0)
            {
                break;
            }

            var name = template.Substring(open + 1, close - open - 1);

            if (IsName(name) && !names.Contains(name))
            {
                names.Add(name);
            }

            index = close + 1;
        }

        return names;
    }

    private static bool IsName(string candidate)
    {
        if (candidate.Length == 0 || candidate.Length > 40)
        {
            return false;
        }

        foreach (var character in candidate)
        {
            if (!char.IsLetterOrDigit(character) && character != '_' && character != '.')
            {
                return false;
            }
        }

        return true;
    }
}
