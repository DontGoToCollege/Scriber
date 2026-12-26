# Finds things on the test PC's screen by name (UI Automation), so checks click without guessing positions.
# Dot-source after testpc-input.ps1 and a borrow, then Start-UI once. Do not list the screen of a very long outline: it takes minutes.
$agent = @'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -Name D -Namespace W -MemberDefinition @"
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern System.IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr h, out uint p);
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowTextW(System.IntPtr h, System.Text.StringBuilder s, int max);
"@
[void][W.D]::SetProcessDPIAware()
function Els {
    $ids = @(Get-Process Scriber -ErrorAction SilentlyContinue | ForEach-Object Id)
    $all = [Windows.Automation.Condition]::TrueCondition
    foreach ($top in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $all)) {
        if ($ids -notcontains $top.Current.ProcessId) { continue }
        foreach ($e in @($top) + @($top.FindAll('Descendants', $all))) {
            try {
                $c = $e.Current; $r = $c.BoundingRectangle; $type = $c.ControlType.ProgrammaticName -replace '^ControlType\.'
                if ($c.IsOffscreen -or $r.IsEmpty) { continue }
                $text = ''
                if ($type -in 'Document', 'Edit') {
                    $p = $null
                    if ($e.TryGetCurrentPattern([Windows.Automation.TextPattern]::Pattern, [ref]$p)) { $text = $p.DocumentRange.GetText(400) }
                    elseif ($e.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$p)) { $text = $p.Current.Value }
                }
                "$type`t$($c.Name -replace '\s+', ' ')`t$([int]($r.X + $r.Width / 2))`t$([int]($r.Y + $r.Height / 2))`t$([int]$r.X)`t$([int]$r.Y)`t$([int]$r.Width)`t$([int]$r.Height)`t$($text -replace '\s+', ' ')"
            } catch { }
        }
    }
}
function Front {
    $root = [Windows.Automation.AutomationElement]::RootElement; $walk = [Windows.Automation.TreeWalker]::ControlViewWalker
    $e = [Windows.Automation.AutomationElement]::FocusedElement
    while ($e -and ($up = $walk.GetParent($e)) -and $up -ne $root) { $e = $up }
    "$((Get-Process -Id $e.Current.ProcessId -ErrorAction SilentlyContinue).Name): $($e.Current.Name)"
}
while ($true) {
    if (Test-Path C:\Test\ui\req.ps1) {
        $code = Get-Content C:\Test\ui\req.ps1 -Raw; Remove-Item C:\Test\ui\req.ps1
        $out = try { Invoke-Expression $code | Out-String -Width 4000 } catch { "ERR $_" }
        Set-Content C:\Test\ui\resp.tmp $out -Encoding UTF8; Move-Item C:\Test\ui\resp.tmp C:\Test\ui\resp.txt -Force
    }
    Start-Sleep -Milliseconds 80
}
'@
function Start-UI {
    Invoke-TestPC { param($a) New-Item -ItemType Directory -Force C:\Test\ui | Out-Null; icacls C:\Test /grant 'Users:(OI)(CI)M' /T /Q | Out-Null; Set-Content C:\Test\ui\agent.ps1 $a -Encoding UTF8 } $agent
    Start-TestApp 'conhost.exe' '--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\Test\ui\agent.ps1'
}
function Ask-UI([string]$Code) {
    Invoke-TestPC { param($c)
        Remove-Item C:\Test\ui\resp.txt -ErrorAction SilentlyContinue
        Set-Content C:\Test\ui\req.tmp $c -Encoding UTF8; Move-Item C:\Test\ui\req.tmp C:\Test\ui\req.ps1 -Force
        $until = (Get-Date).AddSeconds(25)
        while (-not (Test-Path C:\Test\ui\resp.txt)) { if ((Get-Date) -gt $until) { throw 'the UI agent did not answer' }; Start-Sleep -Milliseconds 80 }
        Start-Sleep -Milliseconds 30
        Get-Content C:\Test\ui\resp.txt -Raw -Encoding UTF8
    } $Code
}
# every element on screen: Type, Name, X, Y (middle), Left, Top, W, H, Text
function UI {
    foreach ($line in ((Ask-UI 'Els') -split "`r?`n")) {
        $p = $line -split "`t"
        if ($p.Count -ge 9) {
            [pscustomobject]@{ Type = $p[0]; Name = $p[1]; X = [int]$p[2]; Y = [int]$p[3]; Left = [int]$p[4]; Top = [int]$p[5]; W = [int]$p[6]; H = [int]$p[7]; Text = $p[8] }
        }
    }
}
# first element whose name is like $Name (and of $Type), waiting a little for it
function Find([string]$Name, [string]$Type = '*', [int]$Wait = 6, [switch]$Quiet) {
    $until = (Get-Date).AddSeconds($Wait)
    do {
        $e = UI | Where-Object { $_.Name -like $Name -and $_.Type -like $Type } | Select-Object -First 1
        if ($e) { return $e }
    } while ((Get-Date) -lt $until)
    if (-not $Quiet) { Write-Host "NOT FOUND: $Type '$Name'" }
}
function Tap([string]$Name, [string]$Type = '*') { $e = Find $Name $Type; if ($e) { Click $e.X $e.Y; $true } else { $false } }
# the outline's rows on screen, top to bottom
function Rows { @(UI | Where-Object { $_.Type -eq 'Document' } | Sort-Object Top) }
function RowOf([string]$Text) { Rows | Where-Object { $_.Text -like "*$Text*" } | Select-Object -First 1 }
function Front { (Ask-UI 'Front').Trim() }
function Check([bool]$Ok, [string]$What) { Write-Host "$(if ($Ok) { 'PASS' } else { 'FAIL' })  $What" }
# a saved outline as objects
function J([string]$File) { Invoke-TestPC { param($f) Get-Content -LiteralPath $f -Raw -Encoding UTF8 } $File | Out-String | ConvertFrom-Json }
function TextOf($Block) { ($Block.runs | ForEach-Object { $_.text }) -join '' }
# waits until the window in front is like $Like ("Scriber: t - Scriber"); after Start-UI
function Wait-Front([string]$Like = 'Scriber: *- Scriber *', [int]$Seconds = 40) {
    $until = (Get-Date).AddSeconds($Seconds)
    while ((Front) -notlike $Like) { if ((Get-Date) -gt $until) { throw "in front is '$(Front)', not $Like" }; Start-Sleep -Milliseconds 300 }
    Start-Sleep -Milliseconds 800
}

