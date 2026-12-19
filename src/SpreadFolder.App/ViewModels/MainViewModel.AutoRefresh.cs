using System.Runtime.CompilerServices;
using System.Windows.Threading;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Listing;
using SpreadFolder.Core.Paths;
using SpreadFolder.Core.Stores;
using SpreadFolder.Core.Transfer;
using SpreadFolder.Shell;

namespace SpreadFolder.ViewModels;

public sealed partial class MainViewModel
{
    // ---- auto refresh ---------------------------------------------------------------------------

    /// <summary>How often the auto refresh looks whether a check is due (the interval itself is the setting).</summary>
    private static readonly TimeSpan AutoRefreshBeat = TimeSpan.FromSeconds(1);

    /// <summary>A check that takes longer is given up (the listing goes on in the cache, and is waited for before the next check).</summary>
    private static readonly TimeSpan AutoRefreshWait = TimeSpan.FromSeconds(15);

    /// <summary>A folder that fails is checked less and less often, at most this far apart (or the interval, if longer).</summary>
    private const long AutoRefreshMaxHoldMs = 300_000;

    /// <summary>A due check that keeps waiting this long is written to app.log once, with what it waits for (diagnostics).</summary>
    private const long AutoRefreshWaitLogMs = 30_000;

    /// <summary>Beats further apart than this are written to app.log (the UI thread was busy, or the timer did not run).</summary>
    private const long AutoRefreshLateBeatMs = 10_000;

    /// <summary>The last beat (<c>Environment.TickCount64</c>); 0 while the timer is stopped.</summary>
    private long _lastBeatAt;

    private DispatcherTimer? _autoRefreshTimer;

    /// <summary>The interval in milliseconds; 0 while the auto refresh is off.</summary>
    private long _autoRefreshMs;

    /// <summary><c>auto_refresh_seconds</c> in ms, also while <c>auto_refresh</c> is off: the interval of the pane that follows its last item.</summary>
    private long _followIntervalMs = 5000;

    /// <summary>The interval of <paramref name="pane"/>: the following pane is read again also with the setting off.</summary>
    private long IntervalFor(PaneViewModel pane) => ReferenceEquals(pane, _followPane) ? _followIntervalMs : _autoRefreshMs;

    /// <summary>
    /// What the auto refresh keeps per pane: the wait of its last check (one check at a time per
    /// pane: it gives up after <see cref="AutoRefreshWait"/>, which also cancels the listing), and the
    /// holds after failures. Per pane, so a folder that does not answer holds back only its own pane.
    /// </summary>
    private sealed class AutoRefreshState
    {
        public Task<FolderListing>? Flight;
        public string? FailPath;
        public int Failures;
        public long HoldUntil;
        public int Missing;
        public string? MissingPath;

        /// <summary>Since when a due check waits (<c>Environment.TickCount64</c>); 0 while it does not.</summary>
        public long WaitingSince;
        public string? WaitReason;
        public bool WaitLogged;
    }

    /// <summary>Weak: a closed pane takes its state with it.</summary>
    private readonly ConditionalWeakTable<PaneViewModel, AutoRefreshState> _autoRefresh = new();

    /// <summary>
    /// フォルダの自動更新 (settings <c>auto_refresh</c> / <c>auto_refresh_seconds</c>): a heartbeat
    /// on the UI thread checks once a second whether the shown folder is due (listed longer ago
    /// than the interval); a load, F5 or a file operation count as a listing too.
    /// </summary>
    private void ApplyAutoRefreshSetting(AppSettings settings)
    {
        _autoRefreshMs = settings.AutoRefresh ? settings.AutoRefreshSeconds * 1000L : 0;
        _followIntervalMs = settings.AutoRefreshSeconds * 1000L; // the interval is kept while auto_refresh is off
        UpdateAutoRefreshTimer();
    }

    /// <summary>The beat runs while the setting is on or a pane follows its last item (<see cref="IsFollowingLatest"/>).</summary>
    private void UpdateAutoRefreshTimer()
    {
        if (_autoRefreshTimer is null)
        {
            _autoRefreshTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = AutoRefreshBeat };
            _autoRefreshTimer.Tick += (_, _) => AutoRefreshTick();
        }

