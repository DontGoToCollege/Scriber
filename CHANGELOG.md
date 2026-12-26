# Changelog

## 4.1.1 (2026-12-26)

- The version number shows by the name at the top left of the window ("Untitled - Scriber 4.1.1").

## 4.1.0 (2026-12-25)

- **Fixed: typed text could be left out of the file.** Characters typed just before switching tabs (Ctrl+Tab), closing
  a tab (Ctrl+W) or closing Scriber, mostly while it was busy with a long outline, showed on screen or said Saved but
  were never written. 4.0.0 has this fault.

- **One window**: double-clicking a second `.scriber` file (or starting Scriber with it) opens it as a tab in the window
  that is already open and brings that window forward, instead of opening another window. If that window can't take it
  (stuck, closing or showing a dialog), it opens in a window of its own as before.

## 4.0.0 (2026-12-25)

Tabs, suggested changes, rich text and more ways in and out.

- **Tabs**: several outlines in one window. `Ctrl+T` or `Ctrl+N` opens a new tab (`Ctrl+N` used to replace the
  outline on screen), opened and recent files get their own tab, `Ctrl+W` closes one and `Ctrl+Tab` steps through them.
  Each keeps its own undo, and the tabs come back at the next start, also when you start by double-clicking a file
  while Scriber is closed.
- Closing a tab or the window **asks before dropping a comment, reply or suggestion you typed but didn't post**.
- **Finding your way**: focus on one branch (`Ctrl+]`, back with `Ctrl+[`), an outline sidebar (`F9`), and a word
  count of the outline and of what is selected.
- **Suggested changes**: a reviewer proposes new text for a row or for selected words, and you accept or reject it.
  If the row changed since, you are asked first.
- **Comment on selected words** (`Ctrl+Alt+M`); they are marked in the row while the thread is open.
- **Review**: click a comment to go to its row, `F8` / `Shift+F8` for the next or previous open one.
- **Safer merging**: a warning if the copy looks like another outline or its row text differs, deleted threads stay
  deleted, and comments follow rows that were joined.
- **Replace** (`Ctrl+H`, one or all), every match highlighted, `F3` / `Shift+F3`, and find looks in comments too.
- **Rich text**: links (`Ctrl+K`, `Ctrl`+click opens; web and mail only), highlighting, strikethrough, checkbox rows
  and headings.
- **More fonts and sizes**, any text color, and highlight colors.
- **Export** to Word, web page, Markdown or plain text, choose what gets printed, and open `.md` and `.txt` files as
  new outlines (a file you opened that way, or an old saved page, is never written over, by saving or exporting,
  also after a restart). Lists in the Word export are typed numbers and bullets,
  not Word's automatic lists.
- Reviewers need 4.0 too: **an outline saved by 4.0 and saved again by 3.x loses the new formatting**, the words a
  comment is about and suggested changes.
- On keyboards with `AltGr`, use the left `Ctrl+Alt` for `Ctrl+Alt+M` and `Ctrl+Alt+1`, `2`, `3`, `0`: `AltGr` keeps
  typing its characters.

## 3.4.0 (2026-12-24)

A new look.

- **Dark mode** (View menu). It changes only what you see: your text colors are saved, copied and printed as before,
  and dark text is shown light so it stays readable.
- **New toolbar** with clear icons. The view settings (row numbers, colored rows) moved to a **View** menu, and the
  Save button is gone: outlines that are files save themselves, a new one offers **Save as file**, and `Ctrl+S` works
  as before.
- **`F1`** (or **?**) lists the keyboard and mouse shortcuts, in place of the two lines at the bottom.
- **Zoom** with `Ctrl`+mouse wheel (`Ctrl+0` for 100%), a **compact spacing** option, lines that show which rows are
  under which, softer level colors and a narrower margin.
- **Review**: drag its edge to resize it, threads are open without clicking, and your name is asked once (**Change**
  to edit it).
- Opening an outline that a stuck copy of Scriber still holds now says so, instead of showing a blank outline. The
  temporary-folder warning comes up after the outline is on screen.

## 3.3.0 (2026-12-24)

Protects your files.

- **No silent overwrites.** If the file changed on disk (cloud sync, another program, a copied file), Scriber asks:
  keep yours as a copy, use the version on disk, overwrite it, or decide later.
- **Backups**: a dated copy of a file is kept before Scriber first changes it, and before it is overwritten.
  **File > Restore a version** puts one back, as a single undo step.
- **One window per outline.** Opening one that is already open, or starting Scriber again, doesn't open a second
  window.
- **Autosaves every few seconds while you type**, without waiting for a pause.
- **Safer saves**: a save is flushed to disk before it replaces the file, so a crash or power cut can't leave half a file.
- A file opened from a **temporary folder** (an email attachment, a zip) says so and asks to be saved somewhere safe.
- Optional: **File > Open .scriber files with Scriber**, to double-click outlines (your Windows user only; turn it off
  from the same menu). Not yet tried with a real double-click.

## 3.2.0 (2026-12-24)

Faster on long outlines, and rows behave more like text.

- **`Backspace` at the start of a row joins it to the one above**, and `Delete` at its end joins the next one. Comments
  follow the text.
- **Arrow keys cross rows**: `Up` and `Down` keep the cursor's column, `Left` and `Right` step over a row's ends.
- **Moving rows**: `Alt+↑` / `Alt+↓` moves a row, with everything under it, past its neighbor. `Tab` and `Shift+Tab`
  take what's under a row with it. Dropped rows get a level that fits their new place; drag sideways to pick it.
