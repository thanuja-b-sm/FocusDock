$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\FocusDock\FocusDock.csproj'

dotnet run --project $project
