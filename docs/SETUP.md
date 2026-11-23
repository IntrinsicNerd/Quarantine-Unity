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
- Canonical patched install: `C:\Games\Quarantine` (see `docs/DATA_SOURCES.md`).
- Environment variable `QUARANTINE_DOS_DIR` must point at the canonical folder. Restart terminals and Visual Studio after setting it.
