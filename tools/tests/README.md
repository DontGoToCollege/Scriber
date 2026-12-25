# Test scripts

- `start-check.ps1 -Exe <built exe>`: opens a throwaway copy on a hidden desktop, checks the main window appears, closes it.
- `start-check.ps1 -Exe <built exe> -SecondStart`: also one window per outline, with real processes.
- `kill-save.ps1`: kills a process mid-save 40 times; the outline must open whole every time (build Debug first).
