using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Scriber;

/// <summary>A tint over every match in the rows in view while the find bar is open. Drawn over the text, never put
/// into it, so it can't reach the document.</summary>
sealed class MatchMarks(MainWindow w) : FrameworkElement
{
    const double Around = 200;
    readonly DrawingVisual _drawing = new();
    internal List<Rect> Drawn = new();
    Brush? _brush;

    public void Wire()
    {
        IsHitTestVisible = false;
        AddVisualChild(_drawing);
        w.Overlay.Children.Add(this);
        w.Rows.LayoutUpdated += (_, _) => Draw();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _drawing;

    void Draw()
    {
        var rects = Find();
        var brush = rects.Count > 0 ? Theme.Of("FindMark") : null;
        // drawing into the visual asks for no layout, and nothing is drawn when nothing moved
        if (brush == _brush && rects.SequenceEqual(Drawn)) return;
        (Drawn, _brush) = (rects, brush);
        using var dc = _drawing.RenderOpen();
        foreach (var r in rects) dc.DrawRoundedRectangle(brush, null, r, 2, 2);
    }

    List<Rect> Find()
    {
        var rects = new List<Rect>();
        var q = w.FindBox.Text;
        if (w.FindBar.Visibility != Visibility.Visible || q.Length == 0 || !w.Rows.IsArrangeValid) return rects;
        double offset = w.OutlineScroll.VerticalOffset / w.Look.Zoom, height = w.OutlineScroll.ViewportHeight / w.Look.Zoom;
        foreach (FrameworkElement root in w.Rows.Children)
        {
            if (root.Visibility != Visibility.Visible || root.ActualHeight == 0) continue;
            var y = VisualTreeHelper.GetOffset(root).Y;
            if (y > offset + height + Around) break;
            var v = (RowView)root.Tag;
            if (y + root.ActualHeight < offset - Around || v.MadeBox is not { IsArrangeValid: true } box) continue;
            var places = Finder.Places(v.B.Text, q).ToList();
            if (places.Count == 0) continue;
            var to = box.TransformToVisual(w.Overlay);
            foreach (var at in places)
            {
                var a = RowText.PointerAt(box.Document, at).GetCharacterRect(LogicalDirection.Forward);
                var z = RowText.PointerAt(box.Document, at + q.Length).GetCharacterRect(LogicalDirection.Backward);
                if (a.IsEmpty || z.IsEmpty) continue;
                if (Math.Abs(a.Top - z.Top) < a.Height / 2) rects.Add(to.TransformBounds(new Rect(a.TopLeft, z.BottomRight)));
                else
                {
                    // wrapped: the rest of the first line, and the last line up to the end
                    rects.Add(to.TransformBounds(new Rect(a.TopLeft, new Point(Math.Max(a.Left, box.ActualWidth - 4), a.Bottom))));
                    rects.Add(to.TransformBounds(new Rect(new Point(0, z.Top), z.BottomRight)));
                }
            }
        }
        return rects;
    }
}
