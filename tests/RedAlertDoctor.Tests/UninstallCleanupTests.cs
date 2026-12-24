using RedAlertDoctor.Core.Models;
using RedAlertDoctor.Core.Services;
using Xunit;

namespace RedAlertDoctor.Tests;

public class UninstallCleanupTests : IDisposable
{
    private readonly string _tempRoot;

    public UninstallCleanupTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "RADoctor_Uninst_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    [Fact]
    public void SelectiveUninstall_DefaultSelectionRestoresNetworkFilesWhileKeepingProfilesAndCampaignUnlocks()
    {
        var appData = Path.Combine(_tempRoot, "AppData");
        var backups = new BackupService(Path.Combine(appData, "Backups"));
        var settingsSvc = new DoctorSettingsService(appData);
        settingsSvc.Save(new DoctorSettings());

        var gameData = Path.Combine(_tempRoot, "GameData");
        Directory.CreateDirectory(gameData);
        var dsound = Path.Combine(gameData, "dsound.dll");
        var profileData = Path.Combine(gameData, "ProfileData.ini");
        File.WriteAllText(dsound, "ORIG_TACITUS");
        File.WriteAllText(profileData, "PPK = 8171152711423288821\r\n");

        // Record a NetworkFiles change (dsound disabled)
        var txNet = backups.BeginTransaction("disable_dsound", "Disable dsound", BackupCategory.NetworkFiles);
        backups.BackupFile(txNet, dsound);
        backups.RecordCreatedFile(txNet, dsound + ".disabled");
        File.Move(dsound, dsound + ".disabled");
        backups.Commit(txNet);

        // Record a ProfilesAndCampaign change (27 missions unlocked)
        var txCamp = backups.BeginTransaction("unlock_campaign", "Unlock 27", BackupCategory.ProfilesAndCampaign);
        backups.BackupFile(txCamp, profileData);
        File.WriteAllText(profileData, "PPK = 974094882400121WWW1\r\n");
        backups.Commit(txCamp);

        var cleanup = new UninstallCleanupService(
            backups,
            settingsSvc,
            new MirrorService(new FakeProcessController()),
            installDiscoverer: _ => [],
            battleNetFinder: _ => null,
            shortcutSvc: new ShortcutService(Path.Combine(_tempRoot, "Desktop")));
        var inv = cleanup.Inspect();
        Assert.Equal(1, inv.NetworkFileTransactions);
        Assert.Equal(1, inv.ProfileAndCampaignTransactions);

        // Execute with default selection: RestoreNetworkFiles=true, RevertProfilesAndCampaign=false, DeleteDoctorAppData=true
        var summary = cleanup.Execute(new UninstallSelection());

        Assert.True(summary.Success);
        Assert.True(File.Exists(dsound));
        Assert.False(File.Exists(dsound + ".disabled"));
        Assert.Equal("PPK = 974094882400121WWW1\r\n", File.ReadAllText(profileData)); // Kept by default!
        Assert.False(Directory.Exists(appData)); // AppData cleaned up!
    }
}
