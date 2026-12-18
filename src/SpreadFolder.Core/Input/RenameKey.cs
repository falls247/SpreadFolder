namespace SpreadFolder.Core.Input;

/// <summary>What F2 renames (Issue #20).</summary>
public enum RenameKeyTarget
{
    /// <summary>Nothing: no item selected and the pane group on screen is no 登録ペイン.</summary>
    None,

    /// <summary>The selected items of the list (one, or several as "name (1)", "name (2)"…).</summary>
    Items,

    /// <summary>The 登録ペイン the pane group on screen came from (its sidebar row is highlighted).</summary>
    RegisteredPane,
}

/// <summary>
/// The choice of F2: the selection of the list comes first (the rename of files and folders, as in
/// Explorer); with nothing selected, a pane group opened from a 登録ペイン (the group that is
/// "selected": its row in the sidebar is highlighted) has its name changed instead.
/// </summary>
public static class RenameKey
{
    public static RenameKeyTarget Decide(int selectedItems, bool shownGroupIsRegistered) =>
        selectedItems > 0 ? RenameKeyTarget.Items
        : shownGroupIsRegistered ? RenameKeyTarget.RegisteredPane
        : RenameKeyTarget.None;
}
