# Progress

## Step 05: Unity project + Formats DLL integration — DONE (2026-11-23)
**Done**
- `UnityProject/` on Unity 6000.0.45f1 with URP 17.0.4: folders `Assets/Quarantine/{Runtime,Editor,Plugins,Scenes,Settings}`, asmdefs `Quarantine.Runtime` and `Quarantine.Editor` (editor-only), and `Assets/_Imported/` (gitignored).
- DLL sync: a post-build target in the Formats csproj, plus `tools/sync_formats_to_unity.ps1`.
- `GameData.Parse` / `IsDataFormat` moved into Formats, so Unity validates with the same code as the CLI.
- `QuarantinePaths`: in the editor the path comes from EditorPrefs, in builds from `quarantine_data_path.txt` next to the exe, falling back to the env var. `QuarantineSettings` asset (holds no path). Settings window with Validate data. Smoke test menu and `SmokeTest.RunBatch`.

**Verified**
- Batch-mode open: 0 compile errors.
- Validate from inside Unity: 550 files, 0 failures. That's the same result as the CLI.
- Smoke test: WALL1 frame 0 comes out as a 64×64 RGBA32 point-filtered texture with the correct colours (the same image as the Explorer shows).
- Git tracks only scripts, settings and `.meta` files: no Library, `_Imported`, DLL or game data.

**Not verified**
- Nobody has opened the project in the interactive editor yet (the smoke-test scene is only checked in batch mode).
- No VS 2022 IDE package is installed.
- Every Formats build, Debug included, overwrites the plugin DLL.

## Step 04: world rendering validated in Explorer — DONE (2026-11-23, **user confirmed 2 viewpoints match**)
**Done**
- `Quarantine.Formats/DistrictLayout.cs` + `DistrictMesh.cs`: the shared tile→world math Unity will reuse. Ported from Seabrook's `district-mesh.js` (MIT).
  - Engine axes: X = east, Y = south, Z = down. Unity = (x, −z, −y), so east/north/up are kept and nothing is mirrored.
  - Heading: 5,760 units per turn; heading 90° = east.
  - One cell = 512 units. Floor Z = 20 + 4·h. The eye is 20 units above the floor. Horizontal FOV is 64°.
- Explorer:
  - **Top-down map pane:** block IDs, variant/marker overlays, grid, textured view, hover readout, click to select.
  - **OpenTK 3D view:** block, neighbourhood or whole district; free-fly; wireframe, normals, labels, placements, contact-class colours; Spawn view.
  - **Headless renders:** `--render` and `--render-spawn`.
- Reference shots from the original game: `docs/screenshots/reference/` (gitignored), with notes.

**Verified**
- **Spawn pose:** KCITY (135,19), heading east. Our render matches the game's shot: structure position and size, pillars, STOP sign, lamp posts. The user confirmed.
- **About 700 units east, under the structure:** it matches, including the street pickups in the same places. The user confirmed.
- **All 6 districts render** with no gaps or flipped walls, and no vertex leaves its cell. 92.8% of floor edges continue into the neighbouring cell. 592 tests pass in total.

**Mismatches and differences** (all expected, none geometric)
- The game darkens with distance (16 depth-shade remaps; RESEARCH §3); we don't yet.
- The game shows a sky panorama (`*SKY.IMG`, upper 320×100); ours is a flat colour.
- Roofs are open: Seabrook's roof infill wasn't ported. Unity needs a roof fill.
- The top deck sits about 2–3 game pixels higher than in the game. That's within the screenshot's precision.

**Open**
- SCITY has only 387 floors against 3,910 walls. Is that the real data, or are floors dropped while building the mesh? Not investigated.
- 20 unresolved wall faces in JCITY, and 922 CITY placements past `OBJECTS.SPR`. Both show as magenta.
- The BSP filter hides 0 faces. Z-fighting wasn't seen in the renders we checked; Unity may still need a small depth bias for coplanar decals.
- Contact classes seen: 0, 1, 4, 5, 6, 8 and 9 (trees). Classes 4 and 5 (slide) are the most common. They'll become colliders later.

## Step 03: asset explorer GUI + CLI exporter — DONE (2026-11-23)
**Done**
- `src/Quarantine.Explorer` (WinForms):
  - **Left:** file tree with search, plus virtual Palettes/Textures nodes per district.
  - **Center previews:**
    - SPR: zoom, frame strip and stepper, play with fps, checkerboard, hover readout, a **Linear/Planar toggle** and a palette picker.
    - IMG/ZZZ, Palette (16×16 grid), Textures (per-district `bank:image` grid plus floor tiles).
    - VOC (waveform and play), ENC text, FLI (export to MP4 and open). MAP/BLK/BSP have a placeholder until step 04.
  - **Right:** property grid (shows fields and `Unknown…` values) and a hex view that highlights the selected frame's bytes.
  - **Bottom:** log pane.
  - **Menus:** Export (selected / by type / everything / copy JSON / open folder), and Tools (inventory report, validate, NRG → cue/bin).
  - On first run without the env var, a folder picker; the choice is saved in `%APPDATA%\QuarantineExplorer\settings.json`.
  - `--selftest <dir>` renders 9 panes to PNGs.
