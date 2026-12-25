using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Scriber;

/// <summary>Links in row text. An outline can come from a stranger, so only http, https and mailto addresses are ever
/// kept as links or handed to Windows; anything else stays plain text.</summary>
static class Links
{
    public const string Ink = "#1D4ED8";

    /// <summary>The address if it is one Scriber may open, else null.</summary>
    public static Uri? Safe(string? url) =>
        url != null && url.Length <= 2000 && !url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) &&
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto" ? u : null;

    /// <summary>What someone typed as an address ("example.com", "pat@example.com"), or null if it can't be a link.</summary>
    public static string? Typed(string text)
    {
        var s = text.Trim();
        // "name:" that isn't a host with a port is another kind of address (file:, javascript:), not a web one
        if (!s.Contains("://") && !s.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^[a-zA-Z][\w+\-]*:")) return null;
            s = (s.Contains('@') && !s.Contains('/') ? "mailto:" : "https://") + s;
        }
        return Safe(s) == null ? null : s;
    }

    /// <summary>Hands an address to Windows. The self-check replaces it.</summary>
    internal static Action<string> Shell = address => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    public static bool Open(string? url)
    {
        if (Safe(url) is not { } u) return false;
        try
        {
            Shell(u.AbsoluteUri);
            return true;
        }
        catch (Exception ex)
        {
            PortablePaths.Log("link not opened: " + ex.Message);
            return false;
        }
    }

    /// <summary>The address box of Ctrl+K. Null is Cancel, "" removes the link.</summary>
    public static string? Ask(Window? owner, string now)
    {
        var box = new TextBox { Text = now };
        var ok = SmallDialog.Button("OK", true);
        ok.IsDefault = true;
        var cancel = SmallDialog.Button("Cancel");
        cancel.IsCancel = true;
        var panel = new StackPanel { Width = 420 };
        panel.Children.Add(new TextBlock { Text = "Web or mail address (empty removes the link)", Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(box);
        panel.Children.Add(SmallDialog.Buttons(ok, cancel));
        System.Windows.Automation.AutomationProperties.SetName(box, "Link address");
        var window = SmallDialog.Make(owner, "Link", panel);
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return window.ShowDialog() == true ? box.Text : null;
    }
}
