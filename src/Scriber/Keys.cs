using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Keyboard shortcuts: the window's key handling and the Ctrl+Alt+C color chord.</summary>
public partial class MainWindow
{
    bool _chord;   // Ctrl+Alt+C was pressed; 1 or 2 picks a color

    void StartChord()
    {
        _chord = true;
        _chordTimer.Stop();
        _chordTimer.Start();
        Toast("Color hotkey: press 1 for black or 2 for the last color");
    }

    void EndChord()
    {
        _chord = false;
        _chordTimer.Stop();
    }

    /// <summary>Esc closes what is open or selected first, and only then shows or hides Review (where a typed comment
    /// stays put).</summary>
    internal void Escape(bool review)
    {
        if (_chord) EndChord();
        else if (Sheet.IsOpen) Sheet.Close();
        else if (ViewPopup.IsOpen) ViewPopup.IsOpen = false;
        else if (ColorPopup.IsOpen) ColorPopup.IsOpen = false;
        else if (FindBar.Visibility == Visibility.Visible) Find.CloseFind();
        else if (_selected.Count > 1) FocusRow(_active != null && _selected.Contains(_active) ? _active : TargetRows()[0].Id, Caret.Keep);
        else if (review) Review.ToggleReview();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        RowText.ApplyTyped(); // shortcuts act where the typing ended
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift), alt = mods.HasFlag(ModifierKeys.Alt);
        var focus = Keyboard.FocusedElement;
        var row = (focus as RichTextBox)?.Tag as RowView;
        bool inTextBox = focus is TextBox;
        if (key is not (Key.Up or Key.Down)) _mover?.Forget();

        if (key == Key.F1 || Sheet.IsOpen)
        {
            if (alt && key == Key.F4) return;
            if (key == Key.F1) Sheet.Toggle();
            else if (key == Key.Escape) Sheet.Close();
            e.Handled = true; // nothing behind the sheet gets the key
            return;
        }

