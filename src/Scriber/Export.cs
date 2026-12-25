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

    static string Marker(Block b, int number) => b.Type == "bullet" ? "• " : b.Type == "number" ? number + ". " : "";

    /// <summary>Comment threads grouped by row, in row order (threads on deleted rows last).</summary>
    static IEnumerable<IGrouping<string, Comment>> ThreadsByRow(Doc doc) =>
        doc.Comments.OrderBy(c => c.CreatedAt).GroupBy(c => c.BlockId)
            .OrderBy(g => OutlineTree.IndexOf(doc.Blocks, g.Key) is var i && i < 0 ? int.MaxValue : i);

    public static string Text(Doc doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine(doc.Title).AppendLine();
        foreach (var (b, n) in NumberedRows(doc))
        {
            var prefix = new string(' ', b.Level * 4) + Marker(b, n);
            sb.AppendLine(prefix + b.Text.Replace("\n", "\n" + new string(' ', prefix.Length)));
        }
        if (doc.Comments.Count > 0)
        {
            sb.AppendLine().AppendLine("Comments").AppendLine("--------");
            foreach (var g in ThreadsByRow(doc))
            {
                sb.AppendLine().AppendLine("Row " + OutlineTree.Preview(doc.Blocks, g.Key).Replace(" | ", ": "));
                foreach (var c in g)
                {
                    sb.AppendLine($"  [{(c.Resolved ? "Resolved" : "Open")}] {c.Author} ({c.ModifiedAt.ToLocalTime():g}): {Indent(c.Text, 4)}");
                    foreach (var r in c.Replies) sb.AppendLine($"      {r.Author} ({r.ModifiedAt.ToLocalTime():g}): {Indent(r.Text, 8)}");
                }
            }
        }
        return sb.ToString();

        static string Indent(string s, int n) => s.Replace("\n", "\n" + new string(' ', n));
    }

    public static FlowDocument Print(Doc doc)
    {
        var fd = new FlowDocument { FontFamily = new FontFamily(RowFmt.DefaultFont), FontSize = 13, Foreground = MainWindow.Br(RowFmt.Ink) };
        fd.Blocks.Add(new Paragraph(new Run(doc.Title)) { FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        foreach (var (b, n) in NumberedRows(doc))
        {
            var st = RowFmt.Of(b);
            var p = new Paragraph
            {
                Margin = new Thickness(b.Level * 24, 2, 0, 2), FontFamily = new FontFamily(st.Font), FontSize = st.Size,
                FontWeight = st.Bold ? FontWeights.Bold : FontWeights.Normal, FontStyle = st.Italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = MainWindow.Br(st.Color),
            };
            var marker = Marker(b, n);
            if (marker.Length > 0) p.Inlines.Add(new Run(marker) { Foreground = MainWindow.Br("#64748B") });
            p.Inlines.AddRange(RowText.Inlines(b, st, MainWindow.Br)); // paper is light, whatever the screen is
            fd.Blocks.Add(p);
        }
        if (doc.Comments.Count == 0) return fd;
        fd.Blocks.Add(new Paragraph(new Run("Comments")) { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 24, 0, 6) });
        foreach (var g in ThreadsByRow(doc))
        {
            fd.Blocks.Add(new Paragraph(new Run("Row " + OutlineTree.Preview(doc.Blocks, g.Key).Replace(" | ", ": "))) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
            foreach (var c in g)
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
            p.Inlines.Add(new Run(m.Text));
            return p;
        }
    }

}
