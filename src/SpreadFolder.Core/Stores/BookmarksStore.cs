using System.Security.Cryptography;
using System.Text.Json.Serialization;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Paths;

namespace SpreadFolder.Core.Stores;

/// <summary>A web page of the sidebar's ブックマーク: a name and the URL a browser tab opens.</summary>
public sealed record Bookmark(string Id, string Name, string Url, string AddedAt);

/// <summary>
/// One entry of ブックマーク as the sidebar lists it: a page (<see cref="Url"/> set) or a folder (<see cref="IsFolder"/>,
/// which holds pages and folders, as a browser's favorites folder). <see cref="ParentId"/> is the folder it is in (null:
/// the top level); <see cref="Depth"/> how deep (0: the top level). <see cref="Collapsed"/>: a folder whose entries are hidden.
/// <see cref="Color"/>: the color of a folder's icon (a key of <see cref="FolderColors"/>, null: the default; always null for a page).
/// </summary>
public sealed record BookmarkEntry(string Id, string Name, string? Url, string? ParentId, int Depth, bool Collapsed, string AddedAt, string? Color = null)
{
    public bool IsFolder => Url is null;
}

/// <summary>Where a drop lands relative to the row under the pointer (<see cref="BookmarksStore.ResolveDrop"/>).</summary>
public enum BookmarkDropZone
{
    /// <summary>Before the row, in the folder the row is in.</summary>
    Before,

    /// <summary>After the row (after an expanded folder's heading: first in that folder).</summary>
    After,

    /// <summary>Into the folder of the row, after its entries.</summary>
    Into,

    /// <summary>Below every row, or on the section's header: at the end of the top level (no row).</summary>
    End,
}

/// <summary>A place in the tree: the folder (null: the top level) and the index among its entries.</summary>
public readonly record struct BookmarkPlace(string? ParentId, int Index);

/// <summary>bookmarks.json.</summary>
public sealed class BookmarksDocument
{
    public int Version { get; set; } = 2;

    public List<BookmarkDto>? Bookmarks { get; set; } = [];
}

/// <summary>An entry of bookmarks.json: a page (url) or, with <see cref="Type"/> "folder", a folder and its <see cref="Children"/>.</summary>
public sealed class BookmarkDto
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Type { get; set; }

    public string? Id { get; set; }

    public string? Name { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Url { get; set; }

    public string? AddedAt { get; set; }

    /// <summary>A folder whose entries the sidebar hides (written only when true).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Collapsed { get; set; }

    /// <summary>The color of a folder's icon (a key of <see cref="FolderColors"/>; written only for a folder that has one).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BookmarkDto?>? Children { get; set; }
}

/// <summary>
/// bookmarks.json: the sidebar's ブックマーク, a tree of pages and folders in their order (version 2; version 1 is the
/// same list without folders and loads as is). Only URLs a browser tab can show are kept (<see cref="WebAddress.IsShowable"/>);
/// entries without an id, a name or such a URL (a page) are skipped on load, a folder with its entries. Ids are unique in
/// the whole tree.
/// </summary>
public sealed class BookmarksStore : StoreBase
{
    public const string DefaultFileName = "bookmarks.json";

    /// <summary>Folders deeper than this are not loaded (a hand-edited file cannot make the load recurse without end).</summary>
    public const int MaxDepth = 32;

    public const string FolderType = "folder";

    /// <summary>Every entry in tree order (a folder, then its entries); the order of a folder's entries is their order here.</summary>
    private readonly List<Node> _nodes = [];

    public BookmarksStore(string filePath, IClock clock)
        : base(filePath, clock)
    {
    }

    /// <summary>The pages, in tree order (folders left out).</summary>
    public IReadOnlyList<Bookmark> Items
    {
        get
        {
            lock (Gate)
            {
                return InTreeOrder().Where(n => !n.IsFolder).Select(n => new Bookmark(n.Id, n.Name, n.Url!, n.AddedAt)).ToArray();
            }
        }
    }

    /// <summary>Every page and folder in tree order.</summary>
    public IReadOnlyList<BookmarkEntry> Entries
    {
        get
        {
            lock (Gate)
            {
                return InTreeOrder().Select(ToEntry).ToArray();
            }
        }
    }

