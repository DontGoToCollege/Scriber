using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Scriber;

/// <summary>The toolbar, the File menu and the document's own view settings.</summary>
public partial class MainWindow
{
    void ShowFileMenu() => FileMenu().IsOpen = true;

    internal ContextMenu FileMenu()
    {
        var m = new ContextMenu { PlacementTarget = FileButton, Placement = PlacementMode.Bottom };
        MenuItem Item(string text, string? keys, Action click)
        {
            var mi = new MenuItem { Header = text, InputGestureText = keys ?? "" };
            mi.Click += (_, _) => click();
            return mi;
        }
        m.Items.Add(Item("New", "Ctrl+N", Tabs.New));
        m.Items.Add(Item("Open…", "Ctrl+O", _files.OpenDialog));
        var recent = new MenuItem { Header = "Open recent" };
        foreach (var p in _settings.Recent.Where(File.Exists))
        {
            var path = p;
            bool draft = string.Equals(Path.GetDirectoryName(Path.GetFullPath(p)), Path.GetFullPath(PortablePaths.UnsavedDir),
                StringComparison.OrdinalIgnoreCase);
            var label = draft ? $"Unsaved draft from {File.GetLastWriteTime(p):g}" : $"{Path.GetFileName(p)}   ({Path.GetDirectoryName(p)})";
            recent.Items.Add(Item(label, null, () =>
            {
                Tabs.Open(path);
            }));
        }
        recent.IsEnabled = recent.Items.Count > 0;
        m.Items.Add(recent);
        m.Items.Add(Item("Save", "Ctrl+S", () => _files.SaveNow()));
        m.Items.Add(Item("Save as…", "Ctrl+Shift+S", () => _files.SaveAs()));
        m.Items.Add(Item("Close tab", "Ctrl+W", Tabs.Close));
        m.Items.Add(_safety.RestoreMenu(Item));
        m.Items.Add(new Separator());
        m.Items.Add(Item("Merge a review copy…", null, MergeDialog));
        m.Items.Add(new Separator());
        m.Items.Add(Exports.Menu(Item));
        m.Items.Add(Item("Print or save as PDF…", null, Exports.Print));
        m.Items.Add(new Separator());
        FileType.AddMenuItems(m, Item);
        m.Items.Add(new Separator());
        m.Items.Add(Item("Exit", "Alt+F4", Close));
        return m;
    }

    // ---------- toolbar ----------

    void WireToolbar()
    {
        FileButton.Click += (_, _) => ShowFileMenu();
        SaveDraftButton.Click += (_, _) => _files.SaveNow();
        ReviewToggle.Click += (_, _) => Review.ToggleReview();
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => Redo();
        BoldButton.Click += (_, _) => Format.Exec("bold");
        ItalicButton.Click += (_, _) => Format.Exec("italic");
        UnderlineButton.Click += (_, _) => Format.Exec("underline");
        FontBox.ItemsSource = Fonts;
        FontBox.SelectionChanged += (_, _) =>
        {
            if (!_syncing && FontBox.SelectedItem is string f) Format.ApplyFont(f);
        };
        SizeBox.ItemsSource = Sizes;
        SizeBox.SelectionChanged += (_, _) =>
        {
            if (!_syncing && SizeBox.SelectedItem is int px) Format.ApplySize(px);
        };
        ColorApply.Click += (_, _) => Format.ApplyColor(_doc.LastTextColor, true);
        ViewOptions.Toggles(ColorMenu, ColorPopup);
        foreach (var c in TextColors)
        {
            var b = new Button
            {
                Style = (Style)FindResource("Tool"), Width = 24, Height = 24, MinWidth = 24, Margin = new Thickness(2),
                Background = Br(c), BorderThickness = new Thickness(1), ToolTip = c,
            };
            b.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "Faint");
            System.Windows.Automation.AutomationProperties.SetName(b, c); // a name for screen readers and UI Automation
            b.Click += (_, _) =>
            {
                ColorPopup.IsOpen = false;
                Format.ApplyColor(c, true);
            };
            ColorGrid.Children.Add(b);
        }
        BulletButton.Click += (_, _) => LineType("bullet");
        NumberButton.Click += (_, _) => LineType("number");
        OutdentButton.Click += (_, _) => ChangeIndent(-1);
        IndentButton.Click += (_, _) => ChangeIndent(1);
        AddButton.Click += (_, _) =>
        {
            if (ActiveBlock() is { } b) AddRow(b, b.Level);
        };
        CommentButton.Click += (_, _) =>
        {
            if (_active != null) Review.OpenAdd(_active);
        };
        ExpandButton.Click += (_, _) => SetAllCollapsed(false);
        CollapseButton.Click += (_, _) => SetAllCollapsed(true);
        NumbersCheck.Click += (_, _) => ChangeView(() => _doc.ShowNumbers = NumbersCheck.IsChecked == true);
        ColoredCheck.Click += (_, _) => ChangeView(() => _doc.ColoredRows = ColoredCheck.IsChecked == true);
        IntensitySlider.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            _doc.RowColorIntensity = IntensitySlider.Value;
            Touch(); // becomes one undo step once the slider stops moving
            RenderRows();
        };
        RainbowChoice.Click += (_, _) => ChangeView(() => _doc.Colorway = "rainbow");
        NeonChoice.Click += (_, _) => ChangeView(() => _doc.Colorway = "neon");
        TitleBox.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            _doc.Title = TitleBox.Text;
            Touch();
        };
        TitleBox.LostKeyboardFocus += (_, _) => CommitTyping();
    }

    void ChangeView(Action change)
    {
        Mark();
        change();
        Commit();
        RenderRows();
    }

    /// <summary>Puts the document's view settings into the toolbar.</summary>
    internal void SyncViewControls()
    {
        _syncing = true;
        NumbersCheck.IsChecked = _doc.ShowNumbers;
        ColoredCheck.IsChecked = _doc.ColoredRows;
        IntensitySlider.Value = _doc.RowColorIntensity;
        NeonChoice.IsChecked = _doc.Colorway == "neon";
        RainbowChoice.IsChecked = _doc.Colorway != "neon";
        if (TitleBox.Text != _doc.Title) TitleBox.Text = _doc.Title;
        _syncing = false;
        Format.RefreshFormatControls();
    }
}
