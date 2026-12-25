namespace Scriber;

/// <summary>Self-check: comments, the review panel and merge.</summary>
sealed partial class SelfTest
{
    void CheckReview()
    {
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
}
