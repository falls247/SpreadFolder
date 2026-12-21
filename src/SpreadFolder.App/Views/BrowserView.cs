using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Layout;
using SpreadFolder.Core.Stores;
using SpreadFolder.Core.Paths;
using SpreadFolder.Shell;
using SpreadFolder.ViewModels;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SpreadFolder.Views;

/// <summary>
/// The page of one browser tab (<see cref="TabKind.Browser"/>): a WebView2 under a bar that says why the page
/// cannot be shown (the bar is not drawn over the page: the WebView2 is a window of its own, so WPF cannot draw
/// on it). Made the first time its tab is shown and kept in <c>PaneArea</c> (collapsed while another tab is on
/// screen) until the tab closes: <c>MainWindow</c> never moves it to another parent, which would recreate the
/// browser window. Its history is the WebView2's only; the pane holds the URL, the title and whether back /
/// forward can go (what the tab strip, the address bar and open_tabs show). While the overlay sidebar lies over it,
/// its place is cut out of the page's window (<see cref="CutOut"/>): the sidebar shows there, the rest stays live.
/// </summary>
internal sealed class BrowserView : DockPanel, IDisposable
{
    private readonly WebView2 _web = new();
    private readonly Border _errorBar;
    private bool _ready;
    private bool _disposed;
    private string? _pending;

    /// <summary>The overlay sidebar on the screen (device pixels) that the page leaves its place to (<see cref="CutOut"/>).</summary>
    private PixelRect? _overlay;

    /// <summary>The hole cut in the page's window now (its own pixels; null: none).</summary>
    private PixelRect? _hole;

    private bool _cutPending;

