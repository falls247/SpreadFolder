using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using SpreadFolder.Core.Paths;
using SpreadFolder.Core.Stores;
using SpreadFolder.Views;

namespace SpreadFolder.ViewModels;

// ---- ブックマーク: web pages opened in a browser tab from the sidebar (bookmarks.json) ---------------------------
//
// The section below 登録ペイン. A row opens its page in a browser tab (OpenBrowserTabAsync: a browser tab that shows
// that URL is selected instead). Pages can be put in folders, as a browser's favorites (folders in folders too): a
// folder row shows or hides its entries, listed under it and indented (BookmarksStore.VisibleRows). Added with the
// header's ＋ (the page shown, or a typed URL), Ctrl + D and the browser tab's strip menu (at the end of the top
// level); the row menus rename, change the URL, move up / down, move to a folder and remove. A row dragged among the
// section's rows moves (BookmarksStore.ResolveDrop → MoveTo); not into 登録グループ (folders are its grouping).

public sealed partial class MainViewModel
{
    /// <summary>
    /// Opening every page of a folder asks first from this many pages on (each one is a browser tab).
    /// </summary>
    public const int OpenAllAsksFrom = 10;

    /// <summary>
    /// The rows of the sidebar section ブックマーク in tree order: <see cref="BookmarkFolderViewModel"/> and
    /// <see cref="BookmarkItemViewModel"/>, the entries of a collapsed folder left out.
    /// </summary>
    public ObservableCollection<object> BookmarkRows { get; } = [];

    /// <summary>Sidebar section ブックマーク: the rows of <see cref="BookmarkRows"/>.</summary>
    public SidebarSectionViewModel BookmarksSection { get; }

    public bool HasNoBookmarks => BookmarkRows.Count == 0;

    /// <summary>The number of pages (folders not counted).</summary>
    public string BookmarksCountText => BookmarksStore.Items.Count.ToString("N0");

    private BookmarksStore BookmarksStore => _services.Stores.Bookmarks;

    /// <summary>The rows follow the store (made anew: a row holds nothing but its entry).</summary>
    private void RefreshBookmarks()
    {
        var entries = BookmarksStore.Entries;
        var parentOf = entries.ToDictionary(e => e.Id, e => e.ParentId, StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var page in entries.Where(e => !e.IsFolder))
        {
            for (string? folder = page.ParentId; folder is not null; folder = parentOf.GetValueOrDefault(folder))
            {
                counts[folder] = counts.GetValueOrDefault(folder) + 1;
            }
        }

        BookmarkRows.Clear();
        foreach (var entry in BookmarksStore.VisibleRows)
        {
            if (entry.IsFolder)
            {
                BookmarkRows.Add(new BookmarkFolderViewModel(entry, counts.GetValueOrDefault(entry.Id)));
                continue;
            }

            var row = new BookmarkItemViewModel(entry) { Favicon = _services.Favicons.Get(entry.Url) };
            if (row.Favicon is null)
            {
                _services.Favicons.Request(entry.Url); // in the background; OnFaviconReady fills the row
            }

            BookmarkRows.Add(row);
        }

        OnPropertyChanged(nameof(HasNoBookmarks));
        OnPropertyChanged(nameof(BookmarksCountText));
    }

    /// <summary>
    /// A site's icon came (FaviconService.Ready, any thread): the rows of that site show it. Rows are not made anew (a
    /// drag may hold one).
    /// </summary>
    private void OnFaviconReady(string key) => _dispatcher.BeginInvoke(() =>
    {
        foreach (var row in BookmarkRows.OfType<BookmarkItemViewModel>())
        {
            if (FaviconLocator.KeyOf(row.Url) == key)
            {
                row.Favicon = _services.Favicons.Get(row.Url);
            }
        }
    });

    /// <summary>
    /// A browser tab got the icon of its page (WebView2's, as PNG): kept for the page's site, only when a ブックマーク is
    /// of that site (the data folder does not collect the icons of every site visited).
    /// </summary>
    public void StoreFavicon(string? url, byte[] png)
    {
        if (FaviconLocator.KeyOf(url) is { } key && BookmarksStore.Items.Any(b => FaviconLocator.KeyOf(b.Url) == key))
        {
            _ = Task.Run(() => _services.Favicons.Store(url, png)); // decoding and the file off the UI thread
        }
    }

