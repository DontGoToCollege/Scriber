using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;

namespace Scriber;

/// <summary>File menu: the Export list, and Print or save as PDF.</summary>
sealed class ExportDialogs(MainWindow w)
{
    PrintOptions _print = new();

    public MenuItem Menu(Func<string, string?, Action, MenuItem> item)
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
        w.CommitTyping();
        var dlg = new SaveFileDialog
        {
            Title = "Export", Filter = $"{kind} (*{extension})|*{extension}", DefaultExt = extension, AddExtension = true,
            FileName = DocumentFiles.SafeName(w._doc.Title) + extension,
        };
        if (w._path != null) dlg.InitialDirectory = Path.GetDirectoryName(w._path);
        if (dlg.ShowDialog(w) == true) ExportTo(dlg.FileName, make);
    }

    internal bool ExportTo(string file, Func<Doc, byte[]> make)
    {
        try
        {
            // never over a file an outline was read from (an old saved page says so itself), or over an outline
            if (w._files.IsSource(file) || DocFile.IsSavedPage(file) ||
                Path.GetExtension(file).Equals(AppInfo.FileExtension, StringComparison.OrdinalIgnoreCase))
            {
                w.Ask($"{Path.GetFileName(file)} was not written: it holds an outline, or one was opened from it. Export to a different file.",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            DocFile.WriteAtomic(file, make(w._doc));
            w.Toast("Exported " + Path.GetFileName(file));
            return true;
        }
        catch (Exception ex)
        {
            w.Ask($"Could not export:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    public void Print()
    {
        w.CommitTyping();
        if (PrintOptions.Ask(w, _print) is not { } options) return;
        _print = options;
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;
        var fd = Export.Print(w._doc, options);
        fd.PageWidth = dlg.PrintableAreaWidth;
        fd.PageHeight = dlg.PrintableAreaHeight;
        fd.ColumnWidth = fd.PageWidth;
        fd.PagePadding = new Thickness(56);
        dlg.PrintDocument(((IDocumentPaginatorSource)fd).DocumentPaginator, w._doc.Title);
    }
}
