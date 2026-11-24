# Quarantine Port — Run State
STATUS: NEEDS_USER         <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 03
Updated: 2026-11-23 18:45

## Next action
Wait for the user's answer to the step 04 gate. If confirmed: S04-T05 docs (PROGRESS.md mismatches list, FORMATS.md), commit "Step 04: world rendering validated in explorer", then plan step 05. If not: fix what they point out.

## Open question
MANDATORY step 04 gate: do our renders match the original game? Side-by-sides: docs/screenshots/compare/sidebyside_spawn.png (shot #1, exact spawn pose) and sidebyside_under_structure.png (shot #5, ~700 units east). Answer "match" / "no: <what differs>".

## User input

## Steps
| Step | File | Status | Notes |
|------|------|--------|-------|
| 01 | 01_bootstrap_and_research.md | DONE | user still to eyeball run_original.bat |
| 02 | 02_format_library.md | DONE | 576 tests; gate: CITY placements/OBJECTS.SPR open |
| 03 | 03_asset_explorer_gui.md | DONE | Tools menu = GUI for inventory/validate/nrg2cue; user to eyeball sprites |
| 04 | 04_world_format_validation.md | IN_PROGRESS | check SCITY ID 19 + MAP marker bits visually |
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
| S04-T01 | run_original.bat saves Ctrl+F5 shots (raw+upscaled) to docs/screenshots/reference; REFERENCE_SHOTS.md | tools/run_original.bat, docs/REFERENCE_SHOTS.md | - | main | DONE | instructions given |
| S04-T02 | DistrictLayout (axes, heading, spawn) + DistrictMesh (faces from MAP+BLK, port of Seabrook district-mesh.js) + LayoutTests | Formats/DistrictLayout.cs, DistrictMesh.cs; Tests/LayoutTests.cs | - | subagent:geometry | DONE | 9 tests; all districts build; spawn floor ok; 92.8% edge continuity |
| S04-T03 | Explorer: top-down MAP view (overlays, hover, click) + 3D viewport (block, neighbourhood, whole district, free-fly, wireframe, placements) + spawn-view camera preset | src/Quarantine.Explorer/* (+ NuGet OpenTK) | T02 | subagent:viewer | DONE | all 6 districts render, no gaps/flips |
| S04-T04 | Reference screenshots from original game | docs/screenshots/reference (gitignored) | T01 | user | DONE | 8 shots, notes.txt |
| S04-T05 | Match viewpoints, compare, PROGRESS.md, USER CONFIRMS >=2 match (gate) | docs/* | T03,T04 | main | TODO | user OK |

## Lanes / active workers
none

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
- 2026-11-23 19:10 main: **Step 03 DONE**. Explorer (tree/search, SPR/IMG/palette/textures/VOC/ENC/FLI panes, property grid + hex, log, export menu, --selftest) + Quarantine.Export + CLI export/dump-json/validate. Self-test 9 panes PASS; screenshots in docs/screenshots (gitignored) sent to user. 583 tests pass
- 2026-11-23 19:20 main: step 04 planned; S04-T01 done (capture dir + REFERENCE_SHOTS.md); geometry subagent dispatched
- 2026-11-23 19:35 user: S04-T04 reference shots taken (8). Key: #1 spawn facing E (known pose), #5 under structure east of spawn, #6 CP-logo walls, #7 city map
- 2026-11-23 19:45 subagent:geometry: S04-T02 done. Engine X=east, Y=south, Z=down; Unity=(x,-z,-y), no mirroring. Faces: CITY 74.8k, KCITY 114k, PCITY 70k, JCITY 142k, WCITY 129k, SCITY 4.3k. 0 vertices outside cells; 92.8% floor-edge continuity; spawn floor ok
- 2026-11-23 21:45 subagent:viewer: S04-T03 done. Explorer map pane + OpenTK 4.9.4 3D view (offscreen FBO), --render/--render-spawn. main: spawn render matches shot #1; east+700 matches shot #5 incl. street pickups. Known diffs: no distance darkening, no sky panorama, roofs open, SCITY sparse floors. NEEDS_USER gate
