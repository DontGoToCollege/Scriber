using System.Windows;
using System.Windows.Documents;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Self-check: row structure (add, split, indent, delete, move).</summary>
sealed partial class SelfTest
{
    /// <summary>A fresh document from "level text" pairs written as dots and a name: "a", ".b" (one deeper), "..c".</summary>
    void LoadRows(params string[] rows)
    {
        var d = Doc.New();
        d.Blocks = rows.Select(r => new Block { Level = r.Length - r.TrimStart('.').Length, Runs = { new TextRun { Text = r.TrimStart('.') } } }).ToList();
        foreach (var b in d.Blocks) b.Runs.RemoveAll(x => x.Text.Length == 0);
        w.LoadDocument(d, null, null);
    }

    string Rows() => string.Join(" ", w._doc.Blocks.Select(b => new string('.', b.Level) + b.Text));
    Block Row(string text) => w._doc.Blocks.First(b => b.Text == text);
    RowView View(string text) => w._views[Row(text).Id];

    void Select(params string[] texts)
    {
        w._selected.Clear();
        foreach (var t in texts) w._selected.Add(Row(t).Id);
        w._active = Row(texts[0]).Id;
    }

    void EnterAt(string text, int offset)
    {
        var v = View(text);
        v.Box.CaretPosition = PointerAt(v.Box.Document, offset);
        w.SplitRow(v);
    }

    /// <summary>Rows a fold hides must never be what the next key acts on, or be left behind by a change.</summary>
    void CheckFolded()
    {
        bool Only(string text) => w._active == Row(text).Id && w._selected.SetEquals(new[] { Row(text).Id });
        void Fold(string text) => View(text).Fold.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

        LoadRows("Top", ".Kid", ".Kid2", "");
        Fold("Top");
        w.FocusRow(Row("").Id);
        w.RemoveSelected(true); // Backspace on the empty row
        Check(Rows() == "Top .Kid .Kid2" && Only("Top"), "Backspace after a folded branch goes to the row that shows, not a hidden one");

        LoadRows("Top", ".Kid", "Next");
        w.FocusRow(Row("Kid").Id);
        Fold("Top");
        Check(Only("Top"), "folding over the caret's row moves to the folded row");

        LoadRows("Shut", ".Hidden", "Mover"); // the first row can't move, the second tucks into it
        Row("Shut").Collapsed = true;
        w.RenderRows();
        Select("Shut", "Mover");
        w.ChangeIndent(1);
        Check(Rows() == "Shut .Hidden .Mover" && !Row("Shut").Collapsed, "Tab never tucks a selected row out of sight");
        LoadRows("Shut", ".Hidden", "Q", ".X", "Z");
        Row("Shut").Collapsed = true;
        w.RenderRows();
        Select("Shut", "X");
        w.MoveSelected(4, false);
        Check(Rows() == "Q Shut .Hidden .X Z" && !Row("Shut").Collapsed, "nor does a drop");

        LoadRows("A", "B", ".b", "C", "D");
        Select("B");
        w._anchor = 1; // as taking the handle does
        w.MoveSelected(4, true);
        w.ExtendRows(1);
        Check(w._selected.SetEquals(new[] { Row("B").Id, Row("b").Id }), "Shift+Down after a drag selects from the dragged row");

        LoadRows("A", ".B", "..C", "...D");
        Select("A", "C");
        w.RemoveSelected(true);
        Check(Rows() == "B .D", "removing a row and its grandchild leaves no gap in levels");

        // pasting several rows at the end of a row that has rows under it
        void PasteAt(string text, int offset)
        {
            var v = View(text);
            v.Box.CaretPosition = PointerAt(v.Box.Document, offset);
            w.PasteRows(v, Html.FromPlain("x\ny"), false);
        }
        LoadRows("Top", ".Kid", "Next");
        PasteAt("Top", 3);
        Check(Rows() == "Top .x .y .Kid Next", "pasted rows become an open row's first children");
        LoadRows("Top", ".Kid", "Next");
        Fold("Top");
        PasteAt("Top", 3);
        Check(Rows() == "Top .Kid x y Next" && Row("Top").Collapsed && w._active == Row("y").Id,
              "and go after a folded row's branch");
    }

