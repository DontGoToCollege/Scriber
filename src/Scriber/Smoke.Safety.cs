using System.IO;
using System.Windows;

namespace Scriber;

/// <summary>Self-check: what a stranger's text or a restart must not break or lose.</summary>
sealed partial class SelfTest
{
    void CheckSafety()
    {
        CheckStrangers();
        CheckRestore();
        CheckUnposted();
        CheckJoinedSuggestion();
        CheckSources();
    }

    void CheckStrangers()
    {
        const string html = "<p style=\"font-family:'\\\\host\\share\\f.ttf#F'; font-size:100000px; color:rgb(99999999999,0,0)\">x</p>" +
                            "<p><font face=\"\\\\host\\share\\g\">y</font></p>";
        var runs = Html.ToItems(html).SelectMany(x => x.Runs).Concat(Html.ToRuns(html)).ToList();
        Check(runs.Count > 0 && runs.All(r => r.Font == null && r.Size == null && r.Color == null), "pasted fonts, sizes and colors are cleaned");
        var row = new Block
        {
            RowStyle = new() { ["font-family"] = "\\\\host\\share\\f.ttf#F", ["font-size"] = "100000px", ["color"] = "rgb(99999999999,0,0)" },
        };
        Check(RowFmt.Of(row) is { Font: RowFmt.DefaultFont, Size: RowFmt.DefaultSize, Color: RowFmt.Ink }, "and a row's own style");
        Check(TextImport.Read([0x93, 0x61, 0x94, 0x20, 0x80], "old.txt").Blocks[0].Text == "“a” €", "an older Windows text file");
    }

    void CheckRestore()
    {
        var dir = Path.Combine(_dir, "restore");
        Directory.CreateDirectory(dir);
        string a = Path.Combine(dir, "a.scriber"), bad = Path.Combine(dir, "bad.scriber"), c = Path.Combine(dir, "c.scriber"),
            held = Path.Combine(dir, "held.scriber");
        DocFile.Save(DocOf("a"), a);
        DocFile.Save(DocOf("c"), c);
        DocFile.Save(DocOf("held"), held);
        File.WriteAllText(bad, "{ not an outline");
        w.LoadDocument(Doc.New(), null, null);
        w._settings.OpenTabs = string.Join("|", a, bad, c);
        w._settings.LastDocument = a;
        w.Tabs.Restore();
        Check(w.Tabs.Count == 2 && w.Tabs.FileOf(0) == a && w.Tabs.FileOf(1) == c && w._path == a, "one bad file doesn't stop the other tabs");
        while (w.Tabs.Count > 1) w.Tabs.Close();
        w.LoadDocument(Doc.New(), null, null);

        using (var other = new Instances(w._instances.Prefix) { Patience = TimeSpan.Zero, Quiet = true })
        {
            other.Claim(held);
            int asked = 0;
            w._smokeAsk = _ =>
            {
                asked++;
                return MessageBoxResult.OK;
            };
            w._settings.OpenTabs = null;
            w._settings.LastDocument = held;
            w.Tabs.Restore();
            Pump();
            Check(w.Tabs.Untouched && asked == 0, "a last file another window has is left to it");
            w._smokeAsk = null;
        }

        var prefix = w._instances.Prefix + "-first";
        using var one = new Instances(prefix) { Patience = TimeSpan.Zero, Quiet = true };
        using var two = new Instances(prefix) { Patience = TimeSpan.Zero, Quiet = true };
        one.Join(true);
        two.Join(true);
        Check(one.First && !two.First, "only a window started with no other brings every tab back");
    }

    void CheckUnposted()
    {
        w.NameBox.Text = "Smoke Author";
        Outline("row");
        var row = w._doc.Blocks[0];
        var answer = MessageBoxResult.No;
        int asked = 0;
        w._smokeAsk = _ =>
        {
            asked++;
            return answer;
        };
        w.Review.OpenAdd(row.Id);
        w.Review.ToggleSuggest();
        Check(!w.Review.Unposted, "an untouched suggestion box holds nothing");
        w.SuggestBox.Text = "other";
        w.Tabs.New();
        Check(!w.Tabs.SaveAll() && asked == 1 && w.Tabs.At == 0 && w.SuggestBox.Text == "other",
            "closing the window asks about a suggestion typed in another tab, and shows it");
        w.Tabs.Close();
        Check(asked == 2 && w.Tabs.Count == 2 && w.Review.Unposted, "so does closing its tab, and No keeps it");
        w.Review.ToggleSuggest();
        w.NewComment.Text = "half typed";
        Check(w.Review.Unposted, "a comment not posted counts");
        w.Review._drafts.Clear();
        w.Review._drafts["reply:gone"] = "for a deleted thread";
        Check(!w.Review.Unposted, "a reply to a deleted thread doesn't");
        w.Review._drafts.Clear();
        while (w.Tabs.Count > 1) w.Tabs.Close(w.Tabs.Count - 1);
        w._smokeAsk = null;
        w.LoadDocument(Doc.New(), null, null);
    }

    void CheckJoinedSuggestion()
    {
        w.NameBox.Text = "Smoke Author";
        var r = KeyRows((0, "first "), (0, "second"));
        w.Review.OpenAdd(r[1].Id);
        w.Review.ToggleSuggest();
        w.SuggestBox.Text = "SECOND";
        Check(RowJoin.Try(w, CaretAt(r[1], 0), -1), "join with a suggestion half typed");
        Check(w.SuggestBox.Text == "SECOND" && w.QuoteText.Text == "On “second”", "the suggestion moves along, about its own words");
        w.Undo();
        Check(w.SuggestBox.Text == "SECOND" && w.QuoteLine.Visibility == Visibility.Collapsed, "and back with undo");
        w.Redo();
        w.Review.PostComment();
        var c = w._doc.Comments.Single();
        Check(c.BlockId == r[0].Id && c.Quote == "second", "it posts on the joined row");
        w.Review.Accept(c);
        Check(w._doc.Blocks[0].Text == "first SECOND", "and accepting leaves the other row's text");
        if (w.Review._review) w.Review.ToggleReview();
    }

    void CheckSources()
    {
        var dir = Path.Combine(_dir, "sources");
        Directory.CreateDirectory(dir);
        string page = Path.Combine(dir, "old.html"), notes = Path.Combine(dir, "notes.md"), settings = Path.Combine(dir, "settings.json");
        File.WriteAllText(page, Fixture2x);
        File.WriteAllText(notes, "mine");
        w.LoadDocument(DocOf("x"), null, null);
        int asked = 0;
        w._smokeAsk = _ =>
        {
            asked++;
            return MessageBoxResult.OK;
        };
        byte[] New(Doc d) => [1];
        Check(!w.Exports.ExportTo(page, New) && File.ReadAllText(page) == Fixture2x, "an export never replaces an old saved page");
        Check(!w._files.SaveTo(page) && File.ReadAllText(page) == Fixture2x, "nor does Save as");
        w._settings.AddImported(notes); // as left by an earlier run
        Check(!w.Exports.ExportTo(notes, New) && !w._files.SaveTo(notes) && File.ReadAllText(notes) == "mine" && asked == 4,
            "nor a file imported before the restart");
        w._smokeAsk = null;

        var first = Settings.Load(settings);
        var second = Settings.Load(settings);
        first.AddImported("one");
        first.Save();
        second.AddImported("two");
        second.Save();
        Check(Settings.Load(settings).Imported == "one|two", "imported files are remembered, from every window");
        w.LoadDocument(Doc.New(), null, null);
    }
}
