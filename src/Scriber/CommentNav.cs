using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Scriber;

/// <summary>Going from a comment to its row, and from one open comment to the next (F8).</summary>
sealed partial class ReviewPanel
{
    string? _current;                                    // the comment last gone to, outlined in the panel
    readonly Dictionary<string, Border> _cards = new(); // the thread cards now in the panel, by comment

    void OutlineCurrent()
    {
        foreach (var (id, card) in _cards) card.BorderBrush = Theme.Of(id == _current ? "Accent" : "Border");
    }

    /// <summary>The next (dir 1) or previous (dir -1) open comment, in row order from where the caret is, round and round.</summary>
    internal void StepComment(int dir)
    {
        var open = w._doc.Comments.Where(c => !c.Resolved && w.Index(c.BlockId) >= 0)
            .OrderBy(c => w.Index(c.BlockId)).ThenBy(c => c.CreatedAt).ToList();
        if (open.Count == 0)
        {
            w.Toast("No open comments");
            return;
        }
        int at = open.FindIndex(c => c.Id == _current && c.BlockId == w._active), row = w.Index(w._active);
        int next = at >= 0 ? (at + dir + open.Count) % open.Count
            : dir > 0 ? open.FindIndex(c => w.Index(c.BlockId) >= row) : open.FindLastIndex(c => w.Index(c.BlockId) <= row);
        var to = open[next >= 0 ? next : dir > 0 ? 0 : open.Count - 1];

        _current = to.Id;
        _review = true;
        if (_filter == "resolved") _filter = "open";
        if (_scope != to.BlockId) _scope = null;
        _addMode = null; // a half-typed comment stays with its row
        _session.Clear();
        _closedRows.Remove(to.BlockId);
        _closedThreads.Remove(to.Id);
        RenderReview(); // first: the panel showing changes where the rows are
        Jump(to);
        w.CommentsList.UpdateLayout();
        _cards.GetValueOrDefault(to.Id)?.BringIntoView();
    }

    /// <summary>Goes to a comment's row: unfolds what hides it, selects it and puts the caret there.</summary>
    internal void Jump(Comment c)
    {
        int i = w.Index(c.BlockId);
        if (i < 0)
        {
            w.Toast("That row was deleted");
            return;
        }
        if (OutlineTree.Reveal(w._doc.Blocks, i))
        {
            w.Touch();
            w.RenderRows();
        }
        w.FocusRow(c.BlockId, MainWindow.Caret.Keep);
        _current = c.Id;
        OutlineCurrent();
    }

    /// <summary>A click anywhere on a thread's card, but not on its buttons or text boxes, goes to the row.</summary>
    void JumpOnClick(Border card, Comment c)
    {
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, e) =>
        {
            for (var d = e.OriginalSource as DependencyObject; d != null && d != card;
                 d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is ButtonBase or TextBoxBase) return;
            Jump(c);
        };
    }
}
