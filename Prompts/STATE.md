# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 10b
Updated: 2026-11-25

## Next action
10b lanes resumed on Unity 6000.6.10f1 (Hub default folder on this machine). Original baseline re-captured at the merge commit: docs/screenshots/enhanced/baseline_6000.6 (gitignored). subagent:post also owns S10b-T05 (Settings > Run benchmark button reusing BenchmarkRunner). Do NOT commit UniversalRenderPipelineGlobalSettings.asset changes: Unity on this machine empties its m_List; restore it with git restore. When both lanes report: verify, docs, commit.

## Open question
(none blocking) S10-T06 texture upscaling skipped pending the client: optional in the prompt, needs a Real-ESRGAN download.
## User input

## Steps
| Step | File | Status | Notes |
|------|------|--------|-------|
| 01 | 01_bootstrap_and_research.md | DONE | user still to eyeball run_original.bat |
| 02 | 02_format_library.md | DONE | 576 tests; gate: CITY placements/OBJECTS.SPR open |
| 03 | 03_asset_explorer_gui.md | DONE | Tools menu = GUI for inventory/validate/nrg2cue; user to eyeball sprites |
| 04 | 04_world_format_validation.md | DONE | check SCITY ID 19 + MAP marker bits visually |
| 05 | 05_unity_project_setup.md | DONE | |
| 06 | 06_unity_world_import.md | DONE | |
| 07 | 07_camera_and_hovercab.md | DONE | |
| 08 | 08_traffic.md | DONE | include docs/BACKLOG.md Q4 aggression, Q5 density, Q7 blimps |
| 09 | 09_pedestrians.md | DONE | include docs/BACKLOG.md Q6 ped types |
| 10 | 10_polish_and_build.md | DONE | Unity 6000.6.10f1; T06 upscaling skipped pending client; user to listen to audio + click folder screen; player benchmark = -benchmark flag only (in-game button -> S10b-T05) |
| 10b | 10b_enhanced_visuals.md | IN_PROGRESS | user chose 10b; lanes paused for the merge, WIP in git stash |
| 11 | 11_OPTIONAL_reverse_engineer_ai.md | SKIPPED (optional — user must opt in) | |

