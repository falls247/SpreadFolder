namespace SpreadFolder.Core.Layout;

/// <summary>The search engine of アドレスバーでWEB検索 (settings dialog, saved in settings.json as <c>web_search_engine</c>).</summary>
public enum WebSearchEngine
{
    Google,
    Bing,

    /// <summary>Yahoo! JAPAN (search.yahoo.co.jp): the Yahoo the app's users mean.</summary>
    Yahoo,
}

/// <summary>Conversion between <see cref="WebSearchEngine"/> and its settings.json value, and the page of a query.</summary>
public static class WebSearchEngines
{
    public const string Google = "google";
    public const string Bing = "bing";
    public const string Yahoo = "yahoo";

    public static string ToSetting(WebSearchEngine engine) => engine switch
    {
        WebSearchEngine.Bing => Bing,
        WebSearchEngine.Yahoo => Yahoo,
        _ => Google,
    };

    /// <summary>Reads a settings value (case-insensitive); missing or unknown values are <see cref="WebSearchEngine.Google"/>.</summary>
    public static WebSearchEngine FromSetting(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        Bing => WebSearchEngine.Bing,
        Yahoo => WebSearchEngine.Yahoo,
        _ => WebSearchEngine.Google,
    };

    public static string DisplayName(WebSearchEngine engine) => engine switch
    {
        WebSearchEngine.Bing => "Bing",
        WebSearchEngine.Yahoo => "Yahoo! JAPAN",
        _ => "Google",
    };

    /// <summary>The result page of <paramref name="query"/> (trimmed; escaped for the URL).</summary>
    public static string QueryUrl(WebSearchEngine engine, string query)
    {
        string q = Uri.EscapeDataString(query.Trim());
        return engine switch
        {
            WebSearchEngine.Bing => "https://www.bing.com/search?q=" + q,
            WebSearchEngine.Yahoo => "https://search.yahoo.co.jp/search?p=" + q,
            _ => "https://www.google.com/search?q=" + q,
        };
    }

    /// <summary>
    /// The query of text typed as <c>? words</c> (a search whatever the words are, also a program's name such as
    /// <c>? cmd</c>); null when the text does not start with <c>?</c> or nothing follows it.
    /// </summary>
    public static string? ForcedQuery(string? typed)
    {
        string text = (typed ?? string.Empty).Trim();
        if (text.Length < 2 || text[0] is not ('?' or '？'))
        {
            return null;
        }

        string query = text[1..].Trim();
        return query.Length == 0 ? null : query;
    }
}
