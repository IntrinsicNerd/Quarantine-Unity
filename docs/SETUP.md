# Setup

Run `tools\fetch_tools.ps1` once per machine. It installs everything below through winget and skips anything already present.

| Tool | Why | Install | Location on this machine |
|------|-----|---------|--------------------------|
| .NET SDK (8 or newer) | builds the solution | `winget install Microsoft.DotNet.SDK.8` | SDK 10.0.401 used; it builds the `net8.0` targets, and the 8.0 runtimes are installed |
| ffmpeg | FLIC → video, audio checks | `winget install Gyan.FFmpeg` | `C:\Program Files\ffmpeg-7.1-full_build\bin\ffmpeg.exe` (was already on PATH) |
| 7-Zip | opening the CD image | `winget install 7zip.7zip` | `C:\Program Files\7-Zip\7z.exe` |
| DOSBox Staging | running the original game | `winget install DOSBoxStaging.DOSBoxStaging` | `%LOCALAPPDATA%\Programs\DOSBox Staging\dosbox.exe` |

## Game data
- Originals (never modified): `C:\Games\Quarantine_src\{dos,iso,patch}`
- Canonical patched install: `C:\Games\Quarantine\Q` (see `docs/DATA_SOURCES.md`).
- Environment variables (set with `setx`; restart terminals and Visual Studio afterwards):
  - `QUARANTINE_DOS_DIR=C:\Games\Quarantine\Q`
  - `QUARANTINE_CD_DIR=C:\Games\Quarantine_work\cdimage` (cue sheet, used by `tools\run_original.bat` for the CD and its music)
- To rebuild from scratch on a new machine: extract the CD, make the cue/bin set, run `tools\install_original.bat` (complete install to `C:\Q`), copy the patch files over, then copy `install\Q` to `C:\Games\Quarantine\Q`.
