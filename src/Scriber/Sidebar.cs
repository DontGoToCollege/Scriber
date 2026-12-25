using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Scriber;

/// <summary>The outline sidebar (F9): the top three levels as a list to jump from. Shown or not is this PC's setting.</summary>
sealed class Sidebar(MainWindow w)
{
    public sealed record Entry(string Id, int Level, string Text)
    {
        public Thickness Indent => new(Level * 14, 0, 0, 0);
        public FontWeight Weight => Level == 0 ? FontWeights.SemiBold : FontWeights.Normal;
    }

    const int Levels = 3;
    List<Entry> _entries = new();
    bool _queued;

    public bool IsOpen => w.SideBar.Visibility == Visibility.Visible;

    public void Wire()
    {
        w.SidebarCheck.Click += (_, _) => Show(w.SidebarCheck.IsChecked == true);
        w.SideList.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is Entry entry) Jump(entry.Id);
        };
        w.SideList.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || w.SideList.SelectedItem is not Entry entry) return;
            Jump(entry.Id);
            e.Handled = true;
        };
    }

    public void Toggle() => Show(!IsOpen);

    public void Show(bool on, bool keep = true)
    {
        bool hadFocus = w.SideBar.IsKeyboardFocusWithin;
        w.SideBar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        w.SidebarCheck.IsChecked = on;
        Update();
        if (!on && hadFocus && w._active != null) w.FocusRow(w._active, MainWindow.Caret.Keep, true);
        if (!keep) return;
        w._settings.Sidebar = on;
        w._settings.Save();
    }

    public void Queue()
    {
        if (_queued || !IsOpen) return;
        _queued = true;
        w.Dispatcher.BeginInvoke(Update, DispatcherPriority.Background);
    }

    /// <summary>Lists the rows again if they differ, and marks the one the active row is under.</summary>
    public void Update()
    {
        _queued = false;
        if (!IsOpen) return;
        var entries = new List<Entry>();
        Entry? here = null;
        bool past = false;
        foreach (var b in w._doc.Blocks)
        {
            var text = b.Level < Levels ? b.Text.Replace('\n', ' ').Trim() : "";
            if (text.Length > 0)
            {
                entries.Add(new(b.Id, b.Level, text));
                if (!past) here = entries[^1];
            }
            past |= b.Id == w._active;
        }
        if (!entries.SequenceEqual(_entries)) w.SideList.ItemsSource = _entries = entries;
        w.SideList.SelectedItem = here;
    }

    /// <summary>Goes to a row, unfolding (and leaving a focused branch) as far as needed, with the row near the top.</summary>
    public void Jump(string id)
    {
        int i = w.Index(id);
        if (i < 0) return;
        w.CommitTyping();
        if (OutlineTree.Reveal(w._doc.Blocks, i))
        {
            w.Touch();
            w.RenderRows();
        }
        w.FocusRow(id, MainWindow.Caret.End);
        if (!w._smoke) w._views[id].Root.BringIntoView(new Rect(0, 0, 1, w.OutlineScroll.ViewportHeight));
    }
}
