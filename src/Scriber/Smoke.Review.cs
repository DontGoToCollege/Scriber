using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Self-check: comments, the review panel and merge.</summary>
sealed partial class SelfTest
{
    void CheckReview()
    {
        CheckMerge();
        CheckNavigate();
        CheckStep();
        CheckWords();
        CheckSuggest();
        w.NameBox.Text = "Smoke Author";
        string? Draft(Block b) => w.Review._drafts.GetValueOrDefault("new:" + b.Id);

        var r = KeyRows((0, "one"), (0, "two"));
        var (one, two) = (r[0].Id, r[1].Id);
        w.Review._drafts["new:" + one] = "mine";
        w.Review.OpenAdd(two);
        w.NewComment.Text = "half typed";
        Check(RowJoin.Try(w, CaretAt(r[1], 0), -1), "join with a comment half typed");
        w.Undo();
        Check(Draft(w._doc.Blocks[0]) == "mine" && Draft(w._doc.Blocks[1]) == "half typed" && w.NewComment.Text == "half typed",
              "undoing a join gives the half-typed comment back to its row");
        w.Redo();
        Check(Draft(w._doc.Blocks[0]) == "mine\nhalf typed", "and redo takes it along again");
        w.Undo();
        w.Review.PostComment();
        Check(w._doc.Comments.Count == 1 && w._doc.Comments[0].BlockId == two, "which then posts to that row");

        r = KeyRows((0, "one"), (0, "two"));
        w.Review.OpenAdd(r[1].Id);
        w.NewComment.Text = "for two";
        var gone = r[1];
        w.FocusRow(gone.Id);
        w.RemoveSelected(false);
        w.Review.PostComment();
        Check(w._doc.Comments.Count == 0 && Draft(gone) == "for two" && w.NewComment.Text == "for two",
              "no comment goes to a deleted row, and the text stays");
    }

    void CheckMerge()
    {
        w.NameBox.Text = "Smoke Author";
        var r = KeyRows((0, "one"), (0, "two"), (0, "three"), (0, "four"), (0, "five"));
        var file = Path.Combine(_dir, "merge.scriber");
        Comment On(Doc d, int row, string text) => new() { BlockId = d.Blocks[row].Id, Author = "Rev", Text = text, CreatedAt = DateTimeOffset.UtcNow, ModifiedAt = DateTimeOffset.UtcNow };
        w._doc.Comments.Add(On(w._doc, 0, "to be deleted"));
        w._doc.Comments.Add(On(w._doc, 2, "goes with its row"));
        w.RenderRows();
        var copy = DocFile.FromJson(DocFile.ToJson(w._doc));
        copy.Comments.Add(On(copy, 1, "on the joined row"));
        DocFile.Save(copy, file);
        Check(DocFile.MergeWarning(w._doc, copy) == null, "a plain review copy merges without a warning");
        Check(DocFile.MergeWarning(Doc.New(), copy)!.Contains("different outline"), "another outline is noticed");

        w.Review.DeleteThread(w._doc.Comments[0]);
        w.FocusRow(r[2].Id);
        w.RemoveSelected(false);
        Check(RowJoin.Try(w, CaretAt(r[1], 0), -1), "join before merging");
        var asked = "";
        w._smokeAsk = t => { asked = t; return MessageBoxResult.No; };
        Check(!w.MergeFile(file).Any && asked.Contains("differs") && w._doc.Comments.Count == 0, "changed row text is asked about, and No merges nothing");
        w._smokeAsk = _ => MessageBoxResult.Yes;
        var merged = w.MergeFile(file);
        Check(merged.Comments == 1 && w._doc.Comments.Single().Text == "on the joined row", "deleted threads stay deleted after a merge");
        Check(w._doc.Comments[0].BlockId == r[0].Id, "a comment on a joined row follows it");
        var back = DocFile.Parse(DocFile.ToJson(w._doc));
        Check(back.Deleted!.Count == 2 && back.Joined![r[1].Id] == r[0].Id, "both records are saved with the file");
        while (w._undo.Count > 0) w.Undo();
        Check(w._doc.Deleted == null && w._doc.Joined == null, "undo takes the records back");
        w._smokeAsk = null;
    }

    /// <summary>The thread cards now in the panel.</summary>
    List<Border> Cards() => w.CommentsList.Children.OfType<Border>().Select(g => (StackPanel)g.Child)
        .Where(g => g.Children.Count > 1).SelectMany(g => ((StackPanel)g.Children[1]).Children.OfType<Border>()).ToList();

