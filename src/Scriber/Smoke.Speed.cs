namespace Scriber;

/// <summary>Self-check: drawing rows, undo and speed. Counts row views and text boxes made, never clock time.</summary>
sealed partial class SelfTest
{
    /// <summary>Lays the window content out as it would be on screen, without showing it.</summary>
    void Layout()
    {
        var root = (System.Windows.FrameworkElement)w.Content;
        root.Measure(new System.Windows.Size(1300, 760));
        root.Arrange(new System.Windows.Rect(0, 0, 1300, 760));
        root.UpdateLayout();
    }

    void CheckSpeed()
    {
        var d = Doc.New();
        for (int i = 1; i < 300; i++) d.Blocks.Add(new Block { Level = i % 5 == 0 ? 0 : 1, Runs = { new TextRun { Text = "Row " + i } } });
        d.ShowNumbers = true;
        w.LoadDocument(d, null, null);
        Layout();

        int made = w._viewsCreated;
        var b = w._doc.Blocks[2];
        w.AddRow(b, b.Level);
        w.Undo();
        w.Redo();
        Layout();
        var far = w._views[w._doc.Blocks[^1].Id];
        Check(w._views[w._doc.Blocks[3].Id].Num.Text == "4" && far.Num.Text != "301" && far.Number == "301", "only rows in view are renumbered");
        w.Undo();
        Check(w._viewsCreated == made + 2, "add, undo and redo make views only for the rows that come back"); // the added row, twice

        w.OutlineScroll.ScrollToEnd();
        Layout();
        Check(far.Num.Text == "300", "rows get their number when scrolled into view");

        // undo goes to what changed: caret after the restored text, scrolled into view
        var changed = w._doc.Blocks[^10];
        w.FocusRow(changed.Id);
        w.Mark();
        changed.Runs = new() { new TextRun { Text = "Row X changed" } };
        w.LoadBox(w._views[changed.Id]);
        w.Commit();
        w.FocusRow(w._doc.Blocks[0].Id);
        w.OutlineScroll.ScrollToTop();
        Layout();
        w.Undo();
        Layout();
        var at = w._views[changed.Id];
        Check(w._active == changed.Id && RowText.CharOffset(at.Box.Document, at.Box.CaretPosition) == w._doc.Blocks[w.Index(changed.Id)].Text.Length &&
              w.OutlineScroll.VerticalOffset > 1000, "undo puts the caret on what changed and scrolls to it");
        w.Redo();
        Check(w._active == changed.Id, "redo goes there too");
        w.OutlineScroll.ScrollToTop();

        // folding is not an undo step, and undoing something else leaves rows as they are folded
        w.LineType("bullet");
        var parent = w._doc.Blocks.First(x => x.Level == 0 && OutlineTree.HasKids(w._doc.Blocks, w.Index(x.Id)));
        w._views[parent.Id].Fold.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check(parent.Collapsed, "fold");
        w.Undo();
        var same = w._doc.Blocks[w.Index(parent.Id)];
        Check(same.Collapsed && w._doc.Blocks.All(x => x.Type != "bullet"), "undo takes back the change before the fold, and the row stays folded");

        // undo keeps only what changed, and still brings back exactly what was there
        // (folding aside: going to a change inside a folded branch unfolds it)
        string Now() => DocFile.ToJson(w._doc).Replace("\"collapsed\":true", "\"collapsed\":false");
        var states = new List<string> { Now() };
        void Step(Action change)
        {
            w.Mark();
            change();
            w.Commit();
            w.RenderRows();
            states.Add(Now());
        }
        Step(() => w._doc.Blocks[5].Runs = new() { new TextRun { Text = "typed", Bold = true } });
        Check(w._undo[^1] is { Rows: { Old.Length: 1, New.Length: 1 }, Comments: null, OldHead: null }, "a change to one row keeps one row");
        Step(() => w._doc.Comments.Add(new Comment { BlockId = w._doc.Blocks[7].Id, Author = "A", Text = "note", CreatedAt = DateTimeOffset.UtcNow }));
        Step(() => // a row moving from near the top to the end
        {
            var moved = w._doc.Blocks[1];
            w._doc.Blocks.RemoveAt(1);
            w._doc.Blocks.Add(moved);
        });
        states.RemoveRange(0, states.Count - 1);
        Step(() => w._doc.Title = "New title");
        Step(() => w._doc.Blocks.RemoveRange(2, 40));
        Step(() => w._doc.Comments.Clear());
        Step(() => w._doc.Blocks.Insert(0, new Block { Runs = { new TextRun { Text = "new top" } } }));
        bool exact = true;
        for (int k = states.Count - 2; k >= 0; k--)
        {
            w.Undo();
            exact &= Now() == states[k];
        }
        Check(exact, "undo goes back through every step exactly");
        for (int k = 1; k < states.Count; k++)
        {
            w.Redo();
            exact &= Now() == states[k];
        }
        Check(exact, "redo goes forward through every step exactly");

        // only rows in view (or asked for) have a real text box; the stand-in of the others lays out the same
        var t = Doc.New();
        for (int i = 1; i < 60; i++) t.Blocks.Add(new Block { Runs = { new TextRun { Text = "Row " + i } } });
        var words = string.Join(" ", Enumerable.Repeat("words that have to wrap onto another line", 9));
        t.Blocks.Add(new Block { Level = 1, Type = "bullet", Runs = { new TextRun { Text = words } } });
        t.Blocks.Add(new Block { RowStyle = new() { ["font-size"] = "32px", ["font-family"] = "Georgia" }, Runs = { new TextRun { Text = words } } });
        t.Blocks.Add(new Block { RowStyle = new() { ["font-size"] = "28px" } });
        t.Blocks.Add(new Block { Runs = { new TextRun { Text = "two\nlines " }, new TextRun { Text = "bigger", Size = 24, Bold = true, Underline = true } } });
        t.Blocks.Add(new Block { Runs = { new TextRun { Text = words, Font = "Consolas" } } });
        w.LoadDocument(t, null, null);
        Layout();
        int Boxes() => w._views.Values.Count(x => x.MadeBox != null);
        var last = w._views.Count;
        Check(Boxes() is > 5 and < 40, $"only rows in view get a text box ({Boxes()} of {last})");
        var tail = w._doc.Blocks.Skip(60).Select(x => w._views[x.Id]).ToList();
        Check(tail.All(x => x.MadeBox == null), "rows far below have none");
        System.Windows.Point At(System.Windows.Documents.TextPointer p, System.Windows.UIElement in_) =>
            in_.TranslatePoint(p.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward).TopLeft, w.Rows);
        var plain = tail.Select(x =>
        {
            var text = (System.Windows.Controls.TextBlock)x.Slot.Child;
            var first = text.ContentStart.GetNextInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
            return (x.Root.ActualHeight, At: At(first, text) - x.Root.TranslatePoint(new(), w.Rows));
        }).ToList();
        w.OutlineScroll.ScrollToEnd();
        Layout();
        Check(tail.All(x => x.MadeBox != null), "scrolling to a row gives it its box");
        bool alike = true;
        for (int k = 0; k < tail.Count; k++)
        {
            var x = tail[k];
            var now = At(RowText.PointerAt(x.Box.Document, 0), x.Box) - x.Root.TranslatePoint(new(), w.Rows);
            alike &= Math.Abs(plain[k].ActualHeight - x.Root.ActualHeight) < 0.5 && (plain[k].At - now).Length < 0.5;
        }
        Check(alike, "a row looks the same before and after it gets its text box");
        w.OutlineScroll.ScrollToTop();
    }
}
