# File-safety helpers for the test PC: power cut during saves, full drive, file checks. Dot-source after testpc-input.ps1.
# Full drive: in the test PC, make a small VHDX with diskpart (maximum=300 type=expandable, NTFS, letter S), then Full / Free.

# a saved outline of $Rows rows, inside the test PC
function New-Outline([string]$File, [int]$Rows) {
    Invoke-TestPC { param($f, $n)
        $r = 1..$n | ForEach-Object { '{"id":"b' + $_ + '","level":0,"type":"none","collapsed":false,"runs":[{"text":"row ' + $_ + ' ' + ('lorem ipsum ' * 8) + '"}]}' }
        ('{"title":"T","blocks":[' + ($r -join ',') + '],"comments":[]}') | Set-Content -LiteralPath $f -Encoding UTF8
    } $File, $Rows
}
# length, write time, hash and first row of a file, plus leftover .saving files beside it
function Info([string]$File) {
    Invoke-TestPC { param($f)
        $i = Get-Item -LiteralPath $f
        $h = try { (Get-FileHash -LiteralPath $f -ErrorAction Stop).Hash.Substring(0, 12) } catch { 'locked' }
        $first = try { $d = Get-Content -LiteralPath $f -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json; "$($d.blocks.Count) rows, first '$(($d.blocks[0].runs.text -join '') -replace ' lorem.*$')'" } catch { 'unreadable' }
        "len=$($i.Length) at=$($i.LastWriteTime.ToString('HH:mm:ss.fff')) hash=$h $first; .saving beside: $(@(Get-ChildItem (Split-Path $f) -Filter *.saving).Count)"
    } $File
}
function Full([string]$Drive = 'S') {
    Invoke-TestPC { param($d)
        $n = 0
        foreach ($cap in 1GB, 1MB, 64KB, 4KB) {
            while (($free = (Get-Volume -DriveLetter $d).SizeRemaining) -ge 4KB -and $n -lt 400) {
                fsutil file createnew "${d}:\fill$n.bin" ([math]::Min($free, $cap)) | Out-Null
                $n++
                if ($LASTEXITCODE -ne 0) { break }
            }
        }
        "free on ${d}: $((Get-Volume -DriveLetter $d).SizeRemaining) bytes"
    } $Drive
}
function Free([string]$Drive = 'S') { Invoke-TestPC { param($d) Remove-Item "${d}:\fill*.bin" -Force; "freed" } $Drive }
# saves over and over (Ctrl+S) while the power goes off after $After seconds, then boots the test PC again
function Cut-Power([int]$After) {
    $vm = Get-TestVM
    $job = Start-Job { param($v, $s) Start-Sleep $s; Stop-VM $v -TurnOff -Force -WarningAction SilentlyContinue; "power off at $(Get-Date -f HH:mm:ss.fff)" } -ArgumentList $vm, $After
    $n = 0
    try { while ($job.State -ne 'Completed' -and $n -lt 600) { Send-TestText 'x'; Send-TestKeys 0x11, 0x53; $n++ } } catch { }  # key errors as it dies are expected
    Receive-Job $job -Wait
    "saves asked before the cut: $n; VM $((Get-VM $vm).State)"
    Start-VM $vm
    $until = (Get-Date).AddSeconds(150)
    while ($true) {
        try { Invoke-TestPC { [void](Get-Process explorer -ErrorAction Stop) } -ErrorAction Stop; break }
        catch { if ((Get-Date) -gt $until) { throw "no desktop after the cut: $_" }; Start-Sleep 2 }
    }
    Start-Sleep 8
    "desktop back"
}
# every file Scriber keeps: does it read back?
function Check-Files([string]$Folder, [string]$File) {
    Invoke-TestPC { param($d, $f)
        foreach ($i in @(Get-Item -LiteralPath $f) + @(Get-ChildItem "$d\Scriber-Data" -Recurse -File | Where-Object { $_.Extension -in '.scriber', '.saving' -or $_.Name -eq 'settings.json' })) {
            $what = try { $j = Get-Content -LiteralPath $i.FullName -Raw -Encoding UTF8 | ConvertFrom-Json; if ($i.Extension -eq '.json') { 'reads' } elseif ($j.blocks) { "reads, $($j.blocks.Count) rows, $(([regex]::Match(($j.blocks[0].runs.text -join ''), '^x*').Length)) x" } else { 'EMPTY OR NOT AN OUTLINE' } } catch { 'DOES NOT READ' }
            "  $($i.Name)  $($i.Length) bytes: $what"
        }
    } $Folder, $File
}
