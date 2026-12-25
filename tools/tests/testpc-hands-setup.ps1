# Inside a borrow (testpc-hands.ps1 dot-sources it): puts the build, as Scriber.exe, and throwaway outlines in
# C:\Test\a and starts it without --test.
param([string]$Exe)
if (-not $Exe) { $Exe = Join-Path $PSScriptRoot '..\..\publish\Scriber.exe' }
. "$PSScriptRoot\testpc-input.ps1"; . "$PSScriptRoot\testpc-ui.ps1"
$copied = Copy-ToTestPC (Resolve-Path $Exe).Path 'C:\Test\a'
$app = 'C:\Test\a\Scriber.exe'
if ($copied -ne $app) { Invoke-TestPC { param($f) Move-Item -LiteralPath $f C:\Test\a\Scriber.exe -Force } $copied }
Invoke-TestPC {
    $now = (Get-Date).ToUniversalTime().ToString('o')
    function Row($id, $level, $text) { [ordered]@{ id = $id; level = $level; type = 'none'; collapsed = $false; runs = @(@{ text = $text }) } }
    function Note($id, $row, $text) { [ordered]@{ id = $id; blockId = $row; author = 'Pat'; text = $text; createdAt = $now; modifiedAt = $now; resolved = $false; replies = @(); history = @() } }
    function Save($file, $title, $rows, $notes) {
        [ordered]@{ title = $title; blocks = @($rows); comments = @($notes) } | ConvertTo-Json -Depth 8 | Set-Content "C:\Test\a\$file" -Encoding UTF8
    }
    Save 't.scriber' 'Plan' @((Row b1 0 'Alpha project plan'), (Row b2 1 'Budget the first quarter'), (Row b3 1 'Hire two reviewers'), (Row b4 0 'Beta launch notes'), (Row b5 1 'Press list')) @((Note c1 b2 'Check the number'), (Note c2 b4 'Check date'))
    Save 'u.scriber' 'Second' @((Row u1 0 'Second outline')) @()
    Save 'm.scriber' 'Other' @((Row z1 0 'Nothing in common'), (Row z2 0 'Another stranger')) @()
    New-Item -ItemType Directory -Force C:\Test\a\Scriber-Data | Out-Null
    [ordered]@{ ReviewerName = 'Tester'; OpenTabs = 'C:\Test\a\t.scriber'; LastDocument = 'C:\Test\a\t.scriber' } | ConvertTo-Json | Set-Content C:\Test\a\Scriber-Data\settings.json -Encoding UTF8
    icacls C:\Test /grant 'Users:(OI)(CI)M' /T /Q | Out-Null
}
Start-UI
Start-TestApp $app
# started this way it needs a click on the title bar to get the keyboard
Wait-App; Start-Sleep 3; Click 900 80; Front
