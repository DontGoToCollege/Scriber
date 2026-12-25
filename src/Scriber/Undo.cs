using System.Windows.Media;

namespace Scriber;

/// <summary>Undo and redo: whole-document snapshots, and grouping changes into one step.</summary>
public partial class MainWindow
{
    // Undo keeps whole-document snapshots (JSON), like 2.x. _committed is the state at the last undo step.
    string _committed = "";
    readonly List<string> _undo = new(), _redo = new();
    bool _inStep;                    // several changes that undo as one step

    string Core() => DocFile.ToJson(_doc);

    /// <summary>Something changed: autosave soon (and make typing an undo step when it pauses).</summary>
    internal void Touch()
    {
        _dirty = true;
        if (Status.Foreground != Brushes.Firebrick) SetStatus("Saving…", false);
        _idle.Stop();
        _idle.Start();
    }

    /// <summary>Typing since the last undo step becomes an undo step of its own.</summary>
    void CommitTyping()
    {
        var now = Core();
        if (now == _committed) return;
        PushUndo(_committed);
        _committed = now;
    }

    /// <summary>Call before a change; Commit() after it.</summary>
    internal void Mark()
    {
        if (_inStep) return;
        CommitTyping();
        PushUndo(_committed);
    }

    internal void Commit()
    {
        _committed = Core();
        Touch();
        UpdateHistoryButtons();
    }

    void PushUndo(string snapshot)
    {
        if (_undo.Count == 0 || _undo[^1] != snapshot) _undo.Add(snapshot);
        if (_undo.Count > 150) _undo.RemoveAt(0);
        _redo.Clear();
        UpdateHistoryButtons();
    }

    internal void Undo()
    {
        CommitTyping();
        var cur = Core();
        while (_undo.Count > 0 && _undo[^1] == cur) _undo.RemoveAt(_undo.Count - 1);
        if (_undo.Count == 0) return;
        _redo.Add(cur);
        var s = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Restore(s);
    }

    internal void Redo()
    {
        CommitTyping();
        if (_redo.Count == 0) return;
        _undo.Add(Core());
        var s = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Restore(s);
    }

    void Restore(string json)
    {
        _doc = DocFile.FromJson(json);
        _committed = Core();
        _active = _doc.Blocks[Math.Clamp(_anchor, 0, _doc.Blocks.Count - 1)].Id;
        _selected.Clear();
        _selected.Add(_active);
        RenderRows();
        Review.RenderReview();
        SyncViewControls();
        UpdateHistoryButtons();
        Touch();
        FocusRow(_active);
    }

    void UpdateHistoryButtons()
    {
        UndoButton.IsEnabled = _undo.Count > 0 || Core() != _committed;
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
