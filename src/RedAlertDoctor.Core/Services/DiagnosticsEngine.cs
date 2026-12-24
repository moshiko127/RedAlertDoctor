using System.Text.Json;
using Microsoft.Win32;
using RedAlertDoctor.Core.Codecs;
using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed class DiagnosticsEngine
{
    private readonly ProfileService _profileSvc;
    private readonly GpInfoVaultService _gpVault;
    private readonly InstallationDiscoveryService _discovery = new();
    private readonly IProcessController _processController;
    private readonly Func<string?, BattleNetClientInfo?> _battleNetFinder;
    private readonly IFirewallInspector _firewallInspector;
    private readonly string? _hostsPath;

    public static readonly Dictionary<string, (string HklmLang, string HkcuLang)> LanguageRegistryMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["english"] = ("English (US)", "English"),
        ["french"] = ("French", "French"),
        ["spanish"] = ("Spanish", "Spanish"),
        ["german"] = ("German", "German"),
        ["hungarian"] = ("Hungarian", "Hungarian"),
        ["italian"] = ("Italian", "Italian"),
        ["polish"] = ("Polish", "Polish"),
        ["thai"] = ("Thai", "Thai"),
        ["czech"] = ("Czech", "Czech"),
        ["russian"] = ("Russian", "Russian"),
        ["korean"] = ("Korean", "Korean"),
        ["chinese_t"] = ("Chinese_t", "Chinese_t"),
        ["chinese_s"] = ("Chinese_s", "Chinese_s")
    };

    public DiagnosticsEngine(
        string? profilesRoot = null,
        string? vaultRoot = null,
        IProcessController? processController = null,
        Func<string?, BattleNetClientInfo?>? battleNetFinder = null,
        IFirewallInspector? firewallInspector = null,
        string? hostsPath = null)
    {
        _profileSvc = new ProfileService(profilesRoot);
        _gpVault = new GpInfoVaultService(vaultRoot);
        _processController = processController ?? new WindowsProcessController();
        _battleNetFinder = battleNetFinder ?? _discovery.FindBattleNetClient;
        _firewallInspector = firewallInspector ?? new WindowsFirewallInspector();
        _hostsPath = hostsPath;
    }

    public DiagnosticReport RunCheckup(GameInstallation install, TargetNetwork target, DoctorSettings settings)
    {
        bool useMirror = target == TargetNetwork.Ra3BattleNet &&
                         !string.IsNullOrWhiteSpace(install.PairedBattleNetMirrorPath) &&
                         Directory.Exists(install.PairedBattleNetMirrorPath);

        string inspectedRoot = useMirror ? install.PairedBattleNetMirrorPath! : install.RootPath;
        string dataDir = Path.Combine(inspectedRoot, "Data");

        var report = new DiagnosticReport
        {
            Installation = install,
            InspectedPath = inspectedRoot,
            TargetNetwork = target,
            UsingZeroConflictMirror = useMirror
        };

        CheckD1TacitusDsound(report, dataDir, install, target, useMirror);
        CheckD2DuplicateProxies(report, inspectedRoot, dataDir, target);
        CheckD3IfeoHijacks(report, target);
        CheckD4RegistryLanguageAndCdKey(report, install, inspectedRoot, dataDir);
        CheckD5VersionSkuDefAndCommunityPatch(report, inspectedRoot, dataDir, target, useMirror);
        CheckD6LargeAddressAware(report, dataDir, target);
        CheckD7NonAsciiPaths(report, inspectedRoot);
        CheckD8OptionsIniHygiene(report);
        CheckD9WindowsStability(report, inspectedRoot, dataDir, install.Kind);
        CheckD10GpInfoAndSteamCloud(report, dataDir, install.Kind, target);
        CheckD11BattleNetClient(report, install, target, settings);
        CheckD12RunningProcessConflicts(report, target, settings);
        CheckD13LegacyHostsFile(report, target);
        CheckD14WindowsFirewall(report, dataDir, target, useMirror);
        CheckD15ReadOnlyProfileFiles(report);

        return report;
    }

    private static void CheckD1TacitusDsound(DiagnosticReport report, string dataDir, GameInstallation install, TargetNetwork target, bool useMirror)
    {
        var dsound = Path.Combine(dataDir, "dsound.dll");
        var dsoundDisabled = Path.Combine(dataDir, "dsound.dll.disabled");
        var dsoundBkp = Path.Combine(dataDir, "dsound.dll.bkp");
        var tacitusIni = Path.Combine(dataDir, "Tacitus.ini");
        bool hasActive = File.Exists(dsound);
        bool hasDisabled = File.Exists(dsoundDisabled) || File.Exists(dsoundBkp);
        bool isCcoEnabledInIni = ReadTacitusOnlineFlag(tacitusIni);

        if (target == TargetNetwork.CncOnline)
        {
            if (hasActive && isCcoEnabledInIni)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D1", VariantKey = "D1_CCO_HEALTHY", Category = "Network & Hooks", Title = "Tacitus (C&C:Online Hook)",
                    Severity = DiagnosticSeverity.Healthy,
                    Finding = "Data\\dsound.dll is active with EnableOnlineCCO = true.",
                    Explanation = "Your game is configured to route GameSpy/FESL connections cleanly to C&C:Online."
                });
            }
            else if (hasActive && !isCcoEnabledInIni)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D1", VariantKey = "D1_CCO_INI_DISABLED", Category = "Network & Hooks", Title = "Tacitus Online Mode Disabled in Tacitus.ini",
                    Severity = DiagnosticSeverity.Warning,
                    Finding = "Data\\dsound.dll is present, but EnableOnlineCCO or TacitusEnabled is false in Tacitus.ini.",
                    Explanation = "Game will not redirect to C&C:Online servers until EnableOnlineCCO = true.",
                    PrimaryFixId = "enable_tacitus_ini", PrimaryFixLabel = "Enable C&C:Online in Tacitus.ini",
                    IsSafeForFixAll = true, TargetPath = tacitusIni
                });
            }
            else if (hasDisabled)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D1", VariantKey = "D1_CCO_DSOUND_DISABLED", Category = "Network & Hooks", Title = "Tacitus (Data\\dsound.dll) Is Currently Disabled",
                    Severity = DiagnosticSeverity.Critical,
                    Finding = "Found disabled Tacitus file (dsound.dll.disabled / .bkp) instead of active dsound.dll.",
                    Explanation = "Without active dsound.dll (or another C&C:Online hook), Red Alert 3 tries to reach EA's dead 2008 servers.",
                    PrimaryFixId = "enable_dsound", PrimaryFixLabel = "Re-enable Data\\dsound.dll",
                    IsSafeForFixAll = true, TargetPath = dataDir
                });
            }
            else
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D1", VariantKey = "D1_CCO_MISSING", Category = "Network & Hooks", Title = "Tacitus (C&C:Online) Not Detected in Data\\",
                    Severity = DiagnosticSeverity.Warning,
                    Finding = "No Data\\dsound.dll found in this installation.",
                    Explanation = "Install Tacitus from cnc-online.net (or use Cnc Online Proxy) to connect to C&C:Online.",
                    PrimaryFixId = "open_cco_site", PrimaryFixLabel = "Open cnc-online.net"
                });
            }
        }
        else if (target == TargetNetwork.Ra3BattleNet)
        {
            if (hasActive)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D1", VariantKey = "D1_BN_CONFLICT", FormatArgs = [dataDir], Category = "Network & Hooks", Title = "CRITICAL: Tacitus (dsound.dll) Conflicts With RA3 Battle.net",
                    Severity = DiagnosticSeverity.Critical,
                    Finding = $"Active Data\\dsound.dll detected inside '{dataDir}'.",
                    Explanation = "Windows automatically loads Data\\dsound.dll even when launching from RA3 Battle.net, causing double WinSock/SSL/DirectSound hooks with NativeDll.dll and breaking login on BOTH networks.",
                    PrimaryFixId = "disable_dsound", PrimaryFixLabel = "Disable dsound.dll (.disabled)",
                    SecondaryFixId = useMirror ? null : "create_mirror",
                    SecondaryFixLabel = useMirror ? null : "Create Zero-Conflict Mirror (~10 MB)",
                    IsSafeForFixAll = true, TargetPath = dataDir
                });
            }
            else
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D1", VariantKey = useMirror ? "D1_BN_HEALTHY_MIRROR" : "D1_BN_HEALTHY_INPLACE", Category = "Network & Hooks", Title = "No Tacitus Conflict for RA3 Battle.net",
                    Severity = DiagnosticSeverity.Healthy,
                    Finding = useMirror
                        ? "Zero-Conflict NTFS Mirror is clean (no Data\\dsound.dll)."
                        : "Data\\dsound.dll is absent/disabled; NativeDll.dll can inject cleanly.",
                    Explanation = "No DLL-hijack collision will occur when launching via RA3 Battle.net."
                });
            }
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D1", VariantKey = "D1_OFFLINE_INFO",
                FormatArgs = [hasActive ? "Data\\dsound.dll is active (fine for offline/campaign)." : "Data\\dsound.dll is not active."],
                Category = "Network & Hooks", Title = "Tacitus Hook Status (Offline)",
                Severity = DiagnosticSeverity.Info,
                Finding = hasActive ? "Data\\dsound.dll is active (fine for offline/campaign)." : "Data\\dsound.dll is not active.",
                Explanation = "Offline skirmish and campaign work either way; disable dsound.dll only if troubleshooting D3D9 overlay crashes.",
                PrimaryFixId = hasActive ? "disable_dsound" : null,
                PrimaryFixLabel = hasActive ? "Disable dsound.dll" : null,
                TargetPath = dataDir
            });
        }
    }

    private static void CheckD2DuplicateProxies(DiagnosticReport report, string root, string dataDir, TargetNetwork target)
    {
        bool hasDsound = File.Exists(Path.Combine(dataDir, "dsound.dll"));
        bool hasWinmm = File.Exists(Path.Combine(dataDir, "winmm.dll"));
        bool hasRootDsound = File.Exists(Path.Combine(root, "dsound.dll"));
        bool hasRootWinmm = File.Exists(Path.Combine(root, "winmm.dll"));
        bool hasRa3BnDelegate = CheckWinmmHasRa3BnDelegate(Path.Combine(root, "config.json"));

        if (target == TargetNetwork.Ra3BattleNet && (hasRootDsound || hasRootWinmm))
        {
            var dllName = hasRootDsound ? "dsound.dll" : "winmm.dll";
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D2", VariantKey = "D2_ROOT_PROXY", FormatArgs = [dllName], Category = "Network & Hooks",
                Title = $"Stray {dllName} Found in Game Root Folder",
                Severity = DiagnosticSeverity.Critical,
                Finding = $"Found {dllName} inside '{root}' (outside Data\\).",
                Explanation = "A proxy DLL placed in the game root folder can intercept RA3.exe / game launches and conflict with RA3 Battle.net.",
                PrimaryFixId = hasRootDsound ? "disable_dsound" : "disable_winmm",
                PrimaryFixLabel = $"Disable root {dllName}",
                IsSafeForFixAll = true, TargetPath = root
            });
            return;
        }

        if (hasDsound && hasWinmm)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D2", VariantKey = "D2_DUPLICATE_PROXIES", Category = "Network & Hooks", Title = "Duplicate Proxy DLLs (dsound.dll + winmm.dll)",
                Severity = DiagnosticSeverity.Critical,
                Finding = "Both Data\\dsound.dll (Tacitus) and Data\\winmm.dll (Cnc Online Proxy) are present simultaneously.",
                Explanation = "Both DLLs hook ws2_32 and patch SSL at the same memory addresses, breaking all multiplayer connections.",
                PrimaryFixId = "disable_winmm", PrimaryFixLabel = "Disable Data\\winmm.dll",
                IsSafeForFixAll = true, TargetPath = dataDir
            });
        }
        else if (target == TargetNetwork.Ra3BattleNet && hasWinmm && !hasRa3BnDelegate)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D2", VariantKey = "D2_WINMM_NO_DELEGATE", Category = "Network & Hooks", Title = "Cnc Online Proxy (winmm.dll) Active Without Battle.net Delegation",
                Severity = DiagnosticSeverity.Critical,
                Finding = "Data\\winmm.dll is active, and config.json does not set ra3bn.delegate = true.",
                Explanation = "winmm.dll will redirect GameSpy traffic away from RA3 Battle.net.",
                PrimaryFixId = "disable_winmm", PrimaryFixLabel = "Disable Data\\winmm.dll",
                IsSafeForFixAll = true, TargetPath = dataDir
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D2", VariantKey = "D2_HEALTHY", Category = "Network & Hooks", Title = "Proxy DLL Isolation",
                Severity = DiagnosticSeverity.Healthy,
                Finding = "No conflicting duplicate proxy DLLs (winmm.dll + dsound.dll) found.",
                Explanation = "Only a single clean network hook layer is present."
            });
        }
    }

    private static void CheckD3IfeoHijacks(DiagnosticReport report, TargetNetwork target)
    {
        var badEntries = new List<string>();
        var knownGood = new List<string>();

        foreach (var exeName in new[] { "RA3.exe", "ra3_1.12.game", "ra3_1.13.game" })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var key = baseKey.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\{exeName}", false);
                    var dbg = key?.GetValue("Debugger")?.ToString()?.Trim('"');
                    if (string.IsNullOrWhiteSpace(dbg)) continue;

                    bool isGameBinary = exeName.EndsWith(".game", StringComparison.OrdinalIgnoreCase);
                    bool targetExists = File.Exists(dbg);

                    if (isGameBinary || !targetExists || dbg.Contains("cnc-online", StringComparison.OrdinalIgnoreCase))
                    {
                        var tag = $"{view}:{exeName} -> {dbg}";
                        if (!badEntries.Contains(tag)) badEntries.Add(tag);
                    }
                    else
                    {
                        var tag = $"{exeName} -> {Path.GetFileName(dbg)}";
                        if (!knownGood.Contains(tag)) knownGood.Add(tag);
                    }
                }
                catch { }
            }
        }

        if (badEntries.Count > 0)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D3", VariantKey = "D3_BAD_IFEO", FormatArgs = [string.Join("; ", badEntries)], Category = "Registry & Language", Title = "Legacy / Broken IFEO Launcher Hijack Detected",
                Severity = DiagnosticSeverity.Critical,
                Finding = string.Join("; ", badEntries),
                Explanation = "An Image File Execution Options Debugger entry on ra3_1.12.game (or pointing to a deleted launcher) hijacks game launches for BOTH C&C:Online and RA3 Battle.net.",
                PrimaryFixId = "clean_ifeo", PrimaryFixLabel = "Remove Broken IFEO Debugger Values",
                RequiresElevation = true, IsSafeForFixAll = true
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D3", VariantKey = knownGood.Count > 0 ? "D3_HEALTHY_WITH_HOOK" : "D3_HEALTHY_NONE",
                FormatArgs = knownGood.Count > 0 ? [string.Join(", ", knownGood)] : null,
                Category = "Registry & Language", Title = "IFEO Launcher Hooks",
                Severity = DiagnosticSeverity.Healthy,
                Finding = knownGood.Count > 0 ? $"Clean launcher hook: {string.Join(", ", knownGood)}" : "No conflicting IFEO debugger hooks found.",
                Explanation = "No legacy Revora or broken IFEO entries are intercepting ra3_1.12.game."
            });
        }
    }

    private static void CheckD4RegistryLanguageAndCdKey(DiagnosticReport report, GameInstallation install, string inspectedRoot, string dataDir)
    {
        var installedLangs = DetectInstalledSkuDefLanguages(inspectedRoot);
        string? regInstallDir = null;
        string? regHklmLang = null;
        string? regHkcuLang = null;

        try
        {
            using var hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using var eaKey = hklm32.OpenSubKey(@"SOFTWARE\Electronic Arts\Electronic Arts\Red Alert 3", false);
            regInstallDir = eaKey?.GetValue("Install Dir")?.ToString();
            regHklmLang = eaKey?.GetValue("language")?.ToString();

            using var hkcuKey = Registry.CurrentUser.OpenSubKey(@"Software\Electronic Arts\Electronic Arts\Red Alert 3", false);
            regHkcuLang = hkcuKey?.GetValue("language")?.ToString();
        }
        catch { }

        bool dirMismatch = string.IsNullOrWhiteSpace(regInstallDir) || !Directory.Exists(regInstallDir);
        bool langMismatch = installedLangs.Count > 0 &&
            (string.IsNullOrWhiteSpace(regHkcuLang) ||
             !installedLangs.Any(l => regHkcuLang.Equals(l, StringComparison.OrdinalIgnoreCase) ||
                                      (LanguageRegistryMap.TryGetValue(l, out var pair) &&
                                       (pair.HkcuLang.Equals(regHkcuLang, StringComparison.OrdinalIgnoreCase) ||
                                        pair.HklmLang.Equals(regHklmLang, StringComparison.OrdinalIgnoreCase)))));

        if (dirMismatch || langMismatch)
        {
            var preferredLang = installedLangs.FirstOrDefault() ?? "english";
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D4_REG", VariantKey = "D4_REG_MISMATCH",
                FormatArgs = [regInstallDir ?? "<missing>", regHklmLang ?? "<missing>", regHkcuLang ?? "<missing>", string.Join(", ", installedLangs)],
                Category = "Registry & Language", Title = "EA Registry / Language Pack Mismatch",
                Severity = DiagnosticSeverity.Warning,
                Finding = $"Registry Install Dir='{regInstallDir ?? "<missing>"}', HKLM lang='{regHklmLang ?? "<missing>"}', HKCU lang='{regHkcuLang ?? "<missing>"}'; installed SkuDef languages: {string.Join(", ", installedLangs)}.",
                Explanation = "Mismatched EA language pack or registry entries cause startup failures or missing text.",
                PrimaryFixId = "repair_registry_lang", PrimaryFixLabel = $"Repair Registry & Align Language ({preferredLang})",
                RequiresElevation = true, IsSafeForFixAll = true, TargetPath = install.RootPath, ExtraArg = preferredLang
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D4_REG", VariantKey = "D4_REG_HEALTHY", FormatArgs = [regHkcuLang ?? ""], Category = "Registry & Language", Title = "EA Registry & Language Alignment",
                Severity = DiagnosticSeverity.Healthy,
                Finding = $"Install Dir valid; language aligned ({regHkcuLang}).",
                Explanation = "Registry keys match the installed language pack files."
            });
        }

        // Steam-ONLY SecuROM paul.dll warning (Review Focus #4: NEVER shown on Retail/Portable!)
        if (install.Kind == InstallKind.Steam && File.Exists(Path.Combine(dataDir, "paul.dll")))
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D4_PAUL", VariantKey = "D4_PAUL", Category = "Registry & Language", Title = "Retail SecuROM DLL (paul.dll) Inside Steam Install",
                Severity = DiagnosticSeverity.Warning,
                Finding = "Data\\paul.dll detected inside a Steam installation.",
                Explanation = "Old retail EA language packs drop paul.dll (SecuROM DRM), which rejects Steam keys and triggers 'Invalid CD-Key' errors.",
                PrimaryFixId = "disable_paul_dll", PrimaryFixLabel = "Move paul.dll to paul.dll.disabled",
                IsSafeForFixAll = false, TargetPath = dataDir
            });
        }
    }

    private static void CheckD5VersionSkuDefAndCommunityPatch(DiagnosticReport report, string inspectedRoot, string dataDir, TargetNetwork target, bool useMirror)
    {
        bool has112 = File.Exists(Path.Combine(dataDir, "ra3_1.12.game"));
        if (!has112)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D5_112", VariantKey = "D5_112_MISSING", Category = "Game Integrity & Patches", Title = "Missing Data\\ra3_1.12.game",
                Severity = target == TargetNetwork.Ra3BattleNet ? DiagnosticSeverity.Critical : DiagnosticSeverity.Warning,
                Finding = "Data\\ra3_1.12.game was not found.",
                Explanation = "RA3 Battle.net strictly requires Red Alert 3 version 1.12 (its NativeDll address table fails on 1.13)."
            });
        }

        var cpSkuDef = Path.Combine(inspectedRoot, "CommunityPatch", "RA3_.SkuDef");
        if (target == TargetNetwork.Ra3BattleNet && !useMirror && Directory.Exists(inspectedRoot))
        {
            var cpBlockingSkuDefs = Directory.EnumerateFiles(inspectedRoot, "RA3_*_1.1?.SkuDef")
                .Where(f => f.EndsWith("_1.13.SkuDef", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith("_1.14.SkuDef", StringComparison.OrdinalIgnoreCase))
                .Where(f =>
                {
                    try { return File.ReadAllText(f).Contains("CommunityPatch", StringComparison.OrdinalIgnoreCase); }
                    catch { return false; }
                })
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToList();

            if (cpBlockingSkuDefs.Count > 0)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D5_BN_CP", VariantKey = "D5_BN_CP_CONFLICT",
                    FormatArgs = [string.Join(", ", cpBlockingSkuDefs)],
                    Category = "Game Integrity & Patches",
                    Title = "CRITICAL: Community Patch 1.12.8 SkuDef Active in Battle.net Folder",
                    Severity = DiagnosticSeverity.Critical,
                    Finding = $"Found Community Patch SkuDef(s): {string.Join(", ", cpBlockingSkuDefs)}.",
                    Explanation = "RA3 Battle.net expects vanilla 1.12; loading Community Patch 1.12.8 on Battle.net causes version mismatches and prevents joining Battle.net rooms. Enable Zero-Conflict Mirror (keeps 1.12.8 untouched for C&C:Online!) or pause these SkuDefs.",
                    PrimaryFixId = "create_mirror", PrimaryFixLabel = "Create Zero-Conflict Mirror (~10 MB)",
                    SecondaryFixId = "pause_1128_for_bn", SecondaryFixLabel = "Pause 1.12.8 SkuDef for Battle.net",
                    IsSafeForFixAll = false, TargetPath = inspectedRoot
                });
            }
        }

        if (target == TargetNetwork.CncOnline && File.Exists(cpSkuDef))
        {
            var lang = DetectInstalledSkuDefLanguages(inspectedRoot).FirstOrDefault() ?? "english";
            var sku113 = Path.Combine(inspectedRoot, $"RA3_{lang}_1.13.SkuDef");
            var sku114 = Path.Combine(inspectedRoot, $"RA3_{lang}_1.14.SkuDef");

            bool active113 = File.Exists(sku113) && File.ReadAllText(sku113).Contains("CommunityPatch\\RA3_.SkuDef", StringComparison.OrdinalIgnoreCase);
            bool active114 = File.Exists(sku114) && File.ReadAllText(sku114).Contains("CommunityPatch\\RA3_.SkuDef", StringComparison.OrdinalIgnoreCase);

            if (!active113 && !active114)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D5_1128", VariantKey = "D5_1128_INACTIVE", FormatArgs = [lang], Category = "Game Integrity & Patches", Title = "Community Patch 1.12.8 Installed But Inactive (Reset by Steam Verify?)",
                    Severity = DiagnosticSeverity.Warning,
                    Finding = $"CommunityPatch\\RA3_.SkuDef exists, but RA3_{lang}_1.13.SkuDef does not load it.",
                    Explanation = "Steam 'Verify integrity' resets RA3_english_1.13.SkuDef back to vanilla 1.13 while leaving CommunityPatch\\ intact.",
                    PrimaryFixId = "repair_1128_113", PrimaryFixLabel = "Re-enable 1.12.8 in 1.13.SkuDef",
                    SecondaryFixId = "create_1128_114", SecondaryFixLabel = "Create Steam-Proof 1.14.SkuDef",
                    IsSafeForFixAll = true, TargetPath = inspectedRoot, ExtraArg = lang
                });
            }
            else
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D5_1128", VariantKey = active114 ? "D5_1128_ACTIVE_114" : "D5_1128_ACTIVE_113", FormatArgs = [lang], Category = "Game Integrity & Patches", Title = "Community Patch 1.12.8 Active",
                    Severity = DiagnosticSeverity.Healthy,
                    Finding = active114 ? $"Active via Steam-proof RA3_{lang}_1.14.SkuDef." : $"Active via RA3_{lang}_1.13.SkuDef.",
                    Explanation = "Community Patch 1.12.8 is properly wired into your game SkuDef.",
                    SecondaryFixId = !active114 ? "create_1128_114" : null,
                    SecondaryFixLabel = !active114 ? "Add Steam-Proof 1.14.SkuDef" : null,
                    TargetPath = inspectedRoot, ExtraArg = lang
                });
            }
        }
    }

    private static void CheckD6LargeAddressAware(DiagnosticReport report, string dataDir, TargetNetwork target)
    {
        var exe112 = Path.Combine(dataDir, "ra3_1.12.game");
        if (!File.Exists(exe112)) return;

        bool isLaa = false;
        try { isLaa = PeLaaPatcher.IsLargeAddressAware(exe112); } catch { }

        if (isLaa)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D6", VariantKey = "D6_LAA_HEALTHY", Category = "Game Integrity & Patches", Title = "4GB / Large Address Aware (LAA)",
                Severity = DiagnosticSeverity.Healthy,
                Finding = "Data\\ra3_1.12.game has 4GB/LAA enabled (0x0020).",
                Explanation = "Allows RA3 to use up to 4 GB of RAM instead of 2 GB, preventing out-of-memory crashes in Corona & large maps."
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D6", VariantKey = "D6_LAA_OFF", Category = "Game Integrity & Patches", Title = "4GB / Large Address Aware Disabled on ra3_1.12.game",
                Severity = target == TargetNetwork.Ra3BattleNet ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info,
                Finding = "Data\\ra3_1.12.game is limited to 2 GB RAM.",
                Explanation = "Enabling the 4GB PE flag prevents crashes on heavy Battle.net mods (Corona, RA3E) and 6-8 player maps. Steam Verify resets this flag.",
                PrimaryFixId = "enable_laa", PrimaryFixLabel = "Enable 4GB / LAA Patch",
                IsSafeForFixAll = target == TargetNetwork.Ra3BattleNet, TargetPath = exe112
            });
        }
    }

    private static void CheckD7NonAsciiPaths(DiagnosticReport report, string inspectedRoot)
    {
        bool rootNonAscii = inspectedRoot.Any(c => c > 127);
        var badSkudefs = Directory.Exists(inspectedRoot)
            ? Directory.EnumerateFiles(inspectedRoot, "*.SkuDef").Where(f => Path.GetFileName(f).Any(c => c > 127)).ToList()
            : [];

        if (rootNonAscii || badSkudefs.Count > 0)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D7", VariantKey = "D7_NON_ASCII", FormatArgs = [inspectedRoot], Category = "Game Integrity & Patches", Title = "Non-ASCII Characters in Game Path / SkuDef",
                Severity = DiagnosticSeverity.Critical,
                Finding = $"Non-ASCII path detected: '{inspectedRoot}'.",
                Explanation = "Red Alert 3's 2008 C-string loader fails to load maps or mods when the install folder or .SkuDef contains Hebrew/Chinese/Unicode characters. Move the game to an English-only path."
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D7", VariantKey = "D7_HEALTHY", Category = "Game Integrity & Patches", Title = "Install Path ASCII Check",
                Severity = DiagnosticSeverity.Healthy,
                Finding = "Game path and .SkuDef filenames use safe ASCII characters.",
                Explanation = "No encoding or path-loading errors expected."
            });
        }
    }

    private void CheckD8OptionsIniHygiene(DiagnosticReport report)
    {
        var current = _profileSvc.GetCurrentProfileName();
        if (string.IsNullOrWhiteSpace(current)) return;

        var optPath = Path.Combine(_profileSvc.ProfilesRoot, current, "Options.ini");
        if (!File.Exists(optPath)) return;

        var (_, changes) = OptionsIniSanitizer.Sanitize(File.ReadAllText(optPath));
        if (changes.Count > 0)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D8", VariantKey = "D8_BROKEN", FormatArgs = [current, string.Join("; ", changes)], Category = "Profiles & Cloud", Title = $"Broken Multiplayer Settings in '{current}\\Options.ini'",
                Severity = DiagnosticSeverity.Warning,
                Finding = string.Join("; ", changes),
                Explanation = "Stale GameSpyIPAddress or FirewallPortOverride entries frequently block lobby/match connections.",
                PrimaryFixId = "sanitize_options", PrimaryFixLabel = "Clean Options.ini",
                IsSafeForFixAll = true, TargetPath = optPath
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D8", VariantKey = "D8_HEALTHY", FormatArgs = [current], Category = "Profiles & Cloud", Title = $"Active Profile Options.ini ('{current}')",
                Severity = DiagnosticSeverity.Healthy,
                Finding = "No stale GameSpyIPAddress or FirewallPortOverride entries.",
                Explanation = "Active profile network settings are clean."
            });
        }
    }

    private static void CheckD9WindowsStability(DiagnosticReport report, string inspectedRoot, string dataDir, InstallKind kind)
    {
        // High-DPI compatibility flag on ra3_1.12.game
        var exe112 = Path.Combine(dataDir, "ra3_1.12.game");
        bool hasDpiFix = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers", false);
            var val = key?.GetValue(exe112)?.ToString() ?? "";
            hasDpiFix = val.Contains("HIGHDPIAWARE", StringComparison.OrdinalIgnoreCase);
        }
        catch { }

        if (!hasDpiFix && File.Exists(exe112))
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D9_DPI", VariantKey = "D9_DPI_MISSING", Category = "Windows & Graphics", Title = "High-DPI Scaling Override Not Set",
                Severity = DiagnosticSeverity.Info,
                Finding = "HIGHDPIAWARE compatibility flag is not set for ra3_1.12.game.",
                Explanation = "Setting High-DPI override prevents 'Pure Virtual Function Called' crashes when changing resolution on 1440p/4K or scaled displays.",
                PrimaryFixId = "apply_highdpi", PrimaryFixLabel = "Apply High-DPI Fix (No UAC)",
                IsSafeForFixAll = true, TargetPath = exe112
            });
        }
        else if (hasDpiFix)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D9_DPI", VariantKey = "D9_DPI_HEALTHY", Category = "Windows & Graphics", Title = "High-DPI Compatibility",
                Severity = DiagnosticSeverity.Healthy,
                Finding = "HIGHDPIAWARE is configured for ra3_1.12.game.",
                Explanation = "Protected against Windows display scaling resolution crashes."
            });
        }

        // DirectX 9 runtime check (d3dx9_35.dll)
        bool hasDx9 = File.Exists(Path.Combine(inspectedRoot, "d3dx9_35.dll")) ||
                      File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "d3dx9_35.dll")) ||
                      File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "d3dx9_35.dll"));
        if (!hasDx9)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D9_DX9", VariantKey = "D9_DX9_MISSING", Category = "Windows & Graphics", Title = "Missing DirectX 9 Runtime (d3dx9_35.dll)",
                Severity = DiagnosticSeverity.Warning,
                Finding = "d3dx9_35.dll was not found in System32/SysWOW64 or the game folder.",
                Explanation = "Red Alert 3 requires Microsoft's DirectX End-User Runtimes (June 2010) to start on Windows 10/11.",
                PrimaryFixId = "open_dx9_site", PrimaryFixLabel = "Open Microsoft DX9 Download"
            });
        }

        // Overlay stack advisory (Steam only)
        if (kind == InstallKind.Steam &&
            File.Exists(Path.Combine(inspectedRoot, "d3d9.dll")) &&
            File.Exists(Path.Combine(dataDir, "dsound.dll")))
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D9_OVERLAY", VariantKey = "D9_OVERLAY", Category = "Windows & Graphics", Title = "Graphics Overlay Stack Advisory (DXVK + Tacitus + Steam)",
                Severity = DiagnosticSeverity.Info,
                Finding = "Both DXVK (d3d9.dll) and Tacitus (dsound.dll ImGui) are active in this Steam install.",
                Explanation = "Recommended: Disable 'Enable the Steam Overlay while in-game' in Steam -> RA3 Properties to avoid Alt-Tab freezes and 32-bit Access Violation crashes."
            });
        }
    }

    private void CheckD10GpInfoAndSteamCloud(DiagnosticReport report, string dataDir, InstallKind kind, TargetNetwork target)
    {
        var gpPath = Path.Combine(dataDir, "gp.info");
        var attributed = _gpVault.GetAttributedNetwork(dataDir);
        if (target != TargetNetwork.OfflineGeneral && File.Exists(gpPath) && attributed.HasValue && attributed.Value != target)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D10_GP", VariantKey = "D10_GP_STALE", FormatArgs = [attributed.Value.ToString(), target.ToString()], Category = "Profiles & Cloud", Title = "Stale Data\\gp.info From Other Network",
                Severity = DiagnosticSeverity.Warning,
                Finding = $"Data\\gp.info is currently attributed to {attributed.Value}, not {target}.",
                Explanation = "Cached GameSpy profile IDs from one network can cause weird nickname/login conflicts on the other network.",
                PrimaryFixId = "swap_gpinfo", PrimaryFixLabel = $"Swap gp.info for {target}",
                IsSafeForFixAll = true, TargetPath = dataDir, ExtraArg = target.ToString()
            });
        }

        if (kind == InstallKind.Steam)
        {
            var steamPath = _discovery.FindSteamPath();
            if (!string.IsNullOrEmpty(steamPath))
            {
                var cloudLog = Path.Combine(steamPath, "logs", "cloud_log.txt");
                if (File.Exists(cloudLog))
                {
                    try
                    {
                        var lines = ReadTailLines(cloudLog, 60);
                        bool hasConflict = lines.Any(l => l.Contains("[AppID 17480]") && l.Contains("Sync conflict", StringComparison.OrdinalIgnoreCase));
                        if (hasConflict)
                        {
                            report.Issues.Add(new DiagnosticIssue
                            {
                                Id = "D10_CLOUD", VariantKey = "D10_CLOUD", Category = "Profiles & Cloud", Title = "Pending Steam Cloud Sync Conflict (AppID 17480)",
                                Severity = DiagnosticSeverity.Warning,
                                Finding = "Steam cloud_log.txt shows an unresolved Sync Conflict for Red Alert 3.",
                                Explanation = "Happens when RA3 is launched outside Steam (e.g., RA3 Battle.net). Open Steam -> Red Alert 3 -> click Cloud Status and choose 'Local Save' to sync cleanly."
                            });
                        }
                    }
                    catch { }
                }
            }
        }
    }

    private void CheckD11BattleNetClient(DiagnosticReport report, GameInstallation install, TargetNetwork target, DoctorSettings settings)
    {
        if (target != TargetNetwork.Ra3BattleNet) return;

        var bn = _battleNetFinder(settings.CustomBattleNetExePath);
        if (bn is null)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D11", VariantKey = "D11_MISSING", Category = "Network & Hooks", Title = "RA3 Battle.net Client Not Found",
                Severity = DiagnosticSeverity.Warning,
                Finding = "Could not locate Ra3.BattleNet.Desktop.exe in %LOCALAPPDATA%\\Programs\\RA3BattleNet or Registry.",
                Explanation = "Install RA3 Battle.net from ra3battle.net (or point to it manually in Switch & Play).",
                PrimaryFixId = "open_bn_site", PrimaryFixLabel = "Open ra3battle.net"
            });
            return;
        }

        var expectedPath = InstallationDiscoveryService.NormalizeDir(
            !string.IsNullOrWhiteSpace(install.PairedBattleNetMirrorPath) ? install.PairedBattleNetMirrorPath : install.RootPath);
        var actualPath = InstallationDiscoveryService.NormalizeDir(bn.ConfiguredGamePath);

        if (bn.NativeDllPath is null)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D11_NATIVEDLL", VariantKey = "D11_NATIVEDLL_MISSING", FormatArgs = [bn.InstallDir],
                Category = "Network & Hooks", Title = "CRITICAL: RA3 Battle.net NativeDll.dll Missing (Quarantined by Antivirus?)",
                Severity = DiagnosticSeverity.Critical,
                Finding = $"NativeDll.dll was not found inside '{bn.InstallDir}'.",
                Explanation = "Without NativeDll.dll, RA3 Battle.net cannot connect to Battle.net servers. Windows Defender or third-party antivirus software frequently quarantines NativeDll.dll — restore it from Protection History, add an exclusion for the RA3BattleNet folder, and reopen RA3 Battle.net so it redownloads.",
                PrimaryFixId = "open_bn_folder", PrimaryFixLabel = "Open RA3BattleNet Folder",
                TargetPath = bn.InstallDir
            });
        }

        if (!string.Equals(expectedPath, actualPath, StringComparison.OrdinalIgnoreCase))
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D11", VariantKey = "D11_PATH_MISMATCH", FormatArgs = [bn.ConfiguredGamePath ?? "<unset>", expectedPath], Category = "Network & Hooks", Title = "RA3 Battle.net GamePath Mismatch",
                Severity = DiagnosticSeverity.Warning,
                Finding = $"Battle.net Settings.json points to '{bn.ConfiguredGamePath ?? "<unset>"}' instead of '{expectedPath}'.",
                Explanation = "Aligning GamePath ensures RA3 Battle.net launches the exact clean installation Doctor verified.",
                PrimaryFixId = "align_bn_gamepath", PrimaryFixLabel = "Align Battle.net GamePath",
                IsSafeForFixAll = true, TargetPath = bn.SettingsJsonPath, ExtraArg = expectedPath + "\\"
            });
        }
        else if (bn.NativeDllPath is not null)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D11", VariantKey = "D11_HEALTHY", FormatArgs = [Path.GetFileName(bn.DesktopExePath), "OK"], Category = "Network & Hooks", Title = "RA3 Battle.net Client & NativeDll",
                Severity = DiagnosticSeverity.Healthy,
                Finding = $"Detected {Path.GetFileName(bn.DesktopExePath)} (NativeDll OK) aligned with target folder.",
                Explanation = "RA3 Battle.net client is installed and configured for the active folder."
            });
        }
        if (bn.ConnectToCncOnline)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D11_CCO_FLAG", VariantKey = "D11_CCO_FLAG", Category = "Network & Hooks", Title = "RA3 Battle.net Set to 'Connect to C&C:Online'",
                Severity = DiagnosticSeverity.Warning,
                Finding = "RA3BattleNetData\\Settings.json has ConnectToCncOnline = true.",
                Explanation = "While this option is enabled, RA3 Battle.net routes your game to C&C:Online instead of RA3 Battle.net servers.",
                PrimaryFixId = "disable_bn_cco_flag", PrimaryFixLabel = "Switch Back to Battle.net Server",
                IsSafeForFixAll = true, TargetPath = bn.SettingsJsonPath
            });
        }

        if (!string.IsNullOrWhiteSpace(bn.ShutdownWhenCloseWindow) &&
            !bn.ShutdownWhenCloseWindow.Equals("shutdown", StringComparison.OrdinalIgnoreCase))
        {
            bool minimizes = bn.ShutdownWhenCloseWindow.Equals("minimize", StringComparison.OrdinalIgnoreCase);
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D11_TRAY", VariantKey = minimizes ? "D11_TRAY_MINIMIZE" : "D11_TRAY_ASK", FormatArgs = [bn.ShutdownWhenCloseWindow], Category = "Network & Hooks",
                Title = minimizes
                    ? "RA3 Battle.net Minimizes to Tray on Close (Background Auto-Inject Trap)"
                    : "RA3 Battle.net Close Action Set to Prompt ('alwaysask')",
                Severity = minimizes ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info,
                Finding = $"Settings.json has ShutdownWhenCloseWindow = '{bn.ShutdownWhenCloseWindow}'.",
                Explanation = "If RA3 Battle.net stays minimized in the system tray when you press X, its background InjectorService continues auto-injecting NativeDll.dll into C&C:Online launches. Setting this to 'shutdown' ensures clicking X exits cleanly.",
                PrimaryFixId = "set_bn_close_shutdown", PrimaryFixLabel = "Set Close Button (X) to Exit Cleanly",
                IsSafeForFixAll = minimizes, TargetPath = bn.SettingsJsonPath
            });
        }
    }

    private void CheckD12RunningProcessConflicts(DiagnosticReport report, TargetNetwork target, DoctorSettings settings)
    {
        var runningBn = _processController.GetRunningBattleNetProcesses();
        var runningGame = _processController.GetRunningGameProcesses();

        if (runningGame.Count > 0)
        {
            var gameList = string.Join(", ", runningGame.Select(p => $"{p.ProcessName} (PID {p.ProcessId})"));
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D12_GAME_RUNNING", VariantKey = "D12_GAME_RUNNING", FormatArgs = [gameList], Category = "Network & Hooks", Title = "Red Alert 3 Is Currently Running",
                Severity = DiagnosticSeverity.Warning,
                Finding = $"Detected active game process: {gameList}.",
                Explanation = "Windows locks Data\\dsound.dll and active profile files while Red Alert 3 is running. Close the game before switching networks or applying fixes."
            });
        }

        if (target == TargetNetwork.CncOnline || target == TargetNetwork.OfflineGeneral)
        {
            if (runningBn.Count > 0)
            {
                var bnList = string.Join(", ", runningBn.Select(p => $"{p.ProcessName} (PID {p.ProcessId})"));
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D12_BN_RUNNING", VariantKey = "D12_BN_RUNNING", FormatArgs = [bnList], Category = "Network & Hooks", Title = "CRITICAL: RA3 Battle.net Running in Background (Auto-Injects NativeDll.dll!)",
                    Severity = DiagnosticSeverity.Critical,
                    Finding = $"Detected running Battle.net process(es): {bnList}.",
                    Explanation = "RA3 Battle.net runs a background InjectorService that continuously scans for ANY ra3_1.12.game window and auto-injects NativeDll.dll — even when you launch from Steam or BattleLab for C&C:Online, and even with Zero-Conflict Mirror enabled! This causes a head-on double-hook collision with Tacitus (dsound.dll). Close RA3 Battle.net before playing C&C:Online.",
                    PrimaryFixId = "stop_battlenet", PrimaryFixLabel = "Close RA3 Battle.net Now",
                    IsSafeForFixAll = true
                });
            }
            else
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D12_BN_RUNNING", VariantKey = "D12_BN_HEALTHY", Category = "Network & Hooks", Title = "Background Auto-Injector Isolation",
                    Severity = DiagnosticSeverity.Healthy,
                    Finding = "RA3 Battle.net Desktop is not running in the background.",
                    Explanation = "No background NativeDll.dll auto-injection will interfere with C&C:Online or offline play."
                });
            }
        }
        else if (target == TargetNetwork.Ra3BattleNet && runningBn.Count > 0)
        {
            var bn = _battleNetFinder(settings.CustomBattleNetExePath);
            if (bn?.SettingsLastWriteUtc is DateTimeOffset settingsWrittenUtc &&
                runningBn.Any(p => p.StartTimeUtc.HasValue && p.StartTimeUtc.Value < settingsWrittenUtc))
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Id = "D12_BN_STALE", VariantKey = "D12_BN_STALE", Category = "Network & Hooks", Title = "RA3 Battle.net Needs Restart to Load Updated GamePath",
                    Severity = DiagnosticSeverity.Warning,
                    Finding = "Ra3.BattleNet.Desktop.exe was started BEFORE Settings.json was last updated.",
                    Explanation = "An already-running RA3 Battle.net client keeps the old GamePath in memory (still launching the non-mirror folder!) and can overwrite Settings.json on exit. Restart RA3 Battle.net so it loads your clean Zero-Conflict Mirror.",
                    PrimaryFixId = "restart_battlenet", PrimaryFixLabel = "Restart RA3 Battle.net Now",
                    IsSafeForFixAll = true
                });
            }
        }
    }

    private void CheckD13LegacyHostsFile(DiagnosticReport report, TargetNetwork target)
    {
        if (target == TargetNetwork.OfflineGeneral) return;
        var path = _hostsPath ?? NetworkMaintenanceService.DefaultHostsPath;
        var matches = NetworkMaintenanceService.FindLegacyGameSpyHostsEntries(path);
        if (matches.Count > 0)
        {
            var domains = string.Join(", ", matches.Select(m => m.MatchedDomain).Distinct(StringComparer.OrdinalIgnoreCase).Take(4));
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D13_HOSTS", VariantKey = "D13_HOSTS_DIRTY", FormatArgs = [matches.Count.ToString(), domains], Category = "Network & Hooks", Title = "Legacy GameSpy / EA Entries Found in Windows hosts File",
                Severity = DiagnosticSeverity.Warning,
                Finding = $"Found {matches.Count} active hosts redirect(s): {domains}.",
                Explanation = "Old Revora / manual GameSpy redirects in Windows' hosts file override DNS for both C&C:Online and RA3 Battle.net and frequently cause login timeouts.",
                PrimaryFixId = "clean_legacy_hosts", PrimaryFixLabel = "Comment Out Legacy Hosts Entries",
                RequiresElevation = true, IsSafeForFixAll = true, TargetPath = path
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D13_HOSTS", VariantKey = "D13_HOSTS_HEALTHY", Category = "Network & Hooks", Title = "Windows hosts File Clean",
                Severity = DiagnosticSeverity.Healthy,
                Finding = "No legacy GameSpy / EA / Revora redirect entries found in hosts.",
                Explanation = "DNS resolution for C&C:Online and RA3 Battle.net is unobstructed."
            });
        }
    }

    private void CheckD14WindowsFirewall(DiagnosticReport report, string dataDir, TargetNetwork target, bool useMirror)
    {
        if (target == TargetNetwork.OfflineGeneral) return;
        var exe112 = Path.Combine(dataDir, "ra3_1.12.game");
        if (!File.Exists(exe112)) return;

        bool allowed = _firewallInspector.HasAllowRuleForExecutable(exe112);
        if (!allowed)
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D14_FIREWALL", VariantKey = useMirror ? "D14_FW_MISSING_MIRROR" : "D14_FW_MISSING", FormatArgs = [exe112], Category = "Network & Hooks",
                Title = useMirror ? "Windows Firewall Rule Missing for Mirror ra3_1.12.game" : "No Explicit Windows Firewall Allow Rule for ra3_1.12.game",
                Severity = useMirror ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info,
                Finding = $"No active Windows Firewall Allow rule matched '{exe112}'.",
                Explanation = "Because multiplayer uses P2P/NAT negotiation (and a Mirror creates a new executable path), adding an explicit Allow rule prevents silent room-join timeouts and NAT failures.",
                PrimaryFixId = "add_firewall_allow", PrimaryFixLabel = "Add Firewall Allow Rule",
                RequiresElevation = true, IsSafeForFixAll = false, TargetPath = exe112
            });
        }
        else
        {
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D14_FIREWALL", VariantKey = "D14_FW_HEALTHY", Category = "Network & Hooks", Title = "Windows Firewall Rule for ra3_1.12.game",
                Severity = DiagnosticSeverity.Healthy,
                Finding = "Active Windows Firewall Allow rule found for this ra3_1.12.game path.",
                Explanation = "Windows Firewall will not silently block multiplayer P2P/NAT traffic."
            });
        }
    }

    private void CheckD15ReadOnlyProfileFiles(DiagnosticReport report)
    {
        var current = _profileSvc.GetCurrentProfileName();
        var readOnlyFiles = NetworkMaintenanceService.FindReadOnlyProfileFiles(_profileSvc.ProfilesRoot, current);
        if (readOnlyFiles.Count > 0)
        {
            var names = string.Join(", ", readOnlyFiles.Select(Path.GetFileName));
            report.Issues.Add(new DiagnosticIssue
            {
                Id = "D15_READONLY", VariantKey = "D15_READONLY", FormatArgs = [names], Category = "Profiles & Cloud", Title = "Read-Only Attribute Stuck on RA3 Profile Files",
                Severity = DiagnosticSeverity.Warning,
                Finding = $"Read-Only files detected: {names}.",
                Explanation = "When directory.ini, Options.ini, or ProfileData.ini is marked Read-Only, Red Alert 3 silently discards graphics changes, profile switches, and campaign saves.",
                PrimaryFixId = "clear_profile_readonly", PrimaryFixLabel = "Clear Read-Only Flag",
                IsSafeForFixAll = true, TargetPath = _profileSvc.ProfilesRoot, ExtraArg = current
            });
        }
    }

    public static bool ReadTacitusOnlineFlag(string tacitusIniPath)
    {
        if (!File.Exists(tacitusIniPath)) return true; // Default in Tacitus is true
        bool tacitusEnabled = true;
        bool onlineCco = true;
        foreach (var raw in File.ReadAllLines(tacitusIniPath))
        {
            var line = raw.Trim();
            if (line.StartsWith("TacitusEnabled", StringComparison.OrdinalIgnoreCase))
                tacitusEnabled = !line.Contains("false", StringComparison.OrdinalIgnoreCase);
            if (line.StartsWith("EnableOnlineCCO", StringComparison.OrdinalIgnoreCase))
                onlineCco = !line.Contains("false", StringComparison.OrdinalIgnoreCase);
        }
        return tacitusEnabled && onlineCco;
    }

    private static bool CheckWinmmHasRa3BnDelegate(string configJsonPath)
    {
        if (!File.Exists(configJsonPath)) return false;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configJsonPath));
            return doc.RootElement.TryGetProperty("ra3bn", out var ra3bn) &&
                   ra3bn.TryGetProperty("delegate", out var del) &&
                   del.ValueKind == JsonValueKind.True;
        }
        catch { return false; }
    }

    public static List<string> DetectInstalledSkuDefLanguages(string rootDir)
    {
        var langs = new List<string>();
        if (!Directory.Exists(rootDir)) return langs;

        foreach (var file in Directory.EnumerateFiles(rootDir, "RA3_*_1.12.SkuDef"))
        {
            var name = Path.GetFileNameWithoutExtension(file); // RA3_english_1.12
            if (name.StartsWith("RA3_", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith("_1.12", StringComparison.OrdinalIgnoreCase))
            {
                var lang = name[4..^5];
                if (!string.IsNullOrWhiteSpace(lang) && !langs.Contains(lang, StringComparer.OrdinalIgnoreCase))
                    langs.Add(lang);
            }
        }
        return langs;
    }

    private static List<string> ReadTailLines(string path, int count)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs);
        var queue = new Queue<string>(count + 1);
        while (sr.ReadLine() is { } line)
        {
            queue.Enqueue(line);
            if (queue.Count > count) queue.Dequeue();
        }
        return [.. queue];
    }
}
