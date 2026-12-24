using System.Diagnostics;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class SwitchOptions
{
    public string? CustomProfileName { get; set; }
    public bool SyncGraphicsFromCurrent { get; set; } = true;
    public bool InheritCampaignProgress { get; set; } = true;
    public bool PassUiFlagOnDirectLaunch { get; set; } = true;
}

public sealed record SwitchResult(bool Success, string ActiveProfile, string Summary, bool RequiredElevation = false);

public sealed class SwitchAndPlayService
{
    private readonly ProfileService _profileSvc;
    private readonly GpInfoVaultService _gpVault;
    private readonly MirrorService _mirrorSvc;
    private readonly RepairExecutor _repairExec;
    private readonly IProcessController _processController;
    private readonly InstallationDiscoveryService _discovery = new();
    private readonly Func<string?, BattleNetClientInfo?> _battleNetFinder;

    public SwitchAndPlayService(
        ProfileService? profileSvc = null,
        GpInfoVaultService? gpVault = null,
        MirrorService? mirrorSvc = null,
        RepairExecutor? repairExec = null,
        IProcessController? processController = null,
        Func<string?, BattleNetClientInfo?>? battleNetFinder = null)
    {
        _processController = processController ?? new WindowsProcessController();
        _profileSvc = profileSvc ?? new ProfileService();
        _gpVault = gpVault ?? new GpInfoVaultService();
        _mirrorSvc = mirrorSvc ?? new MirrorService(_processController);
        _repairExec = repairExec ?? new RepairExecutor(_profileSvc.ProfilesRoot, processController: _processController);
        _battleNetFinder = battleNetFinder ?? _discovery.FindBattleNetClient;
    }

    public SwitchResult Prepare(
        GameInstallation install,
        TargetNetwork target,
        SwitchOptions options,
        DoctorSettings settings,
        BackupService backups)
    {
        var previousProfile = _profileSvc.GetCurrentProfileName();

        // 0. Guard against running RA3 game process locking Data\dsound.dll or ignoring profile switch
        var runningGames = _processController.GetRunningGameProcesses();
        if (runningGames.Count > 0)
        {
            return new SwitchResult(
                false,
                previousProfile,
                "Red Alert 3 is currently running. Please close the game before switching networks so files and profiles switch cleanly.");
        }

        var mirrorStatus = _mirrorSvc.GetMirrorStatus(install);
        bool usingMirror = target == TargetNetwork.Ra3BattleNet && mirrorStatus.IsActive;
        int stoppedBnCount = 0;

        // 0b. CRITICAL: Stop background RA3 Battle.net client when switching to C&C:Online or Offline!
        // Ra3.BattleNet.Desktop.exe runs a continuous background InjectorService (FindRa3AndInject) that
        // automatically injects NativeDll.dll into ANY ra3_1.12.game process — even Steam/BattleLab launches!
        if (target == TargetNetwork.CncOnline || target == TargetNetwork.OfflineGeneral)
        {
            stoppedBnCount = _processController.StopBattleNetClients();
        }

        // 1. Ensure & activate dedicated per-network profile (inheriting graphics/hotkeys/campaign!)
        string activeProfile = _profileSvc.EnsureNetworkProfile(
            target,
            options.CustomProfileName,
            options.InheritCampaignProgress,
            settings,
            backups);

        // If switching between two existing profiles and SyncGraphicsFromCurrent is checked, carry over latest graphics & hotkeys
        if (options.SyncGraphicsFromCurrent &&
            !string.IsNullOrWhiteSpace(previousProfile) &&
            !string.IsNullOrWhiteSpace(activeProfile) &&
            !previousProfile.Equals(activeProfile, StringComparison.OrdinalIgnoreCase))
        {
            _profileSvc.SyncGraphicsAndHotkeys(previousProfile, activeProfile, backups);
        }

        // 2. Prepare Data\ files (dsound.dll + gp.info)
        var targetDataDir = Path.Combine(usingMirror ? mirrorStatus.MirrorPath! : install.RootPath, "Data");

        if (target == TargetNetwork.CncOnline)
        {
            // Ensure dsound.dll is active if a disabled copy exists, and Tacitus.ini has EnableOnlineCCO=true
            if (!File.Exists(Path.Combine(targetDataDir, "dsound.dll")) &&
                (File.Exists(Path.Combine(targetDataDir, "dsound.dll.disabled")) || File.Exists(Path.Combine(targetDataDir, "dsound.dll.bkp"))))
            {
                var res = _repairExec.ExecuteFixById("enable_dsound", targetDataDir, null, install, target, settings, backups);
                if (!res.Success) return new SwitchResult(false, activeProfile, res.Message, res.RequiredElevation);
            }

            var tacitusIni = Path.Combine(targetDataDir, "Tacitus.ini");
            if (File.Exists(tacitusIni) && !DiagnosticsEngine.ReadTacitusOnlineFlag(tacitusIni))
            {
                _repairExec.ExecuteFixById("enable_tacitus_ini", tacitusIni, null, install, target, settings, backups);
            }

            _gpVault.SwapForNetwork(targetDataDir, TargetNetwork.CncOnline, backups);
        }
        else if (target == TargetNetwork.Ra3BattleNet)
        {
            // ONLY touch primary folder's dsound.dll if Zero-Conflict Mirror is NOT active!
            if (!usingMirror && File.Exists(Path.Combine(targetDataDir, "dsound.dll")))
            {
                var res = _repairExec.ExecuteFixById("disable_dsound", targetDataDir, null, install, target, settings, backups);
                if (!res.Success) return new SwitchResult(false, activeProfile, res.Message, res.RequiredElevation);
            }

            // Ensure RA3 Battle.net Settings.json points to the exact clean target folder (mirror or primary)
            // and is not set to ConnectToCncOnline=true; close stale Battle.net if needed so it reloads cleanly.
            var bn = _battleNetFinder(settings.CustomBattleNetExePath);
            if (bn is not null && File.Exists(bn.SettingsJsonPath))
            {
                var expectedRoot = InstallationDiscoveryService.NormalizeDir(usingMirror ? mirrorStatus.MirrorPath! : install.RootPath);
                var actualRoot = InstallationDiscoveryService.NormalizeDir(bn.ConfiguredGamePath);

                if (!string.Equals(expectedRoot, actualRoot, StringComparison.OrdinalIgnoreCase))
                {
                    _repairExec.ExecuteFixById("align_bn_gamepath", bn.SettingsJsonPath, expectedRoot + "\\", install, target, settings, backups);
                }
                if (bn.ConnectToCncOnline)
                {
                    _repairExec.ExecuteFixById("disable_bn_cco_flag", bn.SettingsJsonPath, null, install, target, settings, backups);
                }

                // If Battle.net was already running with an older Settings.json in memory, stop it so Launch starts fresh!
                var refreshedBn = _battleNetFinder(settings.CustomBattleNetExePath);
                var runningBn = _processController.GetRunningBattleNetProcesses();
                if (refreshedBn?.SettingsLastWriteUtc is DateTimeOffset sw &&
                    runningBn.Any(p => p.StartTimeUtc.HasValue && p.StartTimeUtc.Value < sw))
                {
                    _processController.StopBattleNetClients();
                }
            }

            _gpVault.SwapForNetwork(targetDataDir, TargetNetwork.Ra3BattleNet, backups);
        }

        settings.LastTargetNetwork = target;
        var modeNote = usingMirror
            ? "Zero-Conflict NTFS Mirror active (primary C&C:Online folder untouched)"
            : target == TargetNetwork.Ra3BattleNet
                ? "Data\\dsound.dll safely paused for Battle.net"
                : target == TargetNetwork.CncOnline
                    ? "Tacitus active & ready for C&C:Online"
                    : "Ready for Offline / Campaign";

        var bnNote = stoppedBnCount > 0
            ? " Closed background RA3 Battle.net to prevent NativeDll.dll auto-injection."
            : "";

        return new SwitchResult(true, activeProfile, $"Active profile: '{activeProfile}'. {modeNote}.{bnNote}");
    }

