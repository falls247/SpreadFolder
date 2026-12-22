using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Layout;
using SpreadFolder.Core.Paths;
using SpreadFolder.Shell;
using SpreadFolder.ViewModels;

namespace SpreadFolder.Views;

// ---- drags onto the panes: a tab from the strip (onto a pane, or onto a layout of the snap bar), a
// folder onto an empty pane, and a 登録フォルダ row onto any pane -------------------------------------------

public partial class MainWindow
{
    /// <summary>The pane view marked as where the drag would go (null: none).</summary>
    private PaneView? _tabDropView;

    /// <summary>
    /// The zones of the snap bar's layouts (<see cref="PanePresets.Available"/> for the pane limit), built when it is
    /// first shown and again after the limit changed (<see cref="ResetSnapBar"/>).
    /// </summary>
    private readonly List<(int Preset, int Zone, Border View)> _snapZones = [];

    /// <summary>The zone of the snap bar under the dragged tab (null: none).</summary>
    private (int Preset, int Zone)? _snapTarget;

    /// <summary>How far down into the panes a dragged tab brings up the snap bar (DIP; above the panes too: the toolbar).</summary>
    private const double SnapTriggerHeight = 40;

    /// <summary>How far outside the snap bar the pointer may go before it closes (DIP).</summary>
    private const double SnapKeepMargin = 24;

    private const double SnapPictureWidth = 72;
    private const double SnapPictureHeight = 46;
    private const double SnapZoneGap = 3;

    /// <summary>
    /// The tab strip's drag is over the panes (<paramref name="screen"/>; null: it left them). At the top
    /// of the panes the snap bar comes down (as Windows 11's snap layouts) and the zone under the pointer
    /// is marked; elsewhere the pane of the group on screen under the pointer is marked, unless it is the
    /// dragged tab's own. True when there is something to drop on.
    /// </summary>
    private bool OnTabDraggedOverPanes(TabLayoutViewModel tab, Point? screen)
    {
        // Over 登録フォルダ: released there, the tab's folder is registered (the line shows where it goes).
        if (screen is { } overSidebar && RegistersTab(tab) && Sidebar.IsOverRegisteredArea(overSidebar))
        {
            HidePagesForDrag(false);
            MarkDropView(null);
            ShowSnapBar(false);
            Sidebar.ShowRegisterDropTargetAt(overSidebar, out _);
            return true;
        }

        Sidebar.HideRegisterDropTargets();

        // A browser tab over ブックマーク: released there, its page is bookmarked (a line between the rows shows where).
        if (screen is { } overMarks && BookmarksTab(tab) && Sidebar.IsOverBookmarksArea(overMarks))
        {
            HidePagesForDrag(false);
            MarkDropView(null);
            ShowSnapBar(false);
            Sidebar.ShowBookmarksDropTargetAt(overMarks, out _, out _);
            return true;
        }

        Sidebar.HideBookmarksDropTargets();

        // Elsewhere on the overlay sidebar: the panes under it are not seen, so none of them takes the tab.
        if (screen is { } overOverlay && _sidebarOverlay && IsOverOverlay(PointFromScreen(overOverlay)))
        {
            MarkDropView(null);
            ShowSnapBar(false);
            return false;
        }

        // Over the panes the pages on screen are hidden: WPF cannot draw the snap bar, the marks or the dragged
        // picture over a WebView2 (a window of its own). A browser tab is dragged as any other.
        HidePagesForDrag(screen is { } here && (SnapWanted(here) || IsInPaneArea(here)));

        if (screen is { } at && SnapWanted(at))
        {
            MarkDropView(null);
            ShowSnapBar(true);
            SetSnapTarget(SnapZoneAt(at));
            return _snapTarget is not null;
        }

        ShowSnapBar(false);
        var view = screen is { } point && (_vm.IsSplit || _vm.IsBlankPane) ? PaneViewAtScreen(point) : null;
        if (view?.Pane is not { } pane || ReferenceEquals(pane, tab.ActivePane))
        {
            view = null;
        }

        MarkDropView(view);
        return view is not null;
    }

