using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Scriber;

/// <summary>Self-check: opening, saving, drafts and backups.</summary>
sealed partial class SelfTest
{
    void CheckFiles()
    {
        var dir = Path.Combine(_dir, "files");
        Directory.CreateDirectory(dir);
        CheckSafeWrite(dir);
        CheckBackups(dir);
        CheckChangedOnDisk(dir);
        CheckWindows(dir);
        CheckTypingSaves(dir);
        CheckTemporary(dir);
        CheckFileType(dir);
        CheckTestCopy(dir);
    }

    // what a --test copy does differently; that its window takes no focus is for a real start to show
    void CheckTestCopy(string dir)
    {
        var name = w._instances.Prefix + "-t";
        var file = Path.Combine(dir, "test copy.scriber");
        Instances Copy(bool test, string folder) => new(Instances.PrefixFor(name, test, folder)) { Patience = TimeSpan.Zero, Quiet = test };
        using var usual = Copy(false, @"C:\a");
        using var test = Copy(true, @"C:\a");
        Check(usual.Claim(file) && usual.Join(false) && !test.ShowOther(file) && test.Claim(file) && test.Join(false),
              "a test copy neither forwards to nor answers a usual one");
        using var twin = Copy(true, @"c:\A");
        using var elsewhere = Copy(true, @"C:\b");
        Check(twin.ShowOther(file) && !twin.Join(false) && !elsewhere.ShowOther(file) && elsewhere.Join(false),
              "only test copies from the same folder find each other");

        FileType.Locked = true;
        try
        {
            var menu = new System.Windows.Controls.ContextMenu();
            FileType.AddMenuItems(menu, (text, _, _) => new System.Windows.Controls.MenuItem { Header = text });
            Check(menu.Items.Count > 0 && menu.Items.Cast<System.Windows.Controls.MenuItem>().All(i => !i.IsEnabled),
                  "a test copy greys out the registry choices");
        }
        finally
        {
            FileType.Locked = false;
        }

        // the window is made but never shown
        var window = new Window { ShowActivated = false };
        var made = false;
        WindowFrame.ApplyPlacement(window, new Settings { Maximized = true });
        window.SourceInitialized += (_, _) => made = true;
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        Check(made && window.WindowState == WindowState.Normal, "a window that takes no focus is not maximized");
        window.Close();
    }

    static Doc DocOf(string text) => new() { Blocks = { new Block { Runs = { new TextRun { Text = text } } } } };

    static string TextOf(string file) => DocFile.Load(file).Blocks[0].Text;

    void CheckBackups(string dir)
    {
        // a full list is pruned: newest kept, per outline and in all, and nothing that isn't ours is touched
        var folder = Path.Combine(dir, "prune");
        Directory.CreateDirectory(folder);
        var mine = Path.Combine(folder, "my own notes.scriber");
        File.WriteAllText(mine, "keep");
        var few = new Backups(folder, perFile: 3, inAll: 5);
        var a = Path.Combine(dir, "a.scriber");
        var b = Path.Combine(dir, "b.scriber");
        var bytes = new byte[0];
        for (int i = 1; i <= 6; i++) few.Add(a, bytes = DocFile.Bytes(DocOf("a" + i)));
        few.Add(a, bytes);
        Check(few.For(a).Select(e => TextOf(e.Path)).SequenceEqual(new[] { "a6", "a5", "a4" }), "a full backup list drops the oldest and skips repeats");
        for (int i = 1; i <= 3; i++) few.Add(b, DocFile.Bytes(DocOf("b" + i)));
        Check(few.For(b).Count == 3 && few.For(a).Count == 2 && File.ReadAllText(mine) == "keep", "the total cap holds and only Scriber's backups are deleted");
        var tiny = new Backups(folder, maxBytes: 1);
        tiny.Add(a, DocFile.Bytes(DocOf("last")));
        Check(tiny.For(a).Count == 1 && tiny.For(b).Count == 0 && File.Exists(mine), "the size cap keeps the newest");

        var file = Path.Combine(dir, "kept.scriber");
        DocFile.Save(DocOf("as opened"), file);
        w.LoadDocument(DocFile.Load(file), file, null);
        foreach (var text in new[] { "first change", "second change" })
        {
            w._doc.Blocks[0].Runs = DocOf(text).Blocks[0].Runs;
            w.Touch();
            w._files.AutoSave();
        }
        var kept = w._backups.For(file);
        Check(kept.Count == 1 && TextOf(kept[0].Path) == "as opened", "the file is backed up before the first change");
        Check(w.RestoreVersion(kept[0].Path) && TextOf(file) == "as opened" && w._path == file &&
              w._backups.For(file).Any(e => TextOf(e.Path) == "second change"), "restore backs up the current state first");
        w.Undo();
        Check(w._doc.Blocks[0].Text == "second change", "a restore can be undone");
        Check(w._safety.RestoreMenu((text, _, _) => new System.Windows.Controls.MenuItem { Header = text }).Items.Count == w._backups.For(file).Count + 1,
              "the restore menu lists every backup");

        var other = Path.Combine(dir, "overwritten.scriber");
        DocFile.Save(DocOf("about to be replaced"), other);
        w._files.SaveTo(other);
        Check(w._backups.For(other).Any(e => TextOf(e.Path) == "about to be replaced"), "Save as backs up what it replaces");
    }

