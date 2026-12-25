using System.Windows;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Find in the outline (Ctrl+F): the find bar, matches and stepping through them.</summary>
sealed class Finder(MainWindow w)
{
    internal readonly List<(int row, int at)> _matches = new();
    int _match = -1;

    public void Wire()
    {
        w.FindBox.TextChanged += (_, _) => UpdateFind();
        w.FindNext.Click += (_, _) => StepFind(1);
        w.FindPrev.Click += (_, _) => StepFind(-1);
        w.FindClose.Click += (_, _) => CloseFind();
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

    void CollectMatches()
    {
        _matches.Clear();
        var q = w.FindBox.Text;
        if (q.Length == 0) return;
        for (int i = 0; i < w._doc.Blocks.Count; i++)
        {
            var t = w._doc.Blocks[i].Text;
            for (int k = t.IndexOf(q, StringComparison.OrdinalIgnoreCase); k >= 0; k = t.IndexOf(q, k + q.Length, StringComparison.OrdinalIgnoreCase))
                _matches.Add((i, k));
        }
    }

    public void UpdateFind()
    {
        CollectMatches();
        int from = Math.Max(0, w.Index(w._active));
        _match = _matches.FindIndex(m => m.row >= from);
        if (_match < 0 && _matches.Count > 0) _match = 0;
        ShowMatch();
    }

    public void StepFind(int d)
    {
        var cur = _match >= 0 && _match < _matches.Count ? _matches[_match] : (row: Math.Max(0, w.Index(w._active)), at: -1);
        CollectMatches(); // the text may have changed since
        if (_matches.Count == 0)
        {
            ShowMatch();
            return;
        }
        int Cmp((int row, int at) m) => m.row != cur.row ? m.row.CompareTo(cur.row) : m.at.CompareTo(cur.at);
        _match = d > 0 ? _matches.FindIndex(m => Cmp(m) > 0) : _matches.FindLastIndex(m => Cmp(m) < 0);
        if (_match < 0) _match = d > 0 ? 0 : _matches.Count - 1;
        ShowMatch();
    }

    void ShowMatch()
    {
        w.FindCount.Text = _matches.Count == 0 ? (w.FindBox.Text.Length > 0 ? "No matches" : "") : $"{_match + 1} of {_matches.Count}";
        if (_match < 0 || _match >= _matches.Count) return;
        var (row, at) = _matches[_match];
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
        v.Box.Selection.Select(PointerAt(v.Box.Document, at), PointerAt(v.Box.Document, at + w.FindBox.Text.Length));
        w.UpdateSelectionVisuals();
        v.Root.BringIntoView();
    }

    public void CloseFind()
    {
        w.FindBar.Visibility = Visibility.Collapsed;
        if (!w._smoke && w._active != null && w._views.TryGetValue(w._active, out var v)) v.Box.Focus();
    }
}
