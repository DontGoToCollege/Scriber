# Scriber

A notepad for outlines that other people can review. Write in indented rows, and anyone can attach comments to a row,
reply, suggest changes and see how each comment was edited. One `Scriber.exe` with no install and no internet.

## Download

Download `Scriber.exe` from the [latest release](https://github.com/DontGoToCollege/Scriber/releases/latest). It's a
single program: no installer, just run it.

## Use it

- **Write**: each line is a row. `Enter` adds a row (text after the caret moves down with it), `Tab` and `Shift+Tab`
  indent and outdent a row with everything under it, `Backspace` at the start of a row joins it to the one above, and
  the arrow keys move from row to row. Rows can be bullets or numbered, folded, dragged to a new place by their `⋮`
  handle (drag sideways to set the level), and selected several at a time.
- **Format**: bold, italic, underline, strikethrough, highlighting, font, size and any text color, for the selected
  text or for whole rows. Rows can be headings or checkboxes, and text can be a link (`Ctrl+K`; `Ctrl`+click opens it;
  web and mail addresses only). Rows can be tinted by level (Rainbow or Neon, with adjustable strength), and row numbers
  can be shown.
- **Find your way**: several outlines in tabs, which come back at the next start; focus on one branch (`Ctrl+]`,
  `Ctrl+[` goes back); an outline sidebar (`F9`); and a word count.
- **View**: dark mode, zoom (`Ctrl`+mouse wheel, `Ctrl+0` for 100%) and compact spacing, remembered on your PC. Dark
  mode changes only what you see: text colors are saved, copied and printed as they are.
- **Copy and paste rows** to and from other programs. Rows you copy (`Ctrl+C`, or `Ctrl+X` to cut) paste into Word,
  Outlook, Google Docs or a web editor as real bulleted and numbered lists with their formatting, into Notepad or a chat
  as text with one Tab per level, and into Scriber (this outline or another) with nothing lost. Lists pasted in from
  Word, web pages, PDFs, Notepad and Markdown become rows with the same levels: Word headings become levels too, lines a
  PDF wrapped are joined again, and PDF bullets (`•`, `o`, `▪`) and numbers (`1.`, `a.`, `i.`) set the levels.
  The row you paste into keeps its text. After a paste, **Undo** or **Text only** (drop the formatting) is one click.
- **Drag** rows by their `⋮` handle out to Word or another program, and drag text in from other programs.
- **Review**: double-click a row (or press ▣) to comment on it. Open the Review panel with `Esc` to see every thread,
  reply, resolve or reopen, edit, and look at a comment's history. Filter by open or resolved and sort by row or date.
  Drag the panel's edge to resize it. Your name is asked once and kept on your PC, not in the outline.
  Select words first to comment on just those (`Ctrl+Alt+M`). Click a comment to go to its row; `F8` goes to the next
  open one.
- **Suggest a change**: in the comment box, propose new text for the row or the selected words. The author accepts or
  rejects it, and is asked first if the row changed in the meantime.
- **Find** with `Ctrl+F`, comments included, and **replace** with `Ctrl+H`.
- **Undo and redo** with `Ctrl+Z` and `Ctrl+Y`. The caret goes to what changed; folding is left as it is.

### Files

Each outline is a `.scriber` file, like a Word document: `Ctrl+N` new tab, `Ctrl+O` open, `Ctrl+S` save,
`Ctrl+Shift+S` save as, and **File > Open recent**. Once an outline is a file, every change is saved into it by
itself. A new outline that hasn't been saved yet is kept as a draft in `Scriber-Data\Unsaved` beside the exe, comes
back the next time you start Scriber, and has a **Save as file** button. Opening another file puts it in a new tab, and
closing a tab never throws anything away without asking, a comment you typed but didn't post included. The tabs come
back at the next start. **File > Open** also reads `.md` and `.txt` files into a new
outline, and never writes over them, by saving or exporting.

- **Autosave** runs when you pause, and every few seconds if you don't.
- **Never overwritten silently**: if the file changed on disk since Scriber opened or saved it (cloud sync, another
  program, a copied file), you choose: keep yours as a copy, use the version on disk, overwrite it, or decide later.
  Nothing is saved until you choose; `Ctrl+S` asks again.
- **Backups**: before Scriber first changes a file, and before it overwrites one, a dated copy goes to
  `Scriber-Data\Backups` beside the exe.
  **File > Restore a version** puts one back into the open outline (`Ctrl+Z` takes that back). The newest 25 are kept
  for each outline, at most 300 (200 MB) in all.
- **One window**: opening a file from Windows while Scriber is running puts it in a new tab of that window, which comes
  forward. A file that is already open is never opened a second time (its tab comes up). Starting Scriber again with no
  file brings the window forward. Only when the window can't take the file (it is stuck, closing or showing a dialog)
  does the file open in a window of its own.
- A file opened from a **temporary folder** (an email attachment, or inside a zip) opens as an unsaved outline and asks
  to be saved somewhere safe.
- **Double-click to open** is off until you choose **File > Open .scriber files with Scriber**. It is for your Windows
  user only, and **File > Stop opening .scriber files with Scriber** removes it.

### Sharing for review

- Send the `.scriber` file. Reviewers open it in their own copy of Scriber (4.0 or newer: saving in 3.x drops the new
  formatting, word comments and suggestions), add comments and suggestions, and send it back.
- **File > Merge a review copy** adds their new comments, replies and suggestions to your outline. Edited comments keep
  the newer version, threads you deleted stay deleted, and you are warned if the copy looks like another outline or its
  row text differs. Changes to the rows themselves are not merged (reviewers comment and suggest, you decide).
- For people without Scriber: **File > Export** makes a Word document, web page, Markdown or plain text copy with the
  comments, and **File > Print or save as PDF** prints it (pick "Microsoft Print to PDF" for a PDF). Lists in the Word
  copy are typed numbers and bullets, not Word's automatic lists.

### Shortcuts

Press `F1` in Scriber for this list.

| Keys | What it does |
|---|---|
| Click-drag, `Ctrl`+click, `Shift`+click | Select rows |
| `Ctrl+Shift+A`, or `Ctrl+A` twice | Select all rows |
| `Shift+↑` / `Shift+↓` | Select rows from the keyboard (past a row's first or last line) |
| `Ctrl+C` / `Ctrl+X` (rows selected, or no text selected) | Copy / cut the rows and everything under them |
| `Ctrl+V` (rows selected) | Paste in place of the selected rows |
| `Ctrl+D` | Duplicate the selected rows |
| `Ctrl+B` / `Ctrl+I` / `Ctrl+U` (rows selected) | Bold / italic / underline the whole rows |
| `Alt`+click | Fold or unfold every row at that level |
| `Alt+Shift`+click | Fold or unfold everything |
| `Tab` / `Shift+Tab`, `Alt+→` / `Alt+←` | Indent / outdent the row and everything under it |
| `Alt+↑` / `Alt+↓` | Move the row and everything under it up or down |
| `Backspace` at the start of a row, `Delete` at its end | Join it with the row above / below |
| `↑` / `↓`, `←` / `→` | Move between rows |
| `Alt+Enter` | New row one level up |
| `Shift+Enter` | Line break inside a row |
| `Ctrl+Alt+C` then `1` | Black text |
| `Ctrl+Alt+C` then `2` | Last used text color |
| `Ctrl+Shift+V` | Paste as plain text |
| `Ctrl+Shift+X` / `Ctrl+Shift+H` | Strikethrough / highlight |
| `Ctrl+K`, `Ctrl`+click | Add or edit a link, open it |
| `Ctrl+Alt+1`, `2`, `3` / `0` | Heading / normal row |
| `Ctrl+Enter` | Checkbox: add, tick, untick |
| `Ctrl+T` or `Ctrl+N`, `Ctrl+W` | New tab, close the tab |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / previous tab |
| `Ctrl+]` / `Ctrl+[` | Focus on the row's branch / go out |
| `F9` | Outline sidebar |
| `Ctrl+F` / `Ctrl+H` | Find / replace |
| `F3` / `Shift+F3` | Next / previous match |
| `Ctrl+Alt+M` | Comment on the selected words |
| `F8` / `Shift+F8` | Next / previous open comment |
| Double-click | Comment on the row |
| `Delete` (on an empty row or several rows) | Remove the rows and everything under them |
| `Backspace` (on an empty row or several rows) | Remove the rows but keep what is under them |
| `Esc` | Close Find or drop a selection of rows, otherwise show or hide Review (anything typed in a comment box stays there) |
| `Ctrl`+mouse wheel, `Ctrl` `+` / `-`, `Ctrl+0` | Zoom in or out, back to 100% |

On keyboards with `AltGr`, use the left `Ctrl+Alt` for the `Ctrl+Alt` shortcuts, so `AltGr` can type its characters.

## Coming from version 2 (Outline Review Notepad)

Version 2 kept its outline inside its own browser storage, which Scriber 3 can't read. To bring it over: open version
2, press **Save backup** (◫), then open that `.notepack` file in Scriber 3 (`Ctrl+O`) and save it as a `.scriber`
file. Pages saved with **Save HTML** from version 1 or 2 open the same way.

## History

Scriber was called Outline Review Notepad until version 2. It began as a single HTML file opened in a browser (up to
1.5.7), became a desktop program wrapping that page in 2.0.0, and from 3.0.0 is a native Windows program with
document files. Every version is on the [releases page](https://github.com/DontGoToCollege/Scriber/releases). See
[CHANGELOG.md](CHANGELOG.md).

## Build

```powershell
.\publish.ps1          # -> Scriber.exe (self-contained .NET 8 WPF)
.\publish.ps1 -Run
```

Needs the .NET 8 SDK. The version is set only in `src\Scriber\Scriber.csproj`. The script refuses to rebuild a version
that is already in `Versions\Archive`, and only keeps a build that passes its own self-check: `Scriber.exe --smoke`
makes an outline, edits, comments, saves, reopens, merges a reviewer's copy, imports a 2.x file, pastes and exports,
then writes `PASS` or `FAIL` to `Scriber-Data\smoke.txt` and pictures of the window to `smoke.png` and `smoke-dark.png`.

- `src\Scriber\Model.cs`: the document and its file format, import and merge. `OutlineTree.cs`: rows and their levels.
  `Html.cs` reads old rows and pasted HTML (only reads it; nothing is shown as HTML). `History.cs`: what undo keeps.
- `MainWindow.xaml` and its parts: `Rows.cs`, `Render.cs`, `Selection.cs`, `Mouse.cs`, `Keys.cs`, `Clip.cs`, `Undo.cs`,
  `Files.cs`, `Merge.cs`, `Toolbar.cs`, `ExportDialogs.cs` (their first lines say what each does).
- Files: `DocumentFiles.cs` open, save and drafts; `FileSafety.cs` changes on disk, restore and temporary folders;
  `Backups.cs` dated copies; `ConflictDialog.cs` the question; `Instances.cs` one window, and one writer per outline; `FileType.cs`
  double-click to open.
- `Review.cs` the review panel; `Find.cs` find; `Format.cs` text formatting; `Export.cs` text and print; `RowText.cs`,
  `RowView.cs` and `RowClipboard.cs` a row's text, look and clipboard data; `RowJoin.cs` joining rows;
  `CaretMover.cs` arrow keys across rows; `Tabs.cs`, `BranchFocus.cs`, `Sidebar.cs` and `WordCount.cs` finding your way;
  `RichText.cs` and `Links.cs` links, highlights, checkboxes and headings; `ExportDocx.cs`, `ExportMarkdown.cs` (with
  the web page) and `TextImport.cs`; `Theme.cs` and `Styles.xaml` light and dark; `ViewOptions.cs` the View menu,
  zoom and spacing; `CheatSheet.cs` the `F1` list; `UndoNote.cs` the note with Undo; `OnScreen.cs` work done only for rows in view; `Smoke*.cs` the self-check.
- `tools\tests\start-check.ps1`: checks that a built exe opens its window. `kill-save.ps1`: kills a save halfway, over
  and over, and checks the file still opens.
- `tools\make-icon.ps1`: redraws `src\Scriber\app.ico`.

## License

MIT: free for anyone to use, change and share. See [LICENSE](LICENSE).
