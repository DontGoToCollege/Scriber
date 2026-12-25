using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Scriber;

/// <summary>An outline as a Word document (.docx): a zip of XML, written here without any library.</summary>
static class WordExport
{
    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace Rels = "http://schemas.openxmlformats.org/package/2006/relationships";
    const string Muted = "64748B";

    public static byte[] Bytes(Doc doc)
    {
        var links = new List<string>();
        var body = new XElement(W + "body", Paragraph("Title", 0, false, Text(doc.Title)));
        var numbers = OutlineTree.Numbers(doc.Blocks);
        foreach (var b in doc.Blocks)
        {
            var st = RowFmt.Of(b);
            var marker = Export.Marker(b, numbers[b.Id]).TrimEnd();
            var runs = new List<XElement>();
            if (marker.Length > 0) runs.Add(Run(marker + "\t", color: Muted, size: st.Size));
            foreach (var x in b.Runs)
            {
                var run = Run(x.Text, x.Font ?? st.Font, x.Bold ?? st.Bold, x.Italic ?? st.Italic, x.Underline ?? st.Underline, x.Strike == true,
                    Rgb(x.Link != null && x.Color == null ? Links.Ink : x.Color ?? st.Color), x.Size ?? st.Size,
                    x.Highlight == null ? null : Rgb(x.Highlight));
                if (Links.Safe(x.Link) is not { } url)
                {
                    runs.Add(run);
                    continue;
                }
                links.Add(url.AbsoluteUri);
                runs.Add(new XElement(W + "hyperlink", new XAttribute(R + "id", "link" + links.Count), run));
            }
            body.Add(Paragraph(b.Heading > 0 ? "Heading" + b.Heading : null, b.Level, marker.Length > 0, runs.ToArray()));
        }
        if (doc.Comments.Count > 0)
        {
            body.Add(Paragraph("Heading1", 0, false, Text("Comments")));
            foreach (var g in Export.ThreadsByRow(doc))
            {
                body.Add(Paragraph(null, 0, false, Run(Export.RowName(doc, g.Key), bold: true)));
                foreach (var c in g)
                {
                    body.Add(Message(c, 1, c.Resolved ? "[Resolved] " : "[Open] "));
                    foreach (var r in c.Replies) body.Add(Message(r, 2, ""));
                }
            }
        }

        var zipped = new MemoryStream();
        using (var zip = new ZipArchive(zipped, ZipArchiveMode.Create, true))
        {
            void Part(string name, XElement root)
            {
                using var writer = XmlWriter.Create(zip.CreateEntry(name).Open(), new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = true });
                root.Save(writer);
            }
            XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
            const string kind = "application/vnd.openxmlformats-officedocument.wordprocessingml.";
            Part("[Content_Types].xml", new XElement(types + "Types",
                new XElement(types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/word/document.xml"), new XAttribute("ContentType", kind + "document.main+xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/word/styles.xml"), new XAttribute("ContentType", kind + "styles+xml"))));
            Part("_rels/.rels", new XElement(Rels + "Relationships", Relation("doc", "officeDocument", "word/document.xml")));
            Part("word/_rels/document.xml.rels", new XElement(Rels + "Relationships", Relation("styles", "styles", "styles.xml"),
                links.Select((url, i) => Relation("link" + (i + 1), "hyperlink", url, true))));
            Part("word/styles.xml", Styles());
            Part("word/document.xml", new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), new XAttribute(XNamespace.Xmlns + "r", R), body));
        }
        return zipped.ToArray();
    }

    static XElement Relation(string id, string type, string target, bool outside = false) => new(Rels + "Relationship",
        new XAttribute("Id", id), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/" + type),
        new XAttribute("Target", target), outside ? new XAttribute("TargetMode", "External") : null);

    static XElement Val(string name, object value) => new(W + name, new XAttribute(W + "val", value));

    static string Rgb(string hex) => (Hex.Parse(hex) ?? RowFmt.Ink)[1..];

    static XElement Paragraph(string? style, int level, bool marker, params XElement[] runs)
    {
        int hang = marker ? 360 : 0; // twentieths of a point: 360 is a quarter inch, one level
        return new XElement(W + "p", new XElement(W + "pPr",
            style == null ? null : Val("pStyle", style),
            level > 0 || marker ? new XElement(W + "ind", new XAttribute(W + "left", level * 360 + hang), new XAttribute(W + "hanging", hang)) : null), runs);
    }

    static XElement Text(string text) => Run(text);

    /// <summary>One stretch of text. Sizes are Scriber's pixels; Word counts half points. The order of the properties
    /// is the one Word insists on.</summary>
    static XElement Run(string text, string? font = null, bool bold = false, bool italic = false, bool underline = false, bool strike = false,
        string? color = null, double? size = null, string? fill = null)
    {
        var run = new XElement(W + "r", new XElement(W + "rPr",
            font == null ? null : new XElement(W + "rFonts", new XAttribute(W + "ascii", Clean(font)), new XAttribute(W + "hAnsi", Clean(font))),
            bold ? new XElement(W + "b") : null,
            italic ? new XElement(W + "i") : null,
            strike ? new XElement(W + "strike") : null,
            color == null ? null : Val("color", color),
            size is double s ? Val("sz", (int)Math.Round(s * 1.5)) : null,
            underline ? Val("u", "single") : null,
            fill == null ? null : new XElement(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "color", "auto"), new XAttribute(W + "fill", fill))));
        var lines = Clean(text).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) run.Add(new XElement(W + "br"));
            var cells = lines[i].Split('\t');
            for (int k = 0; k < cells.Length; k++)
            {
                if (k > 0) run.Add(new XElement(W + "tab"));
                if (cells[k].Length > 0) run.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), cells[k]));
            }
        }
        return run;
    }

    /// <summary>Without the control characters and half surrogate pairs XML can't hold.</summary>
    static string Clean(string s) => string.Concat(s.EnumerateRunes().Where(r => r.Value > 0xFFFF || XmlConvert.IsXmlChar((char)r.Value)).Select(r => r.ToString()));

    static XElement Message(Message m, int level, string status) => Paragraph(null, level, false,
        Run(status, color: Muted), Run(m.Author, bold: true), Run($"  {m.ModifiedAt.ToLocalTime():g}", color: Muted, size: 14), Run("\n" + Anchors.Described(m)));

    static XElement Styles()
    {
        XElement Style(string id, string name, int halfPoints, int? outline) => new(W + "style", new XAttribute(W + "type", "paragraph"), new XAttribute(W + "styleId", id),
            Val("name", name), id == "Normal" ? null : Val("basedOn", "Normal"), id == "Normal" ? null : Val("next", "Normal"),
            new XElement(W + "pPr", new XElement(W + "spacing", new XAttribute(W + "after", 60)), outline is int o ? Val("outlineLvl", o) : null),
            new XElement(W + "rPr", id == "Normal" ? null : new XElement(W + "b"), Val("sz", halfPoints)));
        return new XElement(W + "styles", new XAttribute(XNamespace.Xmlns + "w", W),
            new XElement(W + "docDefaults", new XElement(W + "rPrDefault", new XElement(W + "rPr",
                new XElement(W + "rFonts", new XAttribute(W + "ascii", RowFmt.DefaultFont), new XAttribute(W + "hAnsi", RowFmt.DefaultFont))))),
            Style("Normal", "Normal", 24, null), Style("Title", "Title", 36, null), Style("Heading1", "heading 1", 42, 0),
            Style("Heading2", "heading 2", 33, 1), Style("Heading3", "heading 3", 27, 2));
    }
}
