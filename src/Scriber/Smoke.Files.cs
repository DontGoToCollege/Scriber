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
        CheckKeeping(dir);
        CheckLocks(dir);
    }

    /// <summary>A window handle that is never shown: only a holder with one counts as a window to bring forward.</summary>
    static void GiveWindow(params Instances[] copies)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(new Window { ShowActivated = false }).EnsureHandle();
        foreach (var copy in copies) copy.SetWindow(handle);
    }

    void Retype(string text)
    {
        w._doc.Blocks[0].Runs = DocOf(text).Blocks[0].Runs;
        w.Touch();
    }

    bool KeptAsBackup(string file, string text) => w._backups.For(file).Any(e => TextOf(e.Path) == text);

    // nothing the owner typed or saved goes without a copy
    void CheckKeeping(string dir)
    {
        var fresh = Path.Combine(dir, "brand new.scriber");
        var second = Path.Combine(dir, "brand new 2.scriber");
        w.LoadDocument(Doc.New(), null, null);
        Retype("first save");
        w._files.SaveTo(fresh);
        Retype("later");
        Check(w._files.AutoSave() && KeptAsBackup(fresh, "first save"), "a newly saved outline is backed up before its next change");
        w._files.SaveTo(second);
        Retype("later still");
        Check(w._files.AutoSave() && KeptAsBackup(second, "later"), "and so is the one Save as moves on to");

        // "use the version on disk" keeps what is half-typed
        var file = Path.Combine(dir, "drafting.scriber");
        var doc = DocOf("start");
        var thread = new Comment { BlockId = doc.Blocks[0].Id, Author = "Ann", Text = "a point" };
        doc.Comments.Add(thread);
        DocFile.Save(doc, file);
        w.LoadDocument(DocFile.Load(file), file, null);
        w.Review.OpenAdd(thread.BlockId);
        w.NewComment.Text = "half a comment";
        w.Review._drafts["reply:" + thread.Id] = "half a reply";
        w.Review._drafts["edit:" + thread.Id] = "half an edit";
        Retype("mine");
        doc.Blocks[0].Runs = DocOf("theirs").Blocks[0].Runs;
        DocFile.Save(doc, file);
        w._safety._smokeConflict = () => ConflictChoice.TakeDisk;
        Check(w._files.AutoSave() && w._doc.Blocks[0].Text == "theirs" && w.NewComment.Text == "half a comment" &&
              w.Review._drafts.GetValueOrDefault("reply:" + thread.Id) == "half a reply" &&
              w.Review._drafts.GetValueOrDefault("edit:" + thread.Id) == "half an edit", "using the disk version keeps unsent comments");
        w._safety._smokeConflict = null;
        w.LoadDocument(Doc.New(), null, null);
        Check(w.Review._drafts.Count == 0, "another outline starts without them");
        if (w.Review._review) w.Review.ToggleReview();

        // drafts
        string Draft(string text)
        {
            w.LoadDocument(Doc.New(), null, null);
            Retype(text);
            w._files.AutoSave();
            return w._draft!;
        }
        var draft = Draft("drafted");
        DocFile.Save(DocOf("changed outside"), draft);
        Check(w._files.SaveTo(Path.Combine(dir, "from draft.scriber")) && !File.Exists(draft) && KeptAsBackup(draft, "changed outside"),
              "a draft is backed up before Save as deletes it");

        // the same draft by another path: a junction to the drafts folder
        var link = Path.Combine(dir, "link");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                   "cmd.exe", $"/c mklink /J \"{link}\" \"{PortablePaths.UnsavedDir}\"") { CreateNoWindow = true })!)
            mklink.WaitForExit();
        try
        {
            draft = Draft("mine");
            var same = Path.Combine(link, Path.GetFileName(draft));
            Check(File.Exists(same) && w._files.SaveTo(same) && File.Exists(draft) && TextOf(draft) == "mine" && w._path == same,
                  "saving onto the draft by another path doesn't delete it");
            w.LoadDocument(Doc.New(), null, null);
            File.Delete(draft);
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link); // the junction only
        }

        draft = Draft("held draft");
        using (new FileStream(draft, FileMode.Open, FileAccess.Read, FileShare.None))
            Check(w._files.SaveTo(Path.Combine(dir, "from held draft.scriber")) && File.Exists(draft) && w._settings.Recent.Contains(draft),
                  "a draft that can't be backed up stays, and stays listed");
        File.Delete(draft);
        w._settings.Forget(draft);
    }

    // another program (sync, virus scanner) holding a file
    void CheckLocks(string dir)
    {
        FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.None);
        var file = Path.Combine(dir, "held.scriber");
        DocFile.Save(DocOf("as opened"), file);
        w.LoadDocument(DocFile.Load(file), file, null);
        var asked = new List<string>();
        w._smokeAsk = t => { asked.Add(t); return t.Contains("anyway") ? MessageBoxResult.No : MessageBoxResult.OK; };
        using (Hold(file))
        {
            Retype("mine");
            w._files.NewDocument();
            Check(asked.Count == 1 && asked[0].Contains("Close this outline anyway") && w._path == file && w._doc.Blocks[0].Text == "mine",
                  "leaving an outline warns at the first failed save");
            Check(!w._files.SaveTo(file) && !File.Exists(file + ".saving"), "Save as onto a held file fails cleanly");
        }
        Check(TextOf(file) == "as opened" && w._files.AutoSave() && TextOf(file) == "mine", "a held outline is left alone, then saved");

        w._safety.BackUp(file); // the newest backup now equals the file, so it has to be read
        w.LoadDocument(DocFile.Load(file), file, null);
        var backup = w._backups.For(file)[0].Path;
        using (Hold(backup))
        {
            Retype("changed");
            Check(!w._files.AutoSave() && TextOf(file) == "mine", "a held backup stops the save rather than the file going without a copy");
            asked.Clear();
            Check(!w.RestoreVersion(backup) && asked.Count == 1 && w._doc.Blocks[0].Text == "changed", "a held backup can't be restored, and says so");
        }
        Check(w._files.AutoSave() && TextOf(file) == "changed" && KeptAsBackup(file, "mine"), "and it saves once the backup is free");
        w._smokeAsk = null;

        var one = new Backups(Path.Combine(dir, "held backups"), perFile: 1);
        one.Add(file, DocFile.Bytes(DocOf("older")));
        using (Hold(one.For(file)[0].Path)) one.Add(file, DocFile.Bytes(DocOf("newer one")));
        Check(one.For(file).Count == 2 && TextOf(one.For(file)[0].Path) == "newer one", "a held old backup doesn't stop a new one");

        var settings = Path.Combine(dir, "held settings.json");
        var mine = Settings.Load(settings);
        mine.ReviewerName = "Ann";
        mine.Save();
        var bytes = File.ReadAllBytes(settings);
        Settings late;
        using (Hold(settings))
        {
            late = Settings.Load(settings);
            mine.AddRecent("held.scriber");
            mine.Save();
        }
        Check(File.ReadAllBytes(settings).SequenceEqual(bytes) && !File.Exists(settings + ".saving"), "held settings are left alone");
        mine.Save();
        late.Width = 900;
        late.Save();
        var now = Settings.Load(settings);
        Check(now.ReviewerName == "Ann" && now.Recent.SequenceEqual(new[] { "held.scriber" }) && now.Width == 900,
              "and saved later, also by a window that could not read them at start");
    }

    // what a --test copy does differently; that its window takes no focus is for a real start to show
    void CheckTestCopy(string dir)
    {
        var name = w._instances.Prefix + "-t";
        var file = Path.Combine(dir, "test copy.scriber");
        Instances Copy(bool test, string folder) => new(Instances.PrefixFor(name, test, folder)) { Patience = TimeSpan.Zero, Quiet = test };
        using var usual = Copy(false, @"C:\a");
        using var test = Copy(true, @"C:\a");
        GiveWindow(test);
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
        var told = "";
        w._smokeAsk = t => { told = t; return MessageBoxResult.OK; };
        Check(!w._files.OpenPath(theirs) && w._path == mine && !other.Claim(mine), "a file open in another window is not opened twice");
        Check(told.Contains("no window"), "and if that copy has no window to show, it says so");
        Check(!w._files.SaveTo(theirs) && told.Contains("another Scriber window") && TextOf(theirs) == "theirs" && w._path == mine,
              "Save as cannot write over another window's file");
        w._smokeAsk = null;
        other.KeepOnly(null);
        Check(w._files.OpenPath(theirs) && !other.Claim(theirs) && other.Claim(mine), "moving to another file lets the old one go");
        other.KeepOnly(null);

        using var first = new Instances(w._instances.Prefix + "-w") { Patience = TimeSpan.Zero, Quiet = true };
        using var second = new Instances(first.Prefix) { Patience = TimeSpan.Zero, Quiet = true };
        GiveWindow(first, second);
        Check(first.Join(false) && !second.Join(false) && second.Join(true) && !second.Join(false), "a start with no file finds the running window");
        first.Dispose();
        using var third = new Instances(first.Prefix) { Patience = TimeSpan.Zero, Quiet = true };
        Check(!third.Join(false), "also when the first window has closed and another is left");

        using var stuck = new Instances(w._instances.Prefix + "-stuck") { Patience = TimeSpan.Zero };
        using var next = new Instances(stuck.Prefix) { Patience = TimeSpan.Zero, Quiet = true };
        stuck.Claim(mine);
        stuck.Join(false);
        Check(!next.ShowOther(mine) && next.Join(false) && !next.Claim(mine), "a process with no window doesn't swallow a start");
        stuck.SetWindow(int.MaxValue); // not a window
        Check(!next.ShowOther(mine), "nor does a window that is gone");
        GiveWindow(next);
        using var after = new Instances(stuck.Prefix) { Patience = TimeSpan.Zero, Quiet = true };
        Check(!after.Join(false), "the window that did start is found past it");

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

        one.LastDocument = "mine.scriber";
        one.Save();
        two.LastDocument = "theirs.scriber";
        two.Save();
        one.Closing("mine.scriber");
        one.Save();
        Check(Settings.Load(settings).LastDocument == "mine.scriber", "the window closing last is the one reopened");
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

            string? Claim() { using var extension = classes.OpenSubKey(AppInfo.FileExtension); return extension?.GetValue(null) as string; }
            FileType.Register(classes, moved);
            FileType.Register(classes, moved); // chosen twice
            FileType.Unregister(classes);
            Check(Claim() == "Other.Program", "removing puts back the claim that was there before");

            FileType.Register(classes, moved);
            using (var extension = classes.CreateSubKey(AppInfo.FileExtension)) extension.SetValue(null, "Third.Program");
            File.Move(moved, exe);
            var repaired = FileType.Repair(classes, exe);
            using (var icon = classes.OpenSubKey(@"Scriber.Outline\DefaultIcon"))
                Check(repaired && FileType.OpensWith(classes, exe) && icon?.GetValue(null) as string == $"\"{exe}\",0" && Claim() == "Third.Program",
                      "repointing a moved exe leaves .scriber alone");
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
        Check(!w._files.AutoSave() && asked == "" && w.Status.Text.Contains("Not saved") && TextOf(file) == "newer",
              "a failed autosave says so in the status line and keeps the file");
        Check(!w._files.AutoSave() && asked.Contains("could not save"), "two in a row ask");
        asked = "";
        Check(!w._files.AutoSave() && asked == "", "only once");
        asked = "";
        Check(!w._files.SaveTo(file) && asked.Length > 0 && w._path == file, "a failed Save as says so");
        File.SetAttributes(file, FileAttributes.Normal);
        Check(w._files.AutoSave() && TextOf(file) == "mine", "and saves once it can");
        w._smokeAsk = null;
    }
}
