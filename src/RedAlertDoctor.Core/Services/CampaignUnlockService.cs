using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class CampaignUnlockService
{
    private readonly string _profilesRoot;

    public static readonly string[] AllCampaignMovies =
    [
        "EALogoMovie",
        "AFS01", "AFS02", "AFS03", "AFS04", "AFS05", "AFS06", "AFS07", "AFS08", "AFS09", "AFS10",
        "JFS01", "JFS02", "JFS03", "JFS04", "JFS05", "JFS06", "JFS07", "JFS08", "JFS09", "JFS10",
        "SFS00", "SFS00b", "SFS01", "SFS02", "SFS03", "SFS04", "SFS05", "SFS06", "SFS07", "SFS08", "SFS09", "SFS10",
        "A01MM01", "A01MM02", "A02MM01", "A03MM01", "A03MM02", "A04MM01", "A06MM01", "A06MM02", "A07MM01", "A08MM01", "A08MM02",
        "J02MM01", "J03MM01", "J04MM01", "J09MM01",
        "S04MM01", "S08MM01", "S08MM02"
    ];

    public CampaignUnlockService(string? profilesRoot = null)
    {
        _profilesRoot = profilesRoot ?? ProfileService.ResolveDefaultProfilesRoot();
    }

    public CampaignProgress GetProgress(string profileFolderPath)
    {
        var path = Path.Combine(profileFolderPath, "ProfileData.ini");
        if (!File.Exists(path))
            return new CampaignProgress(0, 0, 0, false);

        var ppk = PpkCodec.ExtractPpkValue(File.ReadAllText(path));
        if (string.IsNullOrWhiteSpace(ppk))
            return new CampaignProgress(0, 0, 0, false);

        try
        {
            var decoded = PpkCodec.Decode(ppk);
            return new CampaignProgress(decoded.Allied, decoded.Empire, decoded.Soviet, true);
        }
        catch (FormatException)
        {
            return new CampaignProgress(0, 0, 0, false);
        }
    }

    public CampaignProgress UnlockAll27Missions(string profileName, bool includeMovies, BackupService backups)
    {
        var folder = Path.Combine(_profilesRoot, profileName);
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException($"Profile folder not found: {folder}");

        var profileDataPath = Path.Combine(folder, "ProfileData.ini");
        var moviesPath = Path.Combine(folder, "movies.ini");

        var tx = backups.BeginTransaction(
            $"unlock_campaign_{profileName}",
            $"Unlock all 27 campaign missions for profile '{profileName}'",
            BackupCategory.ProfilesAndCampaign);

        backups.BackupFile(tx, profileDataPath);
        if (includeMovies)
            backups.BackupFile(tx, moviesPath);

        string? existingPpk = File.Exists(profileDataPath)
            ? PpkCodec.ExtractPpkValue(File.ReadAllText(profileDataPath))
            : null;

        string newPpk = PpkCodec.UnlockAllCampaigns(existingPpk);
        NetworkMaintenanceService.ClearReadOnlyIfSet(profileDataPath);
        File.WriteAllText(profileDataPath, PpkCodec.FormatProfileDataIni(newPpk));

        if (includeMovies)
        {
            var existingMovies = File.Exists(moviesPath)
                ? File.ReadAllLines(moviesPath).Select(l => l.Trim()).Where(l => l.Length > 0).ToList()
                : new List<string>();
            var set = new HashSet<string>(existingMovies, StringComparer.OrdinalIgnoreCase);
            foreach (var mv in AllCampaignMovies)
            {
                if (set.Add(mv))
                    existingMovies.Add(mv);
            }
            existingMovies.Sort(StringComparer.OrdinalIgnoreCase);
            NetworkMaintenanceService.ClearReadOnlyIfSet(moviesPath);
            File.WriteAllText(moviesPath, string.Join("\r\n", existingMovies) + "\r\n");
        }

        backups.Commit(tx);

        var verified = GetProgress(folder);
        if (!verified.IsAllUnlocked)
            throw new InvalidOperationException("Post-write verification of unlocked PPK failed.");

        return verified;
    }

    public bool RestoreCampaignProgress(string profileName, BackupService backups)
    {
        var tx = backups.ListTransactions(includeRestored: false)
            .FirstOrDefault(t => t.ActionId.Equals($"unlock_campaign_{profileName}", StringComparison.OrdinalIgnoreCase));
        if (tx is null) return false;

        backups.RestoreTransaction(tx.Id);
        return true;
    }
}
