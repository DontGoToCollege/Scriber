using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;

namespace Scriber;

/// <summary>File menu: the Export list, and Print or save as PDF.</summary>
public partial class MainWindow
{
    PrintOptions _print = new();

    MenuItem ExportMenu(Func<string, string?, Action, MenuItem> item)
    {
        var m = new MenuItem { Header = "Export" };
        m.Items.Add(item("Word (.docx)…", null, () => ExportDialog("Word document", ".docx", WordExport.Bytes)));
        m.Items.Add(item("Web page (.html)…", null, () => ExportDialog("Web page", ".html", d => Encoding.UTF8.GetBytes(TextExports.WebPage(d)))));
        m.Items.Add(item("Markdown (.md)…", null, () => ExportDialog("Markdown", ".md", d => Encoding.UTF8.GetBytes(TextExports.Markdown(d)))));
        m.Items.Add(item("Plain text (.txt)…", null, () => ExportDialog("Text file", ".txt", d => [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(Export.Text(d))])));
        return m;
    }

    void ExportDialog(string kind, string extension, Func<Doc, byte[]> make)
    {
        CommitTyping();
        var dlg = new SaveFileDialog
        {
            Title = "Export", Filter = $"{kind} (*{extension})|*{extension}", DefaultExt = extension, AddExtension = true,
            FileName = DocumentFiles.SafeName(_doc.Title) + extension,
        };
        if (_path != null) dlg.InitialDirectory = Path.GetDirectoryName(_path);
        if (dlg.ShowDialog(this) == true) ExportTo(dlg.FileName, make);
    }

    internal bool ExportTo(string file, Func<Doc, byte[]> make)
    {
        // never over a file an outline was read from, or over an outline
        if (_files.Sources.Contains(Path.GetFullPath(file)) || Path.GetExtension(file).Equals(AppInfo.FileExtension, StringComparison.OrdinalIgnoreCase))
        {
            Ask($"{Path.GetFileName(file)} was not written: export to a different file from the one the outline was opened from.",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        try
        {
            DocFile.WriteAtomic(file, make(_doc));
            Toast("Exported " + Path.GetFileName(file));
            return true;
        }
        catch (Exception ex)
        {
            Ask($"Could not export:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    void PrintOutline()
    {
        CommitTyping();
        if (PrintOptions.Ask(this, _print) is not { } options) return;
        _print = options;
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;
        var fd = Export.Print(_doc, options);
        fd.PageWidth = dlg.PrintableAreaWidth;
        fd.PageHeight = dlg.PrintableAreaHeight;
        fd.ColumnWidth = fd.PageWidth;
        fd.PagePadding = new Thickness(56);
        dlg.PrintDocument(((IDocumentPaginatorSource)fd).DocumentPaginator, _doc.Title);
    }
}
