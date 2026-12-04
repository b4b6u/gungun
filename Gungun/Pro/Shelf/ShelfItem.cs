using System.Text.Json.Serialization;

namespace Gungun.Pro.Shelf;

/// <summary>
/// One thing resting on the shelf: the path it came from and when it landed. The shelf holds
/// references and never copies - it is a place for a drag to pause, not a second drive, so a
/// two gigabyte folder costs the shelf a line of JSON.
/// </summary>
internal sealed class ShelfItem
{
    /// <summary>Segoe Fluent marks for the three things a shelf mostly carries.</summary>
    internal const string FolderGlyph = "\uE8B7";

    internal const string FileGlyph = "\uE7C3";

    internal const string PictureGlyph = "\uE91B";

    private static readonly HashSet<string> PictureExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico",
    };

    /// <summary>
    /// What a double-click may hand to the shell. Documents and pictures are opened with their own
    /// application; anything else - an .exe, a .lnk, a .bat, a .ps1, an .msi, a file type we have
    /// never seen - is only ever revealed in Explorer. The shelf carries whatever was dropped on it,
    /// so "open" must not be a way to run a dropped program with one click.
    /// </summary>
    private static readonly HashSet<string> OpenableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg", ".ico", ".tif", ".tiff",
        ".pdf", ".txt", ".md", ".rtf", ".csv", ".log", ".json", ".xml", ".html", ".htm",
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp",
    };

    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The full path of the file or folder that was dropped.</summary>
    public string Path { get; set; } = string.Empty;

    public DateTime AddedAt { get; set; } = DateTime.Now;

    /// <summary>The last segment, or the drive root when there is nothing after it.</summary>
    [JsonIgnore]
    internal string Name
    {
        get
        {
            var trimmed = (Path ?? string.Empty).TrimEnd('\\', '/');
            var name = System.IO.Path.GetFileName(trimmed);

            return name.Length > 0 ? name : trimmed;
        }
    }

    [JsonIgnore]
    internal bool IsFolder => Directory.Exists(Path);

    /// <summary>False for something deleted behind the shelf's back; the card still shows, marked.</summary>
    [JsonIgnore]
    internal bool Exists => File.Exists(Path) || Directory.Exists(Path);

    /// <summary>"Folder", "PNG file", "File": enough to read a card without opening it.</summary>
    [JsonIgnore]
    internal string Kind
    {
        get
        {
            if (IsFolder)
            {
                return "Folder";
            }

            var extension = System.IO.Path.GetExtension(Path ?? string.Empty);

            return extension.Length > 1 ? $"{extension[1..].ToUpperInvariant()} file" : "File";
        }
    }

    [JsonIgnore]
    internal string Glyph
    {
        get
        {
            if (IsFolder)
            {
                return FolderGlyph;
            }

            return PictureExtensions.Contains(System.IO.Path.GetExtension(Path ?? string.Empty))
                ? PictureGlyph
                : FileGlyph;
        }
    }

    [JsonIgnore]
    internal string Caption => $"Shelved · {AddedAt:h:mm tt}";

    /// <summary>
    /// Whether double-clicking this card may launch it. Folders may; files only when their type is
    /// on the document/picture list and their path is local. A network path is excluded because
    /// opening one makes Windows authenticate to whatever host the path names.
    /// </summary>
    [JsonIgnore]
    internal bool MayOpen => MayOpenPath(Path, IsFolder);

    /// <summary>The rule behind <see cref="MayOpen"/>, kept static so it can be tested.</summary>
    internal static bool MayOpenPath(string? path, bool isFolder)
    {
        var trimmed = (path ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        if (isFolder)
        {
            return true;
        }

        return OpenableExtensions.Contains(System.IO.Path.GetExtension(trimmed));
    }
}
