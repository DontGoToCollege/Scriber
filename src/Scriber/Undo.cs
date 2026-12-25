namespace Scriber;

/// <summary>Undo and redo: making steps, going back and forth, and grouping changes into one step.</summary>
public partial class MainWindow
{
    // Undo keeps only what each step changed. _committed is the document as of the last step.
    internal Snapshot _committed = Snapshot.Empty;
    internal readonly List<Step> _undo = new(), _redo = new();
    bool _inStep;                    // several changes that undo as one step

    Snapshot Core() => Snapshot.Take(_doc, _committed);

    /// <summary>Something changed: autosave soon (and make typing an undo step when it pauses).</summary>
    internal void Touch()
    {
        _dirty = true;
        Words.Queue();
        Side.Queue();
        if (!_statusError) SetStatus("Saving…", false);
        _idle.Stop();
        _idle.Start();
    }

    /// <summary>Whatever changed since the last step (typing, or a change between Mark and Commit) becomes a step.</summary>
    internal void CommitTyping()
    {
        if (!_loading) RowText.ApplyTyped(); // first: what was typed belongs to this outline
        if (_inStep) return;
        var now = Core();
        var step = Step.Between(_committed, now);
        _committed = now;
        if (step == null) return;
        _undo.Add(step);
        if (_undo.Count > 150) _undo.RemoveAt(0);
        _redo.Clear();
        UpdateHistoryButtons();
        if (step.NewHead != null) Tabs.Strip(); // an unsaved outline's tab is named after its title
    }

    /// <summary>Call before a change; Commit() after it.</summary>
    internal void Mark()
    {
        CommitTyping();
        if (!_inStep) Branch.Remember();
    }

    internal void Commit()
    {
        Branch.Keep();
        CommitTyping();
        Touch();
    }

    internal void Undo() => Move(_undo, _redo, true);

    internal void Redo() => Move(_redo, _undo, false);

    void Move(List<Step> from, List<Step> to, bool back)
    {
        CommitTyping();
        if (from.Count == 0) return;
        var step = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(step);
        Restore(step.Apply(_committed, back));
    }

    /// <summary>Folding and unfolding is saved with the file but is not an undo step.</summary>
    void FoldChange(Action change)
    {
        change();
        Touch();
        RenderRows();
        bool Hidden(string id) => Index(id) is var i and >= 0 && OutlineTree.Shown(_doc.Blocks, i) != i;
        if (_active != null && _selected.Append(_active).Any(Hidden)) FocusRow(_active);
    }

    void Restore(Snapshot to)
    {
        var before = _doc;
        _doc = to.ToDoc(_doc, _committed);
        _committed = to;
        var target = History.Target(before, _doc);
        if (target is { } t)
        {
            _active = t.Id;
            OutlineTree.Reveal(_doc.Blocks, Index(t.Id));
        }
        else if (Index(_active) < 0) _active = _doc.Blocks[0].Id;
        _selected.Clear();
        _selected.Add(_active!);
        RenderRows();
        Review.Restored(before, _doc);
        Review.RenderReview();
        SyncViewControls();
        UpdateHistoryButtons();
        Touch();
        if (target is not { } at)
        {
            FocusRow(_active!, Caret.Keep);
            return;
        }
        Rows.UpdateLayout(); // so the row's new place is known before scrolling to it
        FocusRow(at.Id);
        var v = _views[at.Id];
        v.Box.CaretPosition = at.Caret < 0 ? v.Box.Document.ContentEnd : RowText.PointerAt(v.Box.Document, at.Caret);
        v.Root.BringIntoView();
    }

    internal void UpdateHistoryButtons()
    {
        UndoButton.IsEnabled = _undo.Count > 0;
        RedoButton.IsEnabled = _redo.Count > 0;
    }

    /// <summary>Changes that undo as one step (Mark is skipped inside).</summary>
    void InStep(Action change)
    {
        Mark();
        _inStep = true;
        try
        {
            change();
        }
        finally
        {
            _inStep = false;
        }
        Commit();
        RenderRows();
    }
}
