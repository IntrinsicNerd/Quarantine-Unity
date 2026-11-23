<#
  Quarantine port: hands-free runner.
  Runs Claude Code headless in a loop. Each iteration is a fresh session (fresh context)
  that reads Prompts/RUNNER.md + Prompts/STATE.md and does the next chunk of work.
  Stops when the runner sets STATUS to NEEDS_USER or DONE, or when something looks stuck.

  Usage (from anywhere):
    powershell -ExecutionPolicy Bypass -File .\Prompts\run_all.ps1
    powershell -ExecutionPolicy Bypass -File .\Prompts\run_all.ps1 -Mode bypassPermissions
    powershell -ExecutionPolicy Bypass -File .\Prompts\run_all.ps1 -BudgetPerRun 15 -MaxRuns 50
#>
param(
    [string]$Mode = "auto",          # permission mode: auto (recommended) | acceptEdits | bypassPermissions
    [double]$BudgetPerRun = 0,       # optional --max-budget-usd per session; 0 = no cap
    [int]$MaxRuns = 100,             # safety cap on loop iterations
    [int]$MaxStalls = 3              # stop after this many runs in a row that don't change STATE.md
)

$ErrorActionPreference = "Continue"
$promptsDir = $PSScriptRoot
$root       = Split-Path -Parent $promptsDir
$state      = Join-Path $promptsDir "STATE.md"
$logDir     = Join-Path $promptsDir "logs"
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
Set-Location $root

if (-not (Get-Command claude -ErrorAction SilentlyContinue)) {
    Write-Host "Claude Code ('claude') isn't on PATH. Install it or open a new terminal." -ForegroundColor Red
    exit 1
}

function Get-Status {
    if (-not (Test-Path $state)) { return "NEW" }
    $m = Select-String -Path $state -Pattern '^STATUS:\s*([A-Z_]+)' | Select-Object -First 1
    if ($m) { return $m.Matches[0].Groups[1].Value } else { return "UNKNOWN" }
}
function Get-StateHash {
    if (Test-Path $state) { return (Get-FileHash $state -Algorithm SHA1).Hash } else { return "" }
}
function Notify([string]$title, [string]$msg) {
    [console]::beep(880, 300); [console]::beep(660, 300)
    try {
        Add-Type -AssemblyName PresentationFramework
        [System.Windows.MessageBox]::Show($msg, $title) | Out-Null
    } catch { Write-Host "$title - $msg" }
}

$stalls = 0; $failures = 0
for ($i = 1; $i -le $MaxRuns; $i++) {
    $status = Get-Status
    if ($status -eq "NEEDS_USER") {
        Notify "Quarantine runner: needs you" "Open Prompts\STATE.md and read 'Open question'. Answer under 'User input' (or run 'claude' and type 'continue'), then start this script again."
        exit 0
    }
    if ($status -eq "DONE") { Notify "Quarantine runner" "All steps done. See Prompts\STATE.md."; exit 0 }

    $before = Get-StateHash
    $stamp  = Get-Date -Format "yyyy-MM-dd_HHmmss"
    $log    = Join-Path $logDir "run_$stamp.log"
    Write-Host "`n=== Run $i  ($stamp)  status=$status ===" -ForegroundColor Cyan

    $cliArgs = @("-p", "Read Prompts/RUNNER.md and follow it. Mode: headless.", "--permission-mode", $Mode)
    if ($BudgetPerRun -gt 0) { $cliArgs += @("--max-budget-usd", "$BudgetPerRun") }

    & claude @cliArgs 2>&1 | Tee-Object -FilePath $log
    $exit = $LASTEXITCODE

    if ($exit -ne 0) {
        $failures++
        Write-Host "claude exited with code $exit (failure $failures/3). Log: $log" -ForegroundColor Yellow
        if ($failures -ge 3) { Notify "Quarantine runner: stopped" "Claude Code failed 3 runs in a row. Check $log"; exit 1 }
        Start-Sleep -Seconds 30
        continue
    }
    $failures = 0

    if ((Get-StateHash) -eq $before) {
        $stalls++
        Write-Host "STATE.md unchanged after this run (stall $stalls/$MaxStalls)." -ForegroundColor Yellow
        if ($stalls -ge $MaxStalls) {
            Notify "Quarantine runner: stalled" "No progress in $MaxStalls runs. Likely a permission prompt it can't answer headless, or a usage limit. Check the latest log in Prompts\logs."
            exit 1
        }
        Start-Sleep -Seconds 60
    } else { $stalls = 0 }
}
Notify "Quarantine runner" "Hit MaxRuns ($MaxRuns). Re-run the script to keep going."
