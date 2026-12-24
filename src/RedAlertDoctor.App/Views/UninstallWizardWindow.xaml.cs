using System.Windows;
using RedAlertDoctor.Core.Services;

namespace RedAlertDoctor.App.Views;

public partial class UninstallWizardWindow : Window
{
    private readonly UninstallCleanupService _cleanupSvc = new();

    public UninstallWizardWindow()
    {
        InitializeComponent();
        LoadInventorySummary();
    }

    private void LoadInventorySummary()
    {
        var inv = _cleanupSvc.Inspect();
        TxtMirrorTitle.Text = inv.HasMirror
            ? "Remove Zero-Conflict NTFS Mirror & restore RA3 Battle.net GamePath (Active)"
            : "Remove Zero-Conflict NTFS Mirror & restore RA3 Battle.net GamePath (Not active)";
        TxtNetworkTitle.Text = $"Restore Data\\dsound.dll, winmm.dll & Data\\gp.info ({inv.NetworkFileTransactions} change(s) recorded)";
        TxtProfilesTitle.Text = $"Also revert created profiles & campaign unlocks ({inv.ProfileAndCampaignTransactions} change(s) recorded)";
        TxtStabilityTitle.Text = $"Also revert stability fixes: 4GB/LAA, High-DPI, SkuDef, Registry ({inv.StabilityFixTransactions} change(s) recorded)";
    }

    private void OnRevertEverythingPreset(object sender, RoutedEventArgs e)
    {
        ChkMirror.IsChecked = true;
        ChkNetworkFiles.IsChecked = true;
        ChkProfiles.IsChecked = true;
        ChkStability.IsChecked = true;
        ChkAppData.IsChecked = true;
    }

    private void OnResetDefaults(object sender, RoutedEventArgs e)
    {
        ChkMirror.IsChecked = true;
        ChkNetworkFiles.IsChecked = true;
        ChkProfiles.IsChecked = false;
        ChkStability.IsChecked = false;
        ChkAppData.IsChecked = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnContinue(object sender, RoutedEventArgs e)
    {
        var selection = new UninstallSelection
        {
            RemoveZeroConflictMirror = ChkMirror.IsChecked == true,
            RestoreNetworkFiles = ChkNetworkFiles.IsChecked == true,
            RevertProfilesAndCampaign = ChkProfiles.IsChecked == true,
            RevertStabilityFixes = ChkStability.IsChecked == true,
            DeleteDoctorAppData = ChkAppData.IsChecked == true
        };

        var summary = _cleanupSvc.Execute(selection);
        if (summary.Warnings.Count > 0)
        {
            MessageBox.Show(
                "Cleanup completed with minor warnings:\n\n" + string.Join("\n", summary.Warnings),
                "Red Alert Doctor Uninstall",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        DialogResult = true;
    }
}
