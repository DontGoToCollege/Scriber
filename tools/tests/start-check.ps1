# Proves a built Scriber opens its real window and closes again: start-check.ps1 -Exe <built exe>
# Runs a throwaway copy (its own empty Scriber-Data) on a hidden desktop, so it can't take focus or touch yours.
# -SecondStart also checks one window per outline with real processes: a second start, a different file, the same file again,
# and two tabs from last time, of which a second start brings up the one behind.
# The copy is only ever started in test mode; -Mode lets the command that runs this say so.
param([Parameter(Mandatory)][string]$Exe, [ValidateSet('--test')][string]$Mode = '--test', [switch]$SecondStart)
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
  public static int Start(string exe, string mode, string args) {
    if (desk == IntPtr.Zero) desk = CreateDesktopW("scribertest", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
    if (desk == IntPtr.Zero) throw new Win32Exception();
    var si = new SI { desktop = "winsta0\\scribertest" }; si.cb = Marshal.SizeOf(si); PI pi;
    if (!CreateProcessW(null, new StringBuilder("\"" + exe + "\" " + mode + " " + args), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref si, out pi)) throw new Win32Exception();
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
$others = @()
$file = $null
$tabs = @()
try {
    New-Item -ItemType Directory $dir | Out-Null
    Get-ChildItem (Split-Path $Exe) | Where-Object Name -ne 'Scriber-Data' | Copy-Item -Destination $dir -Recurse
    $copy = Join-Path $dir (Split-Path $Exe -Leaf)
    if ($SecondStart) {
        $tabs = "a", "b" | ForEach-Object { Join-Path (Split-Path $Exe) "tab-$_-$PID.scriber" }
        $tabs | ForEach-Object { Set-Content $_ '{"blocks":[{}]}' }
        New-Item -ItemType Directory (Join-Path $dir 'Scriber-Data') | Out-Null
        @{ OpenTabs = $tabs -join '|'; LastDocument = $tabs[0] } | ConvertTo-Json | Set-Content (Join-Path $dir 'Scriber-Data\settings.json') -Encoding utf8
    }
    $app = Get-Process -Id ([StartCheck]::Start($copy, $Mode, ''))
    $null = $app.Handle   # keeps the exit code readable
    $until = (Get-Date).AddSeconds(40)
    while (-not ($title = [StartCheck]::Window($app.Id, $false))) {
        if ($app.HasExited -or (Get-Date) -gt $until) { throw "no window appeared" }
        Start-Sleep -Milliseconds 100
    }
    if ($SecondStart) {
        function Start-Copy($with) { $p = Get-Process -Id ([StartCheck]::Start($copy, $Mode, $with)); $null = $p.Handle; $script:others += $p; $p }
        function Wait-Title($want, $why) {
            $until = (Get-Date).AddSeconds(40)
            while ([StartCheck]::Window($app.Id, $false) -ne "$want - Scriber") {
                if ($app.HasExited -or (Get-Date) -gt $until) { throw "$why (the window says '$([StartCheck]::Window($app.Id, $false))')" }
                Start-Sleep -Milliseconds 100
            }
        }
        Wait-Title "tab-a-$PID" "the tabs of last time did not open"
        if (-not (Start-Copy "`"$($tabs[1])`"").WaitForExit(20000)) { throw "a file in a background tab got a second window" }
        Wait-Title "tab-b-$PID" "the background tab did not come up"
        "PASS tabs restored, and a second start brings its tab up"
        if (-not (Start-Copy '').WaitForExit(20000)) { throw "a second start opened its own window" }
        # beside the built exe: a file under the temp folder would bring up Scriber's own warning instead
        $name = "start-check-$PID"
        $file = Join-Path (Split-Path $Exe) "$name.scriber"
        Set-Content $file '{"blocks":[{}]}'
        $two = Start-Copy "`"$file`""
        $until = (Get-Date).AddSeconds(40)
        while ([StartCheck]::Window($two.Id, $false) -ne "$name - Scriber") {
            if ($two.HasExited -or (Get-Date) -gt $until) { throw "a different file did not get its own window" }
            Start-Sleep -Milliseconds 100
        }
        if (-not (Start-Copy "`"$file`"").WaitForExit(20000)) { throw "the same file was opened twice" }
        if ($app.HasExited -or $two.HasExited) { throw "a window went away" }
        $null = [StartCheck]::Window($two.Id, $true)
        if (-not $two.WaitForExit(20000)) { throw "the second window did not close" }
        "PASS one window per outline"
    }
    $null = [StartCheck]::Window($app.Id, $true)
    if (-not $app.WaitForExit(20000)) { throw "the window did not close" }
    if ($app.ExitCode -ne 0) { throw "it exited with code $($app.ExitCode)" }
    $log = Join-Path $dir 'Scriber-Data\app.log'
    if ((Test-Path $log) -and (Select-String -Path $log -Pattern 'unhandled' -Quiet)) { throw "errors in the log:`n$(Get-Content $log -Raw)" }
    "PASS opened '$title' and closed"
}
finally {
    foreach ($p in @($app) + $others) { if ($p -and -not $p.HasExited) { $p.Kill(); $p.WaitForExit() } }
    if ($file) { Remove-Item $file -ErrorAction SilentlyContinue }
    if ($tabs) { Remove-Item $tabs -ErrorAction SilentlyContinue }
    [StartCheck]::Done()
    for ($i = 0; (Test-Path $dir) -and $i -lt 20; $i++) { Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue; if (Test-Path $dir) { Start-Sleep -Milliseconds 250 } }
}
