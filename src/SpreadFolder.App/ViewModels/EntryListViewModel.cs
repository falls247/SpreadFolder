using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Listing;
using SpreadFolder.Core.Ordering;
using SpreadFolder.Core.Paths;
using SpreadFolder.Core.Text;
using SpreadFolder.Shell;

namespace SpreadFolder.ViewModels;

/// <summary>One row of the overlay or a flyout (§9.4).</summary>
public sealed partial class EntryRowViewModel : ObservableObject
{
    private readonly IconCache _icons;
    private ImageSource? _icon;
    private bool _iconRequested;
    private string? _toolTip;
    private bool? _isPreviewable;
    private readonly ImageSource? _fixedImage;

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private bool _isKeySelected;

    public EntryRowViewModel(FsEntry entry, NavLocation target, IconCache icons, ArchiveEntryRef? archive = null, Views.AnchorFolder? fixedRow = null)
    {
        _icons = icons;
        ChildFolders = fixedRow?.Children;
        OpenAction = fixedRow?.Open;
        Color = fixedRow?.Color;
        Kind = fixedRow?.Kind ?? Views.AnchorRowKind.Folder;
        Glyph = fixedRow?.Glyph;
        _fixedImage = fixedRow?.Image;
        Name = entry.Name;
        Path = entry.FullPath;
        IsFolder = entry.IsDirectory;
        Length = entry.Length;
        ModifiedUtc = entry.LastWriteTimeUtc;
        Target = target;
        Archive = archive;
    }

    /// <summary>
    /// The entry this row is inside a zip archive; null for a row of the file system. Such a row has no
    /// file of its own (<see cref="Path"/> is only for showing): it is never made an item
    /// (<see cref="ToItemRef"/>), dragged or given a menu; its preview and its click use a copy extracted
    /// into a temporary folder (<see cref="ArchiveExtractor"/>).
    /// </summary>
    public ArchiveEntryRef? Archive { get; }

    /// <summary>The row is an entry of a zip archive (<see cref="Archive"/>).</summary>
    public bool IsInArchive => Archive is not null;

    /// <summary>
    /// The fixed rows the child list of this row shows (a 登録グループ, a 登録ペイン, a ブックマーク folder of a collapsed
    /// section or group, <see cref="IsVirtual"/>); null for a row of the file system.
    /// </summary>
    public Views.AnchorFolders? ChildFolders { get; }

    /// <summary>What a click on a <see cref="IsVirtual"/> row does (opens the 登録ペイン, the page); null: nothing.</summary>
    public Action? OpenAction { get; }

    /// <summary>What the row stands for (<see cref="Views.AnchorRowKind"/>): which icon it shows. A row of the file system is a folder.</summary>
    public Views.AnchorRowKind Kind { get; }

    /// <summary>The glyph a drive row shows instead of an icon (as the sidebar's PC); null for anything else.</summary>
    public string? Glyph { get; }

    /// <summary>
    /// The row stands for no file or folder but for a 登録グループ, a 登録ペイン, a ブックマーク folder or page: <see cref="Path"/>
    /// is empty, it is never made an item (<see cref="ToItemRef"/>), dragged, previewed or given a menu; its click runs
    /// <see cref="OpenAction"/>.
    /// </summary>
    public bool IsVirtual => Kind is not (Views.AnchorRowKind.Folder or Views.AnchorRowKind.Drive);

    /// <summary>
    /// The アイコンの色 of the sidebar row this row repeats (a key of FolderColors; null: the default): a 登録ペイン's glyph
    /// (Glyph.Pane), or a 登録フォルダ's folder icon (<see cref="FolderIconTint"/>). Null for rows of the file system.
    /// </summary>
    public string? Color { get; }

    /// <summary>
    /// A zip archive of the file system whose contents its child list shows (setting ZIP の中身を一覧で表示,
    /// set by the cascade once the list is shown, like <see cref="LinkFolder"/>); null for anything else.
    /// The row stays a file: its click, menu and drag are the archive's.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpensAsFolder), nameof(IsPreviewable), nameof(ChildArchive))]
    private ArchiveEntryRef? _archiveFolder;

