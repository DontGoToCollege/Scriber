using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Self-check: toolbar, menus, window and look. Draws the window to smoke.png and smoke-dark.png.</summary>
sealed partial class SelfTest
{
    void CheckUi()
    {
        CheckDarkKeepsColors();
        CheckViewSettings();
        CheckPanels();
        CheckLooks();
    }

    /// <summary>The same editing in light and in dark mode must leave the same outline.</summary>
    void CheckDarkKeepsColors()
    {
        var light = Edit(false);
        var dark = Edit(true);
        Check(light.Contains("#000000") && light.Contains("#002060"), "the colors under test are in the saved file");
        Check(dark == light, "typing, formatting and saving in dark mode leaves the same file as in light mode" +
                             (dark == light ? "" : $"\n{light}\n{dark}"));

        // still in dark mode
        var first = w._views[w._doc.Blocks[0].Id];
        Color Shown(RowView v) => ((SolidColorBrush)((Run)((Paragraph)v.Box.Document.Blocks.FirstBlock).Inlines.FirstInline).Foreground).Color;
        var shown = Shown(first);
        Check(shown.R > 180 && shown.G > 180 && shown.B > 180, "black text shows light in dark mode");
        Check(Theme.DocumentColor(new SolidColorBrush(shown)) == "#000000", "a copy of that brush still means black");

        var printed = ((Paragraph)Export.Print(w._doc).Blocks.ElementAt(1)).Inlines.OfType<Run>().First();
        Check(((SolidColorBrush)printed.Foreground).Color == Colors.Black, "print keeps the document's colors");

        first.Box.Selection.Select(PointerAt(first.Box.Document, 0), PointerAt(first.Box.Document, 5));
        var copied = new DataObject();
        copied.SetData(DataFormats.Xaml, "old");
        copied.SetData(DataFormats.Rtf, "old");
        CopyInDocumentColors(first, copied);
        var xaml = (string)copied.GetData(DataFormats.Xaml);
        Check(xaml.Contains("#FF000000") && !xaml.Contains(shown.ToString()) && ((string)copied.GetData(DataFormats.Rtf)).Contains(@"\red0\green0\blue0"),
              "selected text copied in dark mode carries the document's colors");
        Check(!System.Text.RegularExpressions.Regex.IsMatch((string)copied.GetData(DataFormats.Rtf), @"\\par(?![a-z])"),
              "and pastes without a line break after it");

        w.Look.SetDark(false);
        Check(Shown(w._views[w._doc.Blocks[0].Id]) == Colors.Black, "and light mode shows it black again");
    }

