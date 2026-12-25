using System.Windows;
using System.Windows.Documents;
using static Scriber.RowText;

namespace Scriber;

/// <summary>A place the searched text was found: in a row's text, or in a comment thread on the row.</summary>
readonly record struct FindHit(int Row, int At, bool InComment = false);

/// <summary>Find and replace (Ctrl+F, Ctrl+H): the find bar, matches and stepping through them.</summary>
sealed class Finder(MainWindow w)
{
    internal readonly List<FindHit> _matches = new();
    int _match = -1;
    internal readonly MatchMarks Marks = new(w);

    public void Wire()
    {
        w.FindBox.TextChanged += (_, _) => UpdateFind();
        w.FindNext.Click += (_, _) => StepFind(1);
        w.FindPrev.Click += (_, _) => StepFind(-1);
        w.FindClose.Click += (_, _) => CloseFind();
        w.ReplaceOneButton.Click += (_, _) => ReplaceOne();
        w.ReplaceAllButton.Click += (_, _) => ReplaceAll();
        Marks.Wire();
    }

    public void ShowFind()
    {
        w.FindBar.Visibility = Visibility.Visible;
        if (w.Format.HasTextSelection(out var v) && v.Box.Selection.Text is { Length: > 0 and < 80 } t && !t.Contains('\n')) w.FindBox.Text = t;
        if (!w._smoke)
        {
            w.FindBox.Focus();
            w.FindBox.SelectAll();
        }
        UpdateFind();
    }

    public void ShowReplace()
    {
        w.ReplaceLine.Visibility = Visibility.Visible;
        ShowFind();
    }

    /// <summary>F3 and Shift+F3: the next or previous match, without leaving the row.</summary>
    public void Again(int d)
    {
        if (w.FindBox.Text.Length == 0) ShowFind();
        else
        {
            w.FindBar.Visibility = Visibility.Visible;
            StepFind(d);
        }
    }

    /// <summary>Where the text is in a string, ignoring case, without overlaps.</summary>
    internal static IEnumerable<int> Places(string text, string q)
    {
        if (q.Length == 0) yield break;
        for (int k = text.IndexOf(q, StringComparison.OrdinalIgnoreCase); k >= 0; k = text.IndexOf(q, k + q.Length, StringComparison.OrdinalIgnoreCase))
            yield return k;
    }

    void CollectMatches()
    {
        _matches.Clear();
        var q = w.FindBox.Text;
        if (q.Length == 0) return;
        var threads = w._doc.Comments.OrderBy(c => c.CreatedAt).ToLookup(c => c.BlockId);
        for (int i = 0; i < w._doc.Blocks.Count; i++)
        {
            foreach (var k in Places(w._doc.Blocks[i].Text, q)) _matches.Add(new(i, k));
            // one match for each comment or reply that has it
            int n = 0;
            foreach (var m in threads[w._doc.Blocks[i].Id].SelectMany(c => c.Replies.Prepend<Message>(c)))
                if (m.Text.Contains(q, StringComparison.OrdinalIgnoreCase) || (m as Comment)?.Replacement?.Contains(q, StringComparison.OrdinalIgnoreCase) == true)
                    _matches.Add(new(i, n++, true));
        }
    }

    public void UpdateFind()
    {
        CollectMatches();
        int from = Math.Max(0, w.Index(w._active));
        _match = _matches.FindIndex(m => m.Row >= from);
        if (_match < 0 && _matches.Count > 0) _match = 0;
        ShowMatch();
    }

    public void StepFind(int d)
    {
        var cur = _match >= 0 && _match < _matches.Count ? _matches[_match] : new FindHit(Math.Max(0, w.Index(w._active)), -1);
        CollectMatches(); // the text may have changed since
        if (_matches.Count == 0)
        {
            ShowMatch();
            return;
        }
        static (int, bool, int) Key(FindHit m) => (m.Row, m.InComment, m.At);
        _match = d > 0 ? _matches.FindIndex(m => Key(m).CompareTo(Key(cur)) > 0) : _matches.FindLastIndex(m => Key(m).CompareTo(Key(cur)) < 0);
        if (_match < 0) _match = d > 0 ? 0 : _matches.Count - 1;
        ShowMatch();
    }

