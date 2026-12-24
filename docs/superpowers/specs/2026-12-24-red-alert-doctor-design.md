# Red Alert Doctor — Design Document

**Date:** 2026-12-24  
**Project Location:** `C:\My Code\RedAlertDoctor`  
**Stack:** C# / .NET 8 WPF (`net8.0-windows`), desktop application (`RedAlertDoctor.exe`)  
**Status:** Draft — Pending User Approval

---

## 1. Intent & Why

Red Alert 3 players who move between **C&C:Online (`Tacitus`)** and **RA3 Battle.net** routinely hit multi-layered conflicts that break connectivity on **both** networks and force players into reinstalling the game, running Steam Verify (which wipes Community Patch `1.12.8` and 4GB/LAA patches), juggling broken in-game profiles, or losing campaign progress.

**Red Alert Doctor** is a standalone, transparent, community-friendly Windows desktop tool that lives on the Desktop and serves two tightly connected purposes:

1. **Clean Everyday Network Switching (`Switch & Play`)**: Ask the player which network they want to play on (**C&C:Online** or **RA3 Battle.net**), automatically ensure/switch to a dedicated in-game profile for that network (inheriting graphics, audio, hotkeys, and optionally campaign progress from the last profile used—never leaking login credentials across networks), isolate conflicting files (`dsound.dll`, `Data\gp.info`), and launch cleanly.
2. **Network-Aware Diagnostics & 1-Click Reversible Repair (`Doctor`)**: Before diagnosing multiplayer issues, ask which network the player wants to play on and tailor every check and fix to that target network—covering all real-world conflict layers (DLL hijacking, Registry/IFEO/Language Pack/CD-Key integrity, 4GB/LAA, `1.12` vs `1.13` & Community Patch `1.12.8`, Windows 10/11 stability, Steam Cloud awareness, and 1-click Campaign Unlock).

---

## 2. Goals, Non-Goals & Anti-Goals

### Goals
- **Zero-guesswork switching** between **C&C:Online** and **RA3 Battle.net** with automatic dedicated per-network profiles inheriting `Options.ini` (graphics/audio/controls) and `hotkeys.ini`.
- **Network-aware diagnostics**: Every network check adapts its pass/fail logic and fix action based on the user's selected target network (**C&C:Online**, **RA3 Battle.net**, or **Offline / Campaign**).
- **Edition-agnostic installation discovery**: Works identically for Steam, EA App/Origin, retail DVD, and standalone/portable copies (e.g., `E:\Red Alert 3`). Steam-only checks only run when the selected folder is actually a Steam install.
- **1-click "Unlock All 27 Campaign Missions"** for any profile using the verified native EA `PPK` codec reverse-engineered from `ra3_1.12.game`—zero external downloads, zero profile corruption, with 1-click Undo.
- **Optional 1-click "Zero-Conflict Mode" (NTFS Mirror)**: Creates a ~10 MB hardlinked/junctioned Battle.net game folder so even if the player forgets to open Red Alert Doctor and clicks Battle.net or Steam directly, the two networks can never collide.
- **100% transparent & reversible**: Every fix explains *what* it changes in plain language and writes a timestamped backup with a JSON manifest so any action can be undone in 1 click.
- **Distinctive Visual Identity**: Built around the user-provided **Dr. Natasha** artwork and Soviet Medical Corps / Red Alert 3 poster art theme.

### Non-Goals
- Replacing **BattleLab**, **Tacitus**, or **RA3 Battle.net Desktop** as a full lobby browser or mod manager.
- Downloading or bundling proprietary game patches, mod packs, or third-party binaries (`Tacitus` `dsound.dll`, `RA3BattleNet`, `CommunityPatch`, or `DXVK`).
- Bypassing DRM, generating pirated EA CD keys, or modifying EA/Steam/Battle.net server protocols.

