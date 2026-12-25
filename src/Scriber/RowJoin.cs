using System.Windows;
using System.Windows.Documents;
using static Scriber.MainWindow;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Backspace at the start of a row and Delete at its end: joining it with the row above or below.</summary>
static class RowJoin
{
    /// <summary>The next row above (dir -1) or below (dir 1) that isn't folded away, or -1.</summary>
    public static int Next(List<Block> blocks, int i, int dir)
    {
        int found = -1;
        int? cut = null; // level of the folded row whose children are hidden
        for (int k = 0; k < blocks.Count; k++)
        {
            if (cut is int c && blocks[k].Level > c) continue;
            cut = blocks[k].Collapsed ? blocks[k].Level : null;
            if (dir < 0 && k < i) found = k;
            if (dir > 0 && k > i) return k;
        }
        return found;
    }

    /// <summary>Joins when the caret is at that edge of a row with text. False leaves the key to the text box.</summary>
    public static bool Try(MainWindow w, RowView v, int dir)
    {
        var box = v.Box;
        if (v.B.Runs.Count == 0 || !box.Selection.IsEmpty ||
            CharOffset(box.Document, box.CaretPosition) != (dir < 0 ? 0 : v.B.Text.Length)) return false;
        int i = w.Index(v.B.Id), j = Next(w._doc.Blocks, i, dir);
        if (j < 0 || !w.Branch.Shows(j)) return false;
        w.Mark();
        Block into = w._doc.Blocks[Math.Min(i, j)], from = w._doc.Blocks[Math.Max(i, j)];
        int seam = into.Text.Length;
        Join(w._doc, into, from);
        w.Review.RowJoined(from.Id, into.Id);
        w.Commit();
        w.RenderRows();
        w.Review.RenderReview();
        w.LoadBox(w._views[into.Id]);
        w.FocusRow(into.Id, Caret.Keep);
        var joined = w._views[into.Id].Box;
        joined.CaretPosition = PointerAt(joined.Document, seam);
        return true;
    }

    /// <summary>Moves a later row's text, comments and children into an earlier one. An empty earlier row takes the
    /// later row's look as well, so the text doesn't change under the user.</summary>
    static void Join(Doc doc, Block into, Block from)
    {
        var blocks = doc.Blocks;
        int at = blocks.IndexOf(from), end = OutlineTree.End(blocks, at);
        // the children keep their levels if they still fit under the row now above them
        int up = Math.Max(0, from.Level - blocks[at - 1].Level);
        for (int k = at + 1; k < end; k++) blocks[k].Level -= up;
        if (into.Runs.Count == 0)
            (into.Runs, into.RowStyle, into.Type, into.Checked, into.Heading) = (from.Runs, from.RowStyle, from.Type, from.Checked, from.Heading);
        else into.Runs = TextRun.Merge(into.Runs.Concat(Restyle(from.Runs, RowFmt.Of(from), RowFmt.Of(into))));
        blocks.RemoveAt(at);
        (doc.Joined ??= new())[from.Id] = into.Id;
        foreach (var c in doc.Comments)
            if (c.BlockId == from.Id) c.BlockId = into.Id;
        if (end > at + 1) OutlineTree.Reveal(blocks, at); // never leave the children folded away
    }

    /// <summary>Runs only store what differs from their row's look, so moving them to another row restates them.</summary>
    static IEnumerable<TextRun> Restyle(IEnumerable<TextRun> runs, RowFmt was, RowFmt now) => runs.Select(r =>
    {
        bool bold = r.Bold ?? was.Bold, italic = r.Italic ?? was.Italic, underline = r.Underline ?? was.Underline;
        string font = r.Font ?? was.Font, color = r.Color ?? was.Color;
        double size = r.Size ?? was.Size;
        var n = r.With(r.Text);
        n.Bold = bold != now.Bold ? bold : null;
        n.Italic = italic != now.Italic ? italic : null;
        n.Underline = underline != now.Underline ? underline : null;
        n.Font = !string.Equals(font, now.Font, StringComparison.OrdinalIgnoreCase) ? font : null;
        n.Size = Math.Abs(size - now.Size) > 0.1 ? size : null;
        n.Color = color != now.Color ? color : null;
        return n;
    });
}
