using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using static Scriber.MainWindow;

namespace Scriber;

/// <summary>A row's text in its text box: runs to inlines and back, character offsets and caret lines.</summary>
static class RowText
{
    // Losing focus makes a box apply everything that waits, typed into any box. This one is on no screen.
    sealed class Spare : RichTextBox
    {
        public void Apply() => OnLostFocus(new RoutedEventArgs(LostFocusEvent));
    }

    static Spare? _spare;

    /// <summary>WPF puts characters typed into a RichTextBox there only once nothing more urgent waits, so a key that
    /// came right after them (Ctrl+Tab, Ctrl+W, Alt+F4) is handled first. Call before reading or leaving the outline.</summary>
    public static void ApplyTyped() => (_spare ??= new Spare()).Apply();

    // The text box's own commands that make something a row doesn't store. A list even loses the row's text, since
    // ReadBox only reads paragraphs. By name, because some of them aren't public.
    static readonly HashSet<string> Unstored = new()
    {
        "ToggleBullets", "ToggleNumbering", "RemoveListMarkers", "IncreaseIndentation", "DecreaseIndentation",
        "AlignLeft", "AlignCenter", "AlignRight", "AlignJustify", "ApplySingleSpace", "ApplyOneAndAHalfSpace",
        "ApplyDoubleSpace", "ToggleSubscript", "ToggleSuperscript",
    };

    /// <summary>Turns those commands off for a row's text box, shortcuts included.</summary>
    public static void KeepToStoredFormatting(RichTextBox box) => CommandManager.AddPreviewCanExecuteHandler(box, (_, e) =>
    {
        if (e.Command is not RoutedCommand c || !Unstored.Contains(c.Name)) return;
        e.CanExecute = false;
        e.Handled = true;
    });

    /// <summary>Fills a row's text box from its runs. The row's look goes on the document so new typing gets it.</summary>
    public static void Load(RowView v)
    {
        var st = RowFmt.Of(v.B);
        var doc = v.Box.Document;
        doc.FontFamily = new FontFamily(st.Font);
        doc.FontSize = st.Size;
        doc.FontWeight = st.Bold ? FontWeights.Bold : FontWeights.Normal;
        doc.FontStyle = st.Italic ? FontStyles.Italic : FontStyles.Normal;
        doc.Foreground = Theme.Ink(st.Color);
        var p = new Paragraph { Margin = new Thickness(0) };
        p.Inlines.AddRange(Inlines(v.B, st, Theme.Ink, Theme.Paper));
        if (p.Inlines.Count == 0 && st.Underline) p.Inlines.Add(new Run("") { TextDecorations = TextDecorations.Underline });
        doc.Blocks.Clear();
        doc.Blocks.Add(p);
    }

    /// <summary>The stand-in for a row that has no text box yet. It must lay out like one, or scrolling would jump.</summary>
    public static void LoadPlain(RowView v)
    {
        var st = RowFmt.Of(v.B);
        if (v.Slot.Child is not TextBlock t) v.Slot.Child = t = new TextBlock { TextWrapping = TextWrapping.Wrap };
        t.Margin = new Thickness(5.2, v.Pad, 9.2, v.Pad);
        t.FontFamily = new FontFamily(st.Font);
        t.FontSize = st.Size;
        t.FontWeight = st.Bold ? FontWeights.Bold : FontWeights.Normal;
        t.FontStyle = st.Italic ? FontStyles.Italic : FontStyles.Normal;
        t.Foreground = Theme.Ink(st.Color);
        t.Inlines.Clear();
        t.Inlines.AddRange(Inlines(v.B, st, Theme.Ink, Theme.Paper));
        if (v.B.Runs.Count == 0) t.Inlines.Add(new Run(" ")); // an empty row is still a line tall
    }

    /// <summary>A row's runs as WPF inlines ("\n" becomes a line break). Underline can't be inherited, so the row's
    /// underline is set on each run.</summary>
    public static IEnumerable<Inline> Inlines(Block b, RowFmt st, Func<string, Brush> ink, Func<string, Brush> paper)
    {
        foreach (var r in b.Runs)
        {
            var parts = r.Text.Split('\n');
            for (int k = 0; k < parts.Length; k++)
            {
                if (k > 0) yield return new LineBreak();
                if (parts[k].Length == 0) continue;
                var run = new Run(parts[k]);
                if (r.Bold is bool bold) run.FontWeight = bold ? FontWeights.Bold : FontWeights.Normal;
                if (r.Italic is bool it) run.FontStyle = it ? FontStyles.Italic : FontStyles.Normal;
                if (r.Font != null) run.FontFamily = new FontFamily(r.Font);
                if (r.Size is double s) run.FontSize = s;
                if (r.Color != null) run.Foreground = ink(r.Color);
                RichText.Decorate(run, r, st, ink, paper);
                yield return run;
            }
        }
    }

