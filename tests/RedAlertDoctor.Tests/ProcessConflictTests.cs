using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;
using Xunit;

namespace RedAlertDoctor.Tests;

internal sealed class FakeProcessController : IProcessController
{
    public List<RunningProcessInfo> BattleNetProcesses { get; } = [];
    public List<RunningProcessInfo> GameProcesses { get; } = [];
    public int StopBattleNetCalls { get; private set; }

    public IReadOnlyList<RunningProcessInfo> GetRunningBattleNetProcesses() => BattleNetProcesses.ToList();
    public IReadOnlyList<RunningProcessInfo> GetRunningGameProcesses() => GameProcesses.ToList();

    public int StopBattleNetClients(int gracefulWaitMs = 2500)
    {
        StopBattleNetCalls++;
        int count = BattleNetProcesses.Count;
        BattleNetProcesses.Clear();
        return count;
    }
}

public class ProcessConflictTests : IDisposable
{
    private readonly string _tempRoot;

    public ProcessConflictTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "RADoctor_Proc_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            var mirror = Path.Combine(_tempRoot, InstallationDiscoveryService.DefaultMirrorFolderName);
            if (Directory.Exists(mirror))
                MirrorService.DeleteDirectoryWithJunctionsSafely(mirror);
            Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }

    private (GameInstallation Install, string ProfilesRoot, string BnSettingsPath, BattleNetClientInfo BnInfo) CreateMockEnv(
        bool bnConnectToCncOnline = false,
        string? bnGamePathOverride = null)
    {
        var gameDir = Path.Combine(_tempRoot, "Command and Conquer Red Alert 3");
        Directory.CreateDirectory(Path.Combine(gameDir, "Data"));
        File.WriteAllText(Path.Combine(gameDir, "RA3.exe"), "stub");
        File.WriteAllText(Path.Combine(gameDir, "RA3_english_1.12.SkuDef"), "set-exe Data\\RA3_1.12.game\r\n");
        File.WriteAllText(Path.Combine(gameDir, "steam_appid.txt"), "17480");
        File.WriteAllText(Path.Combine(gameDir, "Data", "steam_api.dll"), "stub");
        File.WriteAllText(Path.Combine(gameDir, "Data", "dsound.dll"), "TACITUS");
        File.WriteAllText(Path.Combine(gameDir, "Data", "Tacitus.ini"), "[MISC]\r\nTacitusEnabled = true\r\n[NETWORK]\r\nEnableOnlineCCO = true\r\n");

        var pe = new byte[0x200];
        pe[0] = (byte)'M'; pe[1] = (byte)'Z';
        BitConverter.GetBytes(0x80).CopyTo(pe, 0x3C);
        pe[0x80] = (byte)'P'; pe[0x81] = (byte)'E';
        BitConverter.GetBytes((ushort)0x0123).CopyTo(pe, 0x96);
        File.WriteAllBytes(Path.Combine(gameDir, "Data", "ra3_1.12.game"), pe);

        var profilesRoot = Path.Combine(_tempRoot, "Profiles");
        Directory.CreateDirectory(Path.Combine(profilesRoot, "Bro"));
        File.WriteAllText(Path.Combine(profilesRoot, "directory.ini"),
            DirectoryIniCodec.Serialize(new DirectoryIniData(["Bro"], "Bro")));

        var bnDir = Path.Combine(_tempRoot, "RA3BattleNet");
        var bnDataDir = Path.Combine(bnDir, "RA3BattleNetData");
        Directory.CreateDirectory(bnDataDir);
        var bnExe = Path.Combine(bnDir, "Ra3.BattleNet.Desktop.exe");
        File.WriteAllText(bnExe, "stub");
        var bnSettingsPath = Path.Combine(bnDataDir, "Settings.json");
        var configuredPath = (bnGamePathOverride ?? gameDir) + "\\";
        File.WriteAllText(bnSettingsPath,
            $"{{\"GamePath\":\"{configuredPath.Replace("\\", "\\\\")}\",\"ConnectToCncOnline\":{(bnConnectToCncOnline ? "true" : "false")}}}");

        var bnInfo = new BattleNetClientInfo
        {
            InstallDir = bnDir,
            DesktopExePath = bnExe,
            SettingsJsonPath = bnSettingsPath,
            ConfiguredGamePath = configuredPath,
            ConnectToCncOnline = bnConnectToCncOnline,
            SettingsLastWriteUtc = new DateTimeOffset(File.GetLastWriteTimeUtc(bnSettingsPath), TimeSpan.Zero)
        };

        var install = new GameInstallation { RootPath = gameDir, Kind = InstallKind.Steam, DisplayName = "Steam" };
        return (install, profilesRoot, bnSettingsPath, bnInfo);
    }

    [Fact]
    public void ProfileService_SuggestDefaultProfileNameStripsOppositeNetworkSuffix()
    {
        Assert.Equal("BroCCO", ProfileService.SuggestDefaultProfileName("Bro", TargetNetwork.CncOnline));
        Assert.Equal("BroBN", ProfileService.SuggestDefaultProfileName("Bro", TargetNetwork.Ra3BattleNet));
        Assert.Equal("BroCCO", ProfileService.SuggestDefaultProfileName("BroBN", TargetNetwork.CncOnline));
        Assert.Equal("BroBN", ProfileService.SuggestDefaultProfileName("BroCCO", TargetNetwork.Ra3BattleNet));
    }

    [Fact]
    public void Diagnostics_FlagsRunningBattleNetAsCriticalForCncOnlineAndStopFixClearsIt()
    {
        var (install, profilesRoot, _, bnInfo) = CreateMockEnv();
        var fakeProcs = new FakeProcessController();
        fakeProcs.BattleNetProcesses.Add(new RunningProcessInfo(22632, "Ra3.BattleNet.Desktop", DateTimeOffset.UtcNow.AddMinutes(-5)));

        var engine = new DiagnosticsEngine(profilesRoot, Path.Combine(_tempRoot, "Vault"), fakeProcs, _ => bnInfo);
        var executor = new RepairExecutor(profilesRoot, Path.Combine(_tempRoot, "Vault"), fakeProcs);
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var settings = new DoctorSettings();

        var before = engine.RunCheckup(install, TargetNetwork.CncOnline, settings);
        var d12 = before.Issues.Single(i => i.Id == "D12_BN_RUNNING");
        Assert.Equal(DiagnosticSeverity.Critical, d12.Severity);
        Assert.Equal("stop_battlenet", d12.PrimaryFixId);
        Assert.True(d12.IsSafeForFixAll);

        var fixRes = executor.ExecuteFix(d12, install, TargetNetwork.CncOnline, settings, backups);
        Assert.True(fixRes.Success);
        Assert.Equal(1, fakeProcs.StopBattleNetCalls);

        var after = engine.RunCheckup(install, TargetNetwork.CncOnline, settings);
        Assert.Equal(DiagnosticSeverity.Healthy, after.Issues.Single(i => i.Id == "D12_BN_RUNNING").Severity);
    }

    [Fact]
    public void Diagnostics_FlagsStaleRunningBattleNetAndConnectToCcoFlagWhenTargetingBattleNet()
    {
        var (install, profilesRoot, bnSettingsPath, bnInfo) = CreateMockEnv(bnConnectToCncOnline: true);
        var fakeProcs = new FakeProcessController();
        // Process started BEFORE Settings.json was last written!
        fakeProcs.BattleNetProcesses.Add(new RunningProcessInfo(22632, "Ra3.BattleNet.Desktop", bnInfo.SettingsLastWriteUtc!.Value.AddMinutes(-4)));

        var engine = new DiagnosticsEngine(profilesRoot, Path.Combine(_tempRoot, "Vault"), fakeProcs, _ => bnInfo);
        var executor = new RepairExecutor(profilesRoot, Path.Combine(_tempRoot, "Vault"), fakeProcs);
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var settings = new DoctorSettings();

        var report = engine.RunCheckup(install, TargetNetwork.Ra3BattleNet, settings);

        var stale = report.Issues.Single(i => i.Id == "D12_BN_STALE");
        Assert.Equal(DiagnosticSeverity.Warning, stale.Severity);
        Assert.Equal("restart_battlenet", stale.PrimaryFixId);

        var ccoFlag = report.Issues.Single(i => i.Id == "D11_CCO_FLAG");
        Assert.Equal(DiagnosticSeverity.Warning, ccoFlag.Severity);
        Assert.Equal("disable_bn_cco_flag", ccoFlag.PrimaryFixId);

        Assert.True(executor.ExecuteFix(ccoFlag, install, TargetNetwork.Ra3BattleNet, settings, backups).Success);
        Assert.Contains("\"ConnectToCncOnline\":false", File.ReadAllText(bnSettingsPath));
        Assert.Equal(1, fakeProcs.StopBattleNetCalls);
    }

    [Fact]
    public void SwitchAndPlay_CncOnlineAutomaticallyStopsBackgroundBattleNetAndBlocksIfGameRunning()
    {
        var (install, profilesRoot, _, bnInfo) = CreateMockEnv();
        var fakeProcs = new FakeProcessController();
        fakeProcs.BattleNetProcesses.Add(new RunningProcessInfo(22632, "Ra3.BattleNet.Desktop", DateTimeOffset.UtcNow.AddMinutes(-5)));
        fakeProcs.GameProcesses.Add(new RunningProcessInfo(9999, "ra3_1.12.game", DateTimeOffset.UtcNow.AddMinutes(-1)));

        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var settings = new DoctorSettings();
        var switchSvc = new SwitchAndPlayService(
            new ProfileService(profilesRoot),
            new GpInfoVaultService(Path.Combine(_tempRoot, "Vault")),
            new MirrorService(fakeProcs),
            new RepairExecutor(profilesRoot, Path.Combine(_tempRoot, "Vault"), fakeProcs),
            fakeProcs,
            _ => bnInfo);

        // First: must refuse cleanly while ra3_1.12.game is running
        var blocked = switchSvc.Prepare(install, TargetNetwork.CncOnline, new SwitchOptions(), settings, backups);
        Assert.False(blocked.Success);
        Assert.Contains("currently running", blocked.Summary, StringComparison.OrdinalIgnoreCase);

        // Once game closes: must automatically stop background RA3 Battle.net so NativeDll.dll can't auto-inject!
        fakeProcs.GameProcesses.Clear();
        var ok = switchSvc.Prepare(install, TargetNetwork.CncOnline, new SwitchOptions(), settings, backups);
        Assert.True(ok.Success);
        Assert.Equal(1, fakeProcs.StopBattleNetCalls);
        Assert.Empty(fakeProcs.BattleNetProcesses);
        Assert.Contains("Closed background RA3 Battle.net", ok.Summary);
    }

    [Fact]
    public void MirrorService_StopsRunningBattleNetBeforeEditingSettingsJson()
    {
        var (install, _, bnSettingsPath, _) = CreateMockEnv();
        var fakeProcs = new FakeProcessController();
        fakeProcs.BattleNetProcesses.Add(new RunningProcessInfo(22632, "Ra3.BattleNet.Desktop", DateTimeOffset.UtcNow.AddMinutes(-5)));

        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var mirrorSvc = new MirrorService(fakeProcs);

        var status = mirrorSvc.CreateMirror(install, bnSettingsPath, includeDxvk: false, backups);
        Assert.True(status.IsActive);
        Assert.Equal(1, fakeProcs.StopBattleNetCalls);
        Assert.Empty(fakeProcs.BattleNetProcesses);
        Assert.Contains("Red Alert 3 - BattleNet", File.ReadAllText(bnSettingsPath));
    }
}
