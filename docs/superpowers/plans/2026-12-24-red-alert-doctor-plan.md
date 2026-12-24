# Red Alert Doctor Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (Native) or superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build **Red Alert Doctor**, a .NET 8 WPF Windows desktop application with the Dr. Natasha / Soviet Medical Corps art theme, automatic per-network profile & graphics inheritance, network-aware 11-point diagnostics & reversible fixes, verified 27-mission campaign unlocker (`PPK` codec), optional ~10 MB Zero-Conflict NTFS Mirror, and an NSIS 3 installer with a selective WPF uninstaller.

**Architecture:** Clean two-project solution under `C:\My Code\RedAlertDoctor`:
- `src/RedAlertDoctor.Core` (`net8.0-windows` class library) — all pure codecs, filesystem/registry/PE/NTFS/backup/diagnostic/launch logic with injectable filesystem/registry abstractions so every core invariant is unit-tested in isolation without mutating the host machine.
- `src/RedAlertDoctor.App` (`net8.0-windows` WPF executable) — Dr. Natasha themed 3-tab shell (`Switch & Play`, `Doctor`, `Profiles & Campaign`), `--uninstall-wizard` selective rollback dialog, and `--apply-plan` elevated UAC repair runner.
- `tests/RedAlertDoctor.Tests` (`net8.0-windows` xUnit test suite) — automated TDD coverage for all codecs, diagnostic matrix rules, NTFS mirror creation/safe revert, backup/undo, and selective uninstall logic.
- `installer/RedAlertDoctor.nsi` — NSIS 3 per-user installer + Add/Remove Programs registration + selective uninstaller integration.

**Tech Stack:** .NET 8.0 (`C:\Users\darth\AppData\Local\Microsoft\dotnet\dotnet.exe`), WPF (`net8.0-windows`), `System.Text.Json`, Win32 P/Invoke (`CreateHardLinkW`, `DeviceIoControl` / `cmd /c mklink /J` for junctions), xUnit, NSIS 3.11 (`C:\My Code\BattleLab-Extended\.tools\nsis\makensis.exe`), Python/Pillow (build-time `.ico` generation from Dr. Natasha RGBA PNG).

**Spec:** `C:\My Code\RedAlertDoctor\docs\superpowers\specs\2026-12-24-red-alert-doctor-design.md`

