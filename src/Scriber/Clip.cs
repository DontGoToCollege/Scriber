using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Rows on the clipboard: copy, cut, paste (also over selected rows), duplicate and the note after a paste.</summary>
public partial class MainWindow
{
    internal DataObject? _smokeClip;          // the self-check never touches the real clipboard
    bool _dragOut;                   // rows are being dragged by their handle outside the window
    List<string> _pastedIds = new(); // rows the last paste made (for Text only)
    DispatcherTimer? _noteTimer;

    void WireClipboard()
    {
        _noteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _noteTimer.Tick += (_, _) => HidePasteNote();
        PasteUndo.Click += (_, _) =>
        {
            HidePasteNote();
            Undo();
        };
        PasteTextOnly.Click += (_, _) =>
        {
            HidePasteNote();
            TextOnly(_pastedIds);
        };

        WireDrop();
    }

    /// <summary>The selected rows with everything under them (like Delete), or the row being typed in.</summary>
    List<Block> BranchRows(out List<int> roots)
    {
        roots = SelectedRoots();
        if (roots.Count == 0 && Index(_active) is var a && a >= 0) roots.Add(a);
        return roots.SelectMany(r => _doc.Blocks.GetRange(r, End(r) - r)).ToList();
    }

    /// <summary>Ctrl+C / Ctrl+X on rows: Scriber's own rows, HTML lists and tabbed text all at once, so each program
    /// takes what it understands best.</summary>
    internal void CopyRows(bool cut)
    {
        CommitTyping();
        var rows = BranchRows(out _);
        if (rows.Count == 0) return;
        var data = RowClipboard.Data(_doc, rows);
        if (_smoke) _smokeClip = data;
        else if (!RowClipboard.Set(data))
        {
            Toast("Could not copy: another program is using the clipboard");
            return;
        }
        if (cut)
        {
            if (_selected.Count == 0 && _active != null) _selected.Add(_active);
            RemoveSelected(false, cut: true);
        }
        Toast($"{rows.Count} row{S(rows.Count)} {(cut ? "cut" : "copied")}");
    }

    /// <summary>Ctrl+V with rows selected: the pasted rows take their place.</summary>
    internal void PasteOver(IDataObject? data, bool plainOnly)
    {
        if (!RowClipboard.Pasteable(data)) return;
        var rows = TargetRows();
        if (rows.Count == 0) return;
        int level = rows[0].Level, lost = 0;
        InStep(() =>
        {
            int had = _doc.Comments.Count;
            int first = RemoveCore(false, out _);
            lost = had - _doc.Comments.Count;
            Block nb;
            if (_doc.Blocks.Count == 1 && _doc.Blocks[0].Runs.Count == 0) nb = _doc.Blocks[0];
            else
            {
                first = Math.Clamp(first, 0, _doc.Blocks.Count);
                nb = new Block { Level = Math.Min(level, first > 0 ? _doc.Blocks[first - 1].Level + 1 : 0) };
                _doc.Blocks.Insert(first, nb);
            }
            _selected.Clear();
            _selected.Add(nb.Id);
            _active = nb.Id;
            RenderRows();
            PasteInto(_views[nb.Id], data, plainOnly);
        });
        if (lost == 0) return;
        Review.RenderReview();
        if (PasteNote.Visibility == Visibility.Visible) PasteNoteText.Text += " \u00B7 " + CommentsGone(lost);
        else ShowNote(CommentsGone(lost));
    }

    /// <summary>Ctrl+D: a copy of the selected rows (and what's under them) right below them.</summary>
    internal void DuplicateRows()
    {
        CommitTyping();
        var rows = BranchRows(out var roots);
        if (rows.Count == 0) return;
        var clones = rows.Select(b => new Block
        {
            Level = b.Level, Type = b.Type, Collapsed = b.Collapsed, Runs = b.Runs.Select(r => r.With(r.Text)).ToList(),
            RowStyle = b.RowStyle == null ? null : new(b.RowStyle),
        }).ToList();
        Mark();
        int at = End(roots[^1]);
        _doc.Blocks.InsertRange(at, clones);
        Commit();
        RenderRows();
        if (clones.Count == 1) FocusRow(clones[0].Id);
        else
        {
            _selected.Clear();
            foreach (var c in clones) _selected.Add(c.Id);
            _active = clones[0].Id;
            _anchor = at;
            if (!_smoke) Keyboard.Focus(OutlineScroll);
            UpdateSelectionVisuals();
        }
        Toast($"{clones.Count} row{S(clones.Count)} duplicated");
    }

    void ShowPasteNote(List<Block> rows)
    {
        _pastedIds = rows.Select(b => b.Id).ToList();
        ShowNote($"{rows.Count} row{S(rows.Count)} pasted",
            rows.Any(b => b.RowStyle != null || b.Runs.Any(r => !r.SameFormat(new TextRun()))));
    }

