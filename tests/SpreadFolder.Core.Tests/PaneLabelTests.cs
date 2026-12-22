using SpreadFolder.Core.Stores;

namespace SpreadFolder.Core.Tests;

/// <summary>ペインの名前の表示 (#34): the settings.</summary>
public class PaneLabelTests
{
    [Fact]
    public void Settings_AreOffNameTopByDefault_AndSurviveAReload()
    {
        using var tmp = new TempDir();
        string file = tmp.Combine("settings.json");
        var store = new SettingsStore(file, FakeClock.Fixed());
        store.Load();
        Assert.False(store.Current.ShowPaneLabel);
        Assert.Equal("name", store.Current.PaneLabel);
        Assert.Equal("top", store.Current.PaneLabelPosition);

        store.Update(s =>
        {
            s.ShowPaneLabel = true;
            s.PaneLabel = "path";
            s.PaneLabelPosition = "bottom";
        });
        store.Flush();
        Assert.Contains("\"show_pane_label\"", File.ReadAllText(file));
        Assert.Contains("\"pane_label\"", File.ReadAllText(file));
        Assert.Contains("\"pane_label_position\"", File.ReadAllText(file));

        var reloaded = new SettingsStore(file, FakeClock.Fixed());
        reloaded.Load();
        Assert.True(reloaded.Current.ShowPaneLabel);
        Assert.Equal("path", reloaded.Current.PaneLabel);
        Assert.Equal("bottom", reloaded.Current.PaneLabelPosition);
    }

    [Fact]
    public void Settings_UnknownValues_FallBackToNameAndTop()
    {
        using var tmp = new TempDir();
        string file = tmp.Combine("settings.json");
        File.WriteAllText(file, """{ "version": 3, "pane_label": "x", "pane_label_position": null }""");
        var store = new SettingsStore(file, FakeClock.Fixed());
        store.Load();
        Assert.Equal("name", store.Current.PaneLabel);
        Assert.Equal("top", store.Current.PaneLabelPosition);
    }
}