    /// <summary>
    /// What the cascade of the folded ブックマーク header lists (<see cref="SidebarSectionViewModel.RowsSource"/>): the entries
    /// of the top level in the section's order, each folder listing its own (collapsed or not); a click on a page opens it in
    /// a browser tab. A site's icon is shown when it is known already (none is fetched for the list).
    /// </summary>
    private IReadOnlyList<AnchorFolder> BookmarkAnchorRows()
    {
        var byParent = BookmarksStore.Entries.ToLookup(e => e.ParentId ?? string.Empty, StringComparer.Ordinal);
        IReadOnlyList<AnchorFolder> RowsIn(string parentId) => byParent[parentId]
            .Select(e => e.IsFolder
                ? new AnchorFolder(e.Name, string.Empty, new AnchorFolders(e.Name, RowsIn(e.Id)), Color: e.Color, Kind: AnchorRowKind.BookmarkFolder)
                : new AnchorFolder(e.Name, string.Empty, Open: () => _ = OpenBrowserTabAsync(e.Url!), Kind: AnchorRowKind.Bookmark, Image: _services.Favicons.Get(e.Url)))
            .ToList();
        return RowsIn(string.Empty);
    }

    /// <summary>A click on a ブックマーク row: its page in a browser tab.</summary>
    public Task OpenBookmarkAsync(BookmarkItemViewModel row) => OpenBrowserTabAsync(row.Url);

    /// <summary>The row menu's 新しいタブで開く: a browser tab of its own even when one shows that page.</summary>
    public Task OpenBookmarkInNewTabAsync(BookmarkItemViewModel row) => OpenBrowserTabAsync(row.Url, newTab: true);

    /// <summary>
    /// The section header's ＋: the page of the browser tab shown (its title as the name), else a URL to type.
    /// </summary>
    [RelayCommand]
    private void AddBookmark()
    {
        if (ActivePane.IsBrowserTab && !string.IsNullOrEmpty(ActivePane.Url))
        {
            BookmarkPage(ActivePane);
            return;
        }

        AskAndAddBookmark(string.Empty, string.Empty);
    }

    /// <summary>Ctrl + D in a browser tab: its page.</summary>
    public void BookmarkShownPage()
    {
        if (ActivePane.IsBrowserTab)
        {
            BookmarkPage(ActivePane);
        }
    }

    /// <summary>
    /// 「ブックマークに追加」 of a browser tab (its strip menu, Ctrl + D): the page with its title as the name, which the
    /// dialog lets the user change. A page bookmarked already is said so and not added twice.
    /// </summary>
    public void BookmarkPage(PaneViewModel pane)
    {
        if (!pane.IsBrowserTab || string.IsNullOrEmpty(pane.Url))
        {
            return;
        }

        if (KnownBookmark(pane.Url) is { } known)
        {
            BookmarksSection.IsExpanded = true;
            Message.Info($"「{known.Name}」はブックマークにあります。");
            return;
        }

        AskAndAddBookmark(pane.Title, pane.Url);
    }

    /// <summary>
    /// A browser tab dragged from the strip was released on ブックマーク: its page is added where
    /// <paramref name="targetId"/> and <paramref name="zone"/> say (<see cref="BookmarksStore.ResolveDrop"/>; on the
    /// header: the end of the top level) with its title as the name, without the dialog (the row menu's 編集 renames it).
    /// A page bookmarked already is said so, as in <see cref="BookmarkPage"/>.
    /// </summary>
    public void BookmarkDroppedTab(PaneViewModel pane, string? targetId, BookmarkDropZone zone)
    {
        if (!pane.IsBrowserTab || string.IsNullOrEmpty(pane.Url))
        {
            return;
        }

        BookmarksSection.IsExpanded = true;
        if (KnownBookmark(pane.Url) is { } known)
        {
            Message.Info($"「{known.Name}」はブックマークにあります。");
            return;
        }

        var place = BookmarksStore.ResolveDrop(targetId, zone) ?? new BookmarkPlace(null, int.MaxValue);
        string name = string.IsNullOrWhiteSpace(pane.Title) ? pane.Url : pane.Title;
        BookmarksStore.Add(name, pane.Url, place.Index, place.ParentId);
        RefreshBookmarks();
        Message.Success($"「{name}」をブックマークに追加しました。");
    }

