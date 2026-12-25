using System.ComponentModel;
using System.IO;
using System.Windows;

namespace Scriber;

/// <summary>Putting a document on screen, at start-up too, and closing. The file work is in DocumentFiles.</summary>
public partial class MainWindow
{
    // ---------- documents and files ----------

    void StartWith(string? file)
    {
        // a file opened while another window runs leaves the saved tabs to that one, but never drops unsaved ones
        Tabs.Restore(draftsOnly: file != null && !_instances.First);
        if (file != null) Tabs.Open(file);
        if (Tabs.Untouched) LoadDocument(Doc.New(), null, null);
    }

    /// <param name="sameOutline">The open outline read again: unsent comments, replies and edits stay.</param>
    internal void LoadDocument(Doc d, string? path, string? draft, string? seen = null, bool sameOutline = false)
    {
        _idle.Stop();
        _files.Replacing();
        _instances.KeepOnly(path ?? draft);
        if ((path ?? draft) is { } held) _instances.Claim(held);
        _doc = d;
        _path = path;
        _draft = draft;
        _dirty = false;
        _safety.Opened(path ?? draft, seen);
        _undo.Clear();
        _redo.Clear();
        _committed = Core();
        _active = d.Blocks[0].Id;
        _selected.Clear();
        _selected.Add(_active);
        _anchor = 0;
        Branch.Reset(sameOutline ? Branch.Root : null);
        if (!sameOutline) Review.ResetReviewState();
        RenderRows();
        Review.RenderReview();
        SyncViewControls();
        FocusRow(_active, Caret.Start);  // so typing or pasting works without a click first
        UpdateHistoryButtons();
        UpdateTitle();
        SetStatus(path != null ? "Saved" : draft != null ? "Draft (not saved as a file yet)" : "", false);
        if (path != null) _settings.AddRecent(path);
        _settings.LastDocument = path ?? draft;
        Tabs.Remember();
        _settings.Save();
        if (FindBar.Visibility == Visibility.Visible) Find.UpdateFind();
    }

    /// <summary>Puts a backup's content in the open outline, after backing up what is there now. One undo step.</summary>
    internal bool RestoreVersion(string backup)
    {
        CommitTyping();
        if (_safety.ReadVersion(backup) is not { } old) return false;
        var to = Snapshot.Take(old, _committed);
        if (Step.Between(_committed, to) is { } step)
        {
            _undo.Add(step);
            _redo.Clear();
            Restore(to);
        }
        return _files.AutoSave(true);
    }

    void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_smoke) return;
        if (!Tabs.SaveAll() || Tabs.Arriving > 0) // a file another start handed over keeps the window open
        {
            e.Cancel = true;
            return;
        }
        _settings.Closing(_path ?? _draft);
        WindowFrame.SavePlacement(this, _settings);
    }
}