    void CheckChangedOnDisk(string dir)
    {
        var file = Path.Combine(dir, "shared.scriber");
        var asked = 0;
        var choice = ConflictChoice.NotNow;
        w._safety._smokeConflict = () => { asked++; return choice; };
        void Edit(string text)
        {
            w._doc.Blocks[0].Runs = DocOf(text).Blocks[0].Runs;
            w.Touch();
        }
        // the outline is open with my change waiting, and something else writes the file
        void Clash()
        {
            DocFile.Save(DocOf("start"), file);
            w.LoadDocument(DocFile.Load(file), file, null);
            Edit("mine");
            DocFile.Save(DocOf("theirs"), file);
        }

        Clash();
        Check(!w._files.AutoSave() && asked == 1 && TextOf(file) == "theirs", "a file changed underneath is not overwritten");
        Edit("mine, more");
        Check(!w._files.AutoSave() && asked == 1, "after Not now, autosave stays quiet");
        Check(!w._files.AutoSave(true) && asked == 2 && TextOf(file) == "theirs", "Save asks again");

        choice = ConflictChoice.Overwrite;
        Check(w._files.AutoSave(true) && TextOf(file) == "mine, more" && w._backups.For(file).Any(e => TextOf(e.Path) == "theirs"),
              "overwrite backs up the disk version first");

        choice = ConflictChoice.TakeDisk;
        Clash();
        Check(w._files.AutoSave() && TextOf(file) == "theirs" && w._doc.Blocks[0].Text == "theirs" &&
              w._backups.For(file).Any(e => TextOf(e.Path) == "mine"), "use the disk version keeps mine as a backup");

        choice = ConflictChoice.KeepCopy;
        Clash();
        var copy = Path.Combine(dir, "shared (my copy).scriber");
        Check(w._files.AutoSave() && w._path == copy && TextOf(copy) == "mine" && TextOf(file) == "theirs" && w._settings.Recent.FirstOrDefault() == copy,
              "keep mine as a copy leaves the file alone");

        // the disk version can't be read (half synced): mine stays
        choice = ConflictChoice.TakeDisk;
        Clash();
        File.WriteAllText(file, "{\"blocks\":[{");
        w._smokeAsk = _ => MessageBoxResult.OK;
        Check(!w._files.AutoSave() && w._doc.Blocks[0].Text == "mine" && File.ReadAllText(file) == "{\"blocks\":[{", "an unreadable disk version replaces nothing");
        w._smokeAsk = null;
        w._safety._smokeConflict = null;
    }

