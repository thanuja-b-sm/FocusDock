# Development Guide

This guide covers building, running, publishing, and packaging **FocusDock v1.0.0**.

---

## 1. Prerequisites

- **OS:** Windows 11 x64
- **.NET SDK:** .NET 10 SDK (`global.json` pins version `10.0.405` with `latestPatch` roll-forward)
- **Windows App Runtime:** Windows App Runtime 2.7 (`x64`) installed locally to test native Windows App SDK (`2.7.2`) notifications
- **NuGet Restore:** Network access on first restore to fetch pinned packages from NuGet
- **Optional (Installer):** [Inno Setup 7](https://jrsoftware.org/isinfo.php) (`ISCC.exe`, checked in `%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe` or `C:\Program Files (x86)\Inno Setup 7\ISCC.exe`) for compiling `scripts\installer\FocusDock.iss`

---

## 2. Project Configuration & Pinned Packages

Target settings live in [src/FocusDock/FocusDock.csproj](../src/FocusDock/FocusDock.csproj):

- **TargetFramework:** `net10.0-windows10.0.19041.0`
- **SupportedOSPlatformVersion:** `10.0.19041.0`
- **PlatformTarget:** `x64`
- **Deployment mode:** Unpackaged (`<WindowsPackageType>None</WindowsPackageType>`, `<WindowsAppSdkBootstrapInitialize>false</WindowsAppSdkBootstrapInitialize>`) using `UseWPF` and `UseWindowsForms`

Pinned NuGet dependencies:

- `CommunityToolkit.Mvvm` `8.4.2`
- `Microsoft.Data.Sqlite` `10.0.16`
- `Microsoft.WindowsAppSDK` `2.7.2`

---

## 3. Restore, Build, and Run

Run all commands from the repository root (`C:\Projects\FocusDock`) in PowerShell:

### Restore & Build

```powershell
dotnet restore .\FocusDock.sln
dotnet build .\FocusDock.sln -c Debug --no-restore
dotnet build .\FocusDock.sln -c Release --no-restore
```

Helper script for Debug builds:

```powershell
.\scripts\build.ps1
```

### Run

```powershell
dotnet run --project .\src\FocusDock\FocusDock.csproj
```

Helper script:

```powershell
.\scripts\run.ps1
```

To test silent tray startup locally:

```powershell
dotnet run --project .\src\FocusDock\FocusDock.csproj -- --start-hidden
```

---

## 4. Publishing (Framework-Dependent Windows x64)

`scripts/publish.ps1` cleans previous output, restores `win-x64` dependencies, and publishes a framework-dependent Release build (excluding `.pdb` symbol files) ready for installer packaging:

```powershell
.\scripts\publish.ps1
```

This runs:

```powershell
dotnet publish .\src\FocusDock\FocusDock.csproj -c Release -r win-x64 --self-contained false --no-restore -p:DebugType=none -p:DebugSymbols=false -o .\artifacts\publish\win-x64
```

Published files are written to `artifacts\publish\win-x64` (gitignored). The `.NET 10 Desktop Runtime` is intentionally not bundled so the installer stays compact (~22 MB).

---

## 5. Compiling and Understanding the Installer

[scripts/installer/FocusDock.iss](../scripts/installer/FocusDock.iss) packages `artifacts\publish\win-x64` into `artifacts\installer\FocusDock-Setup-x64.exe` (version `1.0.0`) using Inno Setup 7 (`C:\Program Files\FocusDock` default install directory, `Junox Labs` publisher).

### Build Steps

1. Run `.\scripts\publish.ps1`.
2. Compile with Inno Setup 7 (`ISCC.exe`):

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe" .\scripts\installer\FocusDock.iss
```

3. Output installer location (gitignored): `artifacts\installer\FocusDock-Setup-x64.exe`.

### Runtime Prerequisites & Installation Behavior

- **`.NET 10 Desktop Runtime (Windows x64)`:** Detected via `HKLM\SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App` (`10.* = 1`) and `%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\10.*`. If missing, downloads Microsoft's official installer (`https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe`) and runs `/install /quiet /norestart`.
- **`Windows App Runtime 2.7 (Windows x64)`:** Detected via `Microsoft.WindowsAppRuntime.2` (`2.7.*`, `x64`) and `MicrosoftCorporationII.WinAppRuntime.Main.2` (`2.7.*`, `x64`) AppModel registry keys / `Get-AppxPackage`. If missing, downloads Microsoft's official installer (`https://aka.ms/windowsappsdk/2.7/latest/windowsappruntimeinstall-x64.exe`) and runs `--quiet`.
- **Shortcuts & Startup:** Offers optional Start Menu shortcut (default on), Desktop shortcut, Windows startup (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FocusDock`), and non-elevated post-install launch (`runasoriginaluser`). Upgrades preserve any existing `Run\FocusDock` entry (including `--start-hidden`) and update its path without creating duplicates.
- **Uninstallation Behavior:** Removes installed binaries under `{app}`, installer shortcuts, and `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FocusDock`, while preserving `%LOCALAPPDATA%\FocusDock\data\focusdock.db` and `%LOCALAPPDATA%\FocusDock\settings.json`.
- **Known Limitations:** Internet connectivity is required during installation if `.NET 10 Desktop Runtime (x64)` or `Windows App Runtime 2.7 (x64)` is not yet installed. The installer requests administrative mode (`PrivilegesRequired=admin`) for `Program Files` and runtime installation. Its optional startup task writes `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FocusDock`; upgrade reconciliation and uninstall cleanup also access `HKEY_CURRENT_USER` from the elevated installer/uninstaller. If Windows prompts for credentials for a different administrator account, that hive belongs to the administrator, so startup registration can be created, rewritten, or removed in the administrator's profile instead of the initiating user's profile. The application itself continues to manage the signed-in user's startup setting through **Settings** or the tray menu, and it reconciles its executable path when that user launches FocusDock. This limitation is retained because Setup and Uninstall do not provide a safe, symmetric original-user execution path for all elevation modes; changing only the installer-side write would leave upgrade or uninstall behavior inconsistent. Inno Setup's HKCU warning is therefore intentional and must not be suppressed.

---

## 6. Local Data & Diagnostics

During local runs, FocusDock reads and writes exclusively under `%LOCALAPPDATA%\FocusDock`:

- `%LOCALAPPDATA%\FocusDock\data\focusdock.db` — SQLite database (`PRAGMA user_version = 2`)
- `%LOCALAPPDATA%\FocusDock\settings.json` — JSON application settings
- `%LOCALAPPDATA%\FocusDock\logs\reminder-engine.log` — Reminder and notification diagnostic log

Do not delete `focusdock.db` during routine troubleshooting—schema updates use forward-only transactional migrations in `DatabaseService`.

---

## 7. Git Branching & Contribution Workflow

- `main`: Stable, verified public releases (currently `v1.0.0`).
- `feature/*`: Feature, fix, and release preparation branches merged into `main` via Pull Requests or verified merge commits after testing on Windows.

Follow the guidelines in [AGENTS.md](../AGENTS.md) before modifying code: always branch from the latest `main`, keep each phase scoped, run Debug and Release builds, and merge back into `main` only after manual verification on Windows.
