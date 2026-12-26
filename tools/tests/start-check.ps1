# Proves a built Scriber opens its real window and closes again: start-check.ps1 -Exe <built exe>
# Runs a throwaway copy (its own empty Scriber-Data) on a hidden desktop, so it can't take focus or touch yours.
# -SecondStart also checks one window with real processes: a file in a tab behind comes up, a different file opens in a new
# tab, a hung window leaves the file to a window of its own, of two windows the right one gets the file, and two files
# started at once share one window.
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
        if (p == pid && IsWindowVisible(h) && System.Text.RegularExpressions.Regex.IsMatch(s.ToString(), @" - Scriber \d[\d.]*$")) { found = s.ToString(); if (close) PostMessageW(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
        return true;
      }, IntPtr.Zero);
    });
    t.Start(); t.Join();
    return found;
  }
  [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr process);
  [DllImport("ntdll.dll")] static extern int NtResumeProcess(IntPtr process);
  public static void Freeze(IntPtr process, bool on) { if (on) NtSuspendProcess(process); else NtResumeProcess(process); }
  public static void Done() { CloseDesktop(desk); }
}
'@
$Exe = (Resolve-Path $Exe).Path
$dir = Join-Path ([IO.Path]::GetTempPath()) "scriber-start-$PID"
$app = $null
$others = @()
$files = @()
$both = @()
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
        function Wait-Title($want, $why, $p = $app) {
            $until = (Get-Date).AddSeconds(40)
            while ([StartCheck]::Window($p.Id, $false) -notlike "$want - Scriber *") {
                if ($p.HasExited -or (Get-Date) -gt $until) { throw "$why (the window says '$([StartCheck]::Window($p.Id, $false))')" }
                Start-Sleep -Milliseconds 100
            }
        }
        # beside the built exe: a file under the temp folder would bring up Scriber's own warning instead
        function New-Outline($letter) {
            $path = Join-Path (Split-Path $Exe) "start-$letter-$PID.scriber"
            Set-Content $path '{"blocks":[{}]}'
            $script:files += $path
            $path
        }
        function Send-File($path, $why) { if (-not (Start-Copy "`"$path`"").WaitForExit(20000)) { throw $why } }
        Wait-Title "tab-a-$PID" "the tabs of last time did not open"
        Send-File $tabs[1] "a file in a background tab got a second window"
        Wait-Title "tab-b-$PID" "the background tab did not come up"
        "PASS tabs restored, and a second start brings its tab up"
        if (-not (Start-Copy '').WaitForExit(20000)) { throw "a second start opened its own window" }
        $c = New-Outline 'c'
        Send-File $c "a different file got its own window"
        Wait-Title "start-c-$PID" "the file did not open in the running window"
        Send-File $c "the same file was opened twice"
        "PASS a different file opens in the running window"
        # hung: the file still opens, in a window of its own, and the first one leaves it alone when it wakes up
        $d = New-Outline 'd'
        [StartCheck]::Freeze($app.Handle, $true)
        $two = Start-Copy "`"$d`""
        Wait-Title "start-d-$PID" "a hung window swallowed the file" $two
        [StartCheck]::Freeze($app.Handle, $false)
        Start-Sleep -Seconds 2
        Wait-Title "start-c-$PID" "the woken window took the file too"
        "PASS a hung window leaves the file to its own window"
        Send-File $d "the same file was opened twice"
        Send-File $tabs[0] "the window holding the file did not get it"
        Wait-Title "tab-a-$PID" "the window holding the file did not show it"
        Send-File (New-Outline 'e') "a third window appeared"
        Wait-Title "start-e-$PID" "the newer window did not get the file" $two
        "PASS of two windows the holder wins, else the one used last"
        foreach ($p in $two, $app) {
            $null = [StartCheck]::Window($p.Id, $true)
            if (-not $p.WaitForExit(20000)) { throw "a window did not close" }
        }
        # two files at once with nothing running (Explorer, two files selected): one window for both
        $both = (New-Outline 'f'), (New-Outline 'g')
        $pair = $both | ForEach-Object { Start-Copy "`"$_`"" }
        $until = (Get-Date).AddSeconds(40)
        while (@($pair | Where-Object { -not $_.HasExited }).Count -ne 1) {
            if ((Get-Date) -gt $until) { throw "two files started at once did not end up in one window" }
            Start-Sleep -Milliseconds 100
        }
        $app = $pair | Where-Object { -not $_.HasExited }
        Start-Sleep -Seconds 2
        if (-not ($title = [StartCheck]::Window($app.Id, $false))) { throw "the window for two files went away" }
    }
    $null = [StartCheck]::Window($app.Id, $true)
    if (-not $app.WaitForExit(20000)) { throw "the window did not close" }
    if ($app.ExitCode -ne 0) { throw "it exited with code $($app.ExitCode)" }
    if ($SecondStart) {
        $kept = (Get-Content (Join-Path $dir 'Scriber-Data\settings.json') -Raw | ConvertFrom-Json).OpenTabs -split '\|'
        if ($both | Where-Object { $kept -notcontains $_ }) { throw "one of two files started at once was lost: $($kept -join ', ')" }
        "PASS two files at once share one window"
    }
    $log = Join-Path $dir 'Scriber-Data\app.log'
    if ((Test-Path $log) -and (Select-String -Path $log -Pattern 'unhandled' -Quiet)) { throw "errors in the log:`n$(Get-Content $log -Raw)" }
    "PASS opened '$title' and closed"
}
finally {
    foreach ($p in @($app) + $others) { if ($p -and -not $p.HasExited) { $p.Kill(); $p.WaitForExit() } }
    if ($files) { Remove-Item $files -ErrorAction SilentlyContinue }
    if ($tabs) { Remove-Item $tabs -ErrorAction SilentlyContinue }
    [StartCheck]::Done()
    for ($i = 0; (Test-Path $dir) -and $i -lt 20; $i++) { Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue; if (Test-Path $dir) { Start-Sleep -Milliseconds 250 } }
}
