using System.Collections.ObjectModel;
using SpreadFolder.Core.Paths;
using SpreadFolder.Core.Stores;
using SpreadFolder.Views;

namespace SpreadFolder.ViewModels;

// ---- 登録グループ: named headings in the sections 登録ファイル, 登録フォルダ and 登録ペイン ---------------------------
//
// Each section has its own groups (kept in its own file). The rows a section's ItemsControl shows are
// RegisteredRows / RegisteredPaneRows / RegisteredFileRows: first the entries in no group, then each group's heading
// (SidebarGroupViewModel) and, while it is expanded, its members (RegisteredGrouping.Arrange). Registered
// RegisteredPanes and RegisteredFiles stay the flat lists of every entry: lookups, counts and the cascade use them.

public sealed partial class MainViewModel
{
    private readonly Dictionary<string, SidebarGroupViewModel> _folderGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SidebarGroupViewModel> _paneGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SidebarGroupViewModel> _fileGroups = new(StringComparer.Ordinal);

    /// <summary>What the 登録ファイル rows show: <see cref="RegisteredFileItemViewModel"/> and <see cref="SidebarGroupViewModel"/>.</summary>
    public ObservableCollection<object> RegisteredFileRows { get; } = [];

    /// <summary>No file and no group: the section shows its hint.</summary>
    public bool HasNoRegisteredFileRows => RegisteredFileRows.Count == 0;

    /// <summary>What the 登録フォルダ rows show: <see cref="SidebarItemViewModel"/> and <see cref="SidebarGroupViewModel"/>.</summary>
    public ObservableCollection<object> RegisteredRows { get; } = [];

    /// <summary>What the 登録ペイン rows show: <see cref="RegisteredPaneItemViewModel"/> and <see cref="SidebarGroupViewModel"/>.</summary>
    public ObservableCollection<object> RegisteredPaneRows { get; } = [];

    /// <summary>No folder and no group: the section shows its hint.</summary>
    public bool HasNoRegisteredRows => RegisteredRows.Count == 0;

    /// <summary>No pane and no group: the section shows its hint.</summary>
    public bool HasNoRegisteredPaneRows => RegisteredPaneRows.Count == 0;

    private IRegisteredGroupStore GroupStore(RegisteredSectionKind kind) => kind switch
    {
        RegisteredSectionKind.Folders => _services.Stores.Registered,
        RegisteredSectionKind.Files => _services.Stores.Files,
        _ => _services.Stores.Panes,
    };

    private Dictionary<string, SidebarGroupViewModel> HeadingsOf(RegisteredSectionKind kind) => kind switch
    {
        RegisteredSectionKind.Folders => _folderGroups,
        RegisteredSectionKind.Files => _fileGroups,
        _ => _paneGroups,
    };

    /// <summary>The groups of a section in their order (the menus list them).</summary>
    public IReadOnlyList<SidebarGroupViewModel> RegisteredGroupsOf(RegisteredSectionKind kind)
    {
        var groups = HeadingsOf(kind);
        return GroupStore(kind).Groups.Select(g => groups.TryGetValue(g.Id, out var vm) ? vm : null).OfType<SidebarGroupViewModel>().ToList();
    }

    /// <summary>The group the entry <paramref name="entryId"/> is in (null: none).</summary>
    public string? RegisteredGroupIdOf(RegisteredSectionKind kind, string entryId) =>
        GroupStore(kind).GroupedEntries.FirstOrDefault(e => e.Id == entryId).GroupId;

    /// <summary>
    /// 「登録グループ追加」: asks for a name and adds the group at the end of the section. With
    /// <paramref name="moveInId"/> (「新しいグループ…」 of a row) that entry goes into it.
    /// </summary>
    public void AddRegisteredGroup(RegisteredSectionKind kind, string? moveInId = null)
    {
        if (View?.AskName("登録グループ追加", "グループの名前", "新しいグループ") is not { Length: > 0 } name)
        {
            return;
        }

        var store = GroupStore(kind);
        string id = store.AddGroup(name);
        if (moveInId is not null)
        {
            store.SetGroup(moveInId, id);
        }

        RefreshSection(kind);
        Message.Success($"登録グループ「{name.Trim()}」を追加しました。");
    }

