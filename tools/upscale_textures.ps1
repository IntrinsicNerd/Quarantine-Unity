# Builds the optional upscaled wall and floor textures (S10-T06) from YOUR copy of the game. Nothing it writes goes into the repo.
#   1. Downloads Real-ESRGAN ncnn-vulkan (xinntao/Real-ESRGAN, BSD-3-Clause; portable, runs on the GPU through Vulkan, no Python)
#      into tools\realesrgan\ (gitignored). About 45 MB, once.
#   2. Exports every district's 64x64 surfaces as 3x3 tiled PNGs (Quarantine.Cli export-surfaces) into extracted\upscale_src\.
#   3. Upscales them 4x into %USERPROFILE%\AppData\LocalLow\Quarantine Port\Quarantine\Upscaled\<district>\, where the game
#      (Settings > Graphics > "Upscaled walls and floors") reads them. The game keeps the centre tile of each, so tiling walls join up.
# Usage: powershell -ExecutionPolicy Bypass -File tools\upscale_textures.ps1 [-Model realesrgan-x4plus-anime] [-Force]
#   -Model: realesrgan-x4plus-anime (default, flat-coloured art), realesrgan-x4plus (photographic), realesr-animevideov3
#   -Force: upscale again even where the output exists.
param([string]$Model = 'realesrgan-x4plus-anime', [switch]$Force)
$ErrorActionPreference = 'Stop'

$repo = Split-Path (git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir)
$here = Split-Path $PSScriptRoot   # this checkout (a worktree has its own src; the tool downloads stay in the main one)
$game = $env:QUARANTINE_DOS_DIR
if (-not $game) { $game = 'C:\Games\Quarantine\Q' }
if (-not (Test-Path (Join-Path $game 'SKIPIT.EXE'))) { throw "SKIPIT.EXE not found in '$game'. Set QUARANTINE_DOS_DIR to the game folder." }

# 1. The upscaler
$tool = Join-Path $repo 'tools\realesrgan'
$exe = Get-ChildItem $tool -Recurse -Filter 'realesrgan-ncnn-vulkan.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $exe) {
    $url = 'https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesrgan-ncnn-vulkan-20220424-windows.zip'
    $zip = Join-Path $repo 'tools\downloads\realesrgan-ncnn-vulkan-20220424-windows.zip'
    New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
    Write-Host "Downloading Real-ESRGAN ncnn-vulkan from $url ..."
    Invoke-WebRequest $url -OutFile $zip -UseBasicParsing
    Write-Host ("SHA256 " + (Get-FileHash $zip -Algorithm SHA256).Hash)
    New-Item -ItemType Directory -Force $tool | Out-Null
    Expand-Archive $zip -DestinationPath $tool -Force
    $exe = Get-ChildItem $tool -Recurse -Filter 'realesrgan-ncnn-vulkan.exe' | Select-Object -First 1
    if (-not $exe) { throw "realesrgan-ncnn-vulkan.exe not found in $zip" }
}
if (-not (Test-Path (Join-Path $exe.DirectoryName "models\$Model.param"))) { throw "Model '$Model' not in $($exe.DirectoryName)\models" }

# 2. The surfaces
$src = Join-Path $repo 'extracted\upscale_src'
Write-Host "Exporting surfaces from $game ..."
dotnet run --project (Join-Path $here 'src\Quarantine.Cli') -c Release -- export-surfaces --out $src --data $game
if ($LASTEXITCODE) { throw 'export-surfaces failed' }

# 3. Upscale per district
$out = Join-Path $env:USERPROFILE 'AppData\LocalLow\Quarantine Port\Quarantine\Upscaled'
foreach ($d in Get-ChildItem $src -Directory) {
    $dst = Join-Path $out $d.Name
    $have = if (Test-Path $dst) { (Get-ChildItem $dst -Filter *.png).Count } else { 0 }
    $need = (Get-ChildItem $d.FullName -Filter *.png).Count
    if (-not $Force -and $have -ge $need) { Write-Host "$($d.Name): $have upscaled already (use -Force to redo)"; continue }
    New-Item -ItemType Directory -Force $dst | Out-Null
    Write-Host "$($d.Name): upscaling $need surfaces 4x with $Model ..."
    & $exe.FullName -i $d.FullName -o $dst -n $Model -s 4 -f png
    if ($LASTEXITCODE) { throw "Real-ESRGAN failed on $($d.Name) (exit $LASTEXITCODE). It needs a GPU with Vulkan." }
}
Set-Content (Join-Path $out 'model.txt') $Model
Write-Host "Done: $out. In the game: Settings > Graphics > 'Upscaled walls and floors', then load a district."
