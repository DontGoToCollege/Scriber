# Test PC helpers for Scriber: dot-source after borrowing. K (keys), T (text), Click, Drag, Shot, Doc (reads a saved outline), Wait-App.
$S = $env:TEMP   # where screenshots land
Import-Module C:\TestPC\TestPC.psm1
$VK = @{ Enter=0x0D; Tab=0x09; Shift=0x10; Ctrl=0x11; Alt=0x12; Back=0x08; Del=0x2E; Home=0x24; End=0x23; Left=0x25; Up=0x26; Right=0x27; Down=0x28; Esc=0x1B; F1=0x70; F3=0x72; F4=0x73; F8=0x77; F9=0x78; Win=0x5B; "["=0xDB; "]"=0xDD }
function K([string[]]$Combo) {
    foreach ($c in $Combo) {
        Send-TestKeys @($c -split '\+' | ForEach-Object { if ($VK.ContainsKey($_)) { $VK[$_] } else { [int][char]$_.ToUpper() } })
        Start-Sleep -Milliseconds 150
    }
}
function T([string]$Text) { Send-TestText $Text; Start-Sleep -Milliseconds 200 }
# "level:text | level:text" of a saved outline (autosave runs about a second after the last change)
function Doc([string]$File = 'C:\Test\a\t.scriber', [int]$Wait = 2500) {
    Start-Sleep -Milliseconds $Wait
    Invoke-TestPC { param($f)
        if (-not (Test-Path -LiteralPath $f)) { return "(no file $f)" }
        $d = Get-Content -LiteralPath $f -Raw -Encoding UTF8 | ConvertFrom-Json
        (@($d.blocks | ForEach-Object { "$($_.level):" + (@($_.runs | ForEach-Object { $_.text }) -join '') }) -join ' | ') + "   [comments $(@($d.comments).Count)]"
    } $File
}
function Shot([string]$Name) { Save-TestScreen "$S\$Name.png" }
function Click([int]$X, [int]$Y, [switch]$Double) { Invoke-TestClick $X $Y -Double:$Double; Start-Sleep -Milliseconds 300 }
# holds the left button across points (screen is 1920x1080); -Peek saves a picture before releasing
function Drag([int[]]$From, [int[]]$To, [string]$Peek) {
    & (Get-Module TestPC) {
        param($From, $To, $Peek, $Path)
        $m = Get-TestDevice Msvm_SyntheticMouse
        Invoke-TestDevice $m SetAbsolutePosition @{ horizontalPosition = $From[0]; verticalPosition = $From[1] }
        Start-Sleep -Milliseconds 200
        Invoke-TestDevice $m SetButtonState @{ buttonIndex = [uint32]1; isDown = $true }
        try {
            foreach ($i in 1..12) {
                Invoke-TestDevice $m SetAbsolutePosition @{ horizontalPosition = [int]($From[0] + ($To[0] - $From[0]) * $i / 12); verticalPosition = [int]($From[1] + ($To[1] - $From[1]) * $i / 12) }
                Start-Sleep -Milliseconds 40
            }
            Start-Sleep -Milliseconds 500
            if ($Peek) { Save-TestScreen $Path }
        }
        finally { Invoke-TestDevice $m SetButtonState @{ buttonIndex = [uint32]1; isDown = $false } }
    } $From $To $Peek "$S\$Peek.png"
    Start-Sleep -Milliseconds 300
}
# waits until the test copy in this folder has a window
function Wait-App([string]$Folder = 'C:\Test\a') {
    Invoke-TestPC { param($d)
        $until = (Get-Date).AddSeconds(40)
        while ((Get-Date) -lt $until) {
            if (Get-Process Scriber* -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$d\*" -and $_.MainWindowHandle -ne 0 }) { break }
            Start-Sleep -Milliseconds 300
        }
    } $Folder
    Start-Sleep -Seconds 3
}
# Ctrl+wheel: +1 zooms in, -1 out. A notch must be 120; a delta of 1 does nothing.
function Wheel([int]$Notches) {
    & (Get-Module TestPC) {
        param($n)
        $k = Get-TestDevice Msvm_Keyboard; $m = Get-TestDevice Msvm_SyntheticMouse
        Invoke-TestDevice $k PressKey @{ keyCode = [uint32]0x11 }
        try { foreach ($i in 1..[math]::Abs($n)) { Start-Sleep -Milliseconds 300; Invoke-TestDevice $m SetScrollPosition @{ ScrollPositionDelta = [int](120 * [math]::Sign($n)) } } }
        finally { Start-Sleep -Milliseconds 300; Invoke-TestDevice $k ReleaseKey @{ keyCode = [uint32]0x11 } }
    } $Notches
    Start-Sleep -Milliseconds 500
}