    /// <summary>The rows the sidebar shows: <see cref="Entries"/> without the entries of collapsed folders.</summary>
    public IReadOnlyList<BookmarkEntry> VisibleRows
    {
        get
        {
            lock (Gate)
            {
                var rows = new List<BookmarkEntry>();
                AddVisible(null, rows);
                return rows;
            }
        }
    }

    public override void Load()
    {
        var result = JsonFile.Load(FilePath, () => new BookmarksDocument(), d => d.Bookmarks is not null, Clock);
        ApplyLoad(result);
        lock (Gate)
        {
            _nodes.Clear();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            LoadLevel(result.Data.Bookmarks?.Cast<BookmarkDto?>() ?? [], null, 0, ids);
        }
    }

    public Bookmark? Find(string id)
    {
        lock (Gate)
        {
            return _nodes.FirstOrDefault(n => n.Id == id && !n.IsFolder) is { } n ? new Bookmark(n.Id, n.Name, n.Url!, n.AddedAt) : null;
        }
    }

    /// <summary>The page or folder <paramref name="id"/> (null: unknown).</summary>
    public BookmarkEntry? FindEntry(string id)
    {
        lock (Gate)
        {
            return NodeOf(id) is { } n ? ToEntry(n) : null;
        }
    }

    /// <summary>
    /// Adds a page at <paramref name="insertIndex"/> among the entries of <paramref name="parentId"/> (null: the top
    /// level; an unknown folder: the top level too), clamped; null: at the end. Returns its id. ArgumentException when the
    /// name is blank or the URL is not one a browser tab shows.
    /// </summary>
    public string Add(string name, string url, int? insertIndex = null, string? parentId = null)
    {
        string trimmedName = TrimName(name) ?? throw new ArgumentException("A bookmark needs a name.", nameof(name));
        string trimmedUrl = TrimUrl(url) ?? throw new ArgumentException("Not a web address.", nameof(url));
        string id;
        lock (Gate)
        {
            id = NewId();
            Insert(new Node(id, trimmedName, trimmedUrl, JsonFile.FormatTime(Clock.UtcNow)), FolderOrTop(parentId), insertIndex);
        }

        RequestSave();
        return id;
    }

    /// <summary>
    /// Adds a folder, as <see cref="Add"/> places a page. ArgumentException when the name is blank.
    /// </summary>
    public string AddFolder(string name, string? parentId = null, int? insertIndex = null)
    {
        string trimmedName = TrimName(name) ?? throw new ArgumentException("A folder needs a name.", nameof(name));
        string id;
        lock (Gate)
        {
            id = NewId();
            Insert(new Node(id, trimmedName, null, JsonFile.FormatTime(Clock.UtcNow)), FolderOrTop(parentId), insertIndex);
        }

        RequestSave();
        return id;
    }

    /// <summary>
    /// Gives the page <paramref name="id"/> a new name and URL. False when the id is not a page, the name is blank or the
    /// URL is not showable; saves only when something changed.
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
            if (NodeOf(id) is not { IsFolder: false } node)
            {
                return false;
            }

