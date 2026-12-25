using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Scriber;

/// <summary>The window's frame: title bar colors, and restoring and saving its size and place.</summary>
static class WindowFrame
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();

    /// <summary>Title bar in the app's own colors (Windows 11; older Windows keeps its default bar).</summary>
    public static void SetTitleBarColors(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var bg = (Color)ColorConverter.ConvertFromString(AppInfo.Background);
        var text = (Color)ColorConverter.ConvertFromString(AppInfo.Text);
        int dark = 0;
        int caption = bg.R | (bg.G << 8) | (bg.B << 16);
        int captionText = text.R | (text.G << 8) | (text.B << 16);
        DwmSetWindowAttribute(hwnd, 20 /* dark mode */, ref dark, sizeof(int));
        DwmSetWindowAttribute(hwnd, 35 /* caption color */, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36 /* caption text */, ref captionText, sizeof(int));
    }

    public static void ApplyPlacement(Window window, Settings settings)
    {
        window.Width = Math.Max(window.MinWidth, settings.Width);
        window.Height = Math.Max(window.MinHeight, settings.Height);
        if (!double.IsNaN(settings.Left) && !double.IsNaN(settings.Top))
        {
            // only restore the position if it is still on a visible screen
            var vl = SystemParameters.VirtualScreenLeft;
            var vt = SystemParameters.VirtualScreenTop;
            var vr = vl + SystemParameters.VirtualScreenWidth;
            var vb = vt + SystemParameters.VirtualScreenHeight;
            if (settings.Left > vl - 50 && settings.Left < vr - 100 && settings.Top > vt - 10 && settings.Top < vb - 100)
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = settings.Left;
                window.Top = settings.Top;
            }
        }
        // set once the window exists at its saved spot; set earlier, it maximizes on the main screen
        // (not for a window that opens without focus: maximizing would give it the focus)
        if (settings.Maximized)
            window.SourceInitialized += (_, _) =>
            {
                if (window.ShowActivated) window.WindowState = WindowState.Maximized;
            };
    }

    public static void SavePlacement(Window window, Settings settings)
    {
        var r = window.WindowState != WindowState.Normal ? window.RestoreBounds : new Rect(window.Left, window.Top, window.Width, window.Height);
        if (!r.IsEmpty)
        {
            // Left/Top read back at this screen's scale, but a new window places them at the main screen's scale:
            // save them at the main screen's scale, or a window closed on a screen at another scale creeps away
            var k = VisualTreeHelper.GetDpi(window).DpiScaleX / (GetDpiForSystem() / 96.0);
            settings.Left = r.Left * k;
            settings.Top = r.Top * k;
            settings.Width = r.Width;
            settings.Height = r.Height;
        }
        settings.Maximized = window.WindowState == WindowState.Maximized;
        settings.Save();
    }
}
