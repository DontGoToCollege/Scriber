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
    string? _draft;  // where an unsaved document autosaves (Scriber-Data\Unsaved)
    bool _dirty, _warnedSaveFailure;
    readonly DispatcherTimer _idle, _toastTimer, _chordTimer;

    internal bool _syncing; // controls are being set from the document, not by the user

    internal string? _active;
    internal readonly HashSet<string> _selected = new();
    internal int _anchor;
    internal readonly ReviewPanel Review;
    internal readonly Finder Find;
    internal readonly Formatting Format;
    internal readonly Dictionary<string, RowView> _views = new();
    bool _loading;                 // filling a text box from the document

    internal enum Caret { End, Start, Keep }

    internal static readonly string[] Fonts = { "Segoe UI", "Arial", "Calibri", "Times New Roman", "Georgia", "Consolas" };
    internal static readonly int[] Sizes = { 12, 14, 16, 18, 20, 24, 28, 32 };
    static readonly string[] TextColors =
    {
        "#000000", "#404040", "#7F7F7F", "#BFBFBF", "#FFFFFF", "#C00000", "#FF0000", "#F4B183", "#ED7D31",
        "#FFC000", "#FFFF00", "#70AD47", "#00B050", "#00B0F0", "#4472C4", "#002060", "#7030A0", "#A64D79",
    };

    public MainWindow(bool smoke, string? file)
    {
        _smoke = smoke;
        Settings.ReadOnly = smoke;
        InitializeComponent();
        Format = new(this);
        Find = new(this);
        new OnScreen(this).Wire();
        VersionText.Text = "Version " + AppInfo.Version;
        if (!smoke) WindowFrame.ApplyPlacement(this, _settings);

        _idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        _idle.Tick += (_, _) =>
        {
            _idle.Stop();
            CommitTyping();
            AutoSave();
        };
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
            // The shortcuts lean on Alt (Alt+click, Alt+arrows). Letting go of Alt on its own would put Windows in
            // "menu mode", which swallows the next key press. Alt+Space still works.
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(
                (IntPtr _, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                {
                    if (msg == 0x0112 /* WM_SYSCOMMAND */ && (wParam.ToInt64() & 0xFFF0) == 0xF100 /* SC_KEYMENU */ && lParam == IntPtr.Zero)
                        handled = true;
                    return IntPtr.Zero;
                });
        };
        WireToolbar();
        WireOutline();
        WireClipboard();
        Review = new(this);
        Review.Wire();
        Find.Wire();
        PreviewKeyDown += OnKey;
        Closing += OnClosing;
        if (!smoke) Loaded += (_, _) => StartWith(file);
    }

    MessageBoxResult Ask(string text, MessageBoxButton buttons, MessageBoxImage icon)
    {
        if (_smoke) throw new InvalidOperationException("A dialog came up during the self-check: " + text);
        return IsVisible ? MessageBox.Show(this, text, AppInfo.Name, buttons, icon) : MessageBox.Show(text, AppInfo.Name, buttons, icon);
    }

    void UpdateTitle() => Title = $"{(_path != null ? Path.GetFileNameWithoutExtension(_path) : "Untitled")} - {AppInfo.Name}";

    void SetStatus(string text, bool error)
    {
        Status.Text = text;
        Status.Foreground = error ? Brushes.Firebrick : Br("#64748B");
        Status.FontWeight = error ? FontWeights.SemiBold : FontWeights.Normal;
    }

    internal void Toast(string text)
    {
        ToastText.Text = text;
        HidePasteNote();
        ToastBorder.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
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
