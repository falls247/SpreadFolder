using System.Windows;

namespace SpreadFolder.Views;

/// <summary>
/// Keeps a dialog inside the work area of its monitor. CenterOwner places a SizeToContent window before its
/// height is known, and over a maximized main window (taller than the screen: its borders lie beyond the
/// edges) the dialog's title bar could start above the top of the screen.
/// </summary>
internal static class WindowFit
{
    /// <summary>Moves <paramref name="window"/> back into <paramref name="area"/> (DIPs); nothing if the area is unknown.</summary>
    public static void KeepIn(Window window, Rect? area)
    {
        if (area is not { } a || a.IsEmpty)
        {
            return;
        }

        double height = window.ActualHeight, width = window.ActualWidth;
        window.Top = Math.Max(Math.Min(window.Top, a.Bottom - height), a.Top);
        window.Left = Math.Max(Math.Min(window.Left, a.Right - width), a.Left);
    }
}