    private Bookmark? KnownBookmark(string url) =>
        BookmarksStore.Items.FirstOrDefault(b => string.Equals(b.Url, url, StringComparison.Ordinal));

    private void AskAndAddBookmark(string name, string url)
    {
        if (View?.AskBookmark("ブックマークに追加", name, url) is not { } answer)
        {
            return;
        }

        BookmarksStore.Add(answer.Name, answer.Url);
        BookmarksSection.IsExpanded = true;
        RefreshBookmarks();
        Message.Success($"「{answer.Name}」をブックマークに追加しました。");
    }

    /// <summary>The row menu's URL をコピー.</summary>
    public void CopyUrl(string url)
    {
        if (Shell.ShellActions.CopyPath(url))
        {
            Message.Success("URL をコピーしました。");
        }
        else
        {
            Message.Error("クリップボードにコピーできませんでした。");
        }
    }

    /// <summary>The row menu's 編集: its name and URL.</summary>
    public void EditBookmark(BookmarkItemViewModel row)
    {
        if (View?.AskBookmark("ブックマークの編集", row.Name, row.Url) is not { } answer)
        {
            return;
        }

        BookmarksStore.Update(row.Id, answer.Name, answer.Url);
        RefreshBookmarks();
    }

    /// <summary>The row menus' 上に移動 (-1) / 下に移動 (+1): among the entries of its folder.</summary>
    public void MoveBookmark(string id, int step)
    {
        if (BookmarksStore.Move(id, step))
        {
            RefreshBookmarks();
        }
    }

    public bool CanMoveBookmark(string id, int step)
    {
        var (index, count) = BookmarksStore.PositionOf(id);
        return index >= 0 && index + step >= 0 && index + step < count;
    }

    /// <summary>The row menu's 削除 (asked first: the page itself stays where it is).</summary>
    public void RemoveBookmark(BookmarkItemViewModel row)
    {
        bool ok = View?.Confirm("ブックマークを削除しますか？", "サイドバーの一覧から外すだけです。", row.Url, "削除", danger: true) ?? false;
        if (ok && BookmarksStore.Remove(row.Id))
        {
            Message.Success($"「{row.Name}」をブックマークから削除しました。");
        }

        RefreshBookmarks();
    }

    // ---- folders --------------------------------------------------------------------------------------------

    /// <summary>Every folder in tree order with its depth (the menus' 「フォルダーへ移動」 lists them).</summary>
    public IReadOnlyList<BookmarkEntry> BookmarkFolders => BookmarksStore.Entries.Where(e => e.IsFolder).ToList();

    /// <summary>The folder the entry is in (null: the top level).</summary>
    public string? BookmarkParentOf(string id) => BookmarksStore.FindEntry(id)?.ParentId;

    /// <summary>The entry <paramref name="id"/> may go into <paramref name="folderId"/> (not a folder into itself or its folders).</summary>
    public bool CanMoveBookmarkInto(string id, string? folderId) => BookmarksStore.ResolveDrop(folderId, folderId is null ? BookmarkDropZone.End : BookmarkDropZone.Into, id) is not null;

    /// <summary>A click on a folder row: shows or hides its entries (saved in bookmarks.json).</summary>
    public void ToggleBookmarkFolder(BookmarkFolderViewModel folder)
    {
        BookmarksStore.SetCollapsed(folder.Id, folder.IsExpanded);
        RefreshBookmarks();
    }

