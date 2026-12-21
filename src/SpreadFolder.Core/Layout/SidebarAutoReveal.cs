namespace SpreadFolder.Core.Layout;

/// <summary>What <see cref="SidebarAutoReveal.Tick"/> asks the window to do with the overlay sidebar.</summary>
public enum SidebarRevealAction
{
    None,
    Open,
    Close,
}

/// <summary>
/// When the hidden sidebar opens by itself as an overlay (#24): the pointer rests at the window's left
/// edge (left of the sidebar toggle) for <see cref="OpenDelayMs"/>; it closes once the pointer has been
/// off the sidebar, its lists (cascade) and the preview for <see cref="CloseDelayMs"/>. A menu, a drag or
/// a held preview keeps it open; leaving the window (not active) or showing the sidebar closes it at once.
/// The window polls the pointer (a web page is a window of its own: WPF sees no mouse over it) and calls
/// <see cref="Tick"/> with what it found; this decides only.
/// </summary>
public sealed class SidebarAutoReveal
{
    public const int OpenDelayMs = 150;
    public const int CloseDelayMs = 300;

    /// <summary>When the condition for the next change (open, or close) began; null while it does not hold.</summary>
    private long? _since;

    /// <summary>The overlay is open (after an <see cref="SidebarRevealAction.Open"/>, until a <see cref="SidebarRevealAction.Close"/> or <see cref="Reset"/>).</summary>
    public bool IsShown { get; private set; }

    /// <summary>How far (DIP) the band reaches past the toggle's left edge (asked for 5 more than the edge alone).</summary>
    public const double ZoneBeyondToggle = 5;

    /// <summary>
    /// The point is in the band that opens the overlay: inside the window's height, left of
    /// <paramref name="toggleLeft"/> (the toggle's left edge) + <see cref="ZoneBeyondToggle"/>.
    /// </summary>
    public static bool IsInRevealZone(double x, double y, double windowHeight, double toggleLeft) =>
        x >= 0 && x < toggleLeft + ZoneBeyondToggle && y >= 0 && y < windowHeight;

    /// <param name="allowed">The sidebar is hidden and the window is the one in use (active, or showing its lists).</param>
    /// <param name="inZone">The pointer is in the band at the left edge (<see cref="IsInRevealZone"/>).</param>
    /// <param name="overSidebar">The pointer is over the overlay, a list of the cascade or the preview.</param>
    /// <param name="busy">A menu is open, a drag runs, a preview is held, the pointer is captured: nothing closes it.</param>
    /// <param name="nowMs">A monotonic clock in milliseconds.</param>
    public SidebarRevealAction Tick(bool allowed, bool inZone, bool overSidebar, bool busy, long nowMs)
    {
        if (!allowed)
        {
            _since = null;
            if (IsShown)
            {
                IsShown = false;
                return SidebarRevealAction.Close;
            }

            return SidebarRevealAction.None;
        }

        bool wanted = IsShown ? !(inZone || overSidebar || busy) : inZone;
        if (!wanted)
        {
            _since = null;
            return SidebarRevealAction.None;
        }

        _since ??= nowMs;
        if (nowMs - _since.Value < (IsShown ? CloseDelayMs : OpenDelayMs))
        {
            return SidebarRevealAction.None;
        }

        _since = null;
        IsShown = !IsShown;
        return IsShown ? SidebarRevealAction.Open : SidebarRevealAction.Close;
    }

    /// <summary>The overlay went another way (the sidebar was shown with the toggle): back to closed, no timer.</summary>
    public void Reset()
    {
        IsShown = false;
        _since = null;
    }
}
