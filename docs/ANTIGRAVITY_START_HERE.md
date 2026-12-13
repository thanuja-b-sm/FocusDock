# Antigravity — start here

The initial FocusDock baseline is in place. Before changing code, read:

1. `README.md`
2. `AGENTS.md`
3. `docs/BASELINE_SCOPE.md`
4. `docs/ARCHITECTURE.md`

## First task after extracting the ZIP

1. Open the repository folder in Antigravity.
2. Open its integrated PowerShell terminal.
3. Run `dotnet restore .\FocusDock.sln`.
4. Run `dotnet build .\FocusDock.sln -c Debug`.
5. Run `dotnet run --project .\src\FocusDock\FocusDock.csproj`.
6. Manually verify quick add, task editor, deadlines, priorities, filters, completion, editing, deletion, and persistence after restarting.

Do not start redesigning the application before this baseline has been built and inspected. Fix compile/runtime issues first, then report the exact findings. Do not add reminders, startup, tray, hotkeys, or installer behaviour in this first verification task.
