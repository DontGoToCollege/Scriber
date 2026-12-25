using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Drawing the rows: creating each row's view, bringing the screen in line with the document, and painting.</summary>
public partial class MainWindow
{
    static readonly string[] Rainbow = { "#ef4444", "#f97316", "#eab308", "#22c55e", "#06b6d4", "#3b82f6", "#8b5cf6", "#ec4899" };
    static readonly string[] Neon = { "#ff00a8", "#8b00ff", "#00e5ff", "#00ff66", "#d7ff00", "#ffea00", "#ff6b00", "#ff1493" };

    // ---------- drawing rows ----------

    RowView CreateRow(Block b)
    {
        var v = new RowView { B = b };
        var box = v.Box;
        box.Tag = v;
        box.BorderThickness = new Thickness(0);
        box.Background = Brushes.Transparent;
        box.Padding = new Thickness(0, 7, 4, 7);
        box.AcceptsTab = false;
        box.IsUndoEnabled = false; // undo is the document's (structure and comments too)
        box.IsInactiveSelectionHighlightEnabled = true; // drops are the outline's (Clip.cs), not the box's
        box.FocusVisualStyle = null;
        box.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        box.Document = new FlowDocument { PagePadding = new Thickness(0) };
        box.TextChanged += (_, _) =>
        {
            if (_loading) return;
            v.B.Runs = ReadBox(v);
            Touch();
        };
        box.SelectionChanged += (_, _) =>
        {
            if (!_loading && v.B.Id == _active) Format.RefreshFormatControls();
        };
        box.GotKeyboardFocus += (_, _) =>
        {
            SpellCheck.SetIsEnabled(box, true); // only on the row being typed in: a speller per row is slow
            if (_active == v.B.Id && _selected.Contains(v.B.Id)) return;
            _active = v.B.Id;
            if (!_selected.Contains(_active))
            {
                _selected.Clear();
                _selected.Add(_active);
                _anchor = Index(_active);
            }
            UpdateSelectionVisuals();
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            SpellCheck.SetIsEnabled(box, false);
            CommitTyping();
        };
        // the box's own scroller would eat the wheel, and the outline would not scroll
        box.PreviewMouseWheel += (_, e) =>
        {
            OutlineScroll.ScrollToVerticalOffset(OutlineScroll.VerticalOffset - e.Delta / 3.0);
            e.Handled = true;
        };
        DataObject.AddPastingHandler(box, (_, e) =>
        {
            e.CancelCommand();
            PasteInto(v, e.DataObject, false);
        });

        v.Fold.Style = (Style)FindResource("Tool");
        v.Fold.Foreground = Br("#64748B");
        v.Fold.Click += (_, _) =>
        {
            Mark();
            v.B.Collapsed = !v.B.Collapsed;
            Commit();
            RenderRows();
        };
        v.Root.PreviewMouseLeftButtonDown += (_, e) => RowMouseDown(v, e);
        v.Root.MouseEnter += (_, _) =>
        {
            v.Hover = true;
            Paint(v);
        };
        v.Root.MouseLeave += (_, _) =>
        {
            v.Hover = false;
            Paint(v);
        };
        v.Handle.MouseLeftButtonDown += (_, e) => StartRowDrag(v, e);
        v.Handle.MouseMove += (_, e) => RowDragMove(e);
        v.Handle.MouseLeftButtonUp += (_, _) => EndRowDrag(true);
        v.Handle.LostMouseCapture += (_, _) => EndRowDrag(false);

        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(v.Marker, 1);
        Grid.SetColumn(box, 2);
        Grid.SetColumn(v.Badges, 3);
        inner.Children.Add(v.Fold);
        inner.Children.Add(v.Marker);
        inner.Children.Add(box);
        inner.Children.Add(v.Badges);
        v.Main.Child = inner;

        var outer = new Grid();
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var gutter = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
        gutter.Children.Add(v.Num);
        gutter.Children.Add(v.Handle);
        Grid.SetColumn(v.Main, 1);
        outer.Children.Add(gutter);
        outer.Children.Add(v.Main);
        v.Root.Child = outer;
        LoadBox(v);
        return v;
    }

