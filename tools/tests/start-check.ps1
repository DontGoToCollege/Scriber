# Proves a built Scriber opens its real window and closes again: start-check.ps1 -Exe <built exe>
# Runs a throwaway copy (its own empty Scriber-Data) on a hidden desktop, so it can't take focus or touch yours.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System; using System.ComponentModel; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class StartCheck {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct SI { public int cb; public string r, desktop, title; public int x,y,w,h,cx,cy,fill,flags; public short show, r2; public IntPtr r3,i,o,e; }
  [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p,t; public int pid,tid; }
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateDesktopW(string n, IntPtr a, IntPtr b, int f, uint access, IntPtr s);
  [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr d);
  [DllImport("user32.dll")] static extern bool SetThreadDesktop(IntPtr d);
  [DllImport("user32.dll")] static extern bool EnumDesktopWindows(IntPtr d, EnumProc f, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int max);
  [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string dir, ref SI si, out PI pi);
  static IntPtr desk;
  public static int Start(string exe) {
    desk = CreateDesktopW("scribertest", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
    if (desk == IntPtr.Zero) throw new Win32Exception();
    var si = new SI { desktop = "winsta0\\scribertest" }; si.cb = Marshal.SizeOf(si); PI pi;
    if (!CreateProcessW(null, new StringBuilder("\"" + exe + "\" --test"), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref si, out pi)) throw new Win32Exception();
    return pi.pid;
  }
  // The main window's title ("Untitled - Scriber"; an error box is just "Scriber"), or null. close: ask it to close.
  public static string Window(int pid, bool close) {
    string found = null;
    var t = new Thread(() => {
      SetThreadDesktop(desk);
      EnumDesktopWindows(desk, (h, l) => {
        int p; GetWindowThreadProcessId(h, out p);
        var s = new StringBuilder(300); GetWindowTextW(h, s, 300);
        if (p == pid && IsWindowVisible(h) && s.ToString().EndsWith(" - Scriber")) { found = s.ToString(); if (close) PostMessageW(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
        return true;
      }, IntPtr.Zero);
    });
    t.Start(); t.Join();
    return found;
  }
  public static void Done() { CloseDesktop(desk); }
}
'@
$Exe = (Resolve-Path $Exe).Path
$dir = Join-Path ([IO.Path]::GetTempPath()) "scriber-start-$PID"
$app = $null
try {
    New-Item -ItemType Directory $dir | Out-Null
    Get-ChildItem (Split-Path $Exe) | Where-Object Name -ne 'Scriber-Data' | Copy-Item -Destination $dir -Recurse
    $app = Get-Process -Id ([StartCheck]::Start((Join-Path $dir (Split-Path $Exe -Leaf))))
    $null = $app.Handle   # keeps the exit code readable
    $until = (Get-Date).AddSeconds(40)
    while (-not ($title = [StartCheck]::Window($app.Id, $false))) {
        if ($app.HasExited -or (Get-Date) -gt $until) { throw "no window appeared" }
        Start-Sleep -Milliseconds 100
    }
    $null = [StartCheck]::Window($app.Id, $true)
    if (-not $app.WaitForExit(20000)) { throw "the window did not close" }
    if ($app.ExitCode -ne 0) { throw "it exited with code $($app.ExitCode)" }
    $log = Join-Path $dir 'Scriber-Data\app.log'
    if ((Test-Path $log) -and (Select-String -Path $log -Pattern 'unhandled' -Quiet)) { throw "errors in the log:`n$(Get-Content $log -Raw)" }
    "PASS opened '$title' and closed"
}
finally {
    if ($app -and -not $app.HasExited) { $app.Kill(); $app.WaitForExit() }
    [StartCheck]::Done()
    for ($i = 0; (Test-Path $dir) -and $i -lt 20; $i++) { Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue; if (Test-Path $dir) { Start-Sleep -Milliseconds 250 } }
}
