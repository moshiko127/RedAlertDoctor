namespace RedAlertDoctor.Core.Models;

public enum TargetNetwork
{
    CncOnline,
    Ra3BattleNet,
    OfflineGeneral
}

public enum AppLanguage
{
    Auto,
    English,
    Hebrew,
    Russian
}

public enum AppThemeMode
{
    System,
    Dark,
    Light
}

public enum InstallKind
{
    Steam,
    EaAppOrRetail
}

public enum BackupCategory
{
    ZeroConflictMirror,
    NetworkFiles,
    ProfilesAndCampaign,
    StabilityFixes
}

public enum DiagnosticSeverity
{
    Healthy,
    Info,
    Warning,
    Critical
}

public sealed record MirrorMarker(string SourceInstallPath, DateTimeOffset CreatedAtUtc);

public sealed class GameInstallation
{
    public required string RootPath { get; init; }
    public required InstallKind Kind { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string? PairedBattleNetMirrorPath { get; set; }
    public bool Has112Exe => File.Exists(Path.Combine(RootPath, "Data", "ra3_1.12.game"));
    public bool Has113Exe => File.Exists(Path.Combine(RootPath, "Data", "ra3_1.13.game"));

    public string EditionBadge => Kind == InstallKind.Steam ? "Steam" : "EA App / Retail / Portable";

    public override string ToString() => $"{DisplayName} [{EditionBadge}]";
}

public sealed class BattleNetClientInfo
{
    public required string InstallDir { get; init; }
    public required string DesktopExePath { get; init; }
    public required string SettingsJsonPath { get; init; }
    public string? NativeDllPath { get; init; }
    public string? EasyHookDllPath { get; init; }
    public string? ConfiguredGamePath { get; init; }
    public bool ConnectToCncOnline { get; init; }
    public string? ShutdownWhenCloseWindow { get; init; }
    public DateTimeOffset? SettingsLastWriteUtc { get; init; }
}

public sealed class DoctorSettings
{
    public string? SelectedInstallPath { get; set; }
    public List<string> CustomInstallPaths { get; set; } = [];
    public string? CncOnlineProfile { get; set; }
    public string? BattleNetProfile { get; set; }
    public string? CustomBattleNetExePath { get; set; }
    public TargetNetwork LastTargetNetwork { get; set; } = TargetNetwork.CncOnline;
    public bool SyncGraphicsOnSwitch { get; set; } = true;
    public bool InheritCampaignOnCreate { get; set; } = true;
    public bool AutoCreateMirrorOnBattleNetSwitch { get; set; } = true;
    public AppLanguage Language { get; set; } = AppLanguage.Auto;
    public AppThemeMode Theme { get; set; } = AppThemeMode.System;
}

public sealed class BackupFileEntry
{
    public required string OriginalPath { get; init; }
    public string? BackupRelativeName { get; init; }
    public bool WasCreatedByAction { get; init; }
    public bool ExistedBefore { get; init; }
}

public sealed class BackupRegistryEntry
{
    public required string Hive { get; init; } // HKCU or HKLM
    public required string View { get; init; } // Default, Registry32, Registry64
    public required string SubKey { get; init; }
    public required string ValueName { get; init; }
    public bool ExistedBefore { get; init; }
    public string? ValueKind { get; init; }
    public string? PreviousValue { get; init; }
    public bool SubKeyCreatedByAction { get; init; }
}

public sealed class BackupTransaction
{
    public required string Id { get; init; }
    public required string ActionId { get; init; }
    public required string Description { get; init; }
    public required BackupCategory Category { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public bool IsRestored { get; set; }
    public List<BackupFileEntry> Files { get; init; } = [];
    public List<BackupRegistryEntry> RegistryEntries { get; init; } = [];
}

public sealed record CampaignProgress(int Allied, int Empire, int Soviet, bool HasProfileData)
{
    public int TotalUnlocked => Allied + Empire + Soviet;
    public bool IsAllUnlocked => Allied >= 9 && Empire >= 9 && Soviet >= 9;
    public string Summary => $"Allied {Allied}/9 · Empire {Empire}/9 · Soviet {Soviet}/9";
}

public sealed class ProfileInfo
{
    public required string Name { get; init; }
    public required string FolderPath { get; init; }
    public bool IsActive { get; set; }
    public string NetworkTag { get; set; } = "Unassigned";
    public CampaignProgress Campaign { get; set; } = new(0, 0, 0, false);
    public string Resolution { get; set; } = "Default";
}

public sealed class DiagnosticIssue
{
    public required string Id { get; init; }
    public string? VariantKey { get; init; }
    public string[]? FormatArgs { get; init; }
    public required string Category { get; init; }
    public required string Title { get; init; }
    public required string Finding { get; init; }
    public required string Explanation { get; init; }
    public required DiagnosticSeverity Severity { get; init; }
    public string? PrimaryFixId { get; init; }
    public string? PrimaryFixLabel { get; init; }
    public string? SecondaryFixId { get; init; }
    public string? SecondaryFixLabel { get; init; }
    public bool RequiresElevation { get; init; }
    public bool IsSafeForFixAll { get; init; }
    public string? TargetPath { get; init; }
    public string? ExtraArg { get; init; }
}

public sealed class DiagnosticReport
{
    public required GameInstallation Installation { get; init; }
    public required string InspectedPath { get; init; }
    public required TargetNetwork TargetNetwork { get; init; }
    public bool UsingZeroConflictMirror { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public List<DiagnosticIssue> Issues { get; init; } = [];

    public int CriticalCount => Issues.Count(i => i.Severity == DiagnosticSeverity.Critical);
    public int WarningCount => Issues.Count(i => i.Severity == DiagnosticSeverity.Warning);
    public int HealthyCount => Issues.Count(i => i.Severity == DiagnosticSeverity.Healthy);
}

public sealed record RepairResult(bool Success, string Message, bool RequiredElevation = false);