    /// <summary>The note with an Undo button, after a paste or a delete that took comments.</summary>
    void ShowNote(string text, bool textOnly = false)
    {
        ToastBorder.Visibility = Visibility.Collapsed;
        PasteNoteText.Text = text;
        PasteTextOnly.Visibility = textOnly ? Visibility.Visible : Visibility.Collapsed;
        PasteNote.Visibility = Visibility.Visible;
        _noteTimer?.Stop();
        _noteTimer?.Start();
    }

    void HidePasteNote()
    {
        _noteTimer?.Stop();
        PasteNote.Visibility = Visibility.Collapsed;
    }

    /// <summary>Drops bold, colors, fonts and sizes from the given rows, keeping their text, levels and bullets.</summary>
    internal void TextOnly(List<string> ids)
    {
        var rows = _doc.Blocks.Where(b => ids.Contains(b.Id)).ToList();
        if (rows.Count == 0) return;
        Mark();
        foreach (var b in rows)
        {
            b.Runs = TextRun.Merge(b.Runs.Select(r => new TextRun { Text = r.Text }));
            b.RowStyle = null;
            if (_views.TryGetValue(b.Id, out var v)) LoadBox(v);
        }
        Commit();
        RenderRows();
        Toast("Kept the text only");
    }

    // ---------- paste ----------

    internal void PasteInto(RowView v, IDataObject? data, bool plainOnly)
    {
        if (data == null) return;
        if (!plainOnly && RowClipboard.Read(_doc, data) is { } clip)
        {
            var (rows, comments) = clip;
            int min = rows.Min(b => b.Level);
            foreach (var r in rows) r.Level = Math.Min(20, v.B.Level + r.Level - min);
            InsertPasted(v, rows, comments);
            return;
        }
        string plain = "";
        var items = new List<Html.Item>();
        try
        {
            plain = data.GetData(DataFormats.UnicodeText) as string ?? data.GetData(DataFormats.Text) as string ?? "";
            if (!plainOnly && data.GetData(DataFormats.Html) is string cf) items = Html.ToItems(Html.Fragment(Html.FixUtf8(cf)));
        }
        catch (Exception ex)
        {
            PortablePaths.Log("clipboard unreadable: " + ex.Message);
        }
        if (items.Count <= 1 && Html.FromPlain(plain) is { Count: > 1 } fromPlain) items = fromPlain;
        if (items.Count > 1)
        {
            PasteRows(v, items, plainOnly);
            return;
        }
        // one line: plain text where the caret is
        var text = (plain.Length > 0 ? plain : items.Count == 1 ? items[0].Text : "").Replace("\r", "").Trim('\n').Replace('\n', ' ');
        if (text.Length == 0) return;
        Mark();
        v.Box.Selection.Text = text;
        v.Box.Selection.Select(v.Box.Selection.End, v.Box.Selection.End);
        v.B.Runs = ReadBox(v);
        Commit();
        if (plainOnly) Toast("Pasted as plain text");
    }

    /// <summary>Several pasted rows never replace the row's text: they go below it (split at the caret), or above it
    /// when the caret is at the start. An empty row is replaced.</summary>
    internal void PasteRows(RowView v, List<Html.Item> items, bool plainOnly) =>
        InsertPasted(v, items.Select(x => new Block
        {
            Level = Math.Min(20, v.B.Level + x.Level), Type = plainOnly && x.Type == "none" ? v.B.Type : x.Type, Runs = TextRun.Merge(x.Runs),
        }).ToList(), null);

    void InsertPasted(RowView v, List<Block> created, List<Comment>? comments)
    {
        Mark();
        var box = v.Box;
        if (!box.Selection.IsEmpty) box.Selection.Text = "";
        var b = v.B;
        b.Runs = ReadBox(v);
        var (before, after) = TextRun.Split(b.Runs, CharOffset(box.Document, box.CaretPosition));
        int i = Index(b.Id);
        int pasted = created.Count;
        var pastedRows = created.ToList();
        if (comments != null) _doc.Comments.AddRange(comments);
        bool hasBefore = before.Any(r => r.Text.Trim().Length > 0), hasAfter = after.Any(r => r.Text.Trim().Length > 0);
        if (!hasBefore && !hasAfter)
        {
            _doc.Blocks.RemoveAt(i);
            _doc.Blocks.InsertRange(i, created);
            foreach (var c in _doc.Comments.Where(c => c.BlockId == b.Id)) c.BlockId = created[0].Id;
        }
        else if (!hasBefore) _doc.Blocks.InsertRange(i, created);
        else
        {
            b.Runs = TextRun.Merge(before);
            LoadBox(v);
            if (hasAfter)
                created.Add(new Block { Level = b.Level, Type = b.Type, Runs = TextRun.Merge(after), RowStyle = b.RowStyle == null ? null : new(b.RowStyle) });
            _doc.Blocks.InsertRange(i + 1, created);
        }
        _selected.Clear();
        foreach (var c in created.Take(pasted)) _selected.Add(c.Id);
        Commit();
        RenderRows();
        if (comments is { Count: > 0 }) Review.RenderReview();
        FocusRow(created[pasted - 1].Id, Caret.End, true);
        ShowPasteNote(pastedRows);
    }
}
