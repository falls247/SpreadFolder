using System.Windows;
using System.Windows.Media;

namespace SpreadFolder.Views;

/// <summary>
/// Brushes of the theme in use for code that builds elements itself (<see cref="SyntaxText"/>, <see cref="MarkdownRenderer"/>):
/// the preview's colours (Syntax.*, Markdown.*, Overlay.*) are in Themes/Light.xaml and Dark.xaml, as the
/// cascade's. Looked up once per theme: ThemeManager swaps the dictionary at index 0 of the application's
/// merged dictionaries, and a new dictionary there empties the cache. UI thread only (WPF resources).
/// </summary>
public static class ThemeBrushes
{
    private static readonly Dictionary<string, Brush?> Cache = new(StringComparer.Ordinal);
    private static ResourceDictionary? _theme;

    /// <summary>The brush <paramref name="key"/> of the theme in use, frozen; null when it is missing (no application: tests, design).</summary>
    public static Brush? Get(string key)
    {
        if (Application.Current is not { } app)
        {
            return null;
        }

        var merged = app.Resources.MergedDictionaries;
        var theme = merged.Count > 0 ? merged[0] : null;
        if (!ReferenceEquals(theme, _theme))
        {
            Cache.Clear();
            _theme = theme;
        }

        if (!Cache.TryGetValue(key, out var brush))
        {
            brush = app.TryFindResource(key) as Brush;
            if (brush is { IsFrozen: false, CanFreeze: true })
            {
                brush = (Brush)brush.GetAsFrozen();
            }

            Cache[key] = brush;
        }

        return brush;
    }
}
