# Opens the Ghidra GUI on the Quarantine project (tools\ghidra_projects\Quarantine).
# Then double-click SKIPIT.EXE in the project window; the GhidraMCP plugin (port 8080) runs inside that CodeBrowser window.
# Usage: powershell -ExecutionPolicy Bypass -File tools\run_ghidra.ps1
$ErrorActionPreference = 'Stop'
$repo = Split-Path (git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir)
$ghidra = Get-ChildItem (Join-Path $repo 'tools\ghidra') -Directory -Filter 'ghidra_*_PUBLIC' | Select-Object -Last 1
if (-not $ghidra) { throw 'Ghidra not installed: run tools\fetch_ghidra.ps1 first' }
$gpr = Join-Path $repo 'tools\ghidra_projects\Quarantine.gpr'
if (-not (Test-Path $gpr)) { throw 'No Ghidra project yet: run tools\ghidra_project.ps1 first' }
Start-Process (Join-Path $ghidra.FullName 'ghidraRun.bat') -ArgumentList "`"$gpr`"" -WindowStyle Hidden
Write-Host "Ghidra starting with $gpr"
