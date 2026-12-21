using SpreadFolder.Core.Layout;
using SpreadFolder.Core.Stores;

namespace SpreadFolder.Core.Tests;

public class OverlayCutOutTests
{
    [Fact]
    public void Overlay_OverThePage_IsCutInThePageWindowsOwnPixels()
    {
        // the page from (0, 100) on a 1920 x 1080 screen, the overlay 280 px wide from the left edge, the whole height
        var page = new PixelRect(0, 100, 1920, 980);

        Assert.Equal(new PixelRect(0, 0, 280, 980), OverlayCutOut.LocalHole(new PixelRect(0, 0, 280, 1080), page));

        // halfway through its slide (partly left of the screen)
        Assert.Equal(new PixelRect(0, 0, 140, 980), OverlayCutOut.LocalHole(new PixelRect(-140, 0, 280, 1080), page));
    }

    [Fact]
    public void Overlay_NotReachingThePage_CutsNothing()
    {
        // a page of a pane group on the right; the overlay ends left of it, or has not slid in yet
        var page = new PixelRect(960, 100, 960, 980);

        Assert.Null(OverlayCutOut.LocalHole(new PixelRect(0, 0, 280, 1080), page));
        Assert.Null(OverlayCutOut.LocalHole(new PixelRect(-280, 0, 280, 1080), new PixelRect(0, 100, 1920, 980)));
        Assert.Equal(new PixelRect(0, 0, 40, 980), OverlayCutOut.LocalHole(new PixelRect(0, 0, 1000, 1080), page));
    }
}
