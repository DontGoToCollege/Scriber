using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;

namespace Scriber;

/// <summary>File menu: Export as text, and Print or save as PDF.</summary>
public partial class MainWindow
{
    void ExportTextDialog()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export as text", Filter = "Text file (*.txt)|*.txt", DefaultExt = ".txt", AddExtension = true,
            FileName = DocumentFiles.SafeName(_doc.Title) + ".txt",
        };
        if (_path != null) dlg.InitialDirectory = Path.GetDirectoryName(_path);
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, Export.Text(_doc), Encoding.UTF8);
            Toast("Exported " + Path.GetFileName(dlg.FileName));
        }
        catch (Exception ex)
        {
            Ask($"Could not export:\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void PrintOutline()
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;
        var fd = Export.Print(_doc);
        fd.PageWidth = dlg.PrintableAreaWidth;
        fd.PageHeight = dlg.PrintableAreaHeight;
        fd.ColumnWidth = fd.PageWidth;
        fd.PagePadding = new Thickness(56);
        dlg.PrintDocument(((IDocumentPaginatorSource)fd).DocumentPaginator, _doc.Title);
    }
}
