using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Scriber;

/// <summary>Several outlines in one window. The window itself only ever holds the one on screen, so opening, saving,
/// drafts and backups work on a single document as before; a tab keeps that state while another is shown. Leaving a
/// tab saves it first.</summary>
sealed class Tabs
{
    /// <summary>A document off the screen: what the window, DocumentFiles and FileSafety held for it.</summary>
    sealed class Tab
    {
        public Doc Doc;
        public string? Path, Draft, Active, Branch;
        public bool Dirty;
        public int Failures;
        public double Scroll;
        public (string? Seen, string? BackedUp, bool Conflict) Disk;
        public Snapshot Committed;
        public List<Step> Undo = new(), Redo = new();
        public Action? Unsent; // puts back half-written comments, suggestions, replies and edits
        public bool Unposted;  // and whether any of that would be lost

        public Tab()
        {
            Doc = Doc.New();
            Committed = Snapshot.Take(Doc, Snapshot.Empty);
        }

        public string? File => Path ?? Draft;
    }

    readonly MainWindow w;
    readonly List<Tab> _tabs = new() { new() }; // the one on screen is stale here: its state is in the window
    int _at;
    bool _restoring;

    public Tabs(MainWindow window)
    {
        w = window;
        w._instances.Also = () => _tabs.Where((_, i) => i != _at).Select(t => t.File);
    }

    public int Count => _tabs.Count;
    public int At => _at;

    public string? FileOf(int i) => i == _at ? w._path ?? w._draft : _tabs[i].File;

