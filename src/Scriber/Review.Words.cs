using System.Windows;
using System.Windows.Controls;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Comments on selected words: taking the words from the row, and saying which are marked.</summary>
sealed partial class ReviewPanel
{
    (string Words, int At)? _quote; // what the comment being written is about; null is the whole row

    /// <summary>Text selected in the row becomes what the new comment is about.</summary>
    void TakeSelection(string id)
    {
        if (!w._views.TryGetValue(id, out var v) || v.MadeBox is not { Selection.IsEmpty: false } box) return;
        var text = v.B.Text;
        int from = Math.Min(text.Length, CharOffset(box.Document, box.Selection.Start));
        int to = Math.Min(text.Length, CharOffset(box.Document, box.Selection.End));
        while (from < to && char.IsWhiteSpace(text[from])) from++;
        while (to > from && char.IsWhiteSpace(text[to - 1])) to--;
        if (to > from) _quote = (text[from..to], from);
    }

    void ShowQuote()
    {
        bool suggesting = _suggest.TryGetValue(_addMode!, out var s);
        var about = suggesting ? s.Quote : _quote;
        w.QuoteLine.Visibility = about == null ? Visibility.Collapsed : Visibility.Visible;
        w.QuoteDrop.Visibility = suggesting ? Visibility.Collapsed : Visibility.Visible; // what was typed is for those words
        w.QuoteText.Text = about is { } q ? $"On “{q.Words.Replace('\n', ' ')}”" : "";
    }

    /// <summary>The open threads about words, while Review shows them.</summary>
    internal IEnumerable<Comment> Marked() =>
        _review ? w._doc.Comments.Where(c => c.Quote != null && !c.Resolved && !_closedThreads.Contains(c.Id)) : [];

    /// <summary>The line in a thread that quotes its words, and says when they are gone from the row.</summary>
    TextBlock QuoteNote(Comment c)
    {
        int i = w.Index(c.BlockId);
        bool gone = i < 0 || Anchors.Find(w._doc.Blocks[i].Text, c.Quote!, c.QuoteAt ?? 0) < 0;
        return new TextBlock
        {
            Text = $"“{c.Quote}”" + (gone ? "  (no longer in the row)" : ""), TextWrapping = TextWrapping.Wrap,
            FontStyle = FontStyles.Italic, Foreground = Theme.Of("Muted"), Margin = new Thickness(8, 4, 0, 2),
        };
    }
}
