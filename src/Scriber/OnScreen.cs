using System.Windows;
using System.Windows.Media;

namespace Scriber;

/// <summary>Work done only for the rows in view (and a little beyond), so long outlines stay quick.</summary>
sealed class OnScreen(MainWindow w)
{
    const double Margin = 200; // ready before it scrolls into view

    public void Wire() => w.Rows.LayoutUpdated += (_, _) => Show(); // after any layout, before it is drawn

    void Show()
    {
        if (w.OutlineScroll.ViewportHeight <= 0 || !w.Rows.IsArrangeValid) return; // not laid out: every row would seem in view
        // the scroller counts zoomed pixels, the rows their own
        double offset = w.OutlineScroll.VerticalOffset / w.Look.Zoom, height = w.OutlineScroll.ViewportHeight / w.Look.Zoom;
        double top = offset - Margin, bottom = offset + height + Margin;
        foreach (FrameworkElement root in w.Rows.Children)
        {
            if (root.Visibility != Visibility.Visible || root.ActualHeight == 0) continue; // hidden, or new and not laid out
            var y = VisualTreeHelper.GetOffset(root).Y;
            if (y > bottom) break;
            if (y + root.ActualHeight >= top) Show((RowView)root.Tag);
        }
    }

    void Show(RowView v)
    {
        // a new number lays its text out again; doing that for every row below a new one took a second at 2000 rows
        _ = v.Box; // the real text box
        if (w._doc.ShowNumbers && v.Num.Text != v.Number) v.Num.Text = v.Number;
    }
}
