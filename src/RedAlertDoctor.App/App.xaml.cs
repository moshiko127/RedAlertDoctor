using System.Windows;
using RedAlertDoctor.App.Views;
using RedAlertDoctor.Core.Services;

namespace RedAlertDoctor.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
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

        var main = new MainWindow();
        MainWindow = main;
        main.Closed += (_, _) => Shutdown(0);
        main.Show();
    }
}
