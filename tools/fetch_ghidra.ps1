# Installs Ghidra + the LE/LX loader + the GhidraMCP plugin and bridge into tools\ghidra (gitignored).
# Safe to re-run: every step is skipped when already done.
# Usage: powershell -ExecutionPolicy Bypass -File tools\fetch_ghidra.ps1
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest is 10x slower with the progress bar

# Versions are pinned together: Ghidra only loads extensions built for its exact version.
$GhidraVer   = '12.1.4'
$GhidraUrl   = 'https://github.com/NationalSecurityAgency/ghidra/releases/download/Ghidra_12.1.4_build/ghidra_12.1.4_PUBLIC_20260921.zip'
$McpUrl      = 'https://github.com/LaurieWired/GhidraMCP/releases/download/2.0/GhidraMCP-release-2-0.zip'   # Apache-2.0
$LxSrcUrl    = 'https://github.com/yetmorecode/ghidra-lx-loader/archive/refs/tags/v12.0.1.zip'                # Apache-2.0

# Install next to the main checkout, so git worktrees share one copy.
$repo  = Split-Path (git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir)
$root  = Join-Path $repo 'tools\ghidra'
$dl    = Join-Path $root 'downloads'
$home_ = Join-Path $root "ghidra_${GhidraVer}_PUBLIC"
$ext   = Join-Path $home_ 'Ghidra\Extensions'
New-Item -ItemType Directory -Force $dl | Out-Null

function Get-File($url) {
    $f = Join-Path $dl (Split-Path $url -Leaf)
    if (-not (Test-Path $f)) { Write-Host "Downloading $url"; Invoke-WebRequest $url -OutFile "$f.part"; Move-Item "$f.part" $f }
    $f
}

# 1. JDK 21+
$javaOk = $false
if (Get-Command java -ErrorAction SilentlyContinue) {
    $v = (cmd /c "java -version 2>&1") -join ' '
    if ($v -match 'version "(\d+)') { $javaOk = [int]$Matches[1] -ge 21 }
}
if (-not $javaOk) {
    Write-Host 'Installing JDK 21 (Temurin) ...'
    winget install --id EclipseAdoptium.Temurin.21.JDK -e --silent --accept-package-agreements --accept-source-agreements
} else { Write-Host 'JDK 21+ present' }

# 2. Ghidra
if (-not (Test-Path (Join-Path $home_ 'ghidraRun.bat'))) {
    Expand-Archive (Get-File $GhidraUrl) -DestinationPath $root -Force
}
Write-Host "Ghidra: $home_"

# 3. GhidraMCP plugin (release zip holds the extension zip + the Python bridge wheel)
$mcpDir = Join-Path $dl 'GhidraMCP'
if (-not (Test-Path $mcpDir)) { Expand-Archive (Get-File $McpUrl) -DestinationPath $mcpDir -Force }
# Ghidra also loads extensions from the per-user settings folder; a second copy there makes it refuse to start.
$userExt = Join-Path $env:APPDATA "ghidra\ghidra_${GhidraVer}_PUBLIC\Extensions\GhidraMCP"
if ((Test-Path $userExt) -and (Test-Path (Join-Path $ext 'GhidraMCP'))) { Remove-Item -Recurse -Force (Join-Path $ext 'GhidraMCP') }
if (-not (Test-Path $userExt) -and -not (Test-Path (Join-Path $ext 'GhidraMCP'))) {
    $z = Get-ChildItem $mcpDir -Recurse -Filter "ghidra_${GhidraVer}_*GhidraMCP.zip" | Select-Object -First 1
    if (-not $z) { throw "GhidraMCP release has no build for Ghidra $GhidraVer" }
    Expand-Archive $z.FullName -DestinationPath $ext -Force
}

# 4. MCP bridge in its own venv (uvx fails here: pywin32 install trips over a locked cache folder)
$venv = Join-Path $root 'mcp-venv'
$bridge = Join-Path $venv 'Scripts\ghidra-mcp.exe'
if (-not (Test-Path $bridge)) {
    $py = (Get-Command py -ErrorAction SilentlyContinue)
    if ($py) { py -3 -m venv $venv } else { python -m venv $venv }
    $whl = Get-ChildItem $mcpDir -Recurse -Filter 'ghidra_mcp-*.whl' | Select-Object -First 1
    & (Join-Path $venv 'Scripts\python.exe') -m pip install --disable-pip-version-check -q $whl.FullName
}
Write-Host "MCP bridge: $bridge"

# 5. LE/LX loader. Upstream's newest build targets Ghidra 12.0.1, so build it from source for this version
#    with the Gradle that Ghidra ships (support\gradle).
if (-not (Test-Path (Join-Path $ext "ghidra-lx-loader*"))) {
    $src = Join-Path $dl 'lx-src'
    if (-not (Test-Path $src)) { Expand-Archive (Get-File $LxSrcUrl) -DestinationPath $src -Force }
    $proj = (Get-ChildItem $src -Directory | Select-Object -First 1).FullName
    $gradle = Join-Path $home_ 'support\gradle\gradlew.bat'
    Push-Location $proj
    try { & $gradle "-PGHIDRA_INSTALL_DIR=$home_" buildExtension; if ($LASTEXITCODE) { throw 'LX loader build failed' } }
    finally { Pop-Location }
    $z = Get-ChildItem (Join-Path $proj 'dist') -Filter '*.zip' | Select-Object -First 1
    Expand-Archive $z.FullName -DestinationPath $ext -Force
}

Write-Host "Done. Extensions in ${ext}:"; Get-ChildItem $ext -Directory | ForEach-Object { "  $($_.Name)" }
