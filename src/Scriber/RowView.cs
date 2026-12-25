using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Scriber;

/// <summary>One row on screen: gutter (number, drag handle), fold, marker, its text and comment badges.</summary>
sealed class RowView
{
    public required Block B;
    public readonly Border Root = new() { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 1) };
    public readonly Border Main = new() { CornerRadius = new CornerRadius(5), Padding = new Thickness(1, 0, 0, 0) };
    public readonly Guides Guides = new() { Margin = new Thickness(0, -2, 0, -2) };
    public readonly TextBlock Num = new()
    {
        Width = 28, TextAlignment = TextAlignment.Right, FontFamily = new FontFamily("Consolas"), FontSize = 12,
    };
    public readonly TextBlock Handle = new()
    {
        Text = "⋮", Width = 18, TextAlignment = TextAlignment.Center, FontWeight = FontWeights.Bold, FontSize = 16, Background = Brushes.Transparent, Cursor = Cursors.SizeAll,
        ToolTip = "Drag selected rows",
    };
    public readonly Button Fold = new() { VerticalAlignment = VerticalAlignment.Top };
    public readonly TextBlock Marker = new()
    {
        MinWidth = 18, TextAlignment = TextAlignment.Center, FontSize = 16, VerticalAlignment = VerticalAlignment.Top,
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
    public readonly StackPanel Badges = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
    public bool Hover;
    public double Pad = 7;           // space above and below the text; less with compact spacing

    /// <summary>Spaces the row's parts around its first line of text.</summary>
    public void Space(double pad)
    {
        Pad = pad;
        Root.MinHeight = pad * 2 + 26;
        Num.Margin = new Thickness(0, pad + 4, 0, 0);
        Handle.Margin = new Thickness(0, pad, 0, 0);
        Fold.Margin = new Thickness(0, pad - 1, 0, 0);
        Marker.Margin = new Thickness(0, pad, 2, 0);
        Badges.Margin = new Thickness(4, pad, 4, 0);
        if (MadeBox != null) MadeBox.Padding = new Thickness(0, pad, 4, pad);
        else if (Slot.Child is TextBlock stand) stand.Margin = new Thickness(5.2, pad, 9.2, pad);
    }
    public (int open, int done) Shown; // the comment badges now on the row
    public string Number = "";         // the row number, put in Num when the row is on screen
}

/// <summary>The thin lines that show which rows are under which: one for every level above the row's own.</summary>
sealed class Guides : FrameworkElement
{
    static readonly DependencyProperty LineProperty = DependencyProperty.Register(
        "Line", typeof(Brush), typeof(Guides), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    int _level;

    public Guides()
    {
        IsHitTestVisible = false;
        SetResourceReference(LineProperty, "Guide");
    }

    public int Level
    {
        set
        {
            if (_level == value) return;
            _level = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        for (int k = 0; k < _level; k++)
            dc.DrawRectangle((Brush?)GetValue(LineProperty), null, new Rect(k * MainWindow.Indent + 9, 0, 1, ActualHeight));
    }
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
        var (size, heading) = b.Heading switch { 1 => (28.0, true), 2 => (22.0, true), 3 => (18.0, true), _ => (DefaultSize, false) };
        return new(
            Html.FirstFamily(b.RowStyle?.GetValueOrDefault("font-family")) is { } font && TextRun.PlainFont(font) ? font : DefaultFont,
            Html.ParseSize(G("font-size")) is double px && TextRun.GoodSize(px) ? px : size,
            Hex.Parse(G("color")) ?? Ink,
            weight == null ? heading : weight is "bold" or "bolder" || (int.TryParse(weight, out var w) && w >= 600),
            G("font-style") is "italic" or "oblique",
            G("text-decoration")?.Contains("underline") == true);
    }
}
