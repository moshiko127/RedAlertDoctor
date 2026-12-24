using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;
using Xunit;

namespace RedAlertDoctor.Tests;

internal sealed class FakeFirewallInspector : IFirewallInspector
{
    public HashSet<string> AllowedPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasAllowRuleForExecutable(string exePath) => AllowedPaths.Contains(Path.GetFullPath(exePath));

    public bool EnsureAllowRuleForExecutable(string exePath, string ruleName)
    {
        AllowedPaths.Add(Path.GetFullPath(exePath));
        return true;
    }
}

public class FoolproofFeaturesTests : IDisposable
{
    private readonly string _tempRoot;

    public FoolproofFeaturesTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "RADoctor_FP_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(_tempRoot, "*", SearchOption.AllDirectories))
                NetworkMaintenanceService.ClearReadOnlyIfSet(f);
            Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void ShortcutService_CreatesAndRemovesBothQuickLaunchShortcuts()
    {
        var desktop = Path.Combine(_tempRoot, "Desktop");
        var fakeExe = Path.Combine(_tempRoot, "RedAlertDoctor.exe");
        File.WriteAllText(fakeExe, "stub");

        var svc = new ShortcutService(desktop);
        Assert.False(svc.GetStatus().HasCncOnlineShortcut);
        Assert.False(svc.GetStatus().HasBattleNetShortcut);

        svc.CreateQuickLaunchShortcuts(fakeExe);
        var created = svc.GetStatus();
        Assert.True(created.HasCncOnlineShortcut);
        Assert.True(created.HasBattleNetShortcut);

        int removed = svc.RemoveQuickLaunchShortcuts();
        Assert.Equal(2, removed);
        Assert.False(svc.GetStatus().HasCncOnlineShortcut);
    }

    [Fact]
    public void LegacyHosts_DetectsAndCommentsOutGameSpyEntriesPreservingOtherLines()
    {
        var hostsPath = Path.Combine(_tempRoot, "hosts");
        File.WriteAllText(hostsPath,
            "# Standard header\r\n" +
            "127.0.0.1 localhost\r\n" +
            "192.168.1.50 mynas.local\r\n" +
            "1.2.3.4 redalert3pc.master.gamespy.com\r\n" +
            "1.2.3.4 gpcm.gamespy.com\r\n" +
            "# 5.6.7.8 already.commented.gamespy.com\r\n");

        var matches = NetworkMaintenanceService.FindLegacyGameSpyHostsEntries(hostsPath);
        Assert.Equal(2, matches.Count);

        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        int cleaned = NetworkMaintenanceService.CleanLegacyHostsEntries(hostsPath, backups);
        Assert.Equal(2, cleaned);

        var updated = File.ReadAllText(hostsPath);
        Assert.Contains("192.168.1.50 mynas.local", updated);
        Assert.Contains("# [RedAlertDoctor] 1.2.3.4 redalert3pc.master.gamespy.com", updated);
        Assert.Empty(NetworkMaintenanceService.FindLegacyGameSpyHostsEntries(hostsPath));
    }