## Global Constraints
- Target platform: Windows 10/11 (`net8.0-windows`), built with `C:\Users\darth\AppData\Local\Microsoft\dotnet\dotnet.exe`.
- Never bundle/repackage `Tacitus` `dsound.dll`, `RA3BattleNet`, or bypass DRM / generate pirated CD-keys.
- Edition-agnostic: never assume Steam; Steam-only checks (`Steam Cloud`, `Steam Overlay`, `paul.dll` warning) run ONLY when `InstallKind == Steam`.
- Every mutating repair or switch writes a timestamped backup transaction under `%LOCALAPPDATA%\RedAlertDoctor\Backups\` with `manifest.json` before modifying files/registry.
- Main GUI runs as `asInvoker` (no UAC on startup); UAC elevation happens ONLY via `RedAlertDoctor.exe --apply-plan <planJson>` for `HKLM` / `DirectPlay` / protected `Program Files` actions.
- Source hero asset: `C:\Users\darth\.gemini\antigravity\brain\e5ea2463-cd8b-49c4-a09b-28f5d402487e\.user_uploaded\media_1798094059640_40bb6a5c.png` (925×1088 RGBA transparent).

## Review Focus
1. **Deleting an NTFS Mirror MUST NEVER delete files in the source RA3 installation:** Removing directory junctions with `Directory.Delete(path, recursive: true)` or naive recursion can traverse into or fail on junctions; test asserts source files and subdirectories remain 100% intact after `RevertMirror`.
2. **Corrupt or empty `directory.ini` / `ProfileData.ini` / `Options.ini`:** Missing files, empty files, or non-ASCII existing profile names must not crash Doctor; test asserts graceful fallback and preservation of existing non-ASCII profiles when adding a new profile.
3. **Zero-Conflict Mirror active when running `Switch & Play` or `Doctor` for RA3 Battle.net:** Must NOT falsely flag primary folder's `dsound.dll` or disable it when the paired mirror is active and clean; test asserts primary `dsound.dll` stays untouched and Battle.net diagnostics inspect the mirror.
4. **Non-Steam (Retail/Portable) install with `Data\paul.dll` and no Steam installed:** Must NOT emit Steam Cloud / Steam Overlay / `paul.dll` false positives; test asserts `NotApplicable` / healthy status on `EaAppOrRetail`.
5. **Selective Uninstaller cancelling or partially reverting:** Cancelling `--uninstall-wizard` returns non-zero exit code so NSIS aborts uninstall without deleting app files; partial selection reverts ONLY checked categories and leaves unchecked categories (e.g., profiles & campaign unlocks) intact.

---

### Task 1: Solution Scaffolding, Assets & Build Tooling

**Files:**
- Create: `RedAlertDoctor.sln`
- Create: `src/RedAlertDoctor.Core/RedAlertDoctor.Core.csproj`
- Create: `src/RedAlertDoctor.App/RedAlertDoctor.App.csproj`
- Create: `tests/RedAlertDoctor.Tests/RedAlertDoctor.Tests.csproj`
- Create: `src/RedAlertDoctor.App/Assets/dr_natasha.png` (copied from user upload)
- Create: `src/RedAlertDoctor.App/Assets/red_alert_doctor.ico` (multi-size 16/24/32/48/64/256px generated from Dr. Natasha portrait + crimson/gold medical cross badge)
- Create: `.gitignore`

- [ ] **Step 1:** Initialize git repo in `C:\My Code\RedAlertDoctor`, create `.gitignore`, copy `dr_natasha.png`, and generate `red_alert_doctor.ico` via Python Pillow/struct.
- [ ] **Step 2:** Create solution and three `.NET 8` projects (`Core`, `App`, `Tests`) with xUnit package references and `ApplicationIcon` set to `Assets\red_alert_doctor.ico`.
- [ ] **Step 3:** Run `dotnet build` and `dotnet test` to verify clean baseline compilation.
- [ ] **Step 4:** Commit scaffolding + approved spec + plan.

---

### Task 2: Core Codecs — `DirectoryIniCodec`, `PpkCodec`, `OptionsIniSanitizer`, `PeLaaPatcher`

**Files:**
- Create: `src/RedAlertDoctor.Core/Codecs/DirectoryIniCodec.cs`
- Create: `src/RedAlertDoctor.Core/Codecs/PpkCodec.cs`
- Create: `src/RedAlertDoctor.Core/Codecs/OptionsIniSanitizer.cs`
- Create: `src/RedAlertDoctor.Core/Codecs/PeLaaPatcher.cs`
- Test: `tests/RedAlertDoctor.Tests/CodecsTests.cs`

**Interfaces:**
- `DirectoryIniCodec.DecodeLine(string encoded) -> string`, `EncodeLine(string plain) -> string`, `Parse(string content) -> DirectoryIniData`, `Serialize(DirectoryIniData data) -> string`
- `PpkCodec.Decode(string ppkValue) -> PpkData` (`int Key`, `bool[] Flags` [len 6], `int Allied`, `int Empire`, `int Soviet`), `Encode(PpkData data, Random? rng = null) -> string`, `UnlockAllCampaigns(string? existingPpk, Random? rng = null) -> string`
- `OptionsIniSanitizer.Sanitize(string content, bool preserveLogin = true) -> (string Content, List<string> Changes)`, `MergeGraphicsAndControls(string sourceOptions, string targetOptions) -> string`
- `PeLaaPatcher.IsLargeAddressAware(string exePath) -> bool`, `SetLargeAddressAware(string exePath, bool enabled) -> bool`

- [ ] **Step 1:** Write failing xUnit tests in `CodecsTests.cs`:
  - Exact byte-for-byte `DirectoryIniCodec` test against the real RA3 `directory.ini` string (`P_00r_00o_00f_00i_00l_00e_00s_00_3D_00...`), plus non-ASCII profile preservation & empty-file handling (Review Focus #2).
  - Exact `PpkCodec` tests against real verified values (`974094882400121WO;1` -> `Allied=9, Empire=8, Soviet=2`, `8171152711423288821` -> `0,0,0`, `UnlockAllCampaigns` round-trips to `9,9,9` across keys `3..9`).
  - `OptionsIniSanitizer` removes `FirewallPortOverride`, resets non-`0.0.0.0` `GameSpyIPAddress`, preserves graphics keys, and merges graphics/audio/scroll without overwriting `AutomaticLogin`.
  - `PeLaaPatcher` detects, enables, and disables bit `0x0020` on a minimal valid PE header buffer.
- [ ] **Step 2:** Run `dotnet test` -> verify FAIL.
- [ ] **Step 3:** Implement all 4 codecs cleanly.
- [ ] **Step 4:** Run `dotnet test` -> verify PASS.
- [ ] **Step 5:** Commit Task 2.

---

### Task 3: Backup/Undo Vault, Settings Store & Edition-Agnostic Installation Discovery

**Files:**
- Create: `src/RedAlertDoctor.Core/Models/DoctorModels.cs`
- Create: `src/RedAlertDoctor.Core/Services/BackupService.cs`
- Create: `src/RedAlertDoctor.Core/Services/DoctorSettingsService.cs`
- Create: `src/RedAlertDoctor.Core/Services/InstallationDiscoveryService.cs`
- Test: `tests/RedAlertDoctor.Tests/BackupAndDiscoveryTests.cs`

**Interfaces:**
- `BackupService`: `BeginTransaction(string actionId, string description, BackupCategory category)`, `BackupFile(tx, path)`, `RecordCreatedFile(tx, path)`, `BackupRegistryValue(tx, hive, subKey, valueName)`, `Commit(tx)`, `ListTransactions() -> List<BackupTransaction>`, `RestoreTransaction(string txId)`, `RestoreCategory(BackupCategory category)`
- `DoctorSettingsService`: `Load() -> DoctorSettings`, `Save(DoctorSettings settings)`
- `InstallationDiscoveryService`: `DiscoverAll(DoctorSettings settings) -> List<GameInstallation>`, `ValidateFolder(string path) -> GameInstallation?`, `FindBattleNetClient() -> BattleNetClientInfo?`, `FindBattleLabExe() -> string?`

- [ ] **Step 1:** Write failing tests covering full file backup/restore, created-file removal on undo, category-based selective rollback (Review Focus #5), and `InstallKind` classification (`Steam` vs `EaAppOrRetail` + paired `.redalertdoctor-mirror.json` attachment).
- [ ] **Step 2:** Run `dotnet test` -> verify FAIL.
- [ ] **Step 3:** Implement models, `BackupService`, `DoctorSettingsService`, and `InstallationDiscoveryService`.
- [ ] **Step 4:** Run `dotnet test` -> verify PASS.
- [ ] **Step 5:** Commit Task 3.

---

### Task 4: Profile & Campaign Service + Zero-Conflict NTFS Mirror Service

**Files:**
- Create: `src/RedAlertDoctor.Core/Services/ProfileService.cs`
- Create: `src/RedAlertDoctor.Core/Services/CampaignUnlockService.cs`
- Create: `src/RedAlertDoctor.Core/Services/MirrorService.cs`
- Create: `src/RedAlertDoctor.Core/Services/GpInfoVaultService.cs`
- Test: `tests/RedAlertDoctor.Tests/ProfileAndMirrorTests.cs`

**Interfaces:**
- `ProfileService`: `LoadProfiles() -> ProfileCollection`, `SetActiveProfile(string name, BackupService backups)`, `EnsureNetworkProfile(TargetNetwork net, string? preferredName, bool inheritCampaign, DoctorSettings settings, BackupService backups) -> string`, `SyncGraphicsAndHotkeys(string sourceProfile, string targetProfile, BackupService backups)`
- `CampaignUnlockService`: `GetProgress(string profilePath) -> CampaignProgress`, `UnlockAll27Missions(string profileName, bool includeMovies, BackupService backups) -> CampaignProgress`, `RestoreCampaignProgress(string profileName, BackupService backups)`
- `MirrorService`: `GetMirrorStatus(GameInstallation install) -> MirrorStatus`, `CreateMirror(GameInstallation source, string? battleNetSettingsPath, bool includeDxvk, BackupService backups) -> MirrorStatus`, `RevertMirror(GameInstallation source, string? battleNetSettingsPath, BackupService backups)`
- `GpInfoVaultService`: `SwapForNetwork(string dataDir, TargetNetwork target, BackupService backups)`

- [ ] **Step 1:** Write failing tests:
  - Creating `<Source>CCO` / `<Source>BN` inherits `Options.ini` (sanitized), `hotkeys.ini`, `movies.ini`, `ProfileData.ini`, excludes `GameSpyLogin.ini` / `Online Files` / `RankCache`, updates `directory.ini` `CurrentProfile`.
  - `UnlockAll27Missions` produces `[9, 9, 9]`, appends all verified campaign FMVs to `movies.ini`, and `RestoreCampaignProgress` reverts cleanly.
  - `MirrorService.CreateMirror` creates hardlinks/junctions using the denylist (`dsound.dll`, `Tacitus.ini`, `winmm.dll`, `ra3_1.13.game`, `1.13.SkuDef`, `CommunityPatch\` excluded; `.big`, `ra3_1.12.game` with LAA, `1.12.SkuDef`, `steam_api.dll` included), updates `Settings.json -> GamePath`, and `RevertMirror` removes the mirror WITHOUT touching any source files (Review Focus #1).
- [ ] **Step 2:** Run `dotnet test` -> verify FAIL.
- [ ] **Step 3:** Implement `ProfileService`, `CampaignUnlockService`, `MirrorService`, and `GpInfoVaultService`.
- [ ] **Step 4:** Run `dotnet test` -> verify PASS.
- [ ] **Step 5:** Commit Task 4.

---

### Task 5: Network-Aware Diagnostics Engine (`D1`–`D11`), Repair Runner & `Switch & Play` Orchestrator

**Files:**
- Create: `src/RedAlertDoctor.Core/Services/DiagnosticsEngine.cs`
- Create: `src/RedAlertDoctor.Core/Services/RepairExecutor.cs`
- Create: `src/RedAlertDoctor.Core/Services/SwitchAndPlayService.cs`
- Test: `tests/RedAlertDoctor.Tests/DiagnosticsMatrixTests.cs`

**Interfaces:**
- `DiagnosticsEngine.RunCheckup(GameInstallation install, TargetNetwork target, DoctorSettings settings) -> DiagnosticReport` (implements all 11 rules `D1`–`D11` with network-specific severity & fix actions)
- `RepairExecutor.ExecuteFix(DiagnosticIssue issue, GameInstallation install, TargetNetwork target, DoctorSettings settings, BackupService backups) -> RepairResult`, `ExecutePlanFile(string planJsonPath) -> int` (elevated `--apply-plan` runner)
- `SwitchAndPlayService.Prepare(GameInstallation install, TargetNetwork target, SwitchOptions options, DoctorSettings settings, BackupService backups) -> SwitchResult`, `Launch(GameInstallation install, TargetNetwork target, DoctorSettings settings)`

- [ ] **Step 1:** Write failing tests in `DiagnosticsMatrixTests.cs`:
  - Same folder with active `Data\dsound.dll` is **Healthy** for `CncOnline` and **Critical Conflict** for `Ra3BattleNet` (when no mirror is active).
  - When Zero-Conflict Mirror IS active, `Ra3BattleNet` diagnostics inspect the clean mirror (Healthy!) and `SwitchAndPlayService.Prepare` leaves primary `Data\dsound.dll` untouched (Review Focus #3).
  - Non-Steam install (`EaAppOrRetail`) with `Data\paul.dll` skips Steam Cloud / Steam Overlay / `paul.dll` warnings (Review Focus #4).
  - Duplicate `dsound.dll` + `winmm.dll`, Steam-reset `1.13.SkuDef` when `CommunityPatch\` exists, missing LAA on `ra3_1.12.game`, non-ASCII path, bad `Options.ini` `FirewallPortOverride` / `GameSpyIPAddress` all produce exact expected issues and clean 1-click fixes.
- [ ] **Step 2:** Run `dotnet test` -> verify FAIL.
- [ ] **Step 3:** Implement `DiagnosticsEngine`, `RepairExecutor`, and `SwitchAndPlayService`.
- [ ] **Step 4:** Run `dotnet test` -> verify PASS.
- [ ] **Step 5:** Commit Task 5.

---

### Task 6: Dr. Natasha WPF Application (`Switch & Play`, `Doctor`, `Profiles & Campaign`, `--uninstall-wizard`, `--apply-plan`)

**Files:**
- Create: `src/RedAlertDoctor.App/App.xaml` & `App.xaml.cs` (handles `--uninstall-wizard` and `--apply-plan` CLI modes + normal GUI)
- Create: `src/RedAlertDoctor.App/Themes/DrNatashaTheme.xaml` (Soviet Medical Corps comic-ink palette `#111319` / `#B81D24` / `#F4F6F9` / `#D9A726`, card styles, crimson/gold buttons, pill badges)
- Create: `src/RedAlertDoctor.App/ViewModels/MainViewModel.cs`
- Create: `src/RedAlertDoctor.App/MainWindow.xaml` & `MainWindow.xaml.cs` (Dr. Natasha Hero Sidebar + 3-Tab Clipboard Workspace)
- Create: `src/RedAlertDoctor.App/Views/UninstallWizardWindow.xaml` & `.cs` (Selective Uninstaller dialog with sensible defaults + "Revert Everything" preset; exit code `0` = continue uninstall, `1` = cancel)
- Create: `src/RedAlertDoctor.App/Views/BackupsWindow.xaml` & `.cs` (Transaction history + 1-click Undo)
- Create: `src/RedAlertDoctor.App/Views/CdKeyDialog.xaml` & `.cs` (Legitimate user CD-Key entry for missing `ergc`)

