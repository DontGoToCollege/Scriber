# Roadmap: the 42 pieces (owner said do all of them, 2026-12-24)

Remove a line once it has shipped; delete this file when the list is empty.

## Where it stands (2026-12-24, paused 10:20 PM by the owner)

- Step 0 is done and **3.2.0 is released**, but its real keyboard and mouse behaviour was never tried.
- **3.3.0 (lane D) is committed (`d84757e`), reviewed and fixed, not released.** The kill test passed here (120
  kills). Paused during its test PC run so another chat can build three test PCs.
- **Still to run before releasing 3.3.0** (safety, must all pass): power cut during saves (started, nothing read
  back: redo), full drive (under the outline and under `Scriber-Data`), locked target, upgrade from 3.2.0.
- **Passed on the test PC with 3.3.0, don't repeat unless that code changes:** the whole 3.2.0 keyboard and mouse
  list, the changed-on-disk dialog (every choice, X, Esc), the temporary-folder warning, Restore a version and undo.
- **Can't be tested by an agent** (`--test` greys out registration and never takes focus): `.scriber`
  register/double-click/remove, a second start coming forward. Ask the owner to try them after the release.
- Helpers for test PC checks: `tools\tests\testpc-input.ps1`.
- Keep each test PC borrow short: only what needs it (the owner: this run held up other work).
- Then step 2 (UI overhaul). Add there: opening a file held by a stuck copy shows a blank outline with no message.
- After 3.3.0 ships: `Join-Lanes.ps1 -CleanUp` for the four lane copies.

## Order

| Step | Lane | Pieces | Release |
|---|---|---|---|
| 0 | Groundwork (one agent, first) | 40, 41 | with 3.2.0 |
| 1 | A rows | 1-5, 11, 22, 23, 42 | 3.2.0 |
| 1 | B keys and cursor | 19, 20, 24 (not the folding/undo part) | 3.2.0 |
| 1 | C speed and undo | 14-18, 21, and folding stays out of undo (24) | 3.2.0 |
| 1 | D files (moves and replaces files: own release) | 6-10, 13, 35 | 3.3.0 |
| 2 | E UI overhaul | 25-29 | 3.4.0 |
| 3 | F review | 12, 30-33 | 4.0.0 |
| 3 | G find, export, open | 34, 38 | 4.0.0 |
| 3 | H rich text | 36, 37 | 4.0.0 |
| 3 | I navigation | 39 | 4.0.0 |

## Bugs
1. `Ctrl+Shift+L` (the text box's built-in bullets) erases the row's text: the box makes a List that `ReadBox` skips. Check the other built-in editing shortcuts too.
2. `Enter` at the end of a folded row gives its hidden rows to the new empty row.
3. `Enter` at the start of a commented row leaves the comment on the empty row above the text.
4. `Tab` on a selected parent and child flattens them to one level.
5. Dragging a deep row to the top keeps its indent (starts two levels in with nothing above).
6. Two Scriber windows both reopen the last file and can overwrite each other.
7. Autosave never checks whether the file changed on disk (cloud sync, replaced file).

## Safety
8. Dated backups, with File > Restore a version.
9. Autosave at least every few seconds while typing (today it waits for a 1.2 s pause, with no upper limit).
10. Saves survive a power cut (flush before the swap; settings.json too).
11. Say so when deleting rows also deletes their comments.
12. Merge: warn on a different outline or changed row text; deleted threads stay deleted. A merged comment on a row
    that has since been joined to another shows as "Deleted row".
13. A file opened from an email attachment or zip (temp folder): ask to save it somewhere safe.

## Speed (measured headless on 3.1.0: open / new row / undo)
100 rows 1.0 s (with warm-up) / 0.02 s / 0.7 s; 500 rows 3.6 / 0.5 / 3.0 s; 2000 rows 8.4 / 1.3 / 8.4 s.

14. Undo/redo reuse row views instead of rebuilding every one (`RenderRows`, `v.B != b`).
15. Redraw only the affected rows after adding or indenting.
16. Full text boxes only for rows on screen.
17. Undo stores changes, not 150 whole-document copies (about 87 MB at 2000 rows).
18. Faster startup (uncompressed, ReadyToRun): measure before and after.

## Feel
19. `Backspace` at the start of a row joins it to the one above; `Delete` at the end joins the next.
20. `Up`/`Down` keep the cursor's column; `Left`/`Right` cross rows.
21. Undo takes you to what changed.
22. `Alt+Up/Down` moves rows; dragging sideways sets the indent.
23. `Tab` brings the row's children with it.
24. Fewer pop-up messages, `Esc` clears a selection before opening Review, folding stays out of undo.

## UI overhaul
25. New toolbar: proper icons, restyled dropdowns, checkboxes and slider, view settings in a View menu, no Save button.
26. An `F1` cheat sheet instead of the two-line shortcut footer.
27. Dark mode (black text pasted from elsewhere must stay readable).
28. Zoom, a compact spacing option, indent guide lines with softer level colors.
29. Resizable Review panel, name asked once, threads already open.

## Review features
30. Click a comment to jump to its row.
31. Next and previous open comment.
32. Comment on selected words.
33. Reviewers suggest text changes that the author accepts or rejects.

## New features
34. Replace, highlight all matches, search comments.
35. Double-clicking a `.scriber` file opens Scriber (opt-in file type registration).
36. Links, highlighting, strikethrough, checkboxes, headings.
37. More fonts and sizes, custom colors.
38. Export to Word, Markdown and web page; print options; open `.md` and `.txt`.
39. Focus on one branch, outline sidebar, tabs, word count.

## Upkeep
40. Compiler warnings are errors.
41. Source files under 800 lines, `MainWindow` under 2000 lines in all.
42. Self-test checks for bugs 1-5.
