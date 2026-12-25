using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Scriber;

/// <summary>Suggested changes: proposing new text for a row or some of its words, and the author accepting or
/// rejecting it.</summary>
sealed partial class ReviewPanel
{
    // the rows whose composer is suggesting: the row's text and the words when that started
    readonly Dictionary<string, (string Before, (string Words, int At)? Quote)> _suggest = new();

    internal void ToggleSuggest()
    {
        if (_addMode == null || w.Index(_addMode) is not (>= 0 and var i)) return;
        if (_suggest.Remove(_addMode)) _drafts.Remove("suggest:" + _addMode);
        else
        {
            var text = w._doc.Blocks[i].Text;
            if (_quote is { } q) _quote = Anchors.Find(text, q.Words, q.At) is >= 0 and var at ? (q.Words, at) : null;
            _suggest[_addMode] = (text, _quote);
            _drafts["suggest:" + _addMode] = _quote?.Words ?? text;
        }
        RenderReview();
        if (!w._smoke && _suggest.ContainsKey(_addMode))
        {
            w.SuggestBox.Focus();
            w.SuggestBox.SelectAll();
        }
    }

    /// <summary>Other words were selected: a suggestion nothing was typed into starts over on them.</summary>
    void DropUntouched(string id)
    {
        if (_suggest.TryGetValue(id, out var s) && s.Quote != _quote && _drafts.GetValueOrDefault("suggest:" + id) == (s.Quote?.Words ?? s.Before))
        {
            _suggest.Remove(id);
            _drafts.Remove("suggest:" + id);
        }
    }

    void ShowSuggest()
    {
        bool on = _suggest.ContainsKey(_addMode!);
        w.SuggestPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        w.SuggestToggle.Content = on ? "Just comment" : "Suggest a change";
        w.PostButton.Content = on ? "Suggest" : "Add comment";
        _settingComposer = true;
        var text = on ? _drafts.GetValueOrDefault("suggest:" + _addMode, "") : "";
        if (w.SuggestBox.Text != text) w.SuggestBox.Text = text;
        _settingComposer = false;
    }

    /// <summary>The line in a thread that shows the change, what became of it, and why it can't go straight in.</summary>
    StackPanel SuggestionNote(Comment c)
    {
        var change = new TextBlock { TextWrapping = TextWrapping.Wrap };
        change.Inlines.Add(new Run(c.Quote ?? c.Before) { TextDecorations = TextDecorations.Strikethrough, Foreground = Theme.Of("Muted") });
        change.Inlines.Add(new LineBreak());
        change.Inlines.Add(c.Replacement!.Length > 0 ? new Run(c.Replacement) : new Run("(removed)") { FontStyle = FontStyles.Italic });
        int i = w.Index(c.BlockId);
        var fit = Anchors.Check(c, i < 0 ? null : w._doc.Blocks[i].Text, out _);
        var state = c.Accepted switch
        {
            true => "Accepted",
            false => "Rejected",
            _ when i < 0 => "That row was deleted",
            _ when fit == Anchors.Fit.Gone => "Those words are no longer in the row",
            _ when fit == Anchors.Fit.Changed => "The row has changed since this was suggested",
            _ => "Not decided yet",
        };
        var p = new StackPanel { Margin = new Thickness(8, 4, 0, 4) };
        p.Children.Add(new TextBlock
        {
            Text = state, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 12,
            Foreground = Theme.Of(c.Accepted == null && fit != Anchors.Fit.Clean ? "Danger" : "Muted"),
        });
        p.Children.Add(change);
        return p;
    }

    /// <summary>Accept and Reject, for a suggestion nothing was decided about.</summary>
    UIElement[] Decisions(Comment c)
    {
        int i = w.Index(c.BlockId);
        var accept = SmallButton("Accept", () => Accept(c), primary: true);
        accept.IsEnabled = Anchors.Check(c, i < 0 ? null : w._doc.Blocks[i].Text, out _) != Anchors.Fit.Gone;
        return [accept, SmallButton("Reject", () => Reject(c))];
    }

    /// <summary>Puts the suggested text in the row, as one undo step. Text edited since the suggestion is never
    /// written over without asking.</summary>
    internal void Accept(Comment c)
    {
        w.CommitTyping();
        int i = w.Index(c.BlockId);
        var b = i < 0 ? null : w._doc.Blocks[i];
        var fit = Anchors.Check(c, b?.Text, out int at);
        if (c.Accepted != null || c.Replacement == null || b == null || fit == Anchors.Fit.Gone) return;
        var old = c.Quote ?? b.Text;
        if (fit == Anchors.Fit.Changed &&
            w.Ask($"The row has changed since this was suggested. It now reads:\n\n{b.Text}\n\nReplace “{old}” with “{c.Replacement}” anyway?",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        w.Mark();
        b.Runs = Anchors.Replace(b.Runs, at, old, c.Replacement);
        if (w._views.TryGetValue(b.Id, out var v)) w.LoadBox(v);
        Decide(c, true);
    }

    internal void Reject(Comment c)
    {
        if (c.Accepted != null) return;
        w.Mark();
        Decide(c, false);
    }

    void Decide(Comment c, bool accepted)
    {
        c.Accepted = accepted;
        c.Resolved = true;
        c.ModifiedAt = DateTimeOffset.UtcNow;
        w.Commit();
        w.RenderRows();
        RenderReview();
    }
}
