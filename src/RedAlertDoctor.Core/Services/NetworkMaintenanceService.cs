using System.Diagnostics;
using System.Text.RegularExpressions;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public interface IFirewallInspector
{
    bool HasAllowRuleForExecutable(string exePath);
    bool EnsureAllowRuleForExecutable(string exePath, string ruleName);
}

public sealed class WindowsFirewallInspector : IFirewallInspector
{
    public bool HasAllowRuleForExecutable(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return true;
        var normalized = Path.GetFullPath(exePath);
        try
        {
            var policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (policyType is null) return true;
            dynamic policy = Activator.CreateInstance(policyType)!;
            foreach (dynamic rule in policy.Rules)
            {
                try
                {
                    // Action 1 = NET_FW_ACTION_ALLOW, Enabled = true
                    if (rule.Enabled == true && (int)rule.Action == 1)
                    {
                        string? appName = rule.ApplicationName as string;
                        if (!string.IsNullOrWhiteSpace(appName))
                        {
                            var expanded = Environment.ExpandEnvironmentVariables(appName);
                            if (expanded.Equals(normalized, StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                    }
                }
                catch { }
            }
            return false;
        }
        catch
        {
            // If COM Firewall policy is unavailable, don't emit false-positive warnings
            return true;
        }
    }

    public bool EnsureAllowRuleForExecutable(string exePath, string ruleName)
    {
        var normalized = Path.GetFullPath(exePath);
        bool inOk = RunNetsh($"advfirewall firewall add rule name=\"{ruleName} (In)\" dir=in action=allow program=\"{normalized}\" enable=yes profile=any");
        bool outOk = RunNetsh($"advfirewall firewall add rule name=\"{ruleName} (Out)\" dir=out action=allow program=\"{normalized}\" enable=yes profile=any");
        return inOk && outOk;
    }

    private static bool RunNetsh(string args)
    {
        var psi = new ProcessStartInfo("netsh.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi);
        if (proc is null) return false;
        proc.WaitForExit(10000);
        return proc.ExitCode == 0;
    }
}

public sealed record HostsEntryMatch(int LineNumber, string RawLine, string MatchedDomain);

public sealed record CacheRefreshResult(bool DnsFlushed, int DeletedCacheItems, string Summary);

public sealed class NetworkMaintenanceService
{
    private static readonly Regex LegacyGameHostRegex = new(
        @"(^|\s)(?<domain>[A-Za-z0-9._-]*?(gamespy\.com|gamespy\.net|ea\.com|cnc-online\.net|revora\.net|ra3battle\.(cn|net)))(\s|$)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string DefaultHostsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

    public static List<HostsEntryMatch> FindLegacyGameSpyHostsEntries(string? hostsPath = null)
    {
        var path = hostsPath ?? DefaultHostsPath;
        var matches = new List<HostsEntryMatch>();
        if (!File.Exists(path)) return matches;

        try
        {
            var lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
                    continue;

                // Strip inline comment before inspecting
                var hashIdx = trimmed.IndexOf('#');
                var activePart = hashIdx >= 0 ? trimmed[..hashIdx].Trim() : trimmed;
                var m = LegacyGameHostRegex.Match(activePart);
                if (m.Success)
                {
                    matches.Add(new HostsEntryMatch(i + 1, line, m.Groups["domain"].Value));
                }
            }
        }
        catch { }

        return matches;
    }

    public static int CleanLegacyHostsEntries(string? hostsPath, BackupService backups)
    {
        var path = hostsPath ?? DefaultHostsPath;
        if (!File.Exists(path)) return 0;

        var matches = FindLegacyGameSpyHostsEntries(path);
        if (matches.Count == 0) return 0;

        var tx = backups.BeginTransaction("clean_legacy_hosts", $"Comment out {matches.Count} legacy GameSpy/EA hosts entries", BackupCategory.NetworkFiles);
        backups.BackupFile(tx, path);

        var lineNumbers = matches.Select(m => m.LineNumber).ToHashSet();
        var lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            if (lineNumbers.Contains(i + 1))
            {
                lines[i] = "# [RedAlertDoctor] " + lines[i];
            }
        }

        ClearReadOnlyIfSet(path);
        File.WriteAllLines(path, lines);
        backups.Commit(tx);
        TryFlushDns();
        return matches.Count;
    }

    public static bool TryFlushDns()
    {
        try
        {
            var psi = new ProcessStartInfo("ipconfig.exe", "/flushdns")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            proc.WaitForExit(8000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static CacheRefreshResult RefreshDnsAndCleanProfileCache(string? profileFolder, BackupService backups)
    {
        bool dnsOk = TryFlushDns();
        int deleted = 0;

        if (!string.IsNullOrWhiteSpace(profileFolder) && Directory.Exists(profileFolder))
        {
            var cacheDirs = new[] { "Online Files", "RankCache" }
                .Select(sub => Path.Combine(profileFolder, sub))
                .Where(Directory.Exists)
                .ToList();

            var filesToClean = new List<string>();
            foreach (var dir in cacheDirs)
            {
                filesToClean.AddRange(Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories));
            }

            if (filesToClean.Count > 0)
            {
                var profileName = Path.GetFileName(profileFolder);
                var tx = backups.BeginTransaction(
                    $"clean_online_cache_{profileName}",
                    $"Clean Online Files & RankCache for profile '{profileName}'",
                    BackupCategory.ProfilesAndCampaign);

                foreach (var f in filesToClean)
                {
                    backups.BackupFile(tx, f);
                    ClearReadOnlyIfSet(f);
                    File.Delete(f);
                    deleted++;
                }

                backups.Commit(tx);
            }
        }

        var parts = new List<string>();
        parts.Add(dnsOk ? "Windows DNS cache flushed" : "DNS flush skipped");
        parts.Add(deleted > 0 ? $"cleaned {deleted} cached online profile file(s) (backed up)" : "profile online cache already clean");
        return new CacheRefreshResult(dnsOk, deleted, string.Join(" · ", parts) + ".");
    }

    public static List<string> FindReadOnlyProfileFiles(string profilesRoot, string? activeProfile)
    {
        var result = new List<string>();
        var candidates = new List<string> { Path.Combine(profilesRoot, "directory.ini") };
        if (!string.IsNullOrWhiteSpace(activeProfile))
        {
            var pDir = Path.Combine(profilesRoot, activeProfile);
            candidates.Add(Path.Combine(pDir, "Options.ini"));
            candidates.Add(Path.Combine(pDir, "ProfileData.ini"));
            candidates.Add(Path.Combine(pDir, "hotkeys.ini"));
        }

        foreach (var path in candidates)
        {
            try
            {
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                    result.Add(path);
            }
            catch { }
        }
        return result;
    }

    public static void ClearReadOnlyIfSet(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        }
        catch { }
    }
}
