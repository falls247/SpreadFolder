using SpreadFolder.Core.Stores;

namespace SpreadFolder.Core.Layout;

/// <summary>
/// The hole cut in a web page's window for the overlay sidebar (#24 follow-up): WPF cannot draw over the page (the
/// WebView2 is a window of its own), and hiding the page left only the background (near black in the dark theme). The
/// part of the page under the overlay is cut out of the page's window, so that the sidebar WPF draws there shows and the
/// rest of the page stays live. This only computes; the window applies it (<c>BrowserView.CutOut</c>).
/// </summary>
public static class OverlayCutOut
{
    /// <summary>
    /// The part of <paramref name="overlay"/> (screen pixels) over the page at <paramref name="page"/> (screen pixels), in
    /// the page window's own pixels; null when they do not meet (the page keeps its whole window).
    /// </summary>
    public static PixelRect? LocalHole(PixelRect overlay, PixelRect page)
    {
        int left = Math.Max(overlay.Left, page.Left);
        int top = Math.Max(overlay.Top, page.Top);
        int right = Math.Min(overlay.Left + overlay.Width, page.Left + page.Width);
        int bottom = Math.Min(overlay.Top + overlay.Height, page.Top + page.Height);
        if (right <= left || bottom <= top)
        {
            return null;
        }

        return new PixelRect(left - page.Left, top - page.Top, right - left, bottom - top);
    }
}
