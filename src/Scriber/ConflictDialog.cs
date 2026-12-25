using System.Windows;
using System.Windows.Controls;

namespace Scriber;

enum ConflictChoice { NotNow, KeepCopy, TakeDisk, Overwrite }

/// <summary>Asks what to do when the file on disk changed under the open outline. No button is the default, so a key
/// typed just as it appears chooses nothing.</summary>
static class ConflictDialog
{
    public static ConflictChoice Show(Window? owner, string name)
    {
        var choice = ConflictChoice.NotNow;
        var window = new Window
        {
            Title = AppInfo.Name, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            Owner = owner, ShowInTaskbar = owner == null,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        window.SetResourceReference(Window.BackgroundProperty, "Bg");
        window.SetResourceReference(Window.ForegroundProperty, "Text");
        var panel = new StackPanel { Margin = new Thickness(20), Width = 440 };
        panel.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = $"{name} was changed on disk since Scriber last opened or saved it (another program, cloud sync or a " +
                   "copied file).\n\nYour changes are still on screen, and nothing has been overwritten.",
        });
        foreach (var (text, c) in new[]
        {
            ("Keep mine as a copy (leaves that file alone)", ConflictChoice.KeepCopy),
            ("Use the version on disk (mine goes to backups)", ConflictChoice.TakeDisk),
            ("Overwrite it with mine (that version goes to backups)", ConflictChoice.Overwrite),
            ("Not now (don't save yet)", ConflictChoice.NotNow),
        })
        {
            var button = new Button
            {
                Content = text, Style = (Style)Application.Current.FindResource("Btn"), Focusable = true, Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(10, 5, 10, 5), IsCancel = c == ConflictChoice.NotNow,
            };
            button.Click += (_, _) =>
            {
                choice = c;
                window.Close();
            };
            panel.Children.Add(button);
        }
        window.Content = panel;
        window.ShowDialog();
        return choice;
    }
}
