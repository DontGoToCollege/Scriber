using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Scriber;

/// <summary>Opening .scriber files by double-click: an opt-in registration for this user only. Every method takes the
/// "classes" key, so the self-check can use a throwaway one.</summary>
static class FileType
{
    const string ProgId = "Scriber.Outline";
    const string CommandKey = ProgId + @"\shell\open\command";

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

    /// <summary>Tells Explorer the file types changed.</summary>
    public static void TellExplorer() => SHChangeNotify(0x08000000 /* association changed */, 0, IntPtr.Zero, IntPtr.Zero);

    /// <summary>A test copy never writes the registry: the key opens read-only and the menu items are greyed out.</summary>
    public static bool Locked { get; set; }

    public static RegistryKey UserClasses() =>
        Locked ? Registry.CurrentUser.OpenSubKey(@"Software\Classes")! : Registry.CurrentUser.CreateSubKey(@"Software\Classes");

    static string CommandFor(string exe) => $"\"{exe}\" \"%1\"";

    static string? Command(RegistryKey classes)
    {
        using var key = classes.OpenSubKey(CommandKey);
        return key?.GetValue(null) as string;
    }

    public static bool IsRegistered(RegistryKey classes) => Command(classes) != null;

    public static bool OpensWith(RegistryKey classes, string exe) =>
        string.Equals(Command(classes), CommandFor(exe), StringComparison.OrdinalIgnoreCase);

    public static void Register(RegistryKey classes, string exe)
    {
        Set(ProgId, null, "Scriber outline");
        Set(ProgId + @"\DefaultIcon", null, $"\"{exe}\",0");
        Set(CommandKey, null, CommandFor(exe));
        Set(AppInfo.FileExtension, null, ProgId);
        Set(AppInfo.FileExtension + @"\OpenWithProgids", ProgId, "");

        void Set(string path, string? name, string value)
        {
            using var key = classes.CreateSubKey(path);
            key.SetValue(name, value);
        }
    }

    /// <summary>Removes only what Register wrote; another program's claim on .scriber stays.</summary>
    public static void Unregister(RegistryKey classes)
    {
        classes.DeleteSubKeyTree(ProgId, false);
        bool empty;
        using (var extension = classes.OpenSubKey(AppInfo.FileExtension, true))
        {
            if (extension == null) return;
            if (extension.GetValue(null) as string == ProgId) extension.DeleteValue("");
            using (var openWith = extension.OpenSubKey("OpenWithProgids", true)) openWith?.DeleteValue(ProgId, false);
            using (var openWith = extension.OpenSubKey("OpenWithProgids"))
                if (openWith is { ValueCount: 0, SubKeyCount: 0 }) extension.DeleteSubKey("OpenWithProgids");
            empty = extension is { ValueCount: 0, SubKeyCount: 0 };
        }
        if (empty) classes.DeleteSubKey(AppInfo.FileExtension, false);
    }

    /// <summary>Double-clicking .scriber files: only ever changed from here.</summary>
    public static void AddMenuItems(ContextMenu m, Func<string, string?, Action, MenuItem> item)
    {
        var exe = Environment.ProcessPath!;
        using var classes = UserClasses();
        void Add(string text, Action<RegistryKey> change)
        {
            var entry = item(text, null, () =>
            {
                using var key = UserClasses();
                change(key);
                TellExplorer();
            });
            entry.IsEnabled = !Locked;
            m.Items.Add(entry);
        }
        if (!OpensWith(classes, exe)) Add("Open .scriber files with Scriber", k => Register(k, exe));
        if (IsRegistered(classes)) Add("Stop opening .scriber files with Scriber", Unregister);
    }

    /// <summary>The registered exe has been moved or deleted: point the registration at this one.</summary>
    public static bool Repair(RegistryKey classes, string exe)
    {
        var command = Command(classes);
        if (command == null || command.Split('"') is not [_, var registered, ..] || File.Exists(registered)) return false;
        Register(classes, exe);
        return true;
    }
}
