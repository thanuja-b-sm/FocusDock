# FocusDock — Agent and contributor instructions

## Product direction

FocusDock is a small, local-first Windows 11 desktop productivity assistant. Keep the application fast, calm, visually compact, and easy to maintain. It is not a team project-management platform.

## Frozen baseline decisions

- Language: C#.
- Target: .NET 10 WPF (`net10.0-windows`).
- UI pattern: MVVM using CommunityToolkit.Mvvm.
- Storage: SQLite using Microsoft.Data.Sqlite.
- User data: `%LOCALAPPDATA%\FocusDock\data\focusdock.db`.
- No backend, account system, cloud database, web server, or network dependency.
- Keep the current right-side dashboard direction and existing dark visual language unless a task explicitly requests a redesign.

## Implementation rules

1. Make the smallest change that fully satisfies the requested feature.
2. Do not replace WPF, SQLite, or the MVVM structure without explicit approval.
3. Do not add packages when the .NET framework or an existing dependency is sufficient.
4. Do not introduce a backend, cloud sync, authentication, AI integration, or mobile app into v1.
5. Keep UI code in `Views`, presentation state in `ViewModels`, persistence in `Data`, and business rules in `Services`.
6. Keep window-specific behaviour (showing dialogs, dragging, minimize/close) in view code-behind; do not move WPF window operations into the view models.
7. Preserve existing task data and the SQLite database path. Never delete or reset the user's database as part of an update or migration.
8. For schema changes, add a forward-only migration strategy. Do not recreate the database.
9. Do not implement startup, tray, hotkey, or reminder behaviour by adding ad-hoc startup scripts. Use the planned Windows integration layer when that phase begins.
10. Do not claim a feature is complete until it is implemented and has been manually verified on Windows.

## Before finishing a code change

Run:

```powershell
dotnet build .\FocusDock.sln -c Debug
```

For packaging-related changes, also run the publish script and compile the Inno Setup script. Report any command that could not be run. Do not hide build errors or replace verification with assumptions.

## UI direction

- Compact floating panel, approximately 400–420 px wide.
- Dark charcoal/navy surfaces with restrained blue-violet accent.
- Readable typography, clear hierarchy, generous spacing, rounded cards.
- Avoid excessive gradients, unnecessary animation, clutter, and large navigation structures.
- Keep quick task entry immediately accessible.
