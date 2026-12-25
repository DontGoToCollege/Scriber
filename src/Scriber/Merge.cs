using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Scriber;

/// <summary>Merging a reviewer's returned copy into the open outline.</summary>
public partial class MainWindow
{
    void MergeDialog()
    {
        var dlg = new OpenFileDialog { Title = "Merge a review copy", Filter = DocumentFiles.OpenFilter };
        if (_path != null) dlg.InitialDirectory = Path.GetDirectoryName(_path);
        if (dlg.ShowDialog(this) == true) MergeFile(dlg.FileName);
    }

    /// <summary>Adds the new comments and replies from a reviewer's copy to the open outline.</summary>
    internal DocFile.MergeResult MergeFile(string file)
    {
        Doc d;
        try
        {
            d = DocFile.Load(file);
        }
        catch (Exception ex)
        {
            if (_smoke) throw;
            Ask($"Could not open {Path.GetFileName(file)}:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return default;
        }
        CommitTyping();
        if (DocFile.MergeWarning(_doc, d) is { } warning &&
            Ask($"{warning}\n\nMerging brings in comments, replies and suggestions only; no row text changes. Merge anyway?",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return default;
        Mark();
        var r = DocFile.Merge(_doc, d);
        Commit();
        RenderRows();
        Review.ShowAll();
        Toast(r.Any
            ? $"Merged: {r.Comments} new comment{S(r.Comments)}, {r.Replies} new repl{(r.Replies == 1 ? "y" : "ies")}, {r.Updates} update{S(r.Updates)}"
            : "Nothing new in that copy");
        return r;
    }
}
