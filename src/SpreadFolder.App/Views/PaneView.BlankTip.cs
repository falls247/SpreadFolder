using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SpreadFolder.Views;

// ---- the folder's path over the blank area (#34), whatever the setting of the name bar --------------------------

/// <summary>
/// Resting on the blank part of the items shows the folder's path. Not a ToolTip property on the items area: the cards and
/// rows inherit it, and WPF opens a tip once per element that owns it, so a pointer that came from a card to the blank
/// would get none. The tip closes when the pointer leaves the blank or moves on, at a press, a turn of the wheel, and
/// when the window is no longer active.
/// </summary>
public partial class PaneView
{
    /// <summary>The open tip is checked this often (the pointer can leave without a mouse event: a scroll by keys, another window).</summary>
    private static readonly TimeSpan BlankTipWatch = TimeSpan.FromMilliseconds(250);

    /// <summary>A move this far (DIP) closes the open tip; it comes back after the next rest.</summary>
    private const double BlankTipSlack = 12;

    private readonly DispatcherTimer _blankTimer = new();

    private readonly ToolTip _blankTip = new() { Placement = PlacementMode.Mouse, IsHitTestVisible = false };

    /// <summary>Where the pointer rests (in <c>Host</c>).</summary>
    private Point _blankAt;

    private void WireBlankTip()
    {
        _blankTip.PlacementTarget = Host;
        _blankTimer.Tick += (_, _) => OnBlankTick();
        Host.PreviewMouseMove += (_, e) => OnBlankMove(e);
        Host.MouseLeave += (_, _) => HideBlankTip();
        Host.PreviewMouseDown += (_, _) => HideBlankTip();
        Host.PreviewMouseWheel += (_, _) => HideBlankTip();
        Unloaded += (_, _) => HideBlankTip();
        DataContextChanged += (_, _) => HideBlankTip();
    }

    private void OnBlankMove(MouseEventArgs e)
    {
        var at = e.GetPosition(Host);
        if ((_blankTimer.IsEnabled && at == _blankAt)
            || (_blankTip.IsOpen && (at - _blankAt).Length < BlankTipSlack && IsBlank(e.OriginalSource)))
        {
            return; // WPF raises a move after each layout too; and a small move keeps the tip
        }

        HideBlankTip();
        if (Pressed || !IsBlank(e.OriginalSource) || Pane?.LabelPath is null)
        {
            return;
        }

        _blankAt = at;
        _blankTimer.Interval = HoverTimings.BlankTip;
        _blankTimer.Start();
    }

    private void OnBlankTick()
    {
        if (Pressed || Pane?.LabelPath is not { } path || !Host.IsMouseOver || !IsBlank(Mouse.DirectlyOver) || Window.GetWindow(this) is not { IsActive: true })
        {
            HideBlankTip();
            return;
        }

        _blankTip.Content = path;
        _blankTip.IsOpen = true;
        _blankTimer.Interval = BlankTipWatch;
    }

    private void HideBlankTip()
    {
        _blankTimer.Stop();
        _blankTip.IsOpen = false;
    }

    private static bool Pressed => Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed;

    /// <summary><paramref name="source"/> is in the items area but on no item, heading, column title, button or scroll bar.</summary>
    private bool IsBlank(object? source)
    {
        for (var node = source as DependencyObject; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, Host))
            {
                return true;
            }

            if (node is CardView or DetailsRowView or GroupHeaderView or ButtonBase or Thumb or ScrollBar or TextBoxBase)
            {
                return false;
            }
        }

        return false;
    }
}
