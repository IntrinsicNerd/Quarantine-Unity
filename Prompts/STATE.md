# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 02
Updated: 2026-11-23 18:30

## Next action
Plan step 02: read Prompts/02_format_library.md and docs/FORMATS.md (verified layouts + open questions), break the step into sub-tasks on the Board (one parser per format family; candidates for parallel subagents: SPR+IMG/palette, MAP+BLK, DAT tables, ENC/VOC/FLI/ZZZ), then start the first one.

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

## Lanes / active workers
none

## Log
- 2026-11-23 17:15 main: runner initialized (git init, STATE.md, session-start block in CLAUDE.md)
- 2026-11-23 18:30 main: **Step 01 DONE** (T01–T09). Skeleton + tools; reference repos (Seabrook = MIT, quarantine-decode = GPL, read-only); RESEARCH.md; canonical patched CD install at C:\Games\Quarantine\Q (user ran installer by hand); run_original.bat reaches mode 13h; inventory matches Seabrook corpus exactly; FORMATS.md verified against all files. Accidental gamefiles/ commit was undone with user OK.
