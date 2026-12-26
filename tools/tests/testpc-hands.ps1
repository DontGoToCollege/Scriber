# Hands-on checks on a test PC with its real mouse and keyboard. Borrows one itself, sets up, runs the parts in
# the order given on the same outline, and returns it. Keep a slice to about 15 minutes:
#   .\testpc-hands.ps1 -Exe <Scriber exe> -Part filetype
#   .\testpc-hands.ps1 -Exe <Scriber exe> -Part tabs,review,unposted
#   .\testpc-hands.ps1 -Exe <Scriber exe> -Part suggest,dialogs,find,text,nav
# filetype (testpc-filetype.ps1) goes alone: it closes Scriber.
param([string]$Exe, [string[]]$Part, [string]$Shots = $env:TEMP, [string]$Who = 'Scriber hand checks')
$Part = @($Part -split ',')
$T1 = 'C:\Test\a\t.scriber'
function Saved { Start-Sleep -Milliseconds 2200; J $T1 }
function Block([string]$id) { (Saved).blocks | Where-Object id -eq $id }
function TextOf($Block) { @($Block.runs | ForEach-Object { $_.text }) -join '' }
function Tabs { @(UI | Where-Object { $_.Type -eq 'Button' -and $_.Name -like 'Close *' -and $_.Name -notmatch 'find|keyboard' } | ForEach-Object { $_.Name -replace '^Close ' }) }
function Focused { (Ask-UI '$e=[Windows.Automation.AutomationElement]::FocusedElement; $p=$null; if($e.TryGetCurrentPattern([Windows.Automation.TextPattern]::Pattern,[ref]$p)){$p.DocumentRange.GetText(200)}else{$e.Current.Name}').Trim() }
function At-Row([string]$Text) { $r = RowOf $Text; if ($r) { Click ($r.Left + $r.W - 30) $r.Y } else { Write-Host "no row '$Text'" } }
function Select-Row([string]$Text) { At-Row $Text; K 'Home', 'Shift+End' }
function Menu([string[]]$Path) { $null = Tap 'File' 'Button'; foreach ($p in $Path) { Start-Sleep -Milliseconds 300; $null = Tap $p 'MenuItem' } }
function Words { (UI | Where-Object { $_.Type -eq 'Text' -and $_.Name -match '^([\d,]+ of )?[\d,]+ words?$' } | Select-Object -First 1).Name }
function CtrlClick([int]$X, [int]$Y) {
    & (Get-Module TestPC) { param($x, $y)
        $k = Get-TestDevice Msvm_Keyboard
        Invoke-TestDevice $k PressKey @{ keyCode = [uint32]0x11 }
        try { Start-Sleep -Milliseconds 100; Invoke-TestClick $x $y; Start-Sleep -Milliseconds 200 } finally { Invoke-TestDevice $k ReleaseKey @{ keyCode = [uint32]0x11 } }
    } $X $Y
}

