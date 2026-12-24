# Red Alert Doctor

A transparent, reversible desktop switcher, diagnostic, and repair utility for **Command & Conquer: Red Alert 3** — designed to eliminate multiplayer conflicts between **C&C:Online (Tacitus)** and **RA3 Battle.net**.

## Key Features
- **Switch & Play:** Choose **C&C:Online**, **RA3 Battle.net**, or **Offline / Campaign**. Automatically creates/switches to a dedicated per-network profile (`*CCO` / `*BN`) inheriting your graphics (`Options.ini`), hotkeys (`hotkeys.ini`), and campaign progress without mixing login credentials, swaps `Data\gp.info`, and handles `Data\dsound.dll` cleanly.
- **Zero-Conflict Mode (~10 MB NTFS Mirror):** Optional 1-click hardlink/junction Battle.net mirror (`Red Alert 3 - BattleNet`) with clean `1.12` + 4GB/LAA and zero `dsound.dll` — so even if you forget to open Doctor and launch Battle.net or Steam directly, neither network can ever break the other.
- **Network-Aware Doctor (11 Checks):** Asks which network you want to play on and adapts every check and 1-click fix accordingly (Tacitus `dsound.dll`, duplicate `winmm.dll`, legacy `IFEO` hijacks, EA Registry + Language Pack alignment + legitimate `ergc` CD-Key entry, Steam-only `paul.dll` warning, Community Patch `1.12.8` + Steam-proof `1.14.SkuDef`, 4GB/LAA, Non-ASCII paths, `Options.ini` hygiene, High-DPI/DX9/Overlay checks, `gp.info` & Steam Cloud).
- **Verified Campaign Mission Unlocker:** Native `PPK` codec reverse-engineered from `ra3_1.12.game` unlocks all 27 campaign missions (+ optional 51 campaign FMVs in `movies.ini`) on any existing profile with 1-click Restore.
- **Edition-Agnostic:** Works with Steam, EA App/Origin, Retail DVD, and portable folders.
- **Installer & Selective Uninstaller:** Per-user NSIS 3 installer (`RedAlertDoctor-Setup-v1.0.0.exe`) with a selective uninstaller dialog letting you keep or roll back every category of changes cleanly.

## Building From Source
```powershell
.\installer\build-release.ps1
```