    void CheckNavigate()
    {
        var r = KeyRows((0, "top"), (1, "child"), (2, "grandchild"), (0, "other"));
        w._doc.Comments.Add(new Comment { BlockId = r[2].Id, Author = "Rev", Text = "deep", CreatedAt = DateTimeOffset.UtcNow });
        r[0].Collapsed = r[1].Collapsed = true;
        w.RenderRows();
        w.FocusRow(r[3].Id);
        w.Review.ShowAll();
        Cards().Single().RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        Check(!r[0].Collapsed && !r[1].Collapsed && w._active == r[2].Id && w._selected.SetEquals([r[2].Id]) &&
              w._views[r[2].Id].Root.Visibility == Visibility.Visible, "clicking a comment unfolds its parents and goes to the row");
    }

    void CheckStep()
    {
        var r = KeyRows((0, "one"), (0, "two"), (1, "under"), (0, "three"));
        Comment On(int row, string text, bool resolved = false) =>
            new() { BlockId = r[row].Id, Author = "Rev", Text = text, CreatedAt = DateTimeOffset.UtcNow, Resolved = resolved };
        w._doc.Comments.AddRange([On(3, "c"), On(2, "a"), On(2, "b"), On(1, "done", true)]);
        r[1].Collapsed = true;
        w.RenderRows();
        if (w.Review._review) w.Review.ToggleReview();
        w.FocusRow(r[0].Id);
        string At() => Cards().Where(x => ((SolidColorBrush)x.BorderBrush).Color == Theme.Of("Accent").Color).Select(x => ((Comment)x.Tag).Text).SingleOrDefault() ?? "?";
        string Step(int dir)
        {
            w.Review.StepComment(dir);
            return At();
        }
        Check(Step(1) == "a" && w.Review._review && w._active == r[2].Id && !r[1].Collapsed, "F8 opens Review at the next open comment");
        Check(Step(1) == "b" && Step(1) == "c" && w._active == r[3].Id && Step(1) == "a", "then the ones after it, and round again, skipping resolved ones");
        Check(Step(-1) == "c" && Step(-1) == "b", "Shift+F8 goes back");
    }

    /// <summary>Lays the window out, as the screen would.</summary>
    void LayOut()
    {
        var root = (FrameworkElement)w.Content;
        root.Measure(new Size(1300, 760));
        root.Arrange(new Rect(0, 0, 1300, 760));
        root.UpdateLayout();
    }

    void Select(Block b, int from, int to)
    {
        w.FocusRow(b.Id);
        var box = w._views[b.Id].Box;
        box.Selection.Select(PointerAt(box.Document, from), PointerAt(box.Document, to));
    }

    void CheckWords()
    {
        w.NameBox.Text = "Smoke Author";
        var r = KeyRows((0, "plain"), (0, "the quick brown fox"));
        var row = r[1];
        Select(row, 3, 10); // " quick "
        w.Review.OpenAdd(row.Id);
        Check(w.QuoteText.Text == "On “quick”" && w.QuoteLine.Visibility == Visibility.Visible, "the composer names the selected words");
        w.NewComment.Text = "which one?";
        w.Review.PostComment();
        var c = w._doc.Comments.Single();
        Check(c.Quote == "quick" && c.QuoteAt == 4 && w.QuoteLine.Visibility == Visibility.Collapsed, "a comment remembers its words");
        LayOut();
        var mark = w.Marks.Children.OfType<System.Windows.Shapes.Rectangle>().SingleOrDefault();
        var box = w._views[row.Id].Box;
        Check(mark != null && mark.Width is > 20 and < 80 &&
              Math.Abs(Canvas.GetTop(mark) - box.TranslatePoint(new Point(), w.Marks).Y - box.Padding.Top) < 8, "the words are marked in the row");
        Check(w._doc.Blocks[1].Runs.Count == 1 && w._doc.Blocks[1].Runs[0].SameFormat(new TextRun()), "without touching the row's text");
        Check(Export.Text(w._doc).Contains("On “quick”: which one?"), "the export names the words");

        var file = Path.Combine(_dir, "words.scriber");
        Check(w._files.SaveTo(file) && DocFile.Load(file).Comments[0] is { Quote: "quick", QuoteAt: 4 }, "the words are saved");
        w.Review.ShowAll();
        Select(row, 0, 0);
        box = w._views[row.Id].Box;
        box.CaretPosition.InsertTextInRun("So, ");
        LayOut();
        Check(w.Marks.Children.Count == 1, "typing before the words keeps them marked");
        Select(row, 8, 13);
        w._views[row.Id].Box.Selection.Text = "slow";
        w.Review.RenderReview();
        LayOut();
        Check(w.Marks.Children.Count == 0 && Texts(w.CommentsList).Contains("“quick”  (no longer in the row)"), "edited away, it stays a row comment that quotes them");

        Select(r[0], 0, 5);
        w.Review.OpenAdd(r[0].Id);
        w.QuoteDrop.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        w.NewComment.Text = "row";
        w.Review.PostComment();
        Check(w._doc.Comments[^1] is { Quote: null, QuoteAt: null }, "Whole row drops the words");
        w.Review.ShowAll();
    }

