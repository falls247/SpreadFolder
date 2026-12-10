using SpreadFolder.Core.Layout;

namespace SpreadFolder.Core.Tests;

public class WebSearchEngineTests
{
    [Theory]
    [InlineData(null, "https://www.google.com/search?q=a%20%26%20b")]
    [InlineData("BING", "https://www.bing.com/search?q=a%20%26%20b")]
    [InlineData("yahoo", "https://search.yahoo.co.jp/search?p=a%20%26%20b")]
    [InlineData("unknown", "https://www.google.com/search?q=a%20%26%20b")]
    public void QueryUrl_EscapesTheQuery_UnknownEngineIsGoogle(string? setting, string expected)
    {
        Assert.Equal(expected, WebSearchEngines.QueryUrl(WebSearchEngines.FromSetting(setting), " a & b "));
    }

    [Theory]
    [InlineData("? cmd", "cmd")]
    [InlineData("？天気 東京", "天気 東京")]
    [InlineData("?", null)]
    [InlineData("cmd", null)]
    [InlineData("a?b", null)]
    public void ForcedQuery_OnlyALeadingQuestionMark(string typed, string? expected)
    {
        Assert.Equal(expected, WebSearchEngines.ForcedQuery(typed));
    }
}
