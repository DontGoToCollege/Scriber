using System.ComponentModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace Scriber;

/// <summary>The document and its file: start, open, autosave, save, unsaved drafts and closing.</summary>
public partial class MainWindow
{
    // ---------- documents and files ----------

    void StartWith(string? file)
    {
        var last = _settings.LastDocument;
        if (file != null && OpenPath(file)) return;
        if (file == null && last != null && File.Exists(last) && OpenPath(last)) return;
        LoadDocument(Doc.New(), null, null);
    }

    internal void LoadDocument(Doc d, string? path, string? draft)
    {
        _idle.Stop();
        _doc = d;
        _path = path;
        _draft = draft;
        _dirty = false;
        _warnedSaveFailure = false;
        _undo.Clear();
        _redo.Clear();
        _committed = Core();
        _active = d.Blocks[0].Id;
        _selected.Clear();
        _selected.Add(_active);
        _anchor = 0;
        Review.ResetReviewState();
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

    static bool IsEmpty(Doc d) => d.Comments.Count == 0 && d.Blocks.All(b => b.Text.Trim().Length == 0);

    void NewDocument()
    {
        if (ConfirmLeave()) LoadDocument(Doc.New(), null, null);
    }

    const string OpenFilter = "Outlines (*.scriber, *.notepack, *.html)|*.scriber;*.notepack;*.json;*.html;*.htm|" +
                              "Scriber outline (*.scriber)|*.scriber|All files (*.*)|*.*";

    void OpenDialog()
    {
        var dlg = new OpenFileDialog { Title = "Open outline", Filter = OpenFilter };
        if (_path != null) dlg.InitialDirectory = Path.GetDirectoryName(_path);
        if (dlg.ShowDialog(this) != true || !ConfirmLeave()) return;
        OpenPath(dlg.FileName);
    }

    /// <summary>Opens a .scriber file in place of the current one (call ConfirmLeave first). Older files (.notepack,
    /// 1.x/2.x .html) are imported as a new unsaved document, so they are never overwritten with the new format.</summary>
    internal bool OpenPath(string file)
    {
        Doc d;
        try
        {
            d = DocFile.Load(file);
        }
        catch (Exception ex)
        {
            if (_smoke) throw;
            Ask($"Could not open {Path.GetFileName(file)}:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        var dir = Path.GetDirectoryName(Path.GetFullPath(file));
        if (string.Equals(dir, Path.GetFullPath(PortablePaths.UnsavedDir), StringComparison.OrdinalIgnoreCase))
            LoadDocument(d, null, file);
        else if (Path.GetExtension(file).Equals(AppInfo.FileExtension, StringComparison.OrdinalIgnoreCase))
            LoadDocument(d, file, null);
        else
        {
            LoadDocument(d, null, null);
            Touch();
            Toast($"Imported {Path.GetFileName(file)}. Save it to keep it as a Scriber file.");
        }
        return true;
    }

    /// <summary>Before another document takes this one's place: nothing may be lost without asking.</summary>
    bool ConfirmLeave()
    {
        CommitTyping();
        AutoSave();
        if (_path == null && !IsEmpty(_doc))
        {
            var r = Ask("Save this outline as a file first?\n\nNo throws it away.", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return false;
            if (r == MessageBoxResult.Yes) return SaveAs();
            DeleteDraft();
            return true;
        }
        if (_dirty)
            return Ask("The latest changes could not be saved. Close this outline anyway and lose them?",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        return true;
    }

    /// <summary>Saves to the open file (or the unsaved draft) when there are changes. Says clearly when it fails.</summary>
    bool AutoSave()
    {
        if (!_dirty) return true;
        var target = _path;
        if (target == null)
        {
            if (_draft == null)
            {
                Directory.CreateDirectory(PortablePaths.UnsavedDir);
                _draft = Path.Combine(PortablePaths.UnsavedDir, $"Untitled {DateTime.Now:yyyy-MM-dd HHmmss}{AppInfo.FileExtension}");
                _settings.AddRecent(_draft);
                _settings.LastDocument = _draft;
                _settings.Save();
            }
            target = _draft;
        }
        try
        {
            DocFile.Save(_doc, target);
            _dirty = false;
            _warnedSaveFailure = false;
            SetStatus(_path != null ? "Saved" : "Draft (not saved as a file yet)", false);
            return true;
        }
        catch (Exception ex)
        {
            if (_smoke) throw;
            PortablePaths.Log("save failed: " + ex);
            SetStatus("⚠ Not saved: " + ex.Message, true);
            if (!_warnedSaveFailure)
            {
                _warnedSaveFailure = true;
                Ask($"Scriber could not save {Path.GetFileName(target)}:\n\n{ex.Message}\n\nYour changes are still on screen. " +
                    "Use File > Save as to save them somewhere else.", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return false;
        }
    }

    bool SaveNow()
    {
        CommitTyping();
        if (_path == null) return SaveAs();
        _dirty = true;
        _warnedSaveFailure = false;
        return AutoSave();
    }

    bool SaveAs()
    {
        CommitTyping();
        var dlg = new SaveFileDialog
        {
            Title = "Save outline", Filter = "Scriber outline (*.scriber)|*.scriber", DefaultExt = AppInfo.FileExtension,
            AddExtension = true, FileName = SafeName(_doc.Title) + AppInfo.FileExtension,
        };
        if (_path != null) dlg.InitialDirectory = Path.GetDirectoryName(_path);
        return dlg.ShowDialog(this) == true && SaveTo(dlg.FileName);
    }

    internal bool SaveTo(string file)
    {
        try
        {
            DocFile.Save(_doc, file);
        }
        catch (Exception ex)
        {
            if (_smoke) throw;
            SetStatus("⚠ Not saved: " + ex.Message, true);
            Ask($"Could not save {Path.GetFileName(file)}:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        DeleteDraft();
        _path = file;
        _dirty = false;
        _settings.AddRecent(file);
        _settings.LastDocument = file;
        _settings.Save();
        UpdateTitle();
        SetStatus("Saved", false);
        return true;
    }

    void DeleteDraft()
    {
        if (_draft == null) return;
        try
        {
            File.Delete(_draft);
        }
        catch (Exception ex)
        {
            PortablePaths.Log("draft not deleted: " + ex.Message);
        }
        _settings.Recent.Remove(_draft);
        if (_settings.LastDocument == _draft) _settings.LastDocument = null;
        _draft = null;
    }

    static string SafeName(string title)
    {
        var s = Regex.Replace(title ?? "", @"[\\/:*?""<>|]+", "-").Trim().Trim('.');
        return s.Length == 0 ? "outline" : s;
    }

    void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_smoke) return;
        CommitTyping();
        if (!AutoSave() && Ask("The latest changes could not be saved. Close anyway and lose them?",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        _settings.ReviewerName = NameBox.Text.Trim();
        WindowFrame.SavePlacement(this, _settings);
    }
}