### Anti-Goals (What would make this a failure even if it technically worked)
- **Repackaging or injecting custom unsigned proxy DLLs** into `Red Alert 3\Data\` (triggers Windows Defender false positives, gets overwritten by Tacitus updates, and creates trust friction with C&C:Online maintainers).
- **Silent destructive edits** without backups or user visibility ("smoke and mirrors").
- **Assuming Steam** or refusing to operate on non-Steam / portable RA3 folders.

---

## 3. Approaches Considered

| Approach | How It Works | Trade-offs | Decision |
|---|---|---|---|
| **1. In-Place Switcher Only** | Toggles `Data\dsound.dll` (enable/disable), swaps `Data\gp.info`, switches `directory.ini` profile, and runs repairs inside the single RA3 folder. | Simple, works on any filesystem (NTFS/exFAT). **Weakness:** If the player forgets to open Doctor and clicks RA3 Battle.net directly while C&C:Online mode is active, `dsound.dll` still hijacks the launch. | Included as the **default zero-setup path** inside Approach 3. |
| **2. Permanent NTFS Mirror Only** | Forces creation of a ~10 MB hardlinked `Red Alert 3 - BattleNet` folder and rewrites RA3 Battle.net's `Settings.json -> GamePath`. | Immune to forgetting, survives Tacitus/Steam updates, isolates `1.12` vs `1.13`/`1.12.8`. **Weakness:** Requires NTFS and modifies Battle.net's configured path upfront, which some users may not want before trying the app. | Included as an **optional 1-click "Zero-Conflict Mode"** inside Approach 3. |
| **3. Hybrid (Selected)** | Standalone desktop app combining: (a) **Switch & Play** with automatic per-network profile creation/inheritance + in-place switching by default, (b) **optional 1-click Zero-Conflict NTFS Mirror** for permanent forget-proof isolation, and (c) **Network-Aware Doctor** + **Profiles & Campaign** manager. | Covers both immediate plug-and-play users and power users who want permanent isolation, with zero custom DLLs and zero antivirus issues. | **Selected by user.** |

---

## 4. Visual Identity & UI Architecture

### Art Theme: Dr. Natasha / Soviet Medical Corps
- **Hero Character Asset:** User-provided artwork at `C:\Users\darth\.gemini\antigravity\brain\e5ea2463-cd8b-49c4-a09b-28f5d402487e\.user_uploaded\media_1798094059640_40bb6a5c.png` (verified `925×1088`, 8-bit RGBA with existing transparent background — no background removal needed). Copied into `Assets/dr_natasha.png` as a WPF `Resource` and rendered over a subtle radial Soviet propaganda sunburst in the left sidebar.
- **Application Icon:** Multi-resolution `Assets/red_alert_doctor.ico` (`16, 24, 32, 48, 64, 256 px`) cropped/composed from Dr. Natasha's portrait + crimson/gold medical cross shield emblem so it pops crisply on the Desktop and Taskbar.
- **Color Palette (derived directly from the artwork):**
  - Chassis / Window Background: `#111319` (deep comic ink charcoal)
  - Elevated Surface / Cards: `#1A1E27` and `#222734` with crisp `#2F3646` / `#0A0C10` comic-ink borders (`1.5px`)
  - Soviet Crimson Primary: `#B81D24` (Hover `#D4262E`, Pressed `#8E1319`)
  - Clinical Lab-Coat White (Primary text & medical clipboard highlights): `#F4F6F9` (Secondary text `#B5BDCB`)
  - Brass / Gold Star Accents (Headers, badges, active tab underline): `#D9A726` / `#F2C94C`
  - Diagnostic Status Colors: Healthy `#22C55E`, Warning `#F59E0B`, Conflict/Critical `#EF4444`, Info/Skipped `#38BDF8`

### Window Layout (`1040 × 680`, resizable, min `920 × 600`)
- **Left Sidebar (`270px` fixed width):**
  - Top: **RED ALERT DOCTOR** title with gold-framed red cross emblem and subtitle (`RA3 Network & Health Utility`).
  - Center: **Dr. Natasha** portrait over subtle crimson/dark sunburst, with a compact live "Speech/Status Pill" summarizing the current health (e.g., *"Ready for C&C:Online"* or *"2 Conflicts Detected for Battle.net"*).
  - Bottom: **Game Installation Picker** dropdown (lists all auto-discovered RA3 folders with edition badge: `Steam`, `EA App`, `Retail/Portable`) + **`Browse...`** button + quick link to open the Backups/Logs folder.
