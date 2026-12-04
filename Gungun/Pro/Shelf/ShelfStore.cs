using Gungun.Services;
using System.Text.Json;

namespace Gungun.Pro.Shelf;

/// <summary>
/// The shelf's contents across restarts. One small JSON file next to the clip index: the shelf is
/// deliberately temporary - sixteen entries, oldest leaves first - but it has to survive the app
/// closing, because half the point of a shelf is that you picked something up and went away.
/// </summary>
internal sealed class ShelfStore
{
    private const int DefaultCapacity = 16;
    private const string IndexFileName = "shelf.json";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly List<ShelfItem> _items = new();
    private readonly string _root;
    private readonly string _indexPath;

    internal ShelfStore(string? root = null, int capacity = DefaultCapacity)
    {
        _root = root ?? DefaultRoot;
        _indexPath = Path.Combine(_root, IndexFileName);
        Capacity = Math.Max(1, capacity);
    }

    internal static string DefaultRoot => AppData.Root;

    internal int Capacity { get; }

    /// <summary>Newest first, which is the order the shelf draws them in.</summary>
    internal IReadOnlyList<ShelfItem> Items => _items;

    /// <summary>Raised whenever the shelf changes, so an open view can repaint without polling.</summary>
    internal event EventHandler? Changed;

    /// <summary>
    /// Reads the index and forgets anything that has since been moved or deleted. A shelf that
    /// kept dead paths would hand the user cards that quietly do nothing.
    /// </summary>
    internal void Load()
    {
        _items.Clear();

        if (!File.Exists(_indexPath))
        {
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<IndexPayload>(File.ReadAllText(_indexPath), JsonOptions);

            if (payload?.Items is not null)
            {
                foreach (var item in payload.Items
                             .Where(item => item.Exists && !string.IsNullOrWhiteSpace(item.Path))
                             .OrderByDescending(item => item.AddedAt))
                {
                    _items.Add(item);
                }
            }

            Trim();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt shelf is not worth a crash: start it empty rather than refuse to open.
            _items.Clear();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Shelves a drop and reports how many of its paths were new. Something already on the shelf is
    /// floated back to the front instead of being duplicated, which is what a pick-up queue should
    /// do when the same file is handed to it twice.
    /// </summary>
    internal int Add(IEnumerable<string?> dropped)
    {
        var admitted = ShelfPaths.Admit(dropped, Exists);
        if (admitted.Count == 0)
        {
            return 0;
        }

        var added = 0;
        var position = 0;

        foreach (var path in admitted)
        {
            var existing = _items.FirstOrDefault(item =>
                string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                existing.AddedAt = DateTime.Now;
                _items.Remove(existing);
                _items.Insert(position++, existing);
                continue;
            }

            _items.Insert(position++, new ShelfItem { Path = path });
            added++;
        }

        Trim();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
        return added;
    }

    internal void Remove(Guid id)
    {
        var item = _items.FirstOrDefault(candidate => candidate.Id == id);
        if (item is null)
        {
            return;
        }

        _items.Remove(item);
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void Clear()
    {
        if (_items.Count == 0)
        {
            return;
        }

        _items.Clear();
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private void Trim()
    {
        if (_items.Count > Capacity)
        {
            _items.RemoveRange(Capacity, _items.Count - Capacity);
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(_root);
            File.WriteAllText(_indexPath, JsonSerializer.Serialize(new IndexPayload { Items = _items.ToList() }, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing the index costs the shelf, not the app; the next drop rewrites it.
        }
    }

    private sealed class IndexPayload
    {
        public List<ShelfItem> Items { get; set; } = new();
    }
}
