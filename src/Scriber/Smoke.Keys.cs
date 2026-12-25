using System.Windows.Documents;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Self-check: keyboard handling, the cursor and row selection.</summary>
sealed partial class SelfTest
{
    void CheckKeys()
    {
        CheckJoin();
        CheckArrows();
        CheckMessages();
        CheckEscape();
    }

    void CheckEscape()
    {
        var r = KeyRows((0, "one"), (0, "two"));
        if (w.Review._review) w.Review.ToggleReview();
        w.NameBox.Text = "Smoke Author";
        w.FocusRow(r[0].Id);
        w.ExtendRows(1);
        w.Find.ShowFind();
        w.Escape(true);
        Check(w.FindBar.Visibility != System.Windows.Visibility.Visible && !w.Review._review, "Esc closes the find bar first");
        w.SelectRange(0, 1);
        w.Escape(true);
        Check(w._selected.Count == 1 && !w.Review._review, "then drops a selection of several rows");
        w.Escape(true);
        Check(w.Review._review, "then shows Review");
        w.Review.OpenAdd(r[0].Id);
        w.NewComment.Text = "not sent yet";
        w.Escape(true);
        Check(!w.Review._review, "and hides it");
        w.Escape(true);
        Check(w.Review._review && w.NewComment.Text == "not sent yet", "a half-typed comment survives Esc");
        w.Escape(true);
    }

    void CheckMessages()
    {
        var r = KeyRows((0, "one"), (0, "two"));
        w.FocusRow(r[0].Id);
        w.ToastBorder.Visibility = System.Windows.Visibility.Collapsed;
        w.Format.Exec("bold");
        w.Format.ApplyColor("#000000", false);
        w.DuplicateRows();
        Check(w.ToastBorder.Visibility == System.Windows.Visibility.Collapsed, "no message for what is already on screen");
        w.CopyRows(false);
        Check(w.ToastBorder.Visibility == System.Windows.Visibility.Visible, "copying still says how many");
    }

    void CheckArrows()
    {
        var r = KeyRows((0, "a long first row of text"), (0, "ab"), (1, "another long row of text"), (2, "hidden"), (0, "last"));
        r[2].Collapsed = true;
        w.RenderRows();
        var root = (System.Windows.FrameworkElement)w.Content;
        root.Measure(new System.Windows.Size(1300, 760));
        root.Arrange(new System.Windows.Rect(0, 0, 1300, 760));
        root.UpdateLayout();
        RowView At(Block b) => w._views[b.Id];
        bool Press(Block b, System.Windows.Input.Key key) => w.Mover.Move(At(b), key);
        double X(Block b) => At(b).Box.TranslatePoint(At(b).Box.CaretPosition.GetCharacterRect(LogicalDirection.Forward).TopLeft, w.Rows).X;

        CaretAt(r[0], 18);
        double start = X(r[0]);
        w.Mover.Forget();
        Check(Press(r[0], System.Windows.Input.Key.Down) && w._active == r[1].Id && CaretOf(r[1]) == 2, "Down into a short row");
        Check(Press(r[1], System.Windows.Input.Key.Down) && w._active == r[2].Id && Math.Abs(X(r[2]) - start) < 12,
              $"Down keeps the column through a short row ({start:0} -> {X(r[2]):0})");
        Check(Press(r[2], System.Windows.Input.Key.Up) && Press(r[1], System.Windows.Input.Key.Up) && w._active == r[0].Id && CaretOf(r[0]) == 18,
              $"Up comes back to the same place (offset {CaretOf(r[0])})");
        CaretAt(r[1], 0);
        Check(Press(r[1], System.Windows.Input.Key.Left) && w._active == r[0].Id && CaretOf(r[0]) == r[0].Text.Length,
              "Left at a row's start goes to the end of the one above");
        Check(Press(r[0], System.Windows.Input.Key.Right) && w._active == r[1].Id && CaretOf(r[1]) == 0, "Right at a row's end goes to the next");
        CaretAt(r[1], 1);
        Check(!Press(r[1], System.Windows.Input.Key.Left) && !Press(r[1], System.Windows.Input.Key.Right), "Left and Right inside a row stay the box's");
        CaretAt(r[2], r[2].Text.Length);
        Check(Press(r[2], System.Windows.Input.Key.Right) && w._active == r[4].Id, "folded rows are stepped over");

        r = KeyRows((0, "one two three\nx\nfour five six"));
        root.UpdateLayout();
        CaretAt(r[0], 10);
        w.Mover.Forget();
        start = X(r[0]);
        Check(Press(r[0], System.Windows.Input.Key.Down) && CaretOf(r[0]) == 15 && Press(r[0], System.Windows.Input.Key.Down) &&
              Math.Abs(X(r[0]) - start) < 12, $"Down keeps the column between a row's own lines ({start:0} -> {X(r[0]):0})");
    }

