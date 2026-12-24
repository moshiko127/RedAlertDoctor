using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class InstallationDiscoveryService
{
    public const string MirrorMarkerFileName = ".redalertdoctor-mirror.json";
    public const string DefaultMirrorFolderName = "Red Alert 3 - BattleNet";

    public List<GameInstallation> DiscoverAll(DoctorSettings settings)
    {
        var candidates = new List<string>();

        // 1. User-saved custom paths
        foreach (var p in settings.CustomInstallPaths)
            if (!string.IsNullOrWhiteSpace(p)) candidates.Add(p);

        // 2. EA Registry Install Dir (32-bit and 64-bit views)
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            TryAddRegistryInstallDir(RegistryHive.LocalMachine, view,
                @"SOFTWARE\Electronic Arts\Electronic Arts\Red Alert 3", "Install Dir", candidates);
            TryAddRegistryInstallDir(RegistryHive.LocalMachine, view,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\RA3.exe", "path", candidates);
        }

        // 3. Steam libraryfolders.vdf (all Steam libraries on all drives)
        foreach (var steamLib in FindSteamLibraries())
        {
            candidates.Add(Path.Combine(steamLib, "steamapps", "common", "Command and Conquer Red Alert 3"));
        }

        // 4. EA App / Origin / common standalone folders across fixed drives
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var root = drive.RootDirectory.FullName;
            candidates.Add(Path.Combine(root, "Program Files", "EA Games", "Command and Conquer Red Alert 3"));
            candidates.Add(Path.Combine(root, "Program Files (x86)", "Origin Games", "Command and Conquer Red Alert 3"));
            candidates.Add(Path.Combine(root, "Red Alert 3"));
            candidates.Add(Path.Combine(root, "Games", "Red Alert 3"));
        }

        // 5. RA3 Battle.net configured GamePath
        var bn = FindBattleNetClient(settings.CustomBattleNetExePath);
        if (!string.IsNullOrWhiteSpace(bn?.ConfiguredGamePath))
            candidates.Add(bn.ConfiguredGamePath);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var installs = new List<GameInstallation>();

        foreach (var raw in candidates)
        {
            var normalized = NormalizeDir(raw);
            if (string.IsNullOrEmpty(normalized) || !seen.Add(normalized))
                continue;

            // Skip mirror folders as standalone entries — they attach to their source install!
            if (File.Exists(Path.Combine(normalized, MirrorMarkerFileName)))
                continue;

            var install = ValidateFolder(normalized);
            if (install is not null)
                installs.Add(install);
        }

        return installs;
    }

    public GameInstallation? ValidateFolder(string path)
    {
        var normalized = NormalizeDir(path);
        if (string.IsNullOrEmpty(normalized) || !Directory.Exists(normalized))
            return null;

        bool hasRa3Exe = File.Exists(Path.Combine(normalized, "RA3.exe"));
        bool hasGameBin = File.Exists(Path.Combine(normalized, "Data", "ra3_1.12.game")) ||
                          File.Exists(Path.Combine(normalized, "Data", "ra3_1.13.game"));
        if (!hasRa3Exe && !hasGameBin)
            return null;

        bool isSteam = File.Exists(Path.Combine(normalized, "steam_appid.txt")) ||
                       File.Exists(Path.Combine(normalized, "Data", "steam_api.dll"));

        var install = new GameInstallation
        {
            RootPath = normalized,
            Kind = isSteam ? InstallKind.Steam : InstallKind.EaAppOrRetail,
            DisplayName = BuildDisplayName(normalized, isSteam),
            PairedBattleNetMirrorPath = FindPairedMirror(normalized)
        };
        return install;
    }

    public string? FindPairedMirror(string sourceInstallPath)
    {
        var parent = Path.GetDirectoryName(NormalizeDir(sourceInstallPath));
        if (string.IsNullOrEmpty(parent)) return null;

        var candidate = Path.Combine(parent, DefaultMirrorFolderName);
        var markerPath = Path.Combine(candidate, MirrorMarkerFileName);
        if (!File.Exists(markerPath)) return null;

        try
        {
            var marker = JsonSerializer.Deserialize<MirrorMarker>(File.ReadAllText(markerPath));
            if (marker is not null &&
                NormalizeDir(marker.SourceInstallPath).Equals(NormalizeDir(sourceInstallPath), StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }
        catch { }

        return null;
    }

    public BattleNetClientInfo? FindBattleNetClient(string? customExePath = null)
    {
        var exeCandidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(customExePath))
            exeCandidates.Add(customExePath);

        exeCandidates.Add(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "RA3BattleNet", "Ra3.BattleNet.Desktop.exe"));

        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                TryAddRegistryFile(hive, view,
                    @"Software\Microsoft\Windows\CurrentVersion\App Paths\Ra3.BattleNet.Client.exe", "", exeCandidates);
                TryAddRegistryFile(hive, view,
                    @"Software\Microsoft\Windows\CurrentVersion\App Paths\Ra3.BattleNet.Desktop.exe", "", exeCandidates);
            }
        }

        foreach (var exe in exeCandidates)
        {
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) continue;
            var dir = Path.GetDirectoryName(exe)!;
            var dataDir = Path.Combine(dir, "RA3BattleNetData");
            var settingsPath = Path.Combine(dataDir, "Settings.json");
            var nativeDll = Path.Combine(dataDir, "Contents", "NativeDll.dll");
            if (!File.Exists(nativeDll))
                nativeDll = Path.Combine(dir, "contents", "NativeDll.dll");

            string? configuredGamePath = null;
            bool connectToCncOnline = false;
            string? shutdownWhenClose = null;
            DateTimeOffset? settingsLastWriteUtc = null;
            if (File.Exists(settingsPath))
            {
                try
                {
                    settingsLastWriteUtc = new DateTimeOffset(File.GetLastWriteTimeUtc(settingsPath), TimeSpan.Zero);
                    using var doc = JsonDocument.Parse(File.ReadAllText(settingsPath));
                    if (doc.RootElement.TryGetProperty("GamePath", out var gp) && gp.ValueKind == JsonValueKind.String)
                        configuredGamePath = gp.GetString();
                    if (doc.RootElement.TryGetProperty("ConnectToCncOnline", out var cco) && cco.ValueKind == JsonValueKind.True)
                        connectToCncOnline = true;
                    if (doc.RootElement.TryGetProperty("ShutdownWhenCloseWindow", out var scw) && scw.ValueKind == JsonValueKind.String)
                        shutdownWhenClose = scw.GetString();
                }
                catch { }
            }

            return new BattleNetClientInfo
            {
                InstallDir = dir,
                DesktopExePath = exe,
                SettingsJsonPath = settingsPath,
                NativeDllPath = File.Exists(nativeDll) ? nativeDll : null,
                ConfiguredGamePath = configuredGamePath,
                ConnectToCncOnline = connectToCncOnline,
                ShutdownWhenCloseWindow = shutdownWhenClose,
                SettingsLastWriteUtc = settingsLastWriteUtc
            };
        }

        return null;
    }

    public string? FindBattleLabExe()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\RA3.exe", false);
                var dbg = key?.GetValue("Debugger")?.ToString()?.Trim('"');
                if (!string.IsNullOrWhiteSpace(dbg) && File.Exists(dbg) &&
                    dbg.Contains("BattleLab", StringComparison.OrdinalIgnoreCase))
                {
                    return dbg;
                }
            }
            catch { }
        }
        return null;
    }

    public string? FindSteamPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam", false);
            var p = key?.GetValue("SteamPath")?.ToString();
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                return Path.GetFullPath(p);
        }
        catch { }

        var fallback = @"C:\Program Files (x86)\Steam";
        return Directory.Exists(fallback) ? fallback : null;
    }

    private List<string> FindSteamLibraries()
    {
        var libs = new List<string>();
        var steamPath = FindSteamPath();
        if (string.IsNullOrEmpty(steamPath)) return libs;
        libs.Add(steamPath);

        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) return libs;

        try
        {
            var text = File.ReadAllText(vdf);
            foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
            {
                var p = m.Groups[1].Value.Replace("\\\\", "\\");
                if (Directory.Exists(p)) libs.Add(p);
            }
        }
        catch { }

        return libs;
    }

    private static void TryAddRegistryInstallDir(RegistryHive hive, RegistryView view, string subKey, string valueName, List<string> output)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, false);
            var val = key?.GetValue(valueName)?.ToString();
            if (!string.IsNullOrWhiteSpace(val)) output.Add(val);
        }
        catch { }
    }

    private static void TryAddRegistryFile(RegistryHive hive, RegistryView view, string subKey, string valueName, List<string> output)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var key = baseKey.OpenSubKey(subKey, false);
            var val = key?.GetValue(valueName)?.ToString()?.Trim('"');
            if (!string.IsNullOrWhiteSpace(val)) output.Add(val);
        }
        catch { }
    }

    private static string BuildDisplayName(string path, bool isSteam)
    {
        var folder = Path.GetFileName(path);
        var drive = Path.GetPathRoot(path)?.TrimEnd('\\') ?? "";
        return isSteam ? $"{folder} ({drive}\\Steam)" : $"{folder} ({drive})";
    }

    public static bool IsNtfsDrive(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root)) return false;
            return new DriveInfo(root).DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static string NormalizeDir(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"')).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return string.Empty;
        }
    }
}
