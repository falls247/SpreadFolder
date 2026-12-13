namespace SpreadFolder.Core.Stores;

/// <summary>
/// The colors a folder icon of the sidebar can be given (a 登録グループ's heading, a folder of ブックマーク). Saved as
/// these keys; the themes give each a brush (<c>Brush.Label.Red</c> …) readable in Light and Dark. Null is the default
/// color of the place.
/// </summary>
public static class FolderColors
{
    /// <summary>The keys in the menu's order.</summary>
    public static IReadOnlyList<string> All { get; } = ["red", "orange", "yellow", "green", "teal", "blue", "purple", "gray"];

    /// <summary>The key (trimmed, lower case), or null for none, a blank or an unknown color.</summary>
    public static string? Normalize(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return null;
        }

        string key = color.Trim().ToLowerInvariant();
        return All.Contains(key) ? key : null;
    }
}
