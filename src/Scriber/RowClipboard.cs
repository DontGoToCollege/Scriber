using System.Windows;

namespace Scriber;

/// <summary>Rows as clipboard or drag data: Scriber's own format, HTML lists and tabbed text, and reading them back.</summary>
static class RowClipboard
{
    /// <summary>Scriber's own clipboard format: the rows (and their comments) as a small document, so pasting into
    /// Scriber loses nothing.</summary>
    const string RowsFormat = "Scriber.Rows";

    public static bool Pasteable(IDataObject? d)
    {
        try
        {
            return d != null && (d.GetDataPresent(RowsFormat) || d.GetDataPresent(DataFormats.UnicodeText) ||
                                 d.GetDataPresent(DataFormats.Text) || d.GetDataPresent(DataFormats.Html));
        }
        catch
        {
            return false;
        }
    }

    public static DataObject Data(Doc doc, List<Block> rows)
    {
        var numbers = OutlineTree.Numbers(doc.Blocks);
        var ids = rows.Select(b => b.Id).ToHashSet();
        var d = new DataObject();
        d.SetData(DataFormats.UnicodeText, Html.ToPlain(rows, numbers));
        d.SetData(DataFormats.Html, Html.ClipboardHtml(Html.ToHtml(rows, numbers)));
        d.SetData(RowsFormat, DocFile.ToJson(new Doc { Blocks = rows, Comments = doc.Comments.Where(c => ids.Contains(c.BlockId)).ToList() }));
        return d;
    }

    public static bool Set(DataObject data)
    {
        for (int tries = 0; tries < 5; tries++)
        {
            try
            {
                Clipboard.SetDataObject(data, true);
                return true;
            }
            catch (Exception ex)
            {
                PortablePaths.Log("clipboard busy: " + ex.Message);
                System.Threading.Thread.Sleep(60);
            }
        }
        return false;
    }

    /// <summary>Rows copied from Scriber (this window or another): new ids, levels kept, and their comments when
    /// this document doesn't have them already (a cut and paste moves them along).</summary>
    public static (List<Block> rows, List<Comment> comments)? Read(Doc doc, IDataObject data)
    {
        try
        {
            if (!data.GetDataPresent(RowsFormat) || data.GetData(RowsFormat) is not string json) return null;
            var d = DocFile.FromJson(json);
            var ids = new Dictionary<string, string>();
            foreach (var b in d.Blocks) ids[b.Id] = b.Id = Doc.NewId();
            var have = doc.Comments.Select(c => c.Id).ToHashSet();
            var comments = d.Comments.Where(c => !have.Contains(c.Id) && ids.ContainsKey(c.BlockId)).ToList();
            foreach (var c in comments) c.BlockId = ids[c.BlockId];
            return d.Blocks.Count == 0 ? null : (d.Blocks, comments);
        }
        catch (Exception ex)
        {
            PortablePaths.Log("Scriber rows unreadable: " + ex.Message);
            return null;
        }
    }
}
