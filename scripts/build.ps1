$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $root 'FocusDock.sln'

Write-Host 'Restoring FocusDock...' -ForegroundColor Cyan
dotnet restore $solution

Write-Host 'Building FocusDock...' -ForegroundColor Cyan
dotnet build $solution -c Debug --no-restore
