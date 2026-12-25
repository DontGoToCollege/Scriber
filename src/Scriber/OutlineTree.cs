namespace Scriber;

/// <summary>Questions and changes on the outline tree (rows and their levels). No screen, no window: plain logic.</summary>
static class OutlineTree
{
    public static int IndexOf(List<Block> blocks, string? id) => id == null ? -1 : blocks.FindIndex(b => b.Id == id);

    /// <summary>Index just past row i and everything under it.</summary>
    public static int End(List<Block> blocks, int i)
    {
        int level = blocks[i].Level, e = i + 1;
        while (e < blocks.Count && blocks[e].Level > level) e++;
        return e;
    }

    public static bool HasKids(List<Block> blocks, int i) => i + 1 < blocks.Count && blocks[i + 1].Level > blocks[i].Level;

    /// <summary>Of the given rows, those that aren't inside another of them, in order.</summary>
    public static List<int> Roots(List<Block> blocks, IEnumerable<string> ids)
    {
        var idx = ids.Select(id => IndexOf(blocks, id)).Where(i => i >= 0).OrderBy(i => i).ToList();
        var roots = new List<int>();
        foreach (var i in idx)
            if (!roots.Any(r => i < End(blocks, r))) roots.Add(i);
        return roots;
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
                for (; j < old.Count && old[j].Level > b.Level; j++)
                {
                    if (preserveChildren && !sel.Contains(old[j].Id))
                    {
                        old[j].Level = Math.Max(b.Level, old[j].Level - 1);
                        output.Add(old[j]);
                        focusChild ??= old[j].Id;
                    }
                    else removed.Add(old[j].Id);
                }
                i = j - 1;
                continue;
            }
            if (!removed.Contains(b.Id)) output.Add(b);
        }
        if (output.Count == 0) output.Add(new Block());
        doc.Blocks = output;
        doc.Comments.RemoveAll(c => removed.Contains(c.BlockId));
        // Backspace goes to the row above, like in text; Delete to the row that took the removed row's place
        int at = Math.Clamp(preserveChildren ? first - 1 : first, 0, output.Count - 1);
        target = preserveChildren && first > 0 ? output[at].Id : focusChild ?? output[at].Id;
        return first;
    }
}
