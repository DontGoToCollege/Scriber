namespace Scriber;

/// <summary>Questions and changes on the outline tree (rows and their levels). No screen, no window: plain logic.</summary>
static class OutlineTree
{
    public static int IndexOf(List<Block> blocks, string? id) => id == null ? -1 : blocks.FindIndex(b => b.Id == id);

    /// <summary>Index just past row i and everything under it.</summary>
    public static int End(List<Block> blocks, int i) => After(blocks, i, blocks[i].Level);

    /// <summary>Where a new row of this level goes below row i without taking any rows under itself.</summary>
    public static int After(List<Block> blocks, int i, int level)
    {
        int e = i + 1;
        while (e < blocks.Count && blocks[e].Level > level) e++;
        return e;
    }

    public static bool HasKids(List<Block> blocks, int i) => i + 1 < blocks.Count && blocks[i + 1].Level > blocks[i].Level;

    /// <summary>The row itself or, when it is folded away, the folded row that hides it.</summary>
    public static int Shown(List<Block> blocks, int row)
    {
        int shown = 0;
        int? cut = null; // level of the folded row whose children are hidden
        for (int k = 0; k <= row; k++)
        {
            if (cut is int c && blocks[k].Level > c) continue;
            cut = blocks[k].Collapsed ? blocks[k].Level : null;
            shown = k;
        }
        return shown;
    }

    /// <summary>Of the given rows, those that aren't inside another of them, in order.</summary>
    public static List<int> Roots(List<Block> blocks, IEnumerable<string> ids)
    {
        var idx = ids.Select(id => IndexOf(blocks, id)).Where(i => i >= 0).OrderBy(i => i).ToList();
        var roots = new List<int>();
        foreach (var i in idx)
            if (!roots.Any(r => i < End(blocks, r))) roots.Add(i);
        return roots;
    }

    /// <summary>Tab and Shift+Tab: each given row moves a level with everything under it. Returns every row's new
    /// level; a branch goes no deeper than one level under the row above it.</summary>
    public static int[] Indent(List<Block> blocks, IEnumerable<string> ids, int d)
    {
        var levels = blocks.Select(b => b.Level).ToArray();
        foreach (var r in Roots(blocks, ids))
        {
            int end = End(blocks, r), deepest = 0;
            for (int i = r; i < end; i++) deepest = Math.Max(deepest, levels[i]);
            int room = Math.Min(20 - deepest, (r > 0 ? levels[r - 1] + 1 : 0) - levels[r]);
            int by = d > 0 ? Math.Max(0, Math.Min(d, room)) : Math.Max(d, -levels[r]);
            for (int i = r; i < end; i++) levels[i] += by;
        }
        return levels;
    }

    /// <summary>Where dragged rows would land when dropped before or after the target row: every row in its new order
    /// with its new level, or null inside a dragged row's own branch. <paramref name="sideways"/> is how many levels the
    /// drag moved right; the level is then fitted so nothing is more than one deeper than the row above it, and the rows
    /// below don't end up under the dropped ones.</summary>
    public static List<(Block Row, int Level)>? PlanMove(List<Block> blocks, IEnumerable<string> ids, int target, bool after, int sideways)
    {
        var roots = Roots(blocks, ids);
        if (roots.Count == 0 || roots.Any(r => target > r && target < End(blocks, r))) return null;
        int gap = roots.Contains(target) || !after ? target : blocks[target].Collapsed ? End(blocks, target) : target + 1;
        var moved = roots.SelectMany(r => blocks.GetRange(r, End(blocks, r) - r)).ToHashSet();
        var rest = blocks.Where(b => !moved.Contains(b)).ToList();
        int at = blocks.Take(gap).Count(b => !moved.Contains(b));
        int min = at < rest.Count ? rest[at].Level : 0;
        int max = at > 0 ? rest[at - 1].Level + 1 : 0;
        for (int k = 0; k < at; k++) // not into a folded row, where they would vanish
            if (rest[k].Collapsed && HasKids(rest, k) && End(rest, k) >= at) max = Math.Min(max, rest[k].Level);

        var plan = rest.Take(at).Select(b => (b, b.Level)).ToList();
        int by = sideways; // the first row decides; the others shift as far as it did
        foreach (var r in roots)
        {
            var branch = blocks.GetRange(r, End(blocks, r) - r);
            int own = blocks[r].Level, room = 20 - (branch.Max(b => b.Level) - own);
            int above = r == roots[0] ? max : plan[^1].Level + 1;
            int level = Math.Max(min, Math.Min(own + by, Math.Min(above, room)));
            if (r == roots[0]) by = level - own;
            plan.AddRange(branch.Select(b => (b, b.Level - own + level)));
        }
        plan.AddRange(rest.Skip(at).Select(b => (b, b.Level)));
        return plan;
    }