        if (_autoRefreshMs > 0 || _followPane is not null)
        {
            if (!_autoRefreshTimer.IsEnabled)
            {
                _lastBeatAt = 0; // a stopped timer is no late beat
            }

            _autoRefreshTimer.Start();
        }
        else
        {
            _autoRefreshTimer.Stop();
        }
    }

    /// <summary>
    /// 常駐モード: the window was hidden to the notification area. The state is saved (the stores
    /// write on their own threads, waited for off the UI thread) and the checks for the screen stop.
    /// </summary>
    public void OnWindowHidden(WindowPlacementSetting? window)
    {
        EndFollowLatest("window hidden");
        SaveState(window);
        _autoRefreshTimer?.Stop();
        var stores = _services.Stores;
        _ = Task.Run(stores.FlushAll);
    }

    /// <summary>
    /// 常駐モード, long hidden: the thumbnail cache and the folder listings go (a listing past its
    /// time would otherwise stay until the next one completes). The next show reads them again.
    /// </summary>
    public void ReleaseCaches()
    {
        _services.Thumbnails.Clear();
        _services.Listings.Clear();
    }

    /// <summary>
    /// 常駐モード: the hidden window is shown again. The auto refresh resumes and the shown tab is
    /// brought up to date at once (a folder: compared with a fresh listing, the cards stay where they
    /// are; a list of 最近の履歴 / よく使う項目: read again). The other tabs read again when shown.
    /// </summary>
    public async Task OnWindowShownAsync()
    {
        ApplyAutoRefreshSetting(Settings);
        var shown = VisiblePanes;
        foreach (var tab in AllTabs)
        {
            if (!shown.Contains(tab))
            {
                tab.IsStale = true;
            }
        }

        // Every pane on screen, none waiting for another.
        await Task.WhenAll(shown.Select(p => p.AutoRefreshPath is not null ? AutoRefreshPaneAsync(p, force: true) : LoadTabAsync(p)).ToList());
    }

    /// <summary>The window closes: no more checks.</summary>
    public void StopAutoRefresh()
    {
        _autoRefreshMs = 0;
        _followPane = null;
        _autoRefreshTimer?.Stop();
    }

    /// <summary>
    /// A check may run, and its result may replace the list, now: no file operation, no check of
    /// a cut, no drag of the app, and nothing on screen that a replaced list would break
    /// (<see cref="IMainView.IsAutoRefreshBlocked"/>: a name's edit box, a marquee, the cascade or a
    /// menu, a dialog, a button held, input just now, the window minimized).
    /// </summary>
    private bool CanAutoRefresh(bool force = false) => AutoRefreshBlockReason(force) is null;

    /// <summary>Why <see cref="CanAutoRefresh"/> is false (a short word for app.log), null when it is true.</summary>
    /// <param name="shownNow">The first check of a tab just shown: recent input does not hold it (<see cref="StartAutoRefreshOnShow"/>).</param>
    private string? AutoRefreshBlockReason(bool force, bool shownNow = false, bool following = false) =>
        !force && !following && _autoRefreshMs <= 0 ? "off"
        : _fileOpBusy ? "file operation"
        : _cutCheckBusy ? "cut check"
        : FileDragOut.IsDragging ? "drag-out"
        : View is not { } view ? "no window"
        : view.AutoRefreshBlockReason(ignoreInput: shownNow);

    /// <summary>
    /// A folder tab that was not read again came on screen (a switch to it, its group shown, put in a
    /// pane): it is checked at once if due, without waiting for the input to settle. Its cards are from
    /// when it was hidden (hidden tabs are not checked), and the user who scrolls or clicks on right
    /// after the switch would otherwise hold the check (<c>input</c>) until the hands rest.
    /// </summary>
    private void StartAutoRefreshOnShow(PaneViewModel pane)
    {
        if (!pane.IsStale && pane.AutoRefreshPath is not null && IsVisible(pane))
        {
            _ = AutoRefreshPaneAsync(pane, shownNow: true);
        }
    }

    /// <summary>One beat: every pane on screen is checked on its own (a pane waiting for its folder does not hold the others).</summary>
    private void AutoRefreshTick()
    {
        long now = Environment.TickCount64;
        if (_lastBeatAt > 0 && now - _lastBeatAt > AutoRefreshLateBeatMs)
        {
            AppLog.Info($"Auto refresh: beat late by {(now - _lastBeatAt) / 1000} s (UI thread busy?){ActiveNote()}");
        }

        _lastBeatAt = now;
        CheckFollowLatest();
        foreach (var pane in VisiblePanes)
        {
            _ = AutoRefreshPaneAsync(pane);
        }
    }

    /// <param name="force">Now, whatever the interval and the setting (the window was shown again).</param>
    /// <param name="shownNow">The tab just came on screen: recent input and held buttons do not hold this check.</param>
    private async Task AutoRefreshPaneAsync(PaneViewModel tab, bool force = false, bool shownNow = false)
    {
        try
        {
            var state = _autoRefresh.GetValue(tab, _ => new AutoRefreshState());
            if (state.Flight is { IsCompleted: false })
            {
                return; // the previous check still waits for its folder
            }

            if (!IsVisible(tab) || tab.AutoRefreshPath is not { } path)
            {
                EndAutoRefreshWait(state, "not shown");
                return;
            }

            long now = Environment.TickCount64;
            bool following = ReferenceEquals(tab, _followPane);
            if ((!force && now - tab.LastListedAt < IntervalFor(tab))
                || (PathTools.Comparer.Equals(path, state.FailPath) && now < state.HoldUntil))
            {
                return; // not due, or held back after failures: the next beat decides again
            }

            if (AutoRefreshBlockReason(force, shownNow, following) is { } blocked)
            {
                NoteAutoRefreshWait(state, blocked, now);
                return; // busy: the next beat decides again
            }

            int generation = tab.LoadGeneration;
            var filter = _services.Listings.Filter;
            _services.Listings.Invalidate(path); // else the 60 s cache answers

            // The only waiter: giving up cancels the listing (a hung share does not keep a check, or
            // a slot of its volume, forever; the hold below keeps the next checks apart).
            using var wait = new CancellationTokenSource(AutoRefreshWait);
            var flight = _services.Listings.GetAsync(path, wait.Token);
            state.Flight = flight;
            FolderListing fresh;
            try
            {
                fresh = await flight;
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                EndAutoRefreshWait(state, null); // it ran (and failed: HoldAutoRefresh writes that)
                state.Missing = 0;
                HoldAutoRefresh(state, path, ex is OperationCanceledException ? "timeout" : ex.GetType().Name);
                return;
            }

            if (!fresh.IsOk)
            {
                // A failed check is not left in the cache for 60 s: the next load would show its error banner.
                _services.Listings.Invalidate(path);
            }

            // Checked again after the await: the user may have moved, reloaded or started something.
            string? dropped = AutoRefreshBlockReason(force, shownNow, following)
                ?? (!IsVisible(tab) ? "hidden during check"
                : tab.LoadGeneration != generation ? "reloaded during check"
                : !PathTools.Comparer.Equals(tab.AutoRefreshPath, path) ? "moved during check"
                : _services.Listings.Filter != filter ? "filter changed during check"
                : null);
            if (dropped is not null)
            {
                NoteAutoRefreshWait(state, dropped, Environment.TickCount64); // the listing is dropped; the next beat checks again
                return;
            }

            EndAutoRefreshWait(state, null);

            switch (fresh.Status)
            {
                case ListingStatus.Ok:
                    if (state.Failures > 0 && PathTools.Comparer.Equals(path, state.FailPath))
                    {
                        AppLog.Info("Auto refresh: the folder answers again");
                    }

                    state.Failures = 0;
                    state.FailPath = null;
                    state.Missing = 0;
                    state.MissingPath = null;
                    double offset = View?.GetScrollOffset(tab) ?? 0;
                    if (tab.ApplyPolledListing(fresh, now))
                    {
                        if (following && IsFollowValid(tab))
                        {
                            JumpToLatest(tab); // 追従モード: as an End press after the refresh
                        }
                        else
                        {
                            View?.ScrollTo(tab, offset); // the items view rebuilt its rows: stay where the user was
                        }
                    }

                    RefreshOverlays([tab]); // a sync changes the marks, not the listing (ListingChanges ignores the attributes)

                    break;
                case ListingStatus.NotFound:
                    if (!PathTools.Comparer.Equals(path, state.MissingPath))
                    {
                        state.MissingPath = path;
                        state.Missing = 0;
                    }

                    // Gone twice in a row (this folder, nothing else in between): an ordinary load
                    // shows the "not found" banner (F5 or a move brings it back). A network folder
                    // only waits: an unreachable share also answers "not found".
                    if (++state.Missing >= 2 && !IsOnNetwork(path))
                    {
                        state.Missing = 0;
                        state.MissingPath = null;
                        await LoadTabAsync(tab); // the banner, unless the folder was renamed or moved: then the tab follows it
                    }
                    else
                    {
                        HoldAutoRefresh(state, path, fresh.Status.ToString());
                    }

                    break;
                default:
                    state.Missing = 0;
                    HoldAutoRefresh(state, path, fresh.Status.ToString()); // the cards stay; no banner for a hiccup
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Auto refresh failed", ex);
        }
    }

    /// <summary>
    /// Diagnostics: a due check could not run (or its result was dropped). The first wait of
    /// <see cref="AutoRefreshWaitLogMs"/> or more is written once, with its reason and whether
    /// the window was active; <see cref="EndAutoRefreshWait"/> writes how long it took in the end.
    /// </summary>
    private void NoteAutoRefreshWait(AutoRefreshState state, string reason, long now)
    {
        if (state.WaitingSince == 0)
        {
            state.WaitingSince = now;
        }

        state.WaitReason = reason;
        if (!state.WaitLogged && now - state.WaitingSince >= AutoRefreshWaitLogMs)
        {
            state.WaitLogged = true;
            AppLog.Info($"Auto refresh: waiting {(now - state.WaitingSince) / 1000} s ({reason}){ActiveNote()}"); // no path in the log
        }
    }

    /// <param name="outcome">Null: the check ran; else why the wait ended without one.</param>
    private void EndAutoRefreshWait(AutoRefreshState state, string? outcome)
    {
        if (state.WaitingSince == 0)
        {
            return;
        }

        if (state.WaitLogged)
        {
            long waited = (Environment.TickCount64 - state.WaitingSince) / 1000;
            AppLog.Info($"Auto refresh: {(outcome is null ? "ran" : $"stopped waiting ({outcome})")} after {waited} s (last wait: {state.WaitReason}){ActiveNote()}");
        }

        state.WaitingSince = 0;
        state.WaitReason = null;
        state.WaitLogged = false;
    }

    private string ActiveNote() => View is { } view ? (view.IsWindowActive ? "; window active" : "; window inactive") : "";

    /// <summary>A UNC path or a path on a network drive (the drive type is read from the root only: no network I/O).</summary>
    private static bool IsOnNetwork(string path)
    {
        if (TransferRules.IsNetworkPath(path))
        {
            return true;
        }

        try
        {
            return Path.GetPathRoot(path) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// The shown items of <paramref name="panes"/> read their shell icon overlays (cloud sync marks)
    /// again: the items not shown do nothing (<see cref="CardViewModel.RefreshOverlay"/>).
    /// </summary>
    private static void RefreshOverlays(IEnumerable<PaneViewModel> panes)
    {
        foreach (var pane in panes)
        {
            foreach (var card in pane.Cards)
            {
                card.RefreshOverlay();
            }
        }
    }

    /// <summary>A check of <paramref name="path"/> failed: the next one waits longer (doubling, see <see cref="AutoRefreshMaxHoldMs"/>).</summary>
    private void HoldAutoRefresh(AutoRefreshState state, string path, string reason)
    {
        if (!PathTools.Comparer.Equals(path, state.FailPath))
        {
            state.FailPath = path;
            state.Failures = 0;
        }

        if (++state.Failures == 1)
        {
            AppLog.Info($"Auto refresh: the folder did not answer ({reason}); checking less often"); // no path in the log
        }

        long interval = Math.Max(_autoRefreshMs > 0 ? _autoRefreshMs : _followIntervalMs, 1000);
        long hold = Math.Min(interval << Math.Min(state.Failures, 10), Math.Max(interval, AutoRefreshMaxHoldMs));
        state.HoldUntil = Environment.TickCount64 + hold;
    }
}
