using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Xml.Linq;

namespace Scriber;

/// <summary>Self-check: find, replace, export and opening other files.</summary>
sealed partial class SelfTest
{
    void CheckFind()
    {
        CheckReplace();
        CheckExports();
        CheckTextFiles();
    }

    Doc Awkward()
    {
        var now = DateTimeOffset.UtcNow;
        var doc = new Doc { Title = "<script id=\"state\">x</script> & co" };
        doc.Blocks.Add(new Block { Id = "h", Heading = 2, Runs = { new TextRun { Text = "Plan *not italic* [not](a link) 1. <b>" } } });
        doc.Blocks.Add(new Block
        {
            Id = "i", Level = 1, Type = "check", Checked = true,
            Runs =
            {
                new TextRun { Text = "both ", Bold = true, Italic = true }, new TextRun { Text = "gone", Strike = true },
                new TextRun { Text = " " }, new TextRun { Text = "site (1)", Link = "https://example.com/a_(b)", Color = "#FF0000", Highlight = "#FFF176" },
                new TextRun { Text = " bad", Link = "file:///C:/a.exe" }, new TextRun { Text = " bell\u0007" },
            },
        });
        doc.Blocks.Add(new Block { Id = "j", Level = 2, Type = "number", Runs = { new TextRun { Text = "one\ntwo" } } });
        doc.Blocks.Add(new Block { Id = "k", Runs = { new TextRun { Text = "- not a list" } } });
        doc.Comments.Add(new Comment { BlockId = "k", Author = "<i>Ann</i>", Text = "see <script>", CreatedAt = now, ModifiedAt = now, Resolved = true });
        return doc;
    }

    void CheckExports()
    {
        var doc = Awkward();
        var docx = Path.Combine(_dir, "export.docx");
        w.LoadDocument(doc, null, null);
        Check(w.Exports.ExportTo(docx, WordExport.Bytes), "export to Word");
        using (var zip = ZipFile.OpenRead(docx))
        {
            XDocument Part(string name)
            {
                using var s = zip.GetEntry(name)!.Open();
                return XDocument.Load(s);
            }
            var parts = zip.Entries.Select(e => Part(e.FullName)).Count();
            var text = Part("word/document.xml").Root!.Value;
            var rels = Part("word/_rels/document.xml.rels").ToString();
            Check(parts == 5 && text.Contains("*not italic*") && text.Contains("☑") && text.Contains("see <script>") && text.Contains("bell"), "Word file has the text");
            Check(rels.Contains("https://example.com/a_(b)") && !rels.Contains("a.exe"), "and links only to web and mail addresses");
        }

        var page = TextExports.WebPage(doc);
        Check(!page.Contains("<script") && !page.Contains("<i>Ann") && page.Contains("&lt;script&gt;") && !page.Contains("href=\"file:") &&
              page.Contains("href=\"https://example.com/a_(b)\"") && page.Contains("<s>gone</s>") && page.Contains("<mark style=\"background:#FFF176\">"),
              "the web page escapes all text");

        var md = Path.Combine(_dir, "export.md");
        Check(w.Exports.ExportTo(md, d => Encoding.UTF8.GetBytes(TextExports.Markdown(d))), "export to Markdown");
        var back = DocFile.Load(md);
        var rows = back.Blocks;
        var i = rows.FindIndex(b => b.Type == "check");
        Check(rows.Any(b => b.Heading == 2 && b.Text == "Plan *not italic* [not](a link) 1. <b>") && rows.Any(b => b.Text == "- not a list" && b.Type == "none"),
              "Markdown keeps signs as they were typed:\n" + File.ReadAllText(md));
        Check(i > 0 && rows[i] is { Checked: true } && rows[i].Runs.Any(r => r.Text.StartsWith("both") && r.Bold == true && r.Italic == true) &&
              rows[i].Runs.Any(r => r.Text == "gone" && r.Strike == true) && rows[i].Runs.Any(r => r.Link == "https://example.com/a_%28b%29") &&
              rows[i].Runs.All(r => r.Link == null || !r.Link.StartsWith("file")) && rows[i + 1] is { Type: "number" } && rows[i + 1].Level == rows[i].Level + 1,
              "and marks, checkboxes and levels");

        int Blocks(PrintOptions o) => Export.Print(doc, o).Blocks.Count;
        Check(Blocks(new()) > Blocks(new(Comments: false)) && Blocks(new(Resolved: false)) == Blocks(new(Comments: false)), "printing can leave comments out");
        var plain = (Paragraph)Export.Print(doc, new(RowNumbers: true, Plain: true)).Blocks.ElementAt(2);
        Check(plain.Inlines.OfType<Run>().First().Text.StartsWith("2") && plain.Inlines.OfType<Run>().All(r => r.Background == null) &&
              doc.Blocks[1].Runs.Any(r => r.Highlight != null), "and number the rows, in black");
    }

