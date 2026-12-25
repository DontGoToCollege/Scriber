using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace Scriber;

/// <summary>The outline's file: new, open, autosave, save and unsaved drafts.</summary>
sealed class DocumentFiles(MainWindow w)
{
    internal const string OpenFilter = "Outlines and text (*.scriber, *.notepack, *.html, *.md, *.txt)|*.scriber;*.notepack;*.json;*.html;*.htm;*.md;*.markdown;*.txt|" +
                                       "Scriber outline (*.scriber)|*.scriber|All files (*.*)|*.*";

    /// <summary>A file an outline was imported from, now or in an earlier run: nothing is ever written over it.</summary>
    internal bool IsSource(string file) =>
        (w._settings.Imported ?? "").Split('|').Contains(Path.GetFullPath(file), StringComparer.OrdinalIgnoreCase);

    int _failures;      // saves that failed in a row
    bool _discardDraft; // the user chose to throw the draft away

    /// <summary>For a tab to keep while another is on screen.</summary>
    public int Failures { get => _failures; set => _failures = value; }

    /// <summary>Another document is about to take this one's place on screen.</summary>
    public void Replacing()
    {
        if (_discardDraft) DeleteDraft(); // thrown away by choice, and only now that something takes its place
        _discardDraft = false;
        _failures = 0;
    }

    static bool IsEmpty(Doc d) => d.Comments.Count == 0 && d.Blocks.All(b => b.Text.Trim().Length == 0);

    public void OpenDialog()
    {
        var dlg = new OpenFileDialog { Title = "Open outline", Filter = OpenFilter };
        if (w._path != null) dlg.InitialDirectory = Path.GetDirectoryName(w._path);
        if (dlg.ShowDialog(w) == true) w.Tabs.Open(dlg.FileName);
    }

