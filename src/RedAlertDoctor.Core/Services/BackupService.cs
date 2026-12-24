using System.Text.Json;
using Microsoft.Win32;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class BackupService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _backupsRoot;

    public BackupService(string? backupsRoot = null)
    {
        _backupsRoot = backupsRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RedAlertDoctor",
            "Backups");
        Directory.CreateDirectory(_backupsRoot);
    }

    public string BackupsRoot => _backupsRoot;

    public BackupTransaction BeginTransaction(string actionId, string description, BackupCategory category)
    {
        var safeAction = new string(actionId.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());
        var id = $"{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}_{safeAction}";
        Directory.CreateDirectory(GetTransactionDir(id));
        return new BackupTransaction
        {
            Id = id,
            ActionId = actionId,
            Description = description,
            Category = category,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
    }

    public void BackupFile(BackupTransaction tx, string filePath)
    {
        if (tx.Files.Any(f => f.OriginalPath.Equals(filePath, StringComparison.OrdinalIgnoreCase)))
            return;

        bool exists = File.Exists(filePath);
        string? relName = null;
        if (exists)
        {
            relName = $"file_{tx.Files.Count}_{Path.GetFileName(filePath)}";
            var dest = Path.Combine(GetTransactionDir(tx.Id), relName);
            File.Copy(filePath, dest, overwrite: true);
        }

        tx.Files.Add(new BackupFileEntry
        {
            OriginalPath = filePath,
            BackupRelativeName = relName,
            ExistedBefore = exists,
            WasCreatedByAction = !exists
        });
    }

    public void RecordCreatedFile(BackupTransaction tx, string filePath)
    {
        if (tx.Files.Any(f => f.OriginalPath.Equals(filePath, StringComparison.OrdinalIgnoreCase)))
            return;

        tx.Files.Add(new BackupFileEntry
        {
            OriginalPath = filePath,
            BackupRelativeName = null,
            ExistedBefore = false,
            WasCreatedByAction = true
        });
    }

    public void BackupRegistryValue(BackupTransaction tx, RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        string? prevVal = null;
        string? kindName = null;
        bool existed = false;
        bool subKeyExisted = false;

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, writable: false);
            if (key is not null)
            {
                subKeyExisted = true;
                var val = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (val is not null)
                {
                    existed = true;
                    kindName = key.GetValueKind(valueName).ToString();
                    prevVal = val.ToString();
                }
            }
        }
        catch
        {
            // Non-fatal during snapshot
        }

        tx.RegistryEntries.Add(new BackupRegistryEntry
        {
            Hive = hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU",
            View = view.ToString(),
            SubKey = subKey,
            ValueName = valueName,
            ExistedBefore = existed,
            ValueKind = kindName,
            PreviousValue = prevVal,
            SubKeyCreatedByAction = !subKeyExisted
        });
    }

    public void Commit(BackupTransaction tx)
    {
        var manifestPath = Path.Combine(GetTransactionDir(tx.Id), "manifest.json");
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(tx, JsonOpts));
    }

    public List<BackupTransaction> ListTransactions(bool includeRestored = false)
    {
        var list = new List<BackupTransaction>();
        if (!Directory.Exists(_backupsRoot)) return list;

        foreach (var dir in Directory.EnumerateDirectories(_backupsRoot))
        {
            var manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath)) continue;
            try
            {
                var tx = JsonSerializer.Deserialize<BackupTransaction>(File.ReadAllText(manifestPath));
                if (tx is not null && (includeRestored || !tx.IsRestored))
                    list.Add(tx);
            }
            catch
            {
                // Ignore corrupt manifests
            }
        }

        return list.OrderByDescending(t => t.CreatedAtUtc).ToList();
    }

    public void RestoreTransaction(string txId)
    {
        var txDir = GetTransactionDir(txId);
        var manifestPath = Path.Combine(txDir, "manifest.json");
        if (!File.Exists(manifestPath))
            throw new FileNotFoundException("Backup manifest not found.", manifestPath);

        var tx = JsonSerializer.Deserialize<BackupTransaction>(File.ReadAllText(manifestPath))
            ?? throw new InvalidDataException("Invalid backup manifest.");

        // Restore files in reverse order
        for (int i = tx.Files.Count - 1; i >= 0; i--)
        {
            var f = tx.Files[i];
            if (f.ExistedBefore && f.BackupRelativeName is not null)
            {
                var src = Path.Combine(txDir, f.BackupRelativeName);
                if (File.Exists(src))
                {
                    var parent = Path.GetDirectoryName(f.OriginalPath);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);
                    File.Copy(src, f.OriginalPath, overwrite: true);
                }
            }
            else if (f.WasCreatedByAction && File.Exists(f.OriginalPath))
            {
                File.Delete(f.OriginalPath);
            }
        }

        // Restore registry entries in reverse order
        for (int i = tx.RegistryEntries.Count - 1; i >= 0; i--)
        {
            var reg = tx.RegistryEntries[i];
            var hive = reg.Hive.Equals("HKLM", StringComparison.OrdinalIgnoreCase)
                ? RegistryHive.LocalMachine
                : RegistryHive.CurrentUser;
            var view = Enum.TryParse<RegistryView>(reg.View, out var parsedView)
                ? parsedView
                : RegistryView.Default;

            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            if (reg.ExistedBefore)
            {
                using var key = baseKey.CreateSubKey(reg.SubKey, writable: true);
                if (key is not null)
                {
                    var kind = Enum.TryParse<RegistryValueKind>(reg.ValueKind, out var vk)
                        ? vk
                        : RegistryValueKind.String;
                    object valObj = kind == RegistryValueKind.DWord && int.TryParse(reg.PreviousValue, out var iv)
                        ? iv
                        : (object)(reg.PreviousValue ?? string.Empty);
                    key.SetValue(reg.ValueName, valObj, kind);
                }
            }
            else
            {
                using var key = baseKey.OpenSubKey(reg.SubKey, writable: true);
                if (key is not null)
                {
                    key.DeleteValue(reg.ValueName, throwOnMissingValue: false);
                }
                if (reg.SubKeyCreatedByAction)
                {
                    TryDeleteEmptySubKey(baseKey, reg.SubKey);
                }
            }
        }

        tx.IsRestored = true;
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(tx, JsonOpts));
    }

    public int RestoreCategory(BackupCategory category)
    {
        var matching = ListTransactions(includeRestored: false)
            .Where(t => t.Category == category)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToList();

        int count = 0;
        foreach (var tx in matching)
        {
            RestoreTransaction(tx.Id);
            count++;
        }
        return count;
    }

    private static void TryDeleteEmptySubKey(RegistryKey baseKey, string subKey)
    {
        try
        {
            using var check = baseKey.OpenSubKey(subKey, writable: false);
            if (check is not null && check.ValueCount == 0 && check.SubKeyCount == 0)
            {
                baseKey.DeleteSubKey(subKey, throwOnMissingSubKey: false);
            }
        }
        catch { }
    }

    private string GetTransactionDir(string txId) => Path.Combine(_backupsRoot, txId);
}