    /// <summary>Reads a row's text box back into runs, keeping only what differs from the row's own look.</summary>
    public static List<TextRun> ReadBox(RowView v)
    {
        var st = RowFmt.Of(v.B);
        var list = new List<TextRun>();
        bool first = true;
        foreach (var block in v.Box.Document.Blocks)
        {
            if (block is not Paragraph p) continue;
            if (!first) list.Add(new TextRun { Text = "\n" });
            first = false;
            Walk(p.Inlines);
        }
        return TextRun.Merge(list);

        void Walk(InlineCollection inlines)
        {
            foreach (var x in inlines)
            {
                if (x is Run r) list.Add(Read(r));
                else if (x is LineBreak) list.Add(new TextRun { Text = "\n" });
                else if (x is Span s) Walk(s.Inlines);
            }
        }

        TextRun Read(Run r)
        {
            bool bold = r.FontWeight.ToOpenTypeWeight() >= 600;
            bool italic = r.FontStyle != FontStyles.Normal;
            var font = Html.FirstFamily(r.FontFamily.Source) ?? st.Font;
            double size = Math.Round(r.FontSize * 2) / 2;
            var color = Theme.DocumentColor(r.Foreground) ?? st.Color; // never a dark-mode shade
            var run = new TextRun
            {
                Text = r.Text,
                Bold = bold != st.Bold ? bold : null,
                Italic = italic != st.Italic ? italic : null,
                Font = !string.Equals(font, st.Font, StringComparison.OrdinalIgnoreCase) ? font : null,
                Size = Math.Abs(size - st.Size) > 0.1 ? size : null,
                Color = color != st.Color ? color : null,
            };
            RichText.ReadExtras(r, run, st);
            return run;
        }
    }

    /// <summary>Selected text copied or dragged out of a box carries the box's brushes. In dark mode its rich formats
    /// are made again from the document, in the document's own colors.</summary>
    public static void CopyInDocumentColors(RowView v, IDataObject data)
    {
        if (!Theme.Dark) return;
        var (doc, sel) = (v.Box.Document, v.Box.Selection);
        var (head, _) = TextRun.Split(v.B.Runs, CharOffset(doc, sel.End));
        var (_, picked) = TextRun.Split(head, CharOffset(doc, sel.Start));
        var st = RowFmt.Of(v.B);
        var p = new Paragraph();
        p.Inlines.AddRange(Inlines(new Block { Runs = picked, RowStyle = v.B.RowStyle }, st, Br, Br));
        var copy = new FlowDocument(p)
        {
            FontFamily = doc.FontFamily, FontSize = st.Size, FontWeight = doc.FontWeight, FontStyle = doc.FontStyle, Foreground = Br(st.Color), TextAlignment = doc.TextAlignment,
        };
        var range = new System.Windows.Documents.TextRange(p.ContentStart, p.ContentEnd); // the whole document would paste a line break after it
        foreach (var format in new[] { DataFormats.Rtf, DataFormats.Xaml, DataFormats.XamlPackage })
        {
            if (!data.GetDataPresent(format, false)) continue;
            var stream = new MemoryStream();
            range.Save(stream, format);
            stream.Position = 0;
            data.SetData(format, format == DataFormats.XamlPackage ? stream : Encoding.UTF8.GetString(stream.ToArray()));
        }
    }

    /// <summary>Character offset of a position in a row, counting a line break as one character (like Block.Text).</summary>
    public static int CharOffset(FlowDocument doc, TextPointer target)
    {
        int n = 0;
        bool first = true;
        for (var p = doc.ContentStart; p != null && p.CompareTo(target) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            var ctx = p.GetPointerContext(LogicalDirection.Forward);
            if (ctx == TextPointerContext.Text)
            {
                int len = p.GetTextRunLength(LogicalDirection.Forward);
                if (p.GetPositionAtOffset(len).CompareTo(target) > 0) return n + p.GetOffsetToPosition(target);
                n += len;
            }
            else if (ctx == TextPointerContext.ElementStart)
            {
                var el = p.GetAdjacentElement(LogicalDirection.Forward);
                if (el is LineBreak || (el is Paragraph && !first)) n++;
                if (el is Paragraph) first = false;
            }
        }
        return n;
    }

    public static TextPointer PointerAt(FlowDocument doc, int offset)
    {
        bool first = true;
        for (var p = doc.ContentStart; p != null; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            var ctx = p.GetPointerContext(LogicalDirection.Forward);
            if (ctx == TextPointerContext.Text)
            {
                int len = p.GetTextRunLength(LogicalDirection.Forward);
                if (offset <= len) return p.GetPositionAtOffset(offset);
                offset -= len;
            }
            else if (ctx == TextPointerContext.ElementStart)
            {
                var el = p.GetAdjacentElement(LogicalDirection.Forward);
                if (el is LineBreak || (el is Paragraph && !first))
                {
                    if (offset == 0) return p;
                    offset--;
                }
                if (el is Paragraph) first = false;
            }
            else if (ctx == TextPointerContext.None) return p;
        }
        return doc.ContentEnd;
    }

    public static bool OnEdgeLine(RichTextBox box, int dir)
    {
        box.CaretPosition.GetLineStartPosition(dir, out int moved);
        return moved == 0;
    }

    public static bool AllTextSelected(RowView v)
    {
        var all = new System.Windows.Documents.TextRange(v.Box.Document.ContentStart, v.Box.Document.ContentEnd).Text.TrimEnd('\r', '\n');
        return all.Length == 0 || v.Box.Selection.Text.TrimEnd('\r', '\n').Length >= all.Length;
    }
}
