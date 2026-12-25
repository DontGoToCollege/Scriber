using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using static Scriber.MainWindow;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Links, highlighting, strikethrough, checkboxes and headings: how they look in a row's text, how they are
/// read back from its box, and the commands that set them.</summary>
sealed class RichText(MainWindow w)
{
    public const string DefaultHighlight = "#FFF176";
    public string LastHighlight { get; private set; } = DefaultHighlight;

    internal Func<string, string?>? _smokeLink; // the self-check's answer to the address box

    // ---------- between runs and the text box ----------

    /// <summary>What a run looks like beyond fonts: underline and strikethrough, highlight and link.</summary>
    public static void Decorate(Run run, TextRun r, RowFmt st, Func<string, Brush> ink, Func<string, Brush> paper)
    {
        var lines = new TextDecorationCollection();
        if ((r.Underline ?? st.Underline) || r.Link != null) lines.Add(TextDecorations.Underline);
        if (r.Strike == true) lines.Add(TextDecorations.Strikethrough);
        if (lines.Count > 0) run.TextDecorations = lines;
        if (r.Highlight != null) run.Background = paper(r.Highlight);
        if (r.Link == null) return;
        run.Tag = r.Link; // the box keeps it when it splits a run
        run.ToolTip = r.Link + "\nCtrl+click to open";
        if (r.Color == null) run.Foreground = ink(Links.Ink);
    }

    /// <summary>The other way: fills in underline, strikethrough, highlight and link from a box's run.</summary>
    public static void ReadExtras(Run run, TextRun into, RowFmt st)
    {
        bool underline = false, strike = false;
        Brush? paper = null;
        for (DependencyObject? d = run; d is TextElement t; d = t.Parent)
        {
            if (t is Inline) paper ??= t.Background;
            if ((t is Inline i ? i.TextDecorations : (t as Paragraph)?.TextDecorations) is not { } lines) continue;
            underline |= lines.Any(x => x.Location == TextDecorationLocation.Underline);
            strike |= lines.Any(x => x.Location == TextDecorationLocation.Strikethrough);
        }
        into.Underline = underline != st.Underline ? underline : null;
        into.Strike = strike ? true : null;
        into.Highlight = Theme.DocumentPaper(paper);
        into.Link = run.Tag as string;
        if (into.Link == null) return;
        into.Underline = null; // a link's own underline and color aren't the text's
        if ((into.Color ?? st.Color) == Links.Ink) into.Color = null;
    }

