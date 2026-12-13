$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\FocusDock\FocusDock.csproj'
$output = Join-Path $root 'artifacts\publish\win-x64'

Write-Host 'Publishing self-contained FocusDock for Windows x64...' -ForegroundColor Cyan
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $output

Write-Host "Published files: $output" -ForegroundColor Green
Write-Host 'Next: compile installer\FocusDock.iss with Inno Setup.' -ForegroundColor Yellow
