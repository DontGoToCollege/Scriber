using System.Windows;
using System.Windows.Threading;

namespace Scriber;

/// <summary>The note with an Undo button, after a paste (which also offers Text only) or a delete that took comments.</summary>
sealed class UndoNote
{
    readonly MainWindow _w;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(7) };
    List<string> _pasted = new(); // rows the last paste made (for Text only)

    public UndoNote(MainWindow w)
    {
        _w = w;
        _timer.Tick += (_, _) => Hide();
        w.PasteUndo.Click += (_, _) =>
        {
            Hide();
            w.Undo();
        };
        w.PasteTextOnly.Click += (_, _) =>
        {
            Hide();
            w.TextOnly(_pasted);
        };
    }

    public void Pasted(List<Block> rows)
    {
        _pasted = rows.Select(b => b.Id).ToList();
        Show($"{rows.Count} row{MainWindow.S(rows.Count)} pasted",
            rows.Any(b => b.RowStyle != null || b.Runs.Any(r => !r.SameFormat(new TextRun()))));
    }

    public void Show(string text, bool textOnly = false)
    {
        _w.ToastBorder.Visibility = Visibility.Collapsed;
        _w.PasteNoteText.Text = text;
        _w.PasteTextOnly.Visibility = textOnly ? Visibility.Visible : Visibility.Collapsed;
        _w.PasteNote.Visibility = Visibility.Visible;
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>More to say: added to the note if it is up.</summary>
    public void Add(string text)
    {
        if (_w.PasteNote.Visibility == Visibility.Visible) _w.PasteNoteText.Text += " \u00B7 " + text;
        else Show(text);
    }

    public void Hide()
    {
        _timer.Stop();
        _w.PasteNote.Visibility = Visibility.Collapsed;
    }
}
