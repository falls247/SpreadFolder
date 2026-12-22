namespace SpreadFolder.Core.Layout;

/// <summary>
/// ペインの名前の表示 (#34; settings dialog, saved in settings.json as <c>pane_label</c> and <c>pane_label_position</c>):
/// what the bar of each pane says and where in the pane it is.
/// </summary>
public static class PaneLabel
{
    /// <summary><c>pane_label</c>: the folder's name (default).</summary>
    public const string Name = "name";

    /// <summary><c>pane_label</c>: the folder's full path.</summary>
    public const string Path = "path";

    /// <summary><c>pane_label_position</c>: above the pane's items (default).</summary>
    public const string Top = "top";

    /// <summary><c>pane_label_position</c>: under the pane's items.</summary>
    public const string Bottom = "bottom";

    /// <summary>The setting shows the full path (case-insensitive); missing or unknown values show the name.</summary>
    public static bool ShowsPath(string? value) => string.Equals(value?.Trim(), Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>The setting puts the bar at the bottom (case-insensitive); missing or unknown values put it at the top.</summary>
    public static bool IsBottom(string? value) => string.Equals(value?.Trim(), Bottom, StringComparison.OrdinalIgnoreCase);

    public static string LabelSetting(bool path) => path ? Path : Name;

    public static string PositionSetting(bool bottom) => bottom ? Bottom : Top;
}
