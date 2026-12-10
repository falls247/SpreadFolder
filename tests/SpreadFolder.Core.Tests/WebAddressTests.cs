using SpreadFolder.Core.Paths;

namespace SpreadFolder.Core.Tests;

public class WebAddressTests
{
    [Theory]
    [InlineData("https://example.com/a?b=1", "https://example.com/a?b=1")]
    [InlineData("  HTTP://Intra.local  ", "http://intra.local/")]
    [InlineData("www.example.com", "https://www.example.com/")]
    [InlineData("localhost:5173/app", "http://localhost:5173/app")]
    [InlineData("localhost", "http://localhost/")]
    [InlineData("readme.md", null)]         // a name in the folder, not a site
    [InlineData("www", null)]
    [InlineData(@"C:\x", null)]
    [InlineData("localhostess", null)]
    [InlineData("https://example.com x", null)] // a space: a command line
    [InlineData("https://", null)]
    public void FromTyped_OnlyExplicitAddressesAreUrls(string typed, string? url) =>
        Assert.Equal(url, WebAddress.FromTyped(typed));

    [Theory]
    [InlineData("https://example.com", true)]
    [InlineData("file:///E:/docs/a.html", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("steam://run/1", false)]
    [InlineData("example.com", false)]
    [InlineData("", false)]
    public void IsShowable_RefusesOtherSchemes(string url, bool showable) =>
        Assert.Equal(showable, WebAddress.IsShowable(url));
}

public class WebFilesTests
{
    [Fact]
    public void InternetShortcut_ReadsTheUrlOfItsSection()
    {
        string text = "\uFEFF[DEFAULT]\r\nBASEURL=https://wrong.example\r\n; comment\r\n[InternetShortcut]\r\nIconIndex=0\r\n url = https://example.com/page \r\n";
        Assert.Equal("https://example.com/page", InternetShortcut.UrlOf(text));
        Assert.Null(InternetShortcut.UrlOf("URL=https://example.com\r\n"));         // no section
        Assert.Null(InternetShortcut.UrlOf("[InternetShortcut]\r\nURL=\r\n"));     // no value
    }

    [Fact]
    public void UrlOf_LocalPagesAndHttpShortcuts_OtherSchemesStayWithTheirApp()
    {
        Assert.Equal("file:///E:/docs/a%20b.html", WebFiles.UrlOf(@"E:\docs\a b.html"));
        Assert.Equal("https://example.com/", WebFiles.UrlOf(@"E:\x.URL", "[InternetShortcut]\nURL=https://example.com/"));
        Assert.Null(WebFiles.UrlOf(@"E:\game.url", "[InternetShortcut]\nURL=steam://rungameid/1"));
        Assert.Null(WebFiles.UrlOf(@"E:\broken.url", null));
        Assert.False(WebFiles.IsWebFile(@"E:\a.pdf"));
    }
}
