using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;
using Xunit;

namespace RedAlertDoctor.Tests;

public class DiagnosticsMatrixTests : IDisposable
{
    private readonly string _tempRoot;

    public DiagnosticsMatrixTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "RADoctor_Diag_" + Guid.NewGuid().ToString("N")[..8]);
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

    private string CreateMockInstall(bool steam, bool withDsound, bool withWinmm = false, bool withPaul = false, bool withLaa = false, bool with1128Reset = false)
    {
        var dir = Path.Combine(_tempRoot, steam ? "SteamRA3" : "PortableRA3");
        Directory.CreateDirectory(Path.Combine(dir, "Data"));
        File.WriteAllText(Path.Combine(dir, "RA3.exe"), "stub");
        File.WriteAllText(Path.Combine(dir, "RA3_english_1.12.SkuDef"), "set-exe Data\\RA3_1.12.game\r\n");

        var pe = new byte[0x200];
        pe[0] = (byte)'M'; pe[1] = (byte)'Z';
        BitConverter.GetBytes(0x80).CopyTo(pe, 0x3C);
        pe[0x80] = (byte)'P'; pe[0x81] = (byte)'E';
        BitConverter.GetBytes((ushort)(withLaa ? 0x0123 : 0x0103)).CopyTo(pe, 0x96);
        File.WriteAllBytes(Path.Combine(dir, "Data", "ra3_1.12.game"), pe);

        if (steam)
        {
            File.WriteAllText(Path.Combine(dir, "steam_appid.txt"), "17480");
            File.WriteAllText(Path.Combine(dir, "Data", "steam_api.dll"), "stub");
        }
        if (withDsound)
        {
            File.WriteAllText(Path.Combine(dir, "Data", "dsound.dll"), "TACITUS");
            File.WriteAllText(Path.Combine(dir, "Data", "Tacitus.ini"), "[MISC]\r\nTacitusEnabled = true\r\n[NETWORK]\r\nEnableOnlineCCO = true\r\n");
        }
        if (withWinmm)
            File.WriteAllText(Path.Combine(dir, "Data", "winmm.dll"), "PROXY");
        if (withPaul)
            File.WriteAllText(Path.Combine(dir, "Data", "paul.dll"), "SECUROM");
        if (with1128Reset)
        {
            Directory.CreateDirectory(Path.Combine(dir, "CommunityPatch"));
            File.WriteAllText(Path.Combine(dir, "CommunityPatch", "RA3_.SkuDef"), "add-big patch.big\r\n");
            File.WriteAllText(Path.Combine(dir, "RA3_english_1.13.SkuDef"), "set-exe Data\\RA3_1.13.game\r\nadd-config RA3_english_1.12.SkuDef\r\n");
        }
        return dir;
    }

    [Fact]
    public void Diagnostics_SameFolderGivesOppositeDsoundDiagnosisForCcoVsBattleNet()
    {
        var dir = CreateMockInstall(steam: true, withDsound: true);
        var install = new GameInstallation { RootPath = dir, Kind = InstallKind.Steam, DisplayName = "Steam" };
        var profilesRoot = Path.Combine(_tempRoot, "Profiles");
        var engine = new DiagnosticsEngine(profilesRoot, Path.Combine(_tempRoot, "Vault"));
        var settings = new DoctorSettings();

        var ccoReport = engine.RunCheckup(install, TargetNetwork.CncOnline, settings);
        var bnReport = engine.RunCheckup(install, TargetNetwork.Ra3BattleNet, settings);

        var ccoD1 = ccoReport.Issues.Single(i => i.Id == "D1");
        var bnD1 = bnReport.Issues.Single(i => i.Id == "D1");

        Assert.Equal(DiagnosticSeverity.Healthy, ccoD1.Severity);
        Assert.Equal(DiagnosticSeverity.Critical, bnD1.Severity);
        Assert.Equal("disable_dsound", bnD1.PrimaryFixId);
    }

    [Fact]
    public void Diagnostics_WithActiveMirrorInspectsMirrorAndSwitchLeavesPrimaryDsoundAlone()
    {
        var dir = CreateMockInstall(steam: true, withDsound: true);
        var install = new GameInstallation { RootPath = dir, Kind = InstallKind.Steam, DisplayName = "Steam" };
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var noOpProcs = new FakeProcessController();
        var mirrorSvc = new MirrorService(noOpProcs);
        mirrorSvc.CreateMirror(install, battleNetSettingsPath: null, includeDxvk: false, backups);

        var profilesRoot = Path.Combine(_tempRoot, "Profiles");
        Directory.CreateDirectory(Path.Combine(profilesRoot, "Bro"));
        File.WriteAllText(Path.Combine(profilesRoot, "directory.ini"),
            DirectoryIniCodec.Serialize(new DirectoryIniData(["Bro"], "Bro")));

        var engine = new DiagnosticsEngine(profilesRoot, Path.Combine(_tempRoot, "Vault"), noOpProcs, _ => null);
        var settings = new DoctorSettings();

        // Battle.net diagnostics must inspect the clean mirror (D1 Healthy, D6 LAA Healthy!)
        var bnReport = engine.RunCheckup(install, TargetNetwork.Ra3BattleNet, settings);
        Assert.True(bnReport.UsingZeroConflictMirror);
        Assert.Equal(DiagnosticSeverity.Healthy, bnReport.Issues.Single(i => i.Id == "D1").Severity);
        Assert.Equal(DiagnosticSeverity.Healthy, bnReport.Issues.Single(i => i.Id == "D6").Severity);

        // SwitchAndPlay for Battle.net must NOT disable primary folder's dsound.dll! (Review Focus #3)
        var switchSvc = new SwitchAndPlayService(
            new ProfileService(profilesRoot),
            new GpInfoVaultService(Path.Combine(_tempRoot, "Vault")),
            mirrorSvc,
            processController: noOpProcs,
            battleNetFinder: _ => null);

        var result = switchSvc.Prepare(install, TargetNetwork.Ra3BattleNet, new SwitchOptions(), settings, backups);
        Assert.True(result.Success);
        Assert.True(File.Exists(Path.Combine(dir, "Data", "dsound.dll"))); // Still active for C&C:Online!
    }

    [Fact]
    public void Diagnostics_NonSteamInstallWithPaulDllSkipsSteamOnlyWarnings()
    {
        var dir = CreateMockInstall(steam: false, withDsound: true, withPaul: true);
        var install = new GameInstallation { RootPath = dir, Kind = InstallKind.EaAppOrRetail, DisplayName = "Portable" };
        var engine = new DiagnosticsEngine(Path.Combine(_tempRoot, "Profiles"), Path.Combine(_tempRoot, "Vault"));

        var report = engine.RunCheckup(install, TargetNetwork.CncOnline, new DoctorSettings());

        // On non-Steam install, paul.dll must NOT trigger a Steam SecuROM warning, and Steam Cloud must not flag
        Assert.DoesNotContain(report.Issues, i => i.Id == "D4_PAUL" && i.Severity == DiagnosticSeverity.Warning);
        Assert.DoesNotContain(report.Issues, i => i.Id == "D10_CLOUD" && i.Severity >= DiagnosticSeverity.Warning);
        // Never nag players about CD-Keys (Steam Ultimate Collection uses %CDKEY% placeholder and non-Steam copies don't want DRM policing)
        Assert.DoesNotContain(report.Issues, i => i.Id == "D4_ERGC");
    }

    [Fact]
    public void Diagnostics_NeverEmitsMissingCdKeyWarningOnSteamUltimateCollection()
    {
        var dir = CreateMockInstall(steam: true, withDsound: true);
        var install = new GameInstallation { RootPath = dir, Kind = InstallKind.Steam, DisplayName = "Steam UC" };
        var engine = new DiagnosticsEngine(Path.Combine(_tempRoot, "Profiles"), Path.Combine(_tempRoot, "Vault"));

        foreach (var net in new[] { TargetNetwork.CncOnline, TargetNetwork.Ra3BattleNet, TargetNetwork.OfflineGeneral })
        {
            var report = engine.RunCheckup(install, net, new DoctorSettings());
            Assert.DoesNotContain(report.Issues, i => i.Id == "D4_ERGC");
        }
    }

    [Fact]
    public void RepairExecutor_FixesDuplicateProxy1128ResetAndLaaSafely()
    {
        var dir = CreateMockInstall(steam: true, withDsound: true, withWinmm: true, withLaa: false, with1128Reset: true);
        var install = new GameInstallation { RootPath = dir, Kind = InstallKind.Steam, DisplayName = "Steam" };
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var profilesRoot = Path.Combine(_tempRoot, "Profiles");
        var engine = new DiagnosticsEngine(profilesRoot, Path.Combine(_tempRoot, "Vault"));
        var executor = new RepairExecutor(profilesRoot, Path.Combine(_tempRoot, "Vault"));
        var settings = new DoctorSettings();

        var report = engine.RunCheckup(install, TargetNetwork.CncOnline, settings);

        var d2 = report.Issues.Single(i => i.Id == "D2");
        Assert.Equal(DiagnosticSeverity.Critical, d2.Severity);
        Assert.True(executor.ExecuteFix(d2, install, TargetNetwork.CncOnline, settings, backups).Success);
        Assert.False(File.Exists(Path.Combine(dir, "Data", "winmm.dll")));

        var d5 = report.Issues.Single(i => i.Id == "D5_1128");
        Assert.Equal(DiagnosticSeverity.Warning, d5.Severity);
        Assert.True(executor.ExecuteFix(d5, install, TargetNetwork.CncOnline, settings, backups).Success);
        Assert.Contains("CommunityPatch\\RA3_.SkuDef", File.ReadAllText(Path.Combine(dir, "RA3_english_1.13.SkuDef")));

        var d6 = report.Issues.Single(i => i.Id == "D6");
        Assert.True(executor.ExecuteFix(d6, install, TargetNetwork.CncOnline, settings, backups).Success);
        Assert.True(PeLaaPatcher.IsLargeAddressAware(Path.Combine(dir, "Data", "ra3_1.12.game")));
    }
}
