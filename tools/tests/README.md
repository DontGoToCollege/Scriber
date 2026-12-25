# Test scripts

- `checks.json`: the test list, run in one go before a release (test PC checks are added with the piece).
- `start-check.ps1 -Exe <built exe>`: opens a throwaway copy on a hidden desktop, checks the main window appears, closes it.
- `start-check.ps1 -Exe <built exe> -SecondStart`: also one window per outline, with real processes.
- `kill-save.ps1`: kills the real save code 132 times (drafts, backups, settings, Save as, two tabs) and checks nothing is lost or
  half written (build Debug first).
- `testpc-input.ps1`: keys, clicks, drags and saved-outline reads for hands-on checks on the test PC (`C:\TestPC`).
- `testpc-safety.ps1`: power cut during saves, full drive and file read-back checks on the test PC (after `testpc-input.ps1`).
- `testpc-tabs-power.ps1`: power cut at three moments with two tabs open (borrows a test PC itself; after `publish.ps1 -Test`).
- `testpc-recorder.ps1`: runs inside the test PC for `testpc-tabs-power.ps1 -Record`: keys as they arrive, what the
  screen shows and when each file is written, on one timeline, to tell late keys from a missed save.
- `testpc-ui.ps1`: finds things on the test PC's screen by name (after `testpc-input.ps1`).
- `testpc-hands.ps1 -Exe <Scriber exe> -Part <parts>`: hands-on checks (tabs, comments, find, export, print, text,
  sidebar, focus) with real mouse and keyboard; borrows a test PC itself, the header lists parts that fit one borrow.
  It uses `testpc-hands-setup.ps1`, and `testpc-filetype.ps1` for `-Part filetype` (opening `.scriber` files by
  double-click). Run against 4.0.0 on 2026-12-25; `-Part filetype` against the 4.1.0 build the same day.
