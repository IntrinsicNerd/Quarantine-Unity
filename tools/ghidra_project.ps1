# Creates the Ghidra project tools\ghidra_projects\Quarantine (gitignored), imports SKIPIT.EXE from the
# game install, auto-analyses it, and applies our labels (tools\ghidra_scripts\ApplyQuarantineLabels.java).
# Re-run to re-apply labels; add -Reimport to start the project over (discards manual edits in Ghidra).
# Close the Ghidra GUI first: the project can only be open in one place.
# Usage: powershell -ExecutionPolicy Bypass -File tools\ghidra_project.ps1 [-Reimport]
param([switch]$Reimport)
$ErrorActionPreference = 'Stop'

$repo = Split-Path (git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir)
$ghidra = Get-ChildItem (Join-Path $repo 'tools\ghidra') -Directory -Filter 'ghidra_*_PUBLIC' | Select-Object -Last 1
if (-not $ghidra) { throw 'Ghidra not installed: run tools\fetch_ghidra.ps1 first' }
$headless = Join-Path $ghidra.FullName 'support\analyzeHeadless.bat'
$projDir = Join-Path $repo 'tools\ghidra_projects'
$game = $env:QUARANTINE_DOS_DIR
if (-not $game) { $game = 'C:\Games\Quarantine\Q' }
$exe = Join-Path $game 'SKIPIT.EXE'
if (-not (Test-Path $exe)) { throw "SKIPIT.EXE not found in '$game'. Set QUARANTINE_DOS_DIR to the game folder." }
New-Item -ItemType Directory -Force $projDir | Out-Null
$log = Join-Path $projDir 'headless.log'
$scripts = Join-Path $PSScriptRoot 'ghidra_scripts'
$seabrook = Join-Path $repo 'reference\seabrook-quarantine'

$exists = Test-Path (Join-Path $projDir 'Quarantine.rep\idata')
if ($Reimport -or -not $exists) {
    Write-Host "Importing and analysing $exe (about 30 s) ..."
    & $headless $projDir Quarantine -import $exe -overwrite -scriptPath $scripts -postScript ApplyQuarantineLabels.java $seabrook *> $log
} else {
    Write-Host 'Re-applying labels ...'
    & $headless $projDir Quarantine -process SKIPIT.EXE -noanalysis -scriptPath $scripts -postScript ApplyQuarantineLabels.java $seabrook *> $log
}
if ($LASTEXITCODE) { Get-Content $log -Tail 30; throw "analyzeHeadless failed, see $log" }
Get-Content $log | Select-String 'ApplyQuarantineLabels.java>|REPORT|ERROR' | ForEach-Object { $_.Line.Trim() }
