using Microsoft.Win32;
using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class ProfileService
{
    private readonly string _profilesRoot;
    private readonly CampaignUnlockService _campaignSvc;

    public ProfileService(string? profilesRoot = null)
    {
        _profilesRoot = profilesRoot ?? ResolveDefaultProfilesRoot();
        _campaignSvc = new CampaignUnlockService(_profilesRoot);
    }

    public string ProfilesRoot => _profilesRoot;
    public string DirectoryIniPath => Path.Combine(_profilesRoot, "directory.ini");

    public static string ResolveDefaultProfilesRoot()
    {
        string leaf = "Red Alert 3";
        string folder = "Profiles";
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\Electronic Arts\Electronic Arts\Red Alert 3", false);
            var u = key?.GetValue("UserDataLeafName")?.ToString();
            var p = key?.GetValue("ProfileFolderName")?.ToString();
            if (!string.IsNullOrWhiteSpace(u)) leaf = u;
            if (!string.IsNullOrWhiteSpace(p)) folder = p;
        }
        catch { }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), leaf, folder);
    }

    public List<ProfileInfo> LoadProfiles(DoctorSettings? settings = null)
    {
        var result = new List<ProfileInfo>();
        if (!Directory.Exists(_profilesRoot))
            return result;

        var dirData = File.Exists(DirectoryIniPath)
            ? DirectoryIniCodec.Parse(File.ReadAllText(DirectoryIniPath))
            : new DirectoryIniData([], "");

        var allNames = new List<string>(dirData.Profiles);
        foreach (var sub in Directory.EnumerateDirectories(_profilesRoot))
        {
            var name = Path.GetFileName(sub);
            if (!allNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                allNames.Add(name);
        }

        foreach (var name in allNames)
        {
            var folder = Path.Combine(_profilesRoot, name);
            if (!Directory.Exists(folder)) continue;

            var info = new ProfileInfo
            {
                Name = name,
                FolderPath = folder,
                IsActive = name.Equals(dirData.CurrentProfile, StringComparison.OrdinalIgnoreCase),
                Campaign = _campaignSvc.GetProgress(folder),
                NetworkTag = GetNetworkTag(name, settings),
                Resolution = ReadResolution(folder)
            };
            result.Add(info);
        }

        return result;
    }

    public string GetCurrentProfileName()
    {
        if (!File.Exists(DirectoryIniPath)) return string.Empty;
        return DirectoryIniCodec.Parse(File.ReadAllText(DirectoryIniPath)).CurrentProfile;
    }

    public void SetActiveProfile(string profileName, BackupService backups)
    {
        Directory.CreateDirectory(_profilesRoot);
        var tx = backups.BeginTransaction($"switch_profile_{profileName}", $"Switch active RA3 profile to {profileName}", BackupCategory.ProfilesAndCampaign);
        backups.BackupFile(tx, DirectoryIniPath);

        var dirData = File.Exists(DirectoryIniPath)
            ? DirectoryIniCodec.Parse(File.ReadAllText(DirectoryIniPath))
            : new DirectoryIniData([], "");

        if (!dirData.Profiles.Contains(profileName, StringComparer.OrdinalIgnoreCase))
            dirData.Profiles.Add(profileName);

        var updated = new DirectoryIniData(dirData.Profiles, profileName);
        NetworkMaintenanceService.ClearReadOnlyIfSet(DirectoryIniPath);
        File.WriteAllText(DirectoryIniPath, DirectoryIniCodec.Serialize(updated));
        backups.Commit(tx);
    }

    public string EnsureNetworkProfile(
        TargetNetwork network,
        string? preferredName,
        bool inheritCampaign,
        DoctorSettings settings,
        BackupService backups)
    {
        if (network == TargetNetwork.OfflineGeneral)
        {
            var current = GetCurrentProfileName();
            if (!string.IsNullOrWhiteSpace(current))
                return current;
            var first = LoadProfiles(settings).FirstOrDefault();
            return first?.Name ?? string.Empty;
        }

        var existingMapped = network == TargetNetwork.CncOnline ? settings.CncOnlineProfile : settings.BattleNetProfile;
        if (!string.IsNullOrWhiteSpace(existingMapped) &&
            Directory.Exists(Path.Combine(_profilesRoot, existingMapped)))
        {
            SetActiveProfile(existingMapped, backups);
            return existingMapped;
        }

        var sourceName = ResolveSourceProfileName(settings);
        var suffix = network == TargetNetwork.CncOnline ? "CCO" : "BN";
        var desiredName = SanitizeProfileName(
            !string.IsNullOrWhiteSpace(preferredName)
                ? preferredName
                : BuildDefaultProfileName(sourceName, suffix));

        var finalName = DeduplicateProfileName(desiredName);
        CloneProfileClean(sourceName, finalName, inheritCampaign, backups);

        if (network == TargetNetwork.CncOnline)
            settings.CncOnlineProfile = finalName;
        else
            settings.BattleNetProfile = finalName;

        return finalName;
    }

    public void CloneProfileClean(string? sourceProfileName, string newProfileName, bool inheritCampaign, BackupService backups)
    {
        Directory.CreateDirectory(_profilesRoot);
        var safeNewName = SanitizeProfileName(newProfileName);
        var newDir = Path.Combine(_profilesRoot, safeNewName);
        Directory.CreateDirectory(newDir);

        var tx = backups.BeginTransaction($"create_profile_{safeNewName}", $"Create dedicated RA3 profile '{safeNewName}'", BackupCategory.ProfilesAndCampaign);
        backups.BackupFile(tx, DirectoryIniPath);

        string? sourceDir = !string.IsNullOrWhiteSpace(sourceProfileName)
            ? Path.Combine(_profilesRoot, sourceProfileName)
            : null;
        if (sourceDir is not null && !Directory.Exists(sourceDir))
            sourceDir = null;

        // 1. Options.ini (inherited & sanitized — graphics/audio/controls kept, network glitches stripped, AutomaticLogin reset for clean login)
        var destOptions = Path.Combine(newDir, "Options.ini");
        backups.RecordCreatedFile(tx, destOptions);
        if (sourceDir is not null && File.Exists(Path.Combine(sourceDir, "Options.ini")))
        {
            var rawOpt = File.ReadAllText(Path.Combine(sourceDir, "Options.ini"));
            var (sanitized, _) = OptionsIniSanitizer.Sanitize(rawOpt, preserveLogin: false);
            File.WriteAllText(destOptions, sanitized);
        }
        else
        {
            File.WriteAllText(destOptions, "GameSpyIPAddress = 0.0.0.0\r\nResolution = 1920 1080\r\n");
        }

        // 2. hotkeys.ini, GSVoice.ini, movies.ini
        foreach (var copyFile in new[] { "hotkeys.ini", "GSVoice.ini", "movies.ini" })
        {
            if (sourceDir is not null && File.Exists(Path.Combine(sourceDir, copyFile)))
            {
                var dest = Path.Combine(newDir, copyFile);
                backups.RecordCreatedFile(tx, dest);
                File.Copy(Path.Combine(sourceDir, copyFile), dest, overwrite: true);
            }
        }

        // 3. ProfileData.ini (campaign progress)
        var destProfileData = Path.Combine(newDir, "ProfileData.ini");
        backups.RecordCreatedFile(tx, destProfileData);
        if (inheritCampaign && sourceDir is not null && File.Exists(Path.Combine(sourceDir, "ProfileData.ini")))
        {
            File.Copy(Path.Combine(sourceDir, "ProfileData.ini"), destProfileData, overwrite: true);
        }
        else
        {
            var freshPpk = PpkCodec.Encode(new PpkData(Random.Shared.Next(3, 10), new bool[6], 0, 0, 0));
            File.WriteAllText(destProfileData, PpkCodec.FormatProfileDataIni(freshPpk));
        }

        // 4. Clean NetworkPref.ini matching the new profile name (excludes GameSpyLogin.ini, Online Files, RankCache, Stats_ONLINE_*)
        var destNetPref = Path.Combine(newDir, "NetworkPref.ini");
        backups.RecordCreatedFile(tx, destNetPref);
        File.WriteAllText(destNetPref, $"UserName = {DirectoryIniCodec.EncodeLine(safeNewName)}\r\n");

        // 5. Register and activate in directory.ini
        var dirData = File.Exists(DirectoryIniPath)
            ? DirectoryIniCodec.Parse(File.ReadAllText(DirectoryIniPath))
            : new DirectoryIniData([], "");

        if (!dirData.Profiles.Contains(safeNewName, StringComparer.OrdinalIgnoreCase))
            dirData.Profiles.Add(safeNewName);

        var updated = new DirectoryIniData(dirData.Profiles, safeNewName);
        NetworkMaintenanceService.ClearReadOnlyIfSet(DirectoryIniPath);
        File.WriteAllText(DirectoryIniPath, DirectoryIniCodec.Serialize(updated));
        backups.Commit(tx);
    }

    public void SyncGraphicsAndHotkeys(string sourceProfile, string targetProfile, BackupService backups)
    {
        if (sourceProfile.Equals(targetProfile, StringComparison.OrdinalIgnoreCase))
            return;

        var srcDir = Path.Combine(_profilesRoot, sourceProfile);
        var dstDir = Path.Combine(_profilesRoot, targetProfile);
        if (!Directory.Exists(srcDir) || !Directory.Exists(dstDir))
            return;

        var tx = backups.BeginTransaction($"sync_gfx_{targetProfile}", $"Sync graphics & hotkeys from {sourceProfile} to {targetProfile}", BackupCategory.ProfilesAndCampaign);

        var srcOptPath = Path.Combine(srcDir, "Options.ini");
        var dstOptPath = Path.Combine(dstDir, "Options.ini");
        if (File.Exists(srcOptPath))
        {
            backups.BackupFile(tx, dstOptPath);
            var existingTarget = File.Exists(dstOptPath) ? File.ReadAllText(dstOptPath) : "";
            var merged = OptionsIniSanitizer.MergeGraphicsAndControls(File.ReadAllText(srcOptPath), existingTarget);
            NetworkMaintenanceService.ClearReadOnlyIfSet(dstOptPath);
            File.WriteAllText(dstOptPath, merged);
        }

        var srcHkPath = Path.Combine(srcDir, "hotkeys.ini");
        var dstHkPath = Path.Combine(dstDir, "hotkeys.ini");
        if (File.Exists(srcHkPath))
        {
            backups.BackupFile(tx, dstHkPath);
            NetworkMaintenanceService.ClearReadOnlyIfSet(dstHkPath);
            File.Copy(srcHkPath, dstHkPath, overwrite: true);
        }

        backups.Commit(tx);
    }

    public static string SanitizeProfileName(string raw)
    {
        var cleaned = new string(raw.Where(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')).ToArray());
        if (cleaned.Length == 0) cleaned = "Commander";
        if (cleaned.Length > 20) cleaned = cleaned[..20];
        return cleaned;
    }

    private string? ResolveSourceProfileName(DoctorSettings settings)
    {
        var current = GetCurrentProfileName();
        if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(Path.Combine(_profilesRoot, current)))
            return current;

        var profiles = LoadProfiles(settings);
        return profiles.OrderByDescending(p => Directory.GetLastWriteTimeUtc(p.FolderPath)).FirstOrDefault()?.Name;
    }

    public static string SuggestDefaultProfileName(string? sourceName, TargetNetwork network)
    {
        if (network == TargetNetwork.OfflineGeneral)
            return SanitizeProfileName(sourceName ?? "Player");

        var suffix = network == TargetNetwork.CncOnline ? "CCO" : "BN";
        return BuildDefaultProfileName(sourceName, suffix);
    }

    private static string BuildDefaultProfileName(string? sourceName, string suffix)
    {
        var baseName = SanitizeProfileName(sourceName ?? "Player");
        // Strip existing network suffix if cloning from the other network's profile
        if (baseName.EndsWith("CCO", StringComparison.OrdinalIgnoreCase) && baseName.Length > 3)
            baseName = baseName[..^3];
        else if (baseName.EndsWith("BN", StringComparison.OrdinalIgnoreCase) && baseName.Length > 2)
            baseName = baseName[..^2];

        int maxBase = Math.Max(1, 20 - suffix.Length);
        if (baseName.Length > maxBase) baseName = baseName[..maxBase];
        return baseName + suffix;
    }

    private string DeduplicateProfileName(string desired)
    {
        if (!Directory.Exists(Path.Combine(_profilesRoot, desired)))
            return desired;

        for (int i = 2; i < 100; i++)
        {
            var candidate = SanitizeProfileName($"{desired[..Math.Min(desired.Length, 18)]}{i}");
            if (!Directory.Exists(Path.Combine(_profilesRoot, candidate)))
                return candidate;
        }
        return desired + "99";
    }

    private static string GetNetworkTag(string name, DoctorSettings? settings)
    {
        if (settings is null) return "Unassigned";
        bool isCco = name.Equals(settings.CncOnlineProfile, StringComparison.OrdinalIgnoreCase);
        bool isBn = name.Equals(settings.BattleNetProfile, StringComparison.OrdinalIgnoreCase);
        if (isCco && isBn) return "Both";
        if (isCco) return "C&C:Online";
        if (isBn) return "RA3 Battle.net";
        return "Unassigned";
    }

    private static string ReadResolution(string profileFolder)
    {
        var optPath = Path.Combine(profileFolder, "Options.ini");
        if (!File.Exists(optPath)) return "Default";
        var dict = OptionsIniSanitizer.ParseDictionary(File.ReadAllText(optPath));
        return dict.TryGetValue("Resolution", out var res) ? res.Replace(' ', '×') : "Default";
    }
}