- **Right Workspace (3 Clean Tabs):**
  1. **`Switch & Play`**
     - Big visual **Target Network Cards**: **C&C:Online** (Tacitus / BattleLab) vs **RA3 Battle.net** (NativeDll / Corona / RA3E) vs **Offline / Campaign**.
     - **Profile Assignment Box** for the selected network: shows which in-game profile is mapped (default names: `<SourceName>CCO` / `<SourceName>BN`, alphanumeric ASCII without underscores to avoid any folder-name ambiguity), auto-creates it on first switch inheriting `Options.ini` (graphics/audio/controls) + `hotkeys.ini` + optionally `ProfileData.ini` (campaign progress) from the last active `CurrentProfile` in `directory.ini`, and offers a 1-click **"Sync Graphics & Hotkeys from Current"** checkbox. *(Architect call: **Offline / Campaign** reuses the currently selected/active profile without forcing a third profile, and leaves `Data\dsound.dll` untouched unless conflicting.)*
     - Primary Action Button: **`Prepare & Launch <Network>`** (and secondary **`Prepare Only (Don't Launch)`**). Launch targets *(Architect call)*:
       - **C&C:Online:** On `Steam` installs -> `steam://rungameid/17480` (so Steam tracks the session and syncs Steam Cloud cleanly; `IFEO` automatically opens BattleLab if installed). On `EaAppOrRetail` installs -> `<InstallDir>\RA3.exe` (passes `-ui` if user toggles launcher UI).
       - **RA3 Battle.net:** Locates `Ra3.BattleNet.Desktop.exe` via `%LOCALAPPDATA%\Programs\RA3BattleNet\`, Registry `App Paths\Ra3.BattleNet.Client.exe`, Desktop `.lnk`, or user-configured override path in settings, and launches it directly.
       - **Offline / Campaign:** `steam://rungameid/17480` on Steam, `<InstallDir>\RA3.exe` on non-Steam.
     - Compact collapsible card at bottom: **`Zero-Conflict Mode (Recommended)`** — status (`Active` / `Not Enabled`) + 1-click **`Set Up Isolated Battle.net Folder (~10 MB)`** or **`Revert Mirror`**.
  2. **`Doctor (Diagnostics)`**
     - Top prominent **Network Context Prompt**: *"Which network are you diagnosing for?"* — 3 toggle buttons (**C&C:Online** | **RA3 Battle.net** | **Offline / General**). Changing this immediately re-evaluates all rules and updates recommended fixes!
     - **`Run Full Checkup`** button + **`Fix All Safe Issues`** button + **`Undo / Backups...`** button.
     - Grouped clipboard-style checklist cards (**Network & Hooks**, **Game Integrity & Patches**, **Registry & Language**, **Windows & Graphics**, **Profiles & Cloud**). Each card shows: Status icon, plain-English title, exact finding (file/key/value), why it matters for the selected network, and an individual **`Fix`** (or **`Explain / Open`**) button.
  3. **`Profiles & Campaign`**
     - List of all profiles parsed from `%APPDATA%\Red Alert 3\Profiles\directory.ini` with active indicator (`CurrentProfile`), saved-network tag (`C&C:Online` / `Battle.net` / `Unassigned`), and decoded campaign progress (`Allied X/9 · Empire Y/9 · Soviet Z/9`).
     - **`Set as Active Profile`** button, **`Clone Profile (Graphics + Hotkeys, Clean Login)`** button, and **`Copy Graphics & Hotkeys ->`** sync tool between any two profiles.
     - Prominent **Campaign Unlocker Card**: **`Unlock All 27 Campaign Missions`** for the selected profile (with optional checkbox *"Also unlock all campaign FMV movies in `movies.ini`"*), plus **`Restore Previous Progress`** button using the automatic backup.

---

## 5. Core Technical Subsystems

### 5.1 Edition-Agnostic Installation Discovery (`InstallationDiscoveryService`)
Discovers all RA3 installations on the machine without assuming Steam:
1. **Windows Registry:**
   - `HKLM\SOFTWARE\WOW6432Node\Electronic Arts\Electronic Arts\Red Alert 3\Install Dir` (and 64-bit view)
   - `HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\RA3.exe`
2. **Steam Libraries:** Reads `HKCU\Software\Valve\Steam\SteamPath` -> parses `steamapps\libraryfolders.vdf` -> checks `<lib>\steamapps\common\Command and Conquer Red Alert 3`.
3. **EA App / Origin:** Checks default `EA Games\Command and Conquer Red Alert 3` and `Origin Games\Command and Conquer Red Alert 3` across fixed drives.
4. **RA3 Battle.net Config:** Reads `%LOCALAPPDATA%\Programs\RA3BattleNet\RA3BattleNetData\Settings.json` (and `%APPDATA%\RA3BattleNet`) -> `GamePath`.
5. **User-Added Folders:** Persisted in `%LOCALAPPDATA%\RedAlertDoctor\settings.json` via `Browse...` (validated by checking for `RA3.exe` or `Data\ra3_1.12.game` / `Data\ra3_1.13.game`).

Each discovered install is tagged with `InstallKind`:
- `Steam` if `Data\steam_api.dll` or `steam_appid.txt` exists.
- `EaAppOrRetail` otherwise.
- **Zero-Conflict Mirror relationship *(Architect call)*:** A folder containing `.redalertdoctor-mirror.json` is modeled as a **paired child mirror** attached to its source `GameInstallation` (NOT shown as a confusing duplicate entry in the sidebar Install Picker). When a paired mirror is active, the sidebar shows a green `Zero-Conflict Mirror Active` pill, RA3 Battle.net diagnostics inspect the **mirror folder** (`Settings.json -> GamePath`), and `Switch & Play` for RA3 Battle.net **does NOT disable `Data\dsound.dll` in the primary install** (preserving permanent C&C:Online readiness in the primary folder!).