    /// <summary>
    /// 「登録グループ削除」: removes the group (asked first while it has members). Its members stay
    /// registered, listed among the entries in no group.
    /// </summary>
    public void DeleteRegisteredGroup(SidebarGroupViewModel group)
    {
        string what = group.Section switch
        {
            RegisteredSectionKind.Folders => "登録フォルダ",
            RegisteredSectionKind.Files => "登録ファイル",
            _ => "登録ペイン",
        };
        if (group.Count > 0
            && View?.Confirm(
                "登録グループを削除しますか？",
                $"「{group.Name}」を削除します。中の{what}（{group.CountText} 件）はグループの外に戻り、登録はそのまま残ります。",
                null,
                "削除",
                danger: true) != true)
        {
            return;
        }

        if (GroupStore(group.Section).RemoveGroup(group.Id))
        {
            Message.Success($"登録グループ「{group.Name}」を削除しました。");
        }

        RefreshSection(group.Section);
    }

    /// <summary>The heading's menu 「名前の変更」.</summary>
    public void RenameRegisteredGroup(SidebarGroupViewModel group)
    {
        if (View?.AskName("登録グループの名前を変更", "新しい名前", group.Name) is { Length: > 0 } name
            && GroupStore(group.Section).RenameGroup(group.Id, name))
        {
            RefreshSection(group.Section);
        }
    }

    /// <summary>The heading menu's 色 ▶: the color of the group's folder icon (null: the default). Saved in the section's file.</summary>
    public void SetRegisteredGroupColor(SidebarGroupViewModel group, string? color)
    {
        if (GroupStore(group.Section).SetGroupColor(group.Id, color))
        {
            RefreshSection(group.Section);
        }
    }

    /// <summary>A click on the heading (「＞」): shows or hides the members' rows. Saved in the section's file.</summary>
    public void ToggleRegisteredGroup(SidebarGroupViewModel group)
    {
        GroupStore(group.Section).SetGroupCollapsed(group.Id, group.IsExpanded);
        RefreshSection(group.Section);
    }

    /// <summary>Where the group stands among its section's groups (-1: not listed), and how many there are.</summary>
    public (int Index, int Count) RegisteredGroupPosition(SidebarGroupViewModel group)
    {
        var groups = GroupStore(group.Section).Groups;
        int index = -1;
        for (int i = 0; i < groups.Count; i++)
        {
            if (groups[i].Id == group.Id)
            {
                index = i;
                break;
            }
        }

        return (index, groups.Count);
    }

    /// <summary>The heading's menu 「グループを上に移動」 (<paramref name="step"/> -1) / 「グループを下に移動」 (+1).</summary>
    public void StepRegisteredGroup(SidebarGroupViewModel group, int step)
    {
        var (index, count) = RegisteredGroupPosition(group);
        int to = index + step;
        if (index >= 0 && to >= 0 && to < count)
        {
            // MoveGroup counts with the group still in place: below the next one is index + 2.
            MoveRegisteredGroup(group, step < 0 ? to : to + 1);
        }
    }

    /// <summary>
    /// A heading dragged among its section's headings (or the menu): the group goes to <paramref name="insertIndex"/>
    /// of the groups (0…Count, counted with it still in place). Its members go with it.
    /// </summary>
    public void MoveRegisteredGroup(SidebarGroupViewModel group, int insertIndex)
    {
        if (GroupStore(group.Section).MoveGroup(group.Id, insertIndex))
        {
            RefreshSection(group.Section);
        }
    }

    /// <summary>A row's menu 「登録グループへ移動」: the entry goes into <paramref name="groupId"/> (null: out of its group).</summary>
    public void MoveToRegisteredGroup(RegisteredSectionKind kind, string entryId, string? groupId)
    {
        if (GroupStore(kind).SetGroup(entryId, groupId))
        {
            RefreshSection(kind);
        }
    }

