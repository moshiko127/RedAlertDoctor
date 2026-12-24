using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;
using Xunit;

namespace RedAlertDoctor.Tests;

public class ProfileAndMirrorTests : IDisposable
{
    private readonly string _tempRoot;

    public ProfileAndMirrorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "RADoctor_PM_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            // Clean any junctions safely before deleting temp root
            var mirror = Path.Combine(_tempRoot, InstallationDiscoveryService.DefaultMirrorFolderName);
            if (Directory.Exists(mirror))
                MirrorService.DeleteDirectoryWithJunctionsSafely(mirror);
            Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void ProfileService_CreatesNetworkProfileInheritingGraphicsHotkeysCampaignAndExcludingLogin()
    {
        var profilesRoot = Path.Combine(_tempRoot, "Profiles");
        var broDir = Path.Combine(profilesRoot, "Bro");
        Directory.CreateDirectory(Path.Combine(broDir, "Online Files"));
        Directory.CreateDirectory(Path.Combine(broDir, "RankCache"));

        File.WriteAllText(Path.Combine(profilesRoot, "directory.ini"),
            DirectoryIniCodec.Serialize(new DirectoryIniData(["Bro"], "Bro")));
        File.WriteAllText(Path.Combine(broDir, "Options.ini"),
            "Resolution = 1920 1080\r\nTextureQualityLOD = High\r\nFirewallPortOverride = 12345\r\nGameSpyIPAddress = 10.0.0.8\r\nAutomaticLogin = yes\r\n");
        File.WriteAllText(Path.Combine(broDir, "hotkeys.ini"), "Hotkey1 = A\r\n");
        File.WriteAllText(Path.Combine(broDir, "movies.ini"), "AFS01\r\n");
        File.WriteAllText(Path.Combine(broDir, "ProfileData.ini"), "PPK = 974094882400121WO;1\r\n");
        File.WriteAllText(Path.Combine(broDir, "GameSpyLogin.ini"), "secret_login_data\r\n");
        File.WriteAllText(Path.Combine(broDir, "Online Files", "CustomPref432972.ini"), "online_pref");

        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var settings = new DoctorSettings();
        var svc = new ProfileService(profilesRoot);

        var createdName = svc.EnsureNetworkProfile(TargetNetwork.Ra3BattleNet, null, inheritCampaign: true, settings, backups);

        Assert.Equal("BroBN", createdName);
        Assert.Equal("BroBN", settings.BattleNetProfile);

        var bnDir = Path.Combine(profilesRoot, "BroBN");
        Assert.True(Directory.Exists(bnDir));
        Assert.True(File.Exists(Path.Combine(bnDir, "Options.ini")));
        Assert.True(File.Exists(Path.Combine(bnDir, "hotkeys.ini")));
        Assert.True(File.Exists(Path.Combine(bnDir, "ProfileData.ini")));
        Assert.False(File.Exists(Path.Combine(bnDir, "GameSpyLogin.ini")));
        Assert.False(Directory.Exists(Path.Combine(bnDir, "Online Files")));

        var bnOptions = File.ReadAllText(Path.Combine(bnDir, "Options.ini"));
        Assert.Contains("Resolution = 1920 1080", bnOptions);
        Assert.DoesNotContain("FirewallPortOverride", bnOptions);
        Assert.Contains("GameSpyIPAddress = 0.0.0.0", bnOptions);

        var dirData = DirectoryIniCodec.Parse(File.ReadAllText(Path.Combine(profilesRoot, "directory.ini")));
        Assert.Contains("BroBN", dirData.Profiles);
        Assert.Equal("BroBN", dirData.CurrentProfile);
    }