### 5.2 Profile Manager & SAGE `directory.ini` Codec (`ProfileService`)
- **Location:** `%APPDATA%\Red Alert 3\Profiles\directory.ini` (respecting Registry `UserDataLeafName` / `ProfileFolderName` if customized, defaulting to `Red Alert 3\Profiles`).
- **Exact SAGE Encoding Format** (verified byte-for-byte on disk):
  - File byte encoding: **plain ASCII** with raw Unix `\n` line terminators (`\n\n` at EOF).
  - The **entire line** (including keys `Profiles` / `CurrentProfile`, `=`, `,`, and profile names) is encoded character-by-character using **uppercase hex**:
    - ASCII alphanumeric (`0-9`, `A-Z`, `a-z`): `<char>_00` (e.g., `P` -> `P_00`, `1` -> `1_00`).
    - Non-alphanumeric ASCII (e.g., `=`, `,`, `_`, space): `_<HH>_00` (`=` -> `_3D_00`, `,` -> `_2C_00`, `_` -> `_5F_00`).
    - Non-ASCII UTF-16 code unit `u`: `_<LO>_<HI>` (two uppercase hex bytes, little-endian).
  - Line 1 decoded: `Profiles=<comma-separated list>`
  - Line 2 decoded: `CurrentProfile=<active profile name>`
