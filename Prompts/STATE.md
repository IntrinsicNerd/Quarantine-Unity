# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 01
Updated: 2026-11-23 17:15

## Next action
Do S01-T03: clone mattseabrook/Quarantine and colinbourassa/quarantine-decode into reference/, record licenses in THIRD_PARTY_NOTICES.md. Data copied to C:GamesQuarantine_src (dos, iso=.nrg+Files/, patch=DOS4GW.EXE+SETUP.EXE). S01-T05 is unblocked.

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
| S01-T03 | Clone reference repos, record licenses, THIRD_PARTY_NOTICES | reference/, THIRD_PARTY_NOTICES.md | - | main | TODO | both cloned, licenses recorded |
| S01-T04 | Research notes (Seabrook docs, moddingwiki, Bourassa, newer sources) | docs/RESEARCH.md | T03 | main | TODO | every source has a URL |
| S01-T05 | Canonical data: extract ISO, inspect + apply patch, merge, setx env var | C:\Games\Quarantine*, docs/DATA_SOURCES.md | user data | main | BLOCKED (no data at C:\Games\Quarantine_src) | DATA_SOURCES.md covers 3 sources |
| S01-T06 | tools/run_original.bat (DOSBox, CD mount) | tools/run_original.bat | T02,T05 | main | TODO | launches patched CD game |
| S01-T07 | Cli `inventory` command -> docs/DATA_INVENTORY.md | src/Quarantine.Cli | T05 | main | TODO | counts compared vs Seabrook |
| S01-T08 | docs/FORMATS.md with hex checks | docs/FORMATS.md | T04,T05 | main | TODO | every inventory type covered |
| S01-T09 | docs/ARCHITECTURE.md | docs/ARCHITECTURE.md | - | main | TODO | pipeline + plan 02-10 |

## Lanes / active workers
none

## Log
- 2026-11-23 17:15 main: runner initialized (git init, STATE.md, session-start block in CLAUDE.md)
- 2026-11-23 17:30 main: S01-T01 done. SDK 10 builds net8.0; .NET 8 SDK install skipped (8.0 runtimes present)
- 2026-11-23 17:21 main: S01-T02 done (7-Zip, DOSBox Staging installed; fetch_tools.ps1). Accidental gamefiles/ commit undone with user OK; gamefiles/ ignored. Data copied to C:\Games\Quarantine_src
