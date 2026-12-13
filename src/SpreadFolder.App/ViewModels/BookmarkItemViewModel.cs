using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SpreadFolder.Core.Stores;

namespace SpreadFolder.ViewModels;

/// <summary>
/// A row of the sidebar section ブックマーク: one web page of bookmarks.json. A click opens it in a browser tab, the
/// right click its menu, a drag puts it in a pane or (released among the section's rows) moves it, also into a folder.
/// Rows are made anew from the store on every change (there are few).
/// </summary>
public sealed partial class BookmarkItemViewModel : ObservableObject
{
    public BookmarkItemViewModel(BookmarkEntry entry)
    {
        Id = entry.Id;
        Name = entry.Name;
        Url = entry.Url ?? string.Empty;
        Depth = entry.Depth;
    }

    /// <summary>The entry's id in bookmarks.json.</summary>
    public string Id { get; }

    public string Name { get; }

    public string Url { get; }

    /// <summary>How many folders it is in (0: the top level).</summary>
    public int Depth { get; }

    /// <summary>The row's padding: indented by its depth.</summary>
    public Thickness Indent => BookmarkFolderViewModel.IndentOf(Depth, 8);

    /// <summary>The site's icon (FaviconService), null while not known: the row shows the globe.</summary>
    [ObservableProperty]
    private ImageSource? _favicon;

    /// <summary>The name, then the URL (the row shows the name only).</summary>
    public string ToolTipText => Name + Environment.NewLine + Url;
}

/// <summary>
/// A folder row of ブックマーク (as a browser's favorites folder): 「＞」, the folder and its name, how many pages are in it
/// (its folders included). A click shows or hides its entries, listed under it and indented; a drag moves it with
/// everything in it; a row dragged onto its middle goes into it (<see cref="IsDropTarget"/> highlights it meanwhile).
/// </summary>
public sealed partial class BookmarkFolderViewModel : ObservableObject
{
    /// <summary>The indent of one level of folders.</summary>
    public const double IndentStep = 16;

    public BookmarkFolderViewModel(BookmarkEntry entry, int count)
    {
        Id = entry.Id;
        Name = entry.Name;
        Depth = entry.Depth;
        IsExpanded = !entry.Collapsed;
        Color = entry.Color;
        Count = count;
    }

    public string Id { get; }

    public string Name { get; }

    public int Depth { get; }

    public bool IsExpanded { get; }

    /// <summary>The color of the folder's icon (a key of FolderColors, null: the default).</summary>
    public string? Color { get; }

    /// <summary>The pages in the folder and in its folders.</summary>
    public int Count { get; }

    public string CountText => Count.ToString("N0");

    public Thickness Indent => IndentOf(Depth, 6);

    /// <summary>A dragged row (or a browser tab of the strip) would go into this folder: the row is highlighted.</summary>
    [ObservableProperty]
    private bool _isDropTarget;

    public static Thickness IndentOf(int depth, double left) => new(left + (depth * IndentStep), 0, 6, 0);
}
