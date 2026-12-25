using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Scriber;

/// <summary>The window: shared state, start-up and the small helpers every job uses. Each job is a partial file of its own.</summary>
public partial class MainWindow : Window
{
    internal readonly bool _smoke;
    internal readonly Settings _settings = Settings.Load();
    internal Doc _doc = Doc.New();
    internal string? _path;   // the .scriber file, or null while the document has never been saved as a file
    internal string? _draft;  // where an unsaved document autosaves (Scriber-Data\Unsaved)
    internal bool _dirty;
    internal readonly DispatcherTimer _idle;
    readonly DispatcherTimer _toastTimer, _chordTimer;
    internal readonly DispatcherTimer _autosave;

    internal bool _syncing; // controls are being set from the document, not by the user

    internal string? _active;
    internal readonly HashSet<string> _selected = new();
    internal int _anchor;
    internal readonly ReviewPanel Review;
    internal readonly Finder Find;
    internal readonly Formatting Format;
    internal readonly ExportDialogs Exports;
    internal readonly WordCount Words;
    internal readonly BranchFocus Branch;
    internal readonly Sidebar Side;
    internal readonly Tabs Tabs;
    /// <summary>False while a dialog is up.</summary>
    internal bool IsEnabledWindow => IsWindowEnabled(new WindowInteropHelper(this).Handle);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsWindowEnabled(IntPtr window);
    internal readonly RichText Rich;
    internal readonly ColorChoices ColorChoices;
    internal readonly ViewOptions Look;
    internal readonly CheatSheet Sheet;
    bool _statusError;
    internal readonly Dictionary<string, RowView> _views = new();
    bool _loading;                 // filling a text box from the document
    internal readonly Backups _backups;
    internal readonly FileSafety _safety;
    internal readonly DocumentFiles _files;
    internal readonly Instances _instances;

    internal enum Caret { End, Start, Keep }

    // common Windows fonts, so a reviewer's PC is likely to have them too
    internal static readonly string[] Fonts = Installed("Segoe UI", "Arial", "Arial Black", "Bahnschrift", "Book Antiqua", "Calibri", "Cambria",
        "Candara", "Century Gothic", "Comic Sans MS", "Consolas", "Constantia", "Corbel", "Courier New", "Franklin Gothic Medium", "Garamond",
        "Georgia", "Impact", "Lucida Console", "Lucida Sans Unicode", "Palatino Linotype", "Segoe Print", "Segoe Script", "Tahoma",
        "Times New Roman", "Trebuchet MS", "Verdana");
    internal static readonly int[] Sizes = { 8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 32, 36, 48, 72 };

    static string[] Installed(params string[] names)
    {
        var here = System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.Where(here.Contains).ToArray();
    }
    static readonly string[] TextColors =
    {
        "#000000", "#404040", "#7F7F7F", "#BFBFBF", "#FFFFFF", "#C00000", "#FF0000", "#F4B183", "#ED7D31",
        "#FFC000", "#FFFF00", "#70AD47", "#00B050", "#00B0F0", "#4472C4", "#002060", "#7030A0", "#A64D79",
    };

    internal MainWindow(bool smoke, string? file, Instances instances)
    {
        _smoke = smoke;
        _instances = instances;
        _safety = new(this);
        _files = new(this);
        Settings.ReadOnly = smoke;
        if (smoke) PortablePaths.TempFolders = new[] { Path.Combine(PortablePaths.DataDir, "smoke-files", "temp") };
        _backups = new(smoke ? Path.Combine(PortablePaths.DataDir, "smoke-files", "backups") : PortablePaths.BackupDir);
        Theme.Apply(!smoke && _settings.Dark);
        InitializeComponent();
        _committed = Core(); // the blank outline: without this, opening the first file takes it for one typed into
        Look = new(this);
        Sheet = new(this);
        Words = new(this);
        Branch = new(this);
        Side = new(this);
        Tabs = new(this);
        Format = new(this);
        Exports = new(this);
        Rich = new(this);
        ColorChoices = new(this);
        Find = new(this);
        new OnScreen(this).Wire();
        if (!smoke) WindowFrame.ApplyPlacement(this, _settings);

        _idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        _idle.Tick += (_, _) =>
        {
            _idle.Stop();
            CommitTyping();
            _files.AutoSave();
        };
        // the idle timer restarts at every key press; this one saves even while typing never pauses
        _autosave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _autosave.Tick += (_, _) => _files.AutoSave();
        _autosave.Start();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBorder.Visibility = Visibility.Collapsed;
        };
        _chordTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
        _chordTimer.Tick += (_, _) => EndChord();

