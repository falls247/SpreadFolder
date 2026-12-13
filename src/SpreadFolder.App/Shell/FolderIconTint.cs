using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpreadFolder.Shell;

/// <summary>
/// The shell's standard folder icon in another color (アイコンの色 of a 登録フォルダ row): the colored pixels of the
/// icon get the hue of the color (a key of FolderColors), the white paper and the grey outline stay. The same picture
/// as Explorer's folder, so a 登録フォルダ stays a folder and its 登録グループ heading (the outline glyph) another thing.
/// Bitmaps cannot follow the theme: one color per key for both. Made once per icon and color (frozen).
/// </summary>
public static class FolderIconTint
{
    private static readonly Dictionary<string, Color> Colors = new(StringComparer.Ordinal)
    {
        ["red"] = Color.FromRgb(0xe0, 0x48, 0x3e),
        ["orange"] = Color.FromRgb(0xf0, 0x8a, 0x24),
        ["yellow"] = Color.FromRgb(0xf2, 0xc1, 0x2e),
        ["green"] = Color.FromRgb(0x3f, 0xae, 0x5a),
        ["teal"] = Color.FromRgb(0x1f, 0xa6, 0xa0),
        ["blue"] = Color.FromRgb(0x3b, 0x82, 0xf6),
        ["purple"] = Color.FromRgb(0x9b, 0x5d, 0xe5),
        ["gray"] = Color.FromRgb(0x9a, 0xa1, 0xab),
    };

    private static readonly ConditionalWeakTable<ImageSource, Dictionary<string, ImageSource>> Made = new();

    /// <summary>The icon in the color <paramref name="key"/>; the icon itself for no or an unknown color, or when it cannot be read.</summary>
    public static ImageSource? Tint(ImageSource? icon, string? key)
    {
        if (icon is not BitmapSource bitmap || key is null || !Colors.TryGetValue(key, out var color))
        {
            return icon;
        }

        var byColor = Made.GetOrCreateValue(icon);
        lock (byColor)
        {
            if (!byColor.TryGetValue(key, out var tinted))
            {
                tinted = Recolor(bitmap, color) ?? icon;
                byColor[key] = tinted;
            }

            return tinted;
        }
    }

    private static BitmapSource? Recolor(BitmapSource source, Color target)
    {
        try
        {
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int width = bgra.PixelWidth, height = bgra.PixelHeight, stride = width * 4;
            var px = new byte[stride * height];
            bgra.CopyPixels(px, stride, 0);
            ToHsv(target.R / 255.0, target.G / 255.0, target.B / 255.0, out double hue, out double sat, out double val);
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] == 0)
                {
                    continue;
                }

                ToHsv(px[i + 2] / 255.0, px[i + 1] / 255.0, px[i] / 255.0, out _, out double s, out double v);
                if (s < 0.12)
                {
                    continue; // the paper, the outline, the shadow
                }

                // The folder's yellow is about 0.75 saturated: scaled to the color's, its light and shade kept.
                FromHsv(hue, Math.Min(1, s * sat / 0.75), Math.Min(1, v * (0.35 + (0.65 * val))), out double r, out double g, out double b);
                px[i] = (byte)Math.Round(b * 255);
                px[i + 1] = (byte)Math.Round(g * 255);
                px[i + 2] = (byte)Math.Round(r * 255);
            }

            var result = BitmapSource.Create(width, height, source.DpiX, source.DpiY, PixelFormats.Bgra32, null, px, stride);
            result.Freeze();
            return result;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private static void ToHsv(double r, double g, double b, out double h, out double s, out double v)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        v = max;
        s = max == 0 ? 0 : d / max;
        if (d == 0)
        {
            h = 0;
            return;
        }

        h = max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * (((b - r) / d) + 2) : 60 * (((r - g) / d) + 4);
        if (h < 0)
        {
            h += 360;
        }
    }

    private static void FromHsv(double h, double s, double v, out double r, out double g, out double b)
    {
        double c = v * s, x = c * (1 - Math.Abs(((h / 60) % 2) - 1)), m = v - c;
        (r, g, b) = h < 60 ? (c, x, 0.0) : h < 120 ? (x, c, 0.0) : h < 180 ? (0.0, c, x) : h < 240 ? (0.0, x, c) : h < 300 ? (x, 0.0, c) : (c, 0.0, x);
        r += m;
        g += m;
        b += m;
    }
}
