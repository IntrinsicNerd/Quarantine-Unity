# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 02
Updated: 2026-11-23 18:30

## Next action
Four subagents are writing parsers (Board T02-T05). When they report: check each one's files exist and `dotnet test` passes with QUARANTINE_DOS_DIR set; commit each lane as S02-T0n. If a session restarted and a lane's files are missing/incomplete, re-dispatch that lane. Then do S02-T06 (GameData.cs).

## Open question

## User input

## Steps
| Step | File | Status | Notes |
|------|------|--------|-------|
| 01 | 01_bootstrap_and_research.md | DONE | user still to eyeball run_original.bat |
| 02 | 02_format_library.md | TODO | |
| 03 | 03_asset_explorer_gui.md | TODO | must include an inventory view (rule 4: GUI for every tool) |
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
| S02-T01 | Shared core: FormatError, TestData + [GameDataFact]/[GameDataTheory] skip attrs | Formats/FormatError.cs, Tests/TestData.cs | - | main | DONE | builds, tests pass |
| S02-T02 | World: MAP (tile word fields), BLK (lossless records), BSP stream, wall/floor/object texture resolution | Formats/Map.cs, Blk.cs, Bsp.cs, Textures.cs; Tests/WorldTests.cs | T01 | subagent:world | DONE | every MAP/BLK/BSP parses + consumes file; ids/materials resolve |
| S02-T03 | DAT tables: TEXTURE/FLOOR/DATA/ANIM/OBJ/COLLDAT/TRIGDAT/BAY/config | Formats/DatTables.cs; Tests/DatTests.cs | T01 | subagent:dat | DONE | every DAT parses |
| S02-T04 | Images: Palette (IMAGEX table), SPR (+planar), IMG (IMAGEX GIF LZW), golden SPR vs quarantine-decode | Formats/Palette.cs, Spr.cs, Img.cs; Tests/ImageTests.cs; tools/golden/ | T01 | subagent:images | DONE | all 366 SPR + 43 IMG decode; golden hash matches |
| S02-T05 | Misc: VOC, ENC, FLI header, LZSS+ZZZ, KPG, GAM, SET/NEW raw | Formats/Voc.cs, Enc.cs, Fli.cs, Lzss.cs, Zzz.cs, Kpg.cs, Gam.cs, RawData.cs; Tests/MiscTests.cs | T01 | subagent:misc | DONE | every file parses |
| S02-T06 | GameData discovery + cross-file invariant tests | Formats/GameData.cs; Tests/GameDataTests.cs | T02-T05 | main | TODO | invariants pass |
| S02-T07 | FORMATS.md promotion, PROGRESS.md, acceptance | docs/* | T06 | main | TODO | dotnet test passes with + without data |

## Lanes / active workers
- main: S02-T06

## Log
- 2026-11-23 17:15 main: runner initialized (git init, STATE.md, session-start block in CLAUDE.md)
- 2026-11-23 18:30 main: **Step 01 DONE** (T01–T09). Skeleton + tools; reference repos (Seabrook = MIT, quarantine-decode = GPL, read-only); RESEARCH.md; canonical patched CD install at C:\Games\Quarantine\Q (user ran installer by hand); run_original.bat reaches mode 13h; inventory matches Seabrook corpus exactly; FORMATS.md verified against all files. Accidental gamefiles/ commit was undone with user OK.
- 2026-11-23 18:12 main: step 02 planned; S02-T01 done (shared core); dispatching 4 parser subagents
- 2026-11-23 18:18 subagent:misc: S02-T05 done, 71 tests pass (VOC/ENC/FLI/LZSS/ZZZ/KPG/GAM/SET). New: FLI 'uncovered bytes' = 1 ring frame each; BSTOCK/ENEMY plain u16
- 2026-11-23 18:18 subagent:dat: S02-T03 done, 49 tests pass, all 43 DAT round-trip byte-exact. New: COLLDAT/TRIGDAT have 5 district pages not 6
- 2026-11-23 18:19 subagent:images: S02-T04 done, 424 tests pass; own GIF LZW decoder; golden WALL1.SPR RGB hash matches quarantine-decode (built with MSYS2 gcc, tools/make_golden.ps1). Planar list: 7 UI banks; 266 SPR layout unknown → by-eye in step 03
- 2026-11-23 18:20 subagent:world: S02-T02 done, 28 tests pass. District idx 0-5 = CITY,KCITY,PCITY,JCITY,WCITY,SCITY (from EXE). Banks from EXE DS:64E8. DS:ABA8 = id-1 for all ids. 7 wall refs hit image 12/13 of 12-entry banks; 14 CITY placements exceed OBJECTS.SPR (23 entries, images used 0..48; KOBJECTS has 49); 4 of 6 BSPs are stale vs their BLK
