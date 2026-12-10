using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SpreadFolder.Core.Listing;

namespace SpreadFolder.Views;

/// <summary>
/// A text preview line in colour: <c>local:SyntaxText.Text</c> and <c>local:SyntaxText.Spans</c> on a
/// <see cref="TextBlock"/> build its runs (<see cref="SyntaxHighlight.Tokenize"/> made the spans). Without
/// spans the text is set as it is (no runs). The colours (Syntax.*) follow the theme,
/// as the preview's background (Flyout.Bg) does.
/// </summary>
public static class SyntaxText
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(SyntaxText), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty SpansProperty = DependencyProperty.RegisterAttached(
        "Spans", typeof(IReadOnlyList<SyntaxSpan>), typeof(SyntaxText), new PropertyMetadata(null, OnChanged));

    public static string GetText(DependencyObject element) => (string)element.GetValue(TextProperty);

    public static void SetText(DependencyObject element, string value) => element.SetValue(TextProperty, value);

    public static IReadOnlyList<SyntaxSpan>? GetSpans(DependencyObject element) => (IReadOnlyList<SyntaxSpan>?)element.GetValue(SpansProperty);

    public static void SetSpans(DependencyObject element, IReadOnlyList<SyntaxSpan>? value) => element.SetValue(SpansProperty, value);

    private static void OnChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is TextBlock block)
        {
            Fill(block.Inlines, GetText(block) ?? string.Empty, GetSpans(block), () => block.Text = GetText(block) ?? string.Empty);
        }
    }

    /// <summary>
    /// Adds <paramref name="text"/> to <paramref name="inlines"/> as runs coloured by <paramref name="spans"/>
    /// (out-of-range spans are clipped: a line's text may change before its spans do). Without spans,
    /// <paramref name="plain"/> sets the text instead when given, else one plain run is added.
    /// </summary>
    public static void Fill(InlineCollection inlines, string text, IReadOnlyList<SyntaxSpan>? spans, Action? plain = null)
    {
        if (spans is not { Count: > 0 })
        {
            if (plain is not null)
            {
                plain();
            }
            else
            {
                inlines.Add(new Run(text));
            }

            return;
        }

        if (plain is not null)
        {
            inlines.Clear();
        }

        int at = 0;
        foreach (var span in spans)
        {
            int start = Math.Clamp(span.Start, at, text.Length);
            int end = Math.Clamp(span.Start + span.Length, start, text.Length);
            if (start > at)
            {
                inlines.Add(new Run(text[at..start]));
            }

            if (end > start)
            {
                inlines.Add(Coloured(text[start..end], span.Kind));
            }

            at = end;
        }

        if (at < text.Length)
        {
            inlines.Add(new Run(text[at..]));
        }
    }

    /// <summary>A run of <paramref name="text"/> in the colour (and weight) of <paramref name="kind"/>.</summary>
    public static Run Coloured(string text, SyntaxKind kind)
    {
        var run = new Run(text);
        if (BrushOf(kind) is { } brush)
        {
            run.Foreground = brush;
        }

        if (kind is SyntaxKind.Heading or SyntaxKind.Emphasis or SyntaxKind.Error)
        {
            run.FontWeight = FontWeights.SemiBold;
        }

        return run;
    }

    /// <summary>The colour of <paramref name="kind"/> in the theme in use (Syntax.* in Themes/Light.xaml and Dark.xaml); null for the text's own colour.</summary>
    public static Brush? BrushOf(SyntaxKind kind) => kind switch
    {
        SyntaxKind.Plain or SyntaxKind.Emphasis => null, // the text's own colour
        _ => ThemeBrushes.Get("Syntax." + kind),
    };
}
