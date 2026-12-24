using System.Windows;

namespace RedAlertDoctor.App.Views;

public partial class CdKeyDialog : Window
{
    public string EnteredKey { get; private set; } = string.Empty;

    public CdKeyDialog()
    {
        InitializeComponent();
        Loaded += (_, _) => KeyBox.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var cleaned = new string(KeyBox.Text.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (cleaned.Length < 16)
        {
            MessageBox.Show("Please enter a valid 20-character serial key.", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        EnteredKey = cleaned;
        DialogResult = true;
    }
}
