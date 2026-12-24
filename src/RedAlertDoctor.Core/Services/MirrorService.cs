using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed record MirrorStatus(bool IsActive, string? MirrorPath, string? Message);

public sealed class MirrorService
{
    private readonly IProcessController _processController;

    public MirrorService(IProcessController? processController = null)
    {
        _processController = processController ?? new WindowsProcessController();
    }

    private static readonly HashSet<string> RootDirDenylist = new(StringComparer.OrdinalIgnoreCase)
    {
        "Data",
        "CommunityPatch"
    };

    private static readonly HashSet<string> RootFileDenylist = new(StringComparer.OrdinalIgnoreCase)
    {
        "config.json",
        "dxgi.dll",
        "RA3_1.12.game_d3d9.log"
    };

    private static readonly HashSet<string> DataFileDenylist = new(StringComparer.OrdinalIgnoreCase)
    {
        "dsound.dll",
        "dsound.dll.disabled",
        "dsound.dll.bkp",
        "Tacitus.ini",
        "Tacitus.log",
        "winmm.dll",
        "winmm.dll.disabled",
        "libeay32.dll",
        "ssleay32.dll",
        "ra3_1.13.game",
        "ra3_1.13.game.original",
        "ra3_1.12.game.backup",
        "gp.info"
    };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

    public MirrorStatus GetMirrorStatus(GameInstallation install)
    {
        var discovery = new InstallationDiscoveryService();
        var mirror = discovery.FindPairedMirror(install.RootPath);
        install.PairedBattleNetMirrorPath = mirror;
        if (mirror is not null && Directory.Exists(mirror))
            return new MirrorStatus(true, mirror, $"Zero-Conflict Mirror active at {mirror}");

        return new MirrorStatus(false, null, "Not enabled (using in-place switching)");
    }

