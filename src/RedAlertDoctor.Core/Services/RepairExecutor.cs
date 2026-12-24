using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;
using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class ElevatedRepairPlan
{
    public required string BackupsRoot { get; init; }
    public List<ElevatedRepairStep> Steps { get; init; } = [];
}

public sealed class ElevatedRepairStep
{
    public required string FixId { get; init; }
    public string? TargetPath { get; init; }
    public string? ExtraArg { get; init; }
}

public sealed class RepairExecutor
{
    private readonly ProfileService _profileSvc;
    private readonly GpInfoVaultService _gpVault;
    private readonly IProcessController _processController;
    private readonly MirrorService _mirrorSvc;
    private readonly IFirewallInspector _firewallInspector;
    private readonly InstallationDiscoveryService _discovery = new();

    public RepairExecutor(
        string? profilesRoot = null,
        string? vaultRoot = null,
        IProcessController? processController = null,
        IFirewallInspector? firewallInspector = null)
    {
        _profileSvc = new ProfileService(profilesRoot);
        _gpVault = new GpInfoVaultService(vaultRoot);
        _processController = processController ?? new WindowsProcessController();
        _mirrorSvc = new MirrorService(_processController);
        _firewallInspector = firewallInspector ?? new WindowsFirewallInspector();
    }

    public static bool IsProcessElevated()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public RepairResult ExecuteFix(
        DiagnosticIssue issue,
        GameInstallation install,
        TargetNetwork target,
        DoctorSettings settings,
        BackupService backups,
        bool useSecondary = false)
    {
        var fixId = useSecondary ? issue.SecondaryFixId : issue.PrimaryFixId;
        if (string.IsNullOrWhiteSpace(fixId))
            return new RepairResult(false, "No automated fix defined for this item.");

        return ExecuteFixById(fixId, issue.TargetPath, issue.ExtraArg, install, target, settings, backups);
    }

