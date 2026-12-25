# Open minor notes

All 42 roadmap pieces had shipped by 4.0.0. Delete a line once it is dealt with, and this file when none are left.

- Right-clicking in the name box with a half-typed name closes the box (`Review.cs`, `NameFocusLost`).
- A power cut during a save leaves a harmless `.saving` file beside the outline (the outline itself is whole).
- Never checked: the dark title bar on Windows 10.
- Closing the window asks once even if several tabs hold unposted text.
- Joining rows can drop a half-typed "remove this" suggestion; undoing a join can leave a suggestion as comment text.
- Two 2,500-row outlines: blank window for several seconds at start (test PC).
- **4.1.0 is not released:** `testpc-tabs-power.ps1` failed twice on the test PC. Every power cut passed, but typed
  text was sometimes not on disk 25 s later (it arrived afterwards, in the right tab). Cause unknown.
