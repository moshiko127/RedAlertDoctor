<div align="center">
  <img src="src/RedAlertDoctor.App/Assets/dr_natasha.png" alt="Dr. Natasha — Red Alert Doctor" width="200" />
  <h1>Red Alert Doctor</h1>
  <p><strong>A transparent, reversible desktop switcher, diagnostic, and repair utility for Command &amp; Conquer: Red Alert 3.</strong></p>
  <p>Eliminates multiplayer conflicts between <strong>C&amp;C:Online (Tacitus)</strong> and <strong>RA3 Battle.net</strong> — with dedicated per-network profiles, a lightweight ~10 MB Zero-Conflict Mirror, verified 27-mission campaign unlocker, 1-click Undo, and full English / Hebrew (RTL) / Russian UI.</p>
  <p>
    <a href="https://github.com/moshiko127/RedAlertDoctor/releases/latest"><strong>⬇ Download Latest Release (1.37 MB Installer)</strong></a>
    &nbsp;·&nbsp;
    <a href="https://github.com/moshiko127/RedAlertDoctor/issues"><strong>🐛 Report a Bug / Request a Feature</strong></a>
    &nbsp;·&nbsp;
    <a href="https://github.com/moshiko127/RedAlertDoctor/discussions"><strong>💬 Community Discussions &amp; Feedback</strong></a>
  </p>
</div>

---

## Why Red Alert Doctor?

Switching between **C&C:Online** (Tacitus `Data\dsound.dll`) and **RA3 Battle.net** (`NativeDll.dll`) normally causes frustrating conflicts:
- Windows automatically loads `Data\dsound.dll` even when launching via RA3 Battle.net, colliding head-on with `NativeDll.dll`.
- **RA3 Battle.net's background `InjectorService`** stays alive if the client is still open or minimized in the system tray — and automatically injects `NativeDll.dll` into *any* `ra3_1.12.game` launch (even Steam/BattleLab launches for C&C:Online!).
- Shared profiles (`directory.ini`, `Options.ini`, `Data\gp.info`) mix login caches and network settings across platforms.
- Steam *Verify Integrity* resets Community Patch `1.12.8` and `4GB/LAA` flags, while old EA language packs or legacy `hosts` / `IFEO` entries silently break multiplayer.

**Red Alert Doctor** solves all of these transparently, backs up every file and registry value before changing anything, and lets you undo any single change (or uninstall selectively) at any time.

---

## Key Features

### 1. Foolproof Switch & Play
- Pick **C&C:Online**, **RA3 Battle.net**, or **Offline / Campaign**.
- Automatically creates or switches to a dedicated per-network profile (`*CCO` / `*BN`) that **inherits your graphics (`Options.ini`), hotkeys (`hotkeys.ini`), and campaign progress** without ever mixing login credentials.
- Automatically closes background RA3 Battle.net auto-injectors before launching C&C:Online, swaps `Data\gp.info` cleanly via an isolated vault, and aligns Battle.net `Settings.json` safely.
- **1-Click Desktop Quick-Launch Shortcuts:** Optionally creates `Play RA3 - C&C Online` and `Play RA3 - Battle.net` shortcuts (`--quick-launch cco` / `--quick-launch bn`) so you can switch and launch cleanly in under 1 second without even opening Doctor.

### 2. Zero-Conflict Mode (~10 MB NTFS Mirror)
- Creates a lightweight NTFS hardlink/junction mirror (`Red Alert 3 - BattleNet`) beside your install with clean `1.12` + `4GB/LAA` and **zero `dsound.dll` / Tacitus / `1.13` files**, then closes and points RA3 Battle.net to it.
- Leaves your primary Steam / EA App / Retail folder completely untouched for C&C:Online & Community Patch `1.12.8`.
- Safely unlinks NTFS junctions on revert/uninstall — original game files are never modified or deleted.

