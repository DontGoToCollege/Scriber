using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Scriber;

/// <summary>The F1 sheet of keyboard and mouse shortcuts, over the window until Esc, F1 or a click beside it.</summary>
sealed class CheatSheet(MainWindow w)
{
    static readonly (string Title, (string Keys, string Does)[] Rows)[] Left =
    {
        ("Write", new[]
        {
            ("Enter", "New row"), ("Alt+Enter", "New row one level up"), ("Shift+Enter", "Line break inside a row"),
            ("Tab / Shift+Tab, Alt+→ / Alt+←", "Indent / outdent"), ("Alt+↑ / Alt+↓", "Move the row up or down"),
            ("Backspace / Delete at a row's ends", "Join with the row above / below"), ("Ctrl+Z / Ctrl+Y", "Undo / redo"),
        }),
        ("Rows", new[]
        {
            ("Click-drag, Ctrl or Shift+click", "Select rows"), ("Shift+↑ / Shift+↓", "Select rows from the keyboard"),
            ("Ctrl+Shift+A, or Ctrl+A twice", "Select all rows"), ("Ctrl+C / X / V", "Copy, cut, paste rows"), ("Ctrl+D", "Duplicate"),
            ("Delete (empty or several rows)", "Remove with everything under"), ("Backspace (same)", "Remove, keep what is under"),
            ("Alt+click", "Fold or unfold a level"), ("Alt+Shift+click", "Fold or unfold everything"),
            ("Ctrl+] / Ctrl+[", "Focus on the row's branch / go out"),
        }),
    };

    static readonly (string Title, (string Keys, string Does)[] Rows)[] Right =
    {
        ("Text", new[]
        {
            ("Ctrl+B / I / U", "Bold, italic, underline"), ("Ctrl+Alt+C, then 1", "Black text"), ("Ctrl+Alt+C, then 2", "Last text color"),
            ("Ctrl+Shift+X / Ctrl+Shift+H", "Strikethrough / highlight"), ("Ctrl+K, Ctrl+click", "Add or edit a link, open it"),
            ("Ctrl+Alt+1, 2, 3 / 0", "Heading / normal row"), ("Ctrl+Enter, click the box", "Checkbox: add, tick, untick"),
            ("Ctrl+Shift+V", "Paste as plain text"),
        }),
        ("Review and find", new[]
        {
            ("Double-click", "Comment on the row"), ("Ctrl+Alt+M", "Comment on the selected words"), ("F8 / Shift+F8", "Next / previous open comment"),
            ("Esc", "Close or deselect, else show or hide Review"), ("Ctrl+F / Ctrl+H", "Find / replace"), ("F3 / Shift+F3", "Next / previous match"),
        }),
        ("Files and view", new[]
        {
            ("Ctrl+T (or Ctrl+N) / Ctrl+O", "New tab / open in a tab"), ("Ctrl+W", "Close the tab"),
            ("Ctrl+Tab / Ctrl+Shift+Tab", "Next / previous tab"),
            ("Ctrl+S / Ctrl+Shift+S", "Save / save as"), ("Ctrl+wheel, Ctrl+plus / minus", "Zoom"),
            ("Ctrl+0", "Zoom back to 100%"), ("F9", "Outline sidebar"), ("F1", "This list"),
        }),
    };

    IInputElement? _from; // where typing was when the sheet opened

    public bool IsOpen => w.SheetLayer.Visibility == Visibility.Visible;

    public void Wire()
    {
        w.VersionText.Text = "Scriber " + AppInfo.Version;
        Fill(w.SheetLeft, Left);
        Fill(w.SheetRight, Right);
        w.HelpButton.Click += (_, _) => Toggle();
        w.SheetClose.Click += (_, _) => Close();
        w.SheetLayer.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource == w.SheetLayer) Close();
        };
    }

    static void Fill(StackPanel into, (string Title, (string Keys, string Does)[] Rows)[] groups)
    {
        foreach (var (title, rows) in groups)
        {
            var heading = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
            into.Children.Add(heading);
            foreach (var (keys, does) in rows)
            {
                var line = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var k = new TextBlock { Text = keys, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 10, 0) };
                var d = new TextBlock { Text = does, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
                d.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                Grid.SetColumn(d, 1);
                line.Children.Add(k);
                line.Children.Add(d);
                into.Children.Add(line);
            }
        }
    }

    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }
        _from = Keyboard.FocusedElement;
        w.ViewPopup.IsOpen = w.ColorPopup.IsOpen = false;
        w.SheetLayer.Visibility = Visibility.Visible;
        if (!w._smoke) Keyboard.Focus(w.SheetLayer); // typing must not go into the row behind it
    }

    public void Close()
    {
        if (!IsOpen) return;
        w.SheetLayer.Visibility = Visibility.Collapsed;
        if (w._smoke) return;
        // back to the box that was being typed in; the row if that is gone (it was in a popup, say)
        if (_from is UIElement { IsVisible: true } from && from != w && Keyboard.Focus(from) == from) return;
        if (w._active != null) w.FocusRow(w._active, MainWindow.Caret.Keep, true);
    }
}
