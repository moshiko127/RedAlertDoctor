using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class UninstallSelection
{
    // Sensible defaults per design spec Section 5.7
    public bool RemoveZeroConflictMirror { get; set; } = true;
    public bool RestoreNetworkFiles { get; set; } = true;
    public bool RevertProfilesAndCampaign { get; set; } = false;
    public bool RevertStabilityFixes { get; set; } = false;
    public bool DeleteDoctorAppData { get; set; } = true;
}

public sealed record UninstallInventory(
    bool HasMirror,
    int NetworkFileTransactions,
    int ProfileAndCampaignTransactions,
    int StabilityFixTransactions);

public sealed record UninstallCleanupSummary(bool Success, List<string> ActionsTaken, List<string> Warnings);

public sealed class UninstallCleanupService
{
    private readonly BackupService _backups;
    private readonly DoctorSettingsService _settingsSvc;
    private readonly InstallationDiscoveryService _discovery = new();
    private readonly MirrorService _mirrorSvc;
    private readonly Func<DoctorSettings, List<GameInstallation>> _installDiscoverer;
    private readonly Func<string?, BattleNetClientInfo?> _battleNetFinder;
    private readonly ShortcutService? _shortcutSvc;

    public UninstallCleanupService(
        BackupService? backups = null,
        DoctorSettingsService? settingsSvc = null,
        MirrorService? mirrorSvc = null,
        Func<DoctorSettings, List<GameInstallation>>? installDiscoverer = null,
        Func<string?, BattleNetClientInfo?>? battleNetFinder = null,
        ShortcutService? shortcutSvc = null)
    {
        _backups = backups ?? new BackupService();
        _settingsSvc = settingsSvc ?? new DoctorSettingsService();
        _mirrorSvc = mirrorSvc ?? new MirrorService();
        _installDiscoverer = installDiscoverer ?? _discovery.DiscoverAll;
        _battleNetFinder = battleNetFinder ?? _discovery.FindBattleNetClient;
        _shortcutSvc = shortcutSvc;
    }

    public UninstallInventory Inspect()
    {
        var settings = _settingsSvc.Load();
        var installs = _installDiscoverer(settings);
        bool hasMirror = installs.Any(i => !string.IsNullOrWhiteSpace(i.PairedBattleNetMirrorPath));
        var txs = _backups.ListTransactions(includeRestored: false);

        return new UninstallInventory(
            hasMirror,
            txs.Count(t => t.Category == BackupCategory.NetworkFiles),
            txs.Count(t => t.Category == BackupCategory.ProfilesAndCampaign),
            txs.Count(t => t.Category == BackupCategory.StabilityFixes));
    }

    public UninstallCleanupSummary Execute(UninstallSelection selection)
    {
        var actions = new List<string>();
        var warnings = new List<string>();
        var settings = _settingsSvc.Load();

        if (selection.RemoveZeroConflictMirror)
        {
            var bn = _battleNetFinder(settings.CustomBattleNetExePath);
            foreach (var install in _installDiscoverer(settings))
            {
                if (!string.IsNullOrWhiteSpace(install.PairedBattleNetMirrorPath))
                {
                    try
                    {
                        _mirrorSvc.RevertMirror(install, bn?.SettingsJsonPath, _backups);
                        actions.Add($"Removed Zero-Conflict NTFS Mirror for {install.DisplayName} and restored Battle.net GamePath.");
                    }
                    catch (Exception ex)
                    {
                        warnings.Add($"Could not revert mirror: {ex.Message}");
                    }
                }
            }
        }

        if (selection.RestoreNetworkFiles)
        {
            try
            {
                int n = _backups.RestoreCategory(BackupCategory.NetworkFiles);
                if (n > 0) actions.Add($"Restored {n} network file change(s) (dsound.dll / winmm.dll / gp.info).");
            }
            catch (Exception ex) { warnings.Add($"Network file restore warning: {ex.Message}"); }
        }

        if (selection.RevertProfilesAndCampaign)
        {
            try
            {
                int n = _backups.RestoreCategory(BackupCategory.ProfilesAndCampaign);
                if (n > 0) actions.Add($"Reverted {n} profile / campaign unlock change(s) to pre-Doctor backup.");
            }
            catch (Exception ex) { warnings.Add($"Profile/campaign revert warning: {ex.Message}"); }
        }

        if (selection.RevertStabilityFixes)
        {
            try
            {
                int n = _backups.RestoreCategory(BackupCategory.StabilityFixes);
                if (n > 0) actions.Add($"Reverted {n} game/registry stability fix(es) to pre-Doctor backup.");
            }
            catch (Exception ex) { warnings.Add($"Stability fix revert warning: {ex.Message}"); }
        }

        if (selection.DeleteDoctorAppData)
        {
            try
            {
                var shortcuts = _shortcutSvc ?? new ShortcutService();
                int removedShortcuts = shortcuts.RemoveQuickLaunchShortcuts();
                if (removedShortcuts > 0)
                    actions.Add($"Removed {removedShortcuts} Red Alert Doctor quick-launch Desktop shortcut(s).");
            }
            catch (Exception ex) { warnings.Add($"Could not remove quick-launch shortcuts: {ex.Message}"); }

            try
            {
                if (Directory.Exists(_settingsSvc.AppDataRoot))
                {
                    Directory.Delete(_settingsSvc.AppDataRoot, recursive: true);
                    actions.Add("Deleted Red Alert Doctor settings, logs, and backup store.");
                }
            }
            catch (Exception ex) { warnings.Add($"Could not remove AppData folder: {ex.Message}"); }
        }

        return new UninstallCleanupSummary(warnings.Count == 0, actions, warnings);
    }
}