    /// <summary>Loads a document of rows written as (level, text) and returns them.</summary>
    List<Block> KeyRows(params (int level, string text)[] rows)
    {
        var doc = new Doc();
        foreach (var (level, text) in rows)
            doc.Blocks.Add(new Block { Level = level, Runs = text.Length > 0 ? new() { new TextRun { Text = text } } : new() });
        w.LoadDocument(doc, null, null);
        return w._doc.Blocks;
    }

    RowView CaretAt(Block b, int offset)
    {
        var v = w._views[b.Id];
        w.FocusRow(b.Id);
        v.Box.CaretPosition = PointerAt(v.Box.Document, offset);
        return v;
    }

    int CaretOf(Block b) => CharOffset(w._views[b.Id].Box.Document, w._views[b.Id].Box.CaretPosition);

    /// <summary>What the row's text box shows.</summary>
    string BoxText(Block b)
    {
        var doc = w._views[b.Id].Box.Document;
        return new TextRange(doc.ContentStart, doc.ContentEnd).Text.TrimEnd('\r', '\n');
    }

    string Outline() =>string.Join(",", w._doc.Blocks.Select(b => $"{b.Text}/{b.Level}"));

    void CheckJoin()
    {
        var r = KeyRows((0, "one"), (0, "two"), (1, "kid"));
        var (one, two) = (r[0], r[1]);
        two.RowStyle = new() { ["font-weight"] = "700" };
        w.LoadBox(w._views[two.Id]);
        w._doc.Comments.Add(new Comment { BlockId = two.Id, Text = "on two" });
        w.Review._drafts["new:" + two.Id] = "half typed";
        Check(!RowJoin.Try(w, CaretAt(two, 1), -1) && !RowJoin.Try(w, CaretAt(two, 1), 1), "no join from the middle of a row");
        Check(RowJoin.Try(w, CaretAt(two, 0), -1) && Outline() == "onetwo/0,kid/1", "Backspace at the start joins the row above");
        var joined = w._doc.Blocks[0];
        Check(CaretOf(joined) == 3, "the caret lands at the seam");
        Check(joined.Runs.Count == 2 && joined.Runs[0].Bold == null && joined.Runs[1].Bold == true, "a bold row stays bold after joining");
        Check(w._doc.Comments[0].BlockId == one.Id && w.Review._drafts.GetValueOrDefault("new:" + one.Id) == "half typed",
              "comments and the draft move to the surviving row");
        w.Undo();
        Check(Outline() == "one/0,two/0,kid/1" && w._doc.Comments.Count == 1 && w._doc.Comments[0].BlockId == two.Id &&
              BoxText(w._doc.Blocks[0]) == "one" && BoxText(w._doc.Blocks[1]) == "two", "one undo takes the join back");
        w.Redo();
        Check(Outline() == "onetwo/0,kid/1" && w._doc.Comments.Count == 1 && w._doc.Comments[0].BlockId == one.Id &&
              BoxText(w._doc.Blocks[0]) == "onetwo", "redo joins them again, comment and all");

        // a row far down a long outline has no text box until something asks for one
        var many = KeyRows(Enumerable.Range(0, 60).Select(i => (0, "row " + i)).ToArray());
        var (above, below) = (many[40], many[41]);
        Check(w._views[above.Id].MadeBox == null && RowJoin.Try(w, CaretAt(below, 0), -1) && BoxText(above) == "row 40row 41" &&
              CaretOf(above) == 6, "joining onto a row that had no text box yet");

        r = KeyRows((0, "a"), (1, "hidden"), (0, "b"), (1, "kid"), (2, "deeper"));
        r[0].Collapsed = true;
        w.RenderRows();
        Check(RowJoin.Try(w, CaretAt(r[0], 1), 1) && Outline() == "ab/0,hidden/1,kid/1,deeper/2" && !w._doc.Blocks[0].Collapsed,
              "Delete at the end joins the next visible row and shows its children");
        r = KeyRows((0, "top"), (1, "b"), (2, "kid"), (3, "deeper"));
        Check(RowJoin.Try(w, CaretAt(r[1], 0), -1) && Outline() == "topb/0,kid/1,deeper/2", "children move up a level when their parent goes");
        r = KeyRows((0, ""), (0, "kept"));
        r[1].RowStyle = new() { ["font-size"] = "24px" };
        w.LoadBox(w._views[r[1].Id]);
        Check(RowJoin.Try(w, CaretAt(r[1], 0), -1) && Outline() == "kept/0" && RowFmt.Of(w._doc.Blocks[0]).Size == 24 &&
              w._doc.Blocks[0].Runs[0].Size == null, "joining onto an empty row keeps the text's look");
        r = KeyRows((0, "only"), (0, ""));
        Check(!RowJoin.Try(w, CaretAt(r[0], 0), -1) && !RowJoin.Try(w, CaretAt(r[1], 0), -1), "nothing above the first row; empty rows as before");
    }
}