    public BrowserView(PaneViewModel pane, Task<CoreWebView2Environment> environment)
    {
        Pane = pane;
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(PaneViewModel.BrowserError)) { Source = pane });
        _errorBar = new Border { Padding = new Thickness(12, 8, 12, 8), Child = text, Visibility = Visibility.Collapsed };
        _errorBar.SetResourceReference(Border.BackgroundProperty, "Brush.WarnSoft");
        SetDock(_errorBar, Dock.Top);
        Children.Add(_errorBar);
        Children.Add(_web); // the last child fills the rest
        pane.PropertyChanged += OnPanePropertyChanged;
        _web.GotFocus += (_, _) => Activated?.Invoke(this); // a click in the page never reaches the window's PreviewMouseDown
        _ = InitializeAsync(environment);
    }

    public PaneViewModel Pane { get; }

    /// <summary>The page took the keyboard focus (a click in it): the window ends its address edit and closes the cascade.</summary>
    public event Action<BrowserView>? Activated;

    /// <summary>The page asked for a new window (a link with target=_blank, window.open): a new browser tab beside this one.</summary>
    public event Action<BrowserView, string>? NewWindowRequested;

    /// <summary>The page moved to another URL (SourceChanged): open_tabs keeps it.</summary>
    public event Action<BrowserView>? Navigated;

    /// <summary>The page's icon changed (FaviconChanged): the URL and the icon as PNG, for the ブックマーク of its site.</summary>
    public event Action<string, byte[]>? FaviconLoaded;

    /// <summary>The keyboard focus is in the page (the window's keys then leave the list's ones alone).</summary>
    public bool HasFocusInside => IsKeyboardFocusWithin || _web.IsKeyboardFocusWithin;

    private CoreWebView2? Core => _ready && !_disposed ? _web.CoreWebView2 : null;

    private async Task ReadFaviconAsync(CoreWebView2 core)
    {
        string url = core.Source;
        if (string.IsNullOrEmpty(core.FaviconUri) || FaviconLoaded is null)
        {
            return;
        }

        try
        {
            using var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (_disposed || stream is null)
            {
                return;
            }

            using var buffer = new System.IO.MemoryStream();
            await stream.CopyToAsync(buffer);
            if (buffer.Length > 0)
            {
                FaviconLoaded?.Invoke(url, buffer.ToArray());
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException)
        {
            // the page went away meanwhile: no icon this time
        }
    }

    private async Task InitializeAsync(Task<CoreWebView2Environment> environment)
    {
        try
        {
            var env = await environment;
            if (_disposed)
            {
                return;
            }

            await _web.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            AppLog.Error("browser: WebView2 Runtime not found", ex);
            Pane.BrowserError = "Web ページを表示するための Microsoft Edge WebView2 ランタイムが見つかりません。インストールしてからアプリを起動し直してください。";
            return;
        }
        catch (Exception ex) when (!_disposed)
        {
            AppLog.Error("browser: WebView2 could not start", ex);
            Pane.BrowserError = "Web ページを表示できませんでした（WebView2 を開始できません）：" + ex.Message;
            return;
        }
        catch (Exception)
        {
            return; // disposed while it started
        }

        if (_disposed)
        {
            return;
        }

        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.SourceChanged += (_, _) =>
        {
            Pane.Url = core.Source;
            Navigated?.Invoke(this);
        };
        core.DocumentTitleChanged += (_, _) => Pane.PageTitle = core.DocumentTitle;
        core.FaviconChanged += async (_, _) => await ReadFaviconAsync(core);
        core.HistoryChanged += (_, _) =>
        {
            Pane.CanBrowseBack = core.CanGoBack;
            Pane.CanBrowseForward = core.CanGoForward;
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true; // never a window of the browser's own: a tab of this app
            if (WebAddress.IsShowable(e.Uri))
            {
                NewWindowRequested?.Invoke(this, e.Uri);
            }
        };
        core.NavigationStarting += (_, _) => Pane.BrowserError = null;
        core.ProcessFailed += (_, e) =>
        {
            AppLog.Info($"browser: process failed ({e.ProcessFailedKind}, {e.Reason})");
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
            {
                Pane.BrowserError = "ページの表示が止まりました。F5 で読み直してください。";
            }
        };
        _ready = true;
        NavigateCore(_pending ?? Pane.Url);
        _pending = null;
    }

    /// <summary>Goes to <paramref name="url"/>: at once, or as soon as the WebView2 is ready.</summary>
    public void Navigate(string url)
    {
        if (Core is null)
        {
            _pending = url;
            return;
        }

        NavigateCore(url);
    }

    private void NavigateCore(string? url)
    {
        if (Core is not { } core || string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            core.Navigate(url);
        }
        catch (ArgumentException ex)
        {
            AppLog.Error($"browser: cannot navigate to {url}", ex);
            Pane.BrowserError = "このアドレスは開けません：" + url;
        }
    }

    public void Run(BrowserAction action)
    {
        if (action == BrowserAction.Focus)
        {
            _web.Focus();
            return;
        }

        if (Core is not { } core)
        {
            return;
        }

        switch (action)
        {
            case BrowserAction.Back when core.CanGoBack:
                core.GoBack();
                break;
            case BrowserAction.Forward when core.CanGoForward:
                core.GoForward();
                break;
            case BrowserAction.Reload:
                core.Reload();
                break;
            case BrowserAction.Stop:
                core.Stop();
                break;
            case BrowserAction.Find:
                _web.Focus();
                _ = StartFindAsync(core);
                break;
            case BrowserAction.ZoomIn:
                _web.ZoomFactor = Math.Min(5.0, Math.Round(_web.ZoomFactor + 0.1, 2));
                break;
            case BrowserAction.ZoomOut:
                _web.ZoomFactor = Math.Max(0.25, Math.Round(_web.ZoomFactor - 0.1, 2));
                break;
            case BrowserAction.ZoomReset:
                _web.ZoomFactor = 1.0;
                break;
        }
    }

    /// <summary>
    /// The overlay sidebar is at <paramref name="overlay"/> (device pixels on the screen; null: it is gone): the part of
    /// the page under it is cut out of the page's window, so that what WPF draws there shows (the rest of the page stays
    /// live and usable); null gives the page its whole window back. Called as the overlay slides and changes width.
    /// </summary>
    public void CutOut(PixelRect? overlay)
    {
        _overlay = overlay;
        ApplyCut();
    }

    private void ApplyCut()
    {
        IntPtr hwnd = _web.Handle;
        if (hwnd == IntPtr.Zero || PresentationSource.FromVisual(_web) is null)
        {
            // the page's window is not made yet (shown for the first time): once the layout has made it
            if (_overlay is not null && !_cutPending)
            {
                _cutPending = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                {
                    _cutPending = false;
                    if (_web.Handle != IntPtr.Zero && PresentationSource.FromVisual(_web) is not null)
                    {
                        ApplyCut();
                    }
                });
            }

            return;
        }

        PixelRect? hole = null;
        if (_overlay is { } overlay)
        {
            var a = _web.PointToScreen(new Point(0, 0));
            var b = _web.PointToScreen(new Point(_web.ActualWidth, _web.ActualHeight));
            int left = (int)Math.Round(a.X), top = (int)Math.Round(a.Y);
            hole = OverlayCutOut.LocalHole(overlay, new PixelRect(left, top, (int)Math.Round(b.X) - left, (int)Math.Round(b.Y) - top));
        }

        if (hole == _hole)
        {
            return;
        }

        _hole = hole;
        ShellInterop.SetWindowHole(hwnd, hole is { } h ? new System.Drawing.Rectangle(h.Left, h.Top, h.Width, h.Height) : null);
    }

    /// <summary>The page's own find bar (the browser's UI: Enter / F3 next, Shift + Enter / Shift + F3 previous, Esc closes).</summary>
    private static async Task StartFindAsync(CoreWebView2 core)
    {
        try
        {
            var options = core.Environment.CreateFindOptions();
            options.SuppressDefaultFindDialog = false;
            options.FindTerm = string.Empty;
            await core.Find.StartAsync(options);
        }
        catch (Exception ex) when (ex is NotImplementedException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            AppLog.Info($"browser: find bar not available ({ex.GetType().Name}: {ex.Message})");
        }
    }

    private void OnPanePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PaneViewModel.BrowserError))
        {
            _errorBar.Visibility = string.IsNullOrEmpty(Pane.BrowserError) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Pane.PropertyChanged -= OnPanePropertyChanged;
        try
        {
            _web.Dispose();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            AppLog.Error("browser: dispose failed", ex);
        }
    }

    /// <summary>
    /// The one WebView2 environment of the app (one browser process tree, one profile): its user data folder is
    /// in the data folder (<c>DataStores.WebViewDirectory</c>; WebView2's default, beside the exe, is not writable
    /// for an exe in Program Files and would mix the profiles of <c>--data-dir</c> runs). Made with the first browser tab.
    /// </summary>
    public static Task<CoreWebView2Environment> CreateEnvironmentAsync(string userDataFolder)
    {
        AppLog.Info($"browser: starting WebView2 (user data {userDataFolder})");
        return CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, userDataFolder: userDataFolder);
    }
}
