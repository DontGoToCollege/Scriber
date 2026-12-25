using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Scriber;

/// <summary>One row on screen: gutter (number, drag handle), fold, marker, its text and comment badges.</summary>
sealed class RowView
{
    public required Block B;
    public readonly Border Root = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), MinHeight = 40, Margin = new Thickness(0, 0, 0, 1) };
    public readonly Border Main = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(4, 0, 0, 0) };
    public readonly TextBlock Num = new()
    {
        Width = 30, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 11, 0, 0), FontFamily = new FontFamily("Consolas"),
        FontSize = 12, Foreground = MainWindow.Br("#94A3B8"),
    };
    public readonly TextBlock Handle = new()
    {
        Text = "⋮", Width = 18, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0), FontWeight = FontWeights.Bold,
        FontSize = 16, Foreground = MainWindow.Br("#94A3B8"), Background = Brushes.Transparent, Cursor = Cursors.SizeAll,
        ToolTip = "Drag selected rows",
    };
    public readonly Button Fold = new() { Width = 24, Height = 30, MinWidth = 24, FontSize = 12, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0) };
    public readonly TextBlock Marker = new()
    {
        MinWidth = 22, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 7, 2, 0), FontSize = 16,
        Foreground = MainWindow.Br("#64748B"), VerticalAlignment = VerticalAlignment.Top,
    };
    public readonly Decorator Slot = new(); // the row's text: a plain TextBlock until the box is needed
    public required Action<RowView, RichTextBox> SetUp;
    public RichTextBox? MadeBox { get; private set; }
    /// <summary>The row's text box, made the first time anything asks for it (a box for every row is what made long
    /// outlines slow to open). Code that goes through all rows uses MadeBox.</summary>
    public RichTextBox Box
    {
        get
        {
            if (MadeBox != null) return MadeBox;
            Slot.Child = MadeBox = new RichTextBox();
            SetUp(this, MadeBox);
            return MadeBox;
        }
    }
    public readonly StackPanel Badges = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 7, 4, 0) };
    public bool Hover;
    public (int open, int done) Shown; // the comment badges now on the row
    public string Number = "";         // the row number, put in Num when the row is on screen
}

/// <summary>A row's own look (its rowStyle with defaults filled in). Runs only store what differs from this.</summary>
sealed record RowFmt(string Font, double Size, string Color, bool Bold, bool Italic, bool Underline)
{
    public const string DefaultFont = "Segoe UI", Ink = "#172033";
    public const double DefaultSize = 16;

    public static RowFmt Of(Block b)
    {
        string? G(string k) => b.RowStyle != null && b.RowStyle.TryGetValue(k, out var v) ? v.Trim().ToLowerInvariant() : null;
        var weight = G("font-weight");
        return new(
            Html.FirstFamily(b.RowStyle?.GetValueOrDefault("font-family")) ?? DefaultFont,
            Html.ParseSize(G("font-size")) ?? DefaultSize,
            Hex.Parse(G("color")) ?? Ink,
            weight is "bold" or "bolder" || (int.TryParse(weight, out var w) && w >= 600),
            G("font-style") is "italic" or "oblique",
            G("text-decoration")?.Contains("underline") == true);
    }
}