    [Fact]
    public void BattleNetTrayTrap_DetectsMinimizeModeAndFixSetsShutdown()
    {
        var gameDir = Path.Combine(_tempRoot, "RA3");
        Directory.CreateDirectory(Path.Combine(gameDir, "Data"));
        File.WriteAllText(Path.Combine(gameDir, "RA3.exe"), "stub");
        File.WriteAllText(Path.Combine(gameDir, "Data", "ra3_1.12.game"), "stub");

        var bnSettings = Path.Combine(_tempRoot, "Settings.json");
        File.WriteAllText(bnSettings,
            $"{{\"GamePath\":\"{gameDir.Replace("\\", "\\\\")}\\\\\",\"ShutdownWhenCloseWindow\":\"minimize\",\"ConnectToCncOnline\":false}}");

        var bnInfo = new BattleNetClientInfo
        {
            InstallDir = _tempRoot,
            DesktopExePath = Path.Combine(_tempRoot, "Ra3.BattleNet.Desktop.exe"),
            SettingsJsonPath = bnSettings,
            ConfiguredGamePath = gameDir + "\\",
            ShutdownWhenCloseWindow = "minimize"
        };

        var fakeProcs = new FakeProcessController();
        var fakeFw = new FakeFirewallInspector();
        fakeFw.AllowedPaths.Add(Path.GetFullPath(Path.Combine(gameDir, "Data", "ra3_1.12.game")));

        var install = new GameInstallation { RootPath = gameDir, Kind = InstallKind.Steam, DisplayName = "Steam" };
        var engine = new DiagnosticsEngine(Path.Combine(_tempRoot, "Profiles"), Path.Combine(_tempRoot, "Vault"), fakeProcs, _ => bnInfo, fakeFw, Path.Combine(_tempRoot, "empty_hosts"));
        var executor = new RepairExecutor(Path.Combine(_tempRoot, "Profiles"), Path.Combine(_tempRoot, "Vault"), fakeProcs, fakeFw);
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));

        var report = engine.RunCheckup(install, TargetNetwork.Ra3BattleNet, new DoctorSettings());
        var trayIssue = report.Issues.Single(i => i.Id == "D11_TRAY");
        Assert.Equal(DiagnosticSeverity.Warning, trayIssue.Severity);
        Assert.True(trayIssue.IsSafeForFixAll);

        var res = executor.ExecuteFix(trayIssue, install, TargetNetwork.Ra3BattleNet, new DoctorSettings(), backups);
        Assert.True(res.Success);
        Assert.Contains("\"ShutdownWhenCloseWindow\":\"shutdown\"", File.ReadAllText(bnSettings));
    }

    [Fact]
    public void FirewallAndReadOnlyDiagnostics_DetectIssuesAndProfileServiceAutoClearsReadOnly()
    {
        var gameDir = Path.Combine(_tempRoot, "RA3");
        Directory.CreateDirectory(Path.Combine(gameDir, "Data"));
        var exe112 = Path.Combine(gameDir, "Data", "ra3_1.12.game");
        File.WriteAllText(exe112, "stub");

        var profilesRoot = Path.Combine(_tempRoot, "Profiles");
        var broDir = Path.Combine(profilesRoot, "Bro");
        Directory.CreateDirectory(broDir);
        var dirIni = Path.Combine(profilesRoot, "directory.ini");
        var optIni = Path.Combine(broDir, "Options.ini");
        File.WriteAllText(dirIni, DirectoryIniCodec.Serialize(new DirectoryIniData(["Bro"], "Bro")));
        File.WriteAllText(optIni, "Resolution = 1920 1080\r\n");
        File.SetAttributes(dirIni, FileAttributes.ReadOnly);
        File.SetAttributes(optIni, FileAttributes.ReadOnly);

        var fakeProcs = new FakeProcessController();
        var fakeFw = new FakeFirewallInspector();
        var install = new GameInstallation { RootPath = gameDir, Kind = InstallKind.Steam, DisplayName = "Steam" };
        var engine = new DiagnosticsEngine(profilesRoot, Path.Combine(_tempRoot, "Vault"), fakeProcs, _ => null, fakeFw, Path.Combine(_tempRoot, "empty_hosts"));
        var executor = new RepairExecutor(profilesRoot, Path.Combine(_tempRoot, "Vault"), fakeProcs, fakeFw);
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));

        var report = engine.RunCheckup(install, TargetNetwork.CncOnline, new DoctorSettings());
        var fwIssue = report.Issues.Single(i => i.Id == "D14_FIREWALL");
        Assert.Equal("add_firewall_allow", fwIssue.PrimaryFixId);

        var roIssue = report.Issues.Single(i => i.Id == "D15_READONLY");
        Assert.Equal(DiagnosticSeverity.Warning, roIssue.Severity);

        // ProfileService.SetActiveProfile must succeed even while directory.ini is Read-Only!
        var profileSvc = new ProfileService(profilesRoot);
        profileSvc.SetActiveProfile("Bro", backups);
        Assert.Equal(0, (int)(File.GetAttributes(dirIni) & FileAttributes.ReadOnly));

        // RepairExecutor clears remaining Read-Only files cleanly
        Assert.True(executor.ExecuteFix(roIssue, install, TargetNetwork.CncOnline, new DoctorSettings(), backups).Success);
        Assert.Empty(NetworkMaintenanceService.FindReadOnlyProfileFiles(profilesRoot, "Bro"));
    }

    [Fact]
    public void OnlineCacheRefreshAndSupportReport_CleanCacheWithBackupAndRedactUsername()
    {
        var profileDir = Path.Combine(_tempRoot, "Bro");
        Directory.CreateDirectory(Path.Combine(profileDir, "Online Files"));
        Directory.CreateDirectory(Path.Combine(profileDir, "RankCache"));
        File.WriteAllText(Path.Combine(profileDir, "Options.ini"), "Resolution = 1920 1080");
        File.WriteAllText(Path.Combine(profileDir, "Online Files", "stale.ini"), "cache1");
        File.WriteAllText(Path.Combine(profileDir, "RankCache", "rank.dat"), "cache2");

        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var refresh = NetworkMaintenanceService.RefreshDnsAndCleanProfileCache(profileDir, backups);
        Assert.Equal(2, refresh.DeletedCacheItems);
        Assert.True(File.Exists(Path.Combine(profileDir, "Options.ini")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(profileDir, "Online Files")));

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var report = new DiagnosticReport
        {
            Installation = new GameInstallation { RootPath = Path.Combine(userProfile, "Games", "RA3"), Kind = InstallKind.Steam },
            InspectedPath = Path.Combine(userProfile, "Games", "RA3"),
            TargetNetwork = TargetNetwork.CncOnline,
            Issues =
            [
                new DiagnosticIssue
                {
                    Id = "D1", Category = "Network", Title = "Tacitus",
                    Severity = DiagnosticSeverity.Healthy,
                    Finding = $"Found in {userProfile}\\Games\\RA3",
                    Explanation = "OK"
                }
            ]
        };

        var text = SupportReportService.BuildRedactedReport(report, "1.2.2", 4, "BroCCO");
        Assert.Contains("Red Alert Doctor v1.2.2", text);
        Assert.Contains("%USERPROFILE%", text);
        Assert.DoesNotContain(userProfile, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BattleNetDiagnostics_FlagsMissingNativeDllAndCommunityPatchConflictAsCritical()
    {
        var gameDir = Path.Combine(_tempRoot, "RA3_BN_CP");
        Directory.CreateDirectory(Path.Combine(gameDir, "Data"));
        Directory.CreateDirectory(Path.Combine(gameDir, "CommunityPatch"));
        File.WriteAllText(Path.Combine(gameDir, "RA3.exe"), "stub");
        File.WriteAllText(Path.Combine(gameDir, "Data", "ra3_1.12.game"), "stub");
        File.WriteAllText(Path.Combine(gameDir, "CommunityPatch", "RA3_.SkuDef"), "add-big cp.big\r\n");
        File.WriteAllText(Path.Combine(gameDir, "RA3_english_1.13.SkuDef"), "set-exe Data\\RA3_1.12.game\r\nadd-config CommunityPatch\\RA3_.SkuDef\r\n");

        var bnInfo = new BattleNetClientInfo
        {
            InstallDir = _tempRoot,
            DesktopExePath = Path.Combine(_tempRoot, "Ra3.BattleNet.Desktop.exe"),
            SettingsJsonPath = Path.Combine(_tempRoot, "Settings.json"),
            NativeDllPath = null, // Simulates Windows Defender quarantine!
            ConfiguredGamePath = gameDir + "\\"
        };

        var fakeProcs = new FakeProcessController();
        var fakeFw = new FakeFirewallInspector();
        fakeFw.AllowedPaths.Add(Path.GetFullPath(Path.Combine(gameDir, "Data", "ra3_1.12.game")));

        var install = new GameInstallation { RootPath = gameDir, Kind = InstallKind.Steam, DisplayName = "Steam" };
        var engine = new DiagnosticsEngine(Path.Combine(_tempRoot, "Profiles"), Path.Combine(_tempRoot, "Vault"), fakeProcs, _ => bnInfo, fakeFw, Path.Combine(_tempRoot, "empty_hosts"));
        var executor = new RepairExecutor(Path.Combine(_tempRoot, "Profiles"), Path.Combine(_tempRoot, "Vault"), fakeProcs, fakeFw);
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));

        var report = engine.RunCheckup(install, TargetNetwork.Ra3BattleNet, new DoctorSettings());

        var nativeMissing = report.Issues.Single(i => i.Id == "D11_NATIVEDLL");
        Assert.Equal(DiagnosticSeverity.Critical, nativeMissing.Severity);

        var cpConflict = report.Issues.Single(i => i.Id == "D5_BN_CP");
        Assert.Equal(DiagnosticSeverity.Critical, cpConflict.Severity);
        Assert.Equal("pause_1128_for_bn", cpConflict.SecondaryFixId);

        Assert.True(executor.ExecuteFix(cpConflict, install, TargetNetwork.Ra3BattleNet, new DoctorSettings(), backups, useSecondary: true).Success);
        Assert.False(File.Exists(Path.Combine(gameDir, "RA3_english_1.13.SkuDef")));
        Assert.True(File.Exists(Path.Combine(gameDir, "RA3_english_1.13.SkuDef.disabled")));
    }
}
