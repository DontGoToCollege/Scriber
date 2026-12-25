using System.IO;
using System.Text;

namespace Scriber;

/// <summary>Opening a Markdown or plain text file as a new outline. It is only read: an outline made from one has no
/// file of its own until it is saved as a .scriber.</summary>
static class TextImport
{
    public static bool Is(string path) => Path.GetExtension(path).ToLowerInvariant() is ".md" or ".markdown" or ".txt";

    static string Decode(byte[] bytes)
    {
        try
        {
            using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes); // an older Windows text file
        }
    }

    public static Doc Read(byte[] bytes, string path)
    {
        var items = Html.FromPlain(Decode(bytes), markdown: !Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase));
        var doc = new Doc
        {
            Title = Path.GetFileNameWithoutExtension(path),
            Blocks = items.Select(x => new Block
            {
                Level = Math.Min(20, x.Level), Type = x.Type, Checked = x.Checked, Heading = x.Heading, Runs = TextRun.Merge(x.Runs),
            }).ToList(),
        };
        if (doc.Blocks.Count == 0) doc.Blocks.Add(new Block());
        return doc;
    }
}