    public RepairResult ExecuteFixById(
        string fixId,
        string? targetPath,
        string? extraArg,
        GameInstallation install,
        TargetNetwork target,
        DoctorSettings settings,
        BackupService backups)
    {
        try
        {
            switch (fixId)
            {
                case "enable_dsound":
                    return ToggleDll(targetPath ?? Path.Combine(install.RootPath, "Data"), "dsound.dll", enable: true, backups);

                case "disable_dsound":
                    return ToggleDll(targetPath ?? Path.Combine(install.RootPath, "Data"), "dsound.dll", enable: false, backups);

                case "disable_winmm":
                    return ToggleDll(targetPath ?? Path.Combine(install.RootPath, "Data"), "winmm.dll", enable: false, backups);

                case "disable_paul_dll":
                    return ToggleDll(targetPath ?? Path.Combine(install.RootPath, "Data"), "paul.dll", enable: false, backups);

                case "enable_tacitus_ini":
                    return EnableTacitusIni(targetPath ?? Path.Combine(install.RootPath, "Data", "Tacitus.ini"), backups);

                case "repair_1128_113":
                    return WriteCommunityPatchSkuDef(targetPath ?? install.RootPath, extraArg ?? "english", "1.13", backups);

                case "create_1128_114":
                    return WriteCommunityPatchSkuDef(targetPath ?? install.RootPath, extraArg ?? "english", "1.14", backups);

                case "enable_laa":
                    return EnableLaa(targetPath ?? Path.Combine(install.RootPath, "Data", "ra3_1.12.game"), backups);

                case "sanitize_options":
                    return SanitizeOptions(targetPath!, backups);

                case "apply_highdpi":
                    return ApplyHighDpiFix(targetPath ?? Path.Combine(install.RootPath, "Data", "ra3_1.12.game"), backups);

                case "swap_gpinfo":
                    _gpVault.SwapForNetwork(targetPath ?? Path.Combine(install.RootPath, "Data"), target, backups);
                    return new RepairResult(true, $"Swapped Data\\gp.info cleanly for {target}.");

                case "align_bn_gamepath":
                    if (string.IsNullOrWhiteSpace(targetPath) || string.IsNullOrWhiteSpace(extraArg))
                        return new RepairResult(false, "Missing RA3 Battle.net Settings.json path.");
                    _processController.StopBattleNetClients();
                    var tx = backups.BeginTransaction("align_bn_gamepath", "Align RA3 Battle.net GamePath", BackupCategory.ZeroConflictMirror);
                    backups.BackupFile(tx, targetPath);
                    MirrorService.UpdateBattleNetGamePath(targetPath, extraArg);
                    backups.Commit(tx);
                    return new RepairResult(true, $"Closed Battle.net (if open) and updated GamePath to {extraArg}.");

                case "disable_bn_cco_flag":
                    if (string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
                        return new RepairResult(false, "Missing RA3 Battle.net Settings.json path.");
                    _processController.StopBattleNetClients();
                    var ccoTx = backups.BeginTransaction("disable_bn_cco_flag", "Disable ConnectToCncOnline in RA3 Battle.net Settings.json", BackupCategory.NetworkFiles);
                    backups.BackupFile(ccoTx, targetPath);
                    MirrorService.SetBattleNetConnectToCncOnline(targetPath, false);
                    backups.Commit(ccoTx);
                    return new RepairResult(true, "Switched RA3 Battle.net Settings.json back to Battle.net servers (ConnectToCncOnline = false).");

                case "set_bn_close_shutdown":
                    if (string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
                        return new RepairResult(false, "Missing RA3 Battle.net Settings.json path.");
                    _processController.StopBattleNetClients();
                    var trayTx = backups.BeginTransaction("set_bn_close_shutdown", "Set RA3 Battle.net close button (X) to exit cleanly instead of minimizing to tray", BackupCategory.NetworkFiles);
                    backups.BackupFile(trayTx, targetPath);
                    MirrorService.SetBattleNetShutdownOnClose(targetPath, "shutdown");
                    backups.Commit(trayTx);
                    return new RepairResult(true, "Configured RA3 Battle.net to exit completely when you click X (prevents background tray auto-injection).");

                case "clean_legacy_hosts":
                    int cleanedHosts = NetworkMaintenanceService.CleanLegacyHostsEntries(targetPath, backups);
                    return new RepairResult(true, cleanedHosts > 0
                        ? $"Commented out {cleanedHosts} legacy GameSpy/EA hosts entry(ies) and flushed DNS cache."
                        : "Windows hosts file is already clean.");

                case "add_firewall_allow":
                    if (string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
                        return new RepairResult(false, "Missing ra3_1.12.game path for Firewall rule.");
                    if (!IsProcessElevated())
                        return new RepairResult(false, "Administrator permission (UAC) is required to add a Windows Firewall rule.", RequiredElevation: true);
                    bool fwOk = _firewallInspector.EnsureAllowRuleForExecutable(targetPath, "Red Alert 3 (Red Alert Doctor)");
                    return new RepairResult(fwOk, fwOk
                        ? $"Added Windows Firewall Allow rules (In/Out) for {targetPath}."
                        : "Failed to add Windows Firewall Allow rule via netsh.");

                case "clear_profile_readonly":
                    var root = targetPath ?? _profileSvc.ProfilesRoot;
                    var roFiles = NetworkMaintenanceService.FindReadOnlyProfileFiles(root, extraArg);
                    foreach (var f in roFiles)
                        NetworkMaintenanceService.ClearReadOnlyIfSet(f);
                    return new RepairResult(true, roFiles.Count > 0
                        ? $"Cleared Read-Only flag on {roFiles.Count} profile file(s)."
                        : "No Read-Only profile files found.");

                case "stop_battlenet":
                    int stoppedCount = _processController.StopBattleNetClients();
                    return new RepairResult(true, stoppedCount > 0
                        ? $"Closed {stoppedCount} RA3 Battle.net background process(es). NativeDll.dll auto-injection is now stopped."
                        : "RA3 Battle.net is already closed.");

                case "restart_battlenet":
                    _processController.StopBattleNetClients();
                    var bnRestart = _discovery.FindBattleNetClient(settings.CustomBattleNetExePath);
                    if (bnRestart is not null && File.Exists(bnRestart.DesktopExePath))
                    {
                        Process.Start(new ProcessStartInfo(bnRestart.DesktopExePath)
                        {
                            WorkingDirectory = bnRestart.InstallDir,
                            UseShellExecute = true
                        });
                        return new RepairResult(true, "Restarted RA3 Battle.net Desktop so it loads the updated Settings.json.");
                    }
                    return new RepairResult(true, "Closed stale RA3 Battle.net client.");

                case "create_mirror":
                    var mirrorSourceRoot = !string.IsNullOrWhiteSpace(targetPath) && Directory.Exists(targetPath)
                        ? targetPath
                        : install.RootPath;
                    var mirrorInstall = mirrorSourceRoot.Equals(install.RootPath, StringComparison.OrdinalIgnoreCase)
                        ? install
                        : new GameInstallation { RootPath = mirrorSourceRoot, Kind = install.Kind };
                    var bnSettingsForMirror = !string.IsNullOrWhiteSpace(extraArg)
                        ? extraArg
                        : _discovery.FindBattleNetClient(settings.CustomBattleNetExePath)?.SettingsJsonPath;
                    var status = _mirrorSvc.CreateMirror(mirrorInstall, bnSettingsForMirror, includeDxvk: false, backups);
                    install.PairedBattleNetMirrorPath = mirrorInstall.PairedBattleNetMirrorPath;
                    return new RepairResult(status.IsActive, status.Message ?? "Zero-Conflict Mirror created.");

                case "revert_mirror":
                    var revRoot = !string.IsNullOrWhiteSpace(targetPath) && Directory.Exists(targetPath)
                        ? targetPath
                        : install.RootPath;
                    var revInstall = revRoot.Equals(install.RootPath, StringComparison.OrdinalIgnoreCase)
                        ? install
                        : new GameInstallation { RootPath = revRoot, Kind = install.Kind };
                    var bnSettingsForRevert = !string.IsNullOrWhiteSpace(extraArg)
                        ? extraArg
                        : _discovery.FindBattleNetClient(settings.CustomBattleNetExePath)?.SettingsJsonPath;
                    _mirrorSvc.RevertMirror(revInstall, bnSettingsForRevert, backups);
                    install.PairedBattleNetMirrorPath = null;
                    return new RepairResult(true, "Zero-Conflict Mirror removed cleanly.");

                case "pause_1128_for_bn":
                    return PauseCommunityPatchSkuDefs(targetPath ?? install.RootPath, backups);

                case "open_bn_folder":
                    if (!string.IsNullOrWhiteSpace(targetPath) && Directory.Exists(targetPath))
                    {
                        Process.Start(new ProcessStartInfo(targetPath) { UseShellExecute = true });
                        return new RepairResult(true, $"Opened {targetPath}.");
                    }
                    return new RepairResult(false, "RA3 Battle.net folder not found.");

                case "clean_ifeo":
                    return CleanBrokenIfeo(backups);

                case "repair_registry_lang":
                    return RepairRegistryAndLanguage(targetPath ?? install.RootPath, extraArg ?? "english", backups);

                case "write_cdkey":
                    return WriteLegitimateCdKey(extraArg ?? "", backups);

                case "open_cco_site":
                    OpenUrl("https://cnc-online.net/");
                    return new RepairResult(true, "Opened cnc-online.net in browser.");

                case "open_bn_site":
                    OpenUrl("https://www.ra3battle.net/");
                    return new RepairResult(true, "Opened ra3battle.net in browser.");

                case "open_dx9_site":
                    OpenUrl("https://www.microsoft.com/en-us/download/details.aspx?id=8109");
                    return new RepairResult(true, "Opened Microsoft DirectX 9 runtime download.");

                default:
                    return new RepairResult(false, $"Unknown fix id: {fixId}");
            }
        }
        catch (UnauthorizedAccessException)
        {
            return new RepairResult(false, "Administrator permission (UAC) is required for this fix.", RequiredElevation: true);
        }
        catch (Exception ex)
        {
            return new RepairResult(false, ex.Message);
        }
    }

    public int ExecutePlanFile(string planJsonPath)
    {
        var plan = JsonSerializer.Deserialize<ElevatedRepairPlan>(File.ReadAllText(planJsonPath));
        if (plan is null) return 2;

        var backups = new BackupService(plan.BackupsRoot);
        var dummyInstall = new GameInstallation { RootPath = "", Kind = InstallKind.EaAppOrRetail };
        var dummySettings = new DoctorSettings();

        int failures = 0;
        foreach (var step in plan.Steps)
        {
            var res = ExecuteFixById(step.FixId, step.TargetPath, step.ExtraArg, dummyInstall, TargetNetwork.OfflineGeneral, dummySettings, backups);
            if (!res.Success) failures++;
        }
        return failures == 0 ? 0 : 1;
    }

    public static bool RunElevatedPlan(string exePath, ElevatedRepairPlan plan)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"RADoctor_Plan_{Guid.NewGuid():N}.json");
        File.WriteAllText(tmp, JsonSerializer.Serialize(plan, new JsonSerializerOptions { WriteIndented = true }));
        try
        {
            var psi = new ProcessStartInfo(exePath, $"--apply-plan \"{tmp}\"")
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            proc.WaitForExit();
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }

    private static RepairResult ToggleDll(string dataDir, string dllName, bool enable, BackupService backups)
    {
        var activePath = Path.Combine(dataDir, dllName);
        var disabledPath = Path.Combine(dataDir, dllName + ".disabled");
        var bkpPath = Path.Combine(dataDir, dllName + ".bkp");

        if (enable)
        {
            if (File.Exists(activePath))
                return new RepairResult(true, $"{dllName} is already active.");

            var source = File.Exists(disabledPath) ? disabledPath : (File.Exists(bkpPath) ? bkpPath : null);
            if (source is null)
                return new RepairResult(false, $"Could not find disabled {dllName} to re-enable.");

            var tx = backups.BeginTransaction($"enable_{dllName}", $"Re-enable Data\\{dllName}", BackupCategory.NetworkFiles);
            backups.BackupFile(tx, source);
            backups.RecordCreatedFile(tx, activePath);
            File.Move(source, activePath, overwrite: true);
            backups.Commit(tx);
            return new RepairResult(true, $"Re-enabled Data\\{dllName}.");
        }
        else
        {
            if (!File.Exists(activePath))
                return new RepairResult(true, $"{dllName} is already disabled.");

            var tx = backups.BeginTransaction($"disable_{dllName}", $"Disable Data\\{dllName} -> {dllName}.disabled", BackupCategory.NetworkFiles);
            backups.BackupFile(tx, activePath);
            backups.RecordCreatedFile(tx, disabledPath);
            File.Move(activePath, disabledPath, overwrite: true);
            backups.Commit(tx);
            return new RepairResult(true, $"Disabled Data\\{dllName} (backed up & renamed to {dllName}.disabled).");
        }
    }

    private static RepairResult EnableTacitusIni(string tacitusIniPath, BackupService backups)
    {
        var tx = backups.BeginTransaction("enable_tacitus_ini", "Set TacitusEnabled=true and EnableOnlineCCO=true in Tacitus.ini", BackupCategory.NetworkFiles);
        backups.BackupFile(tx, tacitusIniPath);

        if (!File.Exists(tacitusIniPath))
        {
            File.WriteAllText(tacitusIniPath, "[MISC]\r\nTacitusEnabled = true\r\n\r\n[NETWORK]\r\nEnableOnlineCCO = true\r\n");
        }
        else
        {
            var lines = File.ReadAllLines(tacitusIniPath).ToList();
            bool sawMisc = false, sawOnline = false;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].TrimStart().StartsWith("TacitusEnabled", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "TacitusEnabled = true";
                    sawMisc = true;
                }
                else if (lines[i].TrimStart().StartsWith("EnableOnlineCCO", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "EnableOnlineCCO = true";
                    sawOnline = true;
                }
            }
            if (!sawMisc) lines.Add("TacitusEnabled = true");
            if (!sawOnline) lines.Add("EnableOnlineCCO = true");
            File.WriteAllText(tacitusIniPath, string.Join("\r\n", lines) + "\r\n");
        }

        backups.Commit(tx);
        return new RepairResult(true, "Enabled C&C:Online mode in Data\\Tacitus.ini.");
    }

    private static RepairResult PauseCommunityPatchSkuDefs(string rootDir, BackupService backups)
    {
        if (!Directory.Exists(rootDir))
            return new RepairResult(false, "Game folder not found.");

        var toPause = Directory.EnumerateFiles(rootDir, "RA3_*_1.1?.SkuDef")
            .Where(f => f.EndsWith("_1.13.SkuDef", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith("_1.14.SkuDef", StringComparison.OrdinalIgnoreCase))
            .Where(f =>
            {
                try { return File.ReadAllText(f).Contains("CommunityPatch", StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            })
            .ToList();

        if (toPause.Count == 0)
            return new RepairResult(true, "No Community Patch 1.13/1.14 SkuDef files needed pausing.");

        var tx = backups.BeginTransaction("pause_1128_for_bn", "Temporarily pause Community Patch 1.12.8 SkuDef(s) for RA3 Battle.net", BackupCategory.NetworkFiles);
        foreach (var file in toPause)
        {
            var paused = file + ".disabled";
            backups.BackupFile(tx, file);
            backups.RecordCreatedFile(tx, paused);
            File.Move(file, paused, overwrite: true);
        }
        backups.Commit(tx);
        return new RepairResult(true, $"Paused {toPause.Count} Community Patch SkuDef file(s) so RA3 Battle.net loads vanilla 1.12 cleanly.");
    }

    private static RepairResult WriteCommunityPatchSkuDef(string rootDir, string lang, string version, BackupService backups)
    {
        var skuPath = Path.Combine(rootDir, $"RA3_{lang}_{version}.SkuDef");
        var tx = backups.BeginTransaction($"skudef_1128_{version}", $"Configure Community Patch 1.12.8 in RA3_{lang}_{version}.SkuDef", BackupCategory.StabilityFixes);
        backups.BackupFile(tx, skuPath);

        var content =
            "set-exe Data\\RA3_1.12.game\r\n" +
            "add-config CommunityPatch\\RA3_.SkuDef\r\n" +
            $"add-config RA3_{lang}_1.12.SkuDef\r\n";

        File.WriteAllText(skuPath, content);
        backups.Commit(tx);
        return new RepairResult(true, $"Configured Community Patch 1.12.8 in RA3_{lang}_{version}.SkuDef.");
    }

    private static RepairResult EnableLaa(string exePath, BackupService backups)
    {
        var tx = backups.BeginTransaction("enable_laa", "Enable 4GB / Large Address Aware on Data\\ra3_1.12.game", BackupCategory.StabilityFixes);
        backups.BackupFile(tx, exePath);
        bool ok = PeLaaPatcher.SetLargeAddressAware(exePath, true);
        if (!ok) return new RepairResult(false, "File is not a valid PE executable.");
        backups.Commit(tx);
        return new RepairResult(true, "Enabled 4GB / Large Address Aware on Data\\ra3_1.12.game.");
    }

    private static RepairResult SanitizeOptions(string optionsPath, BackupService backups)
    {
        var tx = backups.BeginTransaction("sanitize_options", "Clean broken network settings in Options.ini", BackupCategory.StabilityFixes);
        backups.BackupFile(tx, optionsPath);
        var (cleaned, changes) = OptionsIniSanitizer.Sanitize(File.ReadAllText(optionsPath));
        File.WriteAllText(optionsPath, cleaned);
        backups.Commit(tx);
        return new RepairResult(true, changes.Count > 0 ? string.Join("; ", changes) : "Options.ini already clean.");
    }

    private static RepairResult ApplyHighDpiFix(string exePath, BackupService backups)
    {
        const string subKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
        var tx = backups.BeginTransaction("apply_highdpi", "Set HIGHDPIAWARE compatibility layer for ra3_1.12.game", BackupCategory.StabilityFixes);
        backups.BackupRegistryValue(tx, RegistryHive.CurrentUser, RegistryView.Default, subKey, exePath);

        using var key = Registry.CurrentUser.CreateSubKey(subKey, writable: true);
        key?.SetValue(exePath, "~ HIGHDPIAWARE", RegistryValueKind.String);
        backups.Commit(tx);
        return new RepairResult(true, "Applied High-DPI scaling override (no UAC needed).");
    }

    private static RepairResult CleanBrokenIfeo(BackupService backups)
    {
        var tx = backups.BeginTransaction("clean_ifeo", "Remove broken/legacy IFEO Debugger hijacks", BackupCategory.StabilityFixes);
        int removed = 0;

        foreach (var exeName in new[] { "RA3.exe", "ra3_1.12.game", "ra3_1.13.game" })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                var subKey = $@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\{exeName}";
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.OpenSubKey(subKey, writable: true);
                var dbg = key?.GetValue("Debugger")?.ToString()?.Trim('"');
                if (string.IsNullOrWhiteSpace(dbg)) continue;

                bool isGameBinary = exeName.EndsWith(".game", StringComparison.OrdinalIgnoreCase);
                if (isGameBinary || !File.Exists(dbg) || dbg.Contains("cnc-online", StringComparison.OrdinalIgnoreCase))
                {
                    backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, view, subKey, "Debugger");
                    key!.DeleteValue("Debugger", throwOnMissingValue: false);
                    removed++;
                }
            }
        }

        if (removed > 0) backups.Commit(tx);
        return new RepairResult(true, removed > 0 ? $"Removed {removed} broken/legacy IFEO Debugger value(s)." : "No broken IFEO entries needed removal.");
    }

    private static RepairResult RepairRegistryAndLanguage(string installDir, string lang, BackupService backups)
    {
        var normalized = InstallationDiscoveryService.NormalizeDir(installDir) + "\\";
        var (hklmLang, hkcuLang) = DiagnosticsEngine.LanguageRegistryMap.TryGetValue(lang, out var pair)
            ? pair
            : ("English (US)", "English");

        const string eaSubKey = @"SOFTWARE\Electronic Arts\Electronic Arts\Red Alert 3";
        const string appPathsSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\RA3.exe";

        var tx = backups.BeginTransaction("repair_registry_lang", $"Repair EA Registry Install Dir & align language ({lang})", BackupCategory.StabilityFixes);

        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, eaSubKey, "Install Dir");
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, eaSubKey, "language");
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, eaSubKey, "UserDataLeafName");
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, eaSubKey, "ProfileFolderName");
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, eaSubKey, "SaveFolderName");
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, eaSubKey, "Registration");
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, appPathsSubKey, "");
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, appPathsSubKey, "path");
        backups.BackupRegistryValue(tx, RegistryHive.CurrentUser, RegistryView.Default, eaSubKey, "language");

        using (var hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
        {
            using var eaKey = hklm32.CreateSubKey(eaSubKey, writable: true)!;
            eaKey.SetValue("Install Dir", normalized, RegistryValueKind.String);
            eaKey.SetValue("language", hklmLang, RegistryValueKind.String);
            eaKey.SetValue("UserDataLeafName", "Red Alert 3", RegistryValueKind.String);
            eaKey.SetValue("ProfileFolderName", "Profiles", RegistryValueKind.String);
            eaKey.SetValue("SaveFolderName", "SaveGames", RegistryValueKind.String);
            eaKey.SetValue("Registration", @"Software\Electronic Arts\Electronic Arts\Red Alert 3\ergc", RegistryValueKind.String);

            using var appKey = hklm32.CreateSubKey(appPathsSubKey, writable: true)!;
            appKey.SetValue("", Path.Combine(normalized, "RA3.exe"), RegistryValueKind.String);
            appKey.SetValue("path", normalized.TrimEnd('\\'), RegistryValueKind.String);
        }

        using (var hkcuKey = Registry.CurrentUser.CreateSubKey(eaSubKey, writable: true)!)
        {
            hkcuKey.SetValue("language", hkcuLang, RegistryValueKind.String);
        }

        backups.Commit(tx);
        return new RepairResult(true, $"Repaired EA Registry and aligned language to '{lang}'.");
    }

    private static RepairResult WriteLegitimateCdKey(string rawKey, BackupService backups)
    {
        var cleaned = new string(rawKey.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (cleaned.Length < 16)
            return new RepairResult(false, "Please enter a valid 20-character Red Alert 3 serial key.");

        const string ergcSubKey = @"SOFTWARE\Electronic Arts\Electronic Arts\Red Alert 3\ergc";
        var tx = backups.BeginTransaction("write_cdkey", "Update user CD-Key in EA ergc registry key", BackupCategory.StabilityFixes);
        backups.BackupRegistryValue(tx, RegistryHive.LocalMachine, RegistryView.Registry32, ergcSubKey, "");

        using var hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var ergcKey = hklm32.CreateSubKey(ergcSubKey, writable: true)!;
        ergcKey.SetValue("", cleaned, RegistryValueKind.String);
        backups.Commit(tx);
        return new RepairResult(true, "Saved your CD-Key cleanly to HKLM\\...\\Red Alert 3\\ergc.");
    }

    private static void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
