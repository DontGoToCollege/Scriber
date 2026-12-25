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
        _doc.Blocks.Insert(OutlineTree.After(_doc.Blocks, Index(after.Id), level), nb);
        Commit();
        RenderRows();
        FocusRow(nb.Id);
    }

    /// <summary>Enter: the text after the caret moves to a new row below (the first child of an open row, after the
    /// branch of a folded one). At the start of a row, an empty row goes above instead.</summary>
    internal void SplitRow(RowView v)
    {
        Mark();
        var box = v.Box;
        if (!box.Selection.IsEmpty) box.Selection.Text = "";
        v.B.Runs = ReadBox(v);
        int i = Index(v.B.Id), caret = CharOffset(box.Document, box.CaretPosition);
        if (caret == 0 && v.B.Runs.Count > 0)
        {
            // the text stays in its row, so its comments and children stay with it. Above the focused row is outside
            // the branch, so there the empty row goes below it.
            bool top = v.B.Id == Branch.Root;
            var empty = new Block { Level = v.B.Level + (top ? 1 : 0), Type = v.B.Type, RowStyle = v.B.RowStyle == null ? null : new(v.B.RowStyle) };
            _doc.Blocks.Insert(top ? i + 1 : i, empty);
            Commit();
            RenderRows();
            FocusRow(top ? empty.Id : v.B.Id, Caret.Start);
            return;
        }
        var (before, after) = TextRun.Split(v.B.Runs, caret);
        v.B.Runs = TextRun.Merge(before);
        LoadBox(v);
        var rest = TextRun.Merge(after);
        var nb = new Block
        {
            Level = v.B.Level, Type = v.B.Type, Runs = rest, Heading = rest.Count > 0 ? v.B.Heading : 0,
            RowStyle = rest.Count > 0 && v.B.RowStyle != null ? new(v.B.RowStyle) : null,
        };
        int at = i + 1;
        if (HasKids(i))
        {
            if (v.B.Collapsed) at = End(i);
            else nb.Level++;
        }
        _doc.Blocks.Insert(at, nb);
        Commit();
        RenderRows();
        FocusRow(nb.Id, Caret.Start);
    }

    /// <summary>Delete (preserveChildren false) removes rows with everything under them; Backspace keeps what is
    /// under them, one level up. Comments on removed rows go with them, and a note says so (not for a cut: they are on
    /// the clipboard with the rows).</summary>
    internal void RemoveSelected(bool preserveChildren, bool cut = false)
    {
        if (_selected.Count == 0) return;
        Mark();
        int had = _doc.Comments.Count;
        RemoveCore(preserveChildren, out var target);
        Commit();
        RenderRows();
        FocusRow(target);
        int lost = had - _doc.Comments.Count;
        if (lost == 0) return;
        Review.RenderReview();
        if (!cut) Note.Show(CommentsGone(lost));
    }

    static string CommentsGone(int n) => n == 1 ? "1 comment deleted with its row" : $"{n} comments deleted with their rows";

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
        var levels = OutlineTree.Indent(_doc.Blocks, _selected, d);
        if (!Branch.Allows(levels)) Toast("That would leave the focused branch (Ctrl+[ goes out)");
        else if (!levels.SequenceEqual(_doc.Blocks.Select(b => b.Level)))
        {
            Mark();
            var heads = SelectedRoots().Select(i => _doc.Blocks[i]).ToList(); // as before: one may end up inside another
            for (int i = 0; i < levels.Length; i++) _doc.Blocks[i].Level = levels[i];
            foreach (var b in heads) OutlineTree.Reveal(_doc.Blocks, Index(b.Id)); // indented into a folded row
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

    /// <summary>The rows with something under them, among those on screen (all, unless a branch has the focus).</summary>
    List<Block> Folders()
    {
        var (from, to, _) = Branch.Range();
        return _doc.Blocks.Where((b, i) => i >= from && i < to && b.Id != Branch.Root && HasKids(i)).ToList();
    }

    void SetAllCollapsed(bool collapse)
    {
        var targets = Folders();
        if (targets.Count == 0) return;
        FoldChange(() =>
        {
            foreach (var b in targets) b.Collapsed = collapse;
        });
    }

    void ToggleAll()
    {
        var targets = Folders();
        if (targets.Count > 0) SetAllCollapsed(targets.Any(b => !b.Collapsed));
    }

    void ToggleLevel(int level)
    {
        var targets = Folders().Where(b => b.Level == level).ToList();
        if (targets.Count == 0) return;
        bool collapse = targets.Any(b => !b.Collapsed);
        FoldChange(() =>
        {
            foreach (var b in targets) b.Collapsed = collapse;
        });
    }

    /// <summary>A drop by the handle. <paramref name="sideways"/> is how many levels the drag moved right.</summary>
    internal void MoveSelected(int target, bool after, int sideways = 0)
    {
        var plan = Branch.PlanMove(_selected, target, after, sideways);
        if (plan == null || plan.SequenceEqual(_doc.Blocks.Select(b => (b, b.Level)))) return;
        var roots = SelectedRoots();
        var heads = roots.Select(r => _doc.Blocks[r]).ToList(); // as before: one may end up inside another
        var moved = roots.SelectMany(r => _doc.Blocks.GetRange(r, End(r) - r)).ToList();
        Mark();
        foreach (var (b, level) in plan) b.Level = level;
        _doc.Blocks = plan.Select(x => x.Row).ToList();
        _selected.Clear();
        foreach (var b in moved) _selected.Add(b.Id);
        _active = moved[0].Id;
        foreach (var b in heads) OutlineTree.Reveal(_doc.Blocks, Index(b.Id));
        _anchor = Index(_active); // Shift+Up/Down starts from where the rows are now
        Commit();
        RenderRows();
    }

    /// <summary>Alt+Up/Down: the row or selection moves up or down among its neighbours, branch and all.</summary>
    internal void MoveAmongSiblings(int dir)
    {
        if (OutlineTree.MoveAmongSiblings(_doc.Blocks, TargetRows().Select(b => b.Id), dir) is not { } order) return;
        Mark();
        _doc.Blocks = order;
        Commit();
        RenderRows();
        if (_active != null) FocusRow(_active, Caret.Keep, true);
    }
}
