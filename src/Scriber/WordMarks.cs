using System.Windows;
using System.Windows.Documents;
using System.Windows.Shapes;

namespace Scriber;

/// <summary>Marks the words that open threads are about, drawn over the rows while Review shows. Never put into the text
/// itself, so nothing of it is saved, copied or printed.</summary>
sealed class WordMarks(MainWindow w)
{
    List<Rect> _shown = new();

    public void Wire() => w.Rows.LayoutUpdated += (_, _) => Update(); // after any layout: text, folding, panel

    internal void Update()
    {
        var rects = new List<Rect>();
        foreach (var c in w.Review.Marked())
        {
            if (!w._views.TryGetValue(c.BlockId, out var v) || v.Root.Visibility != Visibility.Visible ||
                v.MadeBox is not { IsArrangeValid: true, ActualWidth: > 0 } box) continue;
            var text = v.B.Text;
            int at = Anchors.Find(text, c.Quote!, c.QuoteAt ?? 0);
            if (at < 0) continue;
            var line = Rect.Empty;
            for (int k = at; k < at + c.Quote!.Length; k++)
            {
                if (text[k] == '\n') continue;
                var from = RowText.PointerAt(box.Document, k).GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward);
                var to = RowText.PointerAt(box.Document, k + 1).GetCharacterRect(LogicalDirection.Backward);
                if (from.IsEmpty || to.IsEmpty) continue;
                var letter = Rect.Union(from, to);
                if (!line.IsEmpty && Math.Abs(letter.Bottom - line.Bottom) > 4) // the next line
                {
                    Add(line);
                    line = Rect.Empty;
                }
                line.Union(letter);
            }
            Add(line);

            void Add(Rect r)
            {
                if (!r.IsEmpty) rects.Add(new Rect(box.TranslatePoint(r.TopLeft, w.Marks), r.Size));
            }
        }
        if (rects.SequenceEqual(_shown)) return; // drawing them is a layout too: stop here
        _shown = rects;
        w.Marks.Children.Clear();
        foreach (var r in rects)
        {
            var mark = new Rectangle { Width = r.Width, Height = r.Height, RadiusX = 2, RadiusY = 2 };
            mark.SetResourceReference(Shape.FillProperty, "Mark");
            System.Windows.Controls.Canvas.SetLeft(mark, r.X);
            System.Windows.Controls.Canvas.SetTop(mark, r.Y);
            w.Marks.Children.Add(mark);
        }
    }
}
