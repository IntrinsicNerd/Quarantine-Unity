# Batch-mode Windows x64 build into Builds\Win64, then a scan proving no original game data ended up in it.
# Usage: powershell -ExecutionPolicy Bypass -File tools\build.ps1 [-Unity "C:\...\Unity.exe"]
# Close the Unity editor first (one editor per project).
param([string]$Unity = "")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$version = ((Get-Content "$root\UnityProject\ProjectSettings\ProjectVersion.txt")[0] -split ' ')[1]
if (-not $Unity) {
    $Unity = @("C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe",
               "C:\Unity\$version\Editor\Unity.exe",  # Hub install location changed to avoid admin prompts (docs/SETUP.md)
               "$env:ProgramFiles\Unity $version\Editor\Unity.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Unity -or -not (Test-Path $Unity)) { throw "Unity $version not found. Install it with Unity Hub or pass -Unity <path to Unity.exe>." }

$out = "$root\Builds\Win64"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
$log = "$root\Builds\build.log"
New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
Write-Host "Building with $Unity ..."
$p = Start-Process -FilePath $Unity -Wait -PassThru -ArgumentList @(
    '-batchmode', '-quit', '-projectPath', "`"$root\UnityProject`"", '-logFile', "`"$log`"",
    '-executeMethod', 'Quarantine.Editor.BuildTool.BuildBatch', '-out', "`"$out\Quarantine.exe`"")
if ($p.ExitCode -ne 0) { Select-String -Path $log -Pattern 'error|Quarantine' | Select-Object -Last 30; throw "Unity build failed (exit $($p.ExitCode)); see $log" }

# No game data: no original file types, and no known original-data signatures in any byte of the output.
$ext = '.map', '.blk', '.bsp', '.spr', '.img', '.voc', '.fli', '.enc', '.dat', '.kpg', '.zzz', '.gam', '.set'
# MonoBleedingEdge\etc\mono\*\settings.map are Mono runtime config; the signature scan below still reads them.
$bad = Get-ChildItem $out -Recurse -File | Where-Object { $ext -contains $_.Extension.ToLower() -and $_.FullName -notlike "*\MonoBleedingEdge\*" }
if ($bad) { throw "Build contains original game file types: $($bad.FullName -join ', ')" }
# Data headers, not just magic words (Quarantine.Formats.dll contains "IMAGEX" as a literal):
# IMG = "IMAGEX" + width 320 + height 200 (LE words); VOC = magic + 0x1A + header size 0x001A.
$sigs = "IMAGEX@$([char]1)$([char]0xC8)$([char]0)", "Creative Voice File$([char]0x1A)$([char]0x1A)$([char]0)"
$latin1 = [System.Text.Encoding]::GetEncoding(28591)  # byte-for-byte
foreach ($f in Get-ChildItem $out -Recurse -File) {
    $text = $latin1.GetString([System.IO.File]::ReadAllBytes($f.FullName))
    foreach ($s in $sigs) { if ($text.Contains($s)) { throw "Signature '$s' found in $($f.FullName): game data leaked into the build" } }
}
$size = (Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("Build OK: {0} ({1:0.0} MB), no game data signatures." -f "$out\Quarantine.exe", $size)
