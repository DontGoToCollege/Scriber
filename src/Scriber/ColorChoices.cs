using System.Windows;
using System.Windows.Controls;

namespace Scriber;

/// <summary>The lower part of the color menu: any text color, and the highlight colors.</summary>
sealed class ColorChoices(MainWindow w)
{
    static readonly string[] Highlights = { RichText.DefaultHighlight, "#B9F6CA", "#B3E5FC", "#F8BBD0", "#FFCC80", "#E1BEE7" };

    internal Func<string, string?>? _smokePick; // the self-check's answer to the picker

    public void Wire()
    {
        var into = w.ColorMore;
        into.Children.Add(Wide("Custom color…", () =>
        {
            if (Pick(w._doc.LastTextColor) is { } hex) w.Format.ApplyColor(hex, true);
        }));
        var heading = new TextBlock { Text = "Highlight", FontSize = 11.5, Margin = new Thickness(4, 6, 0, 2) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        into.Children.Add(heading);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in Highlights)
        {
            var b = new Button
            {
                Style = (Style)w.FindResource("Tool"), Width = 24, Height = 24, MinWidth = 24, Margin = new Thickness(2),
                Background = MainWindow.Br(c), BorderThickness = new Thickness(1), ToolTip = "Highlight " + c,
            };
            b.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "Faint");
            System.Windows.Automation.AutomationProperties.SetName(b, "Highlight " + c);
            b.Click += (_, _) => Apply(c);
            row.Children.Add(b);
        }
        into.Children.Add(row);
        into.Children.Add(Wide("Custom highlight…", () =>
        {
            if (Pick(w.Rich.LastHighlight) is { } hex) w.Rich.Highlight(hex);
        }));
        into.Children.Add(Wide("No highlight", () => Apply(null)));
    }

    void Apply(string? highlight)
    {
        w.ColorPopup.IsOpen = false;
        w.Rich.Highlight(highlight);
    }

    string? Pick(string now)
    {
        w.ColorPopup.IsOpen = false;
        return w._smoke ? _smokePick?.Invoke(now) : ColorPicker.Ask(w, now);
    }

    Button Wide(string text, Action click)
    {
        var b = new Button
        {
            Content = text, Style = (Style)w.FindResource("Tool"), FontSize = 12, Height = 26, HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        b.Click += (_, _) => click();
        return b;
    }
}
