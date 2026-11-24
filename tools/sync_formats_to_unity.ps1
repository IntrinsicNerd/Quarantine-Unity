# Builds Quarantine.Formats (Release) and copies the DLL + PDB into the Unity project's Plugins folder.
# Usage: powershell -ExecutionPolicy Bypass -File tools\sync_formats_to_unity.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'src\Quarantine.Formats'
$dest = Join-Path $root 'UnityProject\Assets\Quarantine\Plugins'

dotnet build $proj -c Release
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }

New-Item -ItemType Directory -Force $dest | Out-Null
$out = Join-Path $proj 'bin\Release\netstandard2.1'
foreach ($f in 'Quarantine.Formats.dll', 'Quarantine.Formats.pdb') {
    Copy-Item (Join-Path $out $f) $dest -Force
    Write-Host "Copied $f -> $dest"
}
