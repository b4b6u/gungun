using Gungun.Services;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gungun.Pro.Clips;

/// <summary>
/// The clip cache: images on disk in the local app folder, everything in one small index file, and a
/// hard limit of fifty entries. Newest first, and the fifty-first evicts the oldest *and* deletes its
/// files, so a full cache is bounded on disk as well as in memory - a clipboard history that quietly
/// fills a hard drive is worse than no history.
/// </summary>
internal sealed class ClipStore
{
    private const int DefaultCapacity = 50;
    private const string IndexFileName = "clips.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly List<ClipItem> _items = new();
    private readonly string _root;

    /// <summary>
    /// Set when the index exists but could not be read this time - a share lock, a transient disk
    /// error. The file's contents are unknown rather than wrong, so nothing may be swept and nothing
    /// may overwrite it: the images it names are still the user's, and the next clean load brings the
    /// line back.
    /// </summary>
    private bool _indexUnreadable;

    internal ClipStore(string? root = null, int capacity = DefaultCapacity)
    {
        _root = root ?? DefaultRoot;
        Capacity = Math.Max(1, capacity);
    }

    internal static string DefaultRoot => AppData.File("clips");

    internal int Capacity { get; }

    internal string Root => _root;

    /// <summary>Raised whenever the line changes, so an open board can repaint without polling.</summary>
    internal event EventHandler? Changed;

    /// <summary>Newest first, which is the order the board draws them in.</summary>
    internal IReadOnlyList<ClipItem> Items => _items;

    private string IndexPath => Path.Combine(_root, IndexFileName);

    /// <summary>
    /// Reads the index and drops anything whose image is gone - a cleaned AppData folder or a user
    /// emptying it by hand should not leave dead cards on the board.
    /// </summary>
    internal void Load()
    {
        _items.Clear();
        _indexUnreadable = false;
        Directory.CreateDirectory(_root);

        if (!File.Exists(IndexPath))
        {
            return;
        }

        try
        {
            var json = File.ReadAllText(IndexPath);
            var payload = JsonSerializer.Deserialize<IndexPayload>(json, JsonOptions);
            if (payload?.Items is null)
            {
                return;
            }

            foreach (var item in payload.Items.OrderByDescending(item => item.CapturedAt))
            {
                if (item.Kind == ClipKind.Image &&
                    (item.FileName is null || !File.Exists(Path.Combine(_root, item.FileName))))
                {
                    continue;
                }

                _items.Add(item);
            }

            Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The index may be perfectly good: a lock or a busy disk says nothing about its contents.
            // Clearing the list and sweeping here would delete every screenshot the index names, so
            // this failure keeps the files, refuses to overwrite the index, and tries again next load.
            AppLogger.Log("The clip index could not be read this time; the history is left as it is", ex);
            _indexUnreadable = true;
            return;
        }
        catch (Exception ex)
        {
            // The index is a cache of file names, not the files themselves. A corrupt or
            // forward-version one - unknown enum value, truncated JSON, a size no longer plausible -
            // starts the history over instead of refusing to open the board.
            AppLogger.Log("The clip index could not be read; the history starts over", ex);
            _items.Clear();
        }

        // Whatever the index ended up holding - all of it, or none of it after a corrupt or
        // forward-version read - any image it does not name is unreachable from the board and would
        // otherwise sit in the folder forever. Not after an unreadable index, though: that read said
        // nothing about which files are wanted.
        if (!_indexUnreadable)
        {
            SweepOrphans();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal ClipItem AddText(string text, DateTime now)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("A clip needs some text.", nameof(text));
        }

        // Copying the same thing twice should re-float the card, not stack a duplicate.
        var existing = _items.FirstOrDefault(item =>
            item.Kind != ClipKind.Image &&
            string.Equals(item.Text, trimmed, StringComparison.Ordinal));

        if (existing is not null)
        {
            existing.CapturedAt = now;
            _items.Remove(existing);
            _items.Insert(0, existing);
            Save();
            Changed?.Invoke(this, EventArgs.Empty);
            return existing;
        }

        var kind = ClipClassifier.Classify(trimmed, hasImage: false);
        var clip = new ClipItem
        {
            Kind = kind,
            Text = trimmed,
            Domain = kind == ClipKind.Link ? ClipClassifier.DomainOf(trimmed) : null,
            CapturedAt = now,
        };

        _items.Insert(0, clip);
        Trim();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
        return clip;
    }

