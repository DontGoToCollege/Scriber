using System.Windows;
using System.Windows.Input;

namespace Scriber;

/// <summary>Which row is active and which are selected: focus, moving between rows and extending the selection.</summary>
public partial class MainWindow
{
    internal void FocusRow(string id, Caret where = Caret.End, bool keepSelection = false)
    {
        Branch.Include(Index(id));
        // never a row a fold hides: the next key would act on something that can't be seen
        if (Index(id) is var i and >= 0 && OutlineTree.Shown(_doc.Blocks, i) is var shown && shown != i)
            (id, where, keepSelection) = (_doc.Blocks[shown].Id, Caret.End, false);
        _active = id;
        if (!keepSelection)
        {
            _selected.Clear();
            _selected.Add(id);
        }
        _anchor = Math.Max(0, Index(id));
        UpdateSelectionVisuals();
        if (!_views.TryGetValue(id, out var v)) return;
        var box = v.Box; // made now if the row had none
        // the self-check places the caret too; only layout, focus and scrolling need a window
        if (!_smoke)
        {
            // at once, not queued: keys typed right after Enter or Tab must land in the new row
            Rows.UpdateLayout(); // a new row or box must be laid out before focus and scrolling (nothing to do otherwise)
            box.Focus();
        }
        if (where == Caret.End) v.Box.CaretPosition = v.Box.Document.ContentEnd;
        else if (where == Caret.Start) v.Box.CaretPosition = v.Box.Document.ContentStart;
        if (!_smoke) v.Root.BringIntoView();
    }

    bool MoveToRow(int dir)
    {
        int i = Index(_active);
        do i += dir;
        while (i >= 0 && i < _doc.Blocks.Count && _views[_doc.Blocks[i].Id].Root.Visibility != Visibility.Visible);
        if (i < 0 || i >= _doc.Blocks.Count) return false;
        FocusRow(_doc.Blocks[i].Id);
        return true;
    }

    internal void SelectRange(int a, int b)
    {
        _selected.Clear();
        for (int i = Math.Max(0, Math.Min(a, b)); i <= Math.Min(_doc.Blocks.Count - 1, Math.Max(a, b)); i++) _selected.Add(_doc.Blocks[i].Id);
    }

    void SelectAllRows()
    {
        ClearTextSelection();
        _selected.Clear();
        var (from, to, _) = Branch.Range();
        for (int i = from; i < to; i++) _selected.Add(_doc.Blocks[i].Id);
        _active = _doc.Blocks[from].Id;
        _anchor = from;
        if (!_smoke) Keyboard.Focus(OutlineScroll);
        UpdateSelectionVisuals();
    }

    void ClearTextSelection()
    {
        foreach (var v in _views.Values)
            if (v.MadeBox is { Selection.IsEmpty: false } box) box.Selection.Select(box.Selection.End, box.Selection.End);
    }

    /// <summary>Selected rows that aren't inside another selected row, in order.</summary>
    List<int> SelectedRoots()
    {
        var idx = _selected.Select(Index).Where(i => i >= 0).OrderBy(i => i).ToList();
        var roots = new List<int>();
        foreach (var i in idx)
            if (!roots.Any(r => i < End(r))) roots.Add(i);
        return roots;
    }

    internal List<Block> TargetRows()
    {
        var rows = _doc.Blocks.Where(b => _selected.Contains(b.Id)).ToList();
        if (rows.Count == 0 && ActiveBlock() is { } a) rows.Add(a);
        return rows;
    }

    /// <summary>Shift+Up/Down: grow or shrink the row selection from the row where it started.</summary>
    internal void ExtendRows(int dir)
    {
        int i = Index(_active);
        if (i < 0) return;
        int j = i;
        do j += dir;
        while (j >= 0 && j < _doc.Blocks.Count && _views[_doc.Blocks[j].Id].Root.Visibility != Visibility.Visible);
        if (j < 0 || j >= _doc.Blocks.Count) return;
        ClearTextSelection();
        if (_selected.Count <= 1) _anchor = i;
        _active = _doc.Blocks[j].Id;
        SelectRange(_anchor, j);
        if (!_smoke) Keyboard.Focus(OutlineScroll); // typing must not go into one of several selected rows
        UpdateSelectionVisuals();
        _views[_active].Root.BringIntoView();
    }
}
