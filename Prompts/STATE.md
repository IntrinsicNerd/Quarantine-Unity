# Quarantine Port — Run State
STATUS: NEEDS_USER         <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 01
Updated: 2026-11-23 17:15

## Next action
S01-T04 (research) runs in subagent:research → docs/RESEARCH.md. Main does S01-T05: originals are in C:\Games\Quarantine_src (dos/ = 15 MB DOS version, iso/ = Quarantine.nrg + pre-extracted Files/, patch/ = DOS4GW.EXE + SETUP.EXE). Extract .nrg to C:\Games\Quarantine_work\cd, compare with Files/, read INSTALL/SETUP, apply patch, build C:\Games\Quarantine, setx QUARANTINE_DOS_DIR, write docs/DATA_SOURCES.md.

## Open question
Run the CD installer by hand (scripted keystrokes failed 5 times: its y/n prompts read the BIOS keyboard, AUTOTYPE can't type ':').
Run `tools\install_original.bat` and answer: any key, `C:\Q` Enter, `y`, `2` (complete install), `y`, `n`. Then write "installed" under User input.
After that, main: check C:\Games\Quarantine_work\install\Q has ~550 files + CD.DAT/CDTYPE.DAT/NORMAL.DAT/Q.BAT, copy the patch's DOS4GW.EXE + SETUP.EXE over it (record hashes), build C:\Games\Quarantine, setx QUARANTINE_DOS_DIR.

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
| S01-T05 | Canonical data: extract ISO, inspect + apply patch, merge, setx env var | C:\Games\Quarantine*, docs/DATA_SOURCES.md | - | main | IN_PROGRESS | DATA_SOURCES.md covers 3 sources |
| S01-T06 | tools/run_original.bat (DOSBox, CD mount) | tools/run_original.bat | T02,T05 | main | TODO | launches patched CD game |
| S01-T07 | Cli `inventory` command -> docs/DATA_INVENTORY.md | src/Quarantine.Cli | T05 | main | TODO | counts compared vs Seabrook |
| S01-T08 | docs/FORMATS.md with hex checks | docs/FORMATS.md | T04,T05 | main | TODO | every inventory type covered |
| S01-T09 | docs/ARCHITECTURE.md | docs/ARCHITECTURE.md | - | main | TODO | pipeline + plan 02-10 |

## Lanes / active workers
- main: S01-T05

## Log
- 2026-11-23 17:15 main: runner initialized (git init, STATE.md, session-start block in CLAUDE.md)
- 2026-11-23 17:30 main: S01-T01 done. SDK 10 builds net8.0; .NET 8 SDK install skipped (8.0 runtimes present)
- 2026-11-23 17:21 main: S01-T02 done (7-Zip, DOSBox Staging installed; fetch_tools.ps1). Accidental gamefiles/ commit undone with user OK; gamefiles/ ignored. Data copied to C:\Games\Quarantine_src
- 2026-11-23 17:23 main: S01-T03 done. Seabrook repo is MIT (not Apache-2.0); quarantine-decode is GPL-3.0 → read-only, no code copied
- 2026-11-23 17:47 subagent:research: S01-T04 done (docs/RESEARCH.md). Our CD SKIPIT.EXE SHA-256 = Seabrook's 27039b62… (same build)
- 2026-11-23 17:48 main: S01-T05 partial. NRG = mixed-mode (data + 11 audio tracks), split to cue/bin in Quarantine_work\cdimage. Scripted install failed; NEEDS_USER to run tools\install_original.bat