    void CheckWindows(string dir)
    {
        // a second Instances with the same names stands in for another Scriber window
        using var other = new Instances(w._instances.Prefix) { Patience = TimeSpan.Zero };
        w._instances.Patience = TimeSpan.Zero;
        var theirs = Path.Combine(dir, "their window.scriber");
        var mine = Path.Combine(dir, "my window.scriber");
        DocFile.Save(DocOf("theirs"), theirs);
        DocFile.Save(DocOf("mine"), mine);
        w.LoadDocument(DocFile.Load(mine), mine, null);
        Check(!other.Claim(mine) && !other.Claim(mine.ToUpperInvariant()) && other.Claim(theirs), "the open file is held, however its path is written");
        Check(!w._files.OpenPath(theirs) && w._path == mine && !other.Claim(mine), "a file open in another window is not opened twice");
        var told = "";
        w._smokeAsk = t => { told = t; return MessageBoxResult.OK; };
        Check(!w._files.SaveTo(theirs) && told.Contains("another Scriber window") && TextOf(theirs) == "theirs" && w._path == mine,
              "Save as cannot write over another window's file");
        w._smokeAsk = null;
        other.KeepOnly(null);
        Check(w._files.OpenPath(theirs) && !other.Claim(theirs) && other.Claim(mine), "moving to another file lets the old one go");
        other.KeepOnly(null);

        using var first = new Instances(w._instances.Prefix + "-w") { Patience = TimeSpan.Zero };
        using var second = new Instances(first.Prefix) { Patience = TimeSpan.Zero };
        Check(first.Join(false) && !second.Join(false) && second.Join(true) && !second.Join(false), "a start with no file finds the running window");
        first.Dispose();
        using var third = new Instances(first.Prefix) { Patience = TimeSpan.Zero };
        Check(!third.Join(false), "also when the first window has closed and another is left");

        // two windows share settings.json
        var settings = Path.Combine(dir, "settings.json");
        var one = Settings.Load(settings);
        var two = Settings.Load(settings);
        one.ReviewerName = "Ann";
        one.AddRecent("one.scriber");
        one.AddRecent("draft.scriber");
        one.Save();
        two.AddRecent("two.scriber");
        two.Width = 900;
        two.Save();
        one.Forget("draft.scriber");
        one.Save();
        var both = Settings.Load(settings);
        Check(both.ReviewerName == "Ann" && both.Width == 900 && both.Recent.SequenceEqual(new[] { "two.scriber", "one.scriber" }),
              "two windows' settings don't clobber each other");
    }

    void CheckTypingSaves(string dir)
    {
        Check(w._autosave.IsEnabled && w._autosave.Interval <= TimeSpan.FromSeconds(5), "autosave runs every few seconds");
        var file = Path.Combine(dir, "typing.scriber");
        DocFile.Save(DocOf(""), file);
        w.LoadDocument(DocFile.Load(file), file, null);
        var every = w._autosave.Interval;
        w._autosave.Interval = TimeSpan.FromMilliseconds(200);
        // a key every 50 ms: the idle timer (1.2 s after the last one) never gets to fire
        var frame = new DispatcherFrame();
        int keys = 0;
        var typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        typing.Tick += (_, _) =>
        {
            w._doc.Blocks[0].Runs = DocOf("key " + ++keys).Blocks[0].Runs;
            w.Touch();
            if (keys >= 12 || TextOf(file).StartsWith("key")) frame.Continue = false;
        };
        typing.Start();
        Dispatcher.PushFrame(frame);
        typing.Stop();
        w._autosave.Interval = every;
        Check(TextOf(file).StartsWith("key"), "typing without a pause still gets saved");
    }

    void CheckTemporary(string dir)
    {
        var temp = Path.Combine(_dir, "temp", "Temp1_mail.zip");
        Directory.CreateDirectory(temp);
        var file = Path.Combine(temp, "attached.scriber");
        DocFile.Save(DocOf("from a mail"), file);
        var bytes = File.ReadAllBytes(file);
        var told = "";
        w.LoadDocument(Doc.New(), null, null);
        w._smokeAsk = t => { told = t; return MessageBoxResult.No; };
        Check(w._files.OpenPath(file) && told.Contains("temporary folder") && w._path == null && w._doc.Blocks[0].Text == "from a mail",
              "a file from a temporary folder says so and opens unsaved");
        w._doc.Blocks[0].Runs = DocOf("my edit").Blocks[0].Runs;
        w.Touch();
        Check(w._files.AutoSave() && File.ReadAllBytes(file).SequenceEqual(bytes) && w._settings.LastDocument is { } draft &&
              !PortablePaths.IsTemporary(draft) && TextOf(draft) == "my edit", "its edits are kept outside the temporary folder");
        w._smokeAsk = null;
        File.Delete(w._settings.LastDocument!);
        w.LoadDocument(Doc.New(), null, null);
        Check(!PortablePaths.IsTemporary(Path.Combine(_dir, "temp-notes", "a.scriber")), "a folder that only starts like it is not temporary");
    }

