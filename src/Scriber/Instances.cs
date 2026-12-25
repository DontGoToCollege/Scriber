using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Scriber;

/// <summary>
/// Keeps two Scriber windows (each its own process) off the same outline. A window holds a named piece of shared
/// memory for the file it has open, and one as "a Scriber window", each with its window handle, so another start can
/// bring it forward. Windows frees them when the process ends, however it ends.
/// </summary>
sealed class Instances(string prefix) : IDisposable
{
    [DllImport("user32.dll")]
    static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int RegisterWindowMessageW(string name);
    [DllImport("user32.dll")]
    static extern bool PostMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    /// <summary>Tells a window which of its files another start wanted, so it can bring up that tab.</summary>
    public static readonly int GoTo = RegisterWindowMessageW("Scriber.GoTo");
    static IntPtr Mark(string key) => (IntPtr)BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    public static bool Names(IntPtr mark, string file) => mark == Mark(FileKey(file));

    /// <summary>The files of the tabs that are not on screen: KeepOnly holds on to them.</summary>
    public Func<IEnumerable<string?>>? Also { get; set; }

    const int Slots = 32;
    readonly Dictionary<string, MemoryMappedFile> _files = new(), _slots = new();
    IntPtr _window;

    public string Prefix => prefix;
    /// <summary>A test copy shows another window without giving it the focus.</summary>
    public bool Quiet { get; init; }

    /// <summary>The names a window goes by. A test copy's are tied to its folder, so it and other copies never see
    /// each other.</summary>
    public static string PrefixFor(string name, bool test, string folder) => !test ? name
        : $"{name}-test-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))[..16]}";
    /// <summary>How long to wait for a window that is still starting.</summary>
    public TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(5);

    string Name(string key) => $@"Local\{prefix}.{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32]}";
    static string FileKey(string file) => "file:" + Path.GetFullPath(file).ToUpperInvariant();
    static string SlotKey(int n) => $"window:{PortablePaths.DataDir.ToUpperInvariant()}:{n}";

    bool Take(Dictionary<string, MemoryMappedFile> held, string key)
    {
        if (held.ContainsKey(key)) return true;
        try
        {
            var memory = MemoryMappedFile.CreateNew(Name(key), sizeof(long));
            Write(memory);
            held[key] = memory;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // someone else has it
        }
    }

    void Write(MemoryMappedFile memory)
    {
        using var view = memory.CreateViewAccessor();
        view.Write(0, (long)_window);
    }

    /// <summary>This process's window, once it exists.</summary>
    public void SetWindow(IntPtr window)
    {
        _window = window;
        foreach (var memory in _files.Values.Concat(_slots.Values)) Write(memory);
    }

    /// <summary>Takes a file for this window. False when another window has it.</summary>
    public bool Claim(string file) => Take(_files, FileKey(file));

    /// <summary>Lets go of every file but this one and the other tabs'.</summary>
    public void KeepOnly(string? file)
    {
        var keep = (Also?.Invoke() ?? []).Append(file).OfType<string>().Select(FileKey).ToHashSet();
        foreach (var key in _files.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _files[key].Dispose();
            _files.Remove(key);
        }
    }

    /// <summary>When another window has this file, brings it forward and returns true.</summary>
    public bool ShowOther(string file)
    {
        var key = FileKey(file);
        return !_files.ContainsKey(key) && Show(key);
    }

    /// <summary>No other window was running when this one, started with a file, joined.</summary>
    public bool First { get; private set; }

    bool Free(int n)
    {
        var probe = new Dictionary<string, MemoryMappedFile>();
        if (!Take(probe, SlotKey(n))) return false;
        probe[SlotKey(n)].Dispose();
        return true;
    }

    /// <summary>Counts this process as a Scriber window. A start with no file (<paramref name="newWindow"/> false)
    /// brings a running window forward instead and returns false.</summary>
    public bool Join(bool newWindow)
    {
        if (!newWindow)
        {
            for (int n = 1; n < Slots; n++)
                if (Show(SlotKey(n))) return false;
            // taking the first slot is atomic, so of two starts at once only one gets it
            if (Take(_slots, SlotKey(0))) return true;
            if (Show(SlotKey(0))) return false;
        }
        for (int n = 0; n < Slots; n++)
            if (Take(_slots, SlotKey(n)))
            {
                First = n == 0 && Enumerable.Range(1, Slots - 1).All(Free);
                break;
            }
        return true;
    }

    /// <summary>True when the key's holder has a window, which comes forward. A process without one (stuck, or gone
    /// wrong while starting) doesn't count, so a start is never swallowed by it.</summary>
    bool Show(string key)
    {
        for (var until = DateTime.UtcNow + Patience; ; Thread.Sleep(100))
        {
            try
            {
                using var memory = MemoryMappedFile.OpenExisting(Name(key), MemoryMappedFileRights.Read);
                using var view = memory.CreateViewAccessor(0, sizeof(long), MemoryMappedFileAccess.Read);
                var window = (IntPtr)view.ReadInt64(0);
                if (window != IntPtr.Zero && IsWindow(window))
                {
                    var front = GetLastActivePopup(window); // its open dialog, if it has one
                    if (IsIconic(window)) ShowWindowAsync(window, Quiet ? 4 /* show, not activate */ : 9 /* restore */);
                    if (!Quiet) SetForegroundWindow(front == IntPtr.Zero ? window : front);
                    PostMessageW(window, GoTo, Mark(key), IntPtr.Zero);
                    return true;
                }
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return true; // run as administrator: it has it, but can't be brought forward from here
            }
            if (DateTime.UtcNow >= until) return false;
        }
    }

    public void Dispose()
    {
        Also = null;
        KeepOnly(null);
        foreach (var memory in _slots.Values) memory.Dispose();
        _slots.Clear();
    }
}
