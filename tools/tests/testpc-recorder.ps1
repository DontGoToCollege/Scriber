# Runs inside the test PC (testpc-tabs-power.ps1 starts it): one timeline that says where a missed save happened.
# It notes every key when Windows gets it, what Scriber's focused row and status line show (UI Automation), whether
# its window answers, and when each outline file was written and what it then starts with. A line only on change.
param([string]$A, [string]$B, [string]$Log = 'C:\Test\rec.log')
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System; using System.Collections.Concurrent; using System.Runtime.InteropServices; using System.Threading;
public static class Rec {
    delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookExW(int id, Proc p, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMessageW(out MSG m, IntPtr window, uint from, uint to);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr window);
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }
    public static ConcurrentQueue<string> Keys = new ConcurrentQueue<string>();
    static Proc keep;
    public static void Start() {
        var t = new Thread(() => {
            keep = (code, w, l) => {
                if (code >= 0 && ((long)w == 0x100 || (long)w == 0x104))
                    Keys.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff") + " key " + Marshal.ReadInt32(l).ToString("X2"));
                return CallNextHookEx(IntPtr.Zero, code, w, l);
            };
            SetWindowsHookExW(13, keep, GetModuleHandleW(null), 0);
            MSG m; while (GetMessageW(out m, IntPtr.Zero, 0, 0) > 0) { }
        });
        t.IsBackground = true; t.Start();
    }
}
'@
function Note([string]$Line) { [IO.File]::AppendAllText($Log, "$Line`r`n") }
$seen = @{}
# read only after it was written, and only its start, so the reading is never in the way of a save
function Head([string]$File) {
    $i = Get-Item -LiteralPath $File -ErrorAction SilentlyContinue
    if (-not $i) { return 'gone' }
    $stamp = $i.LastWriteTime.ToString('HH:mm:ss.fff')
    if ($seen[$File] -notlike "$stamp *") {
        try {
            $s = [IO.File]::Open($File, 'Open', 'Read', 'ReadWrite, Delete')
            try { $bytes = New-Object byte[] 4000; $n = $s.Read($bytes, 0, 4000) } finally { $s.Dispose() }
            $m = [regex]::Match([Text.Encoding]::UTF8.GetString($bytes, 0, $n), '"text":\s*"([ab]*)row 1 ')
            $seen[$File] = "$stamp $(if ($m.Success) { $m.Groups[1].Value } else { '?' })"
        } catch { return "$stamp unread" }
    }
    $seen[$File]
}
[Rec]::Start()
Note "$(Get-Date -Format HH:mm:ss.fff) recording"
$last = ''; $statusOf = 0; $status = $null
while ($true) {
    $k = $null; while ([Rec]::Keys.TryDequeue([ref]$k)) { Note $k }
    $now = 'no Scriber'
    $p = Get-Process Scriber -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p -and $p.MainWindowHandle -ne 0) {
        $screen = '?'; $said = '?'
        if ([Rec]::IsHungAppWindow($p.MainWindowHandle)) { $screen = 'NOT RESPONDING' }
        else {
            try {
                $e = [Windows.Automation.AutomationElement]::FocusedElement; $tp = $null
                if ($e.Current.ProcessId -ne $p.Id) { $screen = 'focus elsewhere' }
                elseif ($e.TryGetCurrentPattern([Windows.Automation.TextPattern]::Pattern, [ref]$tp)) {
                    $screen = [regex]::Match($tp.DocumentRange.GetText(60), '^[ab]*(row \d+)?').Value
                }
                else { $screen = "focus on $($e.Current.ControlType.ProgrammaticName)" }
                if ($statusOf -ne $p.Id) {
                    $by = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::AutomationIdProperty), 'Status'
                    $status = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle).FindFirst('Descendants', $by)
                    if ($status) { $statusOf = $p.Id }
                }
                if ($status) { $said = $status.Current.Name }
            } catch { $screen = 'unreadable' }
        }
        $now = "window '$($p.MainWindowTitle)' row '$screen' status '$said'"
    }
    $now = "$now | A $(Head $A) | B $(Head $B)"
    if ($now -ne $last) { Note "$(Get-Date -Format HH:mm:ss.fff) $now"; $last = $now }
    Start-Sleep -Milliseconds 100
}