    /// <summary>The place in a zip archive the child list of this row shows: the archive's root, or a folder inside it; null otherwise.</summary>
    public ArchiveEntryRef? ChildArchive => ArchiveFolder ?? (IsFolder ? Archive : null);

    /// <summary>A stand-in for the preview: the same name, size and time, read from <paramref name="path"/> (the extracted copy).</summary>
    public EntryRowViewModel WithFile(string path) =>
        new(new FsEntry(Name, path, false, false, Length, ModifiedUtc, FileAttributes.ReadOnly), Target, _icons);

    public string Name { get; }

    public string Path { get; }

    public bool IsFolder { get; }

    /// <summary>
    /// The folder this shortcut (.lnk) leads to, once read (the cascade reads the links of a list
    /// after showing it); null for anything else. The row stays a file: only opening its child list
    /// and the click go to the folder.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpensAsFolder), nameof(FolderPath), nameof(FolderTarget))]
    private string? _linkFolder;

    /// <summary>A folder, or a shortcut to one: resting on the row opens its list.</summary>
    public bool OpensAsFolder => IsFolder || LinkFolder is not null || ArchiveFolder is not null || ChildFolders is not null;

    /// <summary>The folder that is listed: <see cref="LinkFolder"/> for a shortcut, else the row's own path.</summary>
    public string FolderPath => LinkFolder ?? (ChildArchive is { } archive ? archive.DisplayPath : Path);

    /// <summary>Where the folder opens: a folder tab rooted at <see cref="LinkFolder"/> for a shortcut, else <see cref="Target"/>.</summary>
    public NavLocation FolderTarget => LinkFolder is { } folder ? new NavLocation(TabKind.Folder, folder, string.Empty) : Target;

    public long Length { get; }

    public DateTime ModifiedUtc { get; }

    /// <summary>
    /// An image, Office file, text file, or a file Windows draws a thumbnail of: resting on the row
    /// shows a preview beside the list. Decided on first use (the shell is asked once per extension).
    /// </summary>
    public bool IsPreviewable => ArchiveFolder is null && (_isPreviewable ??= !IsFolder && !IsVirtual && ShellPreviewSupport.IsPreviewable(Name));

    /// <summary>How the preview is made (<see cref="PreviewKind.None"/> = the shell's thumbnail).</summary>
    public PreviewKind PreviewKind => IsFolder || IsVirtual ? PreviewKind.None : PreviewKinds.KindOf(Name);

    /// <summary>Location of this row inside the app (folder rows navigate here).</summary>
    public NavLocation Target { get; }

    /// <summary>Loaded lazily: only rows that the virtualized list realizes ask for an icon.</summary>
    public ImageSource? Icon
    {
        get
        {
            if (IsVirtual || Kind == Views.AnchorRowKind.Drive)
            {
                return _fixedImage; // a glyph instead (a ブックマーク: its site's icon, when known)
            }

            if (!_iconRequested)
            {
                _iconRequested = true;
                if (IsInArchive && !IsFolder ? _icons.TryGetGeneric(Name, out var cached) : _icons.TryGet(Path, IsFolder, out cached))
                {
                    _icon = cached;
                }
                else
                {
                    _ = LoadIconAsync();
                }
            }

            return FolderIconTint.Tint(_icon, Color); // cached per icon and color
        }
    }

    public string ToolTipText => _toolTip ??= Kind switch
    {
        Views.AnchorRowKind.Pane => $"{Name}\nクリックでペイングループを開く",
        Views.AnchorRowKind.Bookmark => $"{Name}\nクリックで Web ページを開く",
        Views.AnchorRowKind.Group or Views.AnchorRowKind.BookmarkFolder => Name,
        _ => FileToolTip(),
    };