- [ ] **Step 1:** Build the Dr. Natasha theme dictionary and `MainWindow` with Hero Sidebar + all 3 tabs wired to `MainViewModel`.
- [ ] **Step 2:** Implement `UninstallWizardWindow` (`--uninstall-wizard`), `BackupsWindow`, and `CdKeyDialog`.
- [ ] **Step 3:** Build (`dotnet build -c Release`) and run all tests (`dotnet test -c Release`).
- [ ] **Step 4:** Live-launch `RedAlertDoctor.exe` in read-only scan mode, verify discovery of both `C:\...\Steam\...` and `E:\Red Alert 3\`, inspect live rendered UI screenshots to ensure crisp layout, zero clipping, and faithful Dr. Natasha styling!
- [ ] **Step 5:** Commit Task 6.

---

### Task 7: NSIS 3 Installer (`RedAlertDoctor-Setup-v1.0.0.exe`) + Selective Uninstaller & Final Verification

**Files:**
- Create: `installer/RedAlertDoctor.nsi`
- Create: `installer/build-release.ps1`
- Create: `README.md`

- [ ] **Step 1:** Publish self-contained single-file `win-x64` `RedAlertDoctor.exe` (with Dr. Natasha icon embedded).
- [ ] **Step 2:** Write `installer/RedAlertDoctor.nsi` (UTF-8, per-user `%LOCALAPPDATA%\Programs\RedAlertDoctor`, Desktop & Start Menu shortcuts, Windows `Uninstall` registry keys, and `un.onInit` calling `RedAlertDoctor.exe --uninstall-wizard` — aborting cleanly if exit code != 0).
- [ ] **Step 3:** Compile `RedAlertDoctor-Setup-v1.0.0.exe` with `makensis.exe /INPUTCHARSET UTF8`, copy installer + portable `RedAlertDoctor.exe` to `C:\My Code\RA3-Decomp\Apps\` for easy 1-click access, and verify `--uninstall-wizard` dry-run + full `dotnet test` suite green.
- [ ] **Step 4:** Commit Task 7 and report final summary to user.
