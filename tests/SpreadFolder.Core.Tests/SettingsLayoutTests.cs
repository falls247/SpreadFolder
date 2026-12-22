using System.Text.RegularExpressions;

namespace SpreadFolder.Core.Tests;

/// <summary>
/// The settings window's pages (#27) read from its XAML: every setting is on exactly one page, on the page it was
/// grouped into, and each tab has its page. The window itself has no automated test (App layer): this guards the
/// regrouping against a setting lost or doubled when sections move between pages.
/// </summary>
public class SettingsLayoutTests
{
    private static readonly string[] Pages =
        ["PageView", "PageCards", "PagePreview", "PageActions", "PageFolders", "PagePanes", "PageHistory", "PageData"];

    /// <summary>The check boxes and choices of each page (IsChecked bindings), in the order they show.</summary>
    private static readonly Dictionary<string, string[]> Expected = new()
    {
        ["PageView"] = ["IsThemeSystem", "IsThemeLight", "IsThemeDark", "IsSelected", "FullScreen", "FullScreenShowTaskbar", "IsMessageTop", "IsMessageBottom", "IsMessageOff"],
        ["PageCards"] = ["ShowCardPreviews", "ShowSyncOverlays", "CropCardThumbnails", "DetailsCascadeOnNameColumn"],
        ["PagePreview"] = ["IsPreviewSmall", "IsPreviewMedium", "IsPreviewLarge", "IsPreviewExtraLarge", "IsPreviewFree", "MarkdownPreview", "VideoPreview", "ArchiveBrowse"],
        ["PageActions"] = ["OpenOnDoubleClick", "OpenWebPagesInApp", "AddressWebSearch", "IsSearchGoogle", "IsSearchBing", "IsSearchYahoo", "ConfirmExecutables", "IsItemMenuApp", "IsItemMenuWindows", "OpenExplorerInNewTab"],
        ["PageFolders"] = ["ShowHidden", "ShowDotItems", "IsSearchFolderOnly", "IsSearchRecursive", "IsAutoRefreshOff", "IsAutoRefreshInterval"],
        ["PagePanes"] = ["AllowDuplicateTabs", "AutoShortenTabs", "PaneCloseClosesTab", "ShowPaneLabel", "IsPaneLabelName", "IsPaneLabelPath", "IsPaneLabelTop", "IsPaneLabelBottom", "PaneAutoRecord", "PaneReuseOpenTabs"],
        ["PageHistory"] = ["IncludeWindowsRecent", "AddToWindowsRecent"],
        ["PageData"] = ["StartAtLogin", "KeepRunningOnClose"],
    };

    /// <summary>The input boxes (x:Name) of each page: SettingsWindow.OnOk shows the page of an invalid number box.</summary>
    private static readonly Dictionary<string, string[]> Boxes = new()
    {
        ["PageCards"] = ["NameLinesBox", "CascadeDelayBox", "FlyoutDelayBox"],
        ["PagePreview"] = ["PreviewDelayBox"],
        ["PageFolders"] = ["IntervalBox"],
        ["PagePanes"] = ["ShortTabCharsBox", "MaxPanesBox", "PaneNameBox"],
        ["PageHistory"] = ["RecentBox", "FrequentBox"],
        ["PageData"] = ["CacheBox", "MemoryBox", "HiddenBox"],
    };

    [Fact]
    public void EachSetting_IsOnTheOnePageItWasGroupedInto()
    {
        var pages = PagesOf(ReadXaml());

        Assert.Equal(Pages, pages.Keys);
        foreach (string page in Pages)
        {
            var checks = Regex.Matches(pages[page], @"IsChecked=""\{Binding (\w+)").Select(m => m.Groups[1].Value).ToArray();
            Assert.Equal(Expected[page], checks);
            var boxes = Regex.Matches(pages[page], @"x:Name=""(\w+Box)""").Select(m => m.Groups[1].Value).ToArray();
            Assert.Equal(Boxes.GetValueOrDefault(page, []).Order(), boxes.Order());
        }
    }

    [Fact]
    public void EachTab_HasItsPage_InTheSameOrderAsTheCodeBehindPairsThem()
    {
        string xaml = ReadXaml();
        var tabs = Regex.Matches(xaml, @"<RadioButton x:Name=""(Tab\w+)""[^>]*GroupName=""Page""").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(Pages.Select(p => "Tab" + p[4..]), tabs);

        string code = File.ReadAllText(Path.Combine(RepoRoot(), "src", "SpreadFolder.App", "Views", "SettingsWindow.xaml.cs"));
        Assert.Contains($"_tabs = [{string.Join(", ", tabs)}];", code);
        Assert.Contains($"_pages = [{string.Join(", ", Pages)}];", code);
    }

    private static string ReadXaml() =>
        File.ReadAllText(Path.Combine(RepoRoot(), "src", "SpreadFolder.App", "Views", "SettingsWindow.xaml"));

    /// <summary>Each page's XAML, from its StackPanel to the next page (pages do not nest).</summary>
    private static Dictionary<string, string> PagesOf(string xaml)
    {
        var starts = Regex.Matches(xaml, @"<StackPanel x:Name=""(Page\w+)""").ToList();
        var pages = new Dictionary<string, string>();
        for (int i = 0; i < starts.Count; i++)
        {
            int end = i + 1 < starts.Count ? starts[i + 1].Index : xaml.IndexOf("</ScrollViewer>", StringComparison.Ordinal);
            pages[starts[i].Groups[1].Value] = xaml[starts[i].Index..end];
        }

        return pages;
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SpreadFolder.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("SpreadFolder.sln not found above the test's folder.");
    }
}