    static bool Same(string? a, string b) => a != null && Path.GetFullPath(a).Equals(Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    int IndexOf(string file) => Enumerable.Range(0, Count).FirstOrDefault(i => Same(FileOf(i), file), -1);

    /// <summary>A tab that is not on screen has this file, so nothing else may write it.</summary>
    public bool Holds(string file) => IndexOf(file) is var i && i >= 0 && i != _at;

    /// <summary>A new outline nothing was done to: the next one opened takes its place.</summary>
    public bool Untouched => w._path == null && w._draft == null && !w._dirty && w._undo.Count == 0 && w.Review._drafts.Count == 0;

    public void New()
    {
        w.CommitTyping();
        if (Untouched) return;
        Leave();
        Add();
        SaveSession();
    }

    /// <summary>Opens a file in a tab of its own. One that is already open here, or in another window, is shown.</summary>
    public void Open(string file)
    {
        if (Go(file) || w._instances.ShowOther(file)) return;
        w.CommitTyping();
        int from = _at;
        bool added = !Untouched;
        if (added)
        {
            Leave();
            Add();
        }
        bool opened = false;
        try
        {
            opened = w._files.OpenPath(file);
        }
        finally
        {
            if (!opened && added) // it could not be opened: back to where we were
            {
                _tabs.RemoveAt(_at);
                _at = from;
                Show(_tabs[_at]);
            }
        }
    }

    bool Go(string file)
    {
        int i = IndexOf(file);
        if (i < 0) return false;
        Switch(i);
        return true;
    }

    public void Switch(int i)
    {
        if (i == _at || i < 0 || i >= Count) return;
        var to = _tabs[i];
        Leave();
        _at = _tabs.IndexOf(to);
        Show(to);
        SaveSession();
    }

    public void Step(int by) => Switch((_at + by + Count) % Count);

    public void Close() => Close(_at);

    public void Close(int i)
    {
        var shut = _tabs[i];
        Switch(i); // what is asked about is on screen
        if (_tabs[_at] != shut || !w._files.ConfirmLeave()) return;
        if (Count == 1)
        {
            w.LoadDocument(Doc.New(), null, null);
            return;
        }
        w._files.Replacing(); // a draft thrown away by choice goes now
        _tabs.RemoveAt(_at);
        _at = Math.Min(_at, Count - 1);
        Show(_tabs[_at]);
        w._instances.KeepOnly(w._path ?? w._draft);
        SaveSession();
    }

    /// <summary>Before the window closes: every tab is saved, or asked about. False stays open, on the one in doubt.</summary>
    public bool SaveAll()
    {
        w.CommitTyping();
        // asked once, showing a tab that has something typed and not posted
        int typed = w.Review.Unposted ? _at : Enumerable.Range(0, Count).FirstOrDefault(i => i != _at && _tabs[i].Unposted, -1);
        if (typed >= 0)
        {
            Switch(typed);
            if (!w._files.ConfirmUnposted()) return false;
        }
        var rest = _tabs.Where((t, i) => i != _at && t.Dirty).ToList();
        if (!SaveOrAsk()) return false;
        foreach (var tab in rest)
        {
            Switch(_tabs.IndexOf(tab));
            if (!SaveOrAsk()) return false;
        }
        Remember();
        return true;
    }

    bool SaveOrAsk()
    {
        if (w._files.AutoSave(true)) return true;
        if (w.Ask("The latest changes could not be saved. Close anyway and lose them?", MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
        w._safety.KeepMine();
        return true;
    }

    /// <summary>Saves what is on screen and puts it away.</summary>
    void Leave()
    {
        w.CommitTyping();
        w._idle.Stop();
        // not saved (held by another program, or changed on disk): a backup, in case of a crash while it is off screen
        if (!w._files.AutoSave()) w._safety.KeepMine();
        var t = _tabs[_at];
        (t.Doc, t.Path, t.Draft, t.Dirty, t.Committed) = (w._doc, w._path, w._draft, w._dirty, w._committed);
        (t.Undo, t.Redo, t.Unsent) = (w._undo.ToList(), w._redo.ToList(), w.Review.Unsent());
        t.Unposted = w.Review.Unposted;
        (t.Active, t.Branch, t.Scroll) = (w._active, w.Branch.Root, w.OutlineScroll.VerticalOffset);
        (t.Disk, t.Failures) = (w._safety.State, w._files.Failures);
    }

    void Add()
    {
        _tabs.Add(new Tab());
        _at = Count - 1;
        Show(_tabs[_at]);
    }

    void Show(Tab t)
    {
        w._idle.Stop();
        w.EndRowDrag(false);
        w._note?.Hide(); // its Undo would act on the outline coming up
        if (w.FindBar.Visibility == Visibility.Visible) w.Find.CloseFind();
        w.Rows.Children.Clear(); // rows are looked up by id, and a copy of an outline has the same ids
        w._views.Clear();
        (w._doc, w._path, w._draft, w._dirty, w._committed) = (t.Doc, t.Path, t.Draft, t.Dirty, t.Committed);
        w._undo.Clear();
        w._undo.AddRange(t.Undo);
        w._redo.Clear();
        w._redo.AddRange(t.Redo);
        (w._safety.State, w._files.Failures) = (t.Disk, t.Failures);
        w._active = w.Index(t.Active) >= 0 ? t.Active! : w._doc.Blocks[0].Id;
        w._selected.Clear();
        w._selected.Add(w._active);
        w.Branch.Reset(t.Branch);
        w.Review.ResetReviewState();
        t.Unsent?.Invoke();
        w.Find._matches.Clear(); // F3 starts from this outline's caret, not from a place in the last one
        w.RenderRows();
        w.Review.RenderReview();
        w.SyncViewControls();
        w.FocusRow(w._active, MainWindow.Caret.Start);
        w.UpdateHistoryButtons();
        w.UpdateTitle();
        if (w._dirty) w.SetStatus("⚠ Not saved. Press Ctrl+S.", true);
        else w.SetStatus(w._path != null ? "Saved" : w._draft != null ? "Draft (not saved as a file yet)" : "", false);
        if (w._smoke) return;
        w.Rows.UpdateLayout();
        w.OutlineScroll.ScrollToVerticalOffset(t.Scroll);
    }

    // ---------- the open tabs, remembered for the next start ----------

    /// <summary>Notes the open files in the settings (saved by the caller).</summary>
    public void Remember()
    {
        if (!_restoring) w._settings.OpenTabs = string.Join("|", Enumerable.Range(0, Count).Select(FileOf).OfType<string>());
    }

    void SaveSession()
    {
        Remember();
        w._settings.LastDocument = w._path ?? w._draft;
        w._settings.Save();
    }

    // one of last time's files: whatever is wrong with it, the others still come back
    void Back(string file)
    {
        try
        {
            Open(file);
        }
        catch (Exception ex)
        {
            PortablePaths.Log($"tab not restored: {file}: {ex}");
            if (Same(w._path ?? w._draft, file)) w.LoadDocument(Doc.New(), null, null); // half on screen
        }
    }

    /// <summary>At start: the tabs of last time, then the one that was on screen. A file another window has is left to
    /// it, without bringing that window up. With <paramref name="draftsOnly"/> (a start with a file while another
    /// window runs) only the unsaved ones come back.</summary>
    public void Restore(bool draftsOnly = false)
    {
        var last = w._settings.LastDocument;
        var unsaved = Path.GetFullPath(PortablePaths.UnsavedDir);
        bool Wanted(string file) => System.IO.File.Exists(file) &&
            (!draftsOnly || unsaved.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), StringComparison.OrdinalIgnoreCase));
        _restoring = true;
        foreach (var file in (w._settings.OpenTabs ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            if (Wanted(file) && w._instances.Claim(file)) Back(file);
        _restoring = false;
        if (last != null && Wanted(last) && w._instances.Claim(last)) Back(last);
        if (!Untouched) SaveSession();
    }

    // ---------- other starts ----------

    // a dialog, menu or drag belongs to the outline on screen
    bool Busy => !w.IsEnabledWindow || Mouse.Captured != null || w._dragOut;

    /// <summary>Files taken from another start and not opened yet: the window does not close on them.</summary>
    public int Arriving { get; private set; }

    /// <summary>The window's messages from other starts, and being used (see Instances.Used).</summary>
    public IntPtr Message(int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0006 /* WM_ACTIVATE */ && ((long)wParam & 0xFFFF) != 0) w._instances.Used();
        // later, so no tab changes in the middle of whatever sent this
        if (msg == Instances.GoTo) w.Dispatcher.BeginInvoke(() => Asked(wParam));
        if (msg != Instances.OpenMessage || Instances.Sent(wParam, lParam) is not { } file) return IntPtr.Zero;
        handled = true;
        return Offer(file) ? 1 : 0; // 0: the other start opens it in a window of its own
    }

    /// <summary>Takes a file another start was given, to open once this window is ready (after its start-up too).</summary>
    bool Offer(string file)
    {
        if (Busy || !System.IO.File.Exists(file)) return false;
        Arriving++;
        w.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(async () =>
        {
            while (Busy) await Task.Delay(200); // a dialog that came up since it was taken
            Arriving--;
            Open(file);
        }));
        return true;
    }

    /// <summary>Another start asked for a file this window has: its tab comes up. Not while busy.</summary>
    public void Asked(IntPtr file)
    {
        if (Busy) return;
        for (int i = 0; i < Count; i++)
            if (FileOf(i) is { } path && Instances.Names(file, path))
            {
                Switch(i);
                return;
            }
    }

    // ---------- the tab strip ----------

    /// <summary>Draws the strip over the outline: one button per tab, only shown for two or more.</summary>
    public void Strip()
    {
        w.TabBar.Visibility = Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        w.TabStrip.Children.Clear();
        if (Count < 2) return;
        for (int i = 0; i < Count; i++)
        {
            var tab = _tabs[i];
            var file = FileOf(i);
            var (path, doc, dirty) = i == _at ? (w._path, w._doc, w._dirty) : (tab.Path, tab.Doc, tab.Dirty);
            var name = path != null ? Path.GetFileNameWithoutExtension(path)
                : doc.Title.Trim() is { Length: > 0 } title && title != new Doc().Title ? title : "Untitled";
            var open = Button("Small", new TextBlock { Text = (dirty && i != _at ? "⚠ " : "") + name, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis },
                path ?? (file != null ? "Unsaved draft" : "Not saved yet"), () => Switch(_tabs.IndexOf(tab)));
            var close = Button("Glyph", "\uE711", "Close tab (Ctrl+W)", () => Close(_tabs.IndexOf(tab)));
            System.Windows.Automation.AutomationProperties.SetName(close, "Close " + name);
            close.FontSize = 9;
            close.MinWidth = close.Width = 20;
            close.Padding = new Thickness(0);
            var both = new StackPanel { Orientation = Orientation.Horizontal };
            both.Children.Add(open);
            both.Children.Add(close);
            var box = new Border { Child = both, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(1) };
            box.SetResourceReference(Border.BorderBrushProperty, i == _at ? "AccentBorder" : "Border");
            box.SetResourceReference(Border.BackgroundProperty, i == _at ? "AccentSoft" : "Surface");
            open.BorderThickness = new Thickness(0);
            open.Background = System.Windows.Media.Brushes.Transparent;
            box.MouseDown += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle) Close(_tabs.IndexOf(tab));
            };
            w.TabStrip.Children.Add(box);
        }
        var add = Button("Tool", new TextBlock { Text = "+", FontSize = 16 }, "New tab (Ctrl+T)", New);
        System.Windows.Automation.AutomationProperties.SetName(add, "New tab");
        w.TabStrip.Children.Add(add);
    }

    Button Button(string style, object content, string tip, Action click)
    {
        var b = new Button { Style = (Style)w.FindResource(style), Content = content, ToolTip = tip, Margin = new Thickness(0), Focusable = false };
        b.Click += (_, _) => click();
        return b;
    }
}