        SourceInitialized += (_, _) =>
        {
            WindowFrame.SetTitleBarColors(this);
            _instances.SetWindow(new WindowInteropHelper(this).Handle);
            // The shortcuts lean on Alt (Alt+click, Alt+arrows). Letting go of Alt on its own would put Windows in
            // "menu mode", which swallows the next key press. Alt+Space still works.
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(
                (IntPtr _, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                {
                    if (msg == 0x0112 /* WM_SYSCOMMAND */ && (wParam.ToInt64() & 0xFFF0) == 0xF100 /* SC_KEYMENU */ && lParam == IntPtr.Zero)
                        handled = true;
                    // later, so no tab changes in the middle of whatever sent this
                    if (msg == Instances.GoTo) Dispatcher.BeginInvoke(() => Tabs.Asked(wParam));
                    return IntPtr.Zero;
                });
        };
        WireToolbar();
        Rich.WireToolbar();
        ColorChoices.Wire();
        WireOutline();
        WireClipboard();
        Review = new(this);
        Review.Wire();
        Find.Wire();
        Look.Wire();
        Sheet.Wire();
        Side.Wire();
        PreviewKeyDown += OnKey;
        Closing += OnClosing;
        if (!smoke) Loaded += (_, _) => StartWith(file);
        if (!smoke) Look.Start();
        if (!smoke) Side.Show(_settings.Sidebar, false);
    }

    internal Func<string, MessageBoxResult>? _smokeAsk; // the self-check's answer to a dialog

    internal MessageBoxResult Ask(string text, MessageBoxButton buttons, MessageBoxImage icon)
    {
        if (_smoke)
            return _smokeAsk?.Invoke(text) ?? throw new InvalidOperationException("A dialog came up during the self-check: " + text);
        return IsVisible ? MessageBox.Show(this, text, AppInfo.Name, buttons, icon) : MessageBox.Show(text, AppInfo.Name, buttons, icon);
    }

    internal void UpdateTitle()
    {
        Title = $"{(_path != null ? Path.GetFileNameWithoutExtension(_path) : "Untitled")} - {AppInfo.Name}";
        SaveDraftButton.Visibility = _path == null ? Visibility.Visible : Visibility.Collapsed; // the way to make it a file
        Tabs.Strip();
    }

    internal void SetStatus(string text, bool error)
    {
        Status.Text = text;
        _statusError = error;
        Status.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, error ? "Danger" : "Muted");
        Status.FontWeight = error ? FontWeights.SemiBold : FontWeights.Normal;
    }

    internal void Toast(string text)
    {
        ToastText.Text = text;
        _note?.Hide();
        ToastBorder.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>A message that waits until what's loaded has been drawn, so it isn't asked over a blank window.</summary>
    internal void Later(Action say)
    {
        if (_smoke) say();
        else Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, say);
    }

    internal static string S(int n) => n == 1 ? "" : "s";

    static readonly Dictionary<string, SolidColorBrush> Brushes_ = new();

    internal static SolidColorBrush Br(string hex)
    {
        if (Brushes_.TryGetValue(hex, out var b)) return b;
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return Brushes_[hex] = b;
    }
}
