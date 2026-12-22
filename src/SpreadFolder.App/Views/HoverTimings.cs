using SpreadFolder.Core.Stores;

namespace SpreadFolder.Views;

/// <summary>
/// Hover-intent timings (§9.6). Kept together so they are easy to tune after user feedback (R1).
/// </summary>
public static class HoverTimings
{
    /// <summary>
    /// Hover on a card before its overlay appears (設定「中身の一覧が開くまで」,
    /// <see cref="AppSettings.CascadeDelayMs"/>; set by <see cref="Apply"/>).
    /// </summary>
    public static TimeSpan Overlay { get; private set; } = TimeSpan.FromMilliseconds(AppSettings.CascadeDelayMsDefault);

    /// <summary>
    /// How much longer the first wait (<see cref="ForFirst"/>) is while the main window is not the active
    /// one, so that a pointer crossing a SpreadFolder that shows behind another app opens nothing.
    /// </summary>
    private static readonly TimeSpan OverlayInactiveExtra = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// The first wait on a card or an anchor: <see cref="Preview"/> when it opens a preview (a file card,
    /// a details row's file name), else <see cref="Overlay"/>; <see cref="OverlayInactiveExtra"/> longer
    /// while the main window is inactive.
    /// </summary>
    public static TimeSpan ForFirst(bool preview, bool windowActive)
    {
        var wait = preview ? Preview : Overlay;
        return windowActive ? wait : wait + OverlayInactiveExtra;
    }

    /// <summary>How often a cascade opened over the inactive main window checks that the foreground window is still the same.</summary>
    public static readonly TimeSpan ForegroundWatch = TimeSpan.FromMilliseconds(250);

    /// <summary>Rest on a folder row before its child flyout opens (<see cref="AppSettings.FlyoutDelayMs"/>).</summary>
    public static TimeSpan Open { get; private set; } = TimeSpan.FromMilliseconds(AppSettings.FlyoutDelayMsDefault);

    /// <summary>
    /// Rest before a preview appears: on a previewable row of a list, a file card or a details row's file
    /// name (<see cref="AppSettings.PreviewDelayMs"/>).
    /// </summary>
    public static TimeSpan Preview { get; private set; } = TimeSpan.FromMilliseconds(AppSettings.PreviewDelayMsDefault);

    /// <summary>
    /// Rest on a text preview before it reads on past its excerpt and scrolls: fixed at the overlay's
    /// default wait, not the setting (it is a reading pause, not an opening one).
    /// </summary>
    public static readonly TimeSpan PreviewRead = TimeSpan.FromMilliseconds(AppSettings.CascadeDelayMsDefault);

    /// <summary>Time on a file row / blank space before the open child closes.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(300);

    /// <summary>Time outside the card and every flyout before everything closes.</summary>
    public static readonly TimeSpan Exit = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Menu aim: a pointer heading for an open child flyout or preview counts as still on its way
    /// there only if it moved within this time. While it is on its way, the open, grace, exit,
    /// preview and preview-close timers do not act when they fire but start again (their own
    /// interval is the re-check).
    /// Shorter than the default T_open (150 ms), so a pointer that stops gets the usual decision at
    /// the next tick at the latest; with a shorter wait set (down to 50 ms) a stop is decided up to
    /// this much later. Pointer moves come every few ms while it moves.
    /// </summary>
    public static readonly TimeSpan AimMoving = TimeSpan.FromMilliseconds(100);

    /// <summary>Rest on the blank area of a pane before its folder's path shows (#34): as the tips of the tabs.</summary>
    public static readonly TimeSpan BlankTip = TimeSpan.FromMilliseconds(700);

    public static readonly TimeSpan OverlayFadeIn = TimeSpan.FromMilliseconds(150);

    public static readonly TimeSpan OverlayFadeOut = TimeSpan.FromMilliseconds(120);

    public static readonly TimeSpan FlyoutFadeIn = TimeSpan.FromMilliseconds(90);

    /// <summary>A listing slower than this shows "応答がありません（待機中…）" (§7.5).</summary>
    public static readonly TimeSpan Slow = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Takes the waits from the settings (clamped again: a hand-edited file reaches here through
    /// Normalize, but this keeps a zero interval out of the timers whatever the caller). Called at
    /// startup and on OK in the settings; the cascade reads the values when a wait starts.
    /// </summary>
    public static void Apply(int cascadeMs, int flyoutMs, int previewMs)
    {
        Overlay = TimeSpan.FromMilliseconds(AppSettings.ClampHoverDelayMs(cascadeMs));
        Open = TimeSpan.FromMilliseconds(AppSettings.ClampHoverDelayMs(flyoutMs));
        Preview = TimeSpan.FromMilliseconds(AppSettings.ClampHoverDelayMs(previewMs));
    }
}
