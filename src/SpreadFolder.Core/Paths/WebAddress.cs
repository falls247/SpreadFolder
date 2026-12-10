namespace SpreadFolder.Core.Paths;

/// <summary>
/// Web addresses for the browser tab: what the address bar takes as a URL, what a saved tab may
/// show, and the <c>file:</c> URI of a local page. Only an explicit <c>http://</c> / <c>https://</c>,
/// a name starting with <c>www.</c> and <c>localhost</c> count as typed URLs: a bare <c>readme.md</c>
/// or <c>notes.txt</c> is a name in the folder (or a command), never a site.
/// </summary>
public static class WebAddress
{
    /// <summary>True when <paramref name="text"/> starts with <c>http://</c> or <c>https://</c> (any case).</summary>
    public static bool HasWebScheme(string? text) =>
        text is not null
        && (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The absolute URL <paramref name="typed"/> stands for, or null when it is no web address:
    /// <c>https://x/…</c> as it is, <c>www.x…</c> with <c>https://</c>, <c>localhost[:port][/…]</c> with <c>http://</c>.
    /// Text with a space is never a URL (it is a command line).
    /// </summary>
    public static string? FromTyped(string? typed)
    {
        string text = (typed ?? string.Empty).Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace))
        {
            return null;
        }

        if (HasWebScheme(text))
        {
            return WebUrlOrNull(text);
        }

        if (text.Length > 4 && text.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && text[4] != '.')
        {
            return WebUrlOrNull("https://" + text);
        }

        if (text.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)
            && (text.Length == 9 || text[9] is ':' or '/'))
        {
            return WebUrlOrNull("http://" + text);
        }

        return null;
    }

    /// <summary>
    /// A URL a browser tab may show (a saved or opened one): absolute <c>http</c>, <c>https</c> with a host,
    /// or <c>file</c>. Anything else (<c>javascript:</c>, <c>steam://</c>, a relative text) is refused.
    /// </summary>
    public static bool IsShowable(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeFile
            || ((uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0);
    }

    /// <summary>The <c>file:</c> URI of a local or network path (<c>C:\a b.html</c> → <c>file:///C:/a%20b.html</c>), or null.</summary>
    public static string? FileUri(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !PathTools.IsFullyQualified(path))
        {
            return null;
        }

        return Uri.TryCreate(path, UriKind.Absolute, out Uri? uri) && uri.IsFile ? uri.AbsoluteUri : null;
    }

    /// <summary>
    /// What a tab shows for a URL with no page title yet: its host (<c>www.example.com</c>), or the file
    /// name of a <c>file:</c> URL, or the text itself.
    /// </summary>
    public static string ShortName(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return string.Empty;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return url;
        }

        if (uri.IsFile)
        {
            string name = System.IO.Path.GetFileName(uri.LocalPath);
            return name.Length > 0 ? name : uri.LocalPath;
        }

        return uri.Host.Length > 0 ? uri.Host : url;
    }

    private static string? WebUrlOrNull(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.Host.Length > 0
            ? uri.AbsoluteUri
            : null;
}
