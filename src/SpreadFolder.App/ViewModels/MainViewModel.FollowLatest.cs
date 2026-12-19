using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Paths;
using SpreadFolder.Core.Selection;

namespace SpreadFolder.ViewModels;

public sealed partial class MainViewModel
{
    // ---- following the newest item (Shift + F5) -----------------------------------------------
    // Not the following of renamed folders (MainViewModel.Follow.cs): here the cursor stays on the
    // last item of the shown order while files keep appearing, as an End press after every refresh.

    /// <summary>The pane that follows its last item, null when none does. Always the active pane.</summary>
    private PaneViewModel? _followPane;

    /// <summary>The folder <see cref="_followPane"/> showed when the mode began: a move ends the mode.</summary>
    private string? _followPath;

    /// <summary><see cref="PaneViewModel.LoadGeneration"/> of <see cref="_followPane"/> when the mode began: a reload (F5, a move) ends it.</summary>
    private int _followGeneration;

    /// <summary>
    /// 追従モード: the active pane is read again every <c>auto_refresh_seconds</c> (also with
    /// <c>auto_refresh</c> off) and its cursor goes to the last item after each change. Any key, wheel
    /// or button press of the user ends it (<c>MainWindow</c>); so does a move, a reload, another pane.
    /// </summary>
    public bool IsFollowingLatest => _followPane is not null;

    /// <summary>Shift + F5, or the refresh button dragged downward: the active pane follows its last item.</summary>
    public void BeginFollowLatest()
    {
        var pane = ActivePane;
        if (!HasTab || pane.IsLoading || pane.AutoRefreshPath is not { } path)
        {
            Message.Info("最新の項目を追えるのは、フォルダの中を表示しているときだけです。");
            return;
        }

        _followPane = pane;
        _followPath = path;
        _followGeneration = pane.LoadGeneration;
        OnPropertyChanged(nameof(IsFollowingLatest));
        UpdateAutoRefreshTimer();
        Message.Info("最新の項目を追っています（何か操作すると終わります）。");
        JumpToLatest(pane);
        _ = AutoRefreshPaneAsync(pane, force: true);
    }

    /// <summary>The mode ends (an input of the user, a move, another pane, the window hidden). Nothing when it is not on.</summary>
    public void EndFollowLatest(string reason)
    {
        if (_followPane is null)
        {
            return;
        }

        _followPane = null;
        _followPath = null;
        OnPropertyChanged(nameof(IsFollowingLatest));
        UpdateAutoRefreshTimer();
        AppLog.Info($"Follow latest: ended ({reason})");
        Message.Info("最新の項目の追従を終えました。");
    }

    /// <summary>
    /// <paramref name="pane"/> follows its last item and still shows what it showed when the mode
    /// began, as the active pane on screen. A mode whose pane no longer does ends here.
    /// </summary>
    private bool IsFollowValid(PaneViewModel pane)
    {
        if (!ReferenceEquals(_followPane, pane))
        {
            return false;
        }

        string? reason = !ReferenceEquals(pane, ActivePane) ? "another pane"
            : !IsVisible(pane) ? "hidden"
            : pane.LoadGeneration != _followGeneration ? "reloaded"
            : !PathTools.Comparer.Equals(pane.AutoRefreshPath, _followPath) ? "moved"
            : null;
        if (reason is null)
        {
            return true;
        }

        EndFollowLatest(reason);
        return false;
    }

    /// <summary>Each beat: a mode whose pane moved, reloaded or lost the focus ends even without a check.</summary>
    private void CheckFollowLatest()
    {
        if (_followPane is { } pane)
        {
            IsFollowValid(pane);
        }
    }

    /// <summary>As the End key: the cursor goes to the last shown item and selects it, scrolled into view.</summary>
    private void JumpToLatest(PaneViewModel pane)
    {
        if (!ReferenceEquals(pane, ActivePane)
            || MoveCursor(NavKey.End, columns: 1, pageRows: 1, select: true, extend: false) is not { } card)
        {
            return;
        }

        View?.RevealItem(pane, card);
    }
}