- `Enter`, **Add** and `Alt+Enter` no longer move comments or rows under a row onto the wrong one.
- Deleting rows that have comments says how many went, with a one-click **Undo**.
- **Much faster** on long outlines, and Scriber starts sooner. The download is bigger for it.
- **Undo and redo take you to what changed.** Folding and unfolding is no longer undone, and undo never refolds rows.
- Fewer pop-up messages. `Esc` closes Find or drops a selection of rows before it shows or hides Review.
- `Ctrl+Shift+L` no longer erases a row's text, and the other hidden text box shortcuts (alignment, spacing and the
  like) are off. `Ctrl+Shift+N` no longer starts a new outline.
- Rows hidden in a folded branch can no longer be deleted by accident: folding, `Backspace`, `Tab`, dropping and pasting
  always leave you on a row you can see.
- After dragging rows by their handle, `Delete` and `Backspace` act on the dragged rows, and `Shift+↑` / `Shift+↓`
  select from where they landed.
- Pasting several rows at the end of a row no longer takes the rows under it away from it.
- A half-typed comment goes back to its row when you undo a join, and a comment can't be posted to a deleted row.
- Removing a row together with one deeper under it no longer leaves a gap in the levels.

## 3.1.0 (2026-11-20)

Copying and pasting between Scriber and other programs.

- **Copy and cut rows** with `Ctrl+C` / `Ctrl+X` (several rows selected, or a row with no text selected). They
  paste into Word, Outlook, Google Docs and web editors as real nested bulleted and numbered lists with their bold,
  italics and colors; into Notepad and chats as text with one Tab per level; and into Scriber with nothing lost
  (comments come along when you cut and paste).
- **Paste in place of selected rows** with `Ctrl+V`, **duplicate** with `Ctrl+D`, select rows with
  `Shift+↑` / `Shift+↓`, and `Ctrl+A` twice selects every row. `Ctrl+B` / `I` / `U` work on several selected
  rows.
- **Smarter paste**: text copied from a PDF keeps its structure (wrapped lines are joined, and Word's bullets and
  numbering styles set the levels). Markdown (`- lists`, `# headings`, `**bold**`, `*italic*`), letters,
  roman numerals, `(1)` and `1.2.3` numbering are understood. Word headings become outline levels, and Word rows
  moved with Increase Indent keep their level.
- After a paste, a note offers **Undo** and **Text only** (keep the text and levels, drop the formatting).
- **Drag and drop**: drag rows by their handle into Word or another program, and drag text in from other programs.
- Down or Up on the first or last row ends a multi-row selection.

## 3.0.2 (2026-11-20)

- A window closed on a screen with a different scale (say 100% next to 125%) reopens where you left it. It used to
  creep further away each time, and could end up off the screen.

## 3.0.1 (2026-11-20)

- The text color shortcut is now `Ctrl+Alt+C`, then `1` (black) or `2` (last color). `Alt+C` is often taken by
  other tools (AutoHotkey scripts, for one), so it never reached Scriber.
- A window left maximized on a second screen opens maximized there again (it used to jump to the main screen).
- Opening an outline puts the caret in its first row, so you can type or paste right away without clicking.

## 3.0.0 (2026-11-20)

The first release named Scriber, and a rewrite: a native Windows program with no web page inside.

- **Document files.** Each outline is a `.scriber` file you open and save (`Ctrl+N`, `Ctrl+O`, `Ctrl+S`,
  `Ctrl+Shift+S`, Open recent). Saved outlines save themselves as you work; new ones are kept as a draft until you
  save them. The window title shows the document's name. Opening another outline never wipes the current one without
  asking.
- **Reviewing by file.** Send the `.scriber` file; reviewers comment in their own Scriber. **Merge a review copy**
  adds their new comments and replies to yours.
- **For people without Scriber:** export as plain text, or print / save as PDF.
- **Find** with `Ctrl+F`.
- Your reviewer name is kept on your PC only. (Version 2 saved it into shared files, so reviewers could end up
  posting under the author's name.)
- No longer needs the WebView2 runtime.
- Fixes from version 2: pasting a multi-line list no longer replaces the row's text; plain-text paste counts one Tab
  as one level and leading spaces even without bullets; `Delete` and `Ctrl+Backspace` edit text while typing (they
  remove rows only on an empty row or several selected rows); `Esc` in a comment box keeps what you typed; dropping
  rows onto their own child does nothing; a failed save shows a clear warning.
- `Enter` in the middle of a row moves the text after the caret to the new row. `Up` and `Down` move between lines of
  a long row before moving to the next row.
- **Upgrading from 2.x:** version 2 kept its outline in browser storage that version 3 can't read. In version 2 press
  **Save backup**, then open that `.notepack` in Scriber 3 and save it as a `.scriber` file. Saved `.html` pages from
  versions 1 and 2 open too.

## 2.1.0 (never released; part of 3.0.0)

- Renamed from Outline Review Notepad to Scriber. The exe is now `Scriber.exe` and its data folder `Scriber-Data`.
  An existing `OutlineReviewNotepad-Data` folder beside the exe is renamed on first run, so the outline carries over.

## 2.0.0 (2026-11-11)

- Outline Review Notepad is now a desktop program: one portable `OutlineReviewNotepad.exe` instead of an HTML file in
  a browser.
- The outline is kept in `OutlineReviewNotepad-Data` beside the exe. It no longer depends on which browser opened the
  file or where the file was.
- Save HTML and Save backup use normal Windows Save dialogs. The saved HTML still opens in any browser for reviewers.
- Window size and position are remembered.
- The version is shown from one place, and saved files are named after it.

## 1.5.7

- The last single-file HTML version. It labels itself 1.5.6 inside.
