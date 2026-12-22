using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SpreadFolder.Core.Layout;
using SpreadFolder.Core.Stores;
using SpreadFolder.Shell;

namespace SpreadFolder.Views;

// ---- the sidebar's slide, and the overlay sidebar (#24) -------------------------------------------------------------

/// <summary>
/// The sidebar shows and hides with a slide (<see cref="SidebarReveal"/>, 0 hidden … 1 shown): shown with the toggle
/// it widens its column (the sidebar keeps its width meanwhile and is cut on the left, so its rows do not reflow);
/// as the overlay it lies over the panes in all the columns and slides in from the left. The overlay opens when the
/// pointer rests in the band left of the toggle while the sidebar is hidden, and closes when the pointer has left it,
/// its lists and the preview (<see cref="SidebarAutoReveal"/>). The pointer is polled: over a web page (a window of its
/// own) WPF sees no mouse. WPF cannot draw over a page either: while the overlay is out its place is cut out of the
/// pages' windows (<see cref="CutPagesForOverlay"/>; hiding the pages left only the background, near black in the dark theme).
/// </summary>
public partial class MainWindow
{
    private static readonly Duration SidebarSlideTime = new(TimeSpan.FromMilliseconds(180));
    private static readonly TimeSpan RevealPoll = TimeSpan.FromMilliseconds(50);
    private const double OverlayOpacity = 0.9;

    public static readonly DependencyProperty SidebarRevealProperty = DependencyProperty.Register(
        nameof(SidebarReveal), typeof(double), typeof(MainWindow),
        new PropertyMetadata(1.0, (d, _) => ((MainWindow)d).OnSidebarRevealChanged()));

    /// <summary>How far the sidebar is out: 0 hidden, 1 shown (animated by <see cref="SlideSidebar"/>).</summary>
    public double SidebarReveal
    {
        get => (double)GetValue(SidebarRevealProperty);
        set => SetValue(SidebarRevealProperty, value);
    }

    private readonly SidebarAutoReveal _reveal = new();
    private readonly Stopwatch _revealClock = Stopwatch.StartNew();
    private DispatcherTimer? _revealTimer;

    /// <summary>The sidebar lies over the panes (from the open of the overlay to the end of its closing slide).</summary>
    private bool _sidebarOverlay;

    /// <summary>The first layout (at startup) is applied without a slide.</summary>
    private bool _sidebarLaidOut;

    /// <summary>Counts the slides: the end of one that another has replaced does nothing.</summary>
    private int _sidebarSlide;

    /// <summary>The overlay width while its edge is dragged (saved at the release).</summary>
    private double _overlayWidth;

    private double SavedSidebarWidth => AppSettings.ClampSidebarWidth(_vm.SidebarWidth);

    /// <summary>
    /// Shows the sidebar at its saved width, or hides it together with the splitter, sliding (not at startup). The
    /// column's minimum goes first: a width below the minimum is not applied, and a minimum left behind would keep an
    /// empty strip where the sidebar was. An overlay still out ends at once (the toggle pins the sidebar).
    /// </summary>
    private void ApplySidebarLayout()
    {
        _cascade.CloseAll(); // a list beside a sidebar row loses its row, the others move
        bool collapsed = _vm.IsSidebarCollapsed;
        _reveal.Reset();
        if (_sidebarOverlay)
        {
            EndOverlay();
            SidebarReveal = 0; // pinned from the overlay: the column widens from nothing
        }

        if (collapsed)
        {
            HideDropHint();
        }

        SidebarColumn.MinWidth = 0;
        SidebarSplitter.Visibility = Visibility.Collapsed;
        SidebarPane.Visibility = Visibility.Visible;
        SidebarPane.Width = SavedSidebarWidth; // the rows keep their width while the column changes
        SidebarPane.HorizontalAlignment = HorizontalAlignment.Right;
        int slide = ++_sidebarSlide;
        if (!_sidebarLaidOut)
        {
            _sidebarLaidOut = true;
            SidebarReveal = collapsed ? 0 : 1;
            FinishSidebarLayout();
        }
        else
        {
            SlideSidebar(collapsed ? 0 : 1, () =>
            {
                if (slide == _sidebarSlide)
                {
                    FinishSidebarLayout();
                }
            });
        }

        UpdateRevealPolling();
    }

