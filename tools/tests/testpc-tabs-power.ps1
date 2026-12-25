# Test PC: power cut at three moments with two tabs open, each with changes of its own. Borrows and returns a test PC.
# Tab A is a file (only 'a' is typed there), tab B a draft never saved as a file (only 'b'); each letter lands at the
# start of the first row. What both files hold is read just before every cut: after the boot each still holds at least
# that, never the other tab's letter, never more than was typed, and every row.
# Usage (after .\publish.ps1 -Test):  .\tools\tests\testpc-tabs-power.ps1 [-Rows 1000] [-Exe <built exe>]
param([int]$Rows = 1000, [string]$Exe)
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\publish\Scriber.exe' }
$Exe = (Resolve-Path $Exe).Path
. "$PSScriptRoot\testpc-input.ps1"
$script:bad = 0
function Fail([string]$What) { Write-Host "FAIL  $What"; $script:bad++ }
# started this way Scriber doesn't get the keyboard by itself: wait until it has loaded, then click its title bar
function Start-Ready([string]$App) {
    Start-TestApp $App
    Invoke-TestPC {
        $until = (Get-Date).AddSeconds(90); $last = -1.0; $quiet = 0
        while ($quiet -lt 3) {
            if ((Get-Date) -gt $until) { throw 'Scriber did not finish loading' }
            Start-Sleep -Seconds 1
            $p = Get-Process Scriber -ErrorAction SilentlyContinue
            if (-not $p) { continue }
            if ($last -ge 0 -and $p.CPU - $last -lt 0.2) { $quiet++ } else { $quiet = 0 }
            $last = $p.CPU
        }
    }
    Click 900 80
    Start-Sleep 1
}
Enter-TestPC 'Scriber tabs power cuts'
try {
    $A = 'C:\Test\p\A.scriber'; $B = 'C:\Test\p\Scriber-Data\Unsaved\Untitled 2026-01-01 000000.scriber'
    $app = Copy-ToTestPC $Exe 'C:\Test\p'
    Invoke-TestPC { param($a, $b, $n)
        bcdedit /set '{current}' recoveryenabled No | Out-Null
        bcdedit /set '{current}' bootstatuspolicy ignoreallfailures | Out-Null
        New-Item -ItemType Directory -Force (Split-Path $b) | Out-Null
        foreach ($f in @(@($a, 'A'), @($b, 'B'))) {
            $r = 1..$n | ForEach-Object { '{"id":"' + $f[1] + $_ + '","level":0,"type":"none","collapsed":false,"runs":[{"text":"row ' + $_ + ' ' + ('lorem ipsum ' * 8) + '"}]}' }
            ('{"title":"' + $f[1] + '","blocks":[' + ($r -join ',') + '],"comments":[]}') | Set-Content -LiteralPath $f[0] -Encoding UTF8
        }
        icacls C:\Test /grant 'Users:(OI)(CI)M' /T /Q | Out-Null
    } @($A, $B, $Rows)
    # the letters in front of each file's first row: "A|B" counts, or what's wrong
    function Letters {
        Invoke-TestPC { param($a, $b)
            $out = foreach ($f in @(@($a, 'a'), @($b, 'b'))) {
                $m = [regex]::Match([IO.File]::ReadAllText($f[0]), '"text":\s*"([ab]*)row 1 ')
                if (-not $m.Success -or ($m.Groups[1].Value -replace $f[1])) { -1 } else { $m.Groups[1].Length }
            }
            $out -join ' '
        } @($A, $B) | ForEach-Object { , [int[]]($_ -split ' ') }
    }
    # whole files: parses, every row, the right title; and half-written leftovers
    function Whole {
        Invoke-TestPC { param($a, $b, $n)
            foreach ($f in @(@($a, 'A'), @($b, 'B'))) {
                $ok = try { $d = Get-Content -LiteralPath $f[0] -Raw -Encoding UTF8 | ConvertFrom-Json; @($d.blocks).Count -eq $n -and $d.title -eq $f[1] } catch { $false }
                "$($f[1]) whole=$ok"
            }
            "leftovers=$(@(Get-ChildItem C:\Test\p -Recurse -Filter *.saving).Count)"
        } @($A, $B, $Rows)
    }
    function Set-Session { Invoke-TestPC { param($a, $b) @{ OpenTabs = "$a|$b"; LastDocument = $a } | ConvertTo-Json | Set-Content C:\Test\p\Scriber-Data\settings.json -Encoding UTF8 } @($A, $B) }
    # waits until the files hold at least these counts, and says how long it took
    function Wait-Saved([int]$wantA, [int]$wantB) {
        $from = Get-Date
        while ($true) {
            $l = Letters
            if ($l[0] -ge $wantA -and $l[1] -ge $wantB) { return [int]((Get-Date) - $from).TotalMilliseconds }
            if (((Get-Date) - $from).TotalSeconds -gt 25) { Fail "typed text not on disk after 25 s: files hold $($l -join '/'), typed $wantA/$wantB"; Show-State; return -1 }
        }
    }
    # why a save is missing: every file with its time, the app's own log, and the screen
    function Show-State {
        Save-TestScreen "$env:TEMP\tabs-power-fail.png"
        Invoke-TestPC { "now $(Get-Date -Format HH:mm:ss)"
            Get-ChildItem C:\Test\p -Recurse -File -Exclude *.exe | ForEach-Object { "$($_.LastWriteTime.ToString('HH:mm:ss.fff')) $($_.Length) $($_.Name)" }
            Get-Content C:\Test\p\Scriber-Data\app.log -Tail 6 -ErrorAction SilentlyContinue } | ForEach-Object { Write-Host "    $_" }
    }
    $vm = Get-TestVM
    foreach ($moment in 'just typed', 'during a tab switch', 'while typing and switching') {
        Set-Session
        Start-Ready $app
        $start = Letters
        $na = $start[0]; $nb = $start[1]
        # a change in each tab, each seen on disk
        Send-TestText 'aaa'; $na += 3; Send-TestKeys 0x11, 0x09; $t1 = Wait-Saved $na $nb
        Start-Sleep -Milliseconds 500
        Send-TestText 'bbb'; $nb += 3; Send-TestKeys 0x11, 0x09; $t2 = Wait-Saved $na $nb
        Write-Host "  ${moment}: both on disk ($na/$nb; seen ${t1} ms and ${t2} ms after the switch)"
        Start-Sleep -Seconds 2
        $floor = Letters
        switch ($moment) {
            'just typed' { Send-TestText 'aaa'; $na += 3 }
            'during a tab switch' { Send-TestText 'aaa'; $na += 3; Send-TestKeys 0x11, 0x09 }
            default {
                Send-TestText 'aaa'; $na += 3; Send-TestKeys 0x11, 0x09; Start-Sleep -Milliseconds 700
                Send-TestText 'bbbbbb'; $nb += 6; Start-Sleep -Seconds 4
                $floor = Letters
                Send-TestText 'bbb'; $nb += 3; Send-TestKeys 0x11, 0x09; Send-TestText 'aaa'; $na += 3
            }
        }
        Stop-VM $vm -TurnOff -Force -WarningAction SilentlyContinue
        Start-VM $vm
        $until = (Get-Date).AddSeconds(150)
        while ($true) {
            try { Invoke-TestPC { [void](Get-Process explorer -ErrorAction Stop) } -ErrorAction Stop; break }
            catch { if ((Get-Date) -gt $until) { Save-TestScreen "$env:TEMP\noboot.png"; throw "no desktop after the cut: $_" }; Start-Sleep 2 }
        }
        Start-Sleep 4
        $now = Letters; $whole = @(Whole)
        $ok = $now[0] -ge $floor[0] -and $now[1] -ge $floor[1] -and $now[0] -le $na -and $now[1] -le $nb -and $whole[0] -eq 'A whole=True' -and $whole[1] -eq 'B whole=True'
        if (-not $ok) { $script:bad++ }
        Write-Host "$(if ($ok) { 'PASS' } else { 'FAIL' })  power cut ${moment}: on disk before $($floor -join '/'), after $($now -join '/'), typed $na/$nb; $($whole -join ', ')"
    }
    Write-Output "TABS POWER: 3 cuts, $script:bad bad"
}
finally { Exit-TestPC }
