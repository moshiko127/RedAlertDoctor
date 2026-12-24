using System.Security.Cryptography;
using System.Text.Json;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class GpVaultState
{
    public Dictionary<string, GpFolderRecord> Folders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class GpFolderRecord
{
    public TargetNetwork LastNetwork { get; set; } = TargetNetwork.OfflineGeneral;
    public string? LastSha256 { get; set; }
}

public sealed class GpInfoVaultService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _vaultRoot;
    private readonly string _statePath;

    public GpInfoVaultService(string? vaultRoot = null)
    {
        _vaultRoot = vaultRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RedAlertDoctor",
            "Vault");
        Directory.CreateDirectory(_vaultRoot);
        _statePath = Path.Combine(_vaultRoot, "gp_state.json");
    }

    public TargetNetwork? GetAttributedNetwork(string dataDir)
    {
        var state = LoadState();
        var key = InstallationDiscoveryService.NormalizeDir(dataDir);
        return state.Folders.TryGetValue(key, out var rec) ? rec.LastNetwork : null;
    }

    public void SwapForNetwork(string dataDir, TargetNetwork target, BackupService backups)
    {
        if (target == TargetNetwork.OfflineGeneral) return;

        var key = InstallationDiscoveryService.NormalizeDir(dataDir);
        var gpPath = Path.Combine(key, "gp.info");
        var state = LoadState();

        var folderTag = ComputeShortHash(key);
        var ccoCopy = Path.Combine(_vaultRoot, $"{folderTag}_gp.info.cco");
        var bnCopy = Path.Combine(_vaultRoot, $"{folderTag}_gp.info.bn");

        var tx = backups.BeginTransaction($"swap_gpinfo_{target}", $"Swap Data\\gp.info for {target}", BackupCategory.NetworkFiles);
        backups.BackupFile(tx, gpPath);

        // Save current gp.info into the previously attributed network slot (if any)
        if (File.Exists(gpPath) && state.Folders.TryGetValue(key, out var existingRec))
        {
            if (existingRec.LastNetwork == TargetNetwork.CncOnline)
                File.Copy(gpPath, ccoCopy, overwrite: true);
            else if (existingRec.LastNetwork == TargetNetwork.Ra3BattleNet)
                File.Copy(gpPath, bnCopy, overwrite: true);
        }
        else if (File.Exists(gpPath) && !state.Folders.ContainsKey(key))
        {
            // First time seeing gp.info: preserve it under the initial target slot
            var initialSlot = target == TargetNetwork.CncOnline ? ccoCopy : bnCopy;
            File.Copy(gpPath, initialSlot, overwrite: true);
        }

        // Restore target network's cached gp.info, or remove stale gp.info from the other network
        var targetSlot = target == TargetNetwork.CncOnline ? ccoCopy : bnCopy;
        if (File.Exists(targetSlot))
        {
            File.Copy(targetSlot, gpPath, overwrite: true);
        }
        else if (File.Exists(gpPath))
        {
            File.Delete(gpPath);
        }

        state.Folders[key] = new GpFolderRecord
        {
            LastNetwork = target,
            LastSha256 = File.Exists(gpPath) ? ComputeFileSha256(gpPath) : null
        };
        SaveState(state);
        backups.Commit(tx);
    }

    private GpVaultState LoadState()
    {
        if (!File.Exists(_statePath)) return new GpVaultState();
        try { return JsonSerializer.Deserialize<GpVaultState>(File.ReadAllText(_statePath)) ?? new GpVaultState(); }
        catch { return new GpVaultState(); }
    }

    private void SaveState(GpVaultState state) =>
        File.WriteAllText(_statePath, JsonSerializer.Serialize(state, JsonOpts));

    private static string ComputeShortHash(string input)
    {
        var bytes = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(input.ToLowerInvariant()));
        return Convert.ToHexString(bytes)[..12];
    }

    private static string ComputeFileSha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
