using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Scriber;

/// <summary>Dated copies of outlines (Scriber-Data\Backups), capped so they can't grow without end. It only ever
/// deletes files it named itself.</summary>
sealed class Backups(string dir, int perFile = 25, int inAll = 300, long maxBytes = 200L << 20)
{
    const string TimeFormat = "yyyy-MM-dd HH.mm.ss.fff";
    static readonly Regex Ours = new(@" \[backup (?<key>[0-9A-F]{8})\] (?<at>\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d\.\d{3})\.scriber$");

    public string Dir => dir;

    public readonly record struct Entry(string Path, string Key, DateTime At, long Size);

    /// <summary>Which outline a backup belongs to: its full path, so two files of the same name stay apart.</summary>
    static string Key(string file) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(file).ToUpperInvariant())))[..8];

    List<Entry> All() => !Directory.Exists(dir) ? new() : new DirectoryInfo(dir).EnumerateFiles("*.scriber")
        .Select(f => (file: f, name: Ours.Match(f.Name)))
        .Where(x => x.name.Success)
        .Select(x => new Entry(x.file.FullName, x.name.Groups["key"].Value,
            DateTime.ParseExact(x.name.Groups["at"].Value, TimeFormat, CultureInfo.InvariantCulture), x.file.Length))
        .OrderByDescending(e => e.At).ToList();

    /// <summary>One outline's backups, newest first.</summary>
    public List<Entry> For(string file)
    {
        var key = Key(file);
        return All().Where(e => e.Key == key).ToList();
    }

    /// <summary>Keeps these bytes as a version of <paramref name="file"/> (not twice in a row). Throws when it can't,
    /// so nothing gets overwritten without its copy.</summary>
    public void Add(string file, byte[] bytes)
    {
        var newest = For(file).FirstOrDefault();
        if (newest.Path != null && newest.Size == bytes.Length && File.ReadAllBytes(newest.Path).AsSpan().SequenceEqual(bytes)) return;
        Directory.CreateDirectory(dir);
        var stem = Path.GetFileNameWithoutExtension(file);
        if (stem.Length > 60) stem = stem[..60];
        var at = DateTime.Now; // always later than the newest, so the order holds within one clock tick
        if (newest.Path != null && at <= newest.At) at = newest.At.AddMilliseconds(1);
        string path;
        while (File.Exists(path = Path.Combine(dir, $"{stem} [backup {Key(file)}] {at.ToString(TimeFormat, CultureInfo.InvariantCulture)}{AppInfo.FileExtension}")))
            at = at.AddMilliseconds(1);
        DocFile.WriteAtomic(path, bytes);
        Prune(Path.GetFullPath(path));
    }

    void Prune(string keep)
    {
        var each = new Dictionary<string, int>();
        int count = 0;
        long size = 0;
        foreach (var e in All())
        {
            int ofFile = each[e.Key] = each.GetValueOrDefault(e.Key) + 1;
            count++;
            size += e.Size;
            if (ofFile <= perFile && count <= inAll && size <= maxBytes || e.Path.Equals(keep, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                File.Delete(e.Path);
            }
            catch (Exception ex)
            {
                PortablePaths.Log("old backup not deleted: " + ex.Message);
            }
        }
    }
}
