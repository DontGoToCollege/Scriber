using System.Windows;
using System.Windows.Controls;

namespace Scriber;

/// <summary>Focus on one branch: only a row and what is under it shows (Ctrl+] in, Ctrl+[ out, and the line above the
/// outline). The document stays whole; only what is drawn changes, and rows added meanwhile stay under that row.</summary>
sealed class BranchFocus(MainWindow w)
{
    public string? Root { get; private set; }
    List<string> _above = new();     // the rows over it, nearest first: where to go when it is deleted
    HashSet<string>? _known;         // the rows there were before a change
    string? _next;                   // and the row that followed the branch
    string _crumbs = "";

    List<Block> Blocks => w._doc.Blocks;

    /// <summary>The rows on screen: from, up to but not including to, and the level that sits at the left edge.</summary>
    public (int From, int To, int Level) Range()
    {
        if (Root == null) return (0, Blocks.Count, 0);
        int r = w.Index(Root);
        if (r < 0) // deleted: show what was around it
        {
            Root = _above.FirstOrDefault(id => w.Index(id) >= 0);
            return Range();
        }
        Blocks[r].Collapsed = false;
        _above = Above(r).Select(b => b.Id).ToList();
        return (r, OutlineTree.End(Blocks, r), Blocks[r].Level);
    }

    public bool Shows(int i)
    {
        var (from, to, _) = Range();
        return i >= from && i < to;
    }

    IEnumerable<Block> Above(int row)
    {
        int level = Blocks[row].Level;
        for (int i = row - 1; i >= 0 && level > 0; i--)
        {
            if (Blocks[i].Level >= level) continue;
            level = Blocks[i].Level;
            yield return Blocks[i];
        }
    }

    public void In(string? id)
    {
        if (id == null || id == Root || w.Index(id) < 0) return;
        w.CommitTyping();
        Root = w._active = id;   // drawing brings the active row into the focus, so it moves first
        w.RenderRows();
        w.FocusRow(id, MainWindow.Caret.Keep);
    }

    public void Out()
    {
        if (Root == null) return;
        Range();
        Set(_above.FirstOrDefault());
    }

    /// <summary>Shows this branch, or the whole outline for null.</summary>
    public void Set(string? root)
    {
        w.CommitTyping();
        Root = root;
        w.RenderRows();
        if (w._active != null) w.FocusRow(w._active, MainWindow.Caret.Keep);
    }

    /// <summary>Another document, or another tab's: no redraw, the caller draws.</summary>
    public void Reset(string? root = null) => (Root, _known, _above) = (root, null, new());

    /// <summary>A row is wanted that is not on screen (found, undone, clicked in Review): goes out far enough to show it.</summary>
    public void Include(int row)
    {
        if (Root == null || row < 0 || Shows(row)) return;
        while (Root != null && !Shows(row)) Root = _above.FirstOrDefault();
        w.RenderRows();
    }

    /// <summary>Before a change to the rows.</summary>
    public void Remember()
    {
        _known = null;
        if (Root == null) return;
        var (_, to, _) = Range();
        _next = to < Blocks.Count ? Blocks[to].Id : null;
        _known = Blocks.Select(b => b.Id).ToHashSet();
    }

    /// <summary>After it: a new row (split, added, pasted, copied) that would have landed beside or above the focused
    /// row goes under it instead, with the new rows below it. Rows that were there before are left alone.</summary>
    public void Keep()
    {
        if (_known == null || Root == null) return;
        int r = w.Index(Root), to = _next == null ? Blocks.Count : w.Index(_next);
        if (r < 0) return;
        int floor = Blocks[r].Level, head = 0, by = 0;
        for (int i = r + 1; i < to; i++)
        {
            var b = Blocks[i];
            if (_known.Contains(b.Id))
            {
                by = 0;
                continue;
            }
            if (by > 0 && b.Level <= head) by = 0;
            if (by == 0 && b.Level <= floor) (head, by) = (b.Level, floor + 1 - b.Level);
            b.Level = Math.Min(20, b.Level + by);
        }
    }

    /// <summary>Tab and Shift+Tab may not take a row out of the branch, nor move the focused row itself.</summary>
    public bool Allows(int[] levels)
    {
        if (Root == null) return true;
        var (from, to, level) = Range();
        return levels[from] == level && Enumerable.Range(from + 1, to - from - 1).All(i => levels[i] > level);
    }

    /// <summary>Where dragged rows would land: as far left as asked, but never out of the branch.</summary>
    public List<(Block Row, int Level)>? PlanMove(IEnumerable<string> ids, int target, bool after, int sideways)
    {
        if (Root == null) return OutlineTree.PlanMove(Blocks, ids, target, after, sideways);
        var (from, to, _) = Range();
        if (target == from) after = true; // above the focused row is outside
        var inside = Blocks.GetRange(from + 1, to - from - 1);
        for (int by = sideways; by <= sideways + 20; by++)
        {
            if (OutlineTree.PlanMove(Blocks, ids, target, after, by) is not { } plan) return null;
            int r = plan.FindIndex(x => x.Row.Id == Root);
            var under = plan.Skip(r + 1).TakeWhile(x => x.Level > plan[r].Level).Select(x => x.Row).ToHashSet();
            if (inside.All(under.Contains)) return plan;
        }
        return null;
    }

    /// <summary>The line above the outline: the way back, one button per row over the focused one.</summary>
    public void ShowCrumbs()
    {
        var path = Root == null ? new() : Above(w.Index(Root)).Reverse().ToList();
        var key = Root == null ? "" : "›" + string.Join("›", path.Select(b => b.Id + b.Text));
        if (key == _crumbs) return;
        _crumbs = key;
        w.CrumbBar.Visibility = Root == null ? Visibility.Collapsed : Visibility.Visible;
        w.Crumbs.Children.Clear();
        if (Root == null) return;
        Crumb("All rows", null);
        foreach (var b in path)
        {
            var text = b.Text.Replace('\n', ' ').Trim();
            var sep = new TextBlock { Text = "›", Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
            sep.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
            w.Crumbs.Children.Add(sep);
            Crumb(text.Length == 0 ? "(empty row)" : text.Length > 32 ? text[..32] + "…" : text, b.Id);
        }
    }

    void Crumb(string text, string? root)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = text }, Style = (Style)w.FindResource("Small"), Margin = new Thickness(0),
            ToolTip = root == null ? "Show the whole outline (Ctrl+[ goes out one level)" : "Focus on this row",
        };
        b.Click += (_, _) => Set(root);
        w.Crumbs.Children.Add(b);
    }
}