    void CheckFileType(string dir)
    {
        // a throwaway key stands in for Software\Classes; the real one is never touched
        var name = @"Software\Scriber-SelfTest-" + Guid.NewGuid().ToString("N");
        var classes = Registry.CurrentUser.CreateSubKey(name);
        try
        {
            var exe = Path.Combine(dir, "Scriber here.exe");
            var moved = Path.Combine(dir, "Scriber moved.exe");
            File.WriteAllText(exe, "");
            Check(!FileType.IsRegistered(classes) && !FileType.Repair(classes, exe), "nothing is registered until chosen");
            FileType.Register(classes, exe);
            using (var command = classes.OpenSubKey(@"Scriber.Outline\shell\open\command"))
                Check(FileType.OpensWith(classes, exe) && command?.GetValue(null) as string == $"\"{exe}\" \"%1\"", "register .scriber for this exe");
            Check(!FileType.Repair(classes, moved) && FileType.OpensWith(classes, exe), "a copy elsewhere leaves it alone");
            File.Move(exe, moved);
            Check(FileType.Repair(classes, moved) && FileType.OpensWith(classes, moved), "a moved exe repoints it");
            FileType.Unregister(classes);
            Check(!FileType.IsRegistered(classes) && classes.GetSubKeyNames().Length == 0, "removing leaves nothing behind");
            FileType.Register(classes, moved);
            using (var extension = classes.CreateSubKey(AppInfo.FileExtension)) extension.SetValue(null, "Other.Program");
            FileType.Unregister(classes);
            using (var extension = classes.OpenSubKey(AppInfo.FileExtension))
                Check(extension?.GetValue(null) as string == "Other.Program", "removing keeps another program's claim");
        }
        finally
        {
            classes.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(name, false);
        }
    }

    void CheckSafeWrite(string dir)
    {
        var file = Path.Combine(dir, "safe.scriber");
        DocFile.Save(DocOf("old"), file);
        DocFile.Save(DocOf("new"), file);
        Check(TextOf(file) == "new" && !File.Exists(file + ".saving"), "save swaps the new file in");
        File.WriteAllText(file + ".saving", "{\"blocks\":[{\"ru"); // what a killed save leaves behind
        Check(TextOf(file) == "new", "a half-written .saving file leaves the outline alone");
        DocFile.Save(DocOf("newer"), file);
        Check(TextOf(file) == "newer" && !File.Exists(file + ".saving"), "the next save replaces it");

        bool Fails()
        {
            try { DocFile.Save(DocOf("lost"), file); return false; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
        }
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(Fails() && !File.Exists(file + ".saving"), "a file held open fails to save and leaves no .saving file");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        Check(Fails() && !File.Exists(file + ".saving") && TextOf(file) == "newer", "a read-only file is left intact");

        var asked = "";
        w._smokeAsk = t => { asked = t; return MessageBoxResult.OK; };
        w.LoadDocument(DocFile.Load(file), file, null);
        w._doc.Blocks[0].Runs = DocOf("mine").Blocks[0].Runs;
        w.Touch();
        Check(!w._files.AutoSave() && asked.Contains("could not save") && TextOf(file) == "newer", "a failed autosave says so and keeps the file");
        asked = "";
        Check(!w._files.SaveTo(file) && asked.Length > 0 && w._path == file, "a failed Save as says so");
        File.SetAttributes(file, FileAttributes.Normal);
        Check(w._files.AutoSave() && TextOf(file) == "mine", "and saves once it can");
        w._smokeAsk = null;
    }
}
