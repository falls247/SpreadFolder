using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SpreadFolder.Core.Infrastructure;
using SpreadFolder.Core.Layout;
using SpreadFolder.Shell;

namespace SpreadFolder.Views;

// ---- 全画面表示 (F11, 設定 → 表示; #26) ----------------------------------------------------------------------------

/// <summary>
/// <see cref="ViewModels.MainViewModel.IsFullScreen"/> on screen: the window loses its title bar and border and is
/// maximized over the whole monitor (the taskbar too); leaving it gives back the title bar and the state it had
/// (maximized or not; a normal window comes back at its own rectangle). The sidebar is the view model's (hidden on the
/// way in, as it was on the way out); while it is hidden the overlay opens at the screen's left edge (MainWindow.SidebarOverlay.cs).
/// </summary>
public partial class MainWindow
{
    /// <summary>The window is drawn full screen now (the view model's flag may change before the window follows it).</summary>
    private bool _fullScreenApplied;

    /// <summary>The window was maximized when it went full screen: it is again when it leaves (and is saved so meanwhile).</summary>
    private bool _fullScreenWasMaximized;

    private ResizeMode _resizeBeforeFullScreen = ResizeMode.CanResize;

    private const int WM_WINDOWPOSCHANGED = 0x0047;
    private const int WM_SETTINGCHANGE = 0x001A;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_DPICHANGED = 0x02E0;
    private const long SPI_SETWORKAREA = 0x002F;

    /// <summary>Decides when the full-screen rectangle is given again after Windows moved the window (monitors changed).</summary>
    private readonly FullScreenBounds _fullScreenBounds = new();

    /// <summary>A check of the full-screen rectangle is posted (the messages of one change collapse into one).</summary>
    private bool _fullScreenCheckPending;

    /// <summary>This window is setting the full-screen rectangle itself: the move it causes is not checked.</summary>
    private bool _settingFullScreenBounds;

    /// <summary>Called once from the constructor: a window saved full screen starts so (after the saved placement).</summary>
    private void WireFullScreen()
    {
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(FullScreenHook);
            ApplyFullScreen();
        };
        // back from the taskbar (minimized): Windows maximizes a window without a title bar over the whole monitor
        StateChanged += (_, _) =>
        {
            if (_fullScreenApplied && WindowState == WindowState.Maximized)
            {
                ApplyFullScreenBounds();
            }
        };
    }

    /// <summary>
    /// A monitor plugged in or out, a resolution, a DPI or the taskbar changed: Windows maximizes the window again by
    /// itself (no StateChanged: it stays maximized), and without a title bar that is the whole monitor, the taskbar
    /// covered even with 全画面表示のときにタスクバーを表示する on. Each move (and each such change) posts a check that
    /// gives the setting's rectangle back (<see cref="CheckFullScreenBounds"/>). Nothing is marked handled.
    /// </summary>
    private nint FullScreenHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_WINDOWPOSCHANGED when !_settingFullScreenBounds:
            case WM_DISPLAYCHANGE:
            case WM_DPICHANGED:
            case WM_SETTINGCHANGE when (long)wParam == SPI_SETWORKAREA:
                QueueFullScreenCheck();
                break;
        }

        return 0;
    }

    private void QueueFullScreenCheck()
    {
        if (!_fullScreenApplied || _fullScreenCheckPending)
        {
            return;
        }

        // Posted: Windows and WPF finish their own move (WM_DPICHANGED's suggested rectangle) first.
        _fullScreenCheckPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _fullScreenCheckPending = false;
            CheckFullScreenBounds();
        });
    }

    /// <summary>Gives the full-screen rectangle back when the window is no longer at it (also after the display change's debounce).</summary>
    private void CheckFullScreenBounds()
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (!_fullScreenApplied || hwnd == 0 || ShellInterop.GetWindowMonitor(hwnd) is not { } monitor)
        {
            return;
        }

        var target = FullScreenTarget(monitor);
        var actual = ShellInterop.GetWindowRect(hwnd) is { } r ? new ScreenBox(r.X, r.Y, r.Width, r.Height) : (ScreenBox?)null;
        bool shown = IsVisible && WindowState == WindowState.Maximized;
        if (_fullScreenBounds.ShouldCorrect(_fullScreenApplied, shown, actual, target, Environment.TickCount64))
        {
            AppLog.Info($"full screen: moved by Windows to {actual}; given back {target} (taskbar {(_vm.FullScreenShowsTaskbar ? "shown" : "covered")})");
            ApplyFullScreenBounds();
        }
    }

    private ScreenBox FullScreenTarget((Rect Monitor, Rect Work) monitor)
    {
        static ScreenBox Of(Rect r) => new(r.X, r.Y, r.Width, r.Height);
        return FullScreenBounds.Target(Of(monitor.Monitor), Of(monitor.Work), _vm.FullScreenShowsTaskbar);
    }

    /// <summary>
    /// The rectangle of full screen: the whole monitor, or its work area (the taskbar shown,
    /// <see cref="ViewModels.MainViewModel.FullScreenShowsTaskbar"/>). Set directly on the maximized window: a change
    /// of the setting while full screen moves the edge only, never through a smaller window (no flicker).
    /// </summary>
    private void ApplyFullScreenBounds()
    {
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (!_fullScreenApplied || hwnd == 0 || ShellInterop.GetWindowMonitor(hwnd) is not { } monitor)
        {
            return;
        }

        _cascade.CloseAll(); // its lists are placed on the screen
        var target = FullScreenTarget(monitor);
        _settingFullScreenBounds = true;
        try
        {
            ShellInterop.SetWindowBounds(hwnd, new Rect(target.X, target.Y, target.Width, target.Height));
        }
        finally
        {
            _settingFullScreenBounds = false;
        }

        QueuePlacementSave();
    }

    private void ApplyFullScreen()
    {
        bool on = _vm.IsFullScreen;
        if (on == _fullScreenApplied)
        {
            return;
        }

        _cascade.CloseAll(); // its lists are placed on the screen: the window moves under them
        _fullScreenApplied = on;
        nint hwnd = new WindowInteropHelper(this).Handle;
        // Never through WindowState.Normal while the window is maximized: it would shrink to its normal rectangle
        // for a frame before growing again (a flicker). A maximized window keeps its state and is given the rectangle.
        if (on)
        {
            _fullScreenWasMaximized = WindowState == WindowState.Maximized;
            _resizeBeforeFullScreen = ResizeMode;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize; // no resize border around the screen
            if (WindowState != WindowState.Maximized)
            {
                WindowState = WindowState.Maximized; // without a title bar: over the taskbar too
            }

            ApplyFullScreenBounds();
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = _resizeBeforeFullScreen;
            if (!_fullScreenWasMaximized)
            {
                WindowState = WindowState.Normal; // back to its own rectangle
            }
            else if (hwnd != 0 && ShellInterop.GetWindowMonitor(hwnd) is { } monitor)
            {
                // still maximized: the maximized rectangle again (the work area, its resize border outside it as Windows places it)
                double scale = Math.Max(1.0, System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
                var border = SystemParameters.WindowResizeBorderThickness;
                var work = monitor.Work;
                ShellInterop.SetWindowBounds(hwnd, new Rect(
                    work.X - (border.Left * scale),
                    work.Y - (border.Top * scale),
                    work.Width + ((border.Left + border.Right) * scale),
                    work.Height + ((border.Top + border.Bottom) * scale)));
            }

            _theme.ApplyTitleBar(this); // the title bar comes back in the theme's colours
        }

        QueuePlacementSave();
    }
}