- `src/Quarantine.Export` (new, net8.0): the PNG writer (no dependencies), WAV, lossless JSON, the palette rule, and the exporter (FLI → MP4 via ffmpeg). It's shared by the Explorer and the CLI.
- CLI commands: `export --type …`, `dump-json`, `validate`.

**Verified**
- `validate`: 550 files, 0 failures (534 parsed, 7 raw/undecoded, 9 non-data).
- `export --type all`: 5,120 files into the gitignored `extracted/` in 8 s, 0 errors.
- `dotnet test`: 583 passed.
- Self-test: all 9 panes render non-blank. Screenshots are in `docs/screenshots/` (gitignored, since they show game art).

**Not verified**
- Nobody has clicked through the live UI yet: export menus, sound playback, MP4 open and the Tools menu.
- Whether all 366 sprites "look right" needs your eye. In particular, the 266 SPR banks with unknown layout need the Linear/Planar toggle.
- GameData isn't thread-safe while a background export runs (marked as a `shortcut:` comment).

## Step 02: format library + data-driven tests — DONE (2026-11-23), paused for the user before step 03
**Done**
- `Quarantine.Formats` (netstandard2.1, no dependencies) has a parser for every file type: MAP, BLK, BSP, SPR, IMG (with our own GIF LZW decoder), palette, all 43 DAT tables, ENC, VOC, FLI (header and frame walk), LZSS, ZZZ, KPG, GAM, plus `RawData` for the formats nobody has decoded (JUNK.SET, GAME.ENC, MISSIL*.IMG).
- Every parser has `Read(Stream)` and `Load(path)`, throws a FormatException naming file and offset, and keeps unknown bytes.
- `Textures.cs` holds the district table (index → stem, name, floor, sky, 16 banks) decoded from SKIPIT.EXE.
- `GameData` gives case-insensitive discovery and cached typed accessors, with clear errors when the folder is wrong.

**Verified** (`dotnet test` with data: 576 passed. Without data: 23 passed, 26 skipped, none failed.)
- Every file of every type parses and is fully accounted for.
- Cross-file checks:
  - Every MAP block ID has a BLK slot, except SCITY ID 19.
  - Every floor material resolves, and 27,381 of 27,388 wall materials resolve.
  - Every SPR frame's pixel buffer is w×h.
- The golden SPR test matches quarantine-decode's output exactly.

**Not verified / known gaps** (details in FORMATS.md, Open questions)
- 14 CITY placements reference OBJECTS.SPR images that don't exist, and 7 wall refs point at image 12 or 13 of 12-image banks.
- 4 of the 6 shipped BSPs are stale. They aren't needed.
- The pixel layout of 266 SPR banks (vehicles, peds, fonts) is unknown. Step 03 decides by eye.
- The meanings of the BLK unknown bytes, the MAP marker bits, TRIGDAT, and the missing district-5 page of COLLDAT/TRIGDAT.
- No format was skipped.

## Step 01: bootstrap, tooling, research — DONE (2026-11-23)
**Done**
- Repo skeleton, `.gitignore` (game extensions, `gamefiles/`, build output), and `Quarantine.sln` with 4 projects. `Formats` targets netstandard2.1.
- Tools: 7-Zip, DOSBox Staging and ffmpeg (`tools/fetch_tools.ps1` can be re-run safely; see `docs/SETUP.md`). .NET SDK 10 builds the net8.0 targets.
- Reference repos cloned into `reference/`, licenses recorded in `THIRD_PARTY_NOTICES.md`.
- Research in `docs/RESEARCH.md`.
- Canonical data: complete CD install plus patch at `C:\Games\Quarantine\Q`, and the CD as cue/bin with 11 music tracks. Env vars `QUARANTINE_DOS_DIR` and `QUARANTINE_CD_DIR` are set. See `docs/DATA_SOURCES.md`.
- `tools/run_original.bat` and `tools/install_original.bat`.
- CLI: `inventory` (writes `docs/DATA_INVENTORY.md`) and `nrg2cue`. Their logic is in `Quarantine.Formats` so the Explorer can reuse it.
- `docs/FORMATS.md`: every file type in the inventory, structurally checked against all real files.

**Verified**
- `dotnet build` passes, and the 3 NRG unit tests pass.
- The C# `nrg2cue` output is byte-identical to the verified one-off split.
- The canonical file counts and byte totals match the Seabrook corpus exactly, and the `SKIPIT.EXE` SHA-256 matches. Same CD build.
- MAP, BLK, SPR, IMG, FLI, VOC, ENC, ZZZ and KPG headers hold for every file (FORMATS.md).
- `run_original.bat` reaches the game's 320×200 graphics mode with no errors (checked in the DOSBox log).

**Not verified**
- Nobody has looked at the game running yet. That's on the user checklist.
- BLK record internals, SPR planar vs linear, and the meaning of MAP marker bits.
- The patch's purpose (it has no readme).

**Open questions:** see `docs/FORMATS.md` → Open questions. The key ones:
- SCITY ID 19 has no block.
- MAP bits 10–15 hold many marker types in every district.
- The DOS release differs in `CITY.MAP`, `CITYGUN.SPR` and `CITYOBJ.SPR`.
- CLAUDE.md lists the wrong license for Seabrook's repo.
