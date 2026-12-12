using System.Security.Cryptography;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Paths;

namespace SpreadFolder.Core.Stores;

/// <summary>A web page of the sidebar's ブックマーク: a name and the URL a browser tab opens.</summary>
public sealed record Bookmark(string Id, string Name, string Url, string AddedAt);

/// <summary>bookmarks.json.</summary>
public sealed class BookmarksDocument
{
    public int Version { get; set; } = 1;

    public List<BookmarkDto>? Bookmarks { get; set; } = [];
}

public sealed class BookmarkDto
{
    public string? Id { get; set; }

    public string? Name { get; set; }

    public string? Url { get; set; }

    public string? AddedAt { get; set; }
}

/// <summary>
/// bookmarks.json: the sidebar's ブックマーク in their order. Only URLs a browser tab can show are kept
/// (<see cref="WebAddress.IsShowable"/>); entries without an id, a name or such a URL are skipped on load.
/// </summary>
public sealed class BookmarksStore : StoreBase
{
    public const string DefaultFileName = "bookmarks.json";

    private readonly List<Bookmark> _items = [];

    public BookmarksStore(string filePath, IClock clock)
        : base(filePath, clock)
    {
    }

    public IReadOnlyList<Bookmark> Items
    {
        get
        {
            lock (Gate)
            {
                return _items.ToArray();
            }
        }
    }

    public override void Load()
    {
        var result = JsonFile.Load(FilePath, () => new BookmarksDocument(), d => d.Bookmarks is not null, Clock);
        ApplyLoad(result);
        lock (Gate)
        {
            _items.Clear();
            foreach (var dto in result.Data.Bookmarks ?? [])
            {
                if (dto is null || string.IsNullOrWhiteSpace(dto.Id) || TrimName(dto.Name) is not { } name
                    || TrimUrl(dto.Url) is not { } url || _items.Any(b => b.Id == dto.Id))
                {
                    continue;
                }

                _items.Add(new Bookmark(dto.Id, name, url, dto.AddedAt ?? string.Empty));
            }
        }
    }

    public Bookmark? Find(string id)
    {
        lock (Gate)
        {
            return _items.FirstOrDefault(b => b.Id == id);
        }
    }

    /// <summary>
    /// Adds a bookmark at <paramref name="insertIndex"/> (clamped to the list; null: at the end) and returns its id.
    /// ArgumentException when the name is blank or the URL is not one a browser tab shows.
    /// </summary>
    public string Add(string name, string url, int? insertIndex = null)
    {
        string trimmedName = TrimName(name) ?? throw new ArgumentException("A bookmark needs a name.", nameof(name));
        string trimmedUrl = TrimUrl(url) ?? throw new ArgumentException("Not a web address.", nameof(url));
        string id;
        lock (Gate)
        {
            id = NewId();
            var bookmark = new Bookmark(id, trimmedName, trimmedUrl, JsonFile.FormatTime(Clock.UtcNow));
            _items.Insert(insertIndex is int at ? Math.Clamp(at, 0, _items.Count) : _items.Count, bookmark);
        }

        RequestSave();
        return id;
    }

    /// <summary>
    /// Gives <paramref name="id"/> a new name and URL. False when the id is unknown, the name is blank or the URL
    /// is not showable; saves only when something changed.
    /// </summary>
    public bool Update(string id, string name, string url)
    {
        if (TrimName(name) is not { } trimmedName || TrimUrl(url) is not { } trimmedUrl)
        {
            return false;
        }

        bool changed;
        lock (Gate)
        {
            int i = _items.FindIndex(b => b.Id == id);
            if (i < 0)
            {
                return false;
            }

            var updated = _items[i] with { Name = trimmedName, Url = trimmedUrl };
            changed = updated != _items[i];
            _items[i] = updated;
        }

        if (changed)
        {
            RequestSave();
        }

        return true;
    }

    public bool Remove(string id)
    {
        bool removed;
        lock (Gate)
        {
            removed = _items.RemoveAll(b => b.Id == id) > 0;
        }

        if (removed)
        {
            RequestSave();
        }

        return removed;
    }

    /// <summary>
    /// Moves <paramref name="id"/> by <paramref name="step"/> places (-1: up, +1: down), clamped to the list.
    /// False when it did not move.
    /// </summary>
    public bool Move(string id, int step)
    {
        bool moved;
        lock (Gate)
        {
            int i = _items.FindIndex(b => b.Id == id);
            int to = i < 0 ? -1 : Math.Clamp(i + step, 0, _items.Count - 1);
            moved = i >= 0 && to != i;
            if (moved)
            {
                var item = _items[i];
                _items.RemoveAt(i);
                _items.Insert(to, item);
            }
        }

        if (moved)
        {
            RequestSave();
        }

        return moved;
    }

    protected override byte[] Serialize()
    {
        var doc = new BookmarksDocument
        {
            Version = 1,
            Bookmarks = _items.Select(b => new BookmarkDto { Id = b.Id, Name = b.Name, Url = b.Url, AddedAt = b.AddedAt }).ToList(),
        };
        return JsonFile.Serialize(doc);
    }

    private static string? TrimName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static string? TrimUrl(string? url) =>
        url?.Trim() is { Length: > 0 } trimmed && WebAddress.IsShowable(trimmed) ? trimmed : null;

    private string NewId()
    {
        while (true)
        {
            string id = RandomNumberGenerator.GetHexString(12, lowercase: true);
            if (!_items.Any(b => b.Id == id))
            {
                return id;
            }
        }
    }
}