    /// <summary>
    /// The dragged tab was released over the panes: a zone of the snap bar lays the panes out with the
    /// tab there (MainViewModel.PlaceInPresetAsync); a pane under the pointer takes it (PutInPaneAsync).
    /// </summary>
    private bool OnTabDroppedOnPanes(TabLayoutViewModel tab, Point screen)
    {
        if (RegistersTab(tab) && Sidebar.IsOverRegisteredArea(screen) && tab.ActivePane.CurrentFolderPath is { } folder)
        {
            Sidebar.ShowRegisterDropTargetAt(screen, out int? at);
            OnTabDraggedOverPanes(tab, null);
            _ = _vm.RegisterDroppedAsync([folder], at);
            return false; // no pane took the tab: the strip's moves stand (CommitTabMove)
        }

        if (BookmarksTab(tab) && Sidebar.IsOverBookmarksArea(screen))
        {
            Sidebar.ShowBookmarksDropTargetAt(screen, out string? markTarget, out var markZone);
            Sidebar.HideBookmarksDropTargets();
            OnTabDraggedOverPanes(tab, null);
            _vm.BookmarkDroppedTab(tab.ActivePane, markTarget, markZone);
            return false; // the tab stays where the strip's moves put it (CommitTabMove)
        }

        bool target = OnTabDraggedOverPanes(tab, screen);
        var pane = _tabDropView?.Pane;
        var snap = _snapTarget;
        OnTabDraggedOverPanes(tab, null);
        if (!target)
        {
            return false;
        }

        _cascade.CloseAll();
        if (snap is { } zone)
        {
            _ = _vm.PlaceInPresetAsync(tab, zone.Preset, zone.Zone);
            return true;
        }

        if (pane is null)
        {
            return false;
        }

        _ = _vm.PutInPaneAsync(tab, pane);
        return true;
    }

    /// <summary>
    /// The tab shows a folder of the file system that can be registered (not a browser tab, a fixed tab's top level,
    /// ネットワーク / a computer's list or ごみ箱): a drag of it onto 登録フォルダ registers that folder.
    /// </summary>
    private static bool RegistersTab(TabLayoutViewModel tab) =>
        !tab.IsBrowserTab && tab.ActivePane.CurrentFolderPath is { } path
        && !NetworkPaths.IsVirtual(path) && !RecycleBinPaths.IsInBin(path);

    /// <summary>A browser tab with a page (not a blank one): a drag of it onto ブックマーク bookmarks that page.</summary>
    private static bool BookmarksTab(TabLayoutViewModel tab) =>
        tab.IsBrowserTab && !string.IsNullOrEmpty(tab.ActivePane.Url);

    private void MarkDropView(PaneView? view)
    {
        if (ReferenceEquals(view, _tabDropView))
        {
            return;
        }

        if (_tabDropView is not null)
        {
            _tabDropView.IsTabDropTarget = false;
        }

        _tabDropView = view;
        if (view is not null)
        {
            view.IsTabDropTarget = true;
        }
    }

    /// <summary>A point of the screen is over the items area (the panes, or a page alone).</summary>
    private bool IsInPaneArea(Point screen)
    {
        if (!PaneArea.IsVisible || PresentationSource.FromVisual(PaneArea) is null)
        {
            return false;
        }

        Point p = PaneArea.PointFromScreen(screen);
        return p.X >= 0 && p.Y >= 0 && p.X <= PaneArea.ActualWidth && p.Y <= PaneArea.ActualHeight;
    }

    /// <summary>The pane view under a point of the screen (not a splitter), or null.</summary>
    private PaneView? PaneViewAtScreen(Point screen)
    {
        if (!PaneArea.IsVisible || PresentationSource.FromVisual(PaneArea) is null)
        {
            return null;
        }

        Point p = PaneArea.PointFromScreen(screen);
        if (p.X < 0 || p.Y < 0 || p.X > PaneArea.ActualWidth || p.Y > PaneArea.ActualHeight)
        {
            return null;
        }

        return PaneArea.InputHitTest(p) is DependencyObject hit ? PaneViewOf(hit) : null;
    }

    // ---- the snap bar ----

