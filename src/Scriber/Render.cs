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
    static readonly string[] Rainbow = { "#f08c8c", "#f5a867", "#e8c65a", "#6cc98a", "#55c2d4", "#74a7ee", "#a794ee", "#e88cbc" };
    static readonly string[] Neon = { "#ff00a8", "#8b00ff", "#00e5ff", "#00ff66", "#d7ff00", "#ffea00", "#ff6b00", "#ff1493" };
    internal const double Indent = 24; // how far one level moves a row
    /// <summary>The width left of the levels: the drag handle, and the row number when shown.</summary>
    double Gutter => _doc.ShowNumbers ? 46 : 18;

    // ---------- drawing rows ----------

    internal int _viewsCreated;   // for the self-check: rows are reused, not rebuilt

    /// <summary>Everything a row's text box needs, once something asks for one.</summary>
    void SetUpBox(RowView v, RichTextBox box)
    {
        box.Tag = v;
        box.BorderThickness = new Thickness(0);
        box.Background = Brushes.Transparent;
        box.Padding = new Thickness(0, v.Pad, 4, v.Pad);
        box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Text");
        box.AcceptsTab = false;
        box.IsUndoEnabled = false; // undo is the document's (structure and comments too)
        box.IsInactiveSelectionHighlightEnabled = true; // drops are the outline's (Clip.cs), not the box's
        box.FocusVisualStyle = null;
        KeepToStoredFormatting(box);
        Rich.Wire(box);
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
            if (_loading || v.B.Id != _active) return;
            Format.RefreshFormatControls();
            Words.Queue();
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
        DataObject.AddCopyingHandler(box, (_, e) => RowText.CopyInDocumentColors(v, e.DataObject));

        LoadBox(v);
    }

    RowView CreateRow(Block b)
    {
        _viewsCreated++;
        var v = new RowView { B = b, SetUp = SetUpBox };
        v.Fold.Style = (Style)FindResource("Tool");
        v.Fold.Width = v.Fold.MinWidth = 18;
        v.Fold.Height = 24;
        v.Fold.Padding = new Thickness(0);
        v.Fold.FontSize = 9;
        v.Fold.FontFamily = (FontFamily)FindResource("Icons");
        v.Fold.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Muted");
        v.Num.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
        v.Handle.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
        v.Marker.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        v.Fold.Click += (_, _) => FoldChange(() => v.B.Collapsed = !v.B.Collapsed);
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
        Grid.SetColumn(v.Slot, 2);
        Grid.SetColumn(v.Badges, 3);
        inner.Children.Add(v.Fold);
        inner.Children.Add(v.Marker);
        inner.Children.Add(v.Slot);
        inner.Children.Add(v.Badges);
        v.Main.Child = inner;

        var outer = new Grid();
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var gutter = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
        gutter.Children.Add(v.Num);
        gutter.Children.Add(v.Handle);
        Grid.SetColumn(v.Main, 1);
        Grid.SetColumn(v.Guides, 1);
        outer.Children.Add(gutter);
        outer.Children.Add(v.Guides);
        outer.Children.Add(v.Main);
        v.Root.Child = outer;
        v.Root.Tag = v;
        v.Space(Look.Pad);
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
        if (Index(_active) is var a && a >= 0) Branch.Include(a); // an undo may bring back a row outside the focused branch
        var (from, to, left) = Branch.Range();
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i];
            bool outside = i < from || i >= to;
            bool hidden = outside || (cut is int c && b.Level > c);
            if (!hidden) cut = b.Collapsed ? b.Level : null;
            for (int k = b.Level + 1; k < counts.Length; k++) counts[k] = 0;
            if (b.Type == "number") counts[b.Level]++;
            if (!_views.TryGetValue(b.Id, out var v)) _views[b.Id] = v = CreateRow(b);
            else if (v.B != b) Rebind(v, b);
            live.Add(b.Id);
            UpdateRow(v, i, hidden, Math.Max(0, b.Level - left), Math.Max(1, counts[b.Level]), HasKids(i), open.GetValueOrDefault(b.Id), done.GetValueOrDefault(b.Id));
            list.Add(v.Root);
        }
        foreach (var id in _views.Keys.Where(k => !live.Contains(k)).ToList()) _views.Remove(id);
        Rows.InvalidateArrange(); // a layout pass follows, so OnScreen looks again even if nothing moved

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
        Branch.ShowCrumbs();
    }

    /// <summary>Undo and redo bring back the same row as a new object: its view stays, and its text is filled
    /// again only if it differs.</summary>
    void Rebind(RowView v, Block b)
    {
        var old = v.B;
        v.B = b;
        if (!SameText(old, b)) LoadBox(v);
    }

    internal static bool SameText(Block a, Block b) =>
        a.Heading == b.Heading && a.Runs.Count == b.Runs.Count && a.Runs.Zip(b.Runs).All(x => x.First.Text == x.Second.Text && x.First.SameFormat(x.Second)) &&
        (a.RowStyle?.Count ?? 0) == (b.RowStyle?.Count ?? 0) &&
        (a.RowStyle?.All(kv => b.RowStyle?.GetValueOrDefault(kv.Key) == kv.Value) ?? true);

    void UpdateRow(RowView v, int i, bool hidden, int depth, int number, bool kids, int open, int done)
    {
        var b = v.B;
        v.Root.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        v.Number = (i + 1).ToString(); // written when the row is on screen (OnScreen)
        v.Num.Visibility = _doc.ShowNumbers ? Visibility.Visible : Visibility.Collapsed;
        if (v.Pad != Look.Pad) v.Space(Look.Pad);
        v.Main.Margin = new Thickness(depth * Indent, 0, 0, 0);
        v.Guides.Level = depth;
        v.Fold.Content = b.Collapsed ? "\uE76C" : "\uE70D";
        v.Fold.Visibility = kids ? Visibility.Visible : Visibility.Hidden;
        v.Marker.Text = b.Type == "bullet" ? "•" : b.Type == "number" ? number + "." : b.Type == "check" ? (b.Checked ? "☑" : "☐") : "";
        v.Marker.Cursor = b.Type == "check" ? System.Windows.Input.Cursors.Hand : null;
        v.Marker.ToolTip = b.Type == "check" ? "Tick (Ctrl+Enter)" : null;
        v.Marker.Background = b.Type == "check" ? Brushes.Transparent : null; // the whole box takes the click
        if (v.Shown == (open, done)) return;
        v.Shown = (open, done);
        v.Badges.Children.Clear();
        if (open > 0) v.Badges.Children.Add(Badge($"● {open}", "OpenBadgeBg", "OpenBadgeFg", () => Review.OpenScope(b.Id, "open")));
        if (done > 0) v.Badges.Children.Add(Badge($"✓ {done}", "DoneBadgeBg", "DoneBadgeFg", () => Review.OpenScope(b.Id, "resolved")));
    }

    Button Badge(string text, string bg, string fg, Action click)
    {
        var b = new Button
        {
            Content = text, Style = (Style)FindResource("Small"), BorderThickness = new Thickness(0),
            FontSize = 11, Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(2, 0, 0, 0), ToolTip = "Show this row's comments",
        };
        b.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, bg);
        b.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, fg);
        b.Click += (_, _) => click();
        return b;
    }

    void Paint(RowView v)
    {
        bool sel = _selected.Contains(v.B.Id);
        var palette = _doc.Colorway == "neon" ? Neon : Rainbow;
        var accent = palette[v.B.Level % palette.Length];
        double intensity = Math.Clamp(_doc.RowColorIntensity / 100, 0.15, 1);
        double tint = (v.Hover ? .30 : .19) * intensity * (Theme.Dark ? .8 : 1);
        v.Root.Background = sel ? Theme.Of("AccentSoft")
            : _doc.ColoredRows ? Br($"#{(byte)(255 * tint):X2}{accent[1..]}") // cached: repainting an unchanged row costs nothing
            : v.Hover ? Theme.Of("Subtle") : Brushes.Transparent;
        v.Root.BorderBrush = sel ? Theme.Of("AccentBorder") : Brushes.Transparent;
        v.Main.BorderBrush = Br(accent);
        v.Main.BorderThickness = new Thickness(_doc.ColoredRows ? 3 : 0, 0, 0, 0);
    }

    internal void UpdateSelectionVisuals()
    {
        foreach (var v in _views.Values) Paint(v);
        SelInfo.Text = _selected.Count > 1 ? $"{_selected.Count} rows selected" : "";
        Format.RefreshFormatControls();
        Words.Queue();
        Side.Queue();
    }

    /// <summary>Fills the row's text from the document: the text box if the row has one, else its plain stand-in.</summary>
    internal void LoadBox(RowView v)
    {
        if (v.MadeBox == null)
        {
            RowText.LoadPlain(v);
            return;
        }
        _loading = true;
        RowText.Load(v);
        _loading = false;
    }
}
