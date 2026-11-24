# Builds reference/quarantine-decode/spr2ppm.c (GPL-3.0; we only RUN it, no code is copied) into tools/golden/
# and prints a SHA-256 of the RGB it produces for one SPR, for the golden test in ImageTests.cs.
# Usage: powershell -ExecutionPolicy Bypass -File tools/make_golden.ps1 [-Spr WALL1.SPR] [-PaletteImg FLOOR.IMG]
# Hash = SHA-256 over every frame's RGB bytes (r,g,b per pixel) concatenated in frame order.
param([string]$Spr = "WALL1.SPR", [string]$PaletteImg = "FLOOR.IMG")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$data = $env:QUARANTINE_DOS_DIR
if (-not $data -or -not (Test-Path (Join-Path $data $Spr))) { throw "Set QUARANTINE_DOS_DIR to the game folder containing $Spr." }

$gcc = @("C:\msys64\ucrt64\bin\gcc.exe", "C:\msys64\mingw64\bin\gcc.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $gcc) { $gcc = (Get-Command gcc -ErrorAction SilentlyContinue).Source }
if (-not $gcc) { throw "gcc not found (install MSYS2 ucrt64 gcc)." }
$env:PATH = (Split-Path $gcc) + ";" + $env:PATH  # gcc needs its own DLLs

$out = Join-Path $root "tools\golden"
$work = Join-Path $out "work"
New-Item -ItemType Directory -Force $work | Out-Null
$exe = Join-Path $out "spr2ppm.exe"
# The tool calls open(O_RDONLY) without O_BINARY, which on Windows translates CR/LF and stops at 0x1A.
# Force binary mode with a forced-include header instead of editing the reference source.
$fix = Join-Path $out "binary_open.h"
Set-Content -Encoding ascii $fix "#include <fcntl.h>`n#undef O_RDONLY`n#define O_RDONLY (_O_RDONLY | _O_BINARY)`n"
& $gcc -O2 -std=c99 -include $fix -o $exe (Join-Path $root "reference\quarantine-decode\spr2ppm.c")
if ($LASTEXITCODE -ne 0) { throw "gcc failed" }

# The tool writes <input>_NNN.ppm next to its input, so run it on a copy inside the gitignored work dir.
Get-ChildItem $work | Remove-Item -Force
Copy-Item (Join-Path $data $Spr) $work
Copy-Item (Join-Path $data $PaletteImg) $work
Push-Location $work
try { & $exe $PaletteImg $Spr | Out-Host; if ($LASTEXITCODE -ne 0) { throw "spr2ppm failed ($LASTEXITCODE)" } } finally { Pop-Location }

$sha = [System.Security.Cryptography.SHA256]::Create()
$ms = New-Object System.IO.MemoryStream
$ppms = Get-ChildItem $work -Filter "$Spr`_*.ppm" | Sort-Object Name
foreach ($p in $ppms) {
    # P3 text: "P3", w h, 255, then decimal triples.
    $tok = (Get-Content $p.FullName -Raw) -split '\s+' | Where-Object { $_ }
    if ($tok[0] -ne "P3") { throw "$($p.Name): not P3" }
    $n = [int]$tok[1] * [int]$tok[2] * 3
    if ($tok.Count -ne 4 + $n) { throw "$($p.Name): expected $n samples, got $($tok.Count - 4)" }
    for ($i = 4; $i -lt $tok.Count; $i++) { $ms.WriteByte([byte][int]$tok[$i]) }
}
# Delete the decoded images (copyrighted); only the hash is kept.
Get-ChildItem $work | Remove-Item -Force
$hash = -join ($sha.ComputeHash($ms.ToArray()) | ForEach-Object { $_.ToString("x2") })
"frames=$($ppms.Count) rgbBytes=$($ms.Length)"
"SHA256=$hash"
