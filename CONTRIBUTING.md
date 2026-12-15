# Contributing to FocusDock

Thank you for your interest in contributing to **FocusDock**! FocusDock is designed to stay fast, calm, local-first, and easy to maintain. Please read these guidelines before starting work.

## 1. Development Environment

- **OS:** Windows 11 x64
- **.NET SDK:** .NET 10 SDK (`global.json` pins `10.0.405` with `latestPatch` roll-forward)
- **IDE / Editor:** Visual Studio, VS Code, or any C#/.NET editor
- **Runtime (optional for notification testing):** Windows App Runtime 2.7 (`x64`)
- **Installer Builds (optional):** Inno Setup 7 (`ISCC.exe`)

## 2. Getting Started Locally

1. **Fork** the repository on GitHub and clone your fork:

   ```powershell
   git clone https://github.com/<your-username>/FocusDock.git
   cd FocusDock
   ```

2. **Restore NuGet dependencies:**

   ```powershell
   dotnet restore .\FocusDock.sln
   ```

3. **Build the solution:**

   ```powershell
   dotnet build .\FocusDock.sln -c Debug --no-restore
   dotnet build .\FocusDock.sln -c Release --no-restore
   ```

4. **Run the application:**

   ```powershell
   dotnet run --project .\src\FocusDock\FocusDock.csproj
   ```

See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for publishing (`scripts/publish.ps1`) and installer compilation (`scripts/installer/FocusDock.iss`).

## 3. Branching and Pull Request Workflow

1. Start from the latest `main` branch:

   ```powershell
   git checkout main
   git pull origin main
   ```

2. Create a descriptive feature or fix branch:

   ```powershell
   git checkout -b fix/your-short-topic
   ```

3. Keep changes focused and aligned with the existing WPF/MVVM + service/repository structure (see [AGENTS.md](AGENTS.md) and [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)).
4. Never commit build outputs (`bin/`, `obj/`, `artifacts/`), local SQLite databases, logs, secrets, or personal settings.
5. Verify both Debug and Release builds succeed with zero errors and manually test your changes on Windows 11 before opening a Pull Request.
6. Submit a Pull Request against `main` describing what changed, why, and how it was tested.

## 4. Reporting Bugs

When opening an issue on GitHub, please include:

- FocusDock version (shown in **Settings → About**)
- Windows 11 build/version
- Clear steps to reproduce the issue
- Expected behavior vs. actual behavior
- Any relevant entries from `%LOCALAPPDATA%\FocusDock\logs\reminder-engine.log` (excluding personal task titles if private)

## 5. Code of Conduct

All contributors and maintainers are expected to follow our [Code of Conduct](CODE_OF_CONDUCT.md).
