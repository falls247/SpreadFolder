using System.Windows;
using System.Windows.Input;
using SpreadFolder.Core.Layout;
using SpreadFolder.ViewModels;
using Microsoft.Web.WebView2.Core;

namespace SpreadFolder.Views;

/// <summary>
/// The browser tabs' pages (<see cref="BrowserView"/>, one per browser tab). A browser tab is never in a pane group
/// (<c>MainViewModel.CanBeInGroup</c>), so its layout is always that one pane alone: <see cref="BuildPanes"/> shows
/// its view instead of a screen of pane views. Each view is a child of <c>PaneArea</c> from its first showing until
/// its tab closes, collapsed while another tab is on screen; it never moves to another parent (the WebView2 is a
/// window of its own, which a new parent would make again, reloading the page).
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<PaneViewModel, BrowserView> _browsers = [];

    /// <summary>The page on screen (null while a folder tab, a group or no tab is shown).</summary>
    private BrowserView? _shownBrowser;

    /// <summary>The one WebView2 environment, made with the first page (<see cref="BrowserView.CreateEnvironmentAsync"/>).</summary>
    private Task<CoreWebView2Environment>? _browserEnvironment;

    /// <summary>The keyboard focus is in the page on screen: the list's keys stay out of it.</summary>
    private bool IsBrowserFocused => _shownBrowser?.HasFocusInside == true;

    /// <summary>
    /// The start of <see cref="BuildPanes"/>: a browser tab alone in <paramref name="layout"/> is shown in its page (the
    /// screen on screen is kept, as for any other tab) and true is returned; anything else hides the page shown.
    /// </summary>
    private bool ShowBrowserScreen(PaneLayout<PaneViewModel> layout)
    {
        if (layout.Panes is not [{ IsBrowserTab: true } pane])
        {
            HideBrowser();
            return false;
        }

        HideScreen(); // the folder screen left comes back as it was (_keptScreens)
        var view = BrowserOf(pane);
        if (!ReferenceEquals(view, _shownBrowser))
        {
            HideBrowser();
            view.Visibility = Visibility.Visible;
            _shownBrowser = view;
        }

        TrimKeptScreens();
        return true;
    }

    private void HideBrowser()
    {
        if (_shownBrowser is { } shown)
        {
            if (shown.HasFocusInside)
            {
                Focus(); // the focus must not stay in a window that is hidden
            }

            shown.Visibility = Visibility.Collapsed;
            _shownBrowser = null;
        }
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
        view.Activated += _ =>
        {
            EndAddressEdit();
            _cascade.CloseAll();
        };
        view.NewWindowRequested += (source, url) => _ = _vm.OpenBrowserTabAsync(url, newTab: true, beside: true);
        view.Navigated += v => _vm.OnBrowserNavigated(v.Pane);
        _browsers[pane] = view;
        PaneArea.Children.Add(view);
        return view;
    }

    /// <summary>
    /// The pages whose tab closed go (their WebView2 with them). <paramref name="hiddenToo"/> (常駐モード, long hidden):
    /// every page but the one on screen goes too; its tab makes it again from its URL when it is shown.
    /// </summary>
    private void TrimBrowsers(bool hiddenToo = false)
    {
        foreach (var (pane, view) in _browsers.Where(kv => !_vm.IsOpenPane(kv.Key) || (hiddenToo && !ReferenceEquals(kv.Value, _shownBrowser))).ToList())
        {
            if (ReferenceEquals(view, _shownBrowser))
            {
                HideBrowser();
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
    /// the shortcut list, closing and reopening tabs, a new tab (Ctrl + N), the split (refused with a message). Not Backspace, Alt + ↑ ↓,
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
            Key.Tab => (mods & ~ModifierKeys.Shift) == ModifierKeys.Control,
            >= Key.D1 and <= Key.D9 or >= Key.NumPad1 and <= Key.NumPad9 => mods == ModifierKeys.Control,
            Key.F1 or Key.OemQuestion or Key.Divide => true, // ShortcutHelpWindow.IsToggleKey decides
            Key.W => mods == ModifierKeys.Control,
            Key.T => mods == (ModifierKeys.Control | ModifierKeys.Shift),
            Key.N => mods == ModifierKeys.Control, // a new tab here, not the page's new window
            Key.Oem5 or Key.OemBackslash => (mods & ~ModifierKeys.Shift) == ModifierKeys.Control,
            Key.F6 => (mods & ~ModifierKeys.Shift) == ModifierKeys.None,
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
        _shownBrowser = null;
    }
}
