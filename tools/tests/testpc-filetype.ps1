# NOT YET RUN. Without --test, on the test PC only, after testpc-hands-setup.ps1: register .scriber from the app,
# double-click a file with Scriber closed (saved tabs from before), a second start comes to the front, unregister.
. "$PSScriptRoot\testpc-input.ps1"; . "$PSScriptRoot\testpc-ui.ps1"
function Titles { Invoke-TestPC { @(Get-Process Scriber -ErrorAction SilentlyContinue).Count } }
function Tabs { @(UI | Where-Object { $_.Type -eq 'Button' -and $_.Name -like 'Close *' } | ForEach-Object { $_.Name -replace '^Close ' }) }
function Menu([string]$Item) { $null = Tap 'File' 'Button'; Start-Sleep -Milliseconds 400; Tap $Item 'MenuItem' }
function Reg { Invoke-TestPC { $sid = (New-Object Security.Principal.NTAccount 'tester').Translate([Security.Principal.SecurityIdentifier]).Value
        (Get-ItemProperty "Registry::HKEY_USERS\$sid\Software\Classes\Scriber.Outline\shell\open\command" -ErrorAction SilentlyContinue).'(default)' } }

Check ([bool](Menu 'Open .scriber files with Scriber')) 'the File menu offers it'
Start-Sleep 2
$cmd = Reg
Check ($cmd -like '*C:\Test\a\Scriber.exe*"%1"*') "registered for this user: $cmd"
# two tabs, then close
Menu 'Open recent' | Out-Null
K 'Esc', 'Esc'
K 'Ctrl+O'; Start-Sleep 2; T 'C:\Test\a\u.scriber'; K 'Enter'; Start-Sleep 2
Check ((Tabs).Count -eq 2) "two tabs before closing: $((Tabs) -join ', ')"
K 'Alt+F4'; Start-Sleep 3
Check ((Titles) -eq 0) 'Scriber is closed'
Invoke-TestPC { Copy-Item C:\Test\a\m.scriber 'C:\Test\a\clicked.scriber' }
# the folder in Explorer, then a real double-click on the file
Start-TestApp 'explorer.exe' 'C:\Test\a'; Start-Sleep 4
function Explorer-Item([string]$Name) {
    ((Ask-UI "`$all=[Windows.Automation.Condition]::TrueCondition; foreach(`$t in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children',`$all)){ if(`$t.Current.ClassName -ne 'CabinetWClass'){continue}; foreach(`$e in `$t.FindAll('Descendants',`$all)){ if(`$e.Current.Name -like '$Name' -and `$e.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem'){ `$r=`$e.Current.BoundingRectangle; `"`$([int](`$r.X+40)) `$([int](`$r.Y+`$r.Height/2))`" } } }") -split "`r?`n" | Where-Object { $_ } | Select-Object -First 1)
}
$at = Explorer-Item 'clicked*'
Check ([bool]$at) "the file is in Explorer at $at"
$x, $y = [int[]]($at -split ' ')
Invoke-TestClick $x $y -Double; Start-Sleep 6
Shot 'doubleclick'
Check ((Front) -like 'Scriber: clicked - Scriber') "double-click starts Scriber with that file in front: $(Front)"
$tabs = Tabs
Check ($tabs.Count -eq 3 -and $tabs -contains 't' -and $tabs -contains 'u') "with all the tabs from before: $($tabs -join ', ')"
Check ((Titles) -eq 1) 'one Scriber'
# a second start while something else is in front
Start-TestApp 'notepad.exe'; Start-Sleep 3
Check ((Front) -like 'Notepad:*') "Notepad is in front: $(Front)"
Start-TestApp 'C:\Test\a\Scriber.exe'; Start-Sleep 5
Check ((Front) -like 'Scriber:*' -and (Titles) -eq 1) "a second start brings Scriber to the front, no second window: $(Front)"
Invoke-TestPC { Get-Process notepad -ErrorAction SilentlyContinue | Stop-Process -Force }
# double-clicking another file while it runs: a tab in the same window
$at = Explorer-Item 'm.scriber'
if (-not $at) { $at = Explorer-Item 'm' }
Check ([bool](Menu 'Stop opening .scriber files with Scriber')) 'the menu offers to stop'
Start-Sleep 2
Check (-not (Reg)) 'the registration is removed'
K 'Alt+F4'; Start-Sleep 2