- **On-disk profile folder naming:** Plain profile name under `%APPDATA%\Red Alert 3\Profiles\<ProfileName>\`. Doctor restricts auto-generated and newly created profile names to ASCII alphanumeric (`[A-Za-z0-9]`, max 20 chars — e.g., `BroCCO`, `BroBN`) so disk folder names and `directory.ini` entries always match 1:1 with zero escaping issues.
- **Profile Creation & Inheritance Flow:**
  - When switching to a network (`C&C:Online` or `RA3 Battle.net`) with no mapped profile yet:
    1. Source profile = current `CurrentProfile` from `directory.ini` (falling back to most recently modified profile).
    2. Default new profile name = `<SourceName>CCO` or `<SourceName>BN` (alphanumeric ASCII, editable by user; deduplicated with numeric suffix if already taken).
    3. Files **inherited** from source:
       - `Options.ini` (copied and sanitized: strips corrupt `FirewallPortOverride`, ensures `GameSpyIPAddress = 0.0.0.0`, keeps all graphics/audio/scroll settings intact!)
       - `hotkeys.ini`, `movies.ini`, `GSVoice.ini`
       - `ProfileData.ini` (optional, ON by default so unlocked campaign missions carry over!)
    4. Files **intentionally excluded** (so networks never pollute each other):
       - `GameSpyLogin.ini`, `Online Files\`, `RankCache\`, `Stats_ONLINE_*`.
       - `NetworkPref.ini` is either omitted (RA3 regenerates it cleanly on first launch) or written cleanly as `UserName = <encoded-new-profile-name>\r\n`.
    5. Registers new profile in `directory.ini` (`Profiles=...`), sets `CurrentProfile=<newName>`, and saves the mapping (`ccoProfile`, `bnProfile`) in `%LOCALAPPDATA%\RedAlertDoctor\settings.json`.
  - **Optional Graphics/Hotkeys Sync:** Copies only graphics/audio/control keys from `Options.ini` + `hotkeys.ini` without touching `AutomaticLogin` or `GameSpyLogin.ini`.

### 5.3 Verified Campaign Mission Unlocker (`CampaignUnlockService`)
Reverse-engineered directly from `target\ra3_1.12.game` (`0x006FCBC0` encode / `0x006FCD10` decode) and verified against real profiles on disk:
- **Exact `ProfileData.ini` Format** (verified on 5 profiles): No `[Section]` header — a single line: `PPK = <19 chars>\r\n`.
- **Exact `PPK` Codec (`19` characters):**
  - `PPK[0] = '0' + k` where `k ∈ [3..9]` (random offset key).
  - `PPK[1 .. k-1]`: `k - 1` random padding digits (`'0'..'9'`).
  - `PPK[k .. k+5]`: `6` boolean flags (each digit `'0'..'4'` = `0`, `'5'..'9'` = `1`). *Note: verified on `Bro` (which has completed Allied 9/9 & Empire 8/9) that all 6 flags remain `0` (`400121`) and are NOT required to unlock campaign missions; Doctor strictly preserves existing flag bits when decoding an existing `PPK` and defaults them to `0` on a brand-new `ProfileData.ini`.*
  - `PPK[k+6 .. k+8]`: `3` campaign progression integers (`[Allied, Empire, Soviet]`, each `0..9` unlocked missions):
    - **Encode(`v`, `k`):** `q = v / 3`, `r = v % 3`, `ch = (char)('0' + k + q * 10 + r)` (for `v = 9, k = 9`: `q = 3, r = 0` -> `'0' + 39 = 'W'`).
    - **Decode(`ch`, `k`):** `s = ch - '0' - k`, `v = s - 7 * (s / 10)`.
  - `PPK[k+9 .. 18]`: `10 - k` random trailing padding digits (`'0'..'9'`).
- **Unlock All 27 Missions Action:**
  1. Backs up `ProfileData.ini` (and `movies.ini` if movie unlock is checked) into the Doctor backup store.
  2. Decodes current `PPK` (or creates a fresh `ProfileData.ini` if missing), preserves the 6 boolean flags, sets all 3 campaign counters to `9` (`[9, 9, 9]`), and writes back `PPK = <19 chars>\r\n`.
  3. Optionally appends the complete verified RA3 campaign FMV list (from `Data\Movies\`, plain ASCII, one ID per line, `\r\n`, deduplicated & preserving existing entries):
     - Full-screen FMVs: `EALogoMovie`, `AFS01`..`AFS10`, `JFS01`..`JFS10`, `SFS00`, `SFS00b`, `SFS01`..`SFS10`
     - Mid-mission FMVs: `A01MM01`, `A01MM02`, `A02MM01`, `A03MM01`, `A03MM02`, `A04MM01`, `A06MM01`, `A06MM02`, `A07MM01`, `A08MM01`, `A08MM02`, `J02MM01`, `J03MM01`, `J04MM01`, `J09MM01`, `S04MM01`, `S08MM01`, `S08MM02`
  4. Re-decodes and asserts `[9, 9, 9]` immediately after writing.
  5. **1-Click Restore:** Restores original `ProfileData.ini` / `movies.ini` from backup.

### 5.4 Network-Aware Diagnostic & Repair Matrix (`DiagnosticsEngine`)
Every check receives `(SelectedInstall, TargetNetwork, DetectedTools)` where `TargetNetwork ∈ { CncOnline, Ra3BattleNet, OfflineGeneral }`:

| ID | Check | Behavior for **C&C:Online** | Behavior for **RA3 Battle.net** | Behavior for **Offline** | Safe 1-Click Fix |
|---|---|---|---|---|---|
| **D1** | **Tacitus (`Data\dsound.dll` & `Tacitus.ini`)** | **Required:** If `.disabled` -> Warn & offer Enable; if `EnableOnlineCCO=false` -> Warn & fix; if missing -> Info with link to official C&C:Online site. | **Critical Conflict** if `Data\dsound.dll` is active in Battle.net's target folder! Fix: Disable (`dsound.dll.disabled`) OR activate Zero-Conflict NTFS Mirror. | Info only (offer disable if causing crashes). | Rename `.dll` <-> `.dll.disabled` / update `Tacitus.ini` / or create Mirror. |
| **D2** | **Duplicate Proxy DLLs (`winmm.dll` / `dsound.dll`)** | **Critical Conflict** if BOTH `Data\dsound.dll` and `Data\winmm.dll` (`Cnc Online Proxy`) exist. | **Critical Conflict** if `winmm.dll` is present without `ra3bn.delegate` (or alongside `dsound.dll`). | Warn if leftover proxy DLLs exist. | Back up & disable conflicting `winmm.dll` -> `winmm.dll.disabled`. |
| **D3** | **Registry `IFEO` Hijacks** | Check `IFEO\ra3_1.12.game` and `IFEO\ra3_1.13.game` for legacy Revora `cnc-online.exe` hijacks (**Critical**). Recognize `BattleLab.exe` on `RA3.exe` as healthy/known. | Same — flag legacy Revora `IFEO` on `ra3_1.12.game` as **Critical** (it hijacks Battle.net's Quick Launcher!). | Flag broken/orphaned `IFEO` pointers whose target `.exe` no longer exists. | Remove broken/legacy `IFEO` key (with `.reg` backup; UAC-elevated). |
| **D4** | **Registry, Language Pack & CD-Key (`ergc`)** | Verify `Install Dir`, `App Paths\RA3.exe`, `HKLM` vs `HKCU` `language` vs actual `RA3_<lang>_*.SkuDef` & `Data\Lang-*.big`, and `ergc` presence. On **Steam** installs only, warn if retail `Data\paul.dll` (SecuROM) was dropped in. | Same. | Same. | Repair `Install Dir` / `App Paths` / align `language` to an actually installed language; open dialog for user to enter their own legitimate CD-Key into `ergc`; move stray `paul.dll` on Steam installs (backed up). |
| **D5** | **Game Version, `SkuDef` & Community Patch `1.12.8`** | Check `RA3_english_1.13.SkuDef` vs `CommunityPatch\RA3_.SkuDef`. If `CommunityPatch\` exists but `1.13.SkuDef` was reset by Steam Verify -> **Warning** with 1-click repair (+ optional Steam-proof `RA3_english_1.14.SkuDef`). | Verify `Data\ra3_1.12.game` & `RA3_<lang>_1.12.SkuDef` exist (**Critical** if missing; warn if only `1.13` exists). | Verify valid `.SkuDef` chain. | Re-apply `1.12.8` SkuDef or create `RA3_english_1.14.SkuDef` (backed up). |
| **D6** | **4GB / Large Address Aware (LAA)** | Check COFF header `Characteristics & 0x0020` on `Data\ra3_1.12.game` (Info/Recommended for stability). | **Warning** if LAA is OFF on `ra3_1.12.game` (required by Corona / heavy Battle.net mods). | Recommended if mods installed. | Toggle bit `0x0020` in PE header (after creating `.backup`). |
| **D7** | **Non-ASCII Install / SkuDef Path** | **Critical** if install path or `.SkuDef` filenames contain non-ASCII characters (breaks RA3 file/map loaders). | Same. | Same. | Explain & guide folder move (no risky auto-move of Steam apps). |
| **D8** | **`Options.ini` Multiplayer & Lobby Hygiene** | Check active profile's `Options.ini` for `FirewallPortOverride` or stale `GameSpyIPAddress != 0.0.0.0`. | Same. | Check missing/corrupt `Options.ini`. | Clean broken keys in `Options.ini` (backed up). |
| **D9** | **Windows 10/11 Stability (`DirectPlay`, `DX9`, `High-DPI`, Overlays)** | Check `DirectPlay` feature, `d3dx9_35.dll`, `AppCompatFlags\Layers` (`HIGHDPIAWARE`) on `ra3_1.12.game`/`RA3.exe`, and advise if **Steam Overlay + DXVK + Tacitus** are stacked (Steam installs only). | Same (plus DXVK + EasyHook advisory). | Same. | Apply `HIGHDPIAWARE` in `HKCU` (no UAC needed!); offer UAC-elevated `Enable DirectPlay`; link to official DirectX 9 runtime if missing. |
| **D10** | **`Data\gp.info` Cache & Steam Cloud** | Check if `Data\gp.info` belongs to another network; on Steam installs, inspect `Steam\logs\cloud_log.txt` for active `AppID 17480` sync conflicts. | Same. | Steam Cloud conflict notice (Steam only). | Swap/clear `Data\gp.info` into per-network vault; explain how to resolve Steam Cloud prompt (`Local Save`). |
| **D11** | **RA3 Battle.net Client & Path Alignment** | Skipped (`Not Applicable`). | Verify `Ra3.BattleNet.Desktop.exe` & `Contents\NativeDll.dll` exist, and check whether `Settings.json -> GamePath` points to a clean (no-`dsound.dll`) folder. | Skipped. | Update `Settings.json -> GamePath` (backed up) or link to official RA3 Battle.net site. |

#### External File & Registry Schemas (Verified on Disk)
- **`Data\Tacitus.ini` (D1):** Located in `<InstallDir>\Data\Tacitus.ini`. Relevant keys: `[MISC]` -> `TacitusEnabled = true|false`, `[NETWORK]` -> `EnableOnlineCCO = true|false`.
- **`Cnc Online Proxy` (D2):** `<InstallDir>\Data\winmm.dll` (identified as proxy whenever `Data\winmm.dll` exists alongside `ra3_1.12.game`) + optional root `<InstallDir>\config.json` containing `"ra3bn": { "delegate": true }`.
- **`IFEO` (D3):** Scan both 64-bit (`HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\<exe>`) and 32-bit (`WOW6432Node`) views for `RA3.exe`, `ra3_1.12.game`, `ra3_1.13.game`. Cleanup removes **only the `Debugger` value** (and deletes the `<exe>` subkey only if it has zero remaining values/subkeys).
- **Registry `ergc` & Language Mapping (D4, verified from Steam `installscript.vdf`):**
  - `ergc`: `HKLM\SOFTWARE\WOW6432Node\Electronic Arts\Electronic Arts\Red Alert 3\ergc`, `(Default)` value = 20-character alphanumeric key (no hyphens; hyphens stripped automatically if the user pastes a hyphenated key). Checked on all editions (Steam's `installscript.vdf` also populates `ergc`).
  - `language`: `HKLM\SOFTWARE\WOW6432Node\Electronic Arts\Electronic Arts\Red Alert 3\language` (e.g., `English (US)`, `Russian`, `Chinese_t`, `German`, `French`, `Spanish`, `Italian`, `Polish`, `Czech`, `Hungarian`, `Korean`, `Thai`) and `HKCU\Software\Electronic Arts\Electronic Arts\Red Alert 3\language` (e.g., `English`, `Russian`, `Chinese_t`, ...), mapped to `<lang>` in `RA3_<lang>_1.*.SkuDef` (`english`, `russian`, `chinese_t`, etc.) and `Data\Lang-<Lang>*.big` / `Data\<Lang>.big`.
- **Community Patch `1.12.8` `SkuDef` (D5):** Healthy `RA3_<lang>_1.13.SkuDef` (or Steam-proof `RA3_<lang>_1.14.SkuDef`) contains the exact 3 lines:
  ```text
  set-exe Data\RA3_1.12.game
  add-config CommunityPatch\RA3_.SkuDef
  add-config RA3_<lang>_1.12.SkuDef
  ```
  Applies to whichever installed `<lang>` matches the active game language.
- **`Data\gp.info` Vault Attribution (D10):** `Data\gp.info` has no server URL field, so attribution is tracked via Doctor's vault metadata (`%LOCALAPPDATA%\RedAlertDoctor\vault\gp_state.json`: stores last active network + SHA-256 hash of `Data\gp.info` per install folder, with per-network copies `gp.info.cco` and `gp.info.bn`).
- **RA3 Battle.net `Settings.json` (5.1, D11, 5.5):** Top-level JSON string property `"GamePath"` containing the game root directory with trailing backslash (e.g., `"C:\\Program Files (x86)\\Steam\\steamapps\\common\\Command and Conquer Red Alert 3\\"`).
- **`Fix All Safe Issues` Scope *(Architect call)*:** Runs all safe in-place fixes for the selected target network, batching any needed `HKLM` / `Program Files` / `DirectPlay` fixes into **at most ONE** UAC elevation prompt (showing a clear summary list first). For multi-option fixes (`D1` Battle.net and `D5` `1.12.8`), `Fix All Safe Issues` runs the **least-invasive in-place fix** (`Disable Data\dsound.dll`, re-apply `1.12.8` to `1.13.SkuDef`) and NEVER creates an NTFS Mirror or `1.14.SkuDef` automatically without explicit user button click.

### 5.5 Optional Zero-Conflict Mode — Lightweight NTFS Mirror (`MirrorService`)
- **Target location:** `<ParentOfSelectedInstall>\Red Alert 3 - BattleNet\` (same NTFS drive as the main install, validated via `DriveInfo.DriveFormat == "NTFS"`).
- **How it's built (~10 MB disk usage instead of ~10 GB) — Denylist Strategy *(Architect call)*:**
  - Uses a **denylist** so Steam (`Data\steam_api.dll`, `steam_appid.txt`), non-English language packs (`Lang-*.big`, `RA3_<lang>_1.0..1.12.SkuDef`), and regional files are automatically preserved!
  - Top-level directories (except `Data` and `CommunityPatch`): **NTFS Directory Junctions** (`Movies`, `MoviesXML`, `Launcher`, `Support`, `Manuals`, `Trailers`, etc. — works **without Admin/UAC**).
  - Top-level files: **Real copies** for `RA3.exe`, `steam_appid.txt`, `RA3_*_1.0..1.12.SkuDef`, etc. **Excluded denylist:** `d3d9.dll` (optional checkbox to copy DXVK), `dxgi.dll`, `RA3_*_1.13.SkuDef`, `RA3_*_1.14.SkuDef`, `BACKUP_*`, `config.json` (`Cnc Online Proxy`).
  - `Data\` is a real directory:
    - Subdirectories inside `Data\` (`Data\Data\`, `Data\lang\`, `Data\Movies\`, etc.) -> **Directory Junctions**.
    - All `.big` files and non-excluded DLLs (including `steam_api.dll`, `xinput1_3.dll`, `dbghelp.dll`) -> **NTFS Hardlinks** (`CreateHardLinkW` — works **without Admin/UAC**, zero extra disk space!).
    - `Data\ra3_1.12.game` -> **Real file copy** (~9.4 MB, with 4GB/LAA patch applied cleanly so Steam Verify on the main folder NEVER strips LAA from Battle.net!).
    - **Explicitly excluded from `Data\` denylist:** `dsound.dll`, `dsound.dll.disabled`, `Tacitus.ini`, `Tacitus.log`, `winmm.dll`, `winmm.dll.disabled`, `boost_*.dll`, `libeay32.dll`, `ssleay32.dll`, `ra3_1.13.game`, `ra3_1.13.game.original`, `ra3_1.12.game.backup`, `gp.info`.
  - Writes `.redalertdoctor-mirror.json` marker storing source path & creation timestamp.
  - Updates `%LOCALAPPDATA%\Programs\RA3BattleNet\RA3BattleNetData\Settings.json` -> top-level `"GamePath"` (after backing up `Settings.json`).
- **1-Click Revert:** Restores original `"GamePath"` in `Settings.json` and safely deletes the mirror folder (removing directory junctions with `Directory.Delete(junction, recursive: false)` before deleting parent dirs — verified with unit tests so source files are NEVER touched!).

### 5.6 Backup, Undo & Privilege Architecture (`BackupService`)
- Every mutating action creates a transaction folder under `%LOCALAPPDATA%\RedAlertDoctor\Backups\yyyyMMdd_HHmmss_<ActionId>\` containing:
  - `manifest.json` (action name, timestamp, affected file/registry entries, reverse operations)
  - Copies of every modified/moved file and `.json`/`.reg` export of every modified registry value.
- **Privileges (UAC):**
  - Main GUI runs as **standard user (`asInvoker`)** — never nags with UAC on startup!
  - Only specific fixes that touch `HKLM` Registry (`D3` IFEO cleanup, `D4` `HKLM` Registry repair), `DirectPlay` DISM (`D9`), or files under `C:\Program Files (x86)\` (when non-writable by standard user) invoke a small elevated self-relaunch verb (`RedAlertDoctor.exe --apply-plan <tempPlanJson>`) with a clear Windows UAC shield icon on those buttons.

### 5.7 Installer & Selective Uninstaller (`Installer/` + `--uninstall-wizard`)
To ensure any player can try Red Alert Doctor with zero fear of permanent side effects, the application ships as an **NSIS 3 installer (`RedAlertDoctor-Setup-v1.0.0.exe`)** with a matching **Selective Uninstaller** registered in Windows *Installed Apps*:
- **Installer (`Installer/RedAlertDoctor.nsi`):**
  - Per-user default install to `%LOCALAPPDATA%\Programs\RedAlertDoctor` (no UAC needed for install) with Dr. Natasha icon (`red_alert_doctor.ico`), Desktop shortcut (checked by default), Start Menu shortcut, and Windows `HKCU\...\Uninstall\RedAlertDoctor` registration.
  - Bundles self-contained (or framework-dependent + .NET check) `RedAlertDoctor.exe` + `Uninstall.exe`. *(Default: self-contained single-file `win-x64` so non-technical players need zero prerequisites.)*
- **Selective Uninstaller (`Uninstall.exe` -> `RedAlertDoctor.exe --uninstall-wizard`):**
  - Before removing program files, `Uninstall.exe` launches `RedAlertDoctor.exe --uninstall-wizard` (matching Dr. Natasha UI) which inspects Doctor's real backup manifests & settings and displays **only the items Doctor actually modified**, with sensible defaults and a 1-click **"Revert Everything (As If Never Installed)"** preset:
    1. **Remove Zero-Conflict NTFS Mirror & restore RA3 Battle.net `GamePath`** — *Checked by default (Revert/Remove)*; deletes only junctions/hardlinks/mirror copies, never touches source game files.
    2. **Restore `Data\dsound.dll`, `Data\winmm.dll`, and `Data\gp.info` to pre-Doctor state** — *Checked by default (Revert)* so no `.disabled` files are left stranded.
    3. **Revert created network profiles (`*CCO`/`*BN`) & campaign unlocks (`ProfileData.ini` / `movies.ini`)** — *Unchecked by default (Keep user's profiles & unlocked missions)*; checking it restores `directory.ini` and `ProfileData.ini` from initial backup.
    4. **Revert game stability fixes (`4GB/LAA`, `High-DPI`, `SkuDef`/`1.14`, Registry/Language repairs)** — *Unchecked by default (Keep healthy fixes)*; checking it restores all backed-up files and registry entries from Doctor's initial backups (batching UAC into at most one prompt if `HKLM`/Program Files items are checked).
    5. **Delete Red Alert Doctor settings, logs & backup store (`%LOCALAPPDATA%\RedAlertDoctor`)** — *Checked by default (Clean remove)*, executed after all chosen reverts succeed.
  - If the user clicks Cancel in the wizard, uninstall aborts cleanly with nothing deleted. On Continue, NSIS removes the program folder, shortcuts, and Add/Remove Programs registration.

---

## 6. Decisions Left to the Builder
- Exact WPF XAML control styling details, animations, and responsive spacing within the defined Dr. Natasha / Soviet Medical Corps palette.
- Internal C# namespace layout and MVVM helper classes (`CommunityToolkit.Mvvm` or lightweight `ObservableObject` / `RelayCommand`).
- NSIS compiler path resolution (reusing local `makensis.exe` with `/INPUTCHARSET UTF8`).
- Exact unit test framework (`xUnit` or `MSTest` via `dotnet test`).

---

## 7. Verification Plan
1. **Automated Unit Tests (`dotnet test`):**
   - `DirectoryIniCodecTests`: Round-trip encode/decode matching the real `%APPDATA%\Red Alert 3\Profiles\directory.ini`.
   - `PpkCodecTests`: Verified against real disk samples (`Bro` -> `[9, 8, 2]`, `1234` -> `[0, 0, 0]`, and `UnlockAll` -> `[9, 9, 9]` round-trip across all keys `k ∈ 3..9`).
   - `LAAHeaderTests`: Verifies PE COFF `Characteristics` bit `0x0020` detection, patching, and revert on a synthetic PE buffer.
   - `OptionsSanitizerTests`: Verifies removal of `FirewallPortOverride`, reset of non-`0.0.0.0` `GameSpyIPAddress`, and preservation of all graphics/audio settings.
   - `DiagnosticsMatrixTests`: Verifies that the exact same game folder produces **opposite, network-accurate** diagnoses for `CncOnline` vs `Ra3BattleNet` vs `OfflineGeneral`, and that Steam-only checks are skipped on non-Steam installs.
   - `NtfsMirrorTests`: Creates and reverts a real temp NTFS mirror on disk, asserting hardlinks work, `dsound.dll` is excluded, and **deleting the mirror NEVER deletes any source files**.
   - `BackupUndoTests`: Verifies full round-trip backup + restore.
2. **Live Read-Only Verification:** Launch `RedAlertDoctor.exe`, verify auto-discovery of both `C:\...\Steam\...` and `E:\Red Alert 3\`, run read-only checkups in all 3 network modes, and capture a live visual screenshot of the Dr. Natasha UI to confirm layout, contrast, and polish.