    private string FileToolTip() => IsFolder
        ? (IsInArchive ? Name : $"{Name}\nクリックでこのフォルダに移動")
        : $"{Name}\n{Formatting.FileSize(Length)} · {Formatting.DateTimeText(new DateTimeOffset(DateTime.SpecifyKind(ModifiedUtc, DateTimeKind.Utc)))}\n{(IsInArchive ? "クリックでコピーを開く（読み取り専用）" : "クリックで開く")}";

    public ItemRef ToItemRef() => new(Path, IsFolder, IsFolder ? Target : null, ItemContext.Row);

    private async Task LoadIconAsync()
    {
        var icon = IsInArchive && !IsFolder ? await _icons.GetGenericAsync(Name) : await _icons.GetAsync(Path, IsFolder);
        _icon = icon;
        OnPropertyChanged(nameof(Icon));
    }
}

public enum ListState
{
    Loading,
    Ready,
    Empty,
    Error,
}

/// <summary>Contents of one cascade level: the overlay (level 0) or a flyout.</summary>
public sealed partial class EntryListViewModel : ObservableObject
{
    private readonly IconCache _icons;

    [ObservableProperty]
    private IReadOnlyList<EntryRowViewModel> _rows = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(ShowStatus), nameof(IsError))]
    private ListState _state = ListState.Loading;

    [ObservableProperty]
    private string _statusText = "読み込み中…";

    [ObservableProperty]
    private string _headerCounts = string.Empty;

    [ObservableProperty]
    private int _folderCount;

    [ObservableProperty]
    private int _fileCount;

    [ObservableProperty]
    private bool _countsKnown;

    /// <summary>
    /// The list shows the folder's subfolders only (the list under a crumb, <see cref="Views.ICascadeAnchor.FoldersOnly"/>).
    /// The counts in the header stay those of the whole folder.
    /// </summary>
    private readonly bool _foldersOnly;

    /// <summary>The order of the rows (<see cref="Views.ICascadeAnchor.SortMode"/>); null keeps the listing's order.</summary>
    private readonly CardSortMode? _sortMode;

    public EntryListViewModel(string path, NavLocation location, IconCache icons, bool foldersOnly = false, ArchiveEntryRef? archive = null, CardSortMode? sortMode = null, Views.AnchorFolders? folders = null)
    {
        _icons = icons;
        _foldersOnly = foldersOnly;
        _sortMode = sortMode;
        Path = path;
        Location = location;
        Archive = archive;
        Folders = folders;
        Title = folders?.Title ?? archive?.Name ?? PathTools.DisplayName(path);
    }

    /// <summary>
    /// The fixed folders this list shows (a collapsed 登録グループ, <see cref="Views.ICascadeAnchor.Folders"/>); null for a
    /// folder or a zip archive. <see cref="Path"/> and <see cref="Location"/> are then only placeholders: the header opens nothing.
    /// </summary>
    public Views.AnchorFolders? Folders { get; }

    /// <summary>
    /// The place in a zip archive this list shows (setting ZIP の中身を一覧で表示); null for a folder.
    /// <see cref="Location"/> is then only a placeholder: nothing navigates into an archive.
    /// </summary>
    public ArchiveEntryRef? Archive { get; }

    public string Path { get; }

    public string Title { get; }

    /// <summary>Where this folder is inside the app (the flyout header navigates here).</summary>
    public NavLocation Location { get; }

    public bool IsLoading => State == ListState.Loading;

    public bool IsError => State == ListState.Error;

    public bool ShowStatus => State != ListState.Ready;

    public bool ShowFolderCount => CountsKnown && FolderCount > 0;

    public bool ShowFileCount => CountsKnown && (FileCount > 0 || FolderCount == 0);

    public string ToolTipText => Folders is { } folders
        ? folders.Title
        : Archive is { } archive
        ? $"{archive.DisplayPath}\nクリックで {System.IO.Path.GetFileName(archive.ArchivePath)} を開く"
        : $"{Path}\nクリックでこのフォルダに移動";

    public void MarkSlow()
    {
        if (State == ListState.Loading)
        {
            StatusText = NetworkPaths.IsRoot(Path) ? "ネットワーク上の PC を探しています…" : "応答がありません（待機中…）";
        }
    }

    /// <summary>
    /// Shows <see cref="Folders"/>: each row is a folder (or drive) opening as the root of a folder tab, or a row standing
    /// for no folder (<see cref="EntryRowViewModel.IsVirtual"/>: a 登録グループ, a 登録ペイン, a ブックマーク folder, whose child
    /// list is its own fixed rows, or a ブックマーク page). No disk access.
    /// </summary>
    public void ApplyFolders()
    {
        var folders = Folders?.Items ?? [];
        var rows = new EntryRowViewModel[folders.Count];
        for (int i = 0; i < rows.Length; i++)
        {
            var f = folders[i];
            bool isFolder = f.Kind is Views.AnchorRowKind.Folder or Views.AnchorRowKind.Drive;
            var entry = new FsEntry(f.Name, f.Path, isFolder, false, 0, DateTime.MinValue, isFolder ? FileAttributes.Directory : FileAttributes.Normal);
            rows[i] = new EntryRowViewModel(entry, new NavLocation(TabKind.Folder, PathTools.NormalizeOrSelf(f.Path), string.Empty), _icons, fixedRow: f);
        }

        int folderCount = rows.Count(r => r.OpensAsFolder);
        FolderCount = folderCount;
        FileCount = rows.Length - folderCount;
        CountsKnown = rows.Length > 0;
        HeaderCounts = FileCount == 0 ? $"フォルダ {rows.Length:N0}" : $"{rows.Length:N0} 件";
        OnPropertyChanged(nameof(ShowFolderCount));
        OnPropertyChanged(nameof(ShowFileCount));
        Rows = rows;
        if (rows.Length == 0)
        {
            StatusText = "項目はありません";
            State = ListState.Empty;
        }
        else
        {
            State = ListState.Ready;
        }
    }

    public void Apply(FolderListing listing)
    {
        if (!listing.IsOk)
        {
            Rows = [];
            StatusText = listing.StatusMessage;
            State = ListState.Error;
            return;
        }

        IReadOnlyList<FsEntry> entries = _foldersOnly ? listing.Entries.Where(e => e.IsDirectory).ToList() : listing.Entries;
        if (_sortMode is { } sortMode)
        {
            entries = CardOrdering.SortEntries(entries, sortMode); // a copy: the listing is shared with the other lists and the cache
        }
        var rows = new EntryRowViewModel[entries.Count];
        bool network = Location.Rel.Length == 0 && (NetworkPaths.IsVirtual(Location.Root) || RecycleBinPaths.IsRoot(Location.Root));
        for (int i = 0; i < rows.Length; i++)
        {
            var e = entries[i];
            // In ネットワーク and on a computer the entries are computers and shares, in ごみ箱 deleted items ($R): each opens as a root of its own.
            var target = network ? new NavLocation(Location.Tab, e.FullPath, string.Empty) : Location with { Rel = PathTools.JoinRel(Location.Rel, e.Name) };
            rows[i] = Archive is { } archive
                ? new EntryRowViewModel(e, Location, _icons, archive.Child(e.Name))
                : new EntryRowViewModel(e, target, _icons);
        }

        FolderCount = listing.FolderCount;
        FileCount = listing.FileCount;
        CountsKnown = true;
        HeaderCounts = $"フォルダ {listing.FolderCount:N0} / ファイル {listing.FileCount:N0}";
        OnPropertyChanged(nameof(ShowFolderCount));
        OnPropertyChanged(nameof(ShowFileCount));
        Rows = rows;
        if (rows.Length == 0)
        {
            StatusText = _foldersOnly && listing.FileCount > 0 ? "サブフォルダはありません" : Archive is not null ? "空の ZIP" : "空のフォルダ";
            State = ListState.Empty;
        }
        else
        {
            State = ListState.Ready;
        }
    }
}
