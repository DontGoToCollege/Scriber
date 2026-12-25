using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Scriber;

/// <summary>Any color: a field to click or drag in (hue across, light to dark down) and a box for its code.</summary>
static class ColorPicker
{
    /// <summary>The color at a place in the field, both from 0 to 1.</summary>
    public static string At(double x, double y)
    {
        x = Math.Clamp(x, 0, 1);
        y = Math.Clamp(y, 0, 1);
        double h = x * 6 % 6, mix = 1 - Math.Abs(h % 2 - 1);
        var (r, g, b) = (int)h switch
        {
            0 => (1.0, mix, 0.0), 1 => (mix, 1.0, 0.0), 2 => (0.0, 1.0, mix),
            3 => (0.0, mix, 1.0), 4 => (mix, 0.0, 1.0), _ => (1.0, 0.0, mix),
        };
        // the top half fades to white, the bottom half to black
        byte Byte(double v) => (byte)Math.Round(255 * (y < 0.5 ? v + (1 - v) * (1 - 2 * y) : v * (2 - 2 * y)));
        return Hex.Of(Color.FromRgb(Byte(r), Byte(g), Byte(b)));
    }

    public static string? Ask(Window? owner, string now)
    {
        var hues = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (int i = 0; i <= 6; i++) hues.GradientStops.Add(new GradientStop(MainWindow.Br(At(i / 6.0, 0.5)).Color, i / 6.0));
        var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (color, at) in new[] { (Colors.White, 0.0), (Color.FromArgb(0, 255, 255, 255), 0.5), (Color.FromArgb(0, 0, 0, 0), 0.5), (Colors.Black, 1.0) })
            shade.GradientStops.Add(new GradientStop(color, at));
        var field = new Grid { Width = 320, Height = 180, Cursor = Cursors.Cross };
        field.Children.Add(new Rectangle { Fill = hues });
        field.Children.Add(new Rectangle { Fill = shade });
        var code = new TextBox { Text = now, Width = 120 };
        System.Windows.Automation.AutomationProperties.SetName(code, "Color code");
        var preview = new Border { Width = 56, Height = 30, CornerRadius = new CornerRadius(6), Margin = new Thickness(10, 0, 0, 0), BorderThickness = new Thickness(1) };
        preview.SetResourceReference(Border.BorderBrushProperty, "Faint");
        var ok = SmallDialog.Button("OK", true);
        ok.IsDefault = true;
        var cancel = SmallDialog.Button("Cancel");
        cancel.IsCancel = true;

        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        line.Children.Add(new TextBlock { Text = "Code", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        line.Children.Add(code);
        line.Children.Add(preview);
        var panel = new StackPanel();
        panel.Children.Add(field);
        panel.Children.Add(line);
        panel.Children.Add(SmallDialog.Buttons(ok, cancel));
        var window = SmallDialog.Make(owner, "Color", panel);

        void Show()
        {
            var hex = Hex.Parse(code.Text);
            ok.IsEnabled = hex != null;
            preview.Background = hex == null ? null : MainWindow.Br(hex);
        }
        void Pick(MouseEventArgs e)
        {
            var p = e.GetPosition(field);
            code.Text = At(p.X / field.ActualWidth, p.Y / field.ActualHeight);
        }
        code.TextChanged += (_, _) => Show();
        field.MouseLeftButtonDown += (_, e) =>
        {
            field.CaptureMouse();
            Pick(e);
        };
        field.MouseMove += (_, e) =>
        {
            if (field.IsMouseCaptured) Pick(e);
        };
        field.MouseLeftButtonUp += (_, _) => field.ReleaseMouseCapture();
        ok.Click += (_, _) => window.DialogResult = true;
        Show();
        return window.ShowDialog() == true ? Hex.Parse(code.Text) : null;
    }
}