    void CheckRows()
    {
        // the text box's own list, alignment and indent commands would make things Scriber can't read back
        LoadRows("Keep my text");
        var box = View("Keep my text").Box;
        box.SelectAll();
        foreach (var c in new[] { EditingCommands.ToggleBullets, EditingCommands.ToggleNumbering, EditingCommands.AlignCenter,
                     EditingCommands.IncreaseIndentation, EditingCommands.ToggleSubscript })
            if (c.CanExecute(null, box)) c.Execute(null, box); // what a key press does
        Check(Rows() == "Keep my text" && box.Document.Blocks.FirstBlock is Paragraph && EditingCommands.ToggleBold.CanExecute(null, box),
              "the box's list and layout shortcuts are off, Bold still on");

        CheckFolded();

        // Enter
        LoadRows("Top", ".Kid");
        var top = Row("Top");
        w._doc.Comments.Add(new Comment { BlockId = top.Id, Text = "note" });
        EnterAt("Top", 0);
        Check(Rows() == " Top .Kid" && w._doc.Blocks[1].Id == top.Id && w._doc.Comments[0].BlockId == top.Id && w._active == top.Id,
              "Enter at the start puts an empty row above; the text keeps its comments and children");
        LoadRows("Top", ".Kid", "Next");
        Row("Top").Collapsed = true;
        w.RenderRows();
        EnterAt("Top", 3);
        Check(Rows() == "Top .Kid  Next" && Row("Top").Collapsed, "Enter at the end of a folded row goes after its branch");
        LoadRows("TopTail", ".Kid");
        Row("TopTail").Collapsed = true;
        w.RenderRows();
        EnterAt("TopTail", 3);
        Check(Rows() == "Top .Kid Tail", "Enter in the middle of a folded row does too");
        LoadRows("Top", ".Kid");
        EnterAt("Top", 3);
        Check(Rows() == "Top . .Kid", "Enter on an open row with children makes a first child");
        LoadRows("Top", ".Kid", "Next");
        w.AddRow(Row("Top"), 0);
        Check(Rows() == "Top .Kid  Next", "Add doesn't take the children");
        LoadRows("Top", ".A", "..Deep", ".B", "Next");
        w.AddRow(Row("A"), 0);
        Check(Rows() == "Top .A ..Deep .B  Next", "Alt+Enter doesn't take rows under it");

        // Tab moves whole branches
        LoadRows("First", "Parent", ".Child", "..Grand", "Last");
        Select("Parent", "Child");
        w.ChangeIndent(1);
        Check(Rows() == "First .Parent ..Child ...Grand Last", "Tab keeps the shape of a branch");
        w.ChangeIndent(-1);
        Check(Rows() == "First Parent .Child ..Grand Last", "Shift+Tab does too");
        LoadRows("Shut", ".Hidden", "Mover");
        Row("Shut").Collapsed = true;
        w.RenderRows();
        Select("Mover");
        w.ChangeIndent(1);
        Check(Rows() == "Shut .Hidden .Mover" && !Row("Shut").Collapsed, "indenting into a folded row opens it");

        // dropping
        LoadRows("A", ".B", "..C", "...Sub");
        Select("C");
        w.MoveSelected(0, false);
        Check(Rows() == "C .Sub A .B", "a deep row dropped at the top starts at the edge");
        LoadRows("A", ".B", "C", "D");
        Select("D");
        w.MoveSelected(0, true);
        Check(Rows() == "A .D .B C", "dropped above a child, a row joins it and takes nothing over");
        Select("D");
        w.MoveSelected(1, false, 5);
        Check(Rows() == "A .D .B C", "no deeper than one under the row above");
        Select("B");
        w.MoveSelected(2, false, 1);
        Check(Rows() == "A .D ..B C", "dragging sideways sets the level");
        Select("B");
        w.MoveSelected(2, false, -5);
        Check(Rows() == "A .D B C", "and back out to the edge");
        Select("A");
        w.MoveSelected(1, true);
        Check(Rows() == "A .D B C", "a drop onto the row's own child does nothing");
        LoadRows("Shut", ".Hidden", "Next", "Mover");
        Row("Shut").Collapsed = true;
        w.RenderRows();
        Select("Mover");
        w.MoveSelected(0, true, 3);
        Check(Rows() == "Shut .Hidden Mover Next", "a drop after a folded row stays out of it");

        // Alt+Up/Down
        LoadRows("A", ".a1", "B", ".b1", "C");
        Select("B");
        w.MoveAmongSiblings(-1);
        Check(Rows() == "B .b1 A .a1 C", "Alt+Up moves a branch above its neighbour");
        w.MoveAmongSiblings(-1);
        Check(Rows() == "B .b1 A .a1 C", "the first one stays put");
        Select("B", "A");
        w.MoveAmongSiblings(1);
        Check(Rows() == "C B .b1 A .a1", "Alt+Down moves a selection");
        Select("b1");
        w.MoveAmongSiblings(1);
        Check(Rows() == "C B .b1 A .a1", "a row doesn't leave its parent");

        // deleting rows with comments
        LoadRows("A", ".Kid", "B");
        w._doc.Comments.Add(new Comment { BlockId = Row("A").Id, Text = "one" });
        w._doc.Comments.Add(new Comment { BlockId = Row("Kid").Id, Text = "two" });
        Select("A");
        w.CopyRows(true);
        Check(w.PasteNote.Visibility != Visibility.Visible, "a cut says nothing about comments");
        w.Undo();
        Select("A");
        w.PasteOver(new DataObject(DataFormats.UnicodeText, "x"), true);
        Check(w.PasteNote.Visibility == Visibility.Visible && w.PasteNoteText.Text.Contains("2 comments"), "pasting over rows says their comments went");
        w.Undo();
        Select("A");
        w.RemoveSelected(false);
        Check(w.PasteNote.Visibility == Visibility.Visible && w.PasteNoteText.Text == "2 comments deleted with their rows" && w._doc.Comments.Count == 0,
              "deleting says how many comments went");
        w.PasteUndo.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check(Rows() == "A .Kid B" && w._doc.Comments.Count == 2, "and Undo brings them back");
    }
}
