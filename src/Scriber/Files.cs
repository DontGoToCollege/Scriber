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
        var last = _settings.LastDocument;
        if (file != null && _files.OpenPath(file)) return;
        if (file == null && last != null && File.Exists(last) && _files.OpenPath(last)) return;
        LoadDocument(Doc.New(), null, null);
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
        CommitTyping();
        if (!_files.AutoSave(true))
        {
            if (Ask("The latest changes could not be saved. Close anyway and lose them?", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            _safety.KeepMine();
        }
        _settings.Closing(_path ?? _draft);
        WindowFrame.SavePlacement(this, _settings);
    }
}