    void CheckSuggest()
    {
        w.NameBox.Text = "Smoke Author";
        var r = KeyRows((0, "the quick brown fox"), (0, "second row"));
        r[0].Runs = [new TextRun { Text = "the quick ", Bold = true }, new TextRun { Text = "brown fox" }];
        w.LoadBox(w._views[r[0].Id]);
        Comment Suggest(Block b, int from, int to, string text)
        {
            Select(b, from, to);
            w.Review.OpenAdd(b.Id);
            w.Review.ToggleSuggest();
            w.SuggestBox.Text = text;
            w.Review.PostComment();
            return w._doc.Comments[^1];
        }
        Block Row(int i) => w._doc.Blocks[i];

        var words = Suggest(r[0], 4, 9, "slow");
        Check(words is { Replacement: "slow", Quote: "quick", Before: "the quick brown fox", Text: "", Accepted: null } && Row(0).Text == "the quick brown fox",
              "a suggestion for words leaves the row alone");
        Check(Export.Text(w._doc).Contains("Suggested change (not decided): “quick” → “slow”"), "the export shows it");
        var file = Path.Combine(_dir, "suggest.scriber");
        Check(w._files.SaveTo(file) && DocFile.Load(file).Comments[0] is { Replacement: "slow", Before: "the quick brown fox" }, "a suggestion is saved");
        Check(w._files.OpenPath(file), "and reopens");
        w.Review.ShowAll();
        Check(Texts(w.CommentsList).Contains("Accept") && Texts(w.CommentsList).Contains("Reject"), "the author can accept or reject it");

        words = w._doc.Comments[0];
        w.Review.Accept(words);
        Check(Row(0).Text == "the slow brown fox" && Row(0).Runs[0] is { Text: "the slow ", Bold: true } && words is { Accepted: true, Resolved: true },
              "accepting puts the words in, keeping their look");
        Check(w._views[Row(0).Id].Box.Document.Blocks.FirstBlock is Paragraph p && new TextRange(p.ContentStart, p.ContentEnd).Text == "the slow brown fox",
              "and the row shows them");
        w.Undo();
        Check(Row(0).Text == "the quick brown fox" && w._doc.Comments[0] is { Accepted: null, Resolved: false }, "one undo takes both back");

        var whole = Suggest(Row(1), 0, 0, "a better second row");
        Check(whole is { Quote: null, Before: "second row" }, "with nothing selected it is for the whole row");
        Row(1).Runs = [new TextRun { Text = "edited since" }];
        w.LoadBox(w._views[Row(1).Id]);
        w.Commit();
        w.Review.ShowAll();
        Check(Texts(w.CommentsList).Contains("The row has changed since this was suggested"), "a change to the row is shown");
        var asked = "";
        w._smokeAsk = t => { asked = t; return MessageBoxResult.No; };
        whole = w._doc.Comments[1];
        w.Review.Accept(whole);
        Check(asked.Contains("edited since") && Row(1).Text == "edited since" && whole.Accepted == null, "and never written over without asking");
        w._smokeAsk = _ => MessageBoxResult.Yes;
        w.Review.Accept(whole);
        Check(Row(1).Text == "a better second row" && whole.Accepted == true, "asked and agreed, it goes in");
        w._smokeAsk = null;

        var gone = Suggest(Row(0), 4, 9, "lazy");
        Row(0).Runs = [new TextRun { Text = "all new" }];
        w.LoadBox(w._views[Row(0).Id]);
        w.Commit();
        w.Review.Accept(gone);
        Check(Row(0).Text == "all new" && gone.Accepted == null, "with its words gone, nothing is accepted");
        w.Review.Reject(gone);
        Check(gone is { Accepted: false, Resolved: true }, "it can be rejected");
        w.Review.ToggleResolved(gone);
        Check(gone is { Accepted: null, Resolved: false }, "and taken up again");

        // a reviewer's copy: the new suggestion arrives, undecided even if they accepted it there
        var copy = DocFile.FromJson(DocFile.ToJson(w._doc));
        var theirs = new Comment
        {
            BlockId = Row(1).Id, Author = "Rev", Replacement = "merged in", Before = Row(1).Text, Accepted = true, Resolved = true,
            CreatedAt = DateTimeOffset.UtcNow, ModifiedAt = DateTimeOffset.UtcNow,
        };
        copy.Comments.Add(theirs);
        DocFile.Merge(w._doc, copy);
        w.Commit();
        Check(w._doc.Comments[^1] is { Replacement: "merged in", Accepted: null, Resolved: false }, "suggestions come through a merge");
        w.Review.Accept(w._doc.Comments[^1]);
        Check(Row(1).Text == "merged in", "and can be accepted");
        w.Review.ShowAll();
    }
}
