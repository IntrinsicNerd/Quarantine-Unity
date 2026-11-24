# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 01
Updated: 2026-11-23 18:10

## Next action
Do S01-T07: add an `inventory` command to src/Quarantine.Cli (walk %QUARANTINE_DOS_DIR%, optional second dir to diff; per file size + SHA-1, grouped by extension with counts) → docs/DATA_INVENTORY.md, compared with the counts in docs/RESEARCH.md §2 (555 files, 366 SPR, 6 MAP/BLK/BSP...). Also add an `nrg2cue` command (port of the one-off NRG splitter described in docs/DATA_SOURCES.md) so the cue/bin set can be rebuilt without Python.

## Open question

## User input

## Steps
| Step | File | Status | Notes |
|------|------|--------|-------|
| 01 | 01_bootstrap_and_research.md | IN_PROGRESS | |
| 02 | 02_format_library.md | TODO | |
| 03 | 03_asset_explorer_gui.md | TODO | |
| 04 | 04_world_format_validation.md | TODO | |
| 05 | 05_unity_project_setup.md | TODO | |
| 06 | 06_unity_world_import.md | TODO | |
| 07 | 07_camera_and_hovercab.md | TODO | |
| 08 | 08_traffic.md | TODO | |
| 09 | 09_pedestrians.md | TODO | |
| 10 | 10_polish_and_build.md | TODO | |
| 10b | 10b_enhanced_visuals.md | TODO | |
| 11 | 11_OPTIONAL_reverse_engineer_ai.md | SKIPPED (optional — user must opt in) | |

## Board (current step)
| ID | Task | Owns | Deps | Owner | Status | Acceptance |
|----|------|------|------|-------|--------|------------|
| S01-T01 | Repo skeleton, .gitignore, empty sln (4 projects) | .gitignore, Quarantine.sln, src/* | - | main | DONE | `dotnet build` ok |
| S01-T02 | Tooling: 7-Zip, DOSBox Staging, fetch_tools.ps1, SETUP.md | tools/fetch_tools.ps1, docs/SETUP.md | - | main | DONE | script idempotent, tools found |
| S01-T03 | Clone reference repos, record licenses, THIRD_PARTY_NOTICES | reference/, THIRD_PARTY_NOTICES.md | - | main | DONE | both cloned, licenses recorded |
| S01-T04 | Research notes (Seabrook docs, moddingwiki, Bourassa, newer sources) | docs/RESEARCH.md | T03 | subagent:research | DONE | every source has a URL |
| S01-T05 | Canonical data: extract ISO, inspect + apply patch, merge, setx env var | C:\Games\Quarantine*, docs/DATA_SOURCES.md | - | main | DONE | DATA_SOURCES.md covers 3 sources |
| S01-T06 | tools/run_original.bat (DOSBox, CD mount) | tools/run_original.bat | T02,T05 | main | DONE (user to eyeball) | reaches mode 13h, no errors |
| S01-T07 | Cli `inventory` + `nrg2cue` commands -> docs/DATA_INVENTORY.md | src/Quarantine.Cli | T05 | main | DONE | counts compared vs Seabrook |
| S01-T08 | docs/FORMATS.md with hex checks | docs/FORMATS.md | T04,T05 | main | TODO | every inventory type covered |
| S01-T09 | docs/ARCHITECTURE.md | docs/ARCHITECTURE.md | - | main | TODO | pipeline + plan 02-10 |

## Lanes / active workers
- main: S01-T07

## Log
- 2026-11-23 17:15 main: runner initialized (git init, STATE.md, session-start block in CLAUDE.md)
- 2026-11-23 17:30 main: S01-T01 done. SDK 10 builds net8.0; .NET 8 SDK install skipped (8.0 runtimes present)
- 2026-11-23 17:21 main: S01-T02 done (7-Zip, DOSBox Staging installed; fetch_tools.ps1). Accidental gamefiles/ commit undone with user OK; gamefiles/ ignored. Data copied to C:\Games\Quarantine_src
- 2026-11-23 17:23 main: S01-T03 done. Seabrook repo is MIT (not Apache-2.0); quarantine-decode is GPL-3.0 → read-only, no code copied
- 2026-11-23 17:47 subagent:research: S01-T04 done (docs/RESEARCH.md). Our CD SKIPIT.EXE SHA-256 = Seabrook's 27039b62… (same build)
- 2026-11-23 17:48 main: S01-T05 partial. NRG = mixed-mode (data + 11 audio tracks), split to cue/bin in Quarantine_work\cdimage. Scripted install failed; NEEDS_USER to run tools\install_original.bat
- 2026-11-23 18:10 main: user ran installer (complete). S01-T05 done: patch = 2 replacement files; canonical = C:\Games\Quarantine\Q; env vars set. S01-T06 done: run_original.bat reaches mode 13h. DOS version is a later build; CITY.MAP differs by 1 byte, CITYGUN/CITYOBJ.SPR differ
- 2026-11-23 18:06 main: S01-T07 done. inventory + nrg2cue (Formats/Inventory.cs, NrgImage.cs; 3 tests pass; C# split = byte-identical to verified split). Counts match Seabrook corpus exactly
