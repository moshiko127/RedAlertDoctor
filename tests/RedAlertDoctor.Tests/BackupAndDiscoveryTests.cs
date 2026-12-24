using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;
using Xunit;

namespace RedAlertDoctor.Tests;

public class BackupAndDiscoveryTests : IDisposable
{
    private readonly string _tempRoot;

    public BackupAndDiscoveryTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "RADoctor_Test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    [Fact]
    public void BackupService_RestoresModifiedFilesAndDeletesCreatedFiles()
    {
        var backupRoot = Path.Combine(_tempRoot, "Backups");
        var gameDir = Path.Combine(_tempRoot, "Game");
        Directory.CreateDirectory(gameDir);

        var existingFile = Path.Combine(gameDir, "Options.ini");
        var createdFile = Path.Combine(gameDir, "RA3_english_1.14.SkuDef");
        File.WriteAllText(existingFile, "Resolution = 1920 1080\r\n");

        var backups = new BackupService(backupRoot);
        var tx = backups.BeginTransaction("fix_test", "Modify Options and create 1.14 SkuDef", BackupCategory.StabilityFixes);
        backups.BackupFile(tx, existingFile);
        backups.RecordCreatedFile(tx, createdFile);

        File.WriteAllText(existingFile, "Resolution = 800 600\r\n");
        File.WriteAllText(createdFile, "set-exe Data\\RA3_1.12.game\r\n");
        backups.Commit(tx);

        Assert.Single(backups.ListTransactions());

        backups.RestoreTransaction(tx.Id);

        Assert.Equal("Resolution = 1920 1080\r\n", File.ReadAllText(existingFile));
        Assert.False(File.Exists(createdFile));
    }

    [Fact]
    public void BackupService_SelectiveCategoryRollbackLeavesOtherCategoriesIntact()
    {
        var backupRoot = Path.Combine(_tempRoot, "Backups");
        var dir = Path.Combine(_tempRoot, "Work");
        Directory.CreateDirectory(dir);

        var dsound = Path.Combine(dir, "dsound.dll");
        var profileData = Path.Combine(dir, "ProfileData.ini");
        File.WriteAllText(dsound, "ORIGINAL_DSOUND");
        File.WriteAllText(profileData, "PPK = 8171152711423288821\r\n");

        var backups = new BackupService(backupRoot);

        // Category 1: NetworkFiles (should be reverted)
        var tx1 = backups.BeginTransaction("disable_dsound", "Disable dsound", BackupCategory.NetworkFiles);
        backups.BackupFile(tx1, dsound);
        var dsoundDisabled = dsound + ".disabled";
        backups.RecordCreatedFile(tx1, dsoundDisabled);
        File.Move(dsound, dsoundDisabled);
        backups.Commit(tx1);

        // Category 2: ProfilesAndCampaign (should NOT be reverted when rolling back only NetworkFiles)
        var tx2 = backups.BeginTransaction("unlock_campaign", "Unlock 27 missions", BackupCategory.ProfilesAndCampaign);
        backups.BackupFile(tx2, profileData);
        File.WriteAllText(profileData, "PPK = 974094882400121WWW1\r\n");
        backups.Commit(tx2);

        backups.RestoreCategory(BackupCategory.NetworkFiles);

        Assert.True(File.Exists(dsound));
        Assert.Equal("ORIGINAL_DSOUND", File.ReadAllText(dsound));
        Assert.False(File.Exists(dsoundDisabled));
        Assert.Equal("PPK = 974094882400121WWW1\r\n", File.ReadAllText(profileData));
    }

    [Fact]
    public void InstallationDiscovery_DistinguishesSteamFromRetailAndPairsMirror()
    {
        var steamDir = Path.Combine(_tempRoot, "SteamRA3");
        Directory.CreateDirectory(Path.Combine(steamDir, "Data"));
        File.WriteAllText(Path.Combine(steamDir, "RA3.exe"), "stub");
        File.WriteAllText(Path.Combine(steamDir, "steam_appid.txt"), "17480");
        File.WriteAllText(Path.Combine(steamDir, "Data", "ra3_1.12.game"), "stub");

        var retailDir = Path.Combine(_tempRoot, "PortableRA3");
        Directory.CreateDirectory(Path.Combine(retailDir, "Data"));
        File.WriteAllText(Path.Combine(retailDir, "RA3.exe"), "stub");
        File.WriteAllText(Path.Combine(retailDir, "Data", "ra3_1.12.game"), "stub");

        var mirrorDir = Path.Combine(_tempRoot, "Red Alert 3 - BattleNet");
        Directory.CreateDirectory(Path.Combine(mirrorDir, "Data"));
        File.WriteAllText(Path.Combine(mirrorDir, "RA3.exe"), "stub");
        File.WriteAllText(Path.Combine(mirrorDir, ".redalertdoctor-mirror.json"),
            System.Text.Json.JsonSerializer.Serialize(new MirrorMarker(steamDir, DateTimeOffset.UtcNow)));

        var discovery = new InstallationDiscoveryService();
        var steamInstall = discovery.ValidateFolder(steamDir);
        var retailInstall = discovery.ValidateFolder(retailDir);

        Assert.NotNull(steamInstall);
        Assert.Equal(InstallKind.Steam, steamInstall!.Kind);
        Assert.Equal(mirrorDir, steamInstall.PairedBattleNetMirrorPath);

        Assert.NotNull(retailInstall);
        Assert.Equal(InstallKind.EaAppOrRetail, retailInstall!.Kind);
        Assert.Null(retailInstall.PairedBattleNetMirrorPath);
    }
}
