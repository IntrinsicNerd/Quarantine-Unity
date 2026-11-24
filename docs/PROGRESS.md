# Progress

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