### 3. Network-Aware Diagnostics & 1-Click Repairs (`D1`–`D15`)
Tailors every check and fix to your chosen target network:
- **D1 / D2:** Tacitus (`Data\dsound.dll` + `Tacitus.ini`) & duplicate proxy (`winmm.dll`) isolation
- **D3:** Legacy / broken IFEO Debugger hijacks on `ra3_1.12.game` / `RA3.exe`
- **D4:** EA Registry `Install Dir` & Language Pack alignment + Steam-only `paul.dll` (SecuROM) detection
- **D5 / D6:** `1.12` executable check, Community Patch `1.12.8` & Steam-proof `1.14.SkuDef`, and `4GB / Large Address Aware (LAA)` patch
- **D7 / D8 / D9:** Non-ASCII path check, `Options.ini` network sanitizer, High-DPI (`HIGHDPIAWARE`) override, DirectX 9 runtime check, and DXVK/Steam overlay advisory
- **D10 / D11 / D12:** `Data\gp.info` attribution, Steam Cloud sync conflict detection, Battle.net `GamePath` / `ConnectToCncOnline` / close-to-tray trap (`ShutdownWhenCloseWindow`), and live background Battle.net auto-injector / stale-config detection
- **D13 / D14 / D15:** Legacy GameSpy/EA entries in Windows `hosts`, Windows Firewall Allow rule check for `ra3_1.12.game` (including Mirror path), and stuck `Read-Only` attributes on profile files
- **Quick Tools:** **Refresh DNS & Online Cache** (`ipconfig /flushdns` + backed-up `Online Files`/`RankCache` cleanup) and **Copy Support Report** (Discord-ready redacted diagnostic summary with Windows username stripped).

### 4. Profiles & Verified 27-Mission Campaign Unlocker
- View and manage all profiles from `directory.ini`, assign profiles to C&C:Online or Battle.net, clone clean profiles, and sync graphics/hotkeys.
- **Verified Native `PPK` Codec:** Unlocks all 27 campaign missions (9 Allied, 9 Empire, 9 Soviet) + optional 51 campaign FMV cutscenes directly in `ProfileData.ini` / `movies.ini` — with automatic backup and 1-click Restore.

### 5. Multilingual & Themed UI
- **Languages:** English, **עברית (full RTL)**, and **Русский** with crisp vector flag icons and automatic Windows OS language detection.
- **Themes:** **Auto (follows Windows Light/Dark mode live)**, **Dark**, and **Clinical Light**.
- **Edition-Agnostic:** Works with Steam, EA App / Origin, Retail DVD, and portable installs.

---

## Download & Installation

1. Go to the [**Latest Release**](https://github.com/moshiko127/RedAlertDoctor/releases/latest).
2. Download **`RedAlertDoctor-Setup-v1.2.2.exe`** (~1.38 MB) — installs per-user (no admin required), offers optional Quick-Launch Desktop shortcuts, automatically downloads & installs Microsoft `.NET 8 Desktop Runtime (x64)` with proper UAC elevation if missing, and registers the built-in **Selective Uninstaller**.
   - Or download the portable single-file **`RedAlertDoctor.exe`** (~1.76 MB) if you already have `.NET 8 Desktop Runtime (x64)` installed.

---

## Feedback, Bug Reports & Suggestions

Have a bug, idea, or question? You do not need an email address — just use GitHub directly:
- **Found a bug?** Open a [**Bug Report**](https://github.com/moshiko127/RedAlertDoctor/issues/new?template=bug_report.yml) (tip: click **Copy Support Report** in the Doctor tab and paste it in the form!).
- **Have an idea or improvement?** Open a [**Feature Request**](https://github.com/moshiko127/RedAlertDoctor/issues/new?template=feature_request.yml).
- **Want to chat or share feedback?** Join [**GitHub Discussions**](https://github.com/moshiko127/RedAlertDoctor/discussions).

---

## Building From Source

### Prerequisites
- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
- Optional: [NSIS 3](https://nsis.sourceforge.io/) (`makensis.exe` on `PATH` or `NSIS_PATH`) to build the installer

### Test & Build
```powershell
dotnet test RedAlertDoctor.sln -c Release
.\installer\build-release.ps1
```

---

## Disclaimer & License

Red Alert Doctor is an independent community-built utility and is **not affiliated with, endorsed by, or sponsored by Electronic Arts Inc., C&C:Online / Revora, or RA3 Battle.net**. *Command & Conquer: Red Alert 3* is a trademark of Electronic Arts Inc.

Released under the [MIT License](LICENSE). Provided "as is", without warranty of any kind.