    public RepairResult Launch(GameInstallation install, TargetNetwork target, DoctorSettings settings, bool passUi = true)
    {
        try
        {
            if (target == TargetNetwork.Ra3BattleNet)
            {
                var bn = _battleNetFinder(settings.CustomBattleNetExePath);
                if (bn is null || !File.Exists(bn.DesktopExePath))
                    return new RepairResult(false, "RA3 Battle.net Desktop client not found. Please install it or configure its path.");

                // Ensure any stale instance started prior to Settings.json edits is closed before launching fresh
                var runningBn = _processController.GetRunningBattleNetProcesses();
                if (bn.SettingsLastWriteUtc is DateTimeOffset sw &&
                    runningBn.Any(p => p.StartTimeUtc.HasValue && p.StartTimeUtc.Value < sw))
                {
                    _processController.StopBattleNetClients();
                }

                Process.Start(new ProcessStartInfo(bn.DesktopExePath)
                {
                    WorkingDirectory = bn.InstallDir,
                    UseShellExecute = true
                });
                return new RepairResult(true, "Launched RA3 Battle.net Desktop.");
            }

            if (install.Kind == InstallKind.Steam)
            {
                Process.Start(new ProcessStartInfo("steam://rungameid/17480") { UseShellExecute = true });
                return new RepairResult(true, "Launched Red Alert 3 via Steam (tracks Steam Cloud cleanly).");
            }

            var ra3Exe = Path.Combine(install.RootPath, "RA3.exe");
            if (!File.Exists(ra3Exe))
                return new RepairResult(false, $"RA3.exe not found at {ra3Exe}.");

            Process.Start(new ProcessStartInfo(ra3Exe, passUi ? "-ui" : "")
            {
                WorkingDirectory = install.RootPath,
                UseShellExecute = true
            });
            return new RepairResult(true, $"Launched {ra3Exe}.");
        }
        catch (Exception ex)
        {
            return new RepairResult(false, $"Launch failed: {ex.Message}");
        }
    }
}