    /// <summary>The end of the slide of <see cref="ApplySidebarLayout"/>: the column and the splitter as they stay.</summary>
    private void FinishSidebarLayout()
    {
        bool collapsed = _vm.IsSidebarCollapsed;
        SidebarPane.Width = double.NaN;
        SidebarPane.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (collapsed)
        {
            SidebarColumn.Width = new GridLength(0);
            SidebarPane.Visibility = Visibility.Collapsed;
        }
        else
        {
            SidebarColumn.MinWidth = AppSettings.SidebarWidthMin;
            SidebarColumn.Width = new GridLength(SavedSidebarWidth);
            SidebarSplitter.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Animates <see cref="SidebarReveal"/> to <paramref name="to"/>; the value stays there after the animation.</summary>
    private void SlideSidebar(double to, Action done)
    {
        double from = SidebarReveal;
        BeginAnimation(SidebarRevealProperty, null);
        SidebarReveal = to; // the base value: what remains when the animation stops
        if (Math.Abs(from - to) < 0.001)
        {
            done();
            return;
        }

        var animation = new DoubleAnimation(from, to, new Duration(TimeSpan.FromMilliseconds(SidebarSlideTime.TimeSpan.TotalMilliseconds * Math.Abs(to - from))))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        animation.Completed += (_, _) => done();
        BeginAnimation(SidebarRevealProperty, animation);
    }

    private void OnSidebarRevealChanged()
    {
        double reveal = Math.Clamp(SidebarReveal, 0, 1);
        if (_sidebarOverlay)
        {
            SidebarSlide.X = -(1 - reveal) * SidebarPane.Width;
            SidebarColumn.Width = new GridLength(0);
            CutPagesForOverlay();
        }
        else
        {
            SidebarSlide.X = 0;
            SidebarColumn.Width = new GridLength(Math.Round(SavedSidebarWidth * reveal));
        }
    }

    // ---- the overlay ------------------------------------------------------------------------------------------------

    /// <summary>Polls the pointer only while the sidebar is hidden (or its overlay is out).</summary>
    private void UpdateRevealPolling()
    {
        bool wanted = _vm.IsSidebarCollapsed;
        if (wanted && _revealTimer is null)
        {
            _revealTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = RevealPoll };
            _revealTimer.Tick += (_, _) => OnRevealTick();
        }

        if (wanted)
        {
            _revealTimer!.Start();
        }
        else
        {
            _revealTimer?.Stop();
        }
    }

    private void OnRevealTick()
    {
        // Not only while active (#32): over the window itself an inactive window opens it too, without taking the focus
        // (as the cascade's hover); a click in it activates the window.
        bool hasPointer = ShellInterop.TryGetCursorPos(out int x, out int y) && PresentationSource.FromVisual(this) is not null;
        bool onWindow = hasPointer && ShellInterop.IsPointOnWindow(new WindowInteropHelper(this).Handle, x, y);
        bool allowed = _vm.IsSidebarCollapsed && IsVisible && WindowState != WindowState.Minimized && IsEnabled
            && !_vm.IsPaneAdjusting && _reveal.InUse(IsActive, _cascade.IsOpen, onWindow);
        bool inZone = false;
        bool over = false;
        if (allowed && hasPointer)
        {
            Point p = PointFromScreen(new Point(x, y));
            double toggleLeft = SidebarToggle.IsVisible ? SidebarToggle.TranslatePoint(default, this).X : 8;
            // onWindow: another app's window over the band or the overlay does not count
            // a drag of the app's own holds the button down, whatever WPF still counts as captured; a tab of the strip
            // is dragged with the capture, and opens it when the sidebar takes it (登録フォルダ, ブックマーク)
            inZone = onWindow && SidebarAutoReveal.IsInRevealZone(p.X, p.Y, ActualHeight, toggleLeft)
                && (FileDragOut.IsDragging || Mouse.Captured is null
                    || TabStrip.DraggedTab is { } tab && (RegistersTab(tab) || BookmarksTab(tab)));
            over = _sidebarOverlay && onWindow && (SidebarPane.IsMouseOver || IsOverOverlay(p)) || _cascade.IsPointerOverLists;
        }

        bool busy = _cascade.IsMenuOpen || _cascade.IsPreviewHeld || OverlayGrip.IsDragging
            || ShellInterop.IsMouseButtonDown() || DropHint.Visibility == Visibility.Visible
            || (SidebarPane.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox);
        switch (_reveal.Tick(allowed, inZone, over, busy, _revealClock.ElapsedMilliseconds))
        {
            case SidebarRevealAction.Open:
                OpenOverlay();
                break;
            case SidebarRevealAction.Close:
                CloseOverlay();
                break;
        }
    }

    /// <summary>The point (window coordinates) is on the overlay as it is drawn (WPF's IsMouseOver lags a pointer that came from a page).</summary>
    private bool IsOverOverlay(Point p) =>
        p.X >= 0 && p.X < SidebarPane.Width + SidebarSlide.X && p.Y >= 0 && p.Y < ActualHeight;

    private void OpenOverlay()
    {
        ++_sidebarSlide; // a closing slide still running ends here: this one goes back out from where it is
        if (_sidebarOverlay)
        {
            SlideSidebar(1, () => { });
            return;
        }

        BeginAnimation(SidebarRevealProperty, null);
        _sidebarOverlay = true;
        Grid.SetColumnSpan(SidebarPane, 3);
        Panel.SetZIndex(SidebarPane, 50);
        SidebarPane.Width = SavedSidebarWidth;
        SidebarPane.HorizontalAlignment = HorizontalAlignment.Left;
        SidebarPane.BorderThickness = new Thickness(0, 0, 1, 0);
        SidebarPane.Opacity = OverlayOpacity;
        OverlayGrip.Visibility = Visibility.Visible;
        SidebarReveal = 0;
        SidebarPane.Visibility = Visibility.Visible;
        HidePagesForDrag(_pagesHiddenForDrag); // recomputed (a drag running keeps them hidden): the overlay's place is cut out of the pages while it is out
        SlideSidebar(1, () => { });
    }

    private void CloseOverlay()
    {
        _cascade.CloseAll(); // the lists beside its rows lose their rows
        HideDropHint();
        int slide = ++_sidebarSlide;
        SlideSidebar(0, () =>
        {
            if (slide == _sidebarSlide && _sidebarOverlay)
            {
                EndOverlay();
                SidebarPane.Visibility = _vm.IsSidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
            }
        });
    }

    /// <summary>The sidebar back in its column (hidden or not, as the caller decides next).</summary>
    private void EndOverlay()
    {
        BeginAnimation(SidebarRevealProperty, null);
        _sidebarOverlay = false;
        Grid.SetColumnSpan(SidebarPane, 1);
        Panel.SetZIndex(SidebarPane, 0);
        SidebarPane.BorderThickness = default;
        SidebarPane.Opacity = 1;
        SidebarSlide.X = 0;
        OverlayGrip.Visibility = Visibility.Collapsed;
        HidePagesForDrag(_pagesHiddenForDrag); // recomputed (a drag running keeps them hidden): the pages get their whole windows back
    }

    private void OnOverlayGripDelta(object sender, DragDeltaEventArgs e)
    {
        _cascade.CloseAll();
        _overlayWidth = AppSettings.ClampSidebarWidth(SidebarPane.ActualWidth + e.HorizontalChange);
        SidebarPane.Width = _overlayWidth;
        SidebarPane.UpdateLayout();
        CutPagesForOverlay();
    }

    private void OnOverlayGripCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_overlayWidth > 0)
        {
            _vm.SidebarWidth = _overlayWidth; // kept: the next overlay and the shown sidebar come back at this width
            _overlayWidth = 0;
        }
    }
}
