using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using static Scriber.MainWindow;
using static Scriber.RowText;

namespace Scriber;

/// <summary>The arrow keys across rows: Up and Down keep the caret's place across the screen, Left and Right step over
/// a row's ends.</summary>
sealed class CaretMover(MainWindow w)
{
    double _x;                  // where Up and Down aim, measured in the row list
    (string Id, int At)? _last; // where that aim last put the caret; while it is still there, the aim holds

    /// <summary>Some other key was pressed: the next Up or Down aims from wherever the caret is.</summary>
    public void Forget() => _last = null;

    /// <summary>False leaves the key to the text box.</summary>
    public bool Move(RowView v, Key key)
    {
        var box = v.Box;
        int at = CharOffset(box.Document, box.CaretPosition);
        if (key is Key.Left or Key.Right)
        {
            if (!box.Selection.IsEmpty || at != (key == Key.Left ? 0 : v.B.Text.Length)) return false;
            int n = Neighbour(v, key == Key.Left ? -1 : 1);
            if (n >= 0) w.FocusRow(w._doc.Blocks[n].Id, key == Key.Left ? Caret.End : Caret.Start);
            return n >= 0;
        }

        int dir = key == Key.Up ? -1 : 1;
        var caret = box.CaretPosition;
        if (_last != (v.B.Id, at)) _x = box.TranslatePoint(caret.GetCharacterRect(caret.LogicalDirection).TopLeft, w.Rows).X;
        var line = caret.GetLineStartPosition(dir, out int moved);
        var side = LogicalDirection.Forward;
        if (moved == 0)
        {
            int n = Neighbour(v, dir);
            if (n < 0) return false;
            var id = w._doc.Blocks[n].Id;
            w.FocusRow(id, Caret.Keep);
            v = w._views[id];
            box = v.Box;
            box.UpdateLayout();
            // the first line coming from above, the last coming from below
            side = dir > 0 ? LogicalDirection.Forward : LogicalDirection.Backward;
            line = (dir > 0 ? box.Document.ContentStart : box.Document.ContentEnd).GetInsertionPosition(side);
        }
        var rect = line.GetCharacterRect(side);
        var x = w.Rows.TranslatePoint(new Point(_x, 0), box).X;
        box.CaretPosition = box.GetPositionFromPoint(new Point(x, rect.Y + rect.Height / 2), true) ?? line;
        _last = (v.B.Id, CharOffset(box.Document, box.CaretPosition));
        return true;
    }

    int Neighbour(RowView v, int dir) => RowJoin.Next(w._doc.Blocks, w.Index(v.B.Id), dir) is var n && n >= 0 && w.Branch.Shows(n) ? n : -1;
}
