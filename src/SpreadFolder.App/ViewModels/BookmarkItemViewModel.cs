using SpreadFolder.Core.Stores;

namespace SpreadFolder.ViewModels;

/// <summary>
/// A row of the sidebar section ブックマーク: one web page of bookmarks.json. A click opens it in a browser tab, the
/// right click its menu. No cascade, no drag; rows are made anew from the store on every change (there are few).
/// </summary>
public sealed class BookmarkItemViewModel
{
    public BookmarkItemViewModel(Bookmark bookmark)
    {
        Id = bookmark.Id;
        Name = bookmark.Name;
        Url = bookmark.Url;
    }

    /// <summary>The entry's id in bookmarks.json.</summary>
    public string Id { get; }

    public string Name { get; }

    public string Url { get; }

    /// <summary>The name, then the URL (the row shows the name only).</summary>
    public string ToolTipText => Name + Environment.NewLine + Url;
}