    /// <summary>
    /// A row dragged to <paramref name="insertIndex"/> of its section's rows (<see cref="RegisteredRows"/> /
    /// <see cref="RegisteredPaneRows"/> / <see cref="RegisteredFileRows"/>: 0…Count, counted with the row still in
    /// place; the headings count): it goes into the group of the row above the drop (<see cref="RegisteredGrouping.Drop"/>;
    /// right below a heading: first in that group), and the new order and group are saved.
    /// </summary>
    private void MoveRegisteredEntry(RegisteredSectionKind kind, string entryId, int insertIndex, Action<IReadOnlyList<string>> reorder)
    {
        var store = GroupStore(kind);
        var entries = store.GroupedEntries;
        var rows = RegisteredGrouping.Arrange(entries, store.Groups);
        if (RegisteredGrouping.Drop(rows, entries, entryId, insertIndex) is not { } drop)
        {
            return;
        }

        store.SetGroup(entryId, drop.GroupId);
        reorder(drop.Order);
        RefreshSection(kind);
    }

    /// <summary>A 登録ペイン row dragged within its section (<see cref="MoveRegisteredEntry"/>).</summary>
    public void MoveRegisteredPane(RegisteredPaneItemViewModel row, int insertIndex) =>
        MoveRegisteredEntry(RegisteredSectionKind.Panes, row.Id, insertIndex, order => PanesStore.Reorder(order));

    private void RefreshSection(RegisteredSectionKind kind)
    {
        switch (kind)
        {
            case RegisteredSectionKind.Folders:
                RefreshRegistered();
                break;
            case RegisteredSectionKind.Files:
                RefreshRegisteredFiles();
                break;
            default:
                RefreshRegisteredPanes();
                break;
        }
    }