    /// <summary>Alt+Up/Down: each given row, with everything under it, trades places with the row beside it at the same
    /// level. Returns the new order, or null when nothing can move.</summary>
    public static List<Block>? MoveAmongSiblings(List<Block> blocks, IEnumerable<string> ids, int dir)
    {
        var list = blocks.ToList();
        var roots = Roots(blocks, ids).Select(i => blocks[i]).ToList();
        var picked = roots.ToHashSet();
        if (dir > 0) roots.Reverse();
        bool moved = false;
        foreach (var b in roots)
        {
            int i = list.IndexOf(b), end = End(list, i), j = end;
            if (dir < 0)
                for (j = i - 1; j >= 0 && list[j].Level > b.Level; j--) { }
            if (j < 0 || j >= list.Count || list[j].Level != b.Level || picked.Contains(list[j])) continue;
            var branch = list.GetRange(i, end - i);
            int to = dir < 0 ? j : i + End(list, j) - j;
            list.RemoveRange(i, branch.Count);
            list.InsertRange(to, branch);
            moved = true;
        }
        return moved ? list : null;
    }

    /// <summary>The number each numbered row shows, as on screen.</summary>
    public static Dictionary<string, int> Numbers(List<Block> blocks)
    {
        var counts = new int[22];
        var map = new Dictionary<string, int>();
        foreach (var b in blocks)
        {
            for (int k = b.Level + 1; k < counts.Length; k++) counts[k] = 0;
            if (b.Type == "number") counts[b.Level]++;
            map[b.Id] = Math.Max(1, counts[b.Level]);
        }
        return map;
    }

    /// <summary>A row's number and the start of its text, for lists of comments.</summary>
    public static string Preview(List<Block> blocks, string blockId)
    {
        int i = IndexOf(blocks, blockId);
        if (i < 0) return "Deleted row";
        var t = blocks[i].Text.Replace('\n', ' ').Trim();
        return $"{i + 1} | {(t.Length > 90 ? t[..90] + "…" : t)}";
    }

    /// <summary>Unfolds the rows above a row so it can be seen.</summary>
    public static bool Reveal(List<Block> blocks, int row)
    {
        bool changed = false;
        int min = blocks[row].Level;
        for (int j = row - 1; j >= 0 && min > 0; j--)
        {
            if (blocks[j].Level >= min) continue;
            min = blocks[j].Level;
            if (blocks[j].Collapsed)
            {
                blocks[j].Collapsed = false;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Takes the selected rows out, with their comments. Delete (preserveChildren false) removes them with
    /// everything under them; Backspace keeps what is under them, one level up. Returns where the first one was, and in
    /// <paramref name="target"/> the row to go to next.</summary>
    public static int Remove(Doc doc, IEnumerable<string> selected, bool preserveChildren, out string target)
    {
        var old = doc.Blocks;
        var sel = new HashSet<string>(selected);
        var removed = new HashSet<string>(sel);
        var output = new List<Block>();
        int first = int.MaxValue;
        string? focusChild = null;
        for (int i = 0; i < old.Count; i++)
        {
            var b = old[i];
            if (sel.Contains(b.Id))
            {
                first = Math.Min(first, i);
                int j = i + 1;
                var cut = new Stack<int>(); // levels of the removed rows above the one looked at
                cut.Push(b.Level);
                for (; j < old.Count && old[j].Level > b.Level; j++)
                {
                    while (old[j].Level <= cut.Peek()) cut.Pop();
                    if (preserveChildren && !sel.Contains(old[j].Id))
                    {
                        old[j].Level = Math.Max(b.Level, old[j].Level - cut.Count); // up once for each
                        output.Add(old[j]);
                        focusChild ??= old[j].Id;
                    }
                    else
                    {
                        removed.Add(old[j].Id);
                        if (sel.Contains(old[j].Id)) cut.Push(old[j].Level);
                    }
                }
                i = j - 1;
                continue;
            }
            if (!removed.Contains(b.Id)) output.Add(b);
        }
        if (output.Count == 0) output.Add(new Block());
        doc.Blocks = output;
        doc.Forget(doc.Comments.Where(c => removed.Contains(c.BlockId)));
        doc.Comments.RemoveAll(c => removed.Contains(c.BlockId));
        // Backspace goes to the row above, like in text; Delete to the row that took the removed row's place
        int at = Math.Clamp(preserveChildren ? first - 1 : first, 0, output.Count - 1);
        target = preserveChildren && first > 0 ? output[at].Id : focusChild ?? output[at].Id;
        return first;
    }
}
