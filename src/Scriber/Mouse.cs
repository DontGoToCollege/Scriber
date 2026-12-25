using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Scriber;

/// <summary>The mouse on rows: click and drag selection, dragging rows by the handle, and dropping from other programs.</summary>
public partial class MainWindow
{
    bool _dragSelect, _dragMulti;  // click-drag across rows
    int _dragStart;
    List<int>? _dragRoots;         // rows being moved by the handle
    int _dropIndex = -1, _dropSideways;
    bool _dropAfter;
    double _dragX;                 // where the drag started: moving right or left from there picks the level

    void WireOutline()
    {
        OutlineScroll.PreviewMouseMove += (_, e) =>
        {
            if (!_dragSelect || e.LeftButton != MouseButtonState.Pressed) return;
            int i = RowIndexAt(e.GetPosition(Rows).Y);
            if (i < 0 || (i == _dragStart && !_dragMulti)) return;
            if (!_dragMulti)
            {
                _dragMulti = true;
                ClearTextSelection();
                Keyboard.Focus(OutlineScroll);
                Mouse.Capture(OutlineScroll);
            }
            _active = _doc.Blocks[i].Id;
            SelectRange(_anchor, i);
            UpdateSelectionVisuals();
        };
        PreviewMouseLeftButtonUp += (_, _) =>
        {
            _dragSelect = false;
            if (_dragMulti && Mouse.Captured == OutlineScroll) Mouse.Capture(null);
            _dragMulti = false;
        };
    }

    static bool Within(DependencyObject? d, DependencyObject ancestor)
    {
        while (d != null)
        {
            if (d == ancestor || (ancestor is RichTextBox rtb && d == rtb.Document)) return true;
            d = d switch
            {
                Visual or Visual3D => VisualTreeHelper.GetParent(d),
                FrameworkContentElement fce => fce.Parent,
                _ => LogicalTreeHelper.GetParent(d),
            };
        }
        return false;
    }

    int RowIndexAt(double y)
    {
        int last = -1;
        for (int i = 0; i < _doc.Blocks.Count; i++)
        {
            if (!_views.TryGetValue(_doc.Blocks[i].Id, out var v) || v.Root.Visibility != Visibility.Visible) continue;
            last = i;
            if (y < v.Root.TranslatePoint(new Point(), Rows).Y + v.Root.ActualHeight) return i;
        }
        return last;
    }

    // ---------- mouse ----------

    void RowMouseDown(RowView v, MouseButtonEventArgs e)
    {
        var src = e.OriginalSource as DependencyObject;
        var mods = Keyboard.Modifiers;
        int i = Index(v.B.Id);
        if (mods.HasFlag(ModifierKeys.Alt))
        {
            if (Within(src, v.Handle) || Within(src, v.Badges)) return;
            e.Handled = true;
            if (mods.HasFlag(ModifierKeys.Shift)) ToggleAll();
            else ToggleLevel(v.B.Level);
            return;
        }
        if (Within(src, v.Fold) || Within(src, v.Handle) || Within(src, v.Badges)) return;
        bool inBox = Within(src, v.Box);
        bool tick = v.B.Type == "check" && Within(src, v.Marker);
        if (tick || (inBox && mods == ModifierKeys.Control && RichText.OpenAt(v.Box, e.GetPosition(v.Box))))
        {
            e.Handled = true;
            if (!tick) return;
            FocusRow(v.B.Id);
            Rich.Tick();
            return;
        }
        if (inBox && e.ClickCount == 2)
        {
            e.Handled = true;
            Review.OpenAdd(v.B.Id);
            return;
        }
        if (mods.HasFlag(ModifierKeys.Shift) || mods.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            ClearTextSelection();
            _active = v.B.Id;
            if (mods.HasFlag(ModifierKeys.Shift)) SelectRange(_anchor, i);
            else
            {
                if (!_selected.Remove(v.B.Id)) _selected.Add(v.B.Id);
                _anchor = i;
            }
            Keyboard.Focus(OutlineScroll); // typing must not go into one of several selected rows
            UpdateSelectionVisuals();
            return;
        }
        _selected.Clear();
        _selected.Add(v.B.Id);
        _active = v.B.Id;
        _anchor = i;
        _dragSelect = true;
        _dragMulti = false;
        _dragStart = i;
        UpdateSelectionVisuals();
        if (inBox) return;
        e.Handled = true;
        if (e.GetPosition(v.Root).X < Gutter) Keyboard.Focus(OutlineScroll);
        else FocusRow(v.B.Id);
    }

