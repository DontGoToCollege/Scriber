using System.Windows;
using System.Windows.Media;

namespace Scriber;

/// <summary>Light and dark colors, and how a document's own text colors are shown in dark mode. That is display only:
/// DocumentColor turns a text box's brush back into the color the document holds.</summary>
static class Theme
{
    public static bool Dark { get; private set; }

    static readonly (string Key, string Light, string Night)[] Colors =
    {
        ("Bg", "#F4F7FB", "#14171C"), ("Surface", "#FFFFFF", "#1C2027"), ("Subtle", "#F8FAFC", "#232832"),
        ("Subtle2", "#EEF2F7", "#2A303B"), ("Border", "#E2E8F0", "#323946"), ("Text", "#172033", "#E2E8F0"),
        ("Icon", "#3E4C61", "#C3CDDB"), ("Muted", "#64748B", "#94A3B8"), ("Faint", "#94A3B8", "#667389"),
        ("Accent", "#2563EB", "#3B82F6"), ("AccentText", "#2563EB", "#93C5FD"), ("AccentSoft", "#E0ECFF", "#22395C"),
        ("AccentBorder", "#A8C7FA", "#3E69A8"), ("Hover", "#0F172A", "#FFFFFF"), ("Danger", "#B22222", "#F87171"),
        ("FindBg", "#FFFBEB", "#29251A"), ("ResolvedBg", "#F0FDF4", "#1B2A23"), ("OpenBadgeBg", "#FEF3C7", "#453719"),
        ("OpenBadgeFg", "#92400E", "#FCD34D"), ("DoneBadgeBg", "#DCFCE7", "#193A28"), ("DoneBadgeFg", "#166534", "#86EFAC"),
        ("Toast", "#172033", "#3A4353"), ("ToastLink", "#93C5FD", "#BFDBFE"), ("Guide", "#E3E8EF", "#2F3643"),
        ("Scrim", "#660F172A", "#99000000"), ("Thumb", "#CBD5E1", "#465063"), ("FindMark", "#66FACC15", "#40FACC15"),
        ("Mark", "#40A855F7", "#50A855F7"),
    };

    public static void Apply(bool dark)
    {
        Dark = dark;
        foreach (var (key, light, night) in Colors) Application.Current.Resources[key] = MainWindow.Br(dark ? night : light);
    }

    /// <summary>For elements built in code that are redrawn when the theme changes; others use SetResourceReference.</summary>
    public static SolidColorBrush Of(string key) => (SolidColorBrush)Application.Current.Resources[key];

    // ---------- the document's own colors, as shown ----------

    static readonly Dictionary<string, SolidColorBrush> Inks = new();
    static readonly Dictionary<SolidColorBrush, string> Stands = new(ReferenceEqualityComparer.Instance);

    /// <summary>The brush a row shows for a document color: itself in light mode; in dark mode a brush of its own,
    /// lightened when the color would be hard to read, that remembers which color it stands for.</summary>
    public static SolidColorBrush Ink(string hex)
    {
        if (!Dark) return MainWindow.Br(hex);
        var color = Scriber.Hex.Parse(hex) ?? RowFmt.Ink;
        if (Inks.TryGetValue(color, out var b)) return b;
        b = new SolidColorBrush(color == RowFmt.Ink ? MainWindow.Br("#E2E8F0").Color : Readable(MainWindow.Br(color).Color));
        b.Freeze();
        Stands[b] = color;
        return Inks[color] = b;
    }

    /// <summary>The document color a text box's brush means. Never the lightened one, even from a copy of our brush.</summary>
    public static string? DocumentColor(Brush? brush)
    {
        if (brush is not SolidColorBrush b) return null;
        if (Stands.TryGetValue(b, out var color)) return color;
        var seen = Scriber.Hex.Of(b.Color);
        if (Dark)
            foreach (var (document, shown) in Inks)
                if (Scriber.Hex.Of(shown.Color) == seen) return document;
        return seen;
    }

    static readonly Dictionary<string, SolidColorBrush> Papers = new();
    static readonly Dictionary<SolidColorBrush, string> PaperStands = new(ReferenceEqualityComparer.Instance);

    /// <summary>The same for a highlight behind text: itself in light mode, darkened in dark mode so light text stays
    /// readable on it.</summary>
    public static SolidColorBrush Paper(string hex)
    {
        if (!Dark) return MainWindow.Br(hex);
        var color = Scriber.Hex.Parse(hex) ?? RichText.DefaultHighlight;
        if (Papers.TryGetValue(color, out var b)) return b;
        var c = MainWindow.Br(color).Color;
        b = new SolidColorBrush(Color.FromRgb((byte)(c.R * 0.42), (byte)(c.G * 0.42), (byte)(c.B * 0.42)));
        b.Freeze();
        PaperStands[b] = color;
        return Papers[color] = b;
    }

    /// <summary>The highlight color a text box's background brush means; null for none.</summary>
    public static string? DocumentPaper(Brush? brush)
    {
        if (brush is not SolidColorBrush b || b.Color.A == 0) return null;
        if (PaperStands.TryGetValue(b, out var color)) return color;
        var seen = Scriber.Hex.Of(b.Color);
        if (Dark)
            foreach (var (document, shown) in Papers)
                if (Scriber.Hex.Of(shown.Color) == seen) return document;
        return seen;
    }

    /// <summary>Dark colors keep their hue and swap lightness, so black reads as near white and navy as light blue.</summary>
    static Color Readable(Color c)
    {
        static double Linear(byte v) => v <= 10 ? v / 3294.6 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        if (0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B) >= 0.25) return c;
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min, l = (max + min) / 2;
        double s = d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1));
        double h = d == 0 ? 0 : max == r ? ((g - b) / d + 6) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        l = Math.Clamp(1 - l, 0.68, 0.9);
        double chroma = (1 - Math.Abs(2 * l - 1)) * s, x = chroma * (1 - Math.Abs(h % 2 - 1)), m = l - chroma / 2;
        var (r1, g1, b1) = (int)h switch
        {
            0 => (chroma, x, 0.0), 1 => (x, chroma, 0.0), 2 => (0.0, chroma, x),
            3 => (0.0, x, chroma), 4 => (x, 0.0, chroma), _ => (chroma, 0.0, x),
        };
        static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Color.FromRgb(Byte(r1 + m), Byte(g1 + m), Byte(b1 + m));
    }
}
