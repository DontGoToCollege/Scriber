using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Scriber;

/// <summary>Keeps work from being lost or silently overwritten: what was last seen on disk, the question when a file
/// changed underneath, dated backups and their restore list, and files opened from a temporary folder.</summary>
sealed class FileSafety(MainWindow w)
{
    internal Func<ConflictChoice>? _smokeConflict; // the self-check's answer
    string? _seen;     // stamp of the open file or draft as Scriber last read or wrote it
    string? _backedUp; // the file already kept as it was before this session's first change to it
    bool _conflict;    // it changed underneath, and no choice has been made yet

    /// <summary>All of the above, for a tab to keep while another is on screen.</summary>
    public (string? Seen, string? BackedUp, bool Conflict) State
    {
        get => (_seen, _backedUp, _conflict);
        set => (_seen, _backedUp, _conflict) = value;
    }

    /// <summary>The outline on screen was just read from <paramref name="file"/> (or is new).</summary>
    public void Opened(string? file, string? seen)
    {
        _backedUp = null;
        _conflict = false;
        _seen = seen ?? StampOf(file);
    }

    static string? StampOf(string? file)
    {
        try
        {
            return file != null && File.Exists(file) ? DocFile.Stamp(File.ReadAllBytes(file)) : null;
        }
        catch (Exception ex)
        {
            PortablePaths.Log("not read: " + ex.Message);
            return null; // unknown counts as changed, so the next save asks
        }
    }

    /// <summary>Someone else wrote the file since Scriber last read or wrote it.</summary>
    public bool Changed(string target) => File.Exists(target) && DocFile.Stamp(File.ReadAllBytes(target)) != _seen;

    /// <summary>Writes the outline, keeping the file as it was before the first change.</summary>
    public void Write(string target)
    {
        // by name, so Save as to another file doesn't count as that file's backup
        if (_backedUp != target && File.Exists(target))
        {
            BackUp(target);
            _backedUp = target;
        }
        _seen = DocFile.Save(w._doc, target);
        _conflict = false;
    }

    /// <summary>Keeps the file as a version, if there is one. Throws when it can't.</summary>
    public void BackUp(string file)
    {
        if (File.Exists(file)) w._backups.Add(file, File.ReadAllBytes(file));
    }

    /// <summary>The name backups of the outline on screen go under.</summary>
    string Name => w._path ?? w._draft ?? Path.Combine(PortablePaths.UnsavedDir, "Untitled");

    /// <summary>Keeps what's on screen before it is thrown away.</summary>
    public void KeepMine()
    {
        try
        {
            w._backups.Add(Name, DocFile.Bytes(w._doc));
        }
        catch (Exception ex)
        {
            PortablePaths.Log("not backed up: " + ex.Message);
        }
    }

    /// <summary>A name in the folder that no file and no other window has yet, claimed for this one.</summary>
    public string FreeName(string folder, string stem)
    {
        for (int n = 1; ; n++)
        {
            var file = Path.Combine(folder, (n == 1 ? stem : $"{stem} {n}") + AppInfo.FileExtension);
            if (!File.Exists(file) && !w.Tabs.Holds(file) && w._instances.Claim(file)) return file;
        }
    }

    /// <summary>Never overwrites silently. Asks once; after "Not now" only Ctrl+S or leaving the outline asks again.</summary>
    public bool Resolve(string target, bool asked)
    {
        bool told = _conflict;
        _conflict = true; // set first: timers keep running while the question is up
        w.SetStatus("⚠ Not saved: the file changed on disk. Press Ctrl+S to choose.", true);
        if (told && !asked) return false;
        var name = Path.GetFileName(target);
        var choice = !w._smoke ? ConflictDialog.Show(w.IsVisible ? w : null, name)
            : _smokeConflict?.Invoke() ?? throw new InvalidOperationException("A conflict came up during the self-check: " + name);
        switch (choice)
        {
            case ConflictChoice.KeepCopy:
                var copy = FreeName(Path.GetDirectoryName(Path.GetFullPath(target))!, Path.GetFileNameWithoutExtension(target) + " (my copy)");
                w._files.Write(copy); // first: if it fails, nothing has moved
                w._files.MoveTo(copy);
                w.Toast($"Yours is saved as {Path.GetFileName(copy)}");
                return true;
            case ConflictChoice.TakeDisk:
                var theirs = DocFile.Load(target, out var seen); // read it before anything is let go
                w._backups.Add(target, DocFile.Bytes(w._doc));
                w.LoadDocument(theirs, w._path, w._draft, seen, sameOutline: true);
                w.Toast("Loaded the version on disk. Yours is in File > Restore a version.");
                return true;
            case ConflictChoice.Overwrite:
                BackUp(target);
                w._files.Write(target);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Reads a backup to put back, after backing up what is there now. Null when that can't be done.</summary>
    public Doc? ReadVersion(string backup)
    {
        try
        {
            var old = DocFile.Load(backup); // read first: making room for the new backups could prune this one
            BackUp(Name);
            w._backups.Add(Name, DocFile.Bytes(w._doc));
            return old;
        }
        catch (Exception ex)
        {
            w.Ask($"Could not restore that version:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
    }

    /// <summary>File > Restore a version.</summary>
    public MenuItem RestoreMenu(Func<string, string?, Action, MenuItem> item)
    {
        var versions = new MenuItem { Header = "Restore a version" };
        foreach (var v in w._backups.For(Name))
        {
            var backup = v.Path;
            versions.Items.Add(item($"{v.At:ddd d MMM yyyy, HH:mm:ss}", null, () => w.RestoreVersion(backup)));
        }
        versions.Items.Add(item("Other backups…", null, () =>
        {
            var dlg = new OpenFileDialog { Title = "Restore a version", Filter = "Scriber outline (*.scriber)|*.scriber" };
            if (Directory.Exists(w._backups.Dir)) dlg.InitialDirectory = w._backups.Dir;
            if (dlg.ShowDialog(w) == true) w.RestoreVersion(dlg.FileName);
        }));
        return versions;
    }

    /// <summary>An email attachment or a file inside a zip: edits saved there would vanish with the temporary folder,
    /// so it opens as an unsaved outline (autosaved by Scriber) and asks for a safe place.</summary>
    public void OpenTemporary(Doc d, string name)
    {
        w.LoadDocument(d, null, null);
        w.SetStatus("⚠ Opened from a temporary folder: save it somewhere safe.", true);
        w.Touch(); // Scriber keeps its own copy whatever the answer
        w.Later(() =>
        {
            if (w._doc != d) return; // another tab came up first: Save as must not save that one
            if (w.Ask($"{name} was opened from a temporary folder (such as an email attachment or a zip file), which can be " +
                      "emptied at any time.\n\nSave it somewhere safe now?\n\nNo keeps it as an unsaved outline in Scriber's own folder.",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                w._files.SaveAs(name);
        });
    }
}
