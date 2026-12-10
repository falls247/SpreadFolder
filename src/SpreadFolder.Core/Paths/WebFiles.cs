namespace SpreadFolder.Core.Paths;

/// <summary>
/// Files that are web pages, which the browser tab can show (「このアプリのタブブラウザで開く」 and the
/// setting <c>open_web_pages_in_app</c>): an internet shortcut (<c>.url</c>, its page read by
/// <see cref="InternetShortcut"/>) and a local page (<c>.html</c>, <c>.htm</c>, shown by its <c>file:</c> URI).
/// </summary>
public static class WebFiles
{
    private static readonly HashSet<string> PageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".html", ".htm" };

    /// <summary>True for a <c>.url</c>, <c>.html</c> or <c>.htm</c> file name (by its extension only).</summary>
    public static bool IsWebFile(string? path) => IsInternetShortcut(path) || IsLocalPage(path);

    public static bool IsInternetShortcut(string? path) =>
        !string.IsNullOrEmpty(path) && string.Equals(System.IO.Path.GetExtension(path), ".url", StringComparison.OrdinalIgnoreCase);

    public static bool IsLocalPage(string? path) =>
        !string.IsNullOrEmpty(path) && PageExtensions.Contains(System.IO.Path.GetExtension(path));

    /// <summary>
    /// The URL a browser tab shows for <paramref name="path"/>: the <c>file:</c> URI of a local page, or the
    /// http / https page of an internet shortcut (<paramref name="shortcutText"/>: the .url file's text, read by
    /// the caller off the UI thread). Null when the tab cannot show it (another scheme, a broken file): it then
    /// opens with its app as before.
    /// </summary>
    public static string? UrlOf(string path, string? shortcutText = null)
    {
        if (IsLocalPage(path))
        {
            return WebAddress.FileUri(path);
        }

        if (IsInternetShortcut(path) && InternetShortcut.UrlOf(shortcutText) is { } url
            && WebAddress.HasWebScheme(url) && WebAddress.IsShowable(url))
        {
            return url;
        }

        return null;
    }
}
