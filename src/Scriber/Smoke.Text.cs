using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Self-check: row text and formatting.</summary>
sealed partial class SelfTest
{
    void CheckText()
    {
        CheckMarks();
        CheckLinks();
        CheckChecksAndHeadings();
        CheckMoreLooks();
    }

    void CheckMoreLooks()
    {
        Check(MainWindow.Fonts.Length > 10 && MainWindow.Fonts.Contains("Segoe UI") && MainWindow.Sizes.Contains(48), "more fonts and sizes");
        Check(ColorPicker.At(0, 0.5) == "#FF0000" && ColorPicker.At(1.0 / 3, 0.5) == "#00FF00" && ColorPicker.At(0.4, 0) == "#FFFFFF" &&
              ColorPicker.At(0.4, 1) == "#000000", "the color field's corners");
        var b = KeyRows((0, "color me"))[0];
        Pick(b, 0, 5);
        w.ColorChoices._smokePick = _ => "#12AB7F";
        Button(w.ColorMore, "Custom color…");
        Check(Marks(b) == "color+c#12AB7F| me" && w._doc.LastTextColor == "#12AB7F", "a custom color: " + Marks(b));
        Pick(b, 6, 8);
        Button(w.ColorMore, "Custom highlight…");
        Check(b.Runs[^1] is { Text: "me", Highlight: "#12AB7F" }, "a custom highlight: " + Marks(b));
        Pick(b, 6, 8);
        Button(w.ColorMore, "No highlight");
        Check(b.Runs.All(r => r.Highlight == null), "and no highlight");
        w.ColorChoices._smokePick = null;

        static void Button(System.Windows.Controls.Panel panel, string text) => panel.Children.OfType<System.Windows.Controls.Button>()
            .First(x => text.Equals(x.Content)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    static string Marks(Block b) => string.Join("|", b.Runs.Select(r =>
        r.Text + (r.Bold == true ? "+b" : "") + (r.Underline == true ? "+u" : "") + (r.Strike == true ? "+s" : "") +
        (r.Highlight != null ? "+h" + r.Highlight : "") + (r.Link != null ? "+l" : "") + (r.Color != null ? "+c" + r.Color : "")));

    void Pick(Block b, int from, int to)
    {
        w.FocusRow(b.Id);
        var box = w._views[b.Id].Box;
        box.Selection.Select(PointerAt(box.Document, from), PointerAt(box.Document, to));
    }

    void CheckMarks()
    {
        var b = KeyRows((0, "alpha beta gamma"))[0];
        Pick(b, 6, 10);
        Check(w.Rich.OnKey(Key.H, ModifierKeys.Control | ModifierKeys.Shift, true), "Ctrl+Shift+H is taken");
        w.Rich.OnKey(Key.X, ModifierKeys.Control | ModifierKeys.Shift, true);
        w.Format.Exec("underline");
        const string all = "alpha |beta+u+s+h#FFF176| gamma";
        Check(Marks(b) == all, "highlight, strikethrough and underline on selected words: " + Marks(b));
        Check(Marks(new Block { Runs = ReadBox(w._views[b.Id]) }) == all, "and the text box holds the same");
        w.Format.Exec("underline");
        Check(Marks(b) == "alpha |beta+s+h#FFF176| gamma", "underline off leaves the strikethrough: " + Marks(b));
        w.Undo();
        b = w._doc.Blocks[0];
        Check(Marks(b) == all && Marks(new Block { Runs = ReadBox(w._views[b.Id]) }) == all, "undo brings it back");

        var file = Path.Combine(_dir, "marks.scriber");
        Check(w._files.SaveTo(file) && Marks(DocFile.Load(file).Blocks[0]) == all, "they survive saving");
        w.Look.SetDark(true);
        var shown = ReadBox(w._views[b.Id]);
        var back = ((System.Windows.Media.SolidColorBrush)Theme.Paper("#FFF176")).Color;
        Check(back.R < 140 && Marks(new Block { Runs = shown }) == all, "dark mode darkens the highlight but the outline keeps its color");
        w.Look.SetDark(false);

        var copied = RowClipboard.Data(w._doc, w._doc.Blocks);
        var html = Html.ToItems(Html.Fragment((string)copied.GetData(DataFormats.Html)));
        Check(Marks(new Block { Runs = html[0].Runs }) == all, "and copying as HTML: " + Marks(new Block { Runs = html[0].Runs }));
    }

    void CheckLinks()
    {
        foreach (var bad in new[] { "file:///C:/Windows/notepad.exe", "javascript:alert(1)", "\\\\server\\share\\a.exe", "ms-settings:", "C:\\a.exe", "vbscript://x", "notepad.exe" })
            Check(Links.Safe(bad) == null, "not a link: " + bad);
        Check(Links.Typed("example.com/a") == "https://example.com/a" && Links.Typed("pat@example.com") == "mailto:pat@example.com" &&
              Links.Typed("javascript:alert(1)") == null && Links.Typed("file:c") == null, "typed addresses");

        var opened = new List<string>();
        var shell = Links.Shell;
        Links.Shell = opened.Add;
        Check(Links.Open("https://example.com/x") && !Links.Open("file:///C:/a.exe") && !Links.Open("calc.exe") &&
              opened.SequenceEqual(new[] { "https://example.com/x" }), "only web and mail addresses are ever opened");
        Links.Shell = shell;

        var hostile = DocFile.Parse("""{"blocks":[{"runs":[{"text":"click","link":"file:///C:/a.exe","font":"\\\\srv\\x#F","color":"nonsense","size":-4}]}]}""");
        var r = hostile.Blocks[0].Runs[0];
        Check(r is { Text: "click", Link: null, Font: null, Color: null, Size: null }, "a stranger's bad link and values become plain text");

        var b = KeyRows((0, "see here now"))[0];
        w.Rich._smokeLink = _ => "example.com";
        Pick(b, 4, 8);
        w.Rich.OnKey(Key.K, ModifierKeys.Control, true);
        Check(Marks(b) == "see |here+l| now" && b.Runs[1].Link == "https://example.com", "Ctrl+K links the selected words: " + Marks(b));
        var box = w._views[b.Id].Box;
        Check(Marks(new Block { Runs = ReadBox(w._views[b.Id]) }) == "see |here+l| now", "read back from the box without its link color");
        Pick(b, 5, 7);
        w.Format.Exec("bold");
        Check(b.Runs.Where(x => x.Link != null).Select(x => x.Text).SequenceEqual(new[] { "h", "er", "e" }), "bold inside a link keeps it a link: " + Marks(b));

        CaretAt(b, 8);
        Check(RichText.TypeBesideLink(box, "!"), "typing at a link's end");
        b.Runs = ReadBox(w._views[b.Id]);
        Check(b.Text == "see here! now" && b.Runs.Where(x => x.Link != null).Sum(x => x.Text.Length) == 4, "doesn't grow the link: " + Marks(b));
        CaretAt(b, 6);
        Check(!RichText.TypeBesideLink(box, "x"), "typing inside a link stays in it");

        CaretAt(b, 6);
        w.Rich._smokeLink = _ => "javascript:alert(1)";
        w.Rich.EditLink();
        Check(b.Runs.Any(x => x.Link == "https://example.com"), "another kind of address is refused");
        w.Rich._smokeLink = _ => "";
        w.Rich.EditLink();
        Check(b.Runs.All(x => x.Link == null) && b.Text == "see here! now", "an empty address removes the whole link");
        CaretAt(b, b.Text.Length);
        w.Rich._smokeLink = _ => "pat@example.com";
        w.Rich.EditLink();
        Check(b.Text == "see here! nowpat@example.com" && b.Runs[^1].Link == "mailto:pat@example.com", "with nothing selected the address goes in");
        w.Rich._smokeLink = null;
    }

    void CheckChecksAndHeadings()
    {
        var rows = KeyRows((0, "Title"), (0, "task"));
        CaretAt(rows[1], 0);
        w.Rich.OnKey(Key.Enter, ModifierKeys.Control, true);
        Check(w._doc.Blocks[1] is { Type: "check", Checked: false } && w._views[rows[1].Id].Marker.Text == "☐", "Ctrl+Enter makes a checkbox");
        w.Rich.OnKey(Key.Enter, ModifierKeys.Control, true);
        Check(w._doc.Blocks[1].Checked && w._views[rows[1].Id].Marker.Text == "☑", "and ticks it");
        w.Undo();
        Check(!w._doc.Blocks[1].Checked, "undo unticks");
        w.Redo();

        CaretAt(w._doc.Blocks[0], 5);
        w.Rich.OnKey(Key.D1, ModifierKeys.Control | ModifierKeys.Alt, true);
        var head = w._doc.Blocks[0];
        var box = w._views[head.Id].Box;
        Check(head.Heading == 1 && box.Document.FontSize == 28 && RowFmt.Of(head).Bold, "Ctrl+Alt+1 makes a heading");
        Check(ReadBox(w._views[head.Id]) is [{ Bold: null, Size: null }], "its words take the heading's look");
        w.Format.Exec("bold");
        Check(!RowFmt.Of(w._doc.Blocks[0]).Bold, "bold can be taken off a heading");
        w.Format.Exec("bold");
        Check(RowFmt.Of(w._doc.Blocks[0]).Bold, "and put back");
        CaretAt(w._doc.Blocks[0], 5);
        w.SplitRow(w._views[head.Id]);
        Check(w._doc.Blocks[1] is { Heading: 0 }, "Enter after a heading starts a normal row");
        w.Undo();

        var file = Path.Combine(_dir, "checks.scriber");
        Check(w._files.SaveTo(file), "save");
        var saved = DocFile.Load(file);
        Check(saved.Blocks[0].Heading == 1 && saved.Blocks[1] is { Type: "check", Checked: true }, "heading and tick survive saving");
        var text = Export.Text(saved);
        Check(text.Contains("☑ task"), "ticks show in the text export");

        var data = RowClipboard.Data(w._doc, w._doc.Blocks);
        var plain = Html.FromPlain((string)data.GetData(DataFormats.UnicodeText));
        var web = Html.ToItems(Html.Fragment((string)data.GetData(DataFormats.Html)));
        Check(plain[1] is { Type: "check", Checked: true, Text: "task" } && web[1] is { Type: "check", Checked: true, Text: "task" } && web[0].Heading == 1,
              "and copying as text and HTML");
        CaretAt(w._doc.Blocks[1], 4);
        w.PasteInto(w._views[w._doc.Blocks[1].Id], data, false);
        Check(w._doc.Blocks.Count == 4 && w._doc.Blocks[2].Heading == 1 && w._doc.Blocks[3] is { Type: "check", Checked: true }, "pasted rows keep them");

        var md = Html.FromPlain("## Plan\n- [ ] ~~old~~ [site](https://example.com) [bad](file:///x)\n- [x] done");
        Check(md[0] is { Heading: 2, Text: "Plan" } && md[1] is { Type: "check", Checked: false } && md[1].Text == "old site [bad](file:///x)" &&
              md[1].Runs.Any(r => r.Strike == true) && md[1].Runs.Any(r => r.Link == "https://example.com") && md[2].Checked, "Markdown marks paste");

        w.Rich.Heading(0);
        CaretAt(w._doc.Blocks[0], 0);
        w.Rich.Heading(0);
        Check(w._doc.Blocks[0].Heading == 0 && w._views[w._doc.Blocks[0].Id].Box.Document.FontSize == 16, "Ctrl+Alt+0 makes it normal again");
    }
}