            changed = node.Name != trimmedName || node.Url != trimmedUrl;
            node.Name = trimmedName;
            node.Url = trimmedUrl;
        }

        if (changed)
        {
            RequestSave();
        }

        return true;
    }

    /// <summary>A folder's new name. False when the id is not a folder or the name is blank.</summary>
    public bool RenameFolder(string id, string name)
    {
        if (TrimName(name) is not { } trimmedName)
        {
            return false;
        }

        bool changed;
        lock (Gate)
        {
            if (NodeOf(id) is not { IsFolder: true } node)
            {
                return false;
            }

            changed = node.Name != trimmedName;
            node.Name = trimmedName;
        }

        if (changed)
        {
            RequestSave();
        }

        return true;
    }

    /// <summary>Shows (false) or hides (true) a folder's entries in the sidebar. False when the id is not a folder.</summary>
    public bool SetCollapsed(string id, bool collapsed)
    {
        bool changed;
        lock (Gate)
        {
            if (NodeOf(id) is not { IsFolder: true } node)
            {
                return false;
            }

            changed = node.Collapsed != collapsed;
            node.Collapsed = collapsed;
        }

        if (changed)
        {
            RequestSave();
        }

        return changed;
    }

    /// <summary>
    /// Gives a folder's icon a color (a key of <see cref="FolderColors"/>; null or unknown: the default). False when the id
    /// is not a folder or the color did not change; saves only when it changed.
    /// </summary>
    public bool SetFolderColor(string id, string? color)
    {
        string? key = FolderColors.Normalize(color);
        bool changed;
        lock (Gate)
        {
            if (NodeOf(id) is not { IsFolder: true } node)
            {
                return false;
            }

            changed = !string.Equals(node.Color, key, StringComparison.Ordinal);
            node.Color = key;
        }

        if (changed)
        {
            RequestSave();
        }

        return changed;
    }

    /// <summary>Removes a page, or a folder with everything in it.</summary>
    public bool Remove(string id)
    {
        bool removed;
        lock (Gate)
        {
            var gone = NodeOf(id) is { } node ? SubtreeIds(node) : [];
            removed = _nodes.RemoveAll(n => gone.Contains(n.Id)) > 0;
        }

        if (removed)
        {
            RequestSave();
        }

        return removed;
    }

    /// <summary>The pages in the folder <paramref name="id"/> and in its folders, in tree order (empty: not a folder).</summary>
    public IReadOnlyList<Bookmark> PagesIn(string id)
    {
        lock (Gate)
        {
            if (NodeOf(id) is not { IsFolder: true } folder)
            {
                return [];
            }

            var inside = SubtreeIds(folder);
            return InTreeOrder().Where(n => !n.IsFolder && inside.Contains(n.Id)).Select(n => new Bookmark(n.Id, n.Name, n.Url!, n.AddedAt)).ToArray();
        }
    }

    /// <summary>
    /// Moves <paramref name="id"/> by <paramref name="step"/> places among the entries of its folder (-1: up, +1: down),
    /// clamped. False when it did not move.
    /// </summary>
    public bool Move(string id, int step)
    {
        bool moved;
        lock (Gate)
        {
            var node = NodeOf(id);
            var siblings = node is null ? [] : ChildrenOf(node.ParentId);
            int i = node is null ? -1 : siblings.IndexOf(node);
            int to = i < 0 ? -1 : Math.Clamp(i + step, 0, siblings.Count - 1);
            moved = i >= 0 && to != i;
            if (moved)
            {
                Place(node!, node!.ParentId, to);
            }
        }

        if (moved)
        {
            RequestSave();
        }

        return moved;
    }

    /// <summary>Where <paramref name="id"/> stands among the entries of its folder (-1: unknown) and how many there are.</summary>
    public (int Index, int Count) PositionOf(string id)
    {
        lock (Gate)
        {
            if (NodeOf(id) is not { } node)
            {
                return (-1, 0);
            }

            var siblings = ChildrenOf(node.ParentId);
            return (siblings.IndexOf(node), siblings.Count);
        }
    }

    /// <summary>
    /// Moves <paramref name="id"/> (a folder with everything in it) to <paramref name="place"/>: the folder (null: the top
    /// level) and the index among its entries counted without the moved one (clamped). False when nothing changed, the id
    /// or folder is unknown, or a folder would go into itself or one of its folders.
    /// </summary>
    public bool MoveTo(string id, BookmarkPlace place)
    {
        bool moved;
        lock (Gate)
        {
            var node = NodeOf(id);
            moved = node is not null && CanGo(node, place.ParentId);
            if (moved)
            {
                var before = PlaceOf(node!);
                int to = Math.Clamp(place.Index, 0, ChildrenOf(place.ParentId).Count(n => n != node));
                moved = before != new BookmarkPlace(place.ParentId, to);
                if (moved)
                {
                    Place(node!, place.ParentId, to);
                }
            }
        }

        if (moved)
        {
            RequestSave();
        }

        return moved;
    }

    /// <summary>
    /// The place a drop on the sidebar's rows lands: <paramref name="zone"/> of the row <paramref name="targetId"/>
    /// (<see cref="BookmarkDropZone.End"/>: no row, the end of the top level). With <paramref name="movingId"/> (a row of
    /// the section is dragged) the index is counted without it, and null is returned where it cannot go (into itself or
    /// one of its folders). Also null when the row is unknown.
    /// </summary>
    public BookmarkPlace? ResolveDrop(string? targetId, BookmarkDropZone zone, string? movingId = null)
    {
        lock (Gate)
        {
            var moving = movingId is null ? null : NodeOf(movingId);
            int CountWithout(IEnumerable<Node> nodes, Node? upTo = null)
            {
                int count = 0;
                foreach (var n in nodes)
                {
                    if (ReferenceEquals(n, upTo))
                    {
                        break;
                    }

                    if (!ReferenceEquals(n, moving))
                    {
                        count++;
                    }
                }

                return count;
            }

            BookmarkPlace place;
            if (zone == BookmarkDropZone.End || targetId is null)
            {
                place = new BookmarkPlace(null, CountWithout(ChildrenOf(null)));
            }
            else if (NodeOf(targetId) is not { } target)
            {
                return null;
            }
            else if (zone == BookmarkDropZone.Into && target.IsFolder)
            {
                place = new BookmarkPlace(target.Id, CountWithout(ChildrenOf(target.Id)));
            }
            else if (zone != BookmarkDropZone.Before && target.IsFolder && !target.Collapsed && ChildrenOf(target.Id).Any(n => !ReferenceEquals(n, moving)))
            {
                // Right below an open folder's heading come its entries: the drop goes first among them.
                place = new BookmarkPlace(target.Id, 0);
            }
            else
            {
                var siblings = ChildrenOf(target.ParentId);
                int index = CountWithout(siblings, target);
                if (zone != BookmarkDropZone.Before && !ReferenceEquals(target, moving))
                {
                    index++;
                }

                place = new BookmarkPlace(target.ParentId, index);
            }

            return moving is null || CanGo(moving, place.ParentId) ? place : null;
        }
    }

    protected override byte[] Serialize()
    {
        var doc = new BookmarksDocument { Version = 2, Bookmarks = SerializeLevel(null)! };
        return JsonFile.Serialize(doc);
    }

    private List<BookmarkDto?> SerializeLevel(string? parentId) =>
        ChildrenOf(parentId).Select(n => (BookmarkDto?)new BookmarkDto
        {
            Type = n.IsFolder ? FolderType : null,
            Id = n.Id,
            Name = n.Name,
            Url = n.Url,
            AddedAt = n.AddedAt,
            Collapsed = n.IsFolder && n.Collapsed,
            Color = n.IsFolder ? n.Color : null,
            Children = n.IsFolder ? SerializeLevel(n.Id) : null,
        }).ToList();

    private void LoadLevel(IEnumerable<BookmarkDto?> dtos, string? parentId, int depth, HashSet<string> ids)
    {
        foreach (var dto in dtos)
        {
            if (dto is null || string.IsNullOrWhiteSpace(dto.Id) || TrimName(dto.Name) is not { } name || ids.Contains(dto.Id))
            {
                continue;
            }

            bool folder = string.Equals(dto.Type, FolderType, StringComparison.OrdinalIgnoreCase);
            if (folder)
            {
                if (depth >= MaxDepth)
                {
                    continue;
                }

                ids.Add(dto.Id);
                _nodes.Add(new Node(dto.Id, name, null, dto.AddedAt ?? string.Empty) { ParentId = parentId, Collapsed = dto.Collapsed, Color = FolderColors.Normalize(dto.Color) });
                LoadLevel(dto.Children ?? [], dto.Id, depth + 1, ids);
            }
            else if (TrimUrl(dto.Url) is { } url)
            {
                ids.Add(dto.Id);
                _nodes.Add(new Node(dto.Id, name, url, dto.AddedAt ?? string.Empty) { ParentId = parentId });
            }
        }
    }

    private static string? TrimName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static string? TrimUrl(string? url) =>
        url?.Trim() is { Length: > 0 } trimmed && WebAddress.IsShowable(trimmed) ? trimmed : null;

    private Node? NodeOf(string id) => _nodes.FirstOrDefault(n => n.Id == id);

    private string? FolderOrTop(string? parentId) => parentId is not null && NodeOf(parentId) is { IsFolder: true } ? parentId : null;

    private List<Node> ChildrenOf(string? parentId) => _nodes.Where(n => n.ParentId == parentId).ToList();

    private BookmarkPlace PlaceOf(Node node) => new(node.ParentId, ChildrenOf(node.ParentId).IndexOf(node));

    private int DepthOf(Node node)
    {
        int depth = 0;
        for (var parent = node.ParentId; parent is not null && depth <= MaxDepth; parent = NodeOf(parent)?.ParentId)
        {
            depth++;
        }

        return depth;
    }

    private BookmarkEntry ToEntry(Node n) => new(n.Id, n.Name, n.Url, n.ParentId, DepthOf(n), n.IsFolder && n.Collapsed, n.AddedAt, n.IsFolder ? n.Color : null);

    /// <summary>The node and everything inside it (a folder's entries, theirs and so on).</summary>
    private HashSet<string> SubtreeIds(Node node)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal) { node.Id };
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var n in _nodes)
            {
                if (n.ParentId is { } p && ids.Contains(p) && ids.Add(n.Id))
                {
                    grew = true;
                }
            }
        }

        return ids;
    }

    /// <summary>A node may go into <paramref name="parentId"/>: the top level, or a folder that is neither it nor inside it.</summary>
    private bool CanGo(Node node, string? parentId) =>
        parentId is null || (NodeOf(parentId) is { IsFolder: true } && !SubtreeIds(node).Contains(parentId));

    private IEnumerable<Node> InTreeOrder()
    {
        var order = new List<Node>();
        void Walk(string? parentId, int depth)
        {
            foreach (var n in ChildrenOf(parentId))
            {
                order.Add(n);
                if (n.IsFolder && depth < MaxDepth)
                {
                    Walk(n.Id, depth + 1);
                }
            }
        }

        Walk(null, 0);
        return order;
    }

    private void AddVisible(string? parentId, List<BookmarkEntry> rows)
    {
        foreach (var n in ChildrenOf(parentId))
        {
            rows.Add(ToEntry(n));
            if (n.IsFolder && !n.Collapsed && rows.Count <= _nodes.Count)
            {
                AddVisible(n.Id, rows);
            }
        }
    }

    /// <summary>Puts a new node at <paramref name="insertIndex"/> among the entries of <paramref name="parentId"/>.</summary>
    private void Insert(Node node, string? parentId, int? insertIndex)
    {
        node.ParentId = parentId;
        _nodes.Add(node);
        Place(node, parentId, insertIndex ?? int.MaxValue);
    }

    /// <summary>
    /// Makes <paramref name="node"/> the entry at <paramref name="index"/> (clamped) of <paramref name="parentId"/>: the
    /// list keeps the siblings' order, so the node is put before the sibling it lands in front of (or after the last one).
    /// </summary>
    private void Place(Node node, string? parentId, int index)
    {
        _nodes.Remove(node);
        node.ParentId = parentId;
        var siblings = ChildrenOf(parentId);
        int to = Math.Clamp(index, 0, siblings.Count);
        int at = to < siblings.Count ? _nodes.IndexOf(siblings[to])
            : siblings.Count > 0 ? _nodes.IndexOf(siblings[^1]) + 1
            : _nodes.Count;
        _nodes.Insert(at, node);
    }

    private string NewId()
    {
        while (true)
        {
            string id = RandomNumberGenerator.GetHexString(12, lowercase: true);
            if (!_nodes.Any(n => n.Id == id))
            {
                return id;
            }
        }
    }

    /// <summary>A page (<see cref="Url"/>) or a folder (no URL). Only the store's lock touches it.</summary>
    private sealed class Node(string id, string name, string? url, string addedAt)
    {
        public string Id { get; } = id;

        public string Name { get; set; } = name;

        public string? Url { get; set; } = url;

        public string AddedAt { get; } = addedAt;

        public string? ParentId { get; set; }

        public bool Collapsed { get; set; }

        public string? Color { get; set; }

        public bool IsFolder => Url is null;
    }
}
