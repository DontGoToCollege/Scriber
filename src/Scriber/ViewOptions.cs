using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Scriber;

/// <summary>How this PC shows outlines: dark mode, zoom and compact spacing (kept in the settings, never in the
/// document), and the View menu.</summary>
sealed class ViewOptions(MainWindow w)
{
    public double Zoom { get; private set; } = 1;
    bool _compact;
    public double Pad => _compact ? 2 : 7; // above and below a row's text

    public void Wire()
    {
        Toggles(w.ViewButton, w.ViewPopup);
        w.DarkCheck.Click += (_, _) => SetDark(w.DarkCheck.IsChecked == true);
        w.CompactCheck.Click += (_, _) => SetCompact(w.CompactCheck.IsChecked == true);
        w.ZoomOut.Click += (_, _) => SetZoom(Zoom - 0.1);
        w.ZoomIn.Click += (_, _) => SetZoom(Zoom + 0.1);
        w.ZoomReset.Click += (_, _) => SetZoom(1);
        // on the scroller, so it comes before the row's own wheel handling
        w.OutlineScroll.PreviewMouseWheel += (_, e) =>
        {
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != ModifierKeys.Control) return;
            SetZoom(Zoom + (e.Delta > 0 ? 0.1 : -0.1));
            e.Handled = true;
        };
        ShowZoom();
    }

    /// <summary>The button opens and closes its popup. It can't be hit while the popup is open: the press that closes
    /// a StaysOpen="False" popup would otherwise click the button and open it again.</summary>
    internal static void Toggles(ButtonBase button, Popup popup)
    {
        button.Click += (_, _) =>
        {
            popup.IsOpen = !popup.IsOpen;
            button.IsHitTestVisible = !popup.IsOpen;
        };
        popup.Closed += (_, _) => button.Dispatcher.BeginInvoke(() => button.IsHitTestVisible = true, DispatcherPriority.Input);
    }

    /// <summary>This PC's saved choices (the self-check starts from the defaults).</summary>
    public void Start()
    {
        _compact = w._settings.Compact;
        SetZoom(w._settings.Zoom, false);
        w.DarkCheck.IsChecked = Theme.Dark;
        w.CompactCheck.IsChecked = _compact;
    }

    public void SetZoom(double zoom, bool keep = true)
    {
        Zoom = double.IsFinite(zoom) ? Math.Clamp(Math.Round(zoom, 1), 0.5, 2.5) : 1;
        w.Page.LayoutTransform = Zoom == 1 ? Transform.Identity : new ScaleTransform(Zoom, Zoom);
        ShowZoom();
        if (!keep) return;
        w._settings.Zoom = Zoom;
        w._settings.Save();
    }

    void ShowZoom() => w.ZoomReset.Content = $"{Math.Round(Zoom * 100)}%";

    public void SetCompact(bool on)
    {
        _compact = on;
        w.CompactCheck.IsChecked = on;
        w.RenderRows(); // each row takes the new spacing
        w._settings.Compact = on;
        w._settings.Save();
    }

    /// <summary>Changes the colors only: every row's box is filled again from the document, which doesn't change.</summary>
    public void SetDark(bool on)
    {
        w.CommitTyping();
        int caret = -1;
        if (w._active != null && w._views.TryGetValue(w._active, out var a) && a.MadeBox is { IsKeyboardFocused: true } box)
            caret = RowText.CharOffset(box.Document, box.CaretPosition);
        Theme.Apply(on);
        w.DarkCheck.IsChecked = on;
        foreach (var v in w._views.Values)
        {
            v.Shown = default; // the badges are made again in the new colors
            v.Badges.Children.Clear();
            w.LoadBox(v);
        }
        w.RenderRows();
        w.Review.RenderReview();
        WindowFrame.SetTitleBarColors(w);
        if (caret >= 0 && w._views[w._active!].MadeBox is { } again) again.CaretPosition = RowText.PointerAt(again.Document, caret);
        w._settings.Dark = on;
        w._settings.Save();
    }
}
