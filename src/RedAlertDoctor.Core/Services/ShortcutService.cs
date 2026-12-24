using System.Diagnostics;
using System.Text;

namespace RedAlertDoctor.Core.Services;

public sealed record QuickLaunchShortcutStatus(bool HasCncOnlineShortcut, bool HasBattleNetShortcut, string DesktopDir);

public sealed class ShortcutService
{
    public const string CncOnlineShortcutName = "Play RA3 - C&C Online.lnk";
    public const string BattleNetShortcutName = "Play RA3 - Battle.net.lnk";

    private readonly string _desktopDir;

    public ShortcutService(string? desktopDir = null)
    {
        _desktopDir = desktopDir ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }

    public string CncOnlineShortcutPath => Path.Combine(_desktopDir, CncOnlineShortcutName);
    public string BattleNetShortcutPath => Path.Combine(_desktopDir, BattleNetShortcutName);

    public QuickLaunchShortcutStatus GetStatus() =>
        new(File.Exists(CncOnlineShortcutPath), File.Exists(BattleNetShortcutPath), _desktopDir);

    public void CreateQuickLaunchShortcuts(string doctorExePath, string? iconPath = null)
    {
        Directory.CreateDirectory(_desktopDir);
        var resolvedIcon = !string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath)
            ? iconPath
            : doctorExePath;

        CreateLnk(
            CncOnlineShortcutPath,
            doctorExePath,
            "--quick-launch cco",
            "Switch to C&C:Online (closes background Battle.net, activates *CCO profile) and launch Red Alert 3",
            resolvedIcon);

        CreateLnk(
            BattleNetShortcutPath,
            doctorExePath,
            "--quick-launch bn",
            "Switch to RA3 Battle.net (clean mirror + *BN profile) and launch RA3 Battle.net Desktop",
            resolvedIcon);
    }

    public int RemoveQuickLaunchShortcuts()
    {
        int removed = 0;
        foreach (var p in new[] { CncOnlineShortcutPath, BattleNetShortcutPath })
        {
            if (File.Exists(p))
            {
                File.Delete(p);
                removed++;
            }
        }
        return removed;
    }

    private static void CreateLnk(string lnkPath, string targetExe, string arguments, string description, string iconPath)
    {
        var workDir = Path.GetDirectoryName(targetExe) ?? "";
        var ps = new StringBuilder();
        ps.AppendLine("$ws = New-Object -ComObject WScript.Shell");
        ps.AppendLine($"$s = $ws.CreateShortcut('{EscapePs(lnkPath)}')");
        ps.AppendLine($"$s.TargetPath = '{EscapePs(targetExe)}'");
        ps.AppendLine($"$s.Arguments = '{EscapePs(arguments)}'");
        ps.AppendLine($"$s.WorkingDirectory = '{EscapePs(workDir)}'");
        ps.AppendLine($"$s.Description = '{EscapePs(description)}'");
        ps.AppendLine($"$s.IconLocation = '{EscapePs(iconPath)},0'");
        ps.AppendLine("$s.Save()");

        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps.ToString()));
        var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -EncodedCommand {encoded}")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start PowerShell to create shortcut.");
        proc.WaitForExit(10000);
        if (proc.ExitCode != 0)
        {
            var err = proc.StandardError.ReadToEnd();
            throw new IOException($"Failed to create shortcut '{lnkPath}': {err}");
        }
    }

    private static string EscapePs(string s) => s.Replace("'", "''");
}
