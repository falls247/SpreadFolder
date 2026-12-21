using SpreadFolder.Core.Layout;

namespace SpreadFolder.Core.Tests;

public class FullScreenBoundsTests
{
    private static readonly ScreenBox Monitor = new(0, 0, 1920, 1080);
    private static readonly ScreenBox Work = new(0, 0, 1920, 1032); // taskbar at the bottom

    [Fact]
    public void Target_IsTheWorkAreaWithTheTaskbarShown_AndTheWholeMonitorOtherwise()
    {
        Assert.Equal(Work, FullScreenBounds.Target(Monitor, Work, showTaskbar: true));
        Assert.Equal(Monitor, FullScreenBounds.Target(Monitor, Work, showTaskbar: false));
    }

    [Fact]
    public void ReMaximizedOverTheTaskbar_IsCorrected_AndTheRightRectangleOrAWindowNotShownIsNot()
    {
        var bounds = new FullScreenBounds();

        // a monitor plugged in: Windows maximized the window over the whole monitor although the taskbar is to show
        Assert.True(bounds.ShouldCorrect(true, true, Monitor, Work, 0));
        Assert.False(bounds.ShouldCorrect(true, true, Work, Work, 10));
        Assert.False(bounds.ShouldCorrect(true, true, new ScreenBox(0.6, 0, 1919.6, 1032.4), Work, 20)); // rounding
        Assert.False(bounds.ShouldCorrect(true, false, Monitor, Work, 30)); // minimized or hidden
        Assert.False(bounds.ShouldCorrect(false, true, Monitor, Work, 40)); // not full screen
        Assert.False(bounds.ShouldCorrect(true, true, null, Work, 50));

        // taskbar covered: a work-area window (moved to the primary monitor after the external one went away) is grown
        var primary = new ScreenBox(-1920, 0, 1920, 1080);
        Assert.True(bounds.ShouldCorrect(true, true, new ScreenBox(-1920, 0, 1920, 1040), primary, 60));
    }

    [Fact]
    public void CorrectionsUndoneAgainAndAgain_StopAfterTheLimit_AndResumeOnceTheWindowHasPassed()
    {
        var bounds = new FullScreenBounds();
        for (int i = 0; i < FullScreenBounds.MaxCorrections; i++)
        {
            Assert.True(bounds.ShouldCorrect(true, true, Monitor, Work, i * 100));
        }

        Assert.False(bounds.ShouldCorrect(true, true, Monitor, Work, 1000)); // Windows keeps undoing it: no endless fight
        Assert.True(bounds.ShouldCorrect(true, true, Monitor, Work, FullScreenBounds.WindowMs)); // the first one has passed
    }
}
