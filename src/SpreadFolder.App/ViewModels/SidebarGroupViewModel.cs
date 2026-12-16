using CommunityToolkit.Mvvm.ComponentModel;
using SpreadFolder.Views;

namespace SpreadFolder.ViewModels;

/// <summary>The sidebar sections whose rows can be put in 登録グループ.</summary>
public enum RegisteredSectionKind
{
    /// <summary>登録フォルダ (registered_folders.json).</summary>
    Folders,

    /// <summary>登録ペイン (registered_panes.json).</summary>
    Panes,

    /// <summary>登録ファイル (registered_files.json).</summary>
    Files,
}

/// <summary>
/// The heading row of one 登録グループ in the sidebar: a click on it (the chevron「＞」 and the name) shows
/// or hides the rows of its members, listed under it. The rows that are in no group come first.
/// <para>
/// As an <see cref="ICascadeAnchor"/>: while the group is collapsed, resting on the heading lists the folders of its
/// members (<see cref="FoldersSource"/>: 登録フォルダ, or the folder tabs of 登録ペイン) beside it, and their subfolders
/// cascade as from any folder row. An expanded group and a group of 登録ファイル open nothing.
/// </para>
/// </summary>
public sealed partial class SidebarGroupViewModel(RegisteredSectionKind section, string id) : ObservableObject, ICascadeAnchor
{
    public RegisteredSectionKind Section { get; } = section;

    /// <summary>The group's id in its store (rows are matched by it when the store changes).</summary>
    public string Id { get; } = id;

    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>The rows of the members are shown (false: the heading only).</summary>
    [ObservableProperty]
    private bool _isExpanded = true;

    /// <summary>A dragged row (or a drop to register) would go into this group: the heading is highlighted.</summary>
    [ObservableProperty]
    private bool _isDropTarget;

    /// <summary>The color of the heading's folder icon (a key of FolderColors, null: the default).</summary>
    [ObservableProperty]
    private string? _color;

    /// <summary>How many entries are in the group (shown after the name).</summary>
    [ObservableProperty]
    private int _count;

    public string CountText => Count.ToString("N0");

    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(CountText));

    /// <summary>The cascade opened from the heading is showing (the heading stays highlighted).</summary>
    [ObservableProperty]
    private bool _isHoverHeld;

    /// <summary>
    /// The folders the heading's list shows (set by MainViewModel when it makes the heading); null: no list
    /// (登録ファイル).
    /// </summary>
    public Func<SidebarGroupViewModel, IReadOnlyList<AnchorFolder>>? FoldersSource { get; init; }

    string ICascadeAnchor.Path => string.Empty;

    NavLocation? ICascadeAnchor.Target => null;

    AnchorFolders? ICascadeAnchor.Folders => FoldersSource is { } source ? new AnchorFolders(Name, source(this)) : null;

    /// <summary>Expanded (its members are listed right below) or without a list: resting on it opens nothing.</summary>
    bool ICascadeAnchor.IsDisabled => IsExpanded || FoldersSource is null;

    bool ICascadeAnchor.OpensInNewTab => true;

    bool ICascadeAnchor.YieldsToModifiers => false;
}
