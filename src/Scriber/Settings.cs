using System.IO;
using System.Text.Json;

namespace Scriber;

/// <summary>This PC's settings, in the portable data folder: window placement, the reviewer's name (never stored in
/// documents), recent files and the document to reopen. Several windows share the file, so a save keeps what the
/// others wrote and puts only this window's changes on top.</summary>
public sealed class Settings
{
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 1400;
    public double Height { get; set; } = 900;
    public bool Maximized { get; set; }
    public bool Dark { get; set; }
    public double Zoom { get; set; } = 1;
    public bool Compact { get; set; }
    public bool Sidebar { get; set; }
    public double ReviewWidth { get; set; } = 380;
    public string ReviewerName { get; set; } = "";
    public List<string> Recent { get; set; } = new();
    /// <summary>The file (or unsaved draft) that was open last.</summary>
    public string? LastDocument { get; set; }
    /// <summary>The files of the open tabs, joined by | (a string, so that TakeOthers can compare it).</summary>
    public string? OpenTabs { get; set; }

    /// <summary>The files outlines were imported from, joined by |: Scriber never writes over them.</summary>
    public string? Imported { get; set; }

    public void AddImported(string path) => Imported = Union(Imported, path);

    // only ever added to, so two windows' lists simply go together
    static string Union(string? a, string? b) => string.Join("|",
        $"{a}|{b}".Split('|', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).TakeLast(200));

    /// <summary>The self-check must not change this PC's settings.</summary>
    public static bool ReadOnly;

    // NaN (no saved position yet) is not valid JSON unless named literals are allowed
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    string? _file;     // a throwaway settings file (the self-check's); null = this PC's
    Settings? _synced; // the values as last read or written here
    readonly List<(string Path, bool Add)> _recentChanges = new();
    bool _closing;

    public static Settings Load(string? file = null)
    {
        var settings = Read(file ?? PortablePaths.SettingsFile) ?? (file == null ? Read(PortablePaths.WindowFile) : null) ?? new();
        settings._file = file;
        settings._synced = settings.Copy();
        return settings;
    }

    static Settings? Read(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(file), Json) : null;
        }
        catch (Exception ex)
        {
            PortablePaths.Log("settings unreadable: " + ex.Message);
            return null;
        }
    }

    Settings Copy() => JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(this, Json), Json)!;

    /// <summary>The window that closes last is the one to reopen, so its outline goes in even when it hasn't
    /// changed here since another window wrote its own.</summary>
    public void Closing(string? document)
    {
        LastDocument = document;
        _closing = true;
    }

    public void Save()
    {
        if (ReadOnly && _file == null) return;
        var file = _file ?? PortablePaths.SettingsFile;
        try
        {
            using var turn = new Mutex(false, @"Local\Scriber.settings");
            bool mine;
            try
            {
                mine = turn.WaitOne(2000);
            }
            catch (AbandonedMutexException)
            {
                mine = true;
            }
            try
            {
                if (Read(file) is { } disk) TakeOthers(disk);
                DocFile.WriteAtomic(file, JsonSerializer.SerializeToUtf8Bytes(this, Json));
                _synced = Copy();
                _recentChanges.Clear();
            }
            finally
            {
                if (mine) turn.ReleaseMutex();
            }
        }
        catch (Exception ex)
        {
            PortablePaths.Log("settings not saved: " + ex.Message);
        }
    }

    /// <summary>Whatever this window hasn't changed since it last read or wrote the file comes from the file.</summary>
    void TakeOthers(Settings disk)
    {
        if (_synced == null) return;
        foreach (var p in typeof(Settings).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            if (p.Name is not (nameof(Recent) or nameof(Imported)) && !(_closing && p.Name is nameof(LastDocument) or nameof(OpenTabs)) && Equals(p.GetValue(this), p.GetValue(_synced))) p.SetValue(this, p.GetValue(disk));
        Recent = disk.Recent;
        Imported = Union(disk.Imported, Imported);
        foreach (var (path, add) in _recentChanges) Change(path, add);
    }

    public void AddRecent(string path)
    {
        _recentChanges.Add((path, true));
        Change(path, true);
    }

    public void Forget(string path)
    {
        _recentChanges.Add((path, false));
        Change(path, false);
        if (LastDocument == path) LastDocument = null;
    }

    void Change(string path, bool add)
    {
        Recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        if (add) Recent.Insert(0, path);
        if (Recent.Count > 12) Recent.RemoveRange(12, Recent.Count - 12);
    }
}