    /// <summary>Brings the rows on screen in line with the document, reusing each row's view (and text box).</summary>
    internal void RenderRows()
    {
        var blocks = _doc.Blocks;
        var open = new Dictionary<string, int>();
        var done = new Dictionary<string, int>();
        foreach (var c in _doc.Comments)
        {
            var d = c.Resolved ? done : open;
            d[c.BlockId] = d.GetValueOrDefault(c.BlockId) + 1;
        }
        var counts = new int[22];
        int? cut = null; // level of the folded row whose children are hidden
        var list = new List<UIElement>(blocks.Count);
        var live = new HashSet<string>();
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            bool hidden = cut is int c && b.Level > c;
            if (!hidden) cut = b.Collapsed ? b.Level : null;
            for (int k = b.Level + 1; k < counts.Length; k++) counts[k] = 0;
            if (b.Type == "number") counts[b.Level]++;
            if (!_views.TryGetValue(b.Id, out var v) || v.B != b) _views[b.Id] = v = CreateRow(b);
            live.Add(b.Id);
            UpdateRow(v, i, hidden, Math.Max(1, counts[b.Level]), HasKids(i), open.GetValueOrDefault(b.Id), done.GetValueOrDefault(b.Id));
            list.Add(v.Root);
        }
        foreach (var id in _views.Keys.Where(k => !live.Contains(k)).ToList()) _views.Remove(id);

        // move only what changed, so untouched rows keep their layout
        var keep = list.ToHashSet();
        for (int k = Rows.Children.Count - 1; k >= 0; k--)
            if (!keep.Contains(Rows.Children[k])) Rows.Children.RemoveAt(k);
        for (int k = 0; k < list.Count; k++)
        {
            if (k < Rows.Children.Count && Rows.Children[k] == list[k]) continue;
            Rows.Children.Remove(list[k]);
            Rows.Children.Insert(k, list[k]);
        }
        UpdateSelectionVisuals();
    }

    void UpdateRow(RowView v, int i, bool hidden, int number, bool kids, int open, int done)
    {
        var b = v.B;
        v.Root.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        v.Num.Text = (i + 1).ToString();
        v.Num.Visibility = _doc.ShowNumbers ? Visibility.Visible : Visibility.Hidden;
        v.Main.Margin = new Thickness(b.Level * 24, 0, 0, 0);
        v.Fold.Content = b.Collapsed ? "▸" : "▾";
        v.Fold.Visibility = kids ? Visibility.Visible : Visibility.Hidden;
        v.Marker.Text = b.Type == "bullet" ? "•" : b.Type == "number" ? number + "." : "";
        v.Badges.Children.Clear();
        if (open > 0) v.Badges.Children.Add(Badge($"● {open}", "#FEF3C7", "#92400E", () => Review.OpenScope(b.Id, "open")));
        if (done > 0) v.Badges.Children.Add(Badge($"✓ {done}", "#DCFCE7", "#166534", () => Review.OpenScope(b.Id, "resolved")));
    }

    Button Badge(string text, string bg, string fg, Action click)
    {
        var b = new Button
        {
            Content = text, Style = (Style)FindResource("Small"), Background = Br(bg), Foreground = Br(fg), BorderThickness = new Thickness(0),
            FontSize = 11, Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(2, 0, 0, 0), ToolTip = "Show this row's comments",
        };
        b.Click += (_, _) => click();
        return b;
    }

    void Paint(RowView v)
    {
        bool sel = _selected.Contains(v.B.Id);
        var palette = _doc.Colorway == "neon" ? Neon : Rainbow;
        var accent = (Color)ColorConverter.ConvertFromString(palette[v.B.Level % palette.Length]);
        double intensity = Math.Clamp(_doc.RowColorIntensity / 100, 0.15, 1);
        v.Root.Background = sel ? Br("#DBEAFE")
            : _doc.ColoredRows ? new SolidColorBrush(Color.FromArgb((byte)(255 * (v.Hover ? .42 : .28) * intensity), accent.R, accent.G, accent.B))
            : v.Hover ? Br("#F8FAFC") : Brushes.Transparent;
        v.Root.BorderBrush = sel ? Br("#93C5FD") : Brushes.Transparent;
        v.Main.BorderBrush = new SolidColorBrush(accent);
        v.Main.BorderThickness = new Thickness(_doc.ColoredRows ? 5 : 0, 0, 0, 0);
    }

    internal void UpdateSelectionVisuals()
    {
        foreach (var v in _views.Values) Paint(v);
        SelInfo.Text = _selected.Count > 1 ? $"{_selected.Count} rows selected" : "";
        Format.RefreshFormatControls();
    }

    internal void LoadBox(RowView v)
    {
        _loading = true;
        RowText.Load(v);
        _loading = false;
    }
}