    /// <summary>
    /// 「新しいフォルダー」: asks for a name and adds the folder at the end of <paramref name="parentId"/> (null: the top
    /// level). With <paramref name="moveInId"/> (「フォルダーへ移動 ▶ 新しいフォルダー…」 of a row) that entry goes into it.
    /// </summary>
    public void AddBookmarkFolder(string? parentId = null, string? moveInId = null)
    {
        if (View?.AskName("新しいフォルダー", "フォルダーの名前", "新しいフォルダー") is not { Length: > 0 } name)
        {
            return;
        }

        string id = BookmarksStore.AddFolder(name, parentId);
        if (parentId is not null)
        {
            BookmarksStore.SetCollapsed(parentId, false);
        }

        if (moveInId is not null)
        {
            BookmarksStore.MoveTo(moveInId, new BookmarkPlace(id, 0));
        }

        BookmarksSection.IsExpanded = true;
        RefreshBookmarks();
    }

    /// <summary>The folder menu's 名前の変更.</summary>
    public void RenameBookmarkFolder(BookmarkFolderViewModel folder)
    {
        if (View?.AskName("フォルダー名の変更", "新しい名前", folder.Name) is { Length: > 0 } name
            && BookmarksStore.RenameFolder(folder.Id, name))
        {
            RefreshBookmarks();
        }
    }

    /// <summary>The folder menu's 色 ▶: the color of the folder's icon (null: the default).</summary>
    public void SetBookmarkFolderColor(BookmarkFolderViewModel folder, string? color)
    {
        if (BookmarksStore.SetFolderColor(folder.Id, color))
        {
            RefreshBookmarks();
        }
    }

    /// <summary>The folder menu's 削除: the folder and everything in it (asked first while it holds anything).</summary>
    public void RemoveBookmarkFolder(BookmarkFolderViewModel folder)
    {
        bool hasEntries = BookmarksStore.Entries.Any(e => e.ParentId == folder.Id);
        if (hasEntries
            && View?.Confirm(
                "フォルダーを削除しますか？",
                $"「{folder.Name}」と中のブックマーク（{folder.CountText} 件）を削除します。Web ページそのものは消えません。",
                null,
                "削除",
                danger: true) != true)
        {
            return;
        }

        if (BookmarksStore.Remove(folder.Id))
        {
            Message.Success($"フォルダー「{folder.Name}」を削除しました。");
        }

        RefreshBookmarks();
    }

    /// <summary>The folder menu's 「すべて新しいタブで開く」: each page of it and of its folders, in order (asked first when many).</summary>
    public async Task OpenBookmarkFolderAsync(BookmarkFolderViewModel folder)
    {
        var pages = BookmarksStore.PagesIn(folder.Id);
        if (pages.Count == 0)
        {
            return;
        }

        if (pages.Count >= OpenAllAsksFrom
            && View?.Confirm("すべて開きますか？", $"「{folder.Name}」の {pages.Count:N0} 件の Web ページを、それぞれ新しいタブで開きます。", null, "開く", danger: false) != true)
        {
            return;
        }

        foreach (var page in pages)
        {
            await OpenBrowserTabAsync(page.Url, newTab: true);
        }
    }

    /// <summary>A row menu's 「フォルダーへ移動」: the entry goes to the end of <paramref name="folderId"/> (null: the top level).</summary>
    public void MoveBookmarkInto(string id, string? folderId)
    {
        if (BookmarksStore.ResolveDrop(folderId, folderId is null ? BookmarkDropZone.End : BookmarkDropZone.Into, id) is { } place
            && BookmarksStore.MoveTo(id, place))
        {
            RefreshBookmarks();
        }
    }

    /// <summary>The row <paramref name="id"/> may be dropped there (not a folder into itself or one of its folders).</summary>
    public bool CanDropBookmark(string id, string? targetId, BookmarkDropZone zone) => BookmarksStore.ResolveDrop(targetId, zone, id) is not null;

    /// <summary>
    /// A row of ブックマーク dragged and released among the section's rows: <paramref name="zone"/> of the row
    /// <paramref name="targetId"/> (<see cref="BookmarksStore.ResolveDrop"/>). A folder goes with everything in it.
    /// </summary>
    public void DropBookmark(string id, string? targetId, BookmarkDropZone zone)
    {
        if (BookmarksStore.ResolveDrop(targetId, zone, id) is { } place && BookmarksStore.MoveTo(id, place))
        {
            RefreshBookmarks();
        }
    }
}