        if (key == Key.F9 && mods == ModifierKeys.None)
        {
            Side.Toggle();
            e.Handled = true;
            return;
        }
        if (key == Key.F8 && !alt && !ctrl)
        {
            Review.StepComment(shift ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (alt && ctrl && !shift && key == Key.M && !Keyboard.IsKeyDown(Key.RightAlt))
        {
            if (_active != null) Review.OpenAdd(_active);
            e.Handled = true;
            return;
        }
        if (alt && ctrl && !shift && key == Key.C)
        {
            StartChord();
            e.Handled = true;
            return;
        }
        if (_chord && key is Key.D1 or Key.NumPad1 or Key.D2 or Key.NumPad2)
        {
            EndChord();
            bool black = key is Key.D1 or Key.NumPad1;
            Format.ApplyColor(black ? "#000000" : _doc.LastTextColor, false);
            e.Handled = true;
            return;
        }
        // an open menu or dropdown closes itself
        if (key == Key.Escape && focus is not (MenuItem or System.Windows.Controls.ContextMenu or ComboBoxItem or ComboBox { IsDropDownOpen: true }))
        {
            Escape(focus != TitleBox);
            e.Handled = true;
            return;
        }
        if (ctrl && !alt)
        {
            switch (key)
            {
                case Key.N or Key.T:
                    // Ctrl+Shift+N does nothing
                    if (!shift) Tabs.New();
                    e.Handled = true;
                    return;
                case Key.W when !shift:
                    Tabs.Close();
                    e.Handled = true;
                    return;
                case Key.Tab:
                    Tabs.Step(shift ? -1 : 1);
                    e.Handled = true;
                    return;
                case Key.O:
                    _files.OpenDialog();
                    e.Handled = true;
                    return;
                case Key.S:
                    if (shift) _files.SaveAs();
                    else _files.SaveNow();
                    e.Handled = true;
                    return;
                case Key.D0 or Key.NumPad0:
                    Look.SetZoom(1);
                    e.Handled = true;
                    return;
                case Key.OemPlus or Key.Add:
                    Look.SetZoom(Look.Zoom + 0.1);
                    e.Handled = true;
                    return;
                case Key.OemMinus or Key.Subtract:
                    Look.SetZoom(Look.Zoom - 0.1);
                    e.Handled = true;
                    return;
                case Key.OemCloseBrackets when !shift:
                    Branch.In(_active);
                    e.Handled = true;
                    return;
                case Key.OemOpenBrackets when !shift:
                    Branch.Out();
                    e.Handled = true;
                    return;
                case Key.F:
                    Find.ShowFind();
                    e.Handled = true;
                    return;
                case Key.H when !shift:
                    Find.ShowReplace();
                    e.Handled = true;
                    return;
                case Key.A when shift && !inTextBox:
                    SelectAllRows();
                    e.Handled = true;
                    return;
            }
        }
        if (key == Key.F3 && !alt)
        {
            Find.Again(shift ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (focus == ReplaceBox && key == Key.Enter)
        {
            Find.ReplaceOne();
            e.Handled = true;
            return;
        }
        if (focus == FindBox)
        {
            if (key != Key.Enter) return;
            Find.StepFind(shift ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (inTextBox || SideList.IsKeyboardFocusWithin) return; // Delete there must not remove rows

        if (ctrl && key == Key.Z)
        {
            Undo();
            e.Handled = true;
            return;
        }
        if (ctrl && key == Key.Y)
        {
            Redo();
            e.Handled = true;
            return;
        }
        if (alt && key is Key.Left or Key.Right)
        {
            ChangeIndent(key == Key.Right ? 1 : -1);
            e.Handled = true;
            return;
        }
        if (alt && !ctrl && key is Key.Up or Key.Down)
        {
            MoveAmongSiblings(key == Key.Up ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (alt && key == Key.Enter && row != null)
        {
            AddRow(row.B, Math.Max(0, row.B.Level - 1));
            e.Handled = true;
            return;
        }
        if (key == Key.Tab && !ctrl && !alt)
        {
            ChangeIndent(shift ? -1 : 1);
            e.Handled = true;
            return;
        }

        bool many = _selected.Count > 1;
        bool rowsFocused = row == null && _selected.Count > 0;
        bool rowMode = many || rowsFocused; // rows are selected, not text
        int dir = key == Key.Up ? -1 : key == Key.Down ? 1 : 0;

        if (Rich.OnKey(key, mods, row != null || rowMode))
        {
            e.Handled = true;
            return;
        }

        // rows: copy and cut (also the row being typed in when no text is selected), paste over, duplicate
        if (ctrl && !alt && !shift && key is Key.C or Key.X && (rowMode || (row != null && row.Box.Selection.IsEmpty)))
        {
            CopyRows(key == Key.X);
            e.Handled = true;
            return;
        }
        if (ctrl && !alt && key == Key.V && rowMode)
        {
            PasteOver(SafeClipboard(), shift);
            e.Handled = true;
            return;
        }
        if (ctrl && !alt && !shift && key == Key.D)
        {
            DuplicateRows();
            e.Handled = true;
            return;
        }
        // Ctrl+A selects the row's text, and pressed again, all rows
        if (ctrl && !alt && !shift && key == Key.A && (rowMode || (row != null && AllTextSelected(row))))
        {
            SelectAllRows();
            e.Handled = true;
            return;
        }
        // Shift+Up/Down past the row's first or last line selects rows
        if (shift && !ctrl && !alt && dir != 0 && (rowMode || (row != null && OnEdgeLine(row.Box, dir))))
        {
            ExtendRows(dir);
            e.Handled = true;
            return;
        }
        if (rowMode && mods == ModifierKeys.None && dir != 0)
        {
            if (!MoveToRow(dir) && _active != null) FocusRow(_active); // at the first or last row: back to just that row
            e.Handled = true;
            return;
        }
        if (ctrl && !alt && key is Key.B or Key.I or Key.U && (row != null || rowMode))
        {
            Format.Exec(key == Key.B ? "bold" : key == Key.I ? "italic" : "underline");
            e.Handled = true;
            return;
        }

        // Backspace at the start of a row, or Delete at its end, joins it with its neighbour
        if (!alt && !rowMode && row != null && (key == Key.Back || (key == Key.Delete && !shift)) && RowJoin.Try(this, row, key == Key.Back ? -1 : 1))
        {
            e.Handled = true;
            return;
        }

        // Delete and Backspace edit text while typing; they remove rows only for an empty row or several selected rows.
        if (key == Key.Delete && !ctrl && !alt)
        {
            if (many || rowsFocused || (row != null && row.B.Runs.Count == 0))
            {
                RemoveSelected(false);
                e.Handled = true;
            }
            return;
        }
        if (key == Key.Back && !alt)
        {
            if (ctrl && many) ClearSelectedText();
            else if (many || rowsFocused || (row != null && row.B.Runs.Count == 0)) RemoveSelected(true);
            else return;
            e.Handled = true;
            return;
        }
        if (row == null) return;
        if (ctrl && shift && key == Key.V)
        {
            PasteInto(row, SafeClipboard(), true);
            e.Handled = true;
            return;
        }
        if (key == Key.Enter && !shift && !ctrl && !alt)
        {
            SplitRow(row);
            e.Handled = true;
            return;
        }
        if ((key is Key.Up or Key.Down && mods == ModifierKeys.None) ||
            (key is Key.Left or Key.Right && mods is ModifierKeys.None or ModifierKeys.Control))
            e.Handled = Mover.Move(row, key);
    }

    CaretMover? _mover;
    internal CaretMover Mover => _mover ??= new(this);

    static IDataObject? SafeClipboard()
    {
        try
        {
            return Clipboard.GetDataObject();
        }
        catch
        {
            return null;
        }
    }
}
