using System.IO;
using System.Windows;

namespace Scriber;

/// <summary>Start-up: opens the window (or runs the self-check) and catches what nothing else did.</summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var smoke = e.Args.Contains("--smoke", StringComparer.OrdinalIgnoreCase);
        // a test copy: works as usual, but opens without taking focus, only knows test copies from its own folder and
        // never writes the registry
        var test = !smoke && e.Args.Contains("--test", StringComparer.OrdinalIgnoreCase);
        FileType.Locked = test;
        DispatcherUnhandledException += (_, args) =>
        {
            PortablePaths.Log("unhandled: " + args.Exception);
            args.Handled = true;
            if (smoke)
            {
                File.WriteAllText(Path.Combine(PortablePaths.DataDir, "smoke.txt"), "FAIL unhandled: " + args.Exception);
                Shutdown(1);
                return;
            }
            MessageBox.Show(args.Exception.Message, AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
        };
        // a file passed on the command line (Open with, or dropped on the exe) opens at start
        var file = e.Args.FirstOrDefault(a => !a.StartsWith("--") && File.Exists(a));
        if (file != null) file = Path.GetFullPath(file);
        // the self-check's names are its own, so it never meets a running Scriber
        var instances = smoke
            ? new Instances($"{AppInfo.Name}-smoke-{Environment.ProcessId}")
            : new Instances(Instances.PrefixFor(AppInfo.Name, test, PortablePaths.ExeDir)) { Quiet = test };
        if (!smoke)
        {
            // one window: a file goes to the tab that already has it, or else to a new tab in the window used last (its
            // own window only when that one can't take it); a second start with no file shows the window that is open
            if (file != null && (instances.ShowOther(file) || instances.HandOver(file)
                    || !instances.Claim(file) && instances.ShowOther(file)) // taken meanwhile
                || !instances.Join(newWindow: file != null))
            {
                Shutdown();
                return;
            }
        }
        var window = new MainWindow(smoke, file, instances) { ShowActivated = !test };
        if (smoke)
        {
            new SelfTest(window).RunSmoke();
            Shutdown();
            return;
        }
        window.Show();
        if (test) return;
        // the exe was moved since the owner chose to open .scriber files with it
        try
        {
            using var classes = FileType.UserClasses();
            if (FileType.Repair(classes, Environment.ProcessPath!)) FileType.TellExplorer();
        }
        catch (Exception ex)
        {
            PortablePaths.Log("file type not repaired: " + ex.Message);
        }
    }
}
