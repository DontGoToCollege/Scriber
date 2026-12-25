using System.Windows.Threading;

namespace Scriber;

/// <summary>The word count in the top bar: the whole outline, and what is selected when something is.</summary>
sealed class WordCount(MainWindow w)
{
    bool _queued;

    /// <summary>Words are runs of non-space characters with a letter or digit in them, so a lone dash isn't one.</summary>
    public static int Count(string text)
    {
        int words = 0;
        bool counted = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) counted = false;
            else if (!counted && char.IsLetterOrDigit(c))
            {
                counted = true;
                words++;
            }
        }
        return words;
    }

    /// <summary>Counts once the keys and clicks in hand are dealt with: typing changes the text and the selection together.</summary>
    public void Queue()
    {
        if (_queued) return;
        _queued = true;
        w.Dispatcher.BeginInvoke(Update, DispatcherPriority.Background);
    }

    public void Update()
    {
        _queued = false;
        int all = w._doc.Blocks.Sum(b => Count(b.Text));
        int? picked = w._selected.Count > 1 ? w._doc.Blocks.Where(b => w._selected.Contains(b.Id)).Sum(b => Count(b.Text))
            : w._active != null && w._views.TryGetValue(w._active, out var v) && v.MadeBox is { Selection.IsEmpty: false } box
                ? Count(box.Selection.Text)
                : null;
        var total = $"{all:N0} word{(all == 1 ? "" : "s")}";
        w.WordsText.Text = picked is int n ? $"{n:N0} of {total}" : total;
    }
}
