using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using RedAlertDoctor.App.Services;
using RedAlertDoctor.Core.Services;

namespace RedAlertDoctor.App.Views;

public partial class BackupsWindow : Window
{
    private readonly BackupService _backups;
    public bool AnyRestored { get; private set; }

    public BackupsWindow(BackupService backups)
    {
        _backups = backups;
        InitializeComponent();
        ThemeAndLocalizationManager.ApplyWindowFlowDirection(this);
        RefreshList();
    }

    private void RefreshList()
    {
        TransactionsList.ItemsSource = _backups.ListTransactions(includeRestored: false);
    }

    private void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string txId) return;
        try
        {
            _backups.RestoreTransaction(txId);
            AnyRestored = true;
            RefreshList();
            MessageBox.Show("Backup restored cleanly.", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (UnauthorizedAccessException)
        {
            MessageBox.Show("Administrator rights (UAC) are required to restore this HKLM/Program Files entry. Run Red Alert Doctor as Administrator to restore it.",
                "Elevation Required", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Restore failed: {ex.Message}", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnOpenFolderClick(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo(_backups.BackupsRoot) { UseShellExecute = true });
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
