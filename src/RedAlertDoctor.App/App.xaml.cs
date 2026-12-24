using System.IO;
using System.Windows;
using System.Windows.Threading;
using RedAlertDoctor.App.Views;
using RedAlertDoctor.Core.Services;

namespace RedAlertDoctor.App;

public partial class App : Application
{
    private bool _smokeTestMode;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;

        base.OnStartup(e);

        var args = e.Args;
        if (args.Length >= 2 && args[0].Equals("--apply-plan", StringComparison.OrdinalIgnoreCase))
        {
            var executor = new RepairExecutor();
            int exitCode = executor.ExecutePlanFile(args[1]);
            Shutdown(exitCode);
            return;
        }

        if (args.Length >= 1 && args[0].Equals("--uninstall-wizard", StringComparison.OrdinalIgnoreCase))
        {
            var wizard = new UninstallWizardWindow();
            bool? confirmed = wizard.ShowDialog();
            Shutdown(confirmed == true ? 0 : 1);
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--smoke-test-tabs", StringComparison.OrdinalIgnoreCase))
        {
            _smokeTestMode = true;
            var smokeMain = new MainWindow(smokeTestOutputDir: args[1]);
            MainWindow = smokeMain;
            smokeMain.Show();
            return;
        }

        var main = new MainWindow();
        MainWindow = main;
        main.Closed += (_, _) => Shutdown(0);
        main.Show();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var logPath = WriteCrashLog("DispatcherUnhandledException", e.Exception);
        if (_smokeTestMode)
        {
            e.Handled = true;
            Shutdown(99);
            return;
        }

        MessageBox.Show(
            $"Red Alert Doctor encountered an unexpected error:\n\n{e.Exception.Message}\n\nCrash log saved to:\n{logPath}",
            "Red Alert Doctor — Unexpected Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            WriteCrashLog("AppDomainUnhandledException", ex);
    }

    private static string WriteCrashLog(string source, Exception ex)
    {
        var logDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RedAlertDoctor", "Logs");
        var logPath = Path.Combine(logDir, "crash.log");
        try
        {
            Directory.CreateDirectory(logDir);
            File.AppendAllText(logPath,
                $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {source}\r\n{ex}\r\n{new string('-', 72)}\r\n");
        }
        catch { }
        return logPath;
    }
}
