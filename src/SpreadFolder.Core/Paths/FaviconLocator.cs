using System.Net;
using System.Text.RegularExpressions;

namespace SpreadFolder.Core.Paths;

/// <summary>
/// Where the icon of a web site (its favicon) is: the key a site's icon is kept under (<see cref="KeyOf"/>) and the
/// addresses to try for it (<see cref="CandidatesOf"/>: the page's &lt;link rel="icon"&gt;s, then /favicon.ico). Only the
/// site itself is asked: no service of anyone else.
/// </summary>
public static partial class FaviconLocator
{
    /// <summary>
    /// The site of an http(s) URL as its icon's key: scheme, host and port in lower case (<c>https://example.com:443</c>).
    /// Null for anything else (file:, a blank, a broken URL): no icon is looked for.
    /// </summary>
    public static string? KeyOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || uri.Host.Length == 0)
        {
            return null;
        }

        return $"{uri.Scheme}://{uri.Host.ToLowerInvariant()}:{uri.Port}";
    }

    /// <summary>
    /// The icon addresses to try for the page <paramref name="pageUri"/> whose HTML is <paramref name="html"/> (null: not
    /// read): each &lt;link rel="icon" / "shortcut icon" / "apple-touch-icon"&gt; in the page's order (icons before
    /// apple-touch-icons, resolved against the page or its &lt;base href&gt;; SVG and data: left out: they cannot be shown),
    /// then the site's /favicon.ico. No address twice; only http(s).
    /// </summary>
    public static IReadOnlyList<Uri> CandidatesOf(Uri pageUri, string? html)
    {
        var icons = new List<Uri>();
        var touch = new List<Uri>();
        if (!string.IsNullOrEmpty(html))
        {
            Uri baseUri = pageUri;
            if (BaseTag().Match(html) is { Success: true } b
                && AttributeOf(b.Value, "href") is { } baseHref
                && Uri.TryCreate(pageUri, baseHref, out Uri? resolvedBase))
            {
                baseUri = resolvedBase;
            }

            foreach (Match link in LinkTag().Matches(html))
            {
                string tag = link.Value;
                if (AttributeOf(tag, "rel") is not { } rel || AttributeOf(tag, "href") is not { } href)
                {
                    continue;
                }

                var rels = rel.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                bool isIcon = rels.Contains("icon");
                bool isTouch = rels.Contains("apple-touch-icon") || rels.Contains("apple-touch-icon-precomposed");
                if ((!isIcon && !isTouch) || IsSvg(tag, href) || !Uri.TryCreate(baseUri, href, out Uri? icon) || !IsWeb(icon))
                {
                    continue;
                }

                (isIcon ? icons : touch).Add(icon);
            }
        }

        var all = new List<Uri>();
        foreach (var uri in icons.Concat(touch).Append(new Uri(pageUri, "/favicon.ico")))
        {
            if (!all.Contains(uri))
            {
                all.Add(uri);
            }
        }

        return all;
    }

    private static bool IsWeb(Uri uri) => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;

    private static bool IsSvg(string tag, string href) =>
        string.Equals(AttributeOf(tag, "type"), "image/svg+xml", StringComparison.OrdinalIgnoreCase)
        || href.Split('?', '#')[0].EndsWith(".svg", StringComparison.OrdinalIgnoreCase);

    /// <summary>The value of the attribute <paramref name="name"/> of a tag (quoted or not, HTML entities decoded), or null.</summary>
    private static string? AttributeOf(string tag, string name)
    {
        foreach (Match m in Attribute().Matches(tag))
        {
            if (string.Equals(m.Groups["name"].Value, name, StringComparison.OrdinalIgnoreCase))
            {
                string value = m.Groups["dq"].Success ? m.Groups["dq"].Value : m.Groups["sq"].Success ? m.Groups["sq"].Value : m.Groups["bare"].Value;
                value = WebUtility.HtmlDecode(value).Trim();
                return value.Length == 0 ? null : value;
            }
        }

        return null;
    }

    [GeneratedRegex(@"<link\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LinkTag();

    [GeneratedRegex(@"<base\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BaseTag();

    [GeneratedRegex("""(?<name>[a-zA-Z_:][-a-zA-Z0-9_:.]*)\s*=\s*(?:"(?<dq>[^"]*)"|'(?<sq>[^']*)'|(?<bare>[^\s"'>]+))""")]
    private static partial Regex Attribute();
}