    /// <summary>Opens a .scriber file in place of the current one (from outside, use Tabs.Open). Older files (.notepack,
    /// 1.x/2.x .html) are imported as a new unsaved document, so they are never overwritten with the new format.</summary>
    public bool OpenPath(string file)
    {
        if (w.Tabs.Holds(file)) return false; // never a second writer
        if (!w._instances.Claim(file))
        {
            if (!w._instances.ShowOther(file)) // held by a copy with no window to bring forward
                w.Later(() => w.Ask($"{Path.GetFileName(file)} was not opened: another copy of Scriber has it, but that copy has no " +
                                    "window to show (it may be stuck).\n\nEnd Scriber in Task Manager or restart the PC, then open the file again.",
                    MessageBoxButton.OK, MessageBoxImage.Warning));
            _discardDraft = false;
            return false;
        }
        Doc d;
        string seen;
        try
        {
            d = DocFile.Load(file, out seen);
        }
        catch (Exception ex)
        {
            w._instances.KeepOnly(w._path ?? w._draft);
            _discardDraft = false;
            if (w._smoke) throw;
            w.Ask($"Could not open {Path.GetFileName(file)}:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        var dir = Path.GetDirectoryName(Path.GetFullPath(file));
        // anything that isn't a .scriber is imported, wherever it lies: it becomes a new outline and is never written to
        if (!Path.GetExtension(file).Equals(AppInfo.FileExtension, StringComparison.OrdinalIgnoreCase))
        {
            w._settings.AddImported(Path.GetFullPath(file));
            w.LoadDocument(d, null, null);
            w.Touch();
            w.Toast($"Imported {Path.GetFileName(file)}. Save it to keep it as a Scriber file.");
        }
        else if (string.Equals(dir, Path.GetFullPath(PortablePaths.UnsavedDir), StringComparison.OrdinalIgnoreCase))
            w.LoadDocument(d, null, file, seen);
        else if (string.Equals(dir, Path.GetFullPath(w._backups.Dir), StringComparison.OrdinalIgnoreCase))
        {
            w.LoadDocument(d, null, null); // a backup is never written to
            w.Touch();
            w.Toast("Opened a backup as a new outline. Save it to keep it.");
        }
        else if (PortablePaths.IsTemporary(file)) w._safety.OpenTemporary(d, Path.GetFileName(file));
        else
            w.LoadDocument(d, file, null, seen);
        return true;
    }

    /// <summary>What was typed in Review and never posted is in no file: ask before it goes.</summary>
    public bool ConfirmUnposted() => !w.Review.Unposted || w.Ask(
        "A comment, reply or suggestion you typed hasn't been posted.\n\nClose anyway and lose it?",
        MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    /// <summary>Before this document leaves its tab for good: nothing may be lost without asking.</summary>
    public bool ConfirmLeave()
    {
        _discardDraft = false;
        w.CommitTyping();
        if (!ConfirmUnposted()) return false;
        AutoSave(true);
        if (w._path == null && !IsEmpty(w._doc))
        {
            var r = w.Ask("Save this outline as a file first?\n\nNo throws it away.", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return false;
            if (r == MessageBoxResult.Yes) return SaveAs();
            w._safety.KeepMine();
            _discardDraft = true;
            return true;
        }
        if (w._dirty)
        {
            if (w.Ask("The latest changes could not be saved. Close this outline anyway and lose them?",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
            w._safety.KeepMine();
        }
        return true;
    }

    /// <summary>Saves to the open file (or the unsaved draft) when there are changes. Says clearly when it fails.</summary>
    public bool AutoSave(bool asked = false)
    {
        if (!w._dirty) return true;
        var target = w._path;
        try
        {
            if (target == null)
            {
                if (w._draft == null)
                {
                    Directory.CreateDirectory(PortablePaths.UnsavedDir);
                    w._draft = w._safety.FreeName(PortablePaths.UnsavedDir, $"Untitled {DateTime.Now:yyyy-MM-dd HHmmss}");
                    w._settings.AddRecent(w._draft);
                    w._settings.LastDocument = w._draft;
                    w.Tabs.Remember();
                    w._settings.Save();
                }
                target = w._draft;
            }
            if (w._safety.Changed(target)) return w._safety.Resolve(target, asked);
            Write(target);
            return true;
        }
        catch (Exception ex)
        {
            if (_failures++ == 0) PortablePaths.Log("save failed: " + ex); // the timer retries every few seconds
            w.SetStatus("⚠ Not saved: " + ex.Message, true);
            // one failure is often a sync or virus scanner holding the file for a moment
            if (_failures == 2)
            {
                w.Ask($"Scriber could not save {Path.GetFileName(target)}:\n\n{ex.Message}\n\nYour changes are still on screen. " +
                    "Use File > Save as to save them somewhere else.", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return false;
        }
    }

    public void Write(string target)
    {
        w._safety.Write(target);
        w._dirty = false;
        _failures = 0;
        w.SetStatus(w._path != null ? "Saved" : "Draft (not saved as a file yet)", false);
    }

    /// <summary>The outline on screen now lives in <paramref name="file"/>, just written.</summary>
    public void MoveTo(string file)
    {
        w._instances.KeepOnly(file);
        if (w._path != null) w._path = file;
        else w._draft = file;
        w._settings.AddRecent(file);
        w._settings.LastDocument = file;
        w.Tabs.Remember();
        w._settings.Save();
        w.UpdateTitle();
    }

    public bool SaveNow()
    {
        w.CommitTyping();
        if (w._path == null) return SaveAs();
        w._dirty = true;
        _failures = Math.Min(_failures, 1); // asked for by hand: a save that keeps failing says so again
        return AutoSave(true);
    }

    public bool SaveAs(string? name = null)
    {
        w.CommitTyping();
        var dlg = new SaveFileDialog
        {
            Title = "Save outline", Filter = "Scriber outline (*.scriber)|*.scriber", DefaultExt = AppInfo.FileExtension,
            AddExtension = true, FileName = name ?? SafeName(w._doc.Title) + AppInfo.FileExtension,
        };
        if (w._path != null) dlg.InitialDirectory = Path.GetDirectoryName(w._path);
        else if (name != null) dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return dlg.ShowDialog(w) == true && SaveTo(dlg.FileName);
    }

    public bool SaveTo(string file)
    {
        if (w.Tabs.Holds(file))
        {
            w.Ask($"{Path.GetFileName(file)} is open in another tab. Close that tab first, or use another name.",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (TextImport.Is(file) || IsSource(file))
        {
            w.Ask($"{Path.GetFileName(file)} was not written. Save the outline as a .scriber file under its own name.",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        if (!w._instances.Claim(file))
        {
            w.Ask($"{Path.GetFileName(file)} is open in another Scriber window. Close it there first, or use another name.",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        try
        {
            // an old saved page holds an outline, also one that was never opened here
            if (DocFile.IsSavedPage(file)) throw new IOException("It is an old saved page with an outline in it. Save under another name, as a .scriber file.");
            w._safety.BackUp(file); // whatever it replaces
            w._safety.Write(file);
        }
        catch (Exception ex)
        {
            w._instances.KeepOnly(w._path ?? w._draft);
            w.SetStatus("⚠ Not saved: " + ex.Message, true);
            w.Ask($"Could not save {Path.GetFileName(file)}:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        // saved onto the draft itself: there's nothing left over to delete
        if (w._draft != null && Path.GetFullPath(w._draft).Equals(Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase)) w._draft = null;
        DeleteDraft(file);
        w._path = file;
        w._instances.KeepOnly(file);
        w._dirty = false;
        _failures = 0;
        w._settings.AddRecent(file);
        w._settings.LastDocument = file;
        w.Tabs.Remember();
        w._settings.Save();
        w.UpdateTitle();
        w.SetStatus("Saved", false);
        return true;
    }

    /// <summary>Backs the draft up as it is on disk, then deletes it. One that can't be backed up stays.</summary>
    /// <param name="saved">The file just written, which may be the draft itself by another path.</param>
    void DeleteDraft(string? saved = null)
    {
        if (w._draft == null) return;
        try
        {
            if (File.Exists(w._draft) && (saved == null || !SameFile(w._draft, saved)))
            {
                w._safety.BackUp(w._draft);
                File.Delete(w._draft);
            }
            w._settings.Forget(w._draft);
        }
        catch (Exception ex)
        {
            PortablePaths.Log("draft not deleted: " + ex.Message);
        }
        w._draft = null;
    }

    /// <summary>Whether two paths lead to one file (a junction, a mapped drive): holding one shuts out the other.
    /// Anyone else holding the second also counts, so in doubt nothing is deleted.</summary>
    static bool SameFile(string held, string other)
    {
        using var first = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            using var second = File.OpenRead(other);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    internal static string SafeName(string title)
    {
        var s = Regex.Replace(title ?? "", @"[\\/:*?""<>|]+", "-").Trim().Trim('.');
        return s.Length == 0 ? "outline" : s;
    }
}
