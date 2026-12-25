namespace Scriber;

/// <summary>One row or comment written out. A row's folding is kept beside it: folding alone is not a change.</summary>
readonly record struct Item(string Json, bool Folded = false);

/// <summary>The outline as undo sees it: settings, and every row and comment written out on its own, so a step can
/// keep just the ones that changed.</summary>
sealed record Snapshot(string Head, Item[] Rows, Item[] Comments)
{
    public static readonly Snapshot Empty = new("", [], []);

    /// <summary>Writes the document out. Text already in <paramref name="previous"/> is kept as the same string, so
    /// steps don't hold two copies of a row that only moved.</summary>
    public static Snapshot Take(Doc d, Snapshot previous)
    {
        var known = previous.Rows.Concat(previous.Comments).Select(x => x.Json).ToHashSet();
        string Same(string json) => known.TryGetValue(json, out var old) ? old : json;

        var rows = new Item[d.Blocks.Count];
        for (int i = 0; i < rows.Length; i++)
        {
            var b = d.Blocks[i];
            bool folded = b.Collapsed;
            b.Collapsed = false;
            rows[i] = new(Same(DocFile.Write(b)), folded);
            b.Collapsed = folded;
        }
        var comments = d.Comments.Select(c => new Item(Same(DocFile.Write(c)))).ToArray();
        var (blocks, threads) = (d.Blocks, d.Comments);
        (d.Blocks, d.Comments) = ([], []);
        var head = DocFile.Write(d);
        (d.Blocks, d.Comments) = (blocks, threads);
        return new(head == previous.Head ? previous.Head : head, rows, comments);
    }

    /// <summary>A document like this snapshot. Rows and comments that <paramref name="now"/> (written out as
    /// <paramref name="written"/>) already has stay the same objects, and rows stay folded as they are.</summary>
    public Doc ToDoc(Doc now, Snapshot written)
    {
        var rows = written.Rows.Zip(now.Blocks).ToDictionary(x => x.First.Json, x => x.Second);
        var threads = written.Comments.Zip(now.Comments).DistinctBy(x => x.First.Json).ToDictionary(x => x.First.Json, x => x.Second);
        var folded = now.Blocks.ToDictionary(b => b.Id, b => b.Collapsed);
        var d = DocFile.Read<Doc>(Head);
        d.Blocks = Rows.Select(x =>
        {
            if (rows.TryGetValue(x.Json, out var b)) return b;
            b = DocFile.Read<Block>(x.Json);
            b.Collapsed = folded.GetValueOrDefault(b.Id, x.Folded);
            return b;
        }).ToList();
        d.Comments = Comments.Select(x => threads.GetValueOrDefault(x.Json) ?? DocFile.Read<Comment>(x.Json)).ToList();
        return d;
    }
}

/// <summary>A run of a list that one step replaced.</summary>
sealed record Splice(int At, Item[] Old, Item[] New)
{
    public static Splice? Between(Item[] a, Item[] b)
    {
        int min = Math.Min(a.Length, b.Length), head = 0, tail = 0;
        while (head < min && a[head].Json == b[head].Json) head++;
        if (head == a.Length && head == b.Length) return null;
        while (tail < min - head && a[^(tail + 1)].Json == b[^(tail + 1)].Json) tail++;
        return new(head, a[head..^tail], b[head..^tail]);
    }

    public Item[] Apply(Item[] list, bool back) => [.. list[..At], .. back ? Old : New, .. list[(At + (back ? New : Old).Length)..]];
}

/// <summary>One undo step: only what changed.</summary>
sealed record Step(string? OldHead, string? NewHead, Splice? Rows, Splice? Comments)
{
    /// <summary>The step from one snapshot to the next, or null if nothing but folding differs.</summary>
    public static Step? Between(Snapshot a, Snapshot b)
    {
        bool head = a.Head != b.Head;
        var rows = Splice.Between(a.Rows, b.Rows);
        var comments = Splice.Between(a.Comments, b.Comments);
        return head || rows != null || comments != null ? new(head ? a.Head : null, head ? b.Head : null, rows, comments) : null;
    }

    public Snapshot Apply(Snapshot s, bool back) => new((back ? OldHead : NewHead) ?? s.Head,
        Rows?.Apply(s.Rows, back) ?? s.Rows, Comments?.Apply(s.Comments, back) ?? s.Comments);
}

/// <summary>Undo history: what an undo or redo changed. No screen, no window: plain logic.</summary>
static class History
{
    /// <summary>Where an undo or redo should take you: the row, and the caret's place in it (-1 is its end). The first
    /// row that is new or different; if rows only went away, the one above; if rows only moved, the one that went
    /// furthest; if only comments changed, the commented row. Null if just a title or view setting changed.</summary>
    public static (string Id, int Caret)? Target(Doc before, Doc after)
    {
        var old = before.Blocks.Select((b, i) => (b, i)).ToDictionary(x => x.b.Id);
        foreach (var b in after.Blocks)
        {
            if (!old.TryGetValue(b.Id, out var o)) return (b.Id, -1);
            if (o.b.Level != b.Level || o.b.Type != b.Type || o.b.Checked != b.Checked || !MainWindow.SameText(o.b, b)) return (b.Id, CaretAfter(o.b, b));
        }
        if (before.Blocks.Count > after.Blocks.Count)
        {
            var kept = after.Blocks.Select(b => b.Id).ToHashSet();
            int gone = before.Blocks.FindIndex(b => !kept.Contains(b.Id));
            return (after.Blocks[Math.Clamp(gone - 1, 0, after.Blocks.Count - 1)].Id, -1);
        }
        var moved = after.Blocks.Select((b, i) => (b.Id, By: Math.Abs(old[b.Id].i - i))).MaxBy(x => x.By);
        if (moved.By > 0) return (moved.Id, -1);

        static Dictionary<string, string> Comments(Doc d) =>
            d.Comments.DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => System.Text.Json.JsonSerializer.Serialize(c));
        var was = Comments(before);
        var now = Comments(after);
        var changed = after.Comments.FirstOrDefault(c => was.GetValueOrDefault(c.Id) != now[c.Id])
                      ?? before.Comments.FirstOrDefault(c => !now.ContainsKey(c.Id));
        return changed != null && after.Blocks.Any(b => b.Id == changed.BlockId) ? (changed.BlockId, -1) : null;
    }

    /// <summary>Just past the last character that differs (text or look); -1 if no character does.</summary>
    static int CaretAfter(Block before, Block after)
    {
        static List<(char c, TextRun run)> Chars(Block b) => b.Runs.SelectMany(r => r.Text.Select(c => (c, r))).ToList();
        static bool Same((char c, TextRun run) x, (char c, TextRun run) y) => x.c == y.c && x.run.SameFormat(y.run);
        var a = Chars(before);
        var z = Chars(after);
        int min = Math.Min(a.Count, z.Count), head = 0, tail = 0;
        while (head < min && Same(a[head], z[head])) head++;
        if (head == a.Count && head == z.Count) return -1;
        while (tail < min - head && Same(a[^(tail + 1)], z[^(tail + 1)])) tail++;
        return z.Count - tail;
    }
}
