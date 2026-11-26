# Setup

Run `tools\fetch_tools.ps1` once per machine. It installs everything below through winget and skips anything already present.

| Tool | Why | Install | Location on this machine |
|------|-----|---------|--------------------------|
| .NET SDK (8 or newer) | builds the solution | `winget install Microsoft.DotNet.SDK.8` | SDK 10.0.401 used; it builds the `net8.0` targets, and the 8.0 runtimes are installed |
| ffmpeg | FLIC → video, audio checks | `winget install Gyan.FFmpeg` | `C:\Program Files\ffmpeg-7.1-full_build\bin\ffmpeg.exe` (was already on PATH) |
| 7-Zip | opening the CD image | `winget install 7zip.7zip` | `C:\Program Files\7-Zip\7z.exe` |
| DOSBox Staging | running the original game | `winget install DOSBoxStaging.DOSBoxStaging` | `%LOCALAPPDATA%\Programs\DOSBox Staging\dosbox.exe` |

## Unity
- Editor **6000.6.10f1** via Unity Hub (moved up from 6000.0.45f1 on 2026-11-25, when the Hub stopped listing it). You sign in to the Hub once for the licence; batch mode then works.
- If the Hub's editor install fails with "needs admin" even after you enter the password: Hub → Settings → Installs → Installs location → a folder you own, and untick the Visual Studio module. On this machine the editor is `C:\Unity\6000.6.10f1\Editor\Unity.exe` (`tools\build.ps1` looks there and in the Hub's default folder).
- Open `UnityProject/` in the Hub. The project uses URP 17.6.0 and Input System 1.20.1.
- `Quarantine.Formats.dll` gets into `UnityProject/Assets/Quarantine/Plugins/` automatically after every `dotnet build` of Formats, or by running `tools\sync_formats_to_unity.ps1` (Release). The DLL is gitignored; its `.meta` is tracked.
- Data path inside Unity: **Quarantine ▸ Settings…** (stored in EditorPrefs and never committed; defaults to `QUARANTINE_DOS_DIR`). **Validate data** runs the same checks as `Quarantine.Cli validate`.
- Smoke test: **Quarantine ▸ Debug ▸ Load Palette + One Sprite**.
- Play like a build: **Quarantine ▸ Build ▸ Play Boot Scene** (data-folder screen, runtime district build). Build: `tools\build.ps1` (close the editor first). Player benchmark: `Builds\Win64\Quarantine.exe -benchmark 30 -district KCITY -benchOut bench.txt`.
- Play an editor-imported scene: open `District_KCITY` and press Play.
  - Driving: arrows/WASD, Z to hop.
  - Toggles: F1 fly mode, F2 cab ↔ fly, H HUD, F3 debug HUD, Esc settings.
  - Tune the cab live in `Assets/Quarantine/Settings/HovercabTuning.asset`.
- Import the city: **Quarantine ▸ Import ▸ All Districts** (about 80 s). Then open a scene from `Assets/_Imported/Scenes/District_<STEM>.unity`, e.g. `District_KCITY` (Downtown Core, where a new game starts). These files are generated and gitignored, so re-import on a new machine. Import options are in `Assets/Quarantine/Settings/QuarantineImportSettings.asset`.
- Batch mode: `Unity.exe -batchmode -quit -projectPath UnityProject -executeMethod Quarantine.Editor.DataValidator.RunBatch` (or `SmokeTest.RunBatch -smokeOut file.png`). Pass `-dataPath <dir>` if the env var isn't visible.
- Not installed: the `com.unity.ide.visualstudio` package. Add it in Package Manager if Unity doesn't open scripts in Visual Studio 2022.

## Game data
- Originals (never modified): `C:\Games\Quarantine_src\{dos,iso,patch}`
- Canonical patched install: `C:\Games\Quarantine\Q` (see `docs/DATA_SOURCES.md`).
- Environment variables (set with `setx`; restart terminals and Visual Studio afterwards):
  - `QUARANTINE_DOS_DIR=C:\Games\Quarantine\Q`
  - `QUARANTINE_CD_DIR=C:\Games\Quarantine_work\cdimage` (cue sheet, used by `tools\run_original.bat` for the CD and its music)
- To rebuild from scratch on a new machine: extract the CD, make the cue/bin set, run `tools\install_original.bat` (complete install to `C:\Q`), copy the patch files over, then copy `install\Q` to `C:\Games\Quarantine\Q`.