    /// <summary>One run of editing, saved; returns the outline with its row ids evened out.</summary>
    string Edit(bool dark)
    {
        w.Look.SetDark(dark);
        var doc = new Doc { Title = "Colors" };
        doc.Blocks.Add(new Block
        {
            Id = "a", Runs = new() { new TextRun { Text = "Black text", Color = "#000000" }, new TextRun { Text = " navy text", Color = "#002060" }, new TextRun { Text = " plain" } },
        });
        doc.Blocks.Add(new Block { Id = "b", Type = "bullet", RowStyle = new() { ["color"] = "#000000" }, Runs = { new TextRun { Text = "black row" } } });
        doc.Blocks.Add(new Block { Id = "c", Level = 1, Runs = { new TextRun { Text = "default ink" } } });
        w.LoadDocument(doc, null, null);
        RowView At(int i) => w._views[w._doc.Blocks[i].Id];
        void Select(int i, int from, int to)
        {
            w.FocusRow(w._doc.Blocks[i].Id);
            var box = At(i).Box;
            box.Selection.Select(PointerAt(box.Document, from), PointerAt(box.Document, to));
        }
        void Type(int i, string text)
        {
            var box = At(i).Box;
            box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, text))
            {
                RoutedEvent = UIElement.TextInputEvent,
            });
            w.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
        }

        CaretAt(w._doc.Blocks[0], 5);
        Type(0, "X");
        Check(w._doc.Blocks[0].Text.StartsWith("BlackX"), "typing into a colored run");
        Select(0, 13, 16); // inside the navy run
        w.Format.Exec("bold");
        Select(0, w._doc.Blocks[0].Text.Length - 5, w._doc.Blocks[0].Text.Length);
        w.Format.ApplyColor("#000000", true);
        Select(2, 0, 7);
        Type(2, "typed over ");
        Select(0, 0, 5); // typing over colored text keeps its color
        Type(0, "Dark");
        CaretAt(w._doc.Blocks[1], 5);
        w.SplitRow(At(1));
        Check(RowJoin.Try(w, CaretAt(w._doc.Blocks[2], 0), -1), "split and join");
        w.Look.SetDark(!dark); // switching while editing changes nothing
        w.Look.SetDark(dark);
        CaretAt(w._doc.Blocks[1], w._doc.Blocks[1].Text.Length);
        Type(1, " more");
        w.PasteInto(At(1), new DataObject(DataFormats.UnicodeText, " pasted"), false);
        w.FocusRow(w._doc.Blocks[1].Id);
        w.Format.Exec("underline");
        w.CommitTyping();

        var file = Path.Combine(_dir, dark ? "dark.scriber" : "light.scriber");
        Check(w._files.SaveTo(file), "save the colors");
        var saved = DocFile.Load(file);
        for (int i = 0; i < saved.Blocks.Count; i++) saved.Blocks[i].Id = i.ToString();
        saved.Joined = null; // random ids too
        return DocFile.ToJson(saved);
    }

    void CheckViewSettings()
    {
        var r = KeyRows((0, "one"), (1, "two"));
        var root = (FrameworkElement)w.Content;
        double Height()
        {
            root.Measure(new Size(1300, 760));
            root.Arrange(new Rect(0, 0, 1300, 760));
            root.UpdateLayout();
            return w._views[r[0].Id].Root.ActualHeight;
        }
        double roomy = Height();
        w.Look.SetCompact(true);
        double compact = Height();
        Check(compact < roomy - 6, $"compact spacing makes rows lower ({roomy} -> {compact})");
        w.Look.SetCompact(false);
        Check(Height() == roomy, "and back");

        w.Look.SetZoom(9);
        Check(w.Look.Zoom == 2.5 && w.Page.LayoutTransform is ScaleTransform { ScaleX: 2.5 }, "zoom stops at 250%");
        w.Look.SetZoom(1);
        Check(w.Page.LayoutTransform == Transform.Identity, "zoom back to 100%");

        Check(w.SaveDraftButton.Visibility == Visibility.Visible, "an unsaved outline offers Save as file");
        Check(w._files.SaveTo(Path.Combine(_dir, "view.scriber")) && w.SaveDraftButton.Visibility == Visibility.Collapsed, "a saved one doesn't");
    }

    void CheckPanels()
    {
        w.Sheet.Toggle();
        Check(w.Sheet.IsOpen && w.SheetLeft.Children.Count > 0, "F1 shows the shortcuts");
        w.Escape(true);
        Check(!w.Sheet.IsOpen, "Esc closes them first");

        var r = KeyRows((0, "one"));
        w._doc.Comments.Add(new Comment { BlockId = r[0].Id, Author = "Ann", Text = "open from the start", CreatedAt = DateTimeOffset.UtcNow, ModifiedAt = DateTimeOffset.UtcNow });
        w.NameBox.Text = "Smoke Author";
        w.Review.ShowAll();
        Check(Texts(w.CommentsList).Contains("open from the start") && Texts(w.CommentsList).Contains("Respond"), "threads are open without a click");
        Check(w.NameLine.Visibility == Visibility.Visible && w.NameEdit.Visibility == Visibility.Collapsed, "a name already given isn't asked again");
        w.NameChange.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(w.NameEdit.Visibility == Visibility.Visible, "and can be changed");
        w.NameBox.Text = "";
        w.Review.RenderReview();
        Check(w.NameEdit.Visibility == Visibility.Visible, "with no name, it's asked");
        w.NameBox.Text = "Smoke Author";
        w.Review.NameFocusLost(null); // Alt+Tab
        w.Review.RenderReview();
        Check(w.NameEdit.Visibility == Visibility.Visible, "a name being typed survives leaving the window");
        w.Review.NameFocusLost(w.OutlineScroll);
        Check(w.NameLine.Visibility == Visibility.Visible, "and is done when focus moves elsewhere in it");
        w.Review.ToggleReview();

        // its own button and popup: a popup inside the hidden window never reports open
        var button = new System.Windows.Controls.Button();
        var popup = new System.Windows.Controls.Primitives.Popup();
        ViewOptions.Toggles(button, popup);
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(popup.IsOpen && !button.IsHitTestVisible, "a popup's button can't be clicked while it is open");
        popup.IsOpen = false;
        var wait = new DispatcherFrame(); // Closed comes later
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => { timer.Stop(); wait.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(wait);
        Check(button.IsHitTestVisible, "and can again once it has closed");
    }

    static string Texts(DependencyObject d)
    {
        var own = d switch
        {
            System.Windows.Controls.TextBlock t => new TextRange(t.ContentStart, t.ContentEnd).Text,
            System.Windows.Controls.ContentControl { Content: string s } => s,
            _ => "",
        };
        return own + " " + string.Join(" ", LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().Select(Texts));
    }

    /// <summary>A small outline with a review, drawn in both themes.</summary>
    void CheckLooks()
    {
        var doc = new Doc { Title = "Weekend trip" };
        Block Row(int level, string type, params TextRun[] runs)
        {
            var b = new Block { Level = level, Type = type, Runs = runs.ToList() };
            doc.Blocks.Add(b);
            return b;
        }
        TextRun T(string text, string? color = null, bool? bold = null) => new() { Text = text, Color = color, Bold = bold };
        Row(0, "none", T("Travel", bold: true));
        var train = Row(1, "bullet", T("Book the train before Friday"));
        Row(2, "number", T("Window seat if the early one has any left"));
        Row(2, "number", T("Check the return time"));
        var bags = Row(1, "bullet", T("Pack bags: "), T("charger", "#000000"), T(", "), T("tickets", "#C00000"), T(" and "), T("map", "#002060"));
        Row(0, "none", T("Food", bold: true));
        Row(1, "bullet", T("Lunch near the harbour"));
        Row(2, "bullet", T("Ask about the Saturday market"));
        Row(0, "none", T("Budget", bold: true));
        var now = new DateTimeOffset(2026, 12, 20, 10, 30, 0, TimeSpan.Zero);
        var first = new Comment { BlockId = train.Id, Author = "Ann", Text = "The 8:10 is cheaper than the 9:00.", CreatedAt = now, ModifiedAt = now };
        first.Replies.Add(new Message { Author = "Sam", Text = "Booked it, thanks.", CreatedAt = now, ModifiedAt = now });
        doc.Comments.Add(first);
        doc.Comments.Add(new Comment { BlockId = bags.Id, Author = "Sam", Text = "Add sunscreen.", CreatedAt = now, ModifiedAt = now, Resolved = true });
        w.LoadDocument(doc, null, null);
        w.FocusRow(train.Id);
        w.NameBox.Text = "Ann";
        w.ToastBorder.Visibility = Visibility.Collapsed;
        w.Review.ShowAll();
        w.Review.OpenScope(train.Id, "open");
        w.Review.OpenScope(train.Id, "all");
        ((System.Windows.Controls.Button)w.ScopePanel.Children.OfType<System.Windows.Controls.Border>().Select(x => x.Child).OfType<System.Windows.Controls.DockPanel>()
            .First().Children[0]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent)); // All rows

        foreach (var (dark, suffix) in new[] { (false, ""), (true, "-dark") })
        {
            w.Look.SetDark(dark);
            Shot((FrameworkElement)w.Content, 1300, 760, $"smoke{suffix}.png");
            Check(w._views[train.Id].Root.ActualHeight >= 40, "rows lay out");
            w.Sheet.Toggle();
            Shot((FrameworkElement)w.Content, 1000, 700, $"smoke-sheet{suffix}.png");
            w.Sheet.Close();
            Shot((FrameworkElement)w.ViewPopup.Child, 250, 330, $"smoke-view{suffix}.png");
            Shot(w.FileMenu(), 340, 400, $"smoke-menu{suffix}.png"); // never opened: only its look
        }
        w.Look.SetDark(false);
        // parts that only exist once something is opened still have to take their look
        foreach (System.Windows.Controls.Control part in new System.Windows.Controls.Control[]
                 { new System.Windows.Controls.ComboBoxItem { Content = "item" }, new System.Windows.Controls.ToolTip { Content = "tip" } })
        {
            part.Measure(new Size(200, 100));
            Check(part.DesiredSize.Height > 0, part.GetType().Name + " takes its look");
        }
    }

    static void Shot(FrameworkElement root, int width, int height, string name)
    {
        var size = new Size(width, height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen()) dc.DrawRectangle(Theme.Of("Bg"), null, new Rect(size));
        bmp.Render(bg);
        bmp.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(Path.Combine(PortablePaths.DataDir, name));
        png.Save(fs);
    }
}
