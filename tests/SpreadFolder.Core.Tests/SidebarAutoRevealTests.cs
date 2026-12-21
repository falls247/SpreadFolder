using SpreadFolder.Core.Layout;

namespace SpreadFolder.Core.Tests;

public class SidebarAutoRevealTests
{
    [Fact]
    public void RestingAtTheEdge_OpensAfterTheDelay_AndPassingBySooner_DoesNot()
    {
        var reveal = new SidebarAutoReveal();

        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, true, false, false, 0));
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, false, false, 100)); // left the edge: starts over
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, true, false, false, 200));
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, true, false, false, 200 + SidebarAutoReveal.OpenDelayMs - 1));
        Assert.Equal(SidebarRevealAction.Open, reveal.Tick(true, true, false, false, 200 + SidebarAutoReveal.OpenDelayMs));
        Assert.True(reveal.IsShown);
    }

    [Fact]
    public void Open_StaysWhileOverTheSidebarOrItsListsOrBusy_AndClosesAfterTheDelayOff()
    {
        var reveal = Opened();

        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, true, false, 1000)); // over the sidebar / a list / the preview
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, false, true, 5000)); // a menu or a drag
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, false, false, 6000));
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, true, false, 6200)); // back over it: the wait starts over
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, false, false, 6300));
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, false, false, 6300 + SidebarAutoReveal.CloseDelayMs - 1));
        Assert.Equal(SidebarRevealAction.Close, reveal.Tick(true, false, false, false, 6300 + SidebarAutoReveal.CloseDelayMs));
        Assert.False(reveal.IsShown);
    }

    [Fact]
    public void NotAllowed_ClosesAtOnce_AndNeverOpens()
    {
        var reveal = Opened();

        Assert.Equal(SidebarRevealAction.Close, reveal.Tick(false, false, true, true, 1000));
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(false, true, false, false, 2000));
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(false, true, false, false, 9000));
    }

    [Fact]
    public void Inactive_OpensOnlyWithThePointerOnTheWindow_AndStaysUntilThePointerHasLeftForTheDelay()
    {
        var reveal = new SidebarAutoReveal();

        Assert.False(reveal.InUse(active: false, listsOpen: false, pointerOnWindow: false)); // under another app
        Assert.True(reveal.InUse(active: false, listsOpen: false, pointerOnWindow: true)); // #32
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, true, false, false, 0));
        Assert.Equal(SidebarRevealAction.Open, reveal.Tick(true, true, false, false, SidebarAutoReveal.OpenDelayMs));

        // the pointer goes on to another app: not closed at once, but after the delay off it
        Assert.True(reveal.InUse(active: false, listsOpen: false, pointerOnWindow: false));
        Assert.Equal(SidebarRevealAction.None, reveal.Tick(true, false, false, false, 1000));
        Assert.Equal(SidebarRevealAction.Close, reveal.Tick(true, false, false, false, 1000 + SidebarAutoReveal.CloseDelayMs));
        Assert.False(reveal.InUse(active: false, listsOpen: false, pointerOnWindow: false));
    }

    [Fact]
    public void OpenedWhileActive_OrActivatedSince_ClosesAtOnceWhenTheWindowIsLeft()
    {
        var reveal = new SidebarAutoReveal();
        Assert.True(reveal.InUse(active: false, listsOpen: false, pointerOnWindow: true));
        reveal.Tick(true, true, false, false, 0);
        reveal.Tick(true, true, false, false, SidebarAutoReveal.OpenDelayMs); // opened while inactive
        Assert.True(reveal.InUse(active: true, listsOpen: false, pointerOnWindow: true)); // a click in it activates

        Assert.False(reveal.InUse(active: false, listsOpen: false, pointerOnWindow: true)); // another app took it
        Assert.Equal(SidebarRevealAction.Close, reveal.Tick(false, false, true, false, 1000));
        Assert.True(reveal.InUse(active: false, listsOpen: true, pointerOnWindow: false)); // its lists keep it in use
    }

    [Theory]
    [InlineData(0, 10, true)]
    [InlineData(7.9, 599, true)]
    [InlineData(12.9, 10, true)] // 5 past the toggle's left edge (8)
    [InlineData(13, 10, false)]
    [InlineData(-1, 10, false)]  // outside the window
    [InlineData(3, 600, false)]
    public void TheZone_ReachesFivePastTheTogglesLeftEdge_OverTheWholeHeight(double x, double y, bool inside) =>
        Assert.Equal(inside, SidebarAutoReveal.IsInRevealZone(x, y, 600, 8));

    private static SidebarAutoReveal Opened()
    {
        var reveal = new SidebarAutoReveal();
        reveal.Tick(true, true, false, false, 0);
        Assert.Equal(SidebarRevealAction.Open, reveal.Tick(true, true, false, false, SidebarAutoReveal.OpenDelayMs));
        return reveal;
    }
}
