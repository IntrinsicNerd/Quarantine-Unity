# Step 01 — Bootstrap, tooling, and research

Read `CLAUDE.md` first. This step writes no parsers. It sets up the repo, gathers every existing piece of knowledge about Quarantine's formats, and produces one consolidated spec that later steps build on.

## Tasks

### 1. Repo skeleton
- `git init` (if not already), create the layout from `CLAUDE.md`, add a `.gitignore` that covers: `reference/`, `tools/*/` (but not the fetch scripts), `extracted/`, `UnityProject/Library/`, `Temp/`, `Logs/`, `obj/`, `bin/`, `UnityProject/Assets/_Imported/`, and every original game file extension (`*.MAP *.BLK *.BSP *.SPR *.IMG *.VOC *.FLI *.ENC *.OBJ *.EXE *.DAT`). Double-check that the extension rules don't catch our own source files (e.g. no `.obj` collision with build output; that one's fine to ignore anyway).
- Create a .NET solution `Quarantine.sln` with the four projects from the layout (empty for now). `Quarantine.Formats` targets `netstandard2.1`; Explorer and Cli target `net8.0-windows` / `net8.0`.

### 2. Install tooling (do it yourself, note each in `docs/SETUP.md`)
- .NET 8 SDK (check `dotnet --list-sdks` first; install via `winget install Microsoft.DotNet.SDK.8` if missing).
- ffmpeg (`winget install Gyan.FFmpeg`). Used to convert FLIC animations and to sanity-check audio.
- DOSBox Staging (`winget install DOSBoxStaging.DOSBoxStaging` or the portable zip into `tools/`). Used to run the original game for reference screenshots. Write `tools/run_original.bat` that launches the game from `%QUARANTINE_DOS_DIR%` with a sensible config (cycles high enough to be playable, CD mounted if the data is a CD image/folder).
- Write `tools/fetch_tools.ps1` that does all of the above idempotently, so the setup can be reproduced on another machine.

### 3. Clone reference material into `reference/`
- `https://github.com/mattseabrook/Quarantine`: the most complete public research. Read **everything** in it, especially `docs/` and the README's format tables (MAP/BLK/BSP/SPR/OBJ, district grid sizes, engine architecture notes, traffic/pedestrian notes).
- `https://github.com/colinbourassa/quarantine-decode`: SPR decoder. Note its license.
- Also read, and summarize the relevant parts of:
  - https://moddingwiki.shikadi.net/wiki/Quarantine (IMG = GIF with `IMAGEX` signature; SPR = raw VGA image package; FLI = standard FLIC; `FARE?.ENC` = XOR 0x55 text; MAP = UINT16LE width, height, then w×h UINT16LE tiles; each level = .BLK + .BSP + .MAP)
  - https://colinbourassa.github.io/software/quarantine
- Search the web for anything newer: other Quarantine/Quarantine II reverse-engineering, a ScummVM-style or other reimplementation, forum threads. Quarantine II: Road Warrior uses the same engine, so its research counts. Record every source with a URL.

### 4. Build the canonical game data folder
The user has three sources in `C:\Games\Quarantine_src\` (ask for the path if it's elsewhere): `dos\` (a ~6 MB DOS version), `iso\` (a ~415 MB CD image), and `patch\` (a ~147 KB patch for the CD version). **Never modify anything in `Quarantine_src`.** Work on copies.

1. **Extract the ISO** to `C:\Games\Quarantine_work\cd\` using 7-Zip (`winget install 7zip.7zip`). Check whether the image is mixed-mode with Red Book audio tracks. A bare `.iso` holds only the data track, so the in-game CD music is likely missing unless a `.cue/.bin` set exists. Report which it is (this matters for step 10).
2. **Figure out the install layout.** CD-era DOS games usually copy a small set of files to the hard drive and stream the rest from the CD. Read the installer/batch files on the CD (`INSTALL.*`, `*.BAT`, any `.CFG`/`.INI`) to see which files get installed and which are read from the CD at runtime. If needed, run the installer in DOSBox Staging into `C:\Games\Quarantine_work\install\` with the extracted CD mounted as D:.
3. **Identify the 6 MB DOS version.** It's probably either a floppy release, a demo, or an abandonware "rip" of the CD version with the FMV/voice/music stripped out. Work out which by comparing file lists and hashes against the CD, and look for version strings in the EXE (`strings`-style scan for "version", "v1.", dates).
4. **Inspect the patch.** Find out what it changes: replacement files, a binary-diff patcher EXE, or a new executable. Read any readme in it. Apply it to the **installed CD copy** (in DOSBox if it's a DOS patcher). Record before/after hashes of every changed file.
5. **Pick the canonical set** = patched CD install + whatever runtime files it reads from the CD, merged into `C:\Games\Quarantine\` in the layout the game expects (so `tools/run_original.bat` can run it with the CD folder mounted). Keep the 6 MB version separately at `C:\Games\Quarantine_dosrip\` for comparison.
6. Set the environment variable: `setx QUARANTINE_DOS_DIR "C:\Games\Quarantine"` (and tell the user to restart terminals). Add `QUARANTINE_CD_DIR` pointing to the extracted CD if the game needs it mounted.
7. Write `docs/DATA_SOURCES.md` with what each of the three sources is, version strings, which files the patch changed and why (if known), what the 6 MB version lacks or differs in, and the final canonical layout. **Flag any game-data file (MAP/BLK/BSP/SPR) that differs between versions.** Those differences could matter for the format work.

### 5. Inventory the canonical data
Write a small C# console script (in `src/Quarantine.Cli`, as an `inventory` command) that walks `%QUARANTINE_DOS_DIR%` (and optionally a second dir to diff against) and writes `docs/DATA_INVENTORY.md`: every file, size, SHA-1, grouped by extension, with counts. Compare against the counts in the Seabrook docs (e.g. 366 SPR files, 6 each of MAP/BLK/BSP). If the counts differ, the references may describe a different version. Flag that prominently.

### 6. Write `docs/FORMATS.md`
One section per format: what it is, the byte layout as far as it's known, which source said so, confidence (Verified-by-us / Documented-by-others / Guess), and open questions. Include the palette (where it lives, 6-bit or 8-bit VGA values), the coordinate system, and how MAP tile words index into BLK records (Seabrook: low 7 bits select the BLK ID, 1-based, so ID 36 → zero-based record 35). Figure out what the high bits mean, or list it as an open question.
For each format, do a quick hex sanity check against one real file to confirm the documented header actually matches. Don't write full parsers yet.

### 7. `docs/ARCHITECTURE.md`
Short: the pipeline (original files → Formats library → Explorer/CLI for inspection → Unity importer → scenes), and the plan for steps 02–10.

## Acceptance
- `dotnet build` succeeds on the empty solution.
- `tools/run_original.bat` launches the **patched CD** version of the game from the canonical folder.
- `docs/DATA_SOURCES.md` explains all three sources and the canonical choice.
- `docs/FORMATS.md` covers every file type found in the inventory, with confidence levels, and every claim has a source or "verified by hex check".
- `git status` shows no game data. Commit: `Step 01: bootstrap, tooling, format research`.

Stop and ask the user if the data inventory looks like a different game version than the references describe, or if the patch can't be applied cleanly.
