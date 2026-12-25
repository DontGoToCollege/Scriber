# Kills Scriber's own saving code in the middle of its work, over and over: nothing may be lost or half written.
# A helper process runs the real window code (draft autosave, Save as with its backup, draft removal, settings) and
# kills itself at a chosen spot. Uses the Debug build (build it first). Works in a new temp folder and removes it.
# Usage:  .\tools\tests\kill-save.ps1 [-Kills 120]
param([int]$Kills = 120)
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
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Scriber;

class Program
{
    const int Rows = 100; // of 20,000 characters: about 2 MB a file, long enough to be caught writing

    [STAThread]
    static int Main(string[] args)
    {
        var work = args[1];
        var data = PortablePaths.DataDir; // beside this helper, never a real Scriber's
        if (!data.StartsWith(work, StringComparison.OrdinalIgnoreCase)) return 9;
        var target = Path.Combine(work, "outline.scriber");
        var journal = Path.Combine(work, "journal.txt");
        var backups = Path.Combine(data, "smoke-files", "backups");
        return args[0] == "check" ? Check(work, data, target, journal) : Save(args[2], data, target, journal, backups);
    }

    static Doc Make(string tag) => new()
    {
        Title = tag,
        Blocks = Enumerable.Range(0, Rows).Select(_ => new Block { Runs = { new TextRun { Text = tag + " " + new string('x', 20000) } } }).ToList(),
    };

    static int Save(string where, string data, string target, string journal, string backups)
    {
        new Application();
        var w = new MainWindow(true, null, new Instances("Scriber-kill-" + Environment.ProcessId));
        Settings.ReadOnly = false; // this helper's own settings.json is part of the test
        var run = Guid.NewGuid().ToString("N")[..6];
        for (int i = 0; ; i++)
        {
            var tag = run + "-" + i;
            w.LoadDocument(Make(tag), null, null);
            w.Touch();
            if (!w._files.AutoSave()) return 2;    // the draft
            File.AppendAllText(journal, tag + "\n"); // from here on this text must never be lost
            if (!w._files.SaveTo(target)) return 3;
            if (i == 1) new Thread(() => Kill(where, data, target, backups)) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
        }
    }

    static void Kill(string where, string data, string target, string backups)
    {
        var random = new Random();
        Thread.Sleep(random.Next(0, 500));
        bool Writing(string folder) => Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.saving").Any();
        var outline = target + ".saving";
        switch (where)
        {
            case "outline": while (!File.Exists(outline)) { } break;
            case "draft": while (!Writing(Path.Combine(data, "Unsaved"))) { } break;
            case "backup": while (!Writing(backups)) { } break;
            case "settings": while (!File.Exists(PortablePaths.SettingsFile + ".saving")) { } break;
            case "saveas": // Save as has just written; the draft is still to be dealt with
                while (!File.Exists(outline)) { }
                while (File.Exists(outline)) { }
                break;
        }
        var most = where == "saveas" ? 30.0 : where == "settings" ? 0.5 : 3.0; // milliseconds
        for (var wait = Stopwatch.StartNew(); wait.Elapsed.TotalMilliseconds < random.NextDouble() * most;) { }
        Process.GetCurrentProcess().Kill();
    }

    static int Check(string work, string data, string target, string journal)
    {
        var found = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(work, "*.scriber", SearchOption.AllDirectories))
        {
            var d = DocFile.Load(file); // throws on a half-written file
            if (d.Blocks.Count != Rows || !d.Blocks.All(b => b.Text.StartsWith(d.Title + " "))) return Fail("not whole: " + file);
            found.Add(d.Title);
        }
        var text = File.ReadAllText(journal);
        var tags = text[..(text.LastIndexOf('\n') + 1)].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        // the newest is in the draft or the outline; the one before it was saved, then replaced, so it has a backup
        foreach (var tag in tags.TakeLast(2))
            if (!found.Contains(tag)) return Fail("lost: " + tag);
        if (!File.Exists(target)) return Fail("the outline is gone");
        using (JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "settings.json")))) { }
        var drafts = Path.Combine(data, "Unsaved");
        if (DocFile.Load(target).Title == tags[^1] && Directory.EnumerateFiles(drafts, "*.scriber").Any()) Console.WriteLine("between");
        return 0;
    }

    static int Fail(string why)
    {
        Console.Error.WriteLine(why);
        return 1;
    }
}
'@ | Set-Content (Join-Path $work "Program.cs") -Encoding utf8

    $dotnet = "C:\Program Files\dotnet\dotnet.exe"
    & $dotnet build (Join-Path $work "Killer.csproj") -o (Join-Path $work "bin") --nologo -v q | Select-String "error" | Select-Object -First 5
    $exe = Join-Path $work "bin\Killer.exe"
    $data = Join-Path $work "bin\Scriber-Data"
    $places = "outline", "draft", "backup", "settings", "saveas", "random"
    $midSave = @{}
    $between = 0
    for ($i = 1; $i -le $Kills; $i++) {
        $where = $places[($i - 1) % $places.Count]
        # each run starts with no drafts or backups, so the check reads only its own
        Remove-Item "$work\journal.txt", "$data\Unsaved", "$data\smoke-files" -Recurse -Force -ErrorAction SilentlyContinue
        Get-ChildItem $work -Recurse -Filter *.saving | Remove-Item -Force
        $p = Start-Process $exe "save", "`"$work`"", $where -PassThru -WindowStyle Hidden -RedirectStandardError "$work\error.txt"
        $null = $p.Handle # or ExitCode stays empty
        if (-not $p.WaitForExit(60000)) { $p.Kill(); throw "FAIL: run $i ($where) never reached its spot" }
        if ($p.ExitCode -ne -1) { Get-Content "$work\error.txt" -TotalCount 15; throw "FAIL: the writer stopped by itself ($where, code $($p.ExitCode))" }
        if (Get-ChildItem $work -Recurse -Filter *.saving) { $midSave[$where]++ }
        $said = & $exe check $work
        if ($LASTEXITCODE -ne 0) { throw "FAIL: kill $i ($where) lost or damaged something" }
        if ($said -contains "between") { $between++ }
    }
    $mid = ($midSave.Values | Measure-Object -Sum).Sum
    $each = ($places | ForEach-Object { "$_ $([int]$midSave[$_])" }) -join ", "
    Write-Host "PASS: $Kills kills, $mid in the middle of writing ($each), $between between Save as and the draft's removal; nothing lost, every file whole"
}
finally {
    Start-Sleep -Milliseconds 200
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