    public MirrorStatus CreateMirror(
        GameInstallation source,
        string? battleNetSettingsPath,
        bool includeDxvk,
        BackupService backups)
    {
        var sourceRoot = InstallationDiscoveryService.NormalizeDir(source.RootPath);
        var parentDir = Path.GetDirectoryName(sourceRoot)
            ?? throw new InvalidOperationException("Cannot determine parent folder for mirror.");

        var rootDrive = Path.GetPathRoot(parentDir);
        if (!string.IsNullOrEmpty(rootDrive))
        {
            var di = new DriveInfo(rootDrive);
            if (!di.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Zero-Conflict Mirror requires an NTFS drive (found {di.DriveFormat}).");
        }

        var mirrorRoot = Path.Combine(parentDir, InstallationDiscoveryService.DefaultMirrorFolderName);
        if (Directory.Exists(mirrorRoot))
            DeleteDirectoryWithJunctionsSafely(mirrorRoot);

        Directory.CreateDirectory(mirrorRoot);
        var mirrorData = Path.Combine(mirrorRoot, "Data");
        Directory.CreateDirectory(mirrorData);

        // 1. Top-level directories -> NTFS Directory Junctions (except Data & CommunityPatch)
        foreach (var dir in Directory.EnumerateDirectories(sourceRoot))
        {
            var name = Path.GetFileName(dir);
            if (RootDirDenylist.Contains(name)) continue;
            CreateDirectoryJunction(Path.Combine(mirrorRoot, name), dir);
        }

        // 2. Top-level files -> real copies (excluding denylist, 1.13/1.14 SkuDefs, BACKUP_*)
        foreach (var file in Directory.EnumerateFiles(sourceRoot))
        {
            var name = Path.GetFileName(file);
            if (IsExcludedRootFile(name, includeDxvk)) continue;
            File.Copy(file, Path.Combine(mirrorRoot, name), overwrite: true);
        }

        // 3. Data\ subdirectories -> NTFS Directory Junctions
        var sourceData = Path.Combine(sourceRoot, "Data");
        if (Directory.Exists(sourceData))
        {
            foreach (var sub in Directory.EnumerateDirectories(sourceData))
            {
                var name = Path.GetFileName(sub);
                CreateDirectoryJunction(Path.Combine(mirrorData, name), sub);
            }

            // 4. Data\ files -> hardlinks for .big & standard DLLs, real copy + LAA for ra3_1.12.game
            foreach (var file in Directory.EnumerateFiles(sourceData))
            {
                var name = Path.GetFileName(file);
                if (IsExcludedDataFile(name)) continue;

                var dest = Path.Combine(mirrorData, name);
                if (name.Equals("ra3_1.12.game", StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(file, dest, overwrite: true);
                    // Enable 4GB/LAA cleanly on the mirror's own copy without touching source!
                    try { PeLaaPatcher.SetLargeAddressAware(dest, true); } catch { }
                }
                else
                {
                    if (!CreateHardLinkW(dest, file, IntPtr.Zero))
                    {
                        File.Copy(file, dest, overwrite: true);
                    }
                }
            }
        }

        // 5. Write marker file
        var marker = new MirrorMarker(sourceRoot, DateTimeOffset.UtcNow);
        File.WriteAllText(
            Path.Combine(mirrorRoot, InstallationDiscoveryService.MirrorMarkerFileName),
            JsonSerializer.Serialize(marker, new JsonSerializerOptions { WriteIndented = true }));

        // 6. Update RA3 Battle.net Settings.json -> GamePath (closing running Battle.net first so it won't hold stale RAM or overwrite on exit!)
        var tx = backups.BeginTransaction(
            "enable_zero_conflict_mirror",
            $"Enable Zero-Conflict NTFS Mirror at {mirrorRoot}",
            BackupCategory.ZeroConflictMirror);

        if (!string.IsNullOrWhiteSpace(battleNetSettingsPath) && File.Exists(battleNetSettingsPath))
        {
            _processController.StopBattleNetClients();
            backups.BackupFile(tx, battleNetSettingsPath);
            UpdateBattleNetGamePath(battleNetSettingsPath, mirrorRoot + "\\");
        }
        backups.Commit(tx);

        source.PairedBattleNetMirrorPath = mirrorRoot;
        return new MirrorStatus(true, mirrorRoot, $"Created clean Battle.net mirror at {mirrorRoot}");
    }

    public void RevertMirror(GameInstallation source, string? battleNetSettingsPath, BackupService backups)
    {
        var mirrorRoot = source.PairedBattleNetMirrorPath
            ?? new InstallationDiscoveryService().FindPairedMirror(source.RootPath);

        // Close running Battle.net before reverting Settings.json so it won't overwrite the restored path on exit
        _processController.StopBattleNetClients();

        // Restore Settings.json from backup transaction if present, otherwise point back to source.RootPath
        int restored = backups.RestoreCategory(BackupCategory.ZeroConflictMirror);
        if (restored == 0 && !string.IsNullOrWhiteSpace(battleNetSettingsPath) && File.Exists(battleNetSettingsPath))
        {
            UpdateBattleNetGamePath(battleNetSettingsPath, InstallationDiscoveryService.NormalizeDir(source.RootPath) + "\\");
        }

        if (!string.IsNullOrWhiteSpace(mirrorRoot) && Directory.Exists(mirrorRoot))
        {
            DeleteDirectoryWithJunctionsSafely(mirrorRoot);
        }

        source.PairedBattleNetMirrorPath = null;
    }

    /// <summary>
    /// Safely deletes a mirror directory tree by unlinking NTFS directory junctions non-recursively
    /// BEFORE deleting normal directories, guaranteeing source targets are NEVER modified or deleted.
    /// </summary>
    public static void DeleteDirectoryWithJunctionsSafely(string rootPath)
    {
        if (!Directory.Exists(rootPath)) return;

        // If the root itself is a reparse point, just unlink it
        if ((File.GetAttributes(rootPath) & FileAttributes.ReparsePoint) != 0)
        {
            Directory.Delete(rootPath, recursive: false);
            return;
        }

        foreach (var file in Directory.EnumerateFiles(rootPath))
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }

        foreach (var dir in Directory.EnumerateDirectories(rootPath))
        {
            var attrs = File.GetAttributes(dir);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
            {
                // Unlink junction ONLY — never recurse into target!
                Directory.Delete(dir, recursive: false);
            }
            else
            {
                DeleteDirectoryWithJunctionsSafely(dir);
            }
        }

        Directory.Delete(rootPath, recursive: false);
    }

    private static bool IsExcludedRootFile(string name, bool includeDxvk)
    {
        if (RootFileDenylist.Contains(name)) return true;
        if (!includeDxvk && name.Equals("d3d9.dll", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.StartsWith("BACKUP_", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith("_1.13.SkuDef", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.EndsWith("_1.14.SkuDef", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool IsExcludedDataFile(string name)
    {
        if (DataFileDenylist.Contains(name)) return true;
        if (name.StartsWith("boost_", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static void CreateDirectoryJunction(string junctionPath, string targetPath)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{targetPath}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start cmd.exe for mklink /J.");
        proc.WaitForExit(10000);
        if (proc.ExitCode != 0)
        {
            var err = proc.StandardError.ReadToEnd();
            throw new IOException($"Failed to create junction '{junctionPath}' -> '{targetPath}': {err}");
        }
    }

    public static void UpdateBattleNetGamePath(string settingsJsonPath, string newGamePath)
    {
        var node = JsonNode.Parse(File.ReadAllText(settingsJsonPath))?.AsObject()
            ?? throw new InvalidDataException("Invalid RA3 Battle.net Settings.json.");
        node["GamePath"] = newGamePath;
        File.WriteAllText(settingsJsonPath, node.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
    }

    public static void SetBattleNetConnectToCncOnline(string settingsJsonPath, bool enabled)
    {
        var node = JsonNode.Parse(File.ReadAllText(settingsJsonPath))?.AsObject()
            ?? throw new InvalidDataException("Invalid RA3 Battle.net Settings.json.");
        node["ConnectToCncOnline"] = enabled;
        File.WriteAllText(settingsJsonPath, node.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
    }

    public static void SetBattleNetShutdownOnClose(string settingsJsonPath, string mode = "shutdown")
    {
        var node = JsonNode.Parse(File.ReadAllText(settingsJsonPath))?.AsObject()
            ?? throw new InvalidDataException("Invalid RA3 Battle.net Settings.json.");
        node["ShutdownWhenCloseWindow"] = mode;
        File.WriteAllText(settingsJsonPath, node.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
    }
}
