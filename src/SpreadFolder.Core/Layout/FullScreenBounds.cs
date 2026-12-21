namespace SpreadFolder.Core.Layout;

/// <summary>A rectangle on the screen in physical pixels (left, top, width, height).</summary>
public readonly record struct ScreenBox(double X, double Y, double Width, double Height);

/// <summary>
/// Keeps a full-screen window (#26) at the rectangle the setting asks for: the whole monitor, or its work area when
/// 全画面表示のときにタスクバーを表示する is on. Windows itself moves a maximized window when the monitors change (one
/// plugged in or out, a resolution, a DPI, the taskbar): it maximizes it again, and a window without a title bar is
/// maximized over the whole monitor, so the work area of the setting is lost without a state change. The window asks
/// <see cref="ShouldCorrect"/> after each such move; this decides only. A run of corrections that Windows keeps undoing
/// stops after <see cref="MaxCorrections"/> within <see cref="WindowMs"/> (no endless fight).
/// </summary>
public sealed class FullScreenBounds
{
    /// <summary>How many corrections are made within <see cref="WindowMs"/> before giving up until it has passed.</summary>
    public const int MaxCorrections = 4;

    public const int WindowMs = 3000;

    /// <summary>A rectangle this close (each edge, pixels) to the target counts as the same (rounding).</summary>
    public const double Tolerance = 1.0;

    private readonly Queue<long> _corrections = new();

    /// <summary>The rectangle of full screen on a monitor: its work area (taskbar shown) or the whole monitor.</summary>
    public static ScreenBox Target(ScreenBox monitor, ScreenBox work, bool showTaskbar) => showTaskbar ? work : monitor;

    /// <summary>True when the two rectangles differ by more than <see cref="Tolerance"/> at some edge.</summary>
    public static bool Differs(ScreenBox a, ScreenBox b) =>
        Math.Abs(a.X - b.X) > Tolerance
        || Math.Abs(a.Y - b.Y) > Tolerance
        || Math.Abs((a.X + a.Width) - (b.X + b.Width)) > Tolerance
        || Math.Abs((a.Y + a.Height) - (b.Y + b.Height)) > Tolerance;

    /// <summary>
    /// Whether the window is to be given <paramref name="target"/> again: it is full screen and shown maximized (not
    /// minimized or hidden), its rectangle is not the target, and the corrections have not been undone too often.
    /// A true answer counts as a correction made at <paramref name="nowMs"/>.
    /// </summary>
    public bool ShouldCorrect(bool fullScreen, bool shownMaximized, ScreenBox? actual, ScreenBox target, long nowMs)
    {
        if (!fullScreen || !shownMaximized || actual is not { } box || !Differs(box, target))
        {
            return false;
        }

        while (_corrections.Count > 0 && nowMs - _corrections.Peek() >= WindowMs)
        {
            _corrections.Dequeue();
        }

        if (_corrections.Count >= MaxCorrections)
        {
            return false;
        }

        _corrections.Enqueue(nowMs);
        return true;
    }
}
