using SpreadFolder.Core.Paths;

namespace SpreadFolder.Core.Tests;

public class FaviconLocatorTests
{
    [Theory]
    [InlineData("https://Example.com/a/b?q=1", "https://example.com:443")]
    [InlineData("http://intra.example:8080/x", "http://intra.example:8080")]
    [InlineData("file:///C:/a.html", null)]
    [InlineData("not a url", null)]
    [InlineData(null, null)]
    public void KeyOf_IsTheSite_AndNullForAnythingButHttp(string? url, string? key) =>
        Assert.Equal(key, FaviconLocator.KeyOf(url));

    [Fact]
    public void CandidatesOf_TakesIconLinksFirst_ResolvesThem_SkipsSvg_AndEndsWithFaviconIco()
    {
        var page = new Uri("https://example.com/docs/page.html");
        const string html = """
            <html><head>
            <link rel="apple-touch-icon" href="/touch.png">
            <link rel="stylesheet" href="/site.css">
            <link href='img/icon.png?v=2' rel='shortcut icon'>
            <link rel="icon" type="image/svg+xml" href="/icon.svg">
            <LINK REL=icon HREF=https://cdn.example.net/fav.ico>
            <link rel="icon" href="data:image/png;base64,AAAA">
            <link rel="icon" href="/favicon.ico">
            </head></html>
            """;

        Assert.Equal(
            [
                "https://example.com/docs/img/icon.png?v=2",
                "https://cdn.example.net/fav.ico",
                "https://example.com/favicon.ico",
                "https://example.com/touch.png",
            ],
            FaviconLocator.CandidatesOf(page, html).Select(u => u.AbsoluteUri));
    }

    [Fact]
    public void CandidatesOf_WithoutAPage_IsTheSitesFaviconIco_AndHonorsBaseHref()
    {
        var page = new Uri("https://example.com/a/b");
        Assert.Equal(["https://example.com/favicon.ico"], FaviconLocator.CandidatesOf(page, null).Select(u => u.AbsoluteUri));

        const string html = """<base href="https://static.example.com/root/"><link rel="icon" href="i.png">""";
        Assert.Equal(
            ["https://static.example.com/root/i.png", "https://example.com/favicon.ico"],
            FaviconLocator.CandidatesOf(page, html).Select(u => u.AbsoluteUri));
    }
}
