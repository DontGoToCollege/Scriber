# Run through testpc-hands.ps1 -Part filetype (test PC only, Scriber without --test): register .scriber from the app,
# double-click a file with Scriber closed (saved tabs from before), a second start comes to the front, another file opens
# in a tab of the same window, unregister.
function Titles { Invoke-TestPC { @(Get-Process Scriber -ErrorAction SilentlyContinue).Count } }
function Tabs { @(UI | Where-Object { $_.Type -eq 'Button' -and $_.Name -like 'Close *' } | ForEach-Object { $_.Name -replace '^Close ' }) }
function Menu([string]$Item) { $null = Tap 'File' 'Button'; Start-Sleep -Milliseconds 400; Tap $Item 'MenuItem' }
function Reg { Invoke-TestPC { $sid = (New-Object Security.Principal.NTAccount 'tester').Translate([Security.Principal.SecurityIdentifier]).Value
        (Get-ItemProperty "Registry::HKEY_USERS\$sid\Software\Classes\Scriber.Outline\shell\open\command" -ErrorAction SilentlyContinue).'(default)' } }
function Explorer-Item([string]$Name) {
    ((Ask-UI "`$all=[Windows.Automation.Condition]::TrueCondition; foreach(`$t in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children',`$all)){ if(`$t.Current.ClassName -ne 'CabinetWClass'){continue}; foreach(`$e in `$t.FindAll('Descendants',`$all)){ if(`$e.Current.Name -like '$Name' -and `$e.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem'){ `$r=`$e.Current.BoundingRectangle; `"`$([int](`$r.X+40)) `$([int](`$r.Y+`$r.Height/2))`" } } }") -split "`r?`n" | Where-Object { $_ } | Select-Object -First 1)
}
function Open-Item([string[]]$Names) {
    foreach ($n in $Names) { if ($at = Explorer-Item $n) { break } }
    if (-not $at) { Check $false "Explorer shows $($Names -join ' / ')"; return }
    $x, $y = [int[]]($at -split ' ')
    Invoke-TestClick $x $y -Double; Start-Sleep 6
}

Check ([bool](Menu 'Open .scriber files with Scriber')) 'the File menu offers it'
Start-Sleep 2
$cmd = Reg
Check ($cmd -like '*C:\Test\a\Scriber.exe*"%1"*') "registered for this user: $cmd"
# two tabs, then close
K 'Ctrl+O'; Start-Sleep 2; T 'C:\Test\a\u.scriber'; K 'Enter'
# wait for the second tab, and judge what was read once
$until = (Get-Date).AddSeconds(15); do { Start-Sleep 1; $open = @(Tabs) } while ($open.Count -lt 2 -and (Get-Date) -lt $until)
Check ($open.Count -eq 2) "two tabs before closing: $($open -join ', ')"
K 'Alt+F4'; Start-Sleep 3
Check ((Titles) -eq 0) 'Scriber is closed'
Invoke-TestPC { Copy-Item C:\Test\a\m.scriber 'C:\Test\a\clicked.scriber' }
# the folder in Explorer, then a real double-click on the file
Start-TestApp 'explorer.exe' 'C:\Test\a'; Start-Sleep 4
Open-Item 'clicked*'
Shot 'doubleclick'
Check ((Front) -like 'Scriber: clicked - Scriber *') "double-click starts Scriber with that file in front: $(Front)"
$tabs = Tabs
Check ($tabs.Count -eq 3 -and $tabs -contains 't' -and $tabs -contains 'u') "with all the tabs from before, no blank one: $($tabs -join ', ')"
Check ((Titles) -eq 1) 'one Scriber'
# a second start from Explorer: the same window comes to the front
K 'Alt+Tab'; Start-Sleep 2
Check ((Front) -like 'explorer:*') "Explorer is in front: $(Front)"
Open-Item 'Scriber', 'Scriber.exe'
Check ((Front) -like 'Scriber:*' -and (Titles) -eq 1 -and (Tabs).Count -eq 3) "a second start brings Scriber to the front, no second window: $(Front), $(Titles) process"
# double-clicking another file while it runs: a new tab in the same window, which comes to the front
K 'Alt+Tab'; Start-Sleep 2
Open-Item 'm.scriber', 'm'
Check ((Front) -like 'Scriber: m - Scriber *' -and (Tabs).Count -eq 4 -and (Titles) -eq 1) "double-click while running opens a tab in the open window, in front: $(Front), $(Titles) process, $((Tabs) -join ', ')"
Check ([bool](Menu 'Stop opening .scriber files with Scriber')) 'the menu offers to stop'
Start-Sleep 2
Check (-not (Reg)) 'the registration is removed'
K 'Alt+F4'; Start-Sleep 2
