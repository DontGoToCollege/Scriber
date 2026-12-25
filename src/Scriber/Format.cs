using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using static Scriber.MainWindow;
using static Scriber.RowText;

namespace Scriber;

/// <summary>Formatting: bold, italic, underline, font, size and color, on selected text or whole rows.</summary>
sealed class Formatting(MainWindow w)
{
    public bool HasTextSelection(out RowView v)
    {
        v = null!;
        return w._selected.Count == 1 && w._active != null && w._selected.Contains(w._active) && w._views.TryGetValue(w._active, out v!) &&
               !v.Box.Selection.IsEmpty;
    }

    /// <summary>Bold, italic or underline: the selected text if there is some, otherwise whole rows (toggled).</summary>
    public void Exec(string cmd)
    {
        if (HasTextSelection(out var v))
        {
            var sel = v.Box.Selection;
            switch (cmd)
            {
                case "bold":
                    FormatSelection(TextElement.FontWeightProperty,
                        sel.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= 600 ? FontWeights.Normal : FontWeights.Bold);
                    break;
                case "italic":
                    FormatSelection(TextElement.FontStyleProperty,
                        sel.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle s && s != FontStyles.Normal ? FontStyles.Normal : FontStyles.Italic);
                    break;
                default:
                    FormatSelection(Inline.TextDecorationsProperty,
                        sel.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection d &&
                        d.Any(x => x.Location == TextDecorationLocation.Underline) ? new TextDecorationCollection() : TextDecorations.Underline);
                    break;
            }
            return;
        }
        var (prop, on) = cmd switch { "bold" => ("font-weight", "700"), "italic" => ("font-style", "italic"), _ => ("text-decoration", "underline") };
        var rows = w.TargetRows();
        bool off = rows.Count > 0 && rows.All(b => b.RowStyle?.GetValueOrDefault(prop) == on);
        Action<TextRun> strip = cmd switch
        {
            "bold" => r => r.Bold = null,
            "italic" => r => r.Italic = null,
            _ => r => r.Underline = null,
        };
        FormatRows(prop, off ? null : on, strip, off ? "unformatted" : "formatted");
    }

    public void ApplyFont(string font)
    {
        if (!FormatSelection(TextElement.FontFamilyProperty, new FontFamily(font))) FormatRows("font-family", font, r => r.Font = null);
    }

    public void ApplySize(int px)
    {
        if (!FormatSelection(TextElement.FontSizeProperty, (double)px)) FormatRows("font-size", px + "px", r => r.Size = null);
    }

    public void ApplyColor(string hex, bool remember)
    {
        if (remember) w._doc.LastTextColor = hex;
        if (!FormatSelection(TextElement.ForegroundProperty, Br(hex))) FormatRows("color", hex, r => r.Color = null);
        if (!remember) w.Toast(hex == "#000000" ? "Black applied" : "Last used color applied");
    }

    bool FormatSelection(DependencyProperty dp, object value)
    {
        if (!HasTextSelection(out var v)) return false;
        w.Mark();
        v.Box.Selection.ApplyPropertyValue(dp, value);
        v.B.Runs = ReadBox(v);
        w.Commit();
        RefreshFormatControls();
        w.Toast("Selected text formatted");
        if (!w._smoke) v.Box.Focus();
        return true;
    }

    /// <summary>Sets (or with null, removes) a whole-row style and drops the same property from the row's runs.</summary>
    void FormatRows(string prop, string? css, Action<TextRun> strip, string done = "formatted")
    {
        var rows = w.TargetRows();
        if (rows.Count == 0) return;
        w.Mark();
        foreach (var b in rows)
        {
            if (css == null) b.RowStyle?.Remove(prop);
            else (b.RowStyle ??= new())[prop] = css;
            if (b.RowStyle?.Count == 0) b.RowStyle = null;
            b.Runs = TextRun.Merge(b.Runs.Select(r =>
            {
                var c = r.With(r.Text);
                strip(c);
                return c;
            }));
            if (w._views.TryGetValue(b.Id, out var v)) w.LoadBox(v);
        }
        w.Commit();
        RefreshFormatControls();
        w.Toast($"{rows.Count} row{S(rows.Count)} {done}");
        if (w._active != null) w.FocusRow(w._active, Caret.Keep, true);
    }

    /// <summary>Shows the font and size of the selected text, or what the selected rows have in common.</summary>
    public void RefreshFormatControls()
    {
        string? font = null;
        double? size = null;
        if (HasTextSelection(out var v))
        {
            font = v.Box.Selection.GetPropertyValue(TextElement.FontFamilyProperty) is FontFamily f ? Html.FirstFamily(f.Source) : null;
            size = v.Box.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d ? d : null;
        }
        else
        {
            var fmts = w.TargetRows().Select(RowFmt.Of).ToList();
            if (fmts.Count > 0 && fmts.All(x => x.Font == fmts[0].Font)) font = fmts[0].Font;
            if (fmts.Count > 0 && fmts.All(x => x.Size == fmts[0].Size)) size = fmts[0].Size;
        }
        w._syncing = true;
        w.FontBox.SelectedItem = MainWindow.Fonts.FirstOrDefault(x => string.Equals(x, font, StringComparison.OrdinalIgnoreCase));
        w.SizeBox.SelectedItem = size is double s && Sizes.Contains((int)s) && s % 1 == 0 ? (int)s : null;
        w._syncing = false;
        w.ColorSwatch.Background = Br(w._doc.LastTextColor);
    }
}