    /// <summary>The dragged tab is at the top of the panes (or above them, below the strip), or still around the snap bar.</summary>
    private bool SnapWanted(Point screen)
    {
        if (!PaneArea.IsVisible || PresentationSource.FromVisual(PaneArea) is null)
        {
            return false;
        }

        if (SnapBar.Visibility == Visibility.Visible && PresentationSource.FromVisual(SnapBar) is not null)
        {
            Point b = SnapBar.PointFromScreen(screen);
            if (b.X >= -SnapKeepMargin && b.X <= SnapBar.ActualWidth + SnapKeepMargin
                && b.Y <= SnapBar.ActualHeight + SnapKeepMargin)
            {
                return true;
            }
        }

        Point p = PaneArea.PointFromScreen(screen);
        return p.X >= 0 && p.X <= PaneArea.ActualWidth && p.Y < SnapTriggerHeight;
    }

    private void ShowSnapBar(bool show)
    {
        if (show && _snapZones.Count == 0)
        {
            BuildSnapBar();
        }

        if (!show)
        {
            SetSnapTarget(null);
        }

        SnapBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// One small picture per layout of <see cref="PanePresets"/> that the pane limit allows (設定 max_panes: no
    /// more zones than it), its zones as boxes. The zones keep the preset's own number.
    /// </summary>
    private void BuildSnapBar()
    {
        bool first = true;
        foreach (int preset in PanePresets.Available(_vm.PaneLimit))
        {
            var picture = new Canvas
            {
                Width = SnapPictureWidth,
                Height = SnapPictureHeight,
                Margin = new Thickness(first ? 0 : 10, 0, 0, 0),
            };
            first = false;
            var zones = PanePresets.ZonesOf(preset);
            for (int zone = 0; zone < zones.Count; zone++)
            {
                var (x, y, width, height) = zones[zone];
                var box = new Border
                {
                    Width = Math.Max(1, width * SnapPictureWidth - SnapZoneGap),
                    Height = Math.Max(1, height * SnapPictureHeight - SnapZoneGap),
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(1),
                };
                box.SetResourceReference(Border.BackgroundProperty, "Brush.Surface3");
                box.SetResourceReference(Border.BorderBrushProperty, "Brush.BorderStrong");
                Canvas.SetLeft(box, x * SnapPictureWidth + SnapZoneGap / 2);
                Canvas.SetTop(box, y * SnapPictureHeight + SnapZoneGap / 2);
                picture.Children.Add(box);
                _snapZones.Add((preset, zone, box));
            }

            SnapLayouts.Children.Add(picture);
        }
    }

    /// <summary>The pane limit changed (MainViewModel.PaneLimitChanged): the snap bar is drawn again when next shown.</summary>
    private void ResetSnapBar()
    {
        SetSnapTarget(null);
        _snapZones.Clear();
        SnapLayouts.Children.Clear();
    }

    /// <summary>The zone under a point of the screen (the gaps between zones count as theirs), or null.</summary>
    private (int Preset, int Zone)? SnapZoneAt(Point screen)
    {
        foreach (var (preset, zone, box) in _snapZones)
        {
            if (PresentationSource.FromVisual(box) is null)
            {
                return null;
            }

            Point p = box.PointFromScreen(screen);
            double slack = SnapZoneGap / 2 + 0.5;
            if (p.X >= -slack && p.Y >= -slack && p.X <= box.ActualWidth + slack && p.Y <= box.ActualHeight + slack)
            {
                return (preset, zone);
            }
        }

        return null;
    }

    private void SetSnapTarget((int Preset, int Zone)? target)
    {
        if (target == _snapTarget)
        {
            return;
        }

        foreach (var (preset, zone, box) in _snapZones)
        {
            bool on = target is { } t && t.Preset == preset && t.Zone == zone;
            box.SetResourceReference(Border.BackgroundProperty, on ? "Brush.Accent" : "Brush.Surface3");
        }

        _snapTarget = target;
    }

    // ---- a folder dropped on an empty pane, a 登録フォルダ row dropped on any pane ----

    /// <summary>How long the check for a folder among a drag's items may take, all the items together.</summary>
    private const int EmptyPaneProbeMs = 2000;

    /// <summary>
    /// The check for a folder among the drag's items (a drag lists the same items on every DragOver):
    /// it runs off the UI thread (<see cref="FindFirstFolderAsync"/>).
    /// </summary>
    private (IReadOnlyList<string> Sources, Task<FolderProbe> Probe)? _emptyPaneFolder;

    /// <summary>
    /// The answer of <see cref="FindFirstFolderAsync"/>: the first folder, or none. <c>Unsure</c>: the time ran
    /// out before a folder was found. The empty pane then refuses the drop rather than let it fall through to
    /// the drop that registers (a folder on a slow share would be registered instead of opened).
    /// </summary>
    private readonly record struct FolderProbe(string? Folder, bool Unsure);

    /// <summary>
    /// Where a drag would open a folder in a pane (<see cref="EmptyPaneDropOf"/>): the pane (its view; null for a page
    /// alone, which has none), the check that finds the folder, the effect to answer, and whether the pane's tab is
    /// replaced (a 登録フォルダ row over a pane that shows a tab) rather than an empty pane filled. <c>Page</c>: a ブックマーク
    /// row's drag, which opens its page instead (the probe is then not used).
    /// </summary>
    private readonly record struct PaneFolderDrop(PaneView? View, PaneViewModel Pane, Task<FolderProbe> Probe, DragDropEffects Effect,
        (string Name, string Url)? Page = null);

    /// <summary>
    /// A drag over an empty pane that carries a folder (a folder card or row of another pane, a 登録フォルダ,
    /// a folder from Explorer): the pane, the check that finds the folder (the first of the items; it may
    /// still run), and the effect to answer (Link, else Copy: never Move, which would let another app
    /// delete what it dragged). A 登録フォルダ row's drag (<see cref="OutgoingDrag.RegisteredFolder"/>) is taken
    /// over any pane on screen too (a page alone included: its page is hidden for the drag), unless the pane shows
    /// that folder already. Null otherwise, and once the check is sure there is no folder.
    /// </summary>
    private PaneFolderDrop? EmptyPaneDropOf(DragEventArgs e)
    {
        var effect = (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link
            : (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy
            : DragDropEffects.None;
        if (effect == DragDropEffects.None)
        {
            return null;
        }

        var view = PaneViewOf(e.OriginalSource as DependencyObject);
        if (FileDragOut.Current is { Bookmark: { } page })
        {
            var target = view?.Pane ?? (IsOverPageAlone(e) ? _vm.ActivePane : null);
            return target is not null && _vm.CanOpenPageInPane(target, page.Url)
                ? new PaneFolderDrop(view, target, Task.FromResult(new FolderProbe(null, Unsure: false)), effect, page)
                : null;
        }

        if (FileDragOut.Current is { RegisteredFolder: { } registered })
        {
            var target = view?.Pane ?? (IsOverPageAlone(e) ? _vm.ActivePane : null);
            return target is not null && _vm.CanOpenInPane(target, registered)
                ? new PaneFolderDrop(view, target, Task.FromResult(new FolderProbe(registered, Unsure: false)), effect)
                : null;
        }

        if (view is not { Pane: { } pane } || !_vm.IsEmptyPane(pane))
        {
            return null;
        }

        IReadOnlyList<string>? sources = FileDragOut.Current is { } own ? own.Paths : ExternalPaths(e.Data);
        if (FolderProbeOf(sources) is not { } probe || (AnswerOf(probe) is { Folder: null, Unsure: false }))
        {
            return null;
        }

        return new PaneFolderDrop(view, pane, probe, effect);
    }

    /// <summary>The drag is over the items area while a browser tab's page fills it alone (no pane view under it).</summary>
    private bool IsOverPageAlone(DragEventArgs e)
    {
        if (!_vm.IsBrowserShown || _vm.IsSplit || !PaneArea.IsVisible)
        {
            return false;
        }

        Point p = e.GetPosition(PaneArea);
        return p.X >= 0 && p.Y >= 0 && p.X <= PaneArea.ActualWidth && p.Y <= PaneArea.ActualHeight;
    }

    /// <summary>What a drop of <paramref name="folder"/> on <paramref name="pane"/> would do, for the hint by the pointer.</summary>
    private string OpenInPaneHint(PaneViewModel pane, string folder) => OpenInPaneHintOf(pane, PathTools.DisplayName(folder));

    private string OpenInPaneHintOf(PaneViewModel pane, string name)
    {
        return _vm.IsEmptyPane(pane) ? $"「{name}」をこのペインで開く"
            : _vm.IsSplit ? $"「{name}」でこのペインを置き換える"
            : $"「{name}」を新しいタブで開く";
    }

    /// <summary>The answer once the check is done; null while it runs (a faulted check counts as no folder).</summary>
    private static FolderProbe? AnswerOf(Task<FolderProbe> probe) =>
        probe.IsCompletedSuccessfully ? probe.Result
        : probe.IsCompleted ? new FolderProbe(null, Unsure: false)
        : null;

    private Task<FolderProbe>? FolderProbeOf(IReadOnlyList<string>? sources)
    {
        if (sources is not { Count: > 0 })
        {
            return null;
        }

        if (_emptyPaneFolder is { } known && ReferenceEquals(known.Sources, sources))
        {
            return known.Probe;
        }

        var probe = FindFirstFolderAsync(sources);
        _emptyPaneFolder = (sources, probe);
        return probe;
    }

    /// <summary>
    /// The first folder of a drag's items, looked for off the UI thread (<see cref="SourceProbe.FirstFolderAsync"/>):
    /// a share that does not answer must not hold the window and the app the drag comes from. All the items,
    /// for <see cref="EmptyPaneProbeMs"/> at most. Never faults.
    /// </summary>
    private static async Task<FolderProbe> FindFirstFolderAsync(IReadOnlyList<string> sources)
    {
        var (folder, unsure) = await SourceProbe.FirstFolderAsync(sources, TimeSpan.FromMilliseconds(EmptyPaneProbeMs)).ConfigureAwait(false);
        return new FolderProbe(folder, unsure);
    }

    /// <summary>
    /// DragOver on an empty pane with a folder (or while the check for one still runs), or of a 登録フォルダ row on
    /// any pane (<see cref="EmptyPaneDropOf"/>): marks the pane. False when the drag is something else.
    /// </summary>
    private bool DragOverEmptyPane(DragEventArgs e)
    {
        if (EmptyPaneDropOf(e) is not { } open)
        {
            MarkDropView(null);
            return false;
        }

        SetDropMark(null);
        e.Handled = true;
        if (open.Page is { } page)
        {
            MarkDropView(open.View);
            e.Effects = open.Effect;
            ShowDropHint(OpenInPaneHintOf(open.Pane, page.Name));
            return true;
        }

        if (AnswerOf(open.Probe) is { Folder: null })
        {
            MarkDropView(null); // the time ran out: no drop here (OLE then sends no Drop)
            e.Effects = DragDropEffects.None;
            ShowDropHint("フォルダを確かめられませんでした");
            return true;
        }

        MarkDropView(open.View);
        e.Effects = open.Effect;
        ShowDropHint(AnswerOf(open.Probe) is { Folder: { } folder }
            ? OpenInPaneHint(open.Pane, folder)
            : "フォルダを確かめています…");
        return true;
    }

    /// <summary>
    /// Drop on an empty pane with a folder: it opens there once the drag is over (and the check is
    /// done: a drop while it runs is taken too, and opens nothing if no folder is found; a check whose
    /// time ran out takes the drop and opens nothing). A 登録フォルダ row on any other pane: its folder
    /// replaces the pane's tab (MainViewModel.OpenInPaneAsync). False when the drop is something else.
    /// </summary>
    private bool DropOnEmptyPane(DragEventArgs e)
    {
        var open = EmptyPaneDropOf(e);
        MarkDropView(null);
        _emptyPaneFolder = null;
        if (open is not { Pane: var pane } found)
        {
            return false;
        }

        HideDropHint();
        _externalDrop = null;
        e.Effects = found.Page is null && AnswerOf(found.Probe) is { Folder: null } ? DragDropEffects.None : found.Effect;
        e.Handled = true;
        if (FileDragOut.Current is { } own)
        {
            own.OpenedInPane = true; // nothing to move or watch afterwards
        }

        if (found.Page is { Url: var url })
        {
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _ = _vm.OpenPageInPaneAsync(pane, url));
            return true;
        }

        var probe = found.Probe;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _ = OpenWhenFoundAsync(pane, probe));
        return true;
    }

    private async Task OpenWhenFoundAsync(PaneViewModel pane, Task<FolderProbe> probe)
    {
        var answer = await probe;
        if (answer.Folder is { } folder)
        {
            await _vm.OpenInPaneAsync(pane, folder);
            return;
        }

        AppLog.Info($"Empty pane drop: {(answer.Unsure ? "the items did not answer in time" : "no folder among the items")}.");
        _vm.Message.Info(answer.Unsure ? "フォルダを確かめられなかったため、ペインで開きませんでした。" : "ドラッグした項目にフォルダがないため、ペインで開きませんでした。");
    }
}
