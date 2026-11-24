# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 03
Updated: 2026-11-23 18:45

## Next action
Two subagents run step 03 (Board S03-T02, S03-T03). When they report: build, run `dotnet test`, run `Quarantine.Cli validate` and `export --type all`, launch the Explorer and take screenshots (S03-T04), then commit.

## Open question

## User input

## Steps
| Step | File | Status | Notes |
|------|------|--------|-------|
| 01 | 01_bootstrap_and_research.md | DONE | user still to eyeball run_original.bat |
| 02 | 02_format_library.md | DONE | 576 tests; gate: CITY placements/OBJECTS.SPR open |
| 03 | 03_asset_explorer_gui.md | IN_PROGRESS | must include an inventory view (rule 4: GUI for every tool) |
| 04 | 04_world_format_validation.md | TODO | check SCITY ID 19 + MAP marker bits visually |
| 05 | 05_unity_project_setup.md | TODO | |
| 06 | 06_unity_world_import.md | TODO | |
| 07 | 07_camera_and_hovercab.md | TODO | |
| 08 | 08_traffic.md | TODO | |
| 09 | 09_pedestrians.md | TODO | |
| 10 | 10_polish_and_build.md | TODO | CD has 11 Red Book music tracks (cue/bin in QUARANTINE_CD_DIR) |
| 10b | 10b_enhanced_visuals.md | TODO | |
| 11 | 11_OPTIONAL_reverse_engineer_ai.md | SKIPPED (optional — user must opt in) | |

## Board (current step)
| ID | Task | Owns | Deps | Owner | Status | Acceptance |
|----|------|------|------|-------|--------|------------|
| S03-T01 | Quarantine.Export project + API stubs (Png, Wav, JsonDump, Render, Exporter) | src/Quarantine.Export/ExportApi.cs, csproj refs | - | main | DONE | builds |
| S03-T02 | Implement Export + CLI export/dump-json/validate + tests | src/Quarantine.Export/*, src/Quarantine.Cli/*, Tests/ExportTests.cs | T01 | subagent:export | DONE | export --type all ok, validate table all pass |
| S03-T03 | Explorer GUI: tree+search, folder picker, SPR/IMG/palette/textures/VOC/ENC/FLI panes, property grid + hex, log, export menu | src/Quarantine.Explorer/* | T01 | subagent:explorer | IN_PROGRESS | builds; every pane opens its type |
| S03-T04 | Integrate, screenshots, docs, acceptance | docs/* | T02,T03 | main | TODO | sprites look right; screenshots for user |

## Lanes / active workers
- subagent:export S03-T02, subagent:explorer S03-T03 (disjoint projects)

## Log
- 2026-11-23 17:15 main: runner initialized (git init, STATE.md, session-start block in CLAUDE.md)
- 2026-11-23 18:30 main: **Step 01 DONE** (T01–T09). Skeleton + tools; reference repos (Seabrook = MIT, quarantine-decode = GPL, read-only); RESEARCH.md; canonical patched CD install at C:\Games\Quarantine\Q (user ran installer by hand); run_original.bat reaches mode 13h; inventory matches Seabrook corpus exactly; FORMATS.md verified against all files. Accidental gamefiles/ commit was undone with user OK.
- 2026-11-23 18:12 main: step 02 planned; S02-T01 done (shared core); dispatching 4 parser subagents
- 2026-11-23 18:18 subagent:misc: S02-T05 done, 71 tests pass (VOC/ENC/FLI/LZSS/ZZZ/KPG/GAM/SET). New: FLI 'uncovered bytes' = 1 ring frame each; BSTOCK/ENEMY plain u16
- 2026-11-23 18:18 subagent:dat: S02-T03 done, 49 tests pass, all 43 DAT round-trip byte-exact. New: COLLDAT/TRIGDAT have 5 district pages not 6
- 2026-11-23 18:19 subagent:images: S02-T04 done, 424 tests pass; own GIF LZW decoder; golden WALL1.SPR RGB hash matches quarantine-decode (built with MSYS2 gcc, tools/make_golden.ps1). Planar list: 7 UI banks; 266 SPR layout unknown → by-eye in step 03
- 2026-11-23 18:20 subagent:world: S02-T02 done, 28 tests pass. District idx 0-5 = CITY,KCITY,PCITY,JCITY,WCITY,SCITY (from EXE). Banks from EXE DS:64E8. DS:ABA8 = id-1 for all ids. 7 wall refs hit image 12/13 of 12-entry banks; 14 CITY placements exceed OBJECTS.SPR (23 entries, images used 0..48; KOBJECTS has 49); 4 of 6 BSPs are stale vs their BLK
- 2026-11-23 18:22 main: **Step 02 DONE** (T01-T07): parsers for every format, GameData, 576 real-data tests pass (23 pass/26 skip without data); FORMATS.md promoted. NEEDS_USER gate: MAP/BLK/texture leftovers (CITY placements vs OBJECTS.SPR)
- 2026-11-23 18:50 main: user said "proceed" at the step 02 gate. Step 03 planned; S03-T01 Export project scaffold done
- 2026-11-23 19:00 subagent:export: S03-T02 done. validate: 550 files, 0 fail (7 raw, 9 non-data). export --type all: 5,120 files, 0 errors, 8 s. 583 tests pass
