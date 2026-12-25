using System.Windows;
using System.Windows.Controls;

namespace Scriber;

/// <summary>A small window in the app's look, for the questions built in code.</summary>
static class SmallDialog
{
    public static Window Make(Window? owner, string title, FrameworkElement content)
    {
        content.Margin = new Thickness(20);
        var window = new Window
        {
            Title = title, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Content = content,
            Owner = owner is { IsVisible: true } ? owner : null, ShowInTaskbar = owner == null, FontSize = 13,
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        window.SetResourceReference(Window.BackgroundProperty, "Bg");
        window.SetResourceReference(Window.ForegroundProperty, "Text");
        window.SourceInitialized += (_, _) => WindowFrame.SetTitleBarColors(window);
        return window;
    }

    public static Button Button(string text, bool primary = false) => new()
    {
        Content = text, Style = (Style)Application.Current.FindResource(primary ? "Primary" : "Btn"), Focusable = true,
        MinWidth = 84, Margin = new Thickness(8, 0, 0, 0),
    };

    public static StackPanel Buttons(params Button[] buttons)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        foreach (var b in buttons) p.Children.Add(b);
        return p;
    }
}
