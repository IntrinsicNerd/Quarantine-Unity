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

## Upscaled textures (optional, S10-T06)
- `tools\upscale_textures.ps1` does three things:
  - downloads **Real-ESRGAN ncnn-vulkan** (xinntao/Real-ESRGAN v0.2.5.0, BSD-3-Clause, about 45 MB) into `tools\realesrgan\` (gitignored);
  - exports the walls and floors from your game data (`Quarantine.Cli export-surfaces`, into `extracted\upscale_src\`);
  - upscales them 4× into `%USERPROFILE%\AppData\LocalLow\Quarantine Port\Quarantine\Upscaled\`.
- It needs a GPU with Vulkan.
- `-Model realesrgan-x4plus-anime` is the default (flat-coloured art); `realesrgan-x4plus` and `realesr-animevideov3` are the other choices. `-Force` redoes it.
- In the game: Settings ▸ Graphics ▸ "Upscaled walls and floors", then load a district. Sprites (cars, people, objects) stay original.

## Ghidra (reverse engineering SKIPIT.EXE, step 11)
Everything lives in the main checkout's `tools\` (gitignored), so git worktrees share one copy.
- `tools\fetch_ghidra.ps1` installs, skipping what's there: JDK 21 (Temurin via winget, only if no JDK 21+), **Ghidra 12.1.4** into `tools\ghidra\`, the **LE/LX loader** (yetmorecode/ghidra-lx-loader, Apache-2.0, built from source for 12.1.4 with Ghidra's own Gradle wrapper; upstream only ships a 12.0.1 build), the **GhidraMCP 2.0** plugin (LaurieWired, Apache-2.0) and its Python bridge in a venv at `tools\ghidra\mcp-venv\`.
  - Versions are pinned together: Ghidra loads an extension only if it was built for its exact version.
  - If GhidraMCP is already in `%APPDATA%\ghidra\ghidra_12.1.4_PUBLIC\Extensions` (true on this machine), the script doesn't install a second copy: two copies stop Ghidra from starting ("Multiple modules collided").
- `tools\ghidra_project.ps1` imports `SKIPIT.EXE` from `QUARANTINE_DOS_DIR` into `tools\ghidra_projects\Quarantine`, runs auto-analysis (about 30 s) and `tools\ghidra_scripts\ApplyQuarantineLabels.java` (Seabrook's function names + our DS tables + spawn-marker callbacks). Re-run any time to re-apply labels; `-Reimport` starts over. Close the Ghidra GUI first (project lock).
- `tools\run_ghidra.ps1` opens the Ghidra GUI on the project. Double-click `SKIPIT.EXE` to open the CodeBrowser.
- Address map (LX loader): code object `0x10000–0x613DD`, 16-bit object `0x70000`, data object `0x80000–0xAC747`. A doc's `DS:xxxx` is `0x80000 + xxxx`; Seabrook's addresses are used as-is.
- Compiler spec: Ghidra has no Watcom spec, so the loader picks `borlandcpp`. Watcom's register convention (eax, edx, ebx, ecx) isn't modelled, so decompiled parameter lists can be wrong.

### Ghidra MCP (lets Claude query Ghidra)
The `ghidra` MCP server in `~/.claude.json` (user scope) runs `uvx --from git+https://github.com/LaurieWired/GhidraMCP ghidra-mcp --ghidra-server http://127.0.0.1:8080/`. Two things stop it:
1. `uvx` fails on this machine before the bridge starts: installing `pywin32` hits "The process cannot access the file because it is being used by another process" in uv's cache (another running Python holds pywin32 files there). Claude reports that as `CONNECTION_CLOSED`. Fix: point the server at the venv bridge `fetch_ghidra.ps1` installs (step 3 below).
2. The bridge only talks to the GhidraMCP plugin, which runs inside an open CodeBrowser window on port 8080. The plugin is installed but not enabled in the CodeBrowser tool (steps 1–2 below).

One-time steps for you:
1. Run `tools\run_ghidra.ps1`, then double-click `SKIPIT.EXE` in the project window. If Ghidra asks "New extension plugins detected. Configure?", click **Yes** and tick **GhidraMCPPlugin**.
2. Otherwise, in the CodeBrowser: **File ▸ Configure**, click **Configure** under **Developer**, tick **GhidraMCPPlugin**, OK. Then **File ▸ Save Tool**. This applies to every project in this Ghidra version.
3. Point the MCP server at the venv bridge. In a terminal (removes and re-adds the user-scope entry):
   ```
   claude mcp remove ghidra -s user
   claude mcp add -s user ghidra -- "C:\Users\Nick\Documents\GitHub\Quarantine Unity\tools\ghidra\mcp-venv\Scripts\ghidra-mcp.exe" --ghidra-server http://127.0.0.1:8080/
   ```
4. Restart the Claude session. Ghidra must be open on a program whenever Claude should use the `ghidra` tools.