    [Fact]
    public void CampaignUnlockService_UnlocksAll27MissionsAndMoviesAndRestoresCleanly()
    {
        var profilesRoot = Path.Combine(_tempRoot, "Profiles");
        var pDir = Path.Combine(profilesRoot, "FreshUser");
        Directory.CreateDirectory(pDir);
        File.WriteAllText(Path.Combine(pDir, "ProfileData.ini"), "PPK = 8171152711423288821\r\n");
        File.WriteAllText(Path.Combine(pDir, "movies.ini"), "EALogoMovie\r\n");

        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var unlockSvc = new CampaignUnlockService(profilesRoot);

        var before = unlockSvc.GetProgress(pDir);
        Assert.Equal(0, before.TotalUnlocked);

        var after = unlockSvc.UnlockAll27Missions("FreshUser", includeMovies: true, backups);
        Assert.True(after.IsAllUnlocked);
        Assert.Equal(27, after.TotalUnlocked);

        var movies = File.ReadAllText(Path.Combine(pDir, "movies.ini"));
        Assert.Contains("AFS10", movies);
        Assert.Contains("JFS10", movies);
        Assert.Contains("SFS10", movies);

        unlockSvc.RestoreCampaignProgress("FreshUser", backups);
        var restored = unlockSvc.GetProgress(pDir);
        Assert.Equal(0, restored.TotalUnlocked);
    }

    [Fact]
    public void MirrorService_CreatesDenylistNtfsMirrorAndRevertNeverTouchesSourceFiles()
    {
        var sourceDir = Path.Combine(_tempRoot, "Command and Conquer Red Alert 3");
        Directory.CreateDirectory(Path.Combine(sourceDir, "Data", "Data"));
        Directory.CreateDirectory(Path.Combine(sourceDir, "Movies"));
        Directory.CreateDirectory(Path.Combine(sourceDir, "CommunityPatch"));

        File.WriteAllText(Path.Combine(sourceDir, "RA3.exe"), "RA3_LAUNCHER");
        File.WriteAllText(Path.Combine(sourceDir, "steam_appid.txt"), "17480");
        File.WriteAllText(Path.Combine(sourceDir, "RA3_english_1.12.SkuDef"), "set-exe Data\\RA3_1.12.game\r\n");
        File.WriteAllText(Path.Combine(sourceDir, "RA3_english_1.13.SkuDef"), "set-exe Data\\RA3_1.12.game\r\nadd-config CommunityPatch\\RA3_.SkuDef\r\n");
        File.WriteAllText(Path.Combine(sourceDir, "d3d9.dll"), "DXVK");
        File.WriteAllText(Path.Combine(sourceDir, "Movies", "intro.vp6"), "MOVIE_DATA");
        File.WriteAllText(Path.Combine(sourceDir, "CommunityPatch", "RA3_.SkuDef"), "add-big patch.big\r\n");

        // Write a minimal valid PE for ra3_1.12.game (LAA initially OFF)
        var pe = new byte[0x200];
        pe[0] = (byte)'M'; pe[1] = (byte)'Z';
        BitConverter.GetBytes(0x80).CopyTo(pe, 0x3C);
        pe[0x80] = (byte)'P'; pe[0x81] = (byte)'E';
        BitConverter.GetBytes((ushort)0x0103).CopyTo(pe, 0x96);
        File.WriteAllBytes(Path.Combine(sourceDir, "Data", "ra3_1.12.game"), pe);
        File.WriteAllText(Path.Combine(sourceDir, "Data", "ra3_1.13.game"), "113_BIN");
        File.WriteAllText(Path.Combine(sourceDir, "Data", "Core12.big"), "BIG_ARCHIVE_CONTENT");
        File.WriteAllText(Path.Combine(sourceDir, "Data", "steam_api.dll"), "STEAM_API");
        File.WriteAllText(Path.Combine(sourceDir, "Data", "dsound.dll"), "TACITUS_DLL");
        File.WriteAllText(Path.Combine(sourceDir, "Data", "Tacitus.ini"), "[NETWORK]\r\nEnableOnlineCCO = true\r\n");
        File.WriteAllText(Path.Combine(sourceDir, "Data", "winmm.dll"), "PROXY_DLL");
        File.WriteAllText(Path.Combine(sourceDir, "Data", "Data", "cursor.ani"), "CURSOR");

        var bnSettingsPath = Path.Combine(_tempRoot, "BN", "Settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(bnSettingsPath)!);
        File.WriteAllText(bnSettingsPath, "{\"GamePath\":\"" + sourceDir.Replace("\\", "\\\\") + "\\\\\",\"Language\":\"en\"}");

        var install = new GameInstallation { RootPath = sourceDir, Kind = InstallKind.Steam, DisplayName = "Test" };
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));
        var mirrorSvc = new MirrorService(new FakeProcessController());

        var status = mirrorSvc.CreateMirror(install, bnSettingsPath, includeDxvk: false, backups);