Import-Module C:\TestPC\TestPC.psm1
$clock = [Diagnostics.Stopwatch]::StartNew()
Enter-TestPC $Who
try {
. "$PSScriptRoot\testpc-hands-setup.ps1" -Exe $Exe
$S = $Shots
foreach ($now in $Part) {
    Write-Host "== $now ($([int]$clock.Elapsed.TotalSeconds) s)"
    try {
    switch ($now) {
        'filetype' { . "$PSScriptRoot\testpc-filetype.ps1" }
        'tabs' {
            K 'Ctrl+T'; Start-Sleep 1
            Check ((Tabs).Count -eq 2) "Ctrl+T opens a second tab: $((Tabs) -join ', ')"
            T 'two'; K 'Ctrl+N'; Start-Sleep 1
            Check ((Tabs).Count -eq 3) "Ctrl+N opens a third: $((Tabs) -join ', ')"
            K 'Ctrl+W'; Start-Sleep 1
            Check ((Tabs).Count -eq 2) 'Ctrl+W closes the empty one'
            K 'Ctrl+Tab'; Start-Sleep 1
            Check ((Front) -like '*t - Scriber *') "Ctrl+Tab goes round to the file: $(Front)"
            K 'Ctrl+Shift+Tab'; Start-Sleep 1
            Check ((Front) -like '*Untitled - Scriber *') "Ctrl+Shift+Tab goes back: $(Front)"
            $null = Tap 't' 'Button'; Start-Sleep 1
            Check ((Front) -like '*t - Scriber *') 'clicking a tab shows it'
            $null = Tap 'Close Untitled' 'Button'; Start-Sleep 1
            $no = Find 'No' 'Button'
            Check ([bool]$no) 'the x of a tab with an unsaved outline asks first'
            Shot 'tabs-ask'
            if ($no) { Click $no.X $no.Y }; Start-Sleep 1
            Check ((Tabs).Count -eq 0 -and (Front) -like '*t - Scriber *') 'No throws it away, one tab left'
        }
        'nav' {
            K 'F9'; Start-Sleep 1
            $e = Find 'Press list*' 'Text'
            Check ([bool]$e) 'F9 shows the sidebar'
            if ($e) { Click $e.X $e.Y; Start-Sleep 1 }
            Check ((Focused) -like 'Press list*') "clicking it goes to the row: $(Focused)"
            Shot 'sidebar'
            K 'F9'
            At-Row 'Alpha'; K 'Ctrl+]'; Start-Sleep 1
            $shown = @(Rows | ForEach-Object Text)
            Check ($shown.Count -eq 3) "Ctrl+] shows the branch only: $($shown -join ' / ')"
            Check ([bool](Find 'All rows' '*' 2)) 'the breadcrumb is there'
            $r = RowOf 'Hire'; $to = RowOf 'Budget'
            $h = UI | Where-Object { $_.Name -eq [string][char]0x22EE } | Sort-Object { [math]::Abs($_.Y - $r.Y) } | Select-Object -First 1
            Drag @($h.X, $h.Y) @($h.X, ($to.Top + 4)) 'drag'
            $ids = (Saved).blocks.id -join ','
            Check ($ids -eq 'b1,b3,b2,b4,b5') "dragging while focused moves the row inside the branch: $ids"
            K 'Ctrl+Z'
            K 'Ctrl+['; Start-Sleep 1
            Check (@(Rows).Count -eq 5) 'Ctrl+[ shows everything again'
            At-Row 'Budget'; K 'Ctrl+]'; Start-Sleep 1
            $null = Tap 'All rows' '*'; Start-Sleep 1
            Check (@(Rows).Count -eq 5) 'clicking the breadcrumb goes back out'
        }
        'text' {
            $w0 = Words; At-Row 'Hire'; K 'End'; T ' soon today'; Start-Sleep 1; $w1 = Words
            Check ($w0 -and $w1 -and $w0 -ne $w1) "the word count follows typing: $w0 -> $w1"
            K 'Home', 'Shift+End'; Start-Sleep 1
            Check ((Words) -like '* of *') "and counts the selection: $(Words)"
            K 'Ctrl+Shift+H', 'Ctrl+Shift+X'
            $b = Block 'b3'
            Check ([bool]($b.runs | Where-Object { $_.highlight -and $_.strike })) 'Ctrl+Shift+H and Ctrl+Shift+X highlight and strike'
            K 'Ctrl+Enter'
            $b = Block 'b3'
            Check ($b.type -eq 'check' -and -not $b.checked) 'Ctrl+Enter makes a checkbox row'
            K 'Ctrl+Enter'
            Check ([bool](Block 'b3').checked) 'and again ticks it'
            Select-Row 'Press list'; K 'Ctrl+K'; Start-Sleep 1
            Check ([bool](Find 'Link address' 'Edit')) 'Ctrl+K asks for the address'
            T 'example.com'; K 'Enter'; Start-Sleep 1
            K 'End'; T ' after'
            $b = Block 'b5'
            $linked = ($b.runs | Where-Object link | ForEach-Object text) -join ''
            Check ($linked -eq 'Press list') "typing right after a link stays outside it: link='$linked' row='$(TextOf $b)'"
            $r = RowOf 'Press list'
            Invoke-TestPC { Get-Process msedge -ErrorAction SilentlyContinue | Stop-Process -Force }
            CtrlClick ($r.Left + 25) $r.Y; Start-Sleep 4
            Check ([bool](Invoke-TestPC { Get-Process msedge -ErrorAction SilentlyContinue | Select-Object -First 1 })) "Ctrl+click opens the link in the browser: $(Front)"
            Invoke-TestPC { Get-Process msedge -ErrorAction SilentlyContinue | Stop-Process -Force }; Start-Sleep 2
            Select-Row 'Budget'
            $null = Tap 'Choose a text color' 'Button'; Start-Sleep 1
            $null = Tap 'Custom color*' 'Button'; Start-Sleep 1
            $code = Find 'Color code' 'Edit'
            Check ([bool]$code) 'Custom color opens its field'
            if ($code) {
                $before = $code.Text
                Click ($code.X + 120) ($code.Y - 110); Start-Sleep 1
                $picked = (Find 'Color code' 'Edit').Text
                Shot 'color'
                $null = Tap 'OK' 'Button'; Start-Sleep 1
                $c = @((Block 'b2').runs.color)[0]
                Check ($picked -ne $before -and $c -eq $picked) "clicking in the field picks a color and OK applies it: $picked / $c"
            }
        }
        'review' {
            At-Row 'Alpha'; K 'F8'; Start-Sleep 1
            $a = Focused; K 'F8'; Start-Sleep 1; $b = Focused; K 'Shift+F8'; Start-Sleep 1; $c = Focused
            Check ($a -ne $b -and $c -eq $a) "F8 / Shift+F8 step through open comments: $a | $b | $c"
            At-Row 'Alpha'
            $e = Find 'Check date' 'Text'
            if ($e) { Click $e.X $e.Y; Start-Sleep 1 }
            Check ((Focused) -like 'Beta*') "clicking a comment goes to its row: $(Focused)"
            Shot 'comments'
            At-Row 'Alpha'; K 'Home', 'Ctrl+Shift+Right'; K 'Ctrl+Alt+M'; Start-Sleep 1
            Check ([bool](Find 'On *Alpha*' 'Text' 4)) 'Ctrl+Alt+M comments on the selected word'
            T 'about a word'
            # the toolbar's button has the same name: the panel's is the lower one
            $p = UI | Where-Object { $_.Name -eq 'Add comment' -and $_.Type -eq 'Button' } | Sort-Object Top | Select-Object -Last 1; Click $p.X $p.Y
            Start-Sleep 1; $all = @((Saved).comments)
            Check ([bool]($all | Where-Object { $_.quote -eq 'Alpha' -and $_.text -eq 'about a word' })) 'posted with its words'
            At-Row 'Hire'; K 'Home', 'Ctrl+Shift+Right'
            $t = UI | Where-Object { $_.Name -eq 'Add comment' -and $_.Type -eq 'Button' } | Sort-Object Top | Select-Object -First 1; Click $t.X $t.Y; Start-Sleep 1
            Check ([bool](Find 'On *Hire*' 'Text' 4)) "the toolbar button comments on the selection too"
        }
        'suggest' {
            At-Row 'Beta'; K 'Home', 'Ctrl+Shift+Right'; K 'Ctrl+Alt+M'; Start-Sleep 1
            $null = Tap 'Suggest a change' 'Button'; Start-Sleep 1
            T 'Gamma'; $null = Tap 'Suggest' 'Button'; Start-Sleep 1
            # Accept and Reject show once "Add comments" is closed; Done closes Review too
            $null = Tap 'Done' 'Button'; Start-Sleep 1
            $null = Tap 'Review' 'Button'; Start-Sleep 1
            Shot 'suggest'
            $null = Tap 'Accept' 'Button'; Start-Sleep 1
            $text = TextOf (Block 'b4')
            Check ($text -like 'Gamma*launch notes') "suggest then accept changes the row: '$text'"
        }
        'find' {
            # the counter, not the word count ("1 of 22 words")
            $count = { (UI | Where-Object { $_.Name -match '^\d+ of \d+(, in a comment)?$' } | Select-Object -First 1).Name }
            At-Row 'Alpha'; K 'Ctrl+H'; Start-Sleep 1
            T 're'; Start-Sleep 1
            $n1 = & $count
            K 'F3'; Start-Sleep 1
            $n2 = & $count
            K 'Shift+F3'; Start-Sleep 1
            $n3 = & $count
            Check ($n1 -and $n2 -ne $n1 -and $n3 -eq $n1) "Ctrl+H finds, F3 / Shift+F3 step: $n1 | $n2 | $n3"
            $null = Tap 'Replace with' 'Edit'; T 'RE'; $null = Tap 'Replace all' 'Button'; Start-Sleep 1
            $text = ((Saved).blocks | ForEach-Object { TextOf $_ }) -join ' / '
            Check ($text -cmatch 'RE' -and $text -cnotmatch 're') "Replace all: $text"
            K 'Esc'
        }
        'unposted' {
            $box = Find 'New comment' 'Edit' 2 -Quiet
            if (-not $box) { At-Row 'Alpha'; K 'Ctrl+Alt+M'; Start-Sleep 1; $box = Find 'New comment' 'Edit' }
            Click $box.X $box.Y; T 'never posted'
            K 'Alt+F4'; Start-Sleep 2
            $no = Find 'No' 'Button'
            Check ($no -and (Find "*hasn't been posted*" 'Text' 2)) 'closing with an unposted comment asks'
            Shot 'unposted'
            if ($no) { Click $no.X $no.Y }; Start-Sleep 1
            $box = Find 'New comment' 'Edit'
            Check ($box -and $box.Text.Trim() -eq 'never posted') "No stays, with the text: '$($box.Text)'"
            Click $box.X $box.Y; K 'Ctrl+A', 'Del'
        }
        'dialogs' {
            Menu 'Merge a review copy*'; Start-Sleep 2
            T 'C:\Test\a\m.scriber'; K 'Enter'; Start-Sleep 2
            $no = Find 'No' 'Button'
            Check ($no -and (Find '*different outline*' 'Text' 2)) 'merging an unrelated outline warns'
            Shot 'merge'
            if ($no) { Click $no.X $no.Y }; Start-Sleep 1
            Check (@((Saved).blocks).Count -eq 5) 'No merges nothing'
            foreach ($x in @(@('Word*', 'docx'), @('Web page*', 'html'), @('Markdown*', 'md'))) {
                Menu 'Export', $x[0]; Start-Sleep 2
                T "C:\Test\a\out.$($x[1])"; K 'Enter'; Start-Sleep 2
                $len = Invoke-TestPC { param($f) (Get-Item $f -ErrorAction SilentlyContinue).Length } "C:\Test\a\out.$($x[1])"
                Check ($len -gt 100) "Export $($x[1]) through its dialog: $len bytes"
            }
            Menu 'Print or save*'; Start-Sleep 2
            $ok = Find 'Print*' 'Button'
            Check ([bool](Find 'Black text*' 'CheckBox' 2)) 'Print asks what to print'
            if ($ok) { K 'Enter'; Start-Sleep 4 }
            Shot 'print'
            # Windows 11 shows it from Explorer's process, so only its title can be read
            $front = Front
            Check ($front -like '*Scriber - Print') "the print dialog opens: $front"
            K 'Esc'; Start-Sleep 1
        }
    }
    } catch { Write-Host "FAIL  $now stopped: $_ (line $($_.InvocationInfo.ScriptLineNumber))"; Shot "$now-stopped" }
}
}
finally { Exit-TestPC; Write-Host "borrowed $([math]::Round($clock.Elapsed.TotalMinutes, 1)) min" }
