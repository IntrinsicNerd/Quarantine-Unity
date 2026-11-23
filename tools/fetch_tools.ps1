# Installs the tools this project needs. Safe to re-run: winget skips packages already installed.
# Usage: powershell -ExecutionPolicy Bypass -File tools\fetch_tools.ps1
$ErrorActionPreference = 'Stop'

$packages = @(
    'Microsoft.DotNet.SDK.8',        # any SDK >= 8 works; skipped if a newer one is present
    'Gyan.FFmpeg',                   # FLIC/audio conversion
    '7zip.7zip',                     # CD image extraction
    'DOSBoxStaging.DOSBoxStaging'    # runs the original game for reference screenshots
)

foreach ($id in $packages) {
    if ($id -eq 'Microsoft.DotNet.SDK.8' -and (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        $major = (dotnet --list-sdks | ForEach-Object { [int]($_.Split('.')[0]) } | Measure-Object -Maximum).Maximum
        if ($major -ge 8) { Write-Host "dotnet SDK $major present, skipping $id"; continue }
    }
    $listed = winget list --id $id -e --accept-source-agreements 2>$null | Select-String $id
    if ($listed) { Write-Host "$id already installed"; continue }
    Write-Host "Installing $id ..."
    winget install --id $id -e --silent --accept-package-agreements --accept-source-agreements
}

$dosbox = Join-Path $env:LOCALAPPDATA 'Programs\DOSBox Staging\dosbox.exe'
if (-not (Test-Path $dosbox)) { Write-Warning "DOSBox Staging not found at $dosbox" }
if (-not (Test-Path 'C:\Program Files\7-Zip\7z.exe')) { Write-Warning '7-Zip not found at C:\Program Files\7-Zip\7z.exe' }
Write-Host 'Done.'
