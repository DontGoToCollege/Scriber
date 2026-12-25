using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Scriber;

/// <summary>An outline as Markdown and as a web page. All of the outline's text is escaped in both.</summary>
static class TextExports
{
    // ---------- Markdown ----------

    static string Escape(string s) => Regex.Replace(s, @"[\\`*_\[\]<>&~#|]", "\\$0");

    /// <summary>Escaped text for the start of a line, where "- ", "+ " and "1. " would start a list.</summary>
    static string Start(string s) => Regex.Replace(s, @"^(\s*)(?:(?<n>\d+)(?<p>[.)])|(?<p>[-+=]))", m => m.Groups[1].Value + m.Groups["n"].Value + "\\" + m.Groups["p"].Value);

    static string Line(Block b)
    {
        var st = RowFmt.Of(b);
        var parts = new List<(string text, bool bold, bool italic, bool strike, string? link)>();
        foreach (var r in b.Runs)
        {
            var p = (text: r.Text, bold: b.Heading == 0 && (r.Bold ?? st.Bold), italic: r.Italic ?? st.Italic, strike: r.Strike == true,
                link: Links.Safe(r.Link) == null ? null : r.Link);
            if (parts.Count > 0 && parts[^1] is var last && (last.bold, last.italic, last.strike, last.link) == (p.bold, p.italic, p.strike, p.link))
                parts[^1] = last with { text = last.text + p.text };
            else parts.Add(p);
        }
        var sb = new StringBuilder();
        for (int i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            if (p.link != null && (i == 0 || parts[i - 1].link != p.link)) sb.Append('[');
            // the marks go inside the spaces around the words, or Markdown doesn't see them
            var words = p.text.Trim();
            if (words.Length == 0) sb.Append(p.text);
            else
            {
                var x = Escape(words);
                if (p.italic) x = p.bold ? "_" + x + "_" : "*" + x + "*";
                if (p.bold) x = "**" + x + "**";
                if (p.strike) x = "~~" + x + "~~";
                sb.Append(p.text[..(p.text.Length - p.text.TrimStart().Length)]).Append(x).Append(p.text[p.text.TrimEnd().Length..]);
            }
            if (p.link != null && (i + 1 == parts.Count || parts[i + 1].link != p.link))
                sb.Append("](").Append(p.link.Replace("(", "%28").Replace(")", "%29")).Append(')');
        }
        return sb.ToString();
    }

    public static string Markdown(Doc doc)
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append(Escape(doc.Title)).Append('\n');
        var numbers = OutlineTree.Numbers(doc.Blocks);
        var listed = new bool[22]; // whether the last row at each level was written as a list item
        bool list = false;
        for (int i = 0; i < doc.Blocks.Count; i++)
        {
            var b = doc.Blocks[i];
            // a plain top row stands alone; anything with a marker or under a list is a list item
            bool item = b.Type != "none" || (b.Level > 0) || (b.Heading == 0 && OutlineTree.HasKids(doc.Blocks, i));
            int depth = listed.Take(b.Level).Count(x => x);
            listed[b.Level] = item;
            var indent = new string(' ', depth * 4);
            var marker = !item ? "" : b.Type == "number" ? numbers[b.Id] + ". " : b.Type == "check" ? (b.Checked ? "- [x] " : "- [ ] ") : "- ";
            var text = Line(b);
            if (b.Heading > 0) text = new string('#', b.Heading) + " " + text;
            else text = Start(text);
            if (!item || !list) sb.Append('\n');
            list = item;
            sb.Append(indent).Append(marker).Append(text.Replace("\n", "  \n" + indent + new string(' ', marker.Length))).Append('\n');
        }
        if (doc.Comments.Count == 0) return sb.ToString();
        sb.Append("\n## Comments\n");
        foreach (var g in Export.ThreadsByRow(doc))
        {
            sb.Append("\n**").Append(Escape(Export.RowName(doc, g.Key))).Append("**\n\n");
            foreach (var c in g)
            {
                Message(sb, c, "- " + (c.Resolved ? "\\[Resolved\\] " : "\\[Open\\] "));
                foreach (var r in c.Replies) Message(sb, r, "    - ");
            }
        }
        return sb.ToString();

        static void Message(StringBuilder sb, Message m, string lead) => sb.Append(lead).Append(Escape(m.Author))
            .Append($" ({m.ModifiedAt.ToLocalTime():g}): ").Append(Escape(Anchors.Described(m)).Replace("\n", " ")).Append('\n');
    }

    // ---------- web page ----------

    public static string WebPage(Doc doc)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        // nothing on the page may run or load anything
        sb.Append("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\">")
            .Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>").Append(E(doc.Title)).Append("</title>")
            .Append("<style>body{font:16px 'Segoe UI',Arial,sans-serif;color:#172033;background:#fff;max-width:860px;margin:32px auto;padding:0 16px}")
            .Append("p,li,h1,h2,h3{white-space:pre-wrap;margin:4px 0;min-height:1.3em}.meta{color:#64748b;font-size:13px}.reply{margin-left:32px}</style></head>\n<body>")
            .Append("<h1>").Append(E(doc.Title)).Append("</h1>\n").Append(Html.ToHtml(doc.Blocks, OutlineTree.Numbers(doc.Blocks)));
        if (doc.Comments.Count > 0)
        {
            sb.Append("\n<h2>Comments</h2>");
            foreach (var g in Export.ThreadsByRow(doc))
            {
                sb.Append("<h3>").Append(E(Export.RowName(doc, g.Key))).Append("</h3>");
                foreach (var c in g)
                {
                    Message(c, "", c.Resolved ? "[Resolved] " : "[Open] ");
                    foreach (var r in c.Replies) Message(r, " class=\"reply\"", "");
                }
            }
        }
        return sb.Append("\n</body></html>\n").ToString();

        void Message(Message m, string look, string status) => sb.Append("<p").Append(look).Append("><span class=\"meta\">").Append(status)
            .Append("</span><b>").Append(E(m.Author)).Append("</b> <span class=\"meta\">").Append(E($"{m.ModifiedAt.ToLocalTime():g}"))
            .Append("</span><br>").Append(E(Anchors.Described(m))).Append("</p>");
    }
}
