using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using SpreadFolder.Core.Paths;
using SpreadFolder.Core.Stores;

namespace SpreadFolder.ViewModels;

// ---- ブックマーク: web pages opened in a browser tab from the sidebar (bookmarks.json) ---------------------------
//
// The section below 登録ペイン. A row opens its page in a browser tab (OpenBrowserTabAsync: a browser tab that shows
// that URL is selected instead). Added with the header's ＋ (the page shown, or a typed URL), Ctrl + D and the browser
// tab's strip menu; the row menu renames, changes the URL, moves up / down and removes. No 登録グループ, no drag.

public sealed partial class MainViewModel
{
    /// <summary>The rows of the sidebar section ブックマーク, in the order of bookmarks.json.</summary>
    public ObservableCollection<BookmarkItemViewModel> Bookmarks { get; } = [];

    /// <summary>Sidebar section ブックマーク: the rows of <see cref="Bookmarks"/>.</summary>
    public SidebarSectionViewModel BookmarksSection { get; }

    public bool HasNoBookmarks => Bookmarks.Count == 0;

    public string BookmarksCountText => Bookmarks.Count.ToString("N0");

    private BookmarksStore BookmarksStore => _services.Stores.Bookmarks;

    /// <summary>The rows follow the store (made anew: a row holds nothing but its entry).</summary>
    private void RefreshBookmarks()
    {
        Bookmarks.Clear();
        foreach (var bookmark in BookmarksStore.Items)
        {
            Bookmarks.Add(new BookmarkItemViewModel(bookmark));
        }

        OnPropertyChanged(nameof(HasNoBookmarks));
        OnPropertyChanged(nameof(BookmarksCountText));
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

        if (BookmarksStore.Items.FirstOrDefault(b => string.Equals(b.Url, pane.Url, StringComparison.Ordinal)) is { } known)
        {
            BookmarksSection.IsExpanded = true;
            Message.Info($"「{known.Name}」はブックマークにあります。");
            return;
        }

        AskAndAddBookmark(pane.Title, pane.Url);
    }

    /// <summary>
    /// A browser tab dragged from the strip was released on ブックマーク: its page is added at
    /// <paramref name="insertIndex"/> (the line between the rows; null: at the end) with its title as the name, without the dialog (the row menu's 編集 renames it). A page bookmarked already is said so, as in
    /// <see cref="BookmarkPage"/>.
    /// </summary>
    public void BookmarkDroppedTab(PaneViewModel pane, int? insertIndex = null)
    {
        if (!pane.IsBrowserTab || string.IsNullOrEmpty(pane.Url))
        {
            return;
        }

        BookmarksSection.IsExpanded = true;
        if (BookmarksStore.Items.FirstOrDefault(b => string.Equals(b.Url, pane.Url, StringComparison.Ordinal)) is { } known)
        {
            Message.Info($"「{known.Name}」はブックマークにあります。");
            return;
        }

        string name = string.IsNullOrWhiteSpace(pane.Title) ? pane.Url : pane.Title;
        BookmarksStore.Add(name, pane.Url, insertIndex);
        RefreshBookmarks();
        Message.Success($"「{name}」をブックマークに追加しました。");
    }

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

    /// <summary>The row menu's 上に移動 (-1) / 下に移動 (+1).</summary>
    public void MoveBookmark(BookmarkItemViewModel row, int step)
    {
        if (BookmarksStore.Move(row.Id, step))
        {
            RefreshBookmarks();
        }
    }

    public bool CanMoveBookmark(BookmarkItemViewModel row, int step)
    {
        int i = Bookmarks.IndexOf(row);
        return i >= 0 && i + step >= 0 && i + step < Bookmarks.Count;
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
}
