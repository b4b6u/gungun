using System.Text.Json.Serialization;

using Gungun.Localization;
namespace Gungun.Pro.Clips;

public enum ClipKind
{
    Text,
    Link,
    Image,
}

/// <summary>
/// One thing that was on the clipboard. Kept as plain data with a file path rather than a live image,
/// because the whole point is that it survives the app being closed and reopened tomorrow.
/// </summary>
internal sealed class ClipItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public ClipKind Kind { get; set; }

    /// <summary>The text, or the URL. Null for an image.</summary>
    public string? Text { get; set; }

    /// <summary>File name inside the clips folder. Only set for images.</summary>
    public string? FileName { get; set; }

    /// <summary>File name of the small copy used on the board. Only set for images.</summary>
    public string? ThumbnailName { get; set; }

    /// <summary>Host of a copied link, for the card's caption.</summary>
    public string? Domain { get; set; }

    /// <summary>
    /// What the system's recognizer read out of a shot, or null while it has not been read. Empty
    /// string means "read, and there was nothing in it", which is worth remembering so the
    /// recognizer is not asked about the same picture every launch.
    /// </summary>
    public string? OcrText { get; set; }

    public DateTime CapturedAt { get; set; } = DateTime.Now;

    /// <summary>"Copied · 8:12 PM" for a text clip, the clock alone for a shot.</summary>
    [JsonIgnore]
    public string Caption => Kind == ClipKind.Image
        ? Dates.When(DateShape.Time, CapturedAt)
        : $"Copied · {CapturedAt:h:mm tt}";

    [JsonIgnore]
    public bool HasImage => Kind == ClipKind.Image && FileName is not null;

    [JsonIgnore]
    public string Preview => Kind == ClipKind.Image ? string.Empty : ClipClassifier.PreviewOf(Text);

    /// <summary>True only for a shot whose text was read and is worth copying.</summary>
    [JsonIgnore]
    public bool HasOcrText => OcrText is { Length: > 0 };
}

/// <summary>
/// Turning a clipboard payload into the three things the board shows. Kept free of WinRT so the
/// rules - what counts as a link, what host to print, how much text fits a card - are testable.
/// </summary>
internal static class ClipClassifier
{
    /// <summary>Long enough for a card, short enough not to become a wall of text.</summary>
    internal const int PreviewLength = 180;

    internal static ClipKind Classify(string? text, bool hasImage)
    {
        if (hasImage)
        {
            return ClipKind.Image;
        }

        return DomainOf(text) is null ? ClipKind.Text : ClipKind.Link;
    }

    /// <summary>
    /// The host of a copied URL, without "www." or a trailing slash; null when the text is not a URL.
    /// A sentence that merely contains a link stays text: the card is about what was copied.
    /// </summary>
    internal static string? DomainOf(string? text)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Any(char.IsWhiteSpace))
        {
            return null;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host[4..]
            : uri.Host;

        return host.Length == 0 ? null : host;
    }

    /// <summary>Collapses whitespace so a multi-line snippet reads as one card.</summary>
    internal static string PreviewOf(string? text, int maxLength = PreviewLength)
    {
        var source = (text ?? string.Empty).Trim();
        if (source.Length == 0)
        {
            return string.Empty;
        }

        var collapsed = string.Join(' ', source.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return collapsed.Length <= maxLength ? collapsed : collapsed[..maxLength].TrimEnd() + "…";
    }
}
