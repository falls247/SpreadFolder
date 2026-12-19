using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SpreadFolder.Views;

/// <summary>
/// 追従モード (<see cref="ViewModels.MainViewModel.IsFollowingLatest"/>): entered by Shift + F5 or by
/// dragging the refresh button downward; any key, wheel or button press of the user ends it. The end
/// is decided by the input events only, never by ScrollChanged: the mode's own scroll to the last
/// item and the rows the list rebuilds raise it too.
/// </summary>
public partial class MainWindow
{
    /// <summary>How far (DIP) the refresh button is dragged downward before its release enters the mode.</summary>
    private const double FollowDragDistance = 24;

    /// <summary>Where the left button went down on the refresh button (window coordinates), null when it is not held.</summary>
    private Point? _refreshPressAt;

    /// <summary>The held refresh button was dragged far enough downward: its release enters the mode, not a refresh.</summary>
    private bool _refreshDragging;

    /// <summary>A key of the user ends the mode, except Shift + F5 (enters it again) and a modifier alone.</summary>
    private void EndFollowLatestOnKey(KeyEventArgs e)
    {
        if (!_vm.IsFollowingLatest)
        {
            return;
        }

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
                or Key.LWin or Key.RWin or Key.ImeProcessed
            || (key == Key.F5 && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            return;
        }

        _vm.EndFollowLatest("key");
    }

    /// <summary>A wheel or a button press ends the mode (the press on the refresh button may be the start of its drag).</summary>
    private void EndFollowLatestOnPointer(object? source)
    {
        if (_vm.IsFollowingLatest && !(source is DependencyObject d && RenameEditor.IsWithin(d, RefreshButton)))
        {
            _vm.EndFollowLatest("pointer");
        }
    }

    private void OnRefreshPreviewLeftDown(object sender, MouseButtonEventArgs e)
    {
        _refreshPressAt = e.GetPosition(this);
        _refreshDragging = false;
    }

    private void OnRefreshPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_refreshPressAt is not { } start || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var at = e.GetPosition(this);
        double dx = at.X - start.X, dy = at.Y - start.Y;
        bool down = dy >= FollowDragDistance && dy > Math.Abs(dx);
        if (down != _refreshDragging)
        {
            _refreshDragging = down;
            RefreshButton.Cursor = down ? Cursors.ScrollS : null; // the release will enter the mode
        }
    }

    private void OnRefreshPreviewLeftUp(object sender, MouseButtonEventArgs e)
    {
        bool enter = _refreshDragging;
        ResetRefreshDrag();
        if (enter)
        {
            e.Handled = true; // no Click (a refresh) for the drag
            ((Button)sender).ReleaseMouseCapture(); // the button lets go of its pressed state
            _vm.BeginFollowLatest();
        }
    }

    private void OnRefreshLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (!_refreshDragging || Mouse.LeftButton != MouseButtonState.Pressed)
        {
            ResetRefreshDrag(); // Esc, another window: the drag is over without entering
        }
    }

    private void ResetRefreshDrag()
    {
        _refreshPressAt = null;
        _refreshDragging = false;
        RefreshButton.Cursor = null;
    }
}
