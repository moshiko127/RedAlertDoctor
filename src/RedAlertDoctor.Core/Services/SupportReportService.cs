using System.Text;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public static class SupportReportService
{
    public static string BuildRedactedReport(
        DiagnosticReport report,
        string appVersion,
        int totalProfiles,
        string? activeProfileName)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== Red Alert Doctor v{appVersion} — Diagnostic Report ===");
        sb.AppendLine($"Target Network : {report.TargetNetwork}");
        sb.AppendLine($"Install Edition: {report.Installation.EditionBadge}");
        sb.AppendLine($"Inspected Path : {RedactUserPath(report.InspectedPath)}");
        sb.AppendLine($"Zero-Conflict  : {(report.UsingZeroConflictMirror ? "Active (NTFS Mirror)" : "Not active")}");
        sb.AppendLine($"Profiles       : {totalProfiles} detected (active: {(string.IsNullOrWhiteSpace(activeProfileName) ? "<none>" : activeProfileName)})");
        sb.AppendLine($"Summary        : {report.CriticalCount} Critical | {report.WarningCount} Warnings | {report.HealthyCount} Healthy");
        sb.AppendLine();
        sb.AppendLine("--- Findings ---");

        foreach (var issue in report.Issues.OrderByDescending(i => i.Severity))
        {
            sb.AppendLine($"[{issue.Severity.ToString().ToUpperInvariant()}] ({issue.Id}) {issue.Title}");
            sb.AppendLine($"   {RedactUserPath(issue.Finding)}");
        }

        return sb.ToString().TrimEnd();
    }

    public static string RedactUserPath(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var result = input;
        if (!string.IsNullOrWhiteSpace(userProfile))
            result = result.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

        var userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 3)
        {
            result = result.Replace($"\\Users\\{userName}\\", "\\Users\\<USER>\\", StringComparison.OrdinalIgnoreCase);
        }
        return result;
    }
}
