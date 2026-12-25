using static Scriber.RowText;

namespace Scriber;

/// <summary>Changing the rows themselves: add, split, delete, indent, bullets and numbers, folding and moving.</summary>
public partial class MainWindow
{
    internal int Index(string? id) => OutlineTree.IndexOf(_doc.Blocks, id);
    Block? ActiveBlock() => _doc.Blocks.FirstOrDefault(b => b.Id == _active);
    int End(int i) => OutlineTree.End(_doc.Blocks, i);
    bool HasKids(int i) => OutlineTree.HasKids(_doc.Blocks, i);

    internal void AddRow(Block after, int level)
    {
        Mark();
        var nb = new Block { Level = level, Type = after.Type };
        _doc.Blocks.Insert(Index(after.Id) + 1, nb);
        Commit();
        RenderRows();
        FocusRow(nb.Id);
    }

    /// <summary>Enter: the text after the caret moves to a new row below.</summary>
    internal void SplitRow(RowView v)
    {
        Mark();
        var box = v.Box;
        if (!box.Selection.IsEmpty) box.Selection.Text = "";
        v.B.Runs = ReadBox(v);
        var (before, after) = TextRun.Split(v.B.Runs, CharOffset(box.Document, box.CaretPosition));
        v.B.Runs = TextRun.Merge(before);
        LoadBox(v);
        var rest = TextRun.Merge(after);
        var nb = new Block
        {
            Level = v.B.Level, Type = v.B.Type, Runs = rest,
            RowStyle = rest.Count > 0 && v.B.RowStyle != null ? new(v.B.RowStyle) : null,
        };
        _doc.Blocks.Insert(Index(v.B.Id) + 1, nb);
        Commit();
        RenderRows();
        FocusRow(nb.Id, Caret.Start);
    }

    /// <summary>Delete (preserveChildren false) removes rows with everything under them; Backspace keeps what is
    /// under them, one level up.</summary>
    void RemoveSelected(bool preserveChildren)
    {
        if (_selected.Count == 0) return;
        Mark();
        RemoveCore(preserveChildren, out var target);
        Commit();
        RenderRows();
        FocusRow(target);
    }

    /// <summary>Takes the selected rows out (no undo step, no redraw). Returns where the first one was.</summary>
    int RemoveCore(bool preserveChildren, out string target) => OutlineTree.Remove(_doc, _selected, preserveChildren, out target);

    void ClearSelectedText()
    {
        var rows = TargetRows();
        if (rows.Count == 0) return;
        Mark();
        foreach (var b in rows)
        {
            b.Runs = new();
            if (_views.TryGetValue(b.Id, out var v)) LoadBox(v);
        }
        Commit();
        FocusRow(rows[0].Id);
    }

    internal void ChangeIndent(int d)
    {
        var changes = new List<(Block b, int level)>();
        foreach (var i in _selected.Select(Index).Where(i => i >= 0).OrderBy(i => i))
        {
            var b = _doc.Blocks[i];
            int max = i > 0 ? _doc.Blocks[i - 1].Level + 1 : 0;
            int n = Math.Max(0, Math.Min(Math.Min(20, max), b.Level + d));
            if (n != b.Level) changes.Add((b, n));
        }
        if (changes.Count > 0)
        {
            Mark();
            foreach (var (b, n) in changes) b.Level = n;
            Commit();
            RenderRows();
        }
        if (_active != null) FocusRow(_active, Caret.Keep, true);
    }

    internal void LineType(string t)
    {
        var rows = TargetRows();
        if (rows.Count == 0) return;
        Mark();
        foreach (var b in rows) b.Type = b.Type == t ? "none" : t;
        Commit();
        RenderRows();
        if (_active != null) FocusRow(_active, Caret.Keep, true);
    }

    void SetAllCollapsed(bool collapse)
    {
        var targets = _doc.Blocks.Where((b, i) => HasKids(i)).ToList();
        if (targets.Count == 0) return;
        Mark();
        foreach (var b in targets) b.Collapsed = collapse;
        Commit();
        RenderRows();
        Toast(collapse ? "All rows collapsed" : "All rows expanded");
    }

    void ToggleAll()
    {
        var targets = _doc.Blocks.Where((b, i) => HasKids(i)).ToList();
        if (targets.Count > 0) SetAllCollapsed(targets.Any(b => !b.Collapsed));
    }

    void ToggleLevel(int level)
    {
        var targets = _doc.Blocks.Where((b, i) => b.Level == level && HasKids(i)).ToList();
        if (targets.Count == 0) return;
        Mark();
        bool collapse = targets.Any(b => !b.Collapsed);
        foreach (var b in targets) b.Collapsed = collapse;
        Commit();
        RenderRows();
    }

    void MoveSelected(int target, bool after)
    {
        var roots = SelectedRoots();
        if (roots.Count == 0) return;
        if (roots.Any(r => target >= r && target < End(r))) return; // onto itself or its own child: nothing to do
        Mark();
        var targetId = _doc.Blocks[target].Id;
        var moved = roots.SelectMany(r => _doc.Blocks.GetRange(r, End(r) - r)).ToList();
        var movedSet = moved.ToHashSet();
        _doc.Blocks.RemoveAll(movedSet.Contains);
        int ti = Index(targetId);
        _doc.Blocks.InsertRange(after ? End(ti) : ti, moved);
        _selected.Clear();
        foreach (var b in moved) _selected.Add(b.Id);
        _active = moved[0].Id;
        Commit();
        RenderRows();
        Toast("Rows moved");
    }
}