    /// <summary>Typing at either end of a link must not make the link longer.</summary>
    public void Wire(RichTextBox box)
    {
        box.PreviewTextInput += (_, e) => e.Handled = e.Text.Length > 0 && e.Text[0] >= ' ' && TypeBesideLink(box, e.Text);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Space && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) e.Handled = TypeBesideLink(box, " ");
        };
    }

    internal static bool TypeBesideLink(RichTextBox box, string text)
    {
        if (!box.Selection.IsEmpty) return false;
        var caret = box.CaretPosition;
        var inside = caret.Parent as Run;
        bool after = true;
        Run? link = inside?.Tag is string && caret.CompareTo(inside.ContentEnd) == 0 ? inside
            : caret.GetAdjacentElement(LogicalDirection.Backward) is Run { Tag: string } before ? before : null;
        if (link != null && link.NextInline is Run next && Equals(next.Tag, link.Tag)) return false; // still inside it
        if (link == null)
        {
            if (inside?.Tag is not string || caret.CompareTo(inside.ContentStart) != 0 ||
                (inside.PreviousInline is Run prev && Equals(prev.Tag, inside.Tag))) return false;
            (link, after) = (inside, false);
        }
        var run = new Run(text);
        foreach (var p in new[] { TextElement.FontWeightProperty, TextElement.FontStyleProperty, TextElement.FontFamilyProperty, TextElement.FontSizeProperty })
            if (link.ReadLocalValue(p) is var v && v != DependencyProperty.UnsetValue) run.SetValue(p, v);
        if (after) link.SiblingInlines.InsertAfter(link, run);
        else link.SiblingInlines.InsertBefore(link, run);
        box.CaretPosition = run.ContentEnd;
        return true;
    }

    // ---------- selected text or whole rows ----------

    static List<TextRun> Change(List<TextRun> runs, int from, int to, Action<TextRun> change)
    {
        var (head, tail) = TextRun.Split(runs, to);
        var (before, picked) = TextRun.Split(head, from);
        var changed = picked.Select(r => r.With(r.Text)).ToList();
        changed.ForEach(change);
        return TextRun.Merge(before.Concat(changed).Concat(tail));
    }

    /// <summary>Changes the runs of the selected text, else of every target row. <paramref name="has"/> and
    /// <paramref name="on"/>/<paramref name="off"/> make it a toggle: off only when everything already has it.</summary>
    void Toggle(Func<TextRun, bool> has, Action<TextRun> on, Action<TextRun> off)
    {
        if (w.Format.HasTextSelection(out var v))
        {
            var (from, to) = Offsets(v);
            var (head, _) = TextRun.Split(v.B.Runs, to);
            var (_, picked) = TextRun.Split(head, from);
            Edit(v, from, to, picked.All(has) ? off : on);
            return;
        }
        var rows = w.TargetRows();
        var apply = rows.SelectMany(b => b.Runs).All(has) ? off : on;
        if (rows.All(b => b.Runs.Count == 0)) return;
        w.Mark();
        foreach (var b in rows)
        {
            b.Runs = Change(b.Runs, 0, b.Text.Length, apply);
            if (w._views.TryGetValue(b.Id, out var view)) w.LoadBox(view);
        }
        w.Commit();
    }

    static (int from, int to) Offsets(RowView v) =>
        (CharOffset(v.Box.Document, v.Box.Selection.Start), CharOffset(v.Box.Document, v.Box.Selection.End));

    void Edit(RowView v, int from, int to, Action<TextRun> change)
    {
        w.Mark();
        v.B.Runs = Change(ReadBox(v), from, to, change);
        w.LoadBox(v);
        v.Box.Selection.Select(PointerAt(v.Box.Document, from), PointerAt(v.Box.Document, to));
        w.Commit();
        if (!w._smoke) v.Box.Focus();
    }

    public void Strike() => Toggle(r => r.Strike == true, r => r.Strike = true, r => r.Strike = null);

    public void Underline()
    {
        if (!w.Format.HasTextSelection(out var v)) return;
        var st = RowFmt.Of(v.B);
        Toggle(r => r.Underline ?? st.Underline, r => r.Underline = st.Underline ? null : true, r => r.Underline = st.Underline ? false : null);
    }

    public void Highlight() => Toggle(r => r.Highlight != null, r => r.Highlight = LastHighlight, r => r.Highlight = null);

    /// <summary>A color from the menu; null takes the highlight away.</summary>
    public void Highlight(string? hex)
    {
        if (hex == null) Toggle(_ => false, r => r.Highlight = null, r => r.Highlight = null);
        else
        {
            LastHighlight = hex;
            Toggle(_ => false, r => r.Highlight = hex, r => r.Highlight = null);
        }
    }

    // ---------- links ----------

    public void EditLink()
    {
        if (w._selected.Count > 1 || w._active == null || !w._views.TryGetValue(w._active, out var v))
        {
            w.Toast("Click in one row, or select text in it, to add a link");
            return;
        }
        var (from, to) = Offsets(v);
        var runs = ReadBox(v);
        // the caret inside a link edits all of that link
        int pos = 0;
        var spans = new List<(int from, int to, string url)>();
        foreach (var r in runs)
        {
            if (r.Link != null)
            {
                if (spans.Count > 0 && spans[^1].url == r.Link && spans[^1].to == pos) spans[^1] = (spans[^1].from, pos + r.Text.Length, r.Link);
                else spans.Add((pos, pos + r.Text.Length, r.Link));
            }
            pos += r.Text.Length;
        }
        var at = spans.FirstOrDefault(s => s.from <= to && s.to >= from);
        if (from == to && at.url != null) (from, to) = (at.from, at.to);
        var answer = w._smoke ? _smokeLink?.Invoke(at.url ?? "") : Links.Ask(w, at.url ?? "");
        if (answer == null) return;
        var url = answer.Trim().Length == 0 ? "" : Links.Typed(answer);
        if (url == null)
        {
            w.Toast("Only web (http, https) and mail addresses can be links");
            return;
        }
        if (from != to) Edit(v, from, to, r => r.Link = url.Length > 0 ? url : null);
        else if (url.Length > 0)
        {
            // nothing selected: the address itself goes in, as a link
            w.Mark();
            var (head, tail) = TextRun.Split(runs, from);
            var text = answer.Trim();
            v.B.Runs = TextRun.Merge(head.Append(new TextRun { Text = text, Link = url }).Concat(tail));
            w.LoadBox(v);
            v.Box.CaretPosition = PointerAt(v.Box.Document, from + text.Length);
            w.Commit();
        }
    }

    /// <summary>Ctrl+click: opens the link under the pointer. False leaves the click to row selection.</summary>
    public static bool OpenAt(RichTextBox box, Point at)
    {
        var p = box.GetPositionFromPoint(at, false);
        return p?.Parent is Run { Tag: string url } && Links.Open(url);
    }

    // ---------- checkboxes and headings ----------

    /// <summary>Ctrl+Enter or a click on the box: ticks or unticks. Rows without a checkbox get one.</summary>
    public void Tick()
    {
        var rows = w.TargetRows();
        if (rows.Count == 0) return;
        var boxes = rows.Where(b => b.Type == "check").ToList();
        w.Mark();
        if (boxes.Count == 0)
            foreach (var b in rows) (b.Type, b.Checked) = ("check", false);
        else
        {
            bool all = boxes.All(b => b.Checked);
            foreach (var b in boxes) b.Checked = !all;
        }
        w.Commit();
        w.RenderRows();
    }

    /// <summary>Heading 1 to 3, or 0 for a normal row. The row's and its words' own size and weight make way for it.</summary>
    public void Heading(int level)
    {
        var rows = w.TargetRows();
        if (rows.Count == 0) return;
        w.Mark();
        foreach (var b in rows)
        {
            b.Heading = level;
            b.RowStyle?.Remove("font-size");
            b.RowStyle?.Remove("font-weight");
            if (b.RowStyle?.Count == 0) b.RowStyle = null;
            b.Runs = TextRun.Merge(b.Runs.Select(r =>
            {
                var c = r.With(r.Text);
                (c.Size, c.Bold) = (null, null);
                return c;
            }));
            if (w._views.TryGetValue(b.Id, out var v)) w.LoadBox(v);
        }
        w.Commit();
        w.RenderRows();
        if (w._active != null) w.FocusRow(w._active, Caret.Keep, true);
    }

    // ---------- keys and toolbar ----------

    /// <summary>The keys for all of the above; false when the key is someone else's.</summary>
    public bool OnKey(Key key, ModifierKeys mods, bool inRows)
    {
        if (!inRows) return false;
        const ModifierKeys ctrl = ModifierKeys.Control, ctrlShift = ModifierKeys.Control | ModifierKeys.Shift;
        if (mods == ctrlShift && key == Key.H) Highlight();
        else if (mods == ctrlShift && key == Key.X) Strike();
        else if (mods == ctrl && key == Key.K) EditLink();
        else if (mods == ctrl && key == Key.Enter) Tick();
        // AltGr is Ctrl+Alt too, and types characters with the digits on many keyboards
        else if (mods == (ctrl | ModifierKeys.Alt) && !Keyboard.IsKeyDown(Key.RightAlt) && key is >= Key.D0 and <= Key.D3) Heading(key - Key.D0);
        else if (mods == (ctrl | ModifierKeys.Alt) && key is >= Key.NumPad0 and <= Key.NumPad3) Heading(key - Key.NumPad0);
        else return false;
        return true;
    }

    public void WireToolbar()
    {
        w.StrikeButton.Click += (_, _) => Strike();
        w.HighlightButton.Click += (_, _) => Highlight();
        w.LinkButton.Click += (_, _) => EditLink();
        w.CheckRowButton.Click += (_, _) => w.LineType("check");
        w.HeadingButton.Click += (_, _) =>
        {
            var m = new ContextMenu { PlacementTarget = w.HeadingButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var (text, level) in new[] { ("Normal text", 0), ("Heading 1", 1), ("Heading 2", 2), ("Heading 3", 3) })
            {
                var item = new MenuItem { Header = text, InputGestureText = "Ctrl+Alt+" + level };
                item.Click += (_, _) => Heading(level);
                m.Items.Add(item);
            }
            m.IsOpen = true;
        };
    }
}
