using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using RedAlertDoctor.App.Services;
using RedAlertDoctor.App.Views;
using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;

namespace RedAlertDoctor.App;

public sealed record LanguageOptionItem(AppLanguage Language, string DisplayName, ImageSource? FlagImage);

public sealed record ThemeOptionItem(AppThemeMode Mode, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed class IssueDisplayItem
{
    private readonly LocalizedIssueText _loc;

    public DiagnosticIssue Source { get; }

    public IssueDisplayItem(DiagnosticIssue source)
    {
        Source = source;
        _loc = DiagnosticLocalizer.LocalizeIssue(source, ThemeAndLocalizationManager.ActiveLanguage);
    }

    public string Category => _loc.Category;
    public string Title => _loc.Title;
    public string Finding => _loc.Finding;
    public string Explanation => _loc.Explanation;
    public string? PrimaryFixLabel => Source.RequiresElevation && _loc.PrimaryFixLabel is not null
        ? "🛡 " + _loc.PrimaryFixLabel
        : _loc.PrimaryFixLabel;
    public string? SecondaryFixLabel => _loc.SecondaryFixLabel;
    public Visibility HasPrimaryFix => string.IsNullOrWhiteSpace(Source.PrimaryFixId) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility HasSecondaryFix => string.IsNullOrWhiteSpace(Source.SecondaryFixId) ? Visibility.Collapsed : Visibility.Visible;

    public string SeverityLabel => Source.Severity switch
    {
        DiagnosticSeverity.Critical => ThemeAndLocalizationManager.Loc("SevCritical"),
        DiagnosticSeverity.Warning => ThemeAndLocalizationManager.Loc("SevWarning"),
        DiagnosticSeverity.Healthy => ThemeAndLocalizationManager.Loc("SevHealthy"),
        _ => ThemeAndLocalizationManager.Loc("SevInfo")
    };

    public Brush SeverityBrush => ResolveBrush(Source.Severity switch
    {
        DiagnosticSeverity.Critical => "CriticalBrush",
        DiagnosticSeverity.Warning => "WarningBrush",
        DiagnosticSeverity.Healthy => "HealthyBrush",
        _ => "InfoBrush"
    });

    public Brush SeverityBgBrush => ResolveBrush(Source.Severity switch
    {
        DiagnosticSeverity.Critical => "BgSeverityCriticalBrush",
        DiagnosticSeverity.Warning => "BgSeverityWarningBrush",
        DiagnosticSeverity.Healthy => "BgSeverityHealthyBrush",
        _ => "BgSeverityInfoBrush"
    });

    private static Brush ResolveBrush(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
}

public sealed class ProfileDisplayItem
{
    public required ProfileInfo Source { get; init; }
    public string Name => Source.Name;
    public string NetworkTag => DiagnosticLocalizer.LocalizeNetworkTag(Source.NetworkTag, ThemeAndLocalizationManager.ActiveLanguage);
    public string Resolution => DiagnosticLocalizer.LocalizeResolution(Source.Resolution, ThemeAndLocalizationManager.ActiveLanguage);
    public string CampaignSummary => DiagnosticLocalizer.LocalizeCampaignSummary(Source.Campaign, ThemeAndLocalizationManager.ActiveLanguage);
    public Visibility ActiveBadgeVisibility => Source.IsActive ? Visibility.Visible : Visibility.Collapsed;
}

public partial class MainWindow : Window
{
    private readonly DoctorSettingsService _settingsSvc = new();
    private readonly BackupService _backups = new();
    private readonly InstallationDiscoveryService _discovery = new();
    private readonly ProfileService _profileSvc = new();
    private readonly CampaignUnlockService _campaignSvc = new();
    private readonly MirrorService _mirrorSvc = new();
    private readonly DiagnosticsEngine _diagnostics = new();
    private readonly RepairExecutor _repairExec = new();
    private readonly SwitchAndPlayService _switchSvc = new();
    private readonly ShortcutService _shortcutSvc = new();

    private DoctorSettings _settings = new();
    private List<GameInstallation> _installs = [];
    private GameInstallation? _selectedInstall;
    private TargetNetwork _switchTarget = TargetNetwork.CncOnline;
    private TargetNetwork _diagTarget = TargetNetwork.CncOnline;
    private DiagnosticReport? _lastReport;
    private readonly string? _smokeTestOutputDir;
    private readonly AppLanguage? _cliLangOverride;
    private readonly AppThemeMode? _cliThemeOverride;
    private bool _suppressChromeEvents;

    public MainWindow(string? smokeTestOutputDir = null, AppLanguage? cliLangOverride = null, AppThemeMode? cliThemeOverride = null)
    {
        _smokeTestOutputDir = smokeTestOutputDir;
        _cliLangOverride = cliLangOverride;
        _cliThemeOverride = cliThemeOverride;
        InitializeComponent();
        ThemeAndLocalizationManager.ThemeOrLanguageChanged += OnThemeOrLanguageChanged;
        Closed += (_, _) => ThemeAndLocalizationManager.ThemeOrLanguageChanged -= OnThemeOrLanguageChanged;
        Loaded += async (_, _) =>
        {
            InitializeState();
            if (!string.IsNullOrWhiteSpace(_smokeTestOutputDir))
            {
                await RunReadOnlySmokeTestAsync(_smokeTestOutputDir);
            }
        };
    }

    private void OnThemeOrLanguageChanged()
    {
        if (!IsLoaded) return;
        PopulateThemeCombo();
        UpdateSwitchNetworkCards();
        UpdateMirrorCard();
        UpdateShortcutsCard();
        RefreshProfiles();
        RunCheckup();
        var selected = GetSelectedProfile();
        if (selected is not null)
        {
            TxtCampaignUnlockNote.Text = ThemeAndLocalizationManager.LocFmt(
                "CampaignSelectedNoteFmt",
                selected.Name,
                DiagnosticLocalizer.LocalizeCampaignSummary(selected.Campaign, ThemeAndLocalizationManager.ActiveLanguage));
        }
    }

    private void PopulateLanguageAndThemeCombos()
    {
        _suppressChromeEvents = true;
        try
        {
            var langItems = new List<LanguageOptionItem>
            {
                new(AppLanguage.English, "English", TryFindResource("FlagUS") as ImageSource),
                new(AppLanguage.Hebrew, "עברית", TryFindResource("FlagIL") as ImageSource),
                new(AppLanguage.Russian, "Русский", TryFindResource("FlagRU") as ImageSource)
            };
            LangCombo.ItemsSource = langItems;
            var activeLang = _cliLangOverride.HasValue
                ? LocalizationResolver.ResolveLanguage(_cliLangOverride.Value)
                : ThemeAndLocalizationManager.ActiveLanguage;
            LangCombo.SelectedItem = langItems.FirstOrDefault(i => i.Language == activeLang) ?? langItems[0];
        }
        finally
        {
            _suppressChromeEvents = false;
        }

        PopulateThemeCombo();
    }

    private void PopulateThemeCombo()
    {
        _suppressChromeEvents = true;
        try
        {
            var activeMode = _cliThemeOverride ?? _settings.Theme;
            var themeItems = new List<ThemeOptionItem>
            {
                new(AppThemeMode.System, ThemeAndLocalizationManager.Loc("ThemeSystem")),
                new(AppThemeMode.Dark, ThemeAndLocalizationManager.Loc("ThemeDark")),
                new(AppThemeMode.Light, ThemeAndLocalizationManager.Loc("ThemeLight"))
            };
            ThemeCombo.ItemsSource = themeItems;
            ThemeCombo.SelectedItem = themeItems.FirstOrDefault(t => t.Mode == activeMode) ?? themeItems[0];
        }
        finally
        {
            _suppressChromeEvents = false;
        }
    }

    private void OnLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressChromeEvents || LangCombo.SelectedItem is not LanguageOptionItem item) return;
        _settings.Language = item.Language;
        _settingsSvc.Save(_settings);
        ThemeAndLocalizationManager.ApplyLanguage(item.Language);
        SetStatus(ThemeAndLocalizationManager.Loc("StatusReady"));
    }

    private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressChromeEvents || ThemeCombo.SelectedItem is not ThemeOptionItem item) return;
        _settings.Theme = item.Mode;
        _settingsSvc.Save(_settings);
        ThemeAndLocalizationManager.ApplyTheme(item.Mode);
    }

    private async Task RunReadOnlySmokeTestAsync(string outputDir)
    {
        try
        {
            Directory.CreateDirectory(outputDir);
            for (int tabIdx = 0; tabIdx < MainTabs.Items.Count; tabIdx++)
            {
                MainTabs.SelectedIndex = tabIdx;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
                await Task.Delay(250);
                CaptureVisualToPng(this, Path.Combine(outputDir, $"tab_{tabIdx}.png"));
            }

            // Also smoke-render BackupsWindow (the other window with <Run> bindings!)
            var backupsWin = new BackupsWindow(_backups) { Owner = this, ShowInTaskbar = false };
            backupsWin.Show();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Task.Delay(250);
            CaptureVisualToPng(backupsWin, Path.Combine(outputDir, "backups_window.png"));
            backupsWin.Close();

            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outputDir, "smoke_error.txt"), ex.ToString());
            Application.Current.Shutdown(98);
        }
    }

    private static void CaptureVisualToPng(Window win, string pngPath)
    {
        win.UpdateLayout();
        int width = Math.Max(1, (int)Math.Ceiling(win.ActualWidth));
        int height = Math.Max(1, (int)Math.Ceiling(win.ActualHeight));
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(win);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(pngPath);
        encoder.Save(fs);
    }

    private void InitializeState()
    {
        _settings = _settingsSvc.Load();
        _switchTarget = _settings.LastTargetNetwork;
        _diagTarget = _settings.LastTargetNetwork;
        ChkSyncGraphics.IsChecked = _settings.SyncGraphicsOnSwitch;
        ChkInheritCampaign.IsChecked = _settings.InheritCampaignOnCreate;
        ChkSmartMirror.IsChecked = _settings.AutoCreateMirrorOnBattleNetSwitch;

        PopulateLanguageAndThemeCombos();
        RefreshInstallations();
        UpdateSwitchNetworkCards();
        UpdateShortcutsCard();
        UpdateDiagTargetButtons();
        RefreshProfiles();
        RunCheckup();
    }

    private void RefreshInstallations()
    {
        _installs = _discovery.DiscoverAll(_settings);
        InstallCombo.ItemsSource = _installs;

        if (_installs.Count > 0)
        {
            var match = _installs.FirstOrDefault(i => i.RootPath.Equals(_settings.SelectedInstallPath, StringComparison.OrdinalIgnoreCase));
            InstallCombo.SelectedItem = match ?? _installs[0];
        }
        else
        {
            _selectedInstall = null;
            InstallPathLabel.Text = ThemeAndLocalizationManager.Loc("SidebarNoInstallFound");
            MirrorBadgeBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void OnInstallSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedInstall = InstallCombo.SelectedItem as GameInstallation;
        if (_selectedInstall is null) return;

        _settings.SelectedInstallPath = _selectedInstall.RootPath;
        _settingsSvc.Save(_settings);

        InstallPathLabel.Text = _selectedInstall.RootPath;
        InstallPathLabel.ToolTip = _selectedInstall.RootPath;

        UpdateMirrorCard();
        UpdateSmartMirrorVisibility();
        RunCheckup();
    }

    private void OnBrowseInstallClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Red Alert 3 Root Folder (contains RA3.exe or Data\\ra3_1.12.game)"
        };
        if (dialog.ShowDialog(this) != true) return;

        var validated = _discovery.ValidateFolder(dialog.FolderName);
        if (validated is null)
        {
            MessageBox.Show("That folder does not appear to contain Red Alert 3 (missing RA3.exe and Data\\ra3_1.12.game).",
                "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!_settings.CustomInstallPaths.Contains(validated.RootPath, StringComparer.OrdinalIgnoreCase))
            _settings.CustomInstallPaths.Add(validated.RootPath);

        _settings.SelectedInstallPath = validated.RootPath;
        _settingsSvc.Save(_settings);
        RefreshInstallations();
        SetStatus($"Added installation: {validated.RootPath}");
    }

    private void UpdateMirrorCard()
    {
        if (_selectedInstall is null)
        {
            MirrorBadgeBorder.Visibility = Visibility.Collapsed;
            return;
        }

        var status = _mirrorSvc.GetMirrorStatus(_selectedInstall);
        MirrorBadgeBorder.Visibility = status.IsActive ? Visibility.Visible : Visibility.Collapsed;
        BtnEnableMirror.Visibility = status.IsActive ? Visibility.Collapsed : Visibility.Visible;
        BtnRevertMirror.Visibility = status.IsActive ? Visibility.Visible : Visibility.Collapsed;
        TxtMirrorStatusDesc.Text = status.IsActive
            ? ThemeAndLocalizationManager.LocFmt("MirrorDescActiveFmt", status.MirrorPath ?? "")
            : ThemeAndLocalizationManager.Loc("MirrorDescInactive");
    }

    private void UpdateSwitchNetworkCards()
    {
        var activeBorder = (Brush)FindResource("GoldBrightBrush");
        var idleBorder = (Brush)FindResource("BorderInkBrush");
        var activeBg = (Brush)FindResource("BgCardSelectedBrush");
        var idleBg = (Brush)FindResource("BgCardBrush");

        CardCco.BorderBrush = _switchTarget == TargetNetwork.CncOnline ? activeBorder : idleBorder;
        CardCco.Background = _switchTarget == TargetNetwork.CncOnline ? activeBg : idleBg;

        CardBn.BorderBrush = _switchTarget == TargetNetwork.Ra3BattleNet ? activeBorder : idleBorder;
        CardBn.Background = _switchTarget == TargetNetwork.Ra3BattleNet ? activeBg : idleBg;

        CardOffline.BorderBrush = _switchTarget == TargetNetwork.OfflineGeneral ? activeBorder : idleBorder;
        CardOffline.Background = _switchTarget == TargetNetwork.OfflineGeneral ? activeBg : idleBg;

        string netLabel = _switchTarget switch
        {
            TargetNetwork.CncOnline => ThemeAndLocalizationManager.Loc("NetCco"),
            TargetNetwork.Ra3BattleNet => ThemeAndLocalizationManager.Loc("NetBn"),
            _ => ThemeAndLocalizationManager.Loc("NetOfflineCampaign")
        };
        BtnPrepareAndLaunch.Content = ThemeAndLocalizationManager.LocFmt("BtnPrepareAndLaunchFmt", netLabel);

        var current = _profileSvc.GetCurrentProfileName();
        if (_switchTarget == TargetNetwork.CncOnline)
        {
            var mapped = _settings.CncOnlineProfile;
            TxtTargetProfileName.Text = !string.IsNullOrWhiteSpace(mapped)
                ? mapped
                : ProfileService.SuggestDefaultProfileName(current, TargetNetwork.CncOnline);
            TxtTargetProfileName.IsEnabled = true;
            TxtProfileHint.Text = !string.IsNullOrWhiteSpace(mapped)
                ? ThemeAndLocalizationManager.LocFmt("HintExistingCcoFmt", mapped)
                : ThemeAndLocalizationManager.LocFmt("HintCreateProfileFmt", string.IsNullOrWhiteSpace(current) ? "default" : current);
        }
        else if (_switchTarget == TargetNetwork.Ra3BattleNet)
        {
            var mapped = _settings.BattleNetProfile;
            TxtTargetProfileName.Text = !string.IsNullOrWhiteSpace(mapped)
                ? mapped
                : ProfileService.SuggestDefaultProfileName(current, TargetNetwork.Ra3BattleNet);
            TxtTargetProfileName.IsEnabled = true;
            TxtProfileHint.Text = !string.IsNullOrWhiteSpace(mapped)
                ? ThemeAndLocalizationManager.LocFmt("HintExistingBnFmt", mapped)
                : ThemeAndLocalizationManager.LocFmt("HintCreateProfileFmt", string.IsNullOrWhiteSpace(current) ? "default" : current);
        }
        else
        {
            TxtTargetProfileName.Text = string.IsNullOrWhiteSpace(current) ? "(Current Active)" : current;
            TxtTargetProfileName.IsEnabled = false;
            TxtProfileHint.Text = ThemeAndLocalizationManager.Loc("HintOfflineProfile");
        }

        UpdateSmartMirrorVisibility();
    }

    private void UpdateSmartMirrorVisibility()
    {
        if (_selectedInstall is null || _switchTarget != TargetNetwork.Ra3BattleNet)
        {
            ChkSmartMirror.Visibility = Visibility.Collapsed;
            return;
        }

        var mirrorStatus = _mirrorSvc.GetMirrorStatus(_selectedInstall);
        bool hasDsound = File.Exists(Path.Combine(_selectedInstall.RootPath, "Data", "dsound.dll")) ||
                         File.Exists(Path.Combine(_selectedInstall.RootPath, "Data", "dsound.dll.disabled"));
        bool canMirror = !mirrorStatus.IsActive && hasDsound && InstallationDiscoveryService.IsNtfsDrive(_selectedInstall.RootPath);
        ChkSmartMirror.Visibility = canMirror ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateShortcutsCard()
    {
        var st = _shortcutSvc.GetStatus();
        bool any = st.HasCncOnlineShortcut || st.HasBattleNetShortcut;
        BtnCreateShortcuts.Content = (st.HasCncOnlineShortcut && st.HasBattleNetShortcut)
            ? ThemeAndLocalizationManager.Loc("BtnRecreateShortcuts")
            : ThemeAndLocalizationManager.Loc("BtnCreateShortcuts");
        BtnRemoveShortcuts.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        TxtShortcutsDesc.Text = (st.HasCncOnlineShortcut && st.HasBattleNetShortcut)
            ? ThemeAndLocalizationManager.Loc("ShortcutsDescActive")
            : ThemeAndLocalizationManager.Loc("ShortcutsDescInactive");
    }

    private void OnSelectCcoCard(object sender, MouseButtonEventArgs e)
    {
        _switchTarget = TargetNetwork.CncOnline;
        _diagTarget = TargetNetwork.CncOnline;
        UpdateSwitchNetworkCards();
        UpdateDiagTargetButtons();
        RunCheckup();
    }

    private void OnSelectBnCard(object sender, MouseButtonEventArgs e)
    {
        _switchTarget = TargetNetwork.Ra3BattleNet;
        _diagTarget = TargetNetwork.Ra3BattleNet;
        UpdateSwitchNetworkCards();
        UpdateDiagTargetButtons();
        RunCheckup();
    }

    private void OnSelectOfflineCard(object sender, MouseButtonEventArgs e)
    {
        _switchTarget = TargetNetwork.OfflineGeneral;
        _diagTarget = TargetNetwork.OfflineGeneral;
        UpdateSwitchNetworkCards();
        UpdateDiagTargetButtons();
        RunCheckup();
    }

    private void OnPrepareAndLaunchClick(object sender, RoutedEventArgs e) => ExecuteSwitch(launchAfter: true);
    private void OnPrepareOnlyClick(object sender, RoutedEventArgs e) => ExecuteSwitch(launchAfter: false);

    private void ExecuteSwitch(bool launchAfter)
    {
        if (_selectedInstall is null)
        {
            MessageBox.Show("Please select a Red Alert 3 installation folder first.", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.SyncGraphicsOnSwitch = ChkSyncGraphics.IsChecked == true;
        _settings.InheritCampaignOnCreate = ChkInheritCampaign.IsChecked == true;
        _settings.AutoCreateMirrorOnBattleNetSwitch = ChkSmartMirror.IsChecked == true;

        // Smart Default Mirror: when switching to Battle.net with both networks present on NTFS,
        // automatically create the ~10 MB isolated mirror if checked (falling back gracefully if declined/denied).
        if (_switchTarget == TargetNetwork.Ra3BattleNet &&
            ChkSmartMirror.Visibility == Visibility.Visible &&
            ChkSmartMirror.IsChecked == true)
        {
            try
            {
                var bn = _discovery.FindBattleNetClient(_settings.CustomBattleNetExePath);
                _mirrorSvc.CreateMirror(_selectedInstall, bn?.SettingsJsonPath, includeDxvk: false, _backups);
                UpdateMirrorCard();
            }
            catch (UnauthorizedAccessException)
            {
                var bn = _discovery.FindBattleNetClient(_settings.CustomBattleNetExePath);
                var plan = new ElevatedRepairPlan
                {
                    BackupsRoot = _backups.BackupsRoot,
                    Steps = [new ElevatedRepairStep { FixId = "create_mirror", TargetPath = _selectedInstall.RootPath, ExtraArg = bn?.SettingsJsonPath }]
                };
                if (RepairExecutor.RunElevatedPlan(Environment.ProcessPath!, plan))
                {
                    UpdateMirrorCard();
                }
                else
                {
                    SetStatus("Skipped auto-mirror (elevation declined); using safe in-place switching instead.");
                }
            }
            catch
            {
                // Fall back gracefully to in-place switching
            }
        }

        var opts = new SwitchOptions
        {
            CustomProfileName = _switchTarget == TargetNetwork.OfflineGeneral ? null : TxtTargetProfileName.Text.Trim(),
            SyncGraphicsFromCurrent = _settings.SyncGraphicsOnSwitch,
            InheritCampaignProgress = _settings.InheritCampaignOnCreate
        };

        var result = _switchSvc.Prepare(_selectedInstall, _switchTarget, opts, _settings, _backups);
        if (!result.Success && result.RequiredElevation)
        {
            // Retry Data\dsound.dll toggle via single elevated helper step
            var targetDataDir = Path.Combine(_selectedInstall.RootPath, "Data");
            var plan = new ElevatedRepairPlan
            {
                BackupsRoot = _backups.BackupsRoot,
                Steps =
                [
                    new ElevatedRepairStep
                    {
                        FixId = _switchTarget == TargetNetwork.CncOnline ? "enable_dsound" : "disable_dsound",
                        TargetPath = targetDataDir
                    }
                ]
            };
            if (RepairExecutor.RunElevatedPlan(Environment.ProcessPath!, plan))
            {
                result = _switchSvc.Prepare(_selectedInstall, _switchTarget, opts, _settings, _backups);
            }
        }

        _settingsSvc.Save(_settings);
        RefreshProfiles();
        UpdateSwitchNetworkCards();
        RunCheckup();

        if (!result.Success)
        {
            MessageBox.Show($"Could not finish switching:\n\n{result.Summary}", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
            SetStatus(result.Summary);
            return;
        }

        SetStatus(result.Summary);

        if (launchAfter)
        {
            var launchRes = _switchSvc.Launch(_selectedInstall, _switchTarget, _settings);
            if (!launchRes.Success)
                MessageBox.Show(launchRes.Message, "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                SetStatus($"{result.Summary} {launchRes.Message}");
        }
        else
        {
            MessageBox.Show(result.Summary, "Red Alert Doctor — Ready", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnJumpToDoctorClick(object sender, RoutedEventArgs e)
    {
        _diagTarget = _switchTarget;
        UpdateDiagTargetButtons();
        RunCheckup();
        MainTabs.SelectedIndex = 1;
    }

    private void OnEnableMirrorClick(object sender, RoutedEventArgs e)
    {
        if (_selectedInstall is null) return;
        try
        {
            var bn = _discovery.FindBattleNetClient(_settings.CustomBattleNetExePath);
            var status = _mirrorSvc.CreateMirror(_selectedInstall, bn?.SettingsJsonPath, includeDxvk: false, _backups);
            UpdateMirrorCard();
            RunCheckup();
            SetStatus(status.Message ?? "Zero-Conflict Mirror created.");
            MessageBox.Show(
                $"Zero-Conflict Mirror created successfully!\n\nLocation: {status.MirrorPath}\n\n" +
                (bn is not null
                    ? "RA3 Battle.net was cleanly closed (if running) and its Settings.json now points to this isolated folder. Remember: keep RA3 Battle.net closed when playing C&C:Online (Switch & Play handles this automatically!)."
                    : "Point RA3 Battle.net -> Settings -> Game Path to this folder."),
                "Zero-Conflict Mode Active", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (UnauthorizedAccessException)
        {
            var bn = _discovery.FindBattleNetClient(_settings.CustomBattleNetExePath);
            var plan = new ElevatedRepairPlan
            {
                BackupsRoot = _backups.BackupsRoot,
                Steps = [new ElevatedRepairStep { FixId = "create_mirror", TargetPath = _selectedInstall.RootPath, ExtraArg = bn?.SettingsJsonPath }]
            };
            if (RepairExecutor.RunElevatedPlan(Environment.ProcessPath!, plan))
            {
                UpdateMirrorCard();
                UpdateSmartMirrorVisibility();
                RunCheckup();
                SetStatus("Zero-Conflict Mirror created with Administrator permission.");
                MessageBox.Show("Zero-Conflict Mirror created cleanly! RA3 Battle.net now points to your isolated mirror.",
                    "Zero-Conflict Mode Active", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("Administrator permission (UAC) was cancelled. Could not create mirror inside Program Files.",
                    "Elevation Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not create Zero-Conflict Mirror:\n\n{ex.Message}", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnRevertMirrorClick(object sender, RoutedEventArgs e)
    {
        if (_selectedInstall is null) return;
        if (MessageBox.Show("Remove the Zero-Conflict NTFS Mirror and restore RA3 Battle.net's original GamePath?\n\n(Your original game files will NOT be touched.)",
                "Revert Zero-Conflict Mirror", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        try
        {
            var bn = _discovery.FindBattleNetClient(_settings.CustomBattleNetExePath);
            _mirrorSvc.RevertMirror(_selectedInstall, bn?.SettingsJsonPath, _backups);
            UpdateMirrorCard();
            UpdateSmartMirrorVisibility();
            RunCheckup();
            SetStatus("Zero-Conflict Mirror removed cleanly.");
        }
        catch (UnauthorizedAccessException)
        {
            var bn = _discovery.FindBattleNetClient(_settings.CustomBattleNetExePath);
            var plan = new ElevatedRepairPlan
            {
                BackupsRoot = _backups.BackupsRoot,
                Steps = [new ElevatedRepairStep { FixId = "revert_mirror", TargetPath = _selectedInstall.RootPath, ExtraArg = bn?.SettingsJsonPath }]
            };
            if (RepairExecutor.RunElevatedPlan(Environment.ProcessPath!, plan))
            {
                UpdateMirrorCard();
                UpdateSmartMirrorVisibility();
                RunCheckup();
                SetStatus("Zero-Conflict Mirror removed cleanly with Administrator permission.");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not remove mirror: {ex.Message}", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnCreateShortcutsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                throw new FileNotFoundException("Could not determine RedAlertDoctor.exe location.");

            var iconCandidate = Path.Combine(Path.GetDirectoryName(exePath)!, "red_alert_doctor.ico");
            _shortcutSvc.CreateQuickLaunchShortcuts(exePath, File.Exists(iconCandidate) ? iconCandidate : exePath);
            UpdateShortcutsCard();
            SetStatus("Created 'Play RA3 - C&C Online' and 'Play RA3 - Battle.net' Desktop shortcuts.");
            MessageBox.Show(
                "Created two Foolproof Desktop shortcuts:\n\n• Play RA3 - C&C Online\n• Play RA3 - Battle.net\n\nDouble-click either icon anytime to switch networks & launch cleanly without opening Doctor!",
                "Quick-Launch Shortcuts Created", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not create Desktop shortcuts:\n\n{ex.Message}", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnRemoveShortcutsClick(object sender, RoutedEventArgs e)
    {
        int removed = _shortcutSvc.RemoveQuickLaunchShortcuts();
        UpdateShortcutsCard();
        SetStatus(removed > 0 ? $"Removed {removed} Quick-Launch Desktop shortcut(s)." : "No Quick-Launch shortcuts found.");
    }

    private void OnRefreshDnsAndCacheClick(object sender, RoutedEventArgs e)
    {
        var active = _profileSvc.GetCurrentProfileName();
        var profileFolder = !string.IsNullOrWhiteSpace(active)
            ? Path.Combine(_profileSvc.ProfilesRoot, active)
            : null;
        var res = NetworkMaintenanceService.RefreshDnsAndCleanProfileCache(profileFolder, _backups);
        SetStatus(res.Summary);
        MessageBox.Show(res.Summary, "Network & Online Cache Refresh", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnCopySupportReportClick(object sender, RoutedEventArgs e)
    {
        if (_lastReport is null)
        {
            RunCheckup();
            if (_lastReport is null) return;
        }

        var profiles = _profileSvc.LoadProfiles(_settings);
        var active = _profileSvc.GetCurrentProfileName();
        var reportText = SupportReportService.BuildRedactedReport(_lastReport, "1.2.2", profiles.Count, active);
        Clipboard.SetText(reportText);
        SetStatus("Copied redacted Diagnostic Support Report to clipboard (ready to paste in Discord).");
        MessageBox.Show("Copied clean, redacted Diagnostic Support Report to your clipboard!\n\n(Your Windows username and login details are automatically stripped — safe to paste in Discord.)",
            "Support Report Copied", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void UpdateDiagTargetButtons()
    {
        var active = (Style)FindResource("CrimsonButton");
        var idle = (Style)FindResource("SecondaryButton");

        BtnDiagCco.Style = _diagTarget == TargetNetwork.CncOnline ? active : idle;
        BtnDiagBn.Style = _diagTarget == TargetNetwork.Ra3BattleNet ? active : idle;
        BtnDiagOffline.Style = _diagTarget == TargetNetwork.OfflineGeneral ? active : idle;
    }

    private void OnDiagTargetCco(object sender, RoutedEventArgs e) { _diagTarget = TargetNetwork.CncOnline; UpdateDiagTargetButtons(); RunCheckup(); }
    private void OnDiagTargetBn(object sender, RoutedEventArgs e) { _diagTarget = TargetNetwork.Ra3BattleNet; UpdateDiagTargetButtons(); RunCheckup(); }
    private void OnDiagTargetOffline(object sender, RoutedEventArgs e) { _diagTarget = TargetNetwork.OfflineGeneral; UpdateDiagTargetButtons(); RunCheckup(); }
    private void OnRunCheckupClick(object sender, RoutedEventArgs e) => RunCheckup();

    private void RunCheckup()
    {
        if (_selectedInstall is null)
        {
            IssuesList.ItemsSource = null;
            TxtDiagSummary.Text = "Select an RA3 installation first.";
            return;
        }

        _lastReport = _diagnostics.RunCheckup(_selectedInstall, _diagTarget, _settings);
        IssuesList.ItemsSource = _lastReport.Issues
            .OrderByDescending(i => i.Severity)
            .Select(i => new IssueDisplayItem(i))
            .ToList();

        string netLabel = _diagTarget switch
        {
            TargetNetwork.CncOnline => ThemeAndLocalizationManager.Loc("NetCco"),
            TargetNetwork.Ra3BattleNet => ThemeAndLocalizationManager.Loc("NetBn"),
            _ => ThemeAndLocalizationManager.Loc("NetOffline")
        };

        TxtDiagSummary.Text = ThemeAndLocalizationManager.LocFmt(
            "DiagSummaryFmt", netLabel, _lastReport.CriticalCount, _lastReport.WarningCount, _lastReport.HealthyCount);
        TxtDiagInspectedPath.Text = _lastReport.UsingZeroConflictMirror
            ? ThemeAndLocalizationManager.LocFmt("DiagInspectingMirrorFmt", _lastReport.InspectedPath)
            : ThemeAndLocalizationManager.LocFmt("DiagInspectingFmt", _lastReport.InspectedPath);

        // Update Dr. Natasha sidebar speech pill
        if (_lastReport.CriticalCount > 0)
        {
            HealthDot.Fill = (Brush)FindResource("CriticalBrush");
            HealthHeadline.Text = ThemeAndLocalizationManager.LocFmt("HealthCriticalFmt", _lastReport.CriticalCount);
            HealthSubtext.Text = ThemeAndLocalizationManager.LocFmt("HealthCriticalSubFmt", netLabel);
        }
        else if (_lastReport.WarningCount > 0)
        {
            HealthDot.Fill = (Brush)FindResource("WarningBrush");
            HealthHeadline.Text = ThemeAndLocalizationManager.LocFmt("HealthWarningFmt", _lastReport.WarningCount);
            HealthSubtext.Text = ThemeAndLocalizationManager.LocFmt("HealthWarningSubFmt", netLabel);
        }
        else
        {
            HealthDot.Fill = (Brush)FindResource("HealthyBrush");
            HealthHeadline.Text = ThemeAndLocalizationManager.LocFmt("HealthOkFmt", netLabel);
            HealthSubtext.Text = ThemeAndLocalizationManager.Loc("HealthOkSub");
        }
    }

    private void OnIssuePrimaryFixClick(object sender, RoutedEventArgs e) => RunIssueFix(sender, secondary: false);
    private void OnIssueSecondaryFixClick(object sender, RoutedEventArgs e) => RunIssueFix(sender, secondary: true);

    private void RunIssueFix(object sender, bool secondary)
    {
        if (_selectedInstall is null || sender is not Button btn || btn.Tag is not IssueDisplayItem item) return;
        var issue = item.Source;
        var fixId = secondary ? issue.SecondaryFixId : issue.PrimaryFixId;
        if (string.IsNullOrWhiteSpace(fixId)) return;

        if (fixId == "enter_cdkey")
        {
            var dlg = new CdKeyDialog { Owner = this };
            if (dlg.ShowDialog() != true) return;
            RunSingleElevatedOrDirect("write_cdkey", null, dlg.EnteredKey, requiresElevation: true);
            return;
        }

        if (issue.RequiresElevation && !secondary && !RepairExecutor.IsProcessElevated())
        {
            RunSingleElevatedOrDirect(fixId, issue.TargetPath, issue.ExtraArg, requiresElevation: true);
            return;
        }

        var res = _repairExec.ExecuteFix(issue, _selectedInstall, _diagTarget, _settings, _backups, useSecondary: secondary);
        if (!res.Success && res.RequiredElevation)
        {
            RunSingleElevatedOrDirect(fixId, issue.TargetPath, issue.ExtraArg, requiresElevation: true);
            return;
        }

        UpdateMirrorCard();
        UpdateSmartMirrorVisibility();
        RunCheckup();
        SetStatus(res.Message);
        if (!res.Success)
            MessageBox.Show(res.Message, "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void RunSingleElevatedOrDirect(string fixId, string? targetPath, string? extraArg, bool requiresElevation)
    {
        if (requiresElevation && !RepairExecutor.IsProcessElevated())
        {
            var plan = new ElevatedRepairPlan
            {
                BackupsRoot = _backups.BackupsRoot,
                Steps = [new ElevatedRepairStep { FixId = fixId, TargetPath = targetPath, ExtraArg = extraArg }]
            };
            bool ok = RepairExecutor.RunElevatedPlan(Environment.ProcessPath!, plan);
            UpdateMirrorCard();
            RunCheckup();
            SetStatus(ok ? "Elevated repair applied cleanly." : "Elevated repair cancelled or failed.");
            return;
        }

        if (_selectedInstall is null) return;
        var res = _repairExec.ExecuteFixById(fixId, targetPath, extraArg, _selectedInstall, _diagTarget, _settings, _backups);
        UpdateMirrorCard();
        UpdateSmartMirrorVisibility();
        RunCheckup();
        SetStatus(res.Message);
    }

    private void OnFixAllSafeClick(object sender, RoutedEventArgs e)
    {
        if (_selectedInstall is null || _lastReport is null) return;

        var safeFixes = _lastReport.Issues
            .Where(i => i.IsSafeForFixAll && i.Severity >= DiagnosticSeverity.Warning && !string.IsNullOrWhiteSpace(i.PrimaryFixId))
            .ToList();

        if (safeFixes.Count == 0)
        {
            MessageBox.Show("No safe automatic issues need fixing for this network!", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var elevatedSteps = new List<ElevatedRepairStep>();
        int fixedCount = 0;

        foreach (var issue in safeFixes)
        {
            if (issue.RequiresElevation && !RepairExecutor.IsProcessElevated())
            {
                elevatedSteps.Add(new ElevatedRepairStep
                {
                    FixId = issue.PrimaryFixId!,
                    TargetPath = issue.TargetPath,
                    ExtraArg = issue.ExtraArg
                });
                continue;
            }

            var res = _repairExec.ExecuteFix(issue, _selectedInstall, _diagTarget, _settings, _backups);
            if (res.Success) fixedCount++;
            else if (res.RequiredElevation)
            {
                elevatedSteps.Add(new ElevatedRepairStep
                {
                    FixId = issue.PrimaryFixId!,
                    TargetPath = issue.TargetPath,
                    ExtraArg = issue.ExtraArg
                });
            }
        }

        if (elevatedSteps.Count > 0)
        {
            var summary = string.Join("\n• ", elevatedSteps.Select(s => s.FixId));
            if (MessageBox.Show($"The remaining {elevatedSteps.Count} fix(es) require one Administrator (UAC) confirmation:\n\n• {summary}\n\nContinue?",
                    "Administrator Permission", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                var plan = new ElevatedRepairPlan { BackupsRoot = _backups.BackupsRoot, Steps = elevatedSteps };
                if (RepairExecutor.RunElevatedPlan(Environment.ProcessPath!, plan))
                    fixedCount += elevatedSteps.Count;
            }
        }

        UpdateMirrorCard();
        UpdateSmartMirrorVisibility();
        RunCheckup();
        SetStatus($"Applied {fixedCount} safe fix(es). All changes backed up.");
    }

    private void RefreshProfiles()
    {
        var profiles = _profileSvc.LoadProfiles(_settings);
        ProfilesListBox.ItemsSource = profiles.Select(p => new ProfileDisplayItem { Source = p }).ToList();
        if (profiles.Count > 0 && ProfilesListBox.SelectedIndex < 0)
        {
            var activeIdx = profiles.FindIndex(p => p.IsActive);
            ProfilesListBox.SelectedIndex = activeIdx >= 0 ? activeIdx : 0;
        }
    }

    private ProfileInfo? GetSelectedProfile() => (ProfilesListBox.SelectedItem as ProfileDisplayItem)?.Source;

    private void OnProfileSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var p = GetSelectedProfile();
        if (p is not null)
            TxtCampaignUnlockNote.Text = ThemeAndLocalizationManager.LocFmt(
                "CampaignSelectedNoteFmt",
                p.Name,
                DiagnosticLocalizer.LocalizeCampaignSummary(p.Campaign, ThemeAndLocalizationManager.ActiveLanguage));
    }

    private void OnSetActiveProfileClick(object sender, RoutedEventArgs e)
    {
        var p = GetSelectedProfile();
        if (p is null) return;
        _profileSvc.SetActiveProfile(p.Name, _backups);
        RefreshProfiles();
        UpdateSwitchNetworkCards();
        SetStatus($"Set active RA3 profile to '{p.Name}'.");
    }

    private void OnAssignProfileCcoClick(object sender, RoutedEventArgs e)
    {
        var p = GetSelectedProfile();
        if (p is null) return;
        _settings.CncOnlineProfile = p.Name;
        _settingsSvc.Save(_settings);
        RefreshProfiles();
        UpdateSwitchNetworkCards();
        SetStatus($"Assigned '{p.Name}' as your dedicated C&C:Online profile.");
    }

    private void OnAssignProfileBnClick(object sender, RoutedEventArgs e)
    {
        var p = GetSelectedProfile();
        if (p is null) return;
        _settings.BattleNetProfile = p.Name;
        _settingsSvc.Save(_settings);
        RefreshProfiles();
        UpdateSwitchNetworkCards();
        SetStatus($"Assigned '{p.Name}' as your dedicated RA3 Battle.net profile.");
    }

    private void OnCloneProfileClick(object sender, RoutedEventArgs e)
    {
        var src = GetSelectedProfile();
        var suggested = ProfileService.SanitizeProfileName((src?.Name ?? "Player") + "Clean");
        _profileSvc.CloneProfileClean(src?.Name, suggested, inheritCampaign: true, _backups);
        RefreshProfiles();
        UpdateSwitchNetworkCards();
        SetStatus($"Created clean profile '{suggested}' inheriting graphics, hotkeys & campaign progress.");
    }

    private void OnSyncGraphicsToActiveClick(object sender, RoutedEventArgs e)
    {
        var src = GetSelectedProfile();
        var active = _profileSvc.GetCurrentProfileName();
        if (src is null || string.IsNullOrWhiteSpace(active)) return;
        if (src.Name.Equals(active, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show("Select a different source profile to sync graphics & hotkeys into the active profile.",
                "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _profileSvc.SyncGraphicsAndHotkeys(src.Name, active, _backups);
        RefreshProfiles();
        SetStatus($"Synced graphics & hotkeys from '{src.Name}' into '{active}'.");
    }

    private void OnOpenProfilesFolderClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_profileSvc.ProfilesRoot);
        Process.Start(new ProcessStartInfo(_profileSvc.ProfilesRoot) { UseShellExecute = true });
    }

    private void OnUnlockAll27Click(object sender, RoutedEventArgs e)
    {
        var p = GetSelectedProfile();
        if (p is null)
        {
            MessageBox.Show("Select a profile first.", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            var progress = _campaignSvc.UnlockAll27Missions(p.Name, ChkUnlockMovies.IsChecked == true, _backups);
            RefreshProfiles();
            SetStatus($"Unlocked all 27 campaign missions for '{p.Name}' ({progress.Summary}).");
            MessageBox.Show($"Success! Profile '{p.Name}' now has all 27 campaign missions unlocked ({progress.Summary}).\n\nPrevious ProfileData.ini was backed up and can be restored in 1 click.",
                "All 27 Missions Unlocked", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Campaign unlock failed: {ex.Message}", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnRestoreCampaignClick(object sender, RoutedEventArgs e)
    {
        var p = GetSelectedProfile();
        if (p is null) return;

        if (_campaignSvc.RestoreCampaignProgress(p.Name, _backups))
        {
            RefreshProfiles();
            SetStatus($"Restored previous campaign progress for '{p.Name}'.");
            MessageBox.Show($"Restored previous campaign progress for '{p.Name}'.", "Restored", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show($"No campaign unlock backup found for '{p.Name}'.", "Red Alert Doctor", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnOpenBackupsClick(object sender, RoutedEventArgs e)
    {
        var win = new BackupsWindow(_backups) { Owner = this };
        win.ShowDialog();
        if (win.AnyRestored)
        {
            RefreshProfiles();
            UpdateMirrorCard();
            RunCheckup();
        }
    }

    private void OnRefreshAllClick(object sender, RoutedEventArgs e)
    {
        RefreshInstallations();
        RefreshProfiles();
        UpdateMirrorCard();
        UpdateSmartMirrorVisibility();
        RunCheckup();
        SetStatus("Refreshed installations, profiles, and diagnostics.");
    }

    private void SetStatus(string text) => TxtStatusBar.Text = text;
}
