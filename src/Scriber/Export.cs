using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Scriber;

/// <summary>Read-only copies of an outline for people without Scriber: plain text, and the pages that get printed.</summary>
static class Export
{
    static List<(Block b, int number)> NumberedRows(Doc doc)
    {
        var numbers = OutlineTree.Numbers(doc.Blocks);
        return doc.Blocks.Select(b => (b, numbers[b.Id])).ToList();
    }

    public static string Marker(Block b, int number) =>
        b.Type == "bullet" ? "• " : b.Type == "number" ? number + ". " : b.Type == "check" ? (b.Checked ? "☑ " : "☐ ") : "";

    /// <summary>A row's text with the address after each link's words, for copies that can't be clicked.</summary>
    static string Linked(Block b) => string.Concat(b.Runs.Select((r, i) =>
        r.Link != null && (i + 1 == b.Runs.Count || b.Runs[i + 1].Link != r.Link) && !r.Text.Contains(r.Link) ? r.Text + " <" + r.Link + ">" : r.Text));

    /// <summary>Comment threads grouped by row, in row order (threads on deleted rows last).</summary>
    public static IEnumerable<IGrouping<string, Comment>> ThreadsByRow(Doc doc) =>
        doc.Comments.OrderBy(c => c.CreatedAt).GroupBy(c => c.BlockId)
            .OrderBy(g => OutlineTree.IndexOf(doc.Blocks, g.Key) is var i && i < 0 ? int.MaxValue : i);

    /// <summary>"Row 3: its first words", the heading over a row's comments.</summary>
    public static string RowName(Doc doc, string blockId) => "Row " + OutlineTree.Preview(doc.Blocks, blockId).Replace(" | ", ": ");

    public static string Text(Doc doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine(doc.Title).AppendLine();
        foreach (var (b, n) in NumberedRows(doc))
        {
            var prefix = new string(' ', b.Level * 4) + Marker(b, n);
            sb.AppendLine(prefix + Linked(b).Replace("\n", "\n" + new string(' ', prefix.Length)));
        }
        if (doc.Comments.Count > 0)
        {
            sb.AppendLine().AppendLine("Comments").AppendLine("--------");
            foreach (var g in ThreadsByRow(doc))
            {
                sb.AppendLine().AppendLine(RowName(doc, g.Key));
                foreach (var c in g)
                {
                    sb.AppendLine($"  [{(c.Resolved ? "Resolved" : "Open")}] {c.Author} ({c.ModifiedAt.ToLocalTime():g}): {Indent(Anchors.Described(c), 4)}");
                    foreach (var r in c.Replies) sb.AppendLine($"      {r.Author} ({r.ModifiedAt.ToLocalTime():g}): {Indent(r.Text, 8)}");
                }
            }
        }
        return sb.ToString();

        static string Indent(string s, int n) => s.Replace("\n", "\n" + new string(' ', n));
    }

    /// <summary>A row without its colors and highlights.</summary>
    static Block Black(Block b) => new()
    {
        Id = b.Id, Level = b.Level, Type = b.Type, Checked = b.Checked, Heading = b.Heading,
        RowStyle = b.RowStyle?.Where(kv => kv.Key != "color").ToDictionary(kv => kv.Key, kv => kv.Value),
        Runs = b.Runs.Select(r =>
        {
            var c = r.With(r.Text);
            (c.Color, c.Highlight) = (null, null);
            return c;
        }).ToList(),
    };

    public static FlowDocument Print(Doc doc, PrintOptions? options = null)
    {
        options ??= new();
        int row = 0;
        var fd = new FlowDocument { FontFamily = new FontFamily(RowFmt.DefaultFont), FontSize = 13, Foreground = MainWindow.Br(RowFmt.Ink) };
        fd.Blocks.Add(new Paragraph(new Run(doc.Title)) { FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        foreach (var (original, n) in NumberedRows(doc))
        {
            var b = options.Plain ? Black(original) : original;
            var st = RowFmt.Of(b);
            var p = new Paragraph
            {
                Margin = new Thickness(b.Level * 24, 2, 0, 2), FontFamily = new FontFamily(st.Font), FontSize = st.Size,
                FontWeight = st.Bold ? FontWeights.Bold : FontWeights.Normal, FontStyle = st.Italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = MainWindow.Br(st.Color),
            };
            var marker = Marker(b, n);
            row++;
            if (options.RowNumbers) p.Inlines.Add(new Run(row + "   ") { Foreground = MainWindow.Br("#94A3B8"), FontSize = 11 });
            if (marker.Length > 0) p.Inlines.Add(new Run(marker) { Foreground = MainWindow.Br("#64748B") });
            p.Inlines.AddRange(RowText.Inlines(b, st, MainWindow.Br, MainWindow.Br)); // paper is light, whatever the screen is
            fd.Blocks.Add(p);
        }
        var comments = doc.Comments.Where(c => options.Comments && (options.Resolved || !c.Resolved)).ToList();
        if (comments.Count == 0) return fd;
        fd.Blocks.Add(new Paragraph(new Run("Comments")) { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 24, 0, 6) });
        foreach (var g in ThreadsByRow(doc).Where(g => g.Any(comments.Contains)))
        {
            fd.Blocks.Add(new Paragraph(new Run(RowName(doc, g.Key))) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
            foreach (var c in g.Where(comments.Contains))
            {
                fd.Blocks.Add(MessageParagraph(c, 12, c.Resolved ? "Resolved" : "Open"));
                foreach (var r in c.Replies) fd.Blocks.Add(MessageParagraph(r, 36, null));
            }
        }
        return fd;

        static Paragraph MessageParagraph(Message m, double indent, string? status)
        {
            var p = new Paragraph { Margin = new Thickness(indent, 2, 0, 2) };
            if (status != null) p.Inlines.Add(new Run($"[{status}] ") { Foreground = MainWindow.Br("#64748B") });
            p.Inlines.Add(new Run(m.Author) { FontWeight = FontWeights.SemiBold });
            p.Inlines.Add(new Run($"  {m.ModifiedAt.ToLocalTime():g}") { Foreground = MainWindow.Br("#64748B"), FontSize = 11 });
            p.Inlines.Add(new LineBreak());
            p.Inlines.Add(new Run(m is Comment c ? Anchors.Described(c) : m.Text));
            return p;
        }
    }

}