## Board (current step)
| ID | Task | Owns | Deps | Owner | Status | Acceptance |
|----|------|------|------|-------|--------|------------|
| S10b-T01 | Settings contract (EnhancedSettings, DisplayFilter, GameSettings.Applied event) + Original baseline renders | Runtime/Player/GameSettings.cs | - | main | DONE | compiles; baseline captured |
| S10b-T02 | Lit path in District/Vehicle shaders (keyword-gated), emissive palette masks + Explorer palette picker + committed index config, normal/roughness maps, time of day, street lights (fixture config), headlights, shadows, enhanced fog, rain, (volumetrics optional) | Shaders/*, Editor/DistrictImporter*, Runtime/Enhanced/Lighting*, src/Quarantine.Explorer/*, Settings/EmissivePalette | T01 | subagent:lighting | IN_PROGRESS | effects work; Original unchanged |
| S10b-T03 | URP Volume profiles (tonemap/grades/bloom/SSAO/vignette/grain/motion blur/CA), STP upscaler, CRT + VGA renderer features, Visual Mode + per-effect UI in PlayerUI, before/after screenshot + perf harness | Runtime/Enhanced/Post*, Runtime/Enhanced/Retro*, Shaders/Retro*, Runtime/Player/PlayerUI.cs, Editor/EnhancedTest.cs, Settings/Volume* | T01 | subagent:post | DONE | harness produces all pairs + perf |
| S10b-T05 | Settings > Run benchmark button (reuse BenchmarkRunner; results on screen + file) | Runtime/Player/PlayerUI.cs, Runtime/BenchmarkRunner.cs | T03 | subagent:post | DONE | button runs benchmark, results shown |
| S10b-T04 | Verify, docs, commit | docs/* | T02,T03 | main | TODO | acceptance |

## Lanes / active workers
- subagent:lighting S10b-T02, subagent:post S10b-T03 (disjoint files; shared contract = GameSettings.cs, main-owned)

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
- 2026-11-23 21:55 main: **Step 04 DONE**. User confirmed spawn + under-structure renders match the original game. DistrictLayout/DistrictMesh verified; Explorer map + 3D views. 592 tests
- 2026-11-23 22:05 main: step 05 planned. Unity 6000.0.45f1 installed + licensed (batchmode probe ok). S05-T01 done: GameData.Parse/IsDataFormat (Exporter delegates)
- 2026-11-23 22:30 main: **Step 05 DONE**. UnityProject (6000.0.45f1, URP 17.0.4), DLL sync, settings + Validate (550 files 0 fail inside Unity), smoke sprite correct, 0 compile errors
- 2026-11-23 22:40 main: step 06 planned (single lane). Deviation: district scenes/prefabs go to Assets/_Imported/Scenes (gitignored) not Assets/Quarantine/Scenes, because they are derived from game data (CLAUDE.md rule 1 beats step prompt)
- 2026-11-23 23:00 main: **Step 06 DONE**. Importer (texture arrays, chunks, billboards, colliders, Tile Inspector, debug tiles); 6 districts, 1,451 files, idempotent; Unity spawn render matches Explorer; benchmark 0.7-1.8 ms/frame at 1440p (RTX 4060)
- 2026-11-23 23:15 main: step 07 planned. S07-T01 done (SupportZ moved into DistrictMesh, tested)
- 2026-11-23 23:50 main: **Step 07 DONE**. Input System 1.14.0; fly cam; kinematic hovercab ported from driving.js (68 m/s, 1.25 m ride, box sweep); CAB.IMG cockpit overlay matches original; settings menu + PlayerPrefs; debug HUD. Drive test 0 failures in 3 districts (re-run by main)
- 2026-11-24 00:10 main: docs/BACKLOG.md saved (bugs + QoL toggles from Ross's Game Dungeon review). Open follow-ups for step 07 cab: Q1 bounce slider, Q2 hover drift (not modelled), Q3 rear view. Added Quarantine > Play KCITY menu (PlayLauncher.cs)
- 2026-11-24 00:20 user: driving feel OK (step 07 human check). User OK to COMMIT TileClassification assets (block-ID tags only, no game content). Step 08 planned
- 2026-11-24 00:40 subagent:traffic-research: S08-T01 done (docs/TRAFFIC.md). Vehicles: 9 views/22.5 deg + mirror, linear. BODA = passenger figure, not traffic. Road signal = COLLDAT piece types 1-11. No path data. main: sprites are teal under every palette incl. CAB.IMG -> per-vehicle recolour (ours)
- 2026-11-24 01:00 subagent:lanes: S08-T02 done. Traffic.cs (TrafficMap, LaneGraph), 597 tests. Corner/T orientations decoded (FORMATS.md). SCC share: CITY 98, KCITY 99, PCITY 63 (parkland islands), JCITY 90, WCITY 94
- 2026-11-24 01:45 main: **Step 08 DONE**. Traffic.cs lane graph; Unity classifier, DirectionalBillboard, recolour, Calm AI, spawning; soak 10 min x 5 districts PASS (re-run by main)
- 2026-11-24 02:00 main: step 09 planned (one lane). No Sidewalk tag exists in the data: walkways = road-cell edge strips, floor/wall-checked
- 2026-11-24 02:30 subagent:peds: S09-T01 code done, Unity batches NOT run (user editor open). 601 Formats tests pass. PED: 8 views x 2 walk phases, linear; walkways at +/-160 (no raised kerb, pavement = separate floor polys); no SCITY peds. Checkpoint commit (unverified in Unity)
- 2026-11-24 03:10 main: editor closed; ran Unity batches. **Step 09 DONE**: ped soak 10 min x 6 districts PASS (0 off-floor/in-wall/overlaps), angle grid + street renders checked
- 2026-11-25 main: step 10 planned (T01-T07, one lane: Unity allows one editor per project). CD music streams from the user's cue/bin instead of being ripped. Env vars unset on this machine
- 2026-11-25 main: new machine set up (setx env vars, fetch_tools, reference/ re-cloned; 601 tests pass). Unity Hub winget install failed silently: user installing. Checkpoint: CueSheet (2 tests pass vs real cue, 11 tracks), DistrictBuilder (Runtime) + thin importer, QuarantineBoot (folder picker + runtime build), BuildTool (guard + batch build), tools/build.ps1 (signature scan verified on real IMG/VOC). NOT compiled yet
- 2026-11-25 main: S10-T04 audio code: QuarantineAudio (ENG7 pitch per SKIPIT 0x4ACA6, 8 v-units per m/s; 6 nearest-car 3D voices; IMPACT/HORN/AARGH), MusicPlayer (CD streamed from cue/bin starting track 02; own folder; C = next), settings + menu. Not compiled
- 2026-11-25 main: README.md written, engine-pitch port noted in THIRD_PARTY_NOTICES. NEEDS_USER: Unity install
- 2026-11-25 main: **Step 10 DONE**. Unity moved to 6000.6.10f1 (0.45 no longer in Hub; Hub install location C:/Unity). Runtime DistrictBuilder (1.7-2 s KCITY, so no disk cache) + Boot folder screen + build guard + tools/build.ps1 (101 MB, no data headers). Audio (ENG7 pitch per SKIPIT, car voices, horns/impacts/screams) + CD music streamed from cue/bin + own folder. Benchmark on Ryzen 5700U iGPU at 4K internal, 500 cars/1000 peds: 51-73 fps avg, 99th pct ~25-33 ms (CPU-side). 603 tests; all Unity batches pass. T06 upscaling skipped pending client
- 2026-11-25 10:00 main: user asked for 10b (before 10). S10b-T01: EnhancedSettings contract in GameSettings + Original baseline renders (spawn, cockpit). GPU noise between identical renders = 102 dB PSNR
- 2026-11-25 10:30 user: add an in-game benchmark (Settings button + -benchmark flag) -> added as section 4b of Prompts/10_polish_and_build.md
- 2026-11-25 main: pulled origin/main (step 10 from the other machine) and merged with no rebase. Conflict only in STATE.md. 10b WIP stashed. In-game benchmark request: step 10 already has a -benchmark flag (BenchmarkRunner); the remaining ask is a Settings button (S10b-T05)
- 2026-11-25 main: synced the stale Formats DLL (missing CueSheet), re-captured the Original baseline on 6000.6.10f1, restored a URP global settings file Unity emptied on open, restored 10b WIP (no conflicts), resumed lanes
- 2026-11-25 subagent:post: S10b-T03 + T05 done on 6000.6.10f1. Post (runtime Volume, grades, bloom, SSAO, STP), CRT/VGA filters, Settings > Run benchmark. Original bit-identical (inf PSNR). Perf at 1440p: Original 1.25 ms, CRT 1.72, VGA 1.82, SSAO +1.2 ms. Lighting lane still running
