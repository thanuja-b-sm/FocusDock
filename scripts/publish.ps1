$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $root 'FocusDock.sln'
$project = Join-Path $root 'src\FocusDock\FocusDock.csproj'
$output = Join-Path $root 'artifacts\publish\win-x64'

Write-Host 'Cleaning previous framework-dependent publish output...' -ForegroundColor Cyan
if (Test-Path $output) {
    Remove-Item -Path $output -Recurse -Force
}

Write-Host 'Restoring FocusDock dependencies for win-x64...' -ForegroundColor Cyan
dotnet restore $solution -r win-x64
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host 'Publishing framework-dependent FocusDock (Release, win-x64)...' -ForegroundColor Cyan
dotnet publish $project `
    -c Release `
    -r win-x64 `
    --self-contained false `
    --no-restore `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $output
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$requiredFiles = @(
    'FocusDock.exe',
    'FocusDock.dll',
    'FocusDock.deps.json',
    'FocusDock.runtimeconfig.json',
    'e_sqlite3.dll',
    'Microsoft.WindowsAppRuntime.Bootstrap.dll'
)

foreach ($file in $requiredFiles) {
    $fullPath = Join-Path $output $file
    if (-not (Test-Path $fullPath)) {
        throw "Required published file missing: $fullPath"
    }
}

$publishedFiles = Get-ChildItem -Path $output -Recurse -File
$totalMb = ($publishedFiles | Measure-Object -Property Length -Sum).Sum / 1MB

Write-Host ("Published {0} files ({1:N2} MB) to: {2}" -f $publishedFiles.Count, $totalMb, $output) -ForegroundColor Green
Write-Host 'Next: compile scripts\installer\FocusDock.iss with Inno Setup 7 (ISCC.exe).' -ForegroundColor Yellow
