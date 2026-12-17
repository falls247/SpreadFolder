using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpreadFolder.Views;

namespace SpreadFolder.ViewModels;

/// <summary>
/// One collapsible section of the sidebar: its header (the title; a click folds or unfolds the
/// section) and whether its rows are shown. What the rows are is the view's business.
/// <para>
/// As an <see cref="ICascadeAnchor"/>: while the section is folded, resting on its header lists its rows beside it
/// (<see cref="RowsSource"/>: 登録フォルダ, 登録ペイン, ブックマーク, PC), with the sidebar's icons; groups and folders
/// cascade further. An unfolded section and one without <see cref="RowsSource"/> open nothing.
/// </para>
/// </summary>
public sealed partial class SidebarSectionViewModel : ObservableObject, ICascadeAnchor
{
    private readonly Action<SidebarSectionViewModel> _changed;

    /// <summary>The rows are shown (false: only the header).</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <param name="id">Id in <c>sidebar_collapsed_sections</c> (<c>SidebarSections</c>).</param>
    /// <param name="title">Header text.</param>
    /// <param name="isExpanded">The saved state (not reported to <paramref name="changed"/>).</param>
    /// <param name="changed">Called after the user folded or unfolded the section.</param>
    public SidebarSectionViewModel(string id, string title, bool isExpanded, Action<SidebarSectionViewModel> changed)
    {
        Id = id;
        Title = title;
        _isExpanded = isExpanded;
        _changed = changed;
    }

    public string Id { get; }

    public string Title { get; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    partial void OnIsExpandedChanged(bool value) => _changed(this);

    /// <summary>The cascade opened from the header is showing (the header stays highlighted).</summary>
    [ObservableProperty]
    private bool _isHoverHeld;

    /// <summary>The rows the folded section's list shows (set by MainViewModel); null: no list (クイック アクセス, 登録ファイル).</summary>
    public Func<IReadOnlyList<AnchorFolder>>? RowsSource { get; init; }

    string ICascadeAnchor.Path => string.Empty;

    NavLocation? ICascadeAnchor.Target => null;

    AnchorFolders? ICascadeAnchor.Folders => RowsSource is { } source ? new AnchorFolders(Title, source()) : null;

    /// <summary>Unfolded (its rows are right below) or without a list: resting on it opens nothing.</summary>
    bool ICascadeAnchor.IsDisabled => IsExpanded || RowsSource is null;

    bool ICascadeAnchor.OpensInNewTab => true;

    bool ICascadeAnchor.YieldsToModifiers => false;
}