    /// <summary>
    /// Files an image. The caller writes the full-size PNG and the thumbnail somewhere temporary; this
    /// moves them under stable names inside the store so the index never points outside it.
    /// </summary>
    internal ClipItem AddImage(string sourcePng, string? thumbnailPng, DateTime now)
    {
        Directory.CreateDirectory(_root);

        var id = Guid.NewGuid();
        var fileName = $"clip-{now:yyyyMMdd-HHmmss}-{id:N}.png";
        var destination = Path.Combine(_root, fileName);

        CopyAndDelete(sourcePng, destination);

        var thumbnailName = (string?)null;
        if (thumbnailPng is not null && File.Exists(thumbnailPng))
        {
            thumbnailName = $"thumb-{now:yyyyMMdd-HHmmss}-{id:N}.png";
            CopyAndDelete(thumbnailPng, Path.Combine(_root, thumbnailName));
        }

        var clip = new ClipItem
        {
            Id = id,
            Kind = ClipKind.Image,
            FileName = fileName,
            ThumbnailName = thumbnailName,
            CapturedAt = now,
        };

        _items.Insert(0, clip);
        Trim();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
        return clip;
    }

    /// <summary>
    /// Files what the recognizer read. An identical answer is not rewritten, so a warm sweep over
    /// the board does not rewrite the index once per shot.
    /// </summary>
    internal void SetOcrText(Guid id, string? text)
    {
        var item = _items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is null || string.Equals(item.OcrText, text, StringComparison.Ordinal))
        {
            return;
        }

        item.OcrText = text;
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void Remove(Guid id)
    {
        var item = _items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is null)
        {
            return;
        }

        _items.Remove(item);
        DeleteFiles(item);
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void Clear()
    {
        foreach (var item in _items)
        {
            DeleteFiles(item);
        }

        _items.Clear();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal string PathOf(ClipItem item) => Path.Combine(_root, item.FileName ?? string.Empty);

    internal string ThumbnailOf(ClipItem item) =>
        Path.Combine(_root, item.ThumbnailName ?? item.FileName ?? string.Empty);

    private void Trim()
    {
        if (_items.Count <= Capacity)
        {
            return;
        }

        foreach (var evicted in _items.Skip(Capacity).ToList())
        {
            _items.Remove(evicted);
            DeleteFiles(evicted);
        }
    }

    private void DeleteFiles(ClipItem item)
    {
        foreach (var name in new[] { item.FileName, item.ThumbnailName })
        {
            if (name is not null)
            {
                TryDelete(Path.Combine(_root, name));
            }
        }
    }

    /// <summary>
    /// Deletes one file if it is still there. The clip is gone from the index either way, so a file
    /// held open by a preview is worth a retry on the next start, not an exception.
    /// </summary>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left for the next sweep rather than failing the caller.
        }
    }

    /// <summary>
    /// Deletes PNGs this store wrote that the index no longer names. Only the store's own file shapes
    /// are touched, so a stray screenshot dropped in the folder by hand is left alone.
    /// </summary>
    private void SweepOrphans()
    {
        string[] files;
        try
        {
            files = Directory.GetFiles(_root, "*.png");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        var referenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in _items)
        {
            if (item.FileName is not null)
            {
                referenced.Add(item.FileName);
            }

            if (item.ThumbnailName is not null)
            {
                referenced.Add(item.ThumbnailName);
            }
        }

        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            if (IsStoreFileName(name) && !referenced.Contains(name))
            {
                TryDelete(file);
            }
        }
    }

    /// <summary>
    /// The names this store gives its own PNGs: <c>clip-{yyyyMMdd-HHmmss}-{guid}.png</c>, and the
    /// same with a <c>thumb-</c> prefix. A prefix test alone would also claim a file the user dropped
    /// in the folder called <c>clip-something.png</c>, so the whole shape has to match.
    /// </summary>
    private static bool IsStoreFileName(string name) => StoreFileName.IsMatch(name);

    private static readonly Regex StoreFileName = new(
        @"^(?:clip|thumb)-\d{8}-\d{6}-[0-9a-f]{32}\.png$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private void Save()
    {
        if (_indexUnreadable)
        {
            // Writing now would replace an index this session never read with the handful of clips it
            // knows about, and the next launch's sweep would then delete everything else.
            AppLogger.Log("The clip index is left untouched until it can be read again; new clips are kept for this session only.");
            return;
        }

        try
        {
            Directory.CreateDirectory(_root);
            var payload = new IndexPayload { Items = _items.ToList() };
            File.WriteAllText(IndexPath, JsonSerializer.Serialize(payload, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing the index costs the history, not the app; the next capture rewrites it. Logged
            // so a board that silently forgets its clips is not mistaken for a capture bug.
            AppLogger.Log("The clip index could not be written", ex);
        }
    }

    private static void CopyAndDelete(string source, string destination)
    {
        if (File.Exists(destination))
        {
            File.Delete(destination);
        }

        File.Move(source, destination);
    }

    private sealed class IndexPayload
    {
        public List<ClipItem> Items { get; set; } = new();
    }
}
