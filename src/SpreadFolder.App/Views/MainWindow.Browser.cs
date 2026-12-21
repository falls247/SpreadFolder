using System.Windows;
using System.Windows.Input;
using SpreadFolder.Core.Layout;
using SpreadFolder.Core.Stores;
using SpreadFolder.ViewModels;
using Microsoft.Web.WebView2.Core;

namespace SpreadFolder.Views;

/// <summary>
/// The browser tabs' pages (<see cref="BrowserView"/>, one per browser tab). Each view is a child of <c>PaneArea</c>
/// from its first showing until its tab closes, collapsed while it is not on screen; it never moves to another parent
/// (the WebView2 is a window of its own, which a new parent would make again, reloading the page). Shown alone, a
/// browser tab's page fills <c>PaneArea</c> instead of a screen of pane views (<see cref="ShowBrowserScreen"/>). In a
/// pane group the pane has a pane view like any other, and the page is laid over its <see cref="PaneView.BrowserArea"/>
/// (<see cref="PlaceBrowsers"/>), following it while the splitters or the window move (<c>PaneArea.LayoutUpdated</c>).
/// WPF cannot draw over a page: while a drag is over the panes the pages on screen are hidden (<see cref="HidePagesForDrag"/>),
/// so that the snap bar, the drop marks and the dragged picture show (in a group, the pane view's box under a page shows its title).
/// While the overlay sidebar is out the pages stay live, with its place cut out of their windows (<see cref="CutPagesForOverlay"/>):
/// hiding them (as for a drag) left only the background there, near black in the dark theme.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<PaneViewModel, BrowserView> _browsers = [];

    /// <summary>The pages on screen, by the pane view each is laid over (null: alone, filling <c>PaneArea</c>).</summary>
    private readonly Dictionary<BrowserView, PaneView?> _shownBrowsers = [];

    /// <summary>The pages on screen are hidden for a drag over the panes (<see cref="HidePagesForDrag"/>).</summary>
    private bool _pagesHiddenForDrag;

    /// <summary>The pages on screen leave the overlay sidebar's place to it (<see cref="HidePagesForDrag"/>, <see cref="CutPagesForOverlay"/>).</summary>
    private bool _pagesCutForOverlay;

    /// <summary><c>PaneArea.LayoutUpdated</c> keeps the group's pages over their panes (only while one is on screen in a group).</summary>
    private bool _followingPanes;

    /// <summary>The one WebView2 environment, made with the first page (<see cref="BrowserView.CreateEnvironmentAsync"/>).</summary>
    private Task<CoreWebView2Environment>? _browserEnvironment;

    /// <summary>The keyboard focus is in the active pane's page: the list's keys stay out of it.</summary>
    private bool IsBrowserFocused => _browsers.TryGetValue(_vm.ActivePane, out var page) && _shownBrowsers.ContainsKey(page) && page.HasFocusInside;

    /// <summary>
    /// The start of <see cref="BuildPanes"/>: a browser tab alone in <paramref name="layout"/> is shown in its page (the
    /// screen on screen is kept, as for any other tab) and true is returned; anything else returns false (the pages of a
    /// group are placed after its screen is built: <see cref="PlaceBrowsers"/>).
    /// </summary>
    private bool ShowBrowserScreen(PaneLayout<PaneViewModel> layout)
    {
        if (layout.Panes is not [{ IsBrowserTab: true } pane])
        {
            return false;
        }

        HideScreen(); // the folder screen left comes back as it was (_keptScreens)
        ShowPages([(BrowserOf(pane), null)]);
        TrimKeptScreens();
        return true;
    }

    /// <summary>The end of <see cref="BuildPanes"/> for a screen of pane views: each browser tab's pane of it gets its page laid over it; the other pages go.</summary>
    private void PlaceBrowsers() =>
        ShowPages(_shownViews.Where(kv => kv.Key.IsBrowserTab).Select(kv => (BrowserOf(kv.Key), (PaneView?)kv.Value)).ToList());

    /// <summary>Shows exactly <paramref name="pages"/> (each over its pane view, or alone), hiding any other page on screen.</summary>
    private void ShowPages(IReadOnlyList<(BrowserView Page, PaneView? Over)> pages)
    {
        foreach (var gone in _shownBrowsers.Keys.Where(p => !pages.Any(w => ReferenceEquals(w.Page, p))).ToList())
        {
            HidePage(gone);
        }

        foreach (var (page, over) in pages)
        {
            _shownBrowsers[page] = over;
            if (over is null)
            {
                // alone: the whole items area, as before groups could hold pages
                page.ClearValue(HorizontalAlignmentProperty);
                page.ClearValue(VerticalAlignmentProperty);
                page.ClearValue(MarginProperty);
                page.ClearValue(WidthProperty);
                page.ClearValue(HeightProperty);
            }
            else
            {
                page.HorizontalAlignment = HorizontalAlignment.Left;
                page.VerticalAlignment = VerticalAlignment.Top;
            }

            ApplyPageLook(page);
        }

        bool follow = _shownBrowsers.Values.Any(v => v is not null);
        if (follow != _followingPanes)
        {
            _followingPanes = follow;
            if (follow)
            {
                PaneArea.LayoutUpdated += OnPaneAreaLayoutUpdated;
            }
            else
            {
                PaneArea.LayoutUpdated -= OnPaneAreaLayoutUpdated;
            }
        }

        LayOutPages();
    }

    private void OnPaneAreaLayoutUpdated(object? sender, EventArgs e)
    {
        LayOutPages();
        CutPagesForOverlay();
    }

    /// <summary>Each page of the group on screen takes the place and size of its pane view's <see cref="PaneView.BrowserArea"/> (set only when they changed).</summary>
    private void LayOutPages()
    {
        foreach (var (page, over) in _shownBrowsers)
        {
            if (over?.BrowserArea is not { } area || !area.IsVisible || !PaneArea.IsAncestorOf(area))
            {
                continue;
            }

            var box = area.TransformToAncestor(PaneArea).TransformBounds(new Rect(area.RenderSize));
            var margin = new Thickness(Math.Round(box.X), Math.Round(box.Y), 0, 0);
            double width = Math.Max(0, Math.Round(box.Width));
            double height = Math.Max(0, Math.Round(box.Height));
            if (page.Margin != margin)
            {
                page.Margin = margin;
            }

            if (page.Width != width)
            {
                page.Width = width;
            }

            if (page.Height != height)
            {
                page.Height = height;
            }
        }
    }

    /// <summary>
    /// A drag is over the panes (a tab of the strip, a 登録フォルダ row): the pages on screen are hidden, so that what
    /// WPF draws over the panes shows (the snap bar, the drop marks, the dragged picture) and the drop reaches the pane
    /// (a page would take a dropped folder and navigate to it); false shows them again. The overlay sidebar (#24) is
    /// recomputed here too: while it is out its place is cut out of the pages (a drag meanwhile still hides them).
    /// </summary>
    private void HidePagesForDrag(bool hide)
    {
        hide |= _vm.IsPaneAdjusting; // ペイン調整モード draws over every pane until it ends (a drag that ends meanwhile does not show them)
        bool cut = _sidebarOverlay; // the overlay sidebar lies over the panes
        if (_pagesHiddenForDrag == hide && _pagesCutForOverlay == cut)
        {
            return;
        }

        _pagesHiddenForDrag = hide;
        _pagesCutForOverlay = cut;
        foreach (var page in _shownBrowsers.Keys)
        {
            ApplyPageLook(page);
        }
    }

    /// <summary>A page on screen as the drag and the overlay want it: hidden for a drag, otherwise shown (cut for the overlay, or whole).</summary>
    private void ApplyPageLook(BrowserView page)
    {
        if (_pagesHiddenForDrag && page.HasFocusInside)
        {
            Focus(); // the focus must not stay in a window that is hidden
        }

        page.CutOut(_pagesCutForOverlay ? OverlayScreenRect() : null);
        page.Visibility = _pagesHiddenForDrag ? Visibility.Hidden : Visibility.Visible;
    }

    /// <summary>The overlay sidebar as drawn (its slide included: <c>SidebarSlide</c>), in device pixels on the screen.</summary>
    private PixelRect? OverlayScreenRect()
    {
        if (!_sidebarOverlay || PresentationSource.FromVisual(SidebarPane) is null)
        {
            return null;
        }

        var a = SidebarPane.PointToScreen(new Point(0, 0));
        var b = SidebarPane.PointToScreen(new Point(SidebarPane.ActualWidth, SidebarPane.ActualHeight));
        int left = (int)Math.Floor(Math.Min(a.X, b.X));
        int top = (int)Math.Floor(Math.Min(a.Y, b.Y));
        return new PixelRect(left, top, (int)Math.Ceiling(Math.Max(a.X, b.X)) - left, (int)Math.Ceiling(Math.Max(a.Y, b.Y)) - top);
    }

    /// <summary>
    /// The overlay moved (its slide), changed width (its grip) or the pages moved: the part of each page on screen under
    /// it is cut out of the page's window (<see cref="BrowserView.CutOut"/>). WPF cannot draw over a page, so the
    /// sidebar shows only where the page's window leaves it room; the rest of the page stays live.
    /// </summary>
    private void CutPagesForOverlay()
    {
        if (!_pagesCutForOverlay)
        {
            return;
        }

        var rect = OverlayScreenRect();
        foreach (var page in _shownBrowsers.Keys)
        {
            page.CutOut(rect);
        }
    }

    /// <summary>The active pane changed (<see cref="MarkActivePane"/>): the keyboard focus leaves a page that is not the active pane's (the list's keys are the active pane's).</summary>
    private void KeepFocusWithActivePage()
    {
        foreach (var page in _shownBrowsers.Keys)
        {
            if (page.HasFocusInside && !ReferenceEquals(page.Pane, _vm.ActivePane))
            {
                Focus();
                return;
            }
        }
    }

    private void HidePage(BrowserView page)
    {
        if (page.HasFocusInside)
        {
            Focus(); // the focus must not stay in a window that is hidden
        }

        page.CutOut(null); // shown again later, it is cut anew if the overlay is out
        page.Visibility = Visibility.Collapsed;
        _shownBrowsers.Remove(page);
    }

    /// <summary>The page of <paramref name="pane"/>: made (and put in <c>PaneArea</c>, collapsed) the first time it is wanted.</summary>
    private BrowserView BrowserOf(PaneViewModel pane)
    {
        if (_browsers.TryGetValue(pane, out var view))
        {
            return view;
        }

        _browserEnvironment ??= BrowserView.CreateEnvironmentAsync(_vm.WebViewDirectory);
        view = new BrowserView(pane, _browserEnvironment) { Visibility = Visibility.Collapsed };
        view.Activated += v =>
        {
            EndAddressEdit();
            _cascade.CloseAll();
            if (_shownBrowsers.GetValueOrDefault(v) is not null)
            {
                _vm.ActivatePane(v.Pane); // a click in a page of the group: its pane is the active one (the click never reaches PaneView)
            }
        };
        view.NewWindowRequested += (source, url) => _ = _vm.OpenBrowserTabAsync(url, newTab: true, beside: true);
        view.Navigated += v => _vm.OnBrowserNavigated(v.Pane);
        view.FaviconLoaded += (url, png) => _vm.StoreFavicon(url, png);
        _browsers[pane] = view;
        PaneArea.Children.Add(view);
        return view;
    }

    /// <summary>
    /// The pages whose tab closed go (their WebView2 with them); a tab only taken out of a group keeps its page.
    /// <paramref name="hiddenToo"/> (常駐モード, long hidden): every page but the ones on screen goes too; its tab makes
    /// it again from its URL when it is shown.
    /// </summary>
    private void TrimBrowsers(bool hiddenToo = false)
    {
        foreach (var (pane, view) in _browsers.Where(kv => !_vm.IsOpenPane(kv.Key) || (hiddenToo && !_shownBrowsers.ContainsKey(kv.Value))).ToList())
        {
            if (_shownBrowsers.ContainsKey(view))
            {
                HidePage(view);
            }

            _browsers.Remove(pane);
            PaneArea.Children.Remove(view);
            view.Dispose();
        }
    }

    public void BrowserNavigate(PaneViewModel pane, string url) => BrowserOf(pane).Navigate(url);

    public void BrowserCommand(PaneViewModel pane, BrowserAction action)
    {
        if (_browsers.TryGetValue(pane, out var view))
        {
            view.Run(action);
        }
    }

    /// <summary>
    /// The keys of a browser tab (<see cref="OnPreviewKeyDown"/>; the WPF WebView2 raises the page's Ctrl / Alt / function
    /// keys as WPF key events, so these work with the focus in the page too). With the focus in the page, its own find bar
    /// and zoom answer Ctrl + F, F3, Esc and Ctrl + ± / 0 (false: the key goes on to it); elsewhere in the window they are
    /// sent to the page. True when the key was taken.
    /// </summary>
    private bool HandleBrowserKey(Key key, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        bool inPage = IsBrowserFocused;
        var pane = _vm.ActivePane;
        switch (key)
        {
            case Key.F5 when (mods & ~ModifierKeys.Control) == ModifierKeys.None:
            case Key.R when mods == ModifierKeys.Control:
                EndAddressEdit();
                _vm.RefreshCommand.Execute(null); // the page only (MainViewModel.Refresh)
                return true;
            case Key.Left when mods == ModifierKeys.Alt:
            case Key.BrowserBack:
                _vm.GoBackCommand.Execute(null);
                return true;
            case Key.Right when mods == ModifierKeys.Alt:
            case Key.BrowserForward:
                _vm.GoForwardCommand.Execute(null);
                return true;
            case Key.D when mods == ModifierKeys.Control:
                if (!e.IsRepeat)
                {
                    _vm.BookmarkShownPage();
                }

                return true;
            case Key.F when mods == ModifierKeys.Control && !inPage:
            case Key.F3 when (mods & ~ModifierKeys.Shift) == ModifierKeys.None && !inPage:
                EndAddressEdit();
                BrowserCommand(pane, BrowserAction.Find);
                return true;
            case Key.Escape when mods == ModifierKeys.None && !inPage:
                BrowserCommand(pane, BrowserAction.Stop);
                return true;
            case Key.OemPlus or Key.Add when mods == ModifierKeys.Control && !inPage:
                BrowserCommand(pane, BrowserAction.ZoomIn);
                return true;
            case Key.OemMinus or Key.Subtract when mods == ModifierKeys.Control && !inPage:
                BrowserCommand(pane, BrowserAction.ZoomOut);
                return true;
            case Key.D0 or Key.NumPad0 when mods == ModifierKeys.Control && !inPage:
                BrowserCommand(pane, BrowserAction.ZoomReset);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The window's keys that a browser tab keeps (<see cref="OnPreviewKeyDown"/>'s switch): the address bar, the tabs,
    /// the shortcut list, closing and reopening tabs, a new tab (Ctrl + N), the split, ペイン調整モード (Ctrl + Shift + P) and the moves between panes (Ctrl + \,
    /// F6, Alt + Shift + arrow). Not Backspace, Alt + ↑ ↓,
    /// Ctrl + S, Ctrl + Shift + N / D or the selection keys: they belong to the list, the page has its own.
    /// </summary>
    private static bool IsWindowKeyInBrowser(Key key)
    {
        var mods = Keyboard.Modifiers;
        return key switch
        {
            Key.L => mods == ModifierKeys.Control,
            Key.D => mods == ModifierKeys.Alt,
            Key.F4 => mods == ModifierKeys.None,
            Key.F11 => mods == ModifierKeys.None, // 全画面表示
            Key.Tab => (mods & ~ModifierKeys.Shift) == ModifierKeys.Control,
            >= Key.D1 and <= Key.D9 or >= Key.NumPad1 and <= Key.NumPad9 => mods == ModifierKeys.Control,
            Key.F1 or Key.OemQuestion or Key.Divide => true, // ShortcutHelpWindow.IsToggleKey decides
            Key.W => mods == ModifierKeys.Control,
            Key.T => mods == (ModifierKeys.Control | ModifierKeys.Shift),
            Key.P => mods == (ModifierKeys.Control | ModifierKeys.Shift), // ペイン調整モード
            Key.N => mods == ModifierKeys.Control, // a new tab here, not the page's new window
            Key.Oem5 or Key.OemBackslash => (mods & ~ModifierKeys.Shift) == ModifierKeys.Control,
            Key.F6 => (mods & ~ModifierKeys.Shift) == ModifierKeys.None,
            Key.Left or Key.Right or Key.Up or Key.Down => mods == (ModifierKeys.Alt | ModifierKeys.Shift),
            _ => false,
        };
    }

    public (string Name, string Url)? AskBookmark(string title, string name, string url)
    {
        _cascade.CloseAll();
        var dialog = new BookmarkDialog(title, name, url) { Owner = this };
        _modalDepth++;
        try
        {
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }
        finally
        {
            _modalDepth--;
        }
    }

    /// <summary>Every page goes at the end (their browser processes with them).</summary>
    private void DisposeBrowsers()
    {
        foreach (var view in _browsers.Values)
        {
            view.Dispose();
        }

        _browsers.Clear();
        _shownBrowsers.Clear();
    }
}