    void CheckTextFiles()
    {
        var file = Path.Combine(_dir, "notes.md");
        var source = "# Trip\n\n- [ ] book\n    - seat\n";
        File.WriteAllText(file, source);
        w.LoadDocument(Doc.New(), null, null);
        Check(w._files.OpenPath(file) && w._path == null && w._doc.Title == "notes" && w._doc.Blocks[0] is { Heading: 1, Text: "Trip" } &&
              w._doc.Blocks[1].Type == "check" && w._doc.Blocks[2].Level == w._doc.Blocks[1].Level + 1, "a .md file opens as a new outline");
        w._doc.Blocks[0].Runs = new() { new TextRun { Text = "Changed" } };
        w.Touch();
        w._files.AutoSave(true);
        w._smokeAsk = _ => MessageBoxResult.OK;
        Check(!w._files.SaveTo(file) && !w.Exports.ExportTo(file, d => Encoding.UTF8.GetBytes(TextExports.Markdown(d))) && File.ReadAllText(file) == source,
              "and nothing is ever saved back over it");
        w._smokeAsk = null;
        var txt = Path.Combine(_dir, "list.txt");
        File.WriteAllBytes(txt, Encoding.Latin1.GetBytes("caf\u00e9\r\n\tC:\\_tmp\r\n"));
        Check(DocFile.Load(txt).Blocks is [{ Text: "caf\u00e9" }, { Text: "C:\\_tmp", Level: 1 }], "an older .txt file opens too");
    }

    void CheckReplace()
    {
        var doc = new Doc();
        doc.Blocks.Add(new Block { Id = "a", Runs = { new TextRun { Text = "Cat and " }, new TextRun { Text = "cAt", Bold = true, Link = "https://example.com" }, new TextRun { Text = "alog" } } });
        doc.Blocks.Add(new Block { Id = "b", Level = 1, Runs = { new TextRun { Text = "no match" } } });
        doc.Blocks.Add(new Block { Id = "c", Runs = { new TextRun { Text = "last cat" } } });
        doc.Comments.Add(new Comment { BlockId = "b", Author = "Ann", Text = "a cat comment", CreatedAt = DateTimeOffset.UtcNow, ModifiedAt = DateTimeOffset.UtcNow });
        doc.Blocks[0].Collapsed = true;
        w.LoadDocument(doc, null, null);

        w.FindBox.Text = "";
        w.Find.ShowReplace();
        w.FindBox.Text = "cat";
        Check(w.ReplaceLine.Visibility == Visibility.Visible && w.Find._matches.Count == 4 && w.Find._matches[2] is { Row: 1, InComment: true },
              "matches in rows and comments, ignoring case");
        w.Find.StepFind(1);
        w.Find.StepFind(1);
        Check(w.FindCount.Text == "3 of 4, in a comment" && w.ReviewPane.Visibility == Visibility.Visible && !w._doc.Blocks[0].Collapsed,
              "a comment match shows its row's comments: " + w.FindCount.Text);
        w.Find.Again(1);
        Check(w._views["c"].Box.Selection.Text == "cat", "F3 goes on");
        w.Find.Again(1);
        w.Find.Again(-1);
        Check(w.FindCount.Text == "4 of 4", "F3 wraps and Shift+F3 goes back");

        var root = (FrameworkElement)w.Content;
        root.Measure(new Size(1300, 760));
        root.Arrange(new Rect(0, 0, 1300, 760));
        root.UpdateLayout();
        Check(w.Find.Marks.Drawn.Count == 3 && w.Find.Marks.Drawn.All(r => r.Width is > 5 and < 80), $"every match in the rows is marked ({w.Find.Marks.Drawn.Count})");

        w.ReplaceBox.Text = "dogcat";
        w.Find.StepFind(1); // back to the first
        w.Find.ReplaceOne();
        var a = w._doc.Blocks[0];
        Check(a.Text == "dogcat and cAtalog" && w._views["a"].Box.Selection.Text == "cAt", "replace one, then on to the next: " + a.Text);
        w.Find.ReplaceOne();
        Check(a.Text == "dogcat and dogcatalog" && a.Runs.Single(r => r.Link != null) is { Text: "dogcat", Bold: true }, "the replacement keeps the formatting");
        w.Undo();
        w.Undo();
        Check(w._doc.Blocks[0].Text == "Cat and cAtalog", "each undoes");
        w.ReplaceBox.Text = "ox";
        w.Find.ReplaceAll();
        Check(string.Join("|", w._doc.Blocks.Select(b => b.Text)) == "ox and oxalog|no match|last ox" && w._doc.Comments[0].Text == "a cat comment",
              "replace all changes the rows and leaves comments");
        Check(w._doc.Blocks[0].Runs.Single(r => r.Link != null) is { Text: "ox", Bold: true }, "and keeps their formatting");
        w.Undo();
        Check(string.Join("|", w._doc.Blocks.Select(b => b.Text)) == "Cat and cAtalog|no match|last cat", "as one undo step");
        w.Find.CloseFind();
        root.UpdateLayout();
        Check(w.ReplaceLine.Visibility == Visibility.Collapsed && w.Find.Marks.Drawn.Count == 0, "closing takes the marks away");
        w.Review.ToggleReview();
    }
}
