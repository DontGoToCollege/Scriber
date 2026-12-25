# Roadmap: the 42 pieces (owner said do all of them, 2026-12-24)

Remove a line once it has shipped; delete this file when the list is empty.

## Where it stands (2026-12-24)

- 3.2.0, 3.3.0 and 3.4.0 (UI overhaul, pieces 25-29) are released.
- Minor: right-clicking in the name box with a half-typed name collapses it (`Review.cs:91-93`).
- **Not yet tried** (`--test` greys out registration and never takes focus): `.scriber` register/double-click/remove,
  a second start coming forward. Ask the owner to try them.
- Keep each test PC borrow short: only what needs it (the owner).
- A power cut during a save leaves a harmless `.saving` file beside the outline (the outline itself is whole).
- Left to do: `Join-Lanes.ps1 -CleanUp` for the four lane copies.

## Left, all for 4.0.0

**F review**
- 12. Merge: warn on a different outline or changed row text; deleted threads stay deleted. A merged comment on a row
  that has since been joined to another shows as "Deleted row".
- 30. Click a comment to jump to its row.
- 31. Next and previous open comment.
- 32. Comment on selected words.
- 33. Reviewers suggest text changes that the author accepts or rejects.

**G find, export, open**
- 34. Replace, highlight all matches, search comments.
- 38. Export to Word, Markdown and web page; print options; open `.md` and `.txt`.

**H rich text**
- 36. Links, highlighting, strikethrough, checkboxes, headings. (Any new color must go through `Theme.Ink`.)
- 37. More fonts and sizes, custom colors.

**I navigation**
- 39. Focus on one branch, outline sidebar, tabs, word count.