    void StartRowDrag(RowView v, MouseButtonEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
        if (!_selected.Contains(v.B.Id))
        {
            _selected.Clear();
            _selected.Add(v.B.Id);
            _active = v.B.Id;
            _anchor = Index(v.B.Id);
            UpdateSelectionVisuals();
        }
        Keyboard.Focus(OutlineScroll); // keys now act on the highlighted rows, not on the row last typed in
        _dragRoots = SelectedRoots();
        foreach (var r in _dragRoots)
            for (int j = r; j < End(r); j++) _views[_doc.Blocks[j].Id].Root.Opacity = 0.38;
        _dropIndex = -1;
        _dragX = e.GetPosition(Rows).X;
        v.Handle.CaptureMouse();
        e.Handled = true;
    }

    void RowDragMove(MouseEventArgs e)
    {
        if (_dragRoots == null) return;
        var p = e.GetPosition(this);
        if (p.X < 0 || p.Y < 0 || p.X > ActualWidth || p.Y > ActualHeight)
        {
            // dragged out of the window: hand a copy of the rows to whatever program they're dropped on
            var rows = _dragRoots.SelectMany(r => _doc.Blocks.GetRange(r, End(r) - r)).ToList();
            EndRowDrag(false);
            _dragOut = true; // brought back and dropped in Scriber, it's a move again (Clip.cs)
            try
            {
                DragDrop.DoDragDrop(this, RowClipboard.Data(_doc, rows), DragDropEffects.Copy);
            }
            finally
            {
                _dragOut = false;
            }
            return;
        }
        var at = e.GetPosition(Rows);
        int i = RowIndexAt(at.Y);
        if (i < 0) return;
        _dropIndex = i;
        _dropAfter = LowerHalf(i, at.Y);
        _dropSideways = (int)Math.Round((at.X - _dragX) / Indent);
        var first = _doc.Blocks[_dragRoots[0]];
        if (Branch.PlanMove(_selected, i, _dropAfter, _dropSideways) is { } plan)
            ShowDropLine(at.Y, plan.First(x => x.Row == first).Level - Branch.Range().Level); // the line starts where the rows would
        else
        {
            DropLine.Visibility = Visibility.Collapsed;
            _dropIndex = -1;
        }
    }

    internal void EndRowDrag(bool drop)
    {
        if (_dragRoots == null) return;
        _dragRoots = null;
        Mouse.Capture(null);
        DropLine.Visibility = Visibility.Collapsed;
        foreach (var v in _views.Values) v.Root.Opacity = 1;
        if (drop && _dropIndex >= 0) MoveSelected(_dropIndex, _dropAfter, _dropSideways);
        _dropIndex = -1;
    }

    /// <summary>Drop text, lists or rows from other programs (or from Scriber itself) between rows.</summary>
    void WireDrop()
    {
        OutlineScroll.AllowDrop = true;
        OutlineScroll.PreviewDragOver += (_, e) =>
        {
            e.Effects = RowClipboard.Pasteable(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
            if (e.Effects != DragDropEffects.None) ShowDropLine(e.GetPosition(Rows).Y);
            e.Handled = true;
        };
        OutlineScroll.PreviewDragLeave += (_, _) => DropLine.Visibility = Visibility.Collapsed;
        OutlineScroll.PreviewDrop += (_, e) =>
        {
            DropLine.Visibility = Visibility.Collapsed;
            e.Handled = true;
            if (!RowClipboard.Pasteable(e.Data)) return;
            int i = RowIndexAt(e.GetPosition(Rows).Y);
            bool after = i < 0 || e.GetPosition(_views[_doc.Blocks[i].Id].Root).Y >= _views[_doc.Blocks[i].Id].Root.ActualHeight / 2
                         || _doc.Blocks[i].Id == Branch.Root; // above the focused row is outside its branch
            int at = i < 0 ? _doc.Blocks.Count : after ? End(i) : i;
            int level = i < 0 ? 0 : _doc.Blocks[i].Level;
            if (_dragOut)
            {
                if (i >= 0) MoveSelected(i, after);
                return;
            }
            InStep(() =>
            {
                var nb = new Block { Level = level };
                _doc.Blocks.Insert(at, nb);
                RenderRows();
                PasteInto(_views[nb.Id], e.Data, false);
                if (nb.Runs.Count == 0 && _doc.Blocks.Contains(nb)) _doc.Blocks.Remove(nb); // nothing landed in it
            });
        };
    }

    bool LowerHalf(int i, double y)
    {
        var root = _views[_doc.Blocks[i].Id].Root;
        return y >= root.TranslatePoint(new Point(), Rows).Y + root.ActualHeight / 2;
    }

    void ShowDropLine(double y, int level = 0)
    {
        int i = RowIndexAt(y);
        if (i < 0) return;
        var root = _views[_doc.Blocks[i].Id].Root;
        var top = root.TranslatePoint(new Point(), Rows).Y;
        double left = Gutter + level * Indent;
        Canvas.SetLeft(DropLine, left);
        DropLine.Width = Math.Max(0, Rows.ActualWidth - left);
        Canvas.SetTop(DropLine, (LowerHalf(i, y) ? top + root.ActualHeight : top) - 1.5);
        DropLine.Visibility = Visibility.Visible;
    }
}