        Assert.True(status.IsActive);
        Assert.NotNull(status.MirrorPath);
        var mirrorPath = status.MirrorPath!;

        // Verify included vs excluded
        Assert.True(File.Exists(Path.Combine(mirrorPath, "RA3.exe")));
        Assert.True(File.Exists(Path.Combine(mirrorPath, "steam_appid.txt")));
        Assert.True(File.Exists(Path.Combine(mirrorPath, "RA3_english_1.12.SkuDef")));
        Assert.True(File.Exists(Path.Combine(mirrorPath, "Data", "Core12.big")));
        Assert.True(File.Exists(Path.Combine(mirrorPath, "Data", "steam_api.dll")));
        Assert.True(File.Exists(Path.Combine(mirrorPath, "Movies", "intro.vp6")));
        Assert.True(PeLaaPatcher.IsLargeAddressAware(Path.Combine(mirrorPath, "Data", "ra3_1.12.game")));
        Assert.False(PeLaaPatcher.IsLargeAddressAware(Path.Combine(sourceDir, "Data", "ra3_1.12.game"))); // Source untouched!

        Assert.False(File.Exists(Path.Combine(mirrorPath, "Data", "dsound.dll")));
        Assert.False(File.Exists(Path.Combine(mirrorPath, "Data", "Tacitus.ini")));
        Assert.False(File.Exists(Path.Combine(mirrorPath, "Data", "winmm.dll")));
        Assert.False(File.Exists(Path.Combine(mirrorPath, "Data", "ra3_1.13.game")));
        Assert.False(File.Exists(Path.Combine(mirrorPath, "RA3_english_1.13.SkuDef")));
        Assert.False(Directory.Exists(Path.Combine(mirrorPath, "CommunityPatch")));
        Assert.False(File.Exists(Path.Combine(mirrorPath, "d3d9.dll")));

        Assert.Contains("Red Alert 3 - BattleNet", File.ReadAllText(bnSettingsPath));

        // Revert mirror and verify ZERO source files were harmed (Review Focus #1!)
        mirrorSvc.RevertMirror(install, bnSettingsPath, backups);

        Assert.False(Directory.Exists(mirrorPath));
        Assert.True(File.Exists(Path.Combine(sourceDir, "Movies", "intro.vp6")));
        Assert.Equal("MOVIE_DATA", File.ReadAllText(Path.Combine(sourceDir, "Movies", "intro.vp6")));
        Assert.True(File.Exists(Path.Combine(sourceDir, "Data", "Core12.big")));
        Assert.Equal("BIG_ARCHIVE_CONTENT", File.ReadAllText(Path.Combine(sourceDir, "Data", "Core12.big")));
        Assert.True(File.Exists(Path.Combine(sourceDir, "Data", "Data", "cursor.ani")));
        Assert.Contains("Command and Conquer Red Alert 3", File.ReadAllText(bnSettingsPath));
    }

    [Fact]
    public void GpInfoVault_SwapsPerNetworkWithoutLosingEitherCache()
    {
        var dataDir = Path.Combine(_tempRoot, "Data");
        Directory.CreateDirectory(dataDir);
        var gpPath = Path.Combine(dataDir, "gp.info");
        File.WriteAllText(gpPath, "[432972]\nnick=CCOPlayer\n");

        var vault = new GpInfoVaultService(Path.Combine(_tempRoot, "Vault"));
        var backups = new BackupService(Path.Combine(_tempRoot, "Backups"));

        // First record CCO, then switch to BN -> gp.info cleared cleanly for BN
        vault.SwapForNetwork(dataDir, TargetNetwork.CncOnline, backups);
        vault.SwapForNetwork(dataDir, TargetNetwork.Ra3BattleNet, backups);
        Assert.False(File.Exists(gpPath));

        // Simulate BN writing its own gp.info
        File.WriteAllText(gpPath, "[16799]\nnick=BNPlayer\n");

        // Switch back to CCO -> CCO gp.info restored!
        vault.SwapForNetwork(dataDir, TargetNetwork.CncOnline, backups);
        Assert.Contains("CCOPlayer", File.ReadAllText(gpPath));

        // Switch back to BN -> BN gp.info restored!
        vault.SwapForNetwork(dataDir, TargetNetwork.Ra3BattleNet, backups);
        Assert.Contains("BNPlayer", File.ReadAllText(gpPath));
    }
}