    /// <summary>The 登録フォルダ rows follow the store (called by <see cref="RefreshRegistered"/>, after <see cref="Registered"/>).</summary>
    private void ArrangeRegisteredRows()
    {
        var byId = Registered.GroupBy(r => r.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        ArrangeRows(RegisteredSectionKind.Folders, RegisteredRows, _folderGroups, id => byId.GetValueOrDefault(id), (row, grouped) => ((SidebarItemViewModel)row).IsGrouped = grouped);
        OnPropertyChanged(nameof(HasNoRegisteredRows));
    }

    /// <summary>The 登録ファイル rows follow the store (called by <see cref="RefreshRegisteredFiles"/>, after <see cref="RegisteredFiles"/>).</summary>
    private void ArrangeRegisteredFileRows()
    {
        var byId = RegisteredFiles.GroupBy(r => r.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        ArrangeRows(RegisteredSectionKind.Files, RegisteredFileRows, _fileGroups, id => byId.GetValueOrDefault(id), (row, grouped) => ((RegisteredFileItemViewModel)row).IsGrouped = grouped);
        OnPropertyChanged(nameof(HasNoRegisteredFileRows));
    }

    /// <summary>The 登録ペイン rows follow the store (called by <see cref="RefreshRegisteredPanes"/>, after <see cref="RegisteredPanes"/>).</summary>
    private void ArrangeRegisteredPaneRows()
    {
        var byId = RegisteredPanes.GroupBy(r => r.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        ArrangeRows(RegisteredSectionKind.Panes, RegisteredPaneRows, _paneGroups, id => byId.GetValueOrDefault(id), (row, grouped) => ((RegisteredPaneItemViewModel)row).IsGrouped = grouped);
        OnPropertyChanged(nameof(HasNoRegisteredPaneRows));
    }

    /// <summary>
    /// What the cascade of a collapsed group's heading lists (<see cref="SidebarGroupViewModel.FoldersSource"/>), in the
    /// section's order: its 登録フォルダ that can be opened (not missing, not responding), or its 登録ペイン, each listing
    /// the folders of its folder tabs (a click opens the pane group). Read from memory: no disk access.
    /// </summary>
    private IReadOnlyList<AnchorFolder> FoldersOfGroup(SidebarGroupViewModel group) =>
        AnchorRowsOf(group.Section, RegisteredGrouping.MembersOf(GroupStore(group.Section).GroupedEntries, group.Id));

    /// <summary>
    /// What the cascade of the folded 登録フォルダ or 登録ペイン header lists (<see cref="SidebarSectionViewModel.RowsSource"/>),
    /// as the section shows them: the entries in no group, then each 登録グループ (collapsed or not), listing its members
    /// (<see cref="FoldersOfGroup"/>). Read from memory: no disk access.
    /// </summary>
    private IReadOnlyList<AnchorFolder> RowsOfSection(RegisteredSectionKind kind)
    {
        var store = GroupStore(kind);
        var entries = store.GroupedEntries;
        var groups = store.Groups;
        var known = groups.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        var rows = AnchorRowsOf(kind, entries.Where(e => e.GroupId is null || !known.Contains(e.GroupId)).Select(e => e.Id).ToList()).ToList();
        foreach (var group in groups)
        {
            var members = AnchorRowsOf(kind, RegisteredGrouping.MembersOf(entries, group.Id));
            rows.Add(new AnchorFolder(group.Name, string.Empty, new AnchorFolders(group.Name, members), Color: group.Color, Kind: AnchorRowKind.Group));
        }

        return rows;
    }

    /// <summary>
    /// The cascade rows of the entries <paramref name="ids"/> of a section, in that order: the 登録フォルダ that can be opened
    /// (in their アイコンの色), or the 登録ペイン, each listing the folders of its folder tabs (a click opens the pane group).
    /// </summary>
    private IReadOnlyList<AnchorFolder> AnchorRowsOf(RegisteredSectionKind kind, IReadOnlyList<string> ids)
    {
        if (kind == RegisteredSectionKind.Folders)
        {
            return ids
                .Select(id => Registered.FirstOrDefault(r => r.Id == id))
                .OfType<SidebarItemViewModel>()
                .Where(r => !r.IsDisabled)
                .Select(r => new AnchorFolder(r.Name, r.Path, Color: r.Color))
                .ToList();
        }

        var panes = new List<AnchorFolder>();
        foreach (string id in ids)
        {
            if (PanesStore.Find(id) is not { } pane || RegisteredPanes.FirstOrDefault(r => r.Id == id) is not { } row)
            {
                continue;
            }

            var folders = PaneLayoutSettings.FolderPathsOf(pane.Layout).Select(path => new AnchorFolder(PathTools.DisplayName(path), path)).ToList();
            panes.Add(new AnchorFolder(pane.Name, string.Empty, new AnchorFolders(pane.Name, folders), () => _ = OpenRegisteredPaneAsync(row), row.Color, AnchorRowKind.Pane));
        }

        return panes;
    }

    /// <summary>
    /// Brings <paramref name="rows"/> in line with <see cref="RegisteredGrouping.Arrange"/> of the store with
    /// as few changes as possible: the rows that stay keep their elements (an open cascade is anchored to
    /// one), the headings keep their view models.
    /// </summary>
    private void ArrangeRows(
        RegisteredSectionKind kind,
        ObservableCollection<object> rows,
        Dictionary<string, SidebarGroupViewModel> headings,
        Func<string, object?> rowOf,
        Action<object, bool> setGrouped)
    {
        var store = GroupStore(kind);
        var groups = store.Groups;
        var entries = store.GroupedEntries;
        var ids = groups.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string gone in headings.Keys.Where(k => !ids.Contains(k)).ToList())
        {
            headings.Remove(gone);
        }

        foreach (var group in groups)
        {
            if (!headings.TryGetValue(group.Id, out var heading))
            {
                heading = new SidebarGroupViewModel(kind, group.Id)
                {
                    FoldersSource = kind == RegisteredSectionKind.Files ? null : FoldersOfGroup,
                };
                headings[group.Id] = heading;
            }

            heading.Name = group.Name;
            heading.IsExpanded = !group.Collapsed;
            heading.Color = group.Color;
            heading.Count = entries.Count(e => e.GroupId == group.Id);
        }

        var wanted = new List<object>();
        foreach (var row in RegisteredGrouping.Arrange(entries, groups))
        {
            if (row.IsHeader)
            {
                wanted.Add(headings[row.GroupId!]);
            }
            else if (rowOf(row.ItemId!) is { } item)
            {
                setGrouped(item, row.GroupId is not null);
                wanted.Add(item);
            }
        }

        for (int i = rows.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(rows[i]))
            {
                rows.RemoveAt(i);
            }
        }

        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < rows.Count && ReferenceEquals(rows[i], wanted[i]))
            {
                continue;
            }

            int at = rows.IndexOf(wanted[i]);
            if (at >= 0)
            {
                rows.Move(at, i);
            }
            else
            {
                rows.Insert(i, wanted[i]);
            }
        }
    }
}
