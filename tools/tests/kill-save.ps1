# Kills a process in the middle of saving an outline, over and over: the file must always open, whole.
# Uses the app's own DocFile.Save from the Debug build (build it first). Works in a new temp folder and removes it.
# Usage:  .\tools\tests\kill-save.ps1 [-Kills 40]
param([int]$Kills = 40)
$ErrorActionPreference = "Stop"
$dll = Join-Path $PSScriptRoot "..\..\src\Scriber\bin\Debug\net8.0-windows\win-x64\Scriber.dll" | Resolve-Path
$work = Join-Path ([IO.Path]::GetTempPath()) ("scriber-kill-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory $work | Out-Null
try {
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework><UseWPF>true</UseWPF>
    <ImplicitUsings>enable</ImplicitUsings><RuntimeIdentifier>win-x64</RuntimeIdentifier><SelfContained>false</SelfContained></PropertyGroup>
  <ItemGroup><Reference Include="Scriber"><HintPath>$dll</HintPath></Reference></ItemGroup>
</Project>
"@ | Set-Content (Join-Path $work "Killer.csproj") -Encoding utf8
    @'
using System.IO;
using Scriber;
var file = args[1];
if (args[0] == "check")
{
    var d = DocFile.Load(file);
    return d.Blocks.Count == 20000 && d.Blocks.All(b => b.Text.StartsWith(d.Title + " ")) ? 0 : 1;
}
Doc Make(string tag) => new() { Title = tag, Blocks = Enumerable.Range(0, 20000).Select(i => new Block { Runs = { new TextRun { Text = tag + " row " + i } } }).ToList() };
var a = Make("A");
var b = Make("B");
DocFile.Save(a, file);
File.WriteAllText(file + ".ready", "");
for (int i = 0; ; i++) DocFile.Save(i % 2 == 0 ? b : a, file);
'@ | Set-Content (Join-Path $work "Program.cs") -Encoding utf8

    $dotnet = "C:\Program Files\dotnet\dotnet.exe"
    & $dotnet build (Join-Path $work "Killer.csproj") -o (Join-Path $work "bin") --nologo -v q | Select-String "error" | Select-Object -First 5
    $exe = Join-Path $work "bin\Killer.exe"
    $file = Join-Path $work "outline.scriber"
    $midSave = 0
    for ($i = 1; $i -le $Kills; $i++) {
        Remove-Item "$file.ready", "$file.saving" -ErrorAction SilentlyContinue
        $p = Start-Process $exe "save", "`"$file`"" -PassThru -WindowStyle Hidden
        while (-not (Test-Path "$file.ready")) {
            if ($p.HasExited) { throw "the writer stopped by itself" }
            Start-Sleep -Milliseconds 20
        }
        Start-Sleep -Milliseconds (Get-Random -Minimum 20 -Maximum 600)
        $p.Kill()
        $p.WaitForExit()
        if (Test-Path "$file.saving") { $midSave++ }
        & $exe check $file
        if ($LASTEXITCODE -ne 0) { throw "FAIL: kill $i left a damaged outline" }
    }
    Write-Host "PASS: $Kills kills, $midSave of them in the middle of writing; the outline was whole every time"
}
finally {
    Start-Sleep -Milliseconds 200
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
