# Development Guide

This guide covers building, running, publishing, and packaging **FocusDock v0.7.0**.

---

## 1. Prerequisites

- **OS:** Windows 11 x64
- **.NET SDK:** .NET 10 SDK (`global.json` pins version `10.0.405` with `latestPatch` roll-forward)
- **Windows App Runtime:** Windows App Runtime 2.7 (`x64`) installed locally to test native Windows App SDK (`2.7.2`) notifications
- **NuGet Restore:** Network access on first restore to fetch pinned packages from NuGet
- **Optional (Installer):** [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`) for compiling `installer\FocusDock.iss`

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

## 4. Publishing (Self-Contained Windows x64)

`scripts/publish.ps1` produces a self-contained `win-x64` deployment directory ready for installer packaging:

```powershell
.\scripts\publish.ps1
```

This executes:

```powershell
dotnet publish .\src\FocusDock\FocusDock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o .\artifacts\publish\win-x64
```

Published files are written to `artifacts\publish\win-x64` (gitignored).

---

## 5. Compiling the Installer

[installer/FocusDock.iss](../installer/FocusDock.iss) packages the files in `artifacts\publish\win-x64` into a per-user Inno Setup installer (`PrivilegesRequired=lowest`, installing into `%LOCALAPPDATA%\Programs\FocusDock`).

Steps:

1. Run `.\scripts\publish.ps1`.
2. Ensure Inno Setup 6 (`ISCC.exe`) is installed.
3. Open `installer\FocusDock.iss` in Inno Setup Compiler and choose **Build → Compile**, or run from PowerShell:

```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" .\installer\FocusDock.iss
```

4. Output installer path (gitignored): `artifacts\installer\FocusDock-Setup-x64.exe`.

> **Packaging dependency note:** Because FocusDock targets `Microsoft.WindowsAppSDK` `2.7.2` with `WindowsPackageType=None`, target PCs need Windows App Runtime 2.7 (`x64`) installed for native Windows notifications to register. Bundling or checking that prerequisite in the final installer is planned for Phase 8.

---

## 6. Local Data & Diagnostics

During local runs, FocusDock reads and writes exclusively under `%LOCALAPPDATA%\FocusDock`:

- `%LOCALAPPDATA%\FocusDock\data\focusdock.db` — SQLite database (`PRAGMA user_version = 2`)
- `%LOCALAPPDATA%\FocusDock\settings.json` — JSON application settings
- `%LOCALAPPDATA%\FocusDock\logs\reminder-engine.log` — Reminder and notification diagnostic log

Do not delete `focusdock.db` during routine troubleshooting—schema updates use forward-only transactional migrations in `DatabaseService`.

---

## 7. Git Branching & Contribution Workflow

- `main`: Stable, verified baseline releases (currently `v0.7.0`).
- `feature/phase-8`: Upcoming Phase 8 branch (created from latest `main` when Phase 8 begins).
- `feature/phase-9`: Upcoming Phase 9 branch.

Follow the guidelines in [AGENTS.md](../AGENTS.md) before modifying code: always branch from the latest `main`, keep each phase scoped, run Debug and Release builds, and merge back into `main` only after manual verification on Windows.
