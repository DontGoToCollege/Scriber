using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Scriber;

/// <summary>Self-check: moving around the outline (focus, sidebar, tabs).</summary>
sealed partial class SelfTest
{
    void CheckNav()
    {
        CheckWordCount();
        CheckBranch();
        CheckSidebar();
        CheckTabs();
        CheckMeeting();
    }

    // where comments, links, tabs and exports meet
    void CheckMeeting()
    {
        w.NameBox.Text = "Smoke Author";
        Outline("see here");
        var row = w._doc.Blocks[0];
        var box = w._views[row.Id].Box;
        box.Selection.Select(RowText.PointerAt(box.Document, 4), RowText.PointerAt(box.Document, 8));
        w.Review.OpenAdd(row.Id);
        w.Review.ToggleSuggest();
        w.SuggestBox.Text = "there";
        w.Tabs.New();
        w.Tabs.Switch(0);
        Check(w.SuggestBox.Text == "there" && w.QuoteText.Text.Contains("here"), "a half-written suggestion and its words stay with their tab");
        w.Review.PostComment();
        var c = w._doc.Comments.Single();
        Check(c is { Quote: "here", Replacement: "there" }, "and posts as written");
        Check(TextExports.Markdown(w._doc).Contains("“here” → “there”") && TextExports.WebPage(w._doc).Contains("Suggested change"),
            "Markdown and web exports say what was suggested");
        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(WordExport.Bytes(w._doc))))
        using (var xml = new StreamReader(zip.GetEntry("word/document.xml")!.Open()))
            Check(xml.ReadToEnd().Contains("Suggested change"), "and the Word export");
        w.FindBox.Text = "there";
        w.Find.UpdateFind();
        Check(w.FindCount.Text.Contains("in a comment"), "find sees a suggestion's new text");
        w.Find.CloseFind();
        w.FindBox.Text = "";
        var linked = Anchors.Replace([new() { Text = "see " }, new() { Text = "here", Link = "https://example.com" }], 0, "see here", "see here now");
        Check(linked.Count == 3 && linked[2] is { Text: " now", Link: null }, "words added after a link are not part of it");
        w.Review._drafts.Clear();
        while (w.Tabs.Count > 1) w.Tabs.Close(w.Tabs.Count - 1);
        w.LoadDocument(Doc.New(), null, null);
        if (w.Review._review) w.Review.ToggleReview();
    }

    // several outlines in one window: each keeps its own file, draft, undo and disk watch
    void CheckTabs()
    {
        var dir = Path.Combine(_dir, "tabs");
        Directory.CreateDirectory(dir);
        string a = Path.Combine(dir, "a.scriber"), b = Path.Combine(dir, "b.scriber");
        DocFile.Save(DocOf("A one"), a);
        DocFile.Save(DocOf("B one"), b);
        w.LoadDocument(Doc.New(), null, null);
        Check(w.Tabs.Count == 1 && w.Tabs.Untouched && w.TabBar.Visibility != Visibility.Visible, "one empty tab, no tab strip");
        w.Tabs.Open(a);
        Check(w.Tabs.Count == 1 && w._path == a, "an untouched empty tab is reused");
        w.Tabs.Open(b);
        Check(w.Tabs.Count == 2 && w._path == b && w.TabBar.Visibility == Visibility.Visible && w.TabStrip.Children.Count == 3, "a second file opens in a new tab");
        using var other = new Instances(w._instances.Prefix) { Patience = TimeSpan.Zero, Quiet = true };
        Check(!other.Claim(a) && !other.Claim(b), "every tab's file is held against other windows");

        Retype("B two");
        w.Tabs.Switch(0);
        Check(TextOf(b) == "B two" && TextOf(a) == "A one" && w._path == a && w._doc.Blocks[0].Text == "A one",
            "switching saves the tab left, to its own file");
        Retype("A two");
        w.Tabs.Step(1);
        Check(TextOf(a) == "A two" && TextOf(b) == "B two" && w._path == b && w._doc.Blocks[0].Text == "B two", "and the other way");
        w.Undo();
        w._files.AutoSave();
        Check(TextOf(b) == "B one" && TextOf(a) == "A two", "undo is per tab");
        w.Redo();
        w.Tabs.Open(a);
        Check(w.Tabs.Count == 2 && w._path == a && TextOf(b) == "B two", "opening an open file goes to its tab");
        var told = new List<string>();
        w._smokeAsk = t =>
        {
            told.Add(t);
            return MessageBoxResult.OK;
        };
        Check(!w._files.SaveTo(b) && told.Count == 1 && !w._files.OpenPath(b) && w._path == a && TextOf(b) == "B two",
            "another tab's file can't be saved over or opened twice");

        CheckTypedThenLeft(a, b);

        // another start asks for a file in a background tab: the real message, to a window that is never shown
        new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        Check(other.ShowOther(b), "another start finds the window that has the file");
        Pump();
        Check(w._path == b && w.Tabs.Count == 2, "and its tab comes up");
        CheckHandOver(dir);

        // unsaved tabs
        w.Tabs.New();
        w.Tabs.New();
        Check(w.Tabs.Count == 3 && w._path == null && w._draft == null, "Ctrl+T adds one empty tab, not two");
        Retype("draft one");
        w.Tabs.New();
        Retype("draft two");
        w.Tabs.Switch(0);
        string one = w.Tabs.FileOf(2)!, two = w.Tabs.FileOf(3)!;
        Check(one != two && TextOf(one) == "draft one" && TextOf(two) == "draft two" && TextOf(a) == "A two" && TextOf(b) == "B two",
            "each unsaved tab keeps a draft of its own");
        Check(w._settings.OpenTabs == string.Join("|", a, b, one, two), "the open tabs are remembered");

        bool review = w.Review._review;
        w.Review.OpenAdd(w._doc.Blocks[0].Id);
        w.NewComment.Text = "half typed";
        w.Tabs.Switch(1);
        bool gone = w.Review._drafts.Count == 0;
        w.Tabs.Switch(0);
        Check(gone && w.Review._drafts.Values.Contains("half typed"), "an unsent comment stays with its tab");
        w.Review._drafts.Clear();
        if (w.Review._review != review) w.Review.ToggleReview();

        // changed on disk while its tab was off screen
        DocFile.Save(DocOf("B outside"), b);
        w._safety._smokeConflict = () => ConflictChoice.NotNow;
        w.Tabs.Switch(1);
        Retype("B mine");
        w.Tabs.Switch(0);
        Check(TextOf(b) == "B outside" && KeptAsBackup(b, "B mine") && w._path == a && TextOf(a) == "A two",
            "a tab that can't be saved is backed up, and nothing is overwritten");
        w.Tabs.Switch(1);
        Check(w._dirty && w._doc.Blocks[0].Text == "B mine" && TextOf(b) == "B outside", "and comes back as it was");
        w.Tabs.Switch(0);
        w._safety._smokeConflict = () => ConflictChoice.Overwrite;
        Check(w.Tabs.SaveAll() && TextOf(b) == "B mine" && KeptAsBackup(b, "B outside") && TextOf(a) == "A two",
            "closing the window saves every tab");
        w._safety._smokeConflict = null;

        // closing tabs
        var answer = MessageBoxResult.Cancel;
        w._smokeAsk = _ => answer;
        w.Tabs.Close(3);
        Check(w.Tabs.Count == 4 && w._draft == two, "Cancel keeps an unsaved tab");
        answer = MessageBoxResult.No;
        w.Tabs.Close();
        Check(w.Tabs.Count == 3 && !File.Exists(two) && TextOf(one) == "draft one" && TextOf(a) == "A two", "thrown away, only its own draft goes");
        w.Tabs.Switch(0);
        w.Tabs.Close(1);
        Check(w.Tabs.Count == 2 && TextOf(b) == "B mine" && other.Claim(b) && !other.Claim(a), "a closed tab lets go of its file");
        other.KeepOnly(null);

        // a window just started, its blank outline never loaded as a document
        using (var mine = new Instances(w._instances.Prefix + "-fresh") { Patience = TimeSpan.Zero, Quiet = true })
        {
            var fresh = new MainWindow(true, null, mine);
            fresh.Tabs.Open(a);
            Check(fresh.Tabs.Count == 1 && fresh._path == a, "a window just started opens its first file in place of the blank tab");
        }

        // and back at the next start
        var c = Path.Combine(dir, "c.scriber");
        w.Tabs.Open(one);
        Check(w._files.SaveTo(c) && !File.Exists(one), "Save as on a draft tab");
        while (w.Tabs.Count > 1) w.Tabs.Close();
        w.Tabs.Close();
        Check(w.Tabs.Count == 1 && w.Tabs.Untouched, "closing the last tab leaves an empty one");
        w._settings.OpenTabs = string.Join("|", a, b, Path.Combine(dir, "gone.scriber"), c);
        w._settings.LastDocument = b;
        w.Tabs.Restore();
        Check(w.Tabs.Count == 3 && w._path == b && w.Tabs.FileOf(0) == a && w.Tabs.FileOf(2) == c, "the tabs of last time open again");
        while (w.Tabs.Count > 1) w.Tabs.Close();
        w.LoadDocument(Doc.New(), null, null);
        Retype("left unsaved");
        w._files.AutoSave();
        var left = w._draft!;
        w.LoadDocument(Doc.New(), null, null);
        w._settings.OpenTabs = string.Join("|", a, left);
        w._settings.LastDocument = a;
        w.Tabs.Restore(draftsOnly: true);
        Check(w.Tabs.Count == 1 && w._draft == left, "a start with a file brings back the unsaved tabs only");
        answer = MessageBoxResult.No;
        w._smokeAsk = _ => answer;
        w.Tabs.Close();
        w._smokeAsk = null;
    }

    // typed characters wait in WPF until it has nothing more urgent: a tab key that follows must not leave them behind
    void CheckTypedThenLeft(string a, string b)
    {
        void TypeThroughWpf(string text)
        {
            var box = w._views[w._doc.Blocks[0].Id].Box;
            box.CaretPosition = box.Document.ContentStart;
            box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, text))
                { RoutedEvent = TextCompositionManager.TextInputEvent });
        }
        TypeThroughWpf("x ");
        w.Tabs.Step(1); // Ctrl+Tab
        Pump();
        Check(TextOf(a) == "x A two" && TextOf(b) == "B two" && !w._dirty, "text typed just before Ctrl+Tab is saved to its own file");
        TypeThroughWpf("y ");
        w.Tabs.Close(); // Ctrl+W
        Pump();
        Check(TextOf(b) == "y B two" && TextOf(a) == "x A two", "and text typed just before Ctrl+W");
        Retype("A two");
        w.Tabs.Open(b);
        Retype("B two");
        w.Tabs.Switch(0);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnableWindow(IntPtr window, bool enable);

    // a start with a file hands it to the window used last: the real message, to windows that are never shown
    void CheckHandOver(string dir)
    {
        string c = Path.Combine(dir, "handed.scriber"), prefix = w._instances.Prefix + "-hand";
        DocFile.Save(DocOf("C one"), c);
        Instances Copy() => new(prefix) { Patience = TimeSpan.FromMilliseconds(200), Quiet = true };
        using (var alone = Copy())
        using (var late = Copy())
        {
            Check(!alone.HandOver(c) && alone.Join(true) && alone.First, "with no window running a start opens its own");
            Check(!late.HandOver(c), "and one that shows no window is not waited for forever");
        }

        var window = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        using var start = new Instances(w._instances.Prefix) { Patience = TimeSpan.Zero, Quiet = true };
        w._instances.Join(true);
        int count = w.Tabs.Count;
        EnableWindow(window, false); // as under a dialog
        bool took = start.HandOver(c);
        EnableWindow(window, true);
        Pump();
        Check(!took && w.Tabs.Count == count, "a window on a dialog does not take a file");
        Check(!start.HandOver(Path.Combine(dir, "not there.scriber")) && w.Tabs.Arriving == 0, "nor one that is not there");
        Check(start.HandOver(c) && w.Tabs.Arriving == 1, "another start hands its file to the open window");
        Pump();
        Check(w.Tabs.Arriving == 0 && w.Tabs.Count == count + 1 && w._path == c, "which opens it in a new tab");

        // a second window: whichever was used last gets the file
        using var second = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters());
        using var other = new Instances(w._instances.Prefix) { Quiet = true };
        var got = new List<string?>();
        second.AddHook((IntPtr _, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg != Instances.OpenMessage) return IntPtr.Zero;
            got.Add(Instances.Sent(wParam, lParam));
            handled = true;
            return 1;
        });
        Thread.Sleep(50); // the clock that says which was used last moves in steps
        other.Join(true);
        other.SetWindow(second.Handle);
        Check(start.HandOver(c) && got.SequenceEqual(new[] { c }) && w.Tabs.Arriving == 0, "a newer window gets the next file");
        Thread.Sleep(50);
        w._instances.Used();
        Check(start.HandOver(c) && got.Count == 1, "until the first is used again");
        Pump();
        w.Tabs.Close();
    }

    /// <summary>Lets posted messages and queued work run.</summary>
    static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(() => frame.Continue = false, DispatcherPriority.ContextIdle);
        Dispatcher.PushFrame(frame);
    }

    void CheckSidebar()
    {
        Outline("a", "\tb", "\t\tc", "\t\t\ttoo deep", "", "d");
        w.Side.Show(true, false);
        string Listed() => string.Join(",", w.SideList.Items.Cast<Sidebar.Entry>().Select(x => x.Text + x.Level));
        Check(Listed() == "a0,b1,c2,d0", "the sidebar lists the top levels, without empty rows");
        w._doc.Blocks[0].Collapsed = true;
        w.RenderRows();
        w.Branch.In(w._doc.Blocks[5].Id);
        var target = w._doc.Blocks[2].Id;
        w.Side.Jump(target);
        Check(w._active == target && w.Branch.Root == null && w._views[target].Root.Visibility == Visibility.Visible,
            "a jump unfolds and leaves the focused branch");
        w.Side.Update();
        Check((w.SideList.SelectedItem as Sidebar.Entry)?.Text == "c", "the sidebar marks where you are");
        w.Side.Show(false, false);
    }

    string Shape() => string.Join(",", w._doc.Blocks.Select(b => b.Text + b.Level));
    string OnScreenRows() => string.Join(",", w._doc.Blocks.Where(b => w._views[b.Id].Root.Visibility == Visibility.Visible).Select(b => b.Text));

    void CheckBranch()
    {
        Outline("a", "b", "\tc", "\t\td", "\te", "f");
        string Id(string text) => w._doc.Blocks.First(b => b.Text == text).Id;
        w.FocusRow(Id("b"));
        w.Branch.In(Id("b"));
        Check(OnScreenRows() == "b,c,d,e" && w.CrumbBar.Visibility == Visibility.Visible && w._views[Id("b")].Main.Margin.Left == 0,
            "focus shows only the branch");
        Check(!w.Mover.Move(w._views[Id("b")], Key.Up) || w._active == Id("b"), "arrows stay in the branch");
        w.FocusRow(Id("c"));
        w.ChangeIndent(-1);
        Check(Shape() == "a0,b0,c1,d2,e1,f0", "Shift+Tab can't take a row out of the branch");
        w.AddRow(w._doc.Blocks[1], 0); // on the focused row itself
        var added = w._doc.Blocks[5];
        Check(added.Level == 1 && added.Text == "" && w.Branch.Root == Id("b"), "a row added to the focused row goes under it");
        w.Undo();
        Check(Shape() == "a0,b0,c1,d2,e1,f0" && w.Branch.Root == Id("b"), "undo while focused");
        var root = w._views[Id("b")];
        root.Box.CaretPosition = root.Box.Document.ContentStart;
        w.SplitRow(root);
        Check(w._doc.Blocks[1].Text == "b" && w._doc.Blocks[2] is { Level: 1, Text: "" }, "Enter at the focused row's start stays inside");
        w.Undo();
        w.FocusRow(Id("b"));
        w.PasteRows(w._views[Id("b")], Html.FromPlain("x\n\ty"), false);
        Check(Shape() == "a0,b0,x1,y2,c1,d2,e1,f0", "rows pasted on the focused row go under it");
        w.Undo();
        w.FocusRow(Id("e"));
        w._selected.Clear();
        w._selected.Add(Id("b"));
        w._active = Id("b");
        w.DuplicateRows();
        Check(string.Join(",", w._doc.Blocks.Select(b => b.Level)) == "0,0,1,2,1,1,2,3,2,0", "a copy of the focused row goes under it");
        w.Undo();
        w.FocusRow(Id("c"));
        w.Branch.In(Id("c"));
        Check(OnScreenRows() == "c,d" && w.Crumbs.Children.Count == 3, "focus goes deeper, with the way back");
        w.Branch.Out();
        Check(w.Branch.Root == Id("b"), "Ctrl+[ goes out one level");
        w.FindBox.Text = "f";
        w.Find.UpdateFind();
        Check(w.Branch.Root == null && OnScreenRows() == "a,b,c,d,e,f" && w.CrumbBar.Visibility == Visibility.Collapsed,
            "finding a row outside goes out to show it");
        w.FindBox.Text = "";
        w.Branch.In(Id("c"));
        w.FocusRow(Id("c"));
        w.RemoveSelected(false);
        Check(w.Branch.Root == Id("b") && OnScreenRows() == "b,e", "deleting the focused row goes out to the one above");
    }

    /// <summary>A fresh outline with these rows; a leading tab is one level.</summary>
    void Outline(params string[] rows)
    {
        var d = Doc.New();
        d.Blocks = rows.Select(r => new Block { Level = r.Length - r.TrimStart('\t').Length, Runs = { new TextRun { Text = r.TrimStart('\t') } } }).ToList();
        w.LoadDocument(d, null, null);
    }

    void CheckWordCount()
    {
        Check(WordCount.Count("") == 0 && WordCount.Count("  It's 2 words - or\nfour  ") == 5 && WordCount.Count("— … •") == 0, "word counting");
        Outline("one two three", "\tfour five", "six");
        w.Words.Update();
        Check(w.WordsText.Text == "6 words", "the outline's word count");
        var box = w._views[w._doc.Blocks[0].Id].Box;
        box.Selection.Select(RowText.PointerAt(box.Document, 4), RowText.PointerAt(box.Document, 13));
        w.Words.Update();
        Check(w.WordsText.Text == "2 of 6 words", "selected text is counted");
        box.Selection.Select(box.Document.ContentEnd, box.Document.ContentEnd);
        w.SelectRange(1, 2);
        w.Words.Update();
        Check(w.WordsText.Text == "3 of 6 words", "selected rows are counted");
    }
}
