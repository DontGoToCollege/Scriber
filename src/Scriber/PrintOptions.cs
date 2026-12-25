using System.Windows;
using System.Windows.Controls;

namespace Scriber;

/// <summary>What goes on paper, and the small window that asks.</summary>
record PrintOptions(bool Comments = true, bool Resolved = true, bool RowNumbers = false, bool Plain = false)
{
    public static PrintOptions? Ask(Window owner, PrintOptions now)
    {
        var panel = new StackPanel { Width = 300 };
        CheckBox Box(string text, bool on)
        {
            var box = new CheckBox { Content = text, IsChecked = on, Focusable = true, Margin = new Thickness(0, 0, 0, 10) };
            panel.Children.Add(box);
            return box;
        }
        var comments = Box("Comments", now.Comments);
        var resolved = Box("Resolved comments too", now.Resolved);
        var numbers = Box("Row numbers", now.RowNumbers);
        var plain = Box("Black text, no highlights", now.Plain);
        var ok = SmallDialog.Button("Print…", true);
        ok.IsDefault = true;
        var cancel = SmallDialog.Button("Cancel");
        cancel.IsCancel = true;
        panel.Children.Add(SmallDialog.Buttons(ok, cancel));
        var window = SmallDialog.Make(owner, "Print", panel);
        ok.Click += (_, _) => window.DialogResult = true;
        return window.ShowDialog() == true
            ? new(comments.IsChecked == true, resolved.IsChecked == true, numbers.IsChecked == true, plain.IsChecked == true)
            : null;
    }
}