    void ShowMatch()
    {
        bool found = _match >= 0 && _match < _matches.Count;
        w.FindCount.Text = _matches.Count == 0 ? (w.FindBox.Text.Length > 0 ? "No matches" : "")
            : $"{_match + 1} of {_matches.Count}" + (found && _matches[_match].InComment ? ", in a comment" : "");
        w.Page.InvalidateArrange(); // the marks follow the next layout
        if (!found) return;
        var (row, at, inComment) = _matches[_match];
        w.Branch.Include(row);
        if (OutlineTree.Reveal(w._doc.Blocks, row))
        {
            w.Touch();
            w.RenderRows();
        }
        var b = w._doc.Blocks[row];
        var v = w._views[b.Id];
        w._active = b.Id;
        w._selected.Clear();
        w._selected.Add(b.Id);
        w._anchor = row;
        if (inComment) w.Review.OpenScope(b.Id, "all");
        else v.Box.Selection.Select(PointerAt(v.Box.Document, at), PointerAt(v.Box.Document, at + w.FindBox.Text.Length));
        w.UpdateSelectionVisuals();
        v.Root.BringIntoView();
    }

    /// <summary>New text in place of a stretch of a row, looking like the first character it replaces.</summary>
    internal static List<TextRun> Swap(List<TextRun> runs, int at, int length, string with)
    {
        var (head, tail) = TextRun.Split(runs, at + length);
        var (before, picked) = TextRun.Split(head, at);
        return TextRun.Merge(before.Append(picked[0].With(with)).Concat(tail));
    }

    /// <summary>Replaces the match that is shown and goes to the next. Comments are left as they were written.</summary>
    public void ReplaceOne()
    {
        var q = w.FindBox.Text;
        if (_match < 0 || _match >= _matches.Count || _matches[_match] is var m && (m.InComment || m.Row >= w._doc.Blocks.Count ||
                !Places(w._doc.Blocks[m.Row].Text, q).Contains(m.At)))
        {
            StepFind(1);
            return;
        }
        var b = w._doc.Blocks[m.Row];
        w.Mark();
        b.Runs = Swap(b.Runs, m.At, q.Length, w.ReplaceBox.Text);
        if (w._views.TryGetValue(b.Id, out var v)) w.LoadBox(v);
        w.Commit();
        // on from the end of the new text, so a replacement that holds the searched word isn't found again
        _matches[_match] = new(m.Row, m.At + w.ReplaceBox.Text.Length - 1);
        StepFind(1);
    }

    /// <summary>Every match in the rows, as one undo step.</summary>
    public void ReplaceAll()
    {
        var q = w.FindBox.Text;
        if (q.Length == 0) return;
        int count = 0;
        w.Mark();
        foreach (var b in w._doc.Blocks)
        {
            var places = Places(b.Text, q).ToList();
            if (places.Count == 0) continue;
            count += places.Count;
            for (int i = places.Count - 1; i >= 0; i--) b.Runs = Swap(b.Runs, places[i], q.Length, w.ReplaceBox.Text);
            if (w._views.TryGetValue(b.Id, out var v)) w.LoadBox(v);
        }
        if (count > 0) w.Commit();
        w.RenderRows();
        CollectMatches();
        _match = -1;
        w.FindCount.Text = _matches.Count == 0 ? "No matches" : $"{_matches.Count} left";
        w.Toast(count == 0 ? "Nothing to replace in the rows" : $"Replaced {count}" + (w.Branch.Root != null ? " in the whole outline" : "") + (_matches.Any(x => x.InComment) ? " (comments are left as written)" : ""));
        // back to the row, so Ctrl+Z undoes the replacing and not the typing in this box
        if (w._active != null) w.FocusRow(w._active, MainWindow.Caret.Keep, true);
    }

    public void CloseFind()
    {
        w.FindBar.Visibility = w.ReplaceLine.Visibility = Visibility.Collapsed;
        w.Page.InvalidateArrange();
        if (!w._smoke && w._active != null && w._views.TryGetValue(w._active, out var v)) v.Box.Focus();
    }
}
