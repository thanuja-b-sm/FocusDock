# Development guide

## Build

```powershell
dotnet restore .\FocusDock.sln
dotnet build .\FocusDock.sln -c Debug
```

## Run

```powershell
dotnet run --project .\src\FocusDock\FocusDock.csproj
```

## Publish self-contained x64

```powershell
.\scripts\publish.ps1
```

## Database

The first application launch initializes the schema. To inspect the database, use a SQLite browser and open:

`%LOCALAPPDATA%\FocusDock\data\focusdock.db`

Do not delete this file to solve application issues. It contains the user's tasks.

## Current package references

- `CommunityToolkit.Mvvm` 8.4.2
- `Microsoft.Data.Sqlite` 10.0.16
- `Microsoft.WindowsAppSDK` 2.7.2

Package versions are pinned in `src/FocusDock/FocusDock.csproj` for reproducible restores.
