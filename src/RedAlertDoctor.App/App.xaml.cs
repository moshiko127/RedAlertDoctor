using System.IO;
using System.Windows;
using System.Windows.Threading;
using RedAlertDoctor.App.Services;
using RedAlertDoctor.App.Views;
using RedAlertDoctor.Core.Models;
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

        var settings = new DoctorSettingsService().Load();
        AppLanguage? cliLang = ParseCliLanguage(args);
        AppThemeMode? cliTheme = ParseCliTheme(args);
        ThemeAndLocalizationManager.Initialize(settings, cliLang, cliTheme);

        if (args.Length >= 1 && args[0].Equals("--uninstall-wizard", StringComparison.OrdinalIgnoreCase))
        {
            var wizard = new UninstallWizardWindow();
            ThemeAndLocalizationManager.ApplyWindowFlowDirection(wizard);
            bool? confirmed = wizard.ShowDialog();
            Shutdown(confirmed == true ? 0 : 1);
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--quick-launch", StringComparison.OrdinalIgnoreCase))
        {
            int code = RunHeadlessQuickLaunch(args[1]);
            Shutdown(code);
            return;
        }

        if (args.Length >= 2 && args[0].Equals("--smoke-test-tabs", StringComparison.OrdinalIgnoreCase))
        {
            _smokeTestMode = true;
            var smokeMain = new MainWindow(smokeTestOutputDir: args[1], cliLangOverride: cliLang, cliThemeOverride: cliTheme);
            ThemeAndLocalizationManager.ApplyWindowFlowDirection(smokeMain);
            MainWindow = smokeMain;
            smokeMain.Show();
            return;
        }

        var main = new MainWindow();
        ThemeAndLocalizationManager.ApplyWindowFlowDirection(main);
        MainWindow = main;
        main.Closed += (_, _) => Shutdown(0);
        main.Show();
    }

    private static AppLanguage? ParseCliLanguage(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--lang", StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1].Trim().ToLowerInvariant() switch
                {
                    "en" or "english" => AppLanguage.English,
                    "he" or "iw" or "hebrew" => AppLanguage.Hebrew,
                    "ru" or "russian" => AppLanguage.Russian,
                    "auto" => AppLanguage.Auto,
                    _ => null
                };
            }
        }
        return null;
    }

    private static AppThemeMode? ParseCliTheme(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--theme", StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1].Trim().ToLowerInvariant() switch
                {
                    "dark" => AppThemeMode.Dark,
                    "light" => AppThemeMode.Light,
                    "system" or "auto" => AppThemeMode.System,
                    _ => null
                };
            }
        }
        return null;
    }

    private static int RunHeadlessQuickLaunch(string networkArg)
    {
        TargetNetwork target = networkArg.Trim().ToLowerInvariant() switch
        {
            "cco" or "cnconline" or "cnc-online" => TargetNetwork.CncOnline,
            "bn" or "battlenet" or "ra3bn" => TargetNetwork.Ra3BattleNet,
            "offline" or "campaign" => TargetNetwork.OfflineGeneral,
            _ => TargetNetwork.CncOnline
        };

        var settingsSvc = new DoctorSettingsService();
        var settings = settingsSvc.Load();
        var discovery = new InstallationDiscoveryService();
        var installs = discovery.DiscoverAll(settings);
        var install = installs.FirstOrDefault(i => i.RootPath.Equals(settings.SelectedInstallPath, StringComparison.OrdinalIgnoreCase))
            ?? installs.FirstOrDefault();

        if (install is null)
        {
            MessageBox.Show(
                "Red Alert Doctor could not find your Red Alert 3 installation.\nOpen Red Alert Doctor once and select your game folder.",
                "Red Alert Doctor — Quick Launch",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return 2;
        }

        var backups = new BackupService();
        var switchSvc = new SwitchAndPlayService();
        var opts = new SwitchOptions
        {
            SyncGraphicsFromCurrent = settings.SyncGraphicsOnSwitch,
            InheritCampaignProgress = settings.InheritCampaignOnCreate
        };

        var prep = switchSvc.Prepare(install, target, opts, settings, backups);
        if (!prep.Success && prep.RequiredElevation)
        {
            var plan = new ElevatedRepairPlan
            {
                BackupsRoot = backups.BackupsRoot,
                Steps =
                [
                    new ElevatedRepairStep
                    {
                        FixId = target == TargetNetwork.CncOnline ? "enable_dsound" : "disable_dsound",
                        TargetPath = Path.Combine(install.RootPath, "Data")
                    }
                ]
            };
            if (RepairExecutor.RunElevatedPlan(Environment.ProcessPath!, plan))
            {
                prep = switchSvc.Prepare(install, target, opts, settings, backups);
            }
        }

        settingsSvc.Save(settings);

        if (!prep.Success)
        {
            MessageBox.Show(prep.Summary, "Red Alert Doctor — Quick Launch", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 3;
        }

        var launch = switchSvc.Launch(install, target, settings);
        if (!launch.Success)
        {
            MessageBox.Show(launch.Message, "Red Alert Doctor — Quick Launch", MessageBoxButton.OK, MessageBoxImage.Warning);
            return 4;
        }

        return 0;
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
