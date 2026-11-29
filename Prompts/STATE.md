# Quarantine Port — Run State
STATUS: RUNNING            <!-- RUNNING | NEEDS_USER | DONE -->
Current step: 29
Updated: 2026-11-29

## Next action
Wait for the user (2026-11-29): steps 01-29 done; decomp follow-ups 2-4 ported and merged (docs/DECOMP_LOG.md); all batches re-run 2026-11-29 (docs/PROGRESS.md top). Open: the CITY Calm traffic soak fails one minute on junction stuck-respawns (not from the follow-up ports; cause unknown); optional: tag COLLDAT 14/15/17 parkland as open ground for pedestrians; play-test the drowning waves, hoverboy hit points and upscaled textures; frame rate and side-arm/text swap (FORMATS Q33) still open.

## Open question
(none blocking) S10-T06 texture upscaling built 2026-11-29 (tools/upscale_textures.ps1; the user runs it). Optional: check step 20 open map questions in the running original (FORMATS.md Open questions 0, 0b, 1).
## User input

## Human checks pending (user plays these; the runner does not wait on them)
- **Step 16 map/radar:** Tab/M opens the map, Esc/Tab/M closes it without the pause menu flashing; pan + 1x/2x/4x zoom; cab icon points the way you drive; radar dots move sensibly (red cars, yellow peds) and the range slider works.
- **Step 21 jukebox:** CD music plays in game; Shuffle / In order / Repeat one; C next, X previous; Music page (pause menu and Settings > Music track list): Exclude, Play now, Queue, Remove, Clear queue; custom folders: Add folder picker, typed path, on/off toggle, Remove, subfolders picked up; own-file lengths show after one play.
- **Step 17 fares:** stop by a waving ped and the passenger screen opens (any key/click or 8 s closes it; Esc must not leave the pause menu open); while riding the dash shows DROP OFF, the km count falls, the diamond arrow and the radar white dot point the right way; Tab shows the cross and DIST/FARE/TIME; stopping at the destination shows the thanks screen and pays; fare timer counts down and tips; Fares off = no new wavers and a ride in progress is dropped; is stopping at <=0.6 m/s too strict, and do 8 m pick-up / 16 m drop-off feel right?
- **Step 18 weapons:** Weapons On: Ctrl / left mouse fire, Alt cycles, hint shows weapon + ammo; uzi hand and flash look right; each weapon's feel, sound and size (flame, plasma); shot car explodes and a new one turns up; wall gun and blimp can be shot down (missile within ~10 deg of a blimp); Original with Weapons off: hostile cars fire volleys/missiles and integrity drops, Calm fires nothing; Limited ammo runs out and refills after a wreck. Risk: hostile fire may feel rare and the hood gun/uzi weak (30 hits per car).
- **Step 19 QoL:** Handling Original: steer hard and brake into turns, slide feels right and not too strong (F3 shows drift angle); wall bounce head-on at Original vs Soft; rear-view inset in both HUD modes, your window size and stretched dash, covers nothing needed; hold B to look back (keyboard and pad); V chase camera follows through turns/drift and the cab sprite looks right from all angles; fare subtitles on Large are readable (never rendered in a batch: IMGUI); hint line ends with "B look back / V cockpit/chase".
- **Step 23 clean HUD + guidance:** H to Clean HUD, drive: corners update, radar rotates with the cab; Settings > HUD scale/opacity/per-element toggles; integrity < 25 % warning blinks (steady with Dash flashes off); guidance Both: pick up a fare, follow ribbon + arrow, leave the route on purpose and it re-plans; Tab map shows the route; rear-view inset on: arrow sits under it in both HUD modes. Known: F3 debug overlay overlaps the integrity corner; arrow looks only 12 m ahead (turns late at speed); first route from an open street cell can start at a lane off to the side; first plan can hitch ~100 ms.
- **Step 22 AI profiles:** Settings > Gameplay: all four profiles in Car AI and Pedestrian AI, Aggression source, quiet/decay rows; switch live while driving. Reactive: kill peds and ram cars, HEAT bar and F3 line rise; stop for the quiet time and heat falls, hostiles calm. Ram/shoot a car that is chasing you: heat must not rise. Smart: one car boxes you in while another rams; peds scatter sideways, gather at a wreck, wave when you slow at a kerb. Gentle: tailgate 2 s and the car pulls aside; peds never step out in front. Original/Smart hostiles no longer pop sideways at walls/junctions or drive on the walkway (a small change to Original's feel).
- **Step 28 story:** Title > New campaign: intro (4 stills, INTRO animation, text over its last frame) draws, then KCITY loads; Esc/Enter/click skips a section, holding a key skips all. Pause > Save / Load in a campaign (not in Free Roam): slot summaries, Save here, Load. Crash to 0 % in a campaign: blast, then GAME OVER; both buttons work and Esc does not restart the world behind it. Title > Continue campaign picks the newest save. Finish WCITY: END.FLI, stills, ending text over ENDSS4, 4 credit pages, then the title. Alternate spellings and the numeric international codes always open the exit gate (no setting). Compare FLI/scroll pace with the original if you can.
- **Step 29 gamepad + accessibility:** with a pad: Start opens the pause menu and the d-pad/stick + A move through it (title screen too); D-pad down map (stick pans, bumpers zoom, B closes); shop d-pad/A/B; any face button skips cutscenes and closes the passenger screen; D-pad right next track; campaign: d-pad left drop, right bumper roof gun, left bumper nitro. Settings > Camera > Colour-blind radar: cars show blue on the dash and clean-HUD radars in every district.
- Older: step 13-15 play-mode feel partly checked; wall guns not yet seen.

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
| 10b | 10b_enhanced_visuals.md | DONE | Original pixel-identical; taste review pending (docs/PROGRESS.md) |
| 11 | 11_OPTIONAL_reverse_engineer_ai.md | MOSTLY DONE | decomp merged (ed0700f); unknowns in docs/DECOMP_LOG.md; roadmap B1/B2 ported |
| 12 | 12_free_roam_foundation.md | DONE | |
| 13 | 13_collisions_and_damage.md | DONE | cockpit baseline updated on purpose; play-mode feel unchecked |
| 14 | 14_pedestrian_hits.md | DONE | play-mode look/sound unchecked |
| 15 | 15_hostile_traffic_and_hazards.md | DONE | |
| 16 | 16_map_and_radar.md | DONE | map in play + Esc/Tab unchecked |
| 17 | 17_free_roam_fares.md | DONE | play-mode checks pending (see Human checks) |
| 18 | 18_OPTIONAL_weapons_sandbox.md | DONE | user opted in 2026-11-27: after 17; includes hostile car guns |
| 19 | 19_qol_toggles.md | DONE | |
| 20 | 20_fidelity_gaps.md | DONE | user approved the looks; map questions open with locations; PCITY islands need off-road driving |
| 21 | 21_music_jukebox.md | DONE | after 15; parallel with 16 |
| 22 | 22_ai_profiles.md | DONE | Smart overtaking not built (noted in TRAFFIC.md) |
| 23 | 23_clean_hud_and_guidance.md | DONE | WCITY ribbon fix: GuidanceTest PASS in all 5 districts | after 16, 17, 19 |
| 24 | 24_campaign_foundation.md | DONE | built on the decomp branch, merged ed0700f |
| 25 | 25_campaign_fares.md | DONE | special jobs hook for step 27 (cooldown < 0); board within 4 m of a fare |
| 26 | 26_shops_and_bays.md | DONE | enemy projectiles unified in HazardSystem; most items fly like step 18 stand-ins |
| 27 | 27_special_jobs.md | DONE | kinds 10-13 ship (FORMATS Q27); targets stand still; 10/12/13 kill-job stand-ins; hoverboy stand-in |
| 28 | 28_story_saves_and_cutscenes.md | DONE | game-over screen is our design (original path not decoded); .GAM import skipped |
| 29 | 29_release_polish.md | DONE | Phase D: gamepad, colour-blind radar, README, build check; T06 upscaling waits on the client |

## Board (current step)
| ID | Task | Owns | Deps | Owner | Status | Acceptance |
|----|------|------|------|-------|--------|------------|
| S28-T00 | Contract: Cutscene.PlayIntro/PlayEnding(done) stub | Runtime/Cutscene.cs | - | main (desktop) | DONE | compiles |
| S28-T01 | Saves: CampaignState (+ integrity) JSON slots in persistentDataPath, autosave on district entry, pause-menu Save/Load (Campaign); .GAM import skipped (no occupied original save to verify) | CampaignSaves.cs, CampaignDirector, PlayerUI, QuarantineBoot | T00 | subagent:story | DONE | save/load round trip identical |
| S28-T02 | Cutscenes: Formats FLI chunk decoder (checked vs ffmpeg), cutscene player: intro (INTRO.FLI + opening text), ending (END.FLI, ENDSS2-4, ending text, CRED1-4) | Formats/FliDecoder.cs (+tests), Runtime/Cutscene.cs, Editor/CutsceneTest.cs | T00 | subagent:cutscene | DONE | first/last frames decode; LOOK intro frame, text scroll, credit |
| S28-T03 | Game over: Campaign cab wreck -> game over screen, load last save / title; job clock out stays a job failure (0x2FBDC is a HUD ticker message, not game over) | GameOver in CampaignDirector | T01 | subagent:story | DONE | wreck -> game over -> load restores |
| S28-T04 | Passwords: optional setting accepting BACKLOG B3 spellings; original exact match default | Campaign exit, GameSettings | - | subagent:story | DONE | variants accepted only with the setting |
| S28-T05 | CampaignTest.StoryBatch + LOOK | Editor/CampaignTest.Story.cs | T01-T04 | subagent:story | DONE | batch PASS |

## Lanes / active workers
(decomp branch merged into main by the user, ed0700f; its sessions are idle)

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
- 2026-11-25 main: **Step 10b DONE**. Lighting lane landed; main re-verified Original PSNR inf (spawn + cockpit), 0 C#/shader errors, menu benchmark runs in Enhanced, 603 tests
- 2026-11-25 main: user asked for a full-port roadmap with a Free Roam mode: docs/ROADMAP.md + step prompts 12-20 (18 optional) written and registered
- 2026-11-25 main: pushed roadmap; step 12 started (one lane). User editor open at start
- 2026-11-26 main: **Step 12 DONE**. Title/pause/district select/switching; switch test 6x2 both paths no leaks (re-run by main), Original PSNR inf; fixed unreadable menu labels (TSS)
- 2026-11-26 main: step 12 pushed. Step 13 planned (T00 done, T01 crash + T02 dash dispatched)
- 2026-11-26 main: **Step 13 DONE**. CrashTest PASS (monotonic loss, wreck+respawn, nothing in walls), traffic soak PASS, street PSNR inf; dash readouts from planar CABFONT.SPR match reference shots; cockpit baseline updated on purpose
- 2026-11-26 main: cab durability setting (G1) + audio null fix committed and pushed with step 13
- 2026-11-26 main: **Step 14 DONE** (subagent:peds). PedHitTest PASS (frames per speed, floor 0.00 m, cap 30, 5-min no leaks), crash/ped/traffic soaks PASS, PSNR inf
- 2026-11-26 main: ped-hit playtest tweak pushed. Step 15 planned (T00 done; hostile + hazards dispatched)
- 2026-11-26 main: roadmap steps 21-23 added (music jukebox, AI profiles, clean HUD + guidance); step 11 decomp started in its own session/branch
- 2026-11-26 main: **Step 15 DONE** (hostile + hazards). HostileTest + HazardTest PASS (re-run by main), Calm soak identical to before, PSNR inf
- 2026-11-26 main: pushed step 15. Steps 16 + 21 planned as parallel lanes (T00 contract a5ca2ba; map and music dispatched)
- 2026-11-26 main: **Steps 16 + 21 DONE**. Map transform verified from the EXE table + road fit; MapBatch, RadarBatch, MusicTest PASS, 609 xUnit, cockpit byte-identical (all re-run by main)
- 2026-11-27 main: **Step 17 DONE** (bb4d634). FareTest PASS in 5 districts, 615 xUnit, cockpit byte-identical (re-run by main); passenger screen + dash fare panel looked at. Pay/time rules from the unmerged decomp, marked unverified
- 2026-11-27 main: step 18 planned (one lane). Contract: weapons (default off) + ammo settings
- 2026-11-27 main: **Step 18 DONE** (465475a). WeaponTest PASS (6 weapons x car/ped/wall, respawns, wall gun, blimp, return fire Original 20 shots / Calm 0, 5-min soak no leaks, 0.12 ms/tick), cockpit byte-identical (re-run by main); uzi + explosion stills looked at
- 2026-11-27 main: pushed through step 18. Step 19 planned (one lane)
- 2026-11-27 main: **Step 19 DONE** (2bf16a9). Settings, Slalom (Original path 1.26x wider; Arcade unchanged), CrashTest incl. bounce 25/15/8/0 % PASS, cockpit byte-identical (re-run by main); rear inset + chase renders looked at
- 2026-11-27 main: Settings menu made tabbed (511b6be, user request); pushed. Step 23 planned (one lane)
- 2026-11-27 main: **Step 23 DONE** (770106b). CleanHudTest PASS (26 shots, 3 resolutions x 2 modes), cockpit byte-identical, GuidanceTest PASS in 4 districts; WCITY fails on 3 of 69,249 ribbon points (cell-edge height mismatch, open). Re-run by main; HUD + guidance renders looked at
- 2026-11-27 main: fixed the WCITY guidance ribbon (follows the cab's level). GuidanceTest PASS in all 5 districts; CleanHudTest, FareTest PASS
- 2026-11-27 main: user merged the decomp branch (ed0700f: step 11, B1/B2, ped combat, step 24, prompts 25-28). Main re-verified: 633 xUnit, cockpit byte-identical, Guidance, Calm TrafficSoak, Original AiProfile soak (3 min, 10 cars max) PASS. Step 22 remainder dispatched
- 2026-11-27 main: **Step 22 DONE** (19b16f5). Agent: ProfileSoak 10 min x 5 districts x 4 profiles PASS (Smart 1.10 vs Original 8.26 stuck respawns per 100 car-min; Gentle 0 hostile events), Calm identical to before, Heat PASS. Main re-ran Heat, ProfileSoak (2 min), Guidance, Calm TrafficSoak, cockpit byte-identical; heat HUD render looked at

- 2026-11-27 main (laptop): pulled 70 commits (fixed empty origin/HEAD). Step 20 planned. S20-T01 roof fill in Formats: RoofTests PASS (0/23,496 lane nodes under a roof, 0 outside cells roofed; enclosed empty cells unroofed: JCITY 9, WCITY 88, SCITY 8 = no neighbour roof edge, as Seabrook). Unity licence lapsed on this machine: user to re-activate
- 2026-11-27 main (laptop): S20-T01..T06 built. Distance darkening (DATA%d.DAT + EXE bands, reach slider 108 m = DOS), sky panorama (SKY.IMG upper half, gameplay palette, SCITY flat), animated walls (ANIM on the DOS phase clock), missing CITY sprites + wall images 12/13 hidden, lane heights from SupportZ (CITY floor mismatches 28 -> 14). 636 xUnit; drive, traffic, peds, guidance, fares, Boot + KCITY play tests PASS. NEEDS_USER: approve the look pairs; check the open map questions in the original
- 2026-11-27 main (laptop): **Step 20 DONE**. User approved all looks; reach slider original (108 m) -> unlimited (verified = darkening off). Missing images confirmed to be in the original data (identical in CD install, CD image, DOS rip)
- 2026-11-27 main (laptop): pushed step 20. Step 25 planned (T01-T04, one lane)
- 2026-11-27 main (laptop): **Step 25 DONE** (T01-T04). Campaign fares from markers 60-63 (any car AI), DECOMP rules for price/limit/late/payout/cooldown; CampaignTest.FaresBatch PASS in 5 districts; 644 xUnit, FareTest (Free Roam unchanged), CampaignTest foundation, soaks, Boot + KCITY play PASS
- 2026-11-27 main (laptop): pushed step 25. Step 26 planned (T01-T05). Shop text = EXE DS:3CB8/3D94 offsets, '#' line breaks, 5 lines; screen layout measured from WEAPKING/REPAIRMA
- 2026-11-27 main (laptop): **Step 26 DONE** (T01-T05). Shop tables/text/rules in Formats (4 tests), ShopScreen on WEAPKING/REPAIRMA, campaign weapons from the inventory (Ctrl/Alt/Space/Tab), enemy projectiles unified in HazardSystem. ShopsBatch PASS x5; 648 xUnit; WeaponTest, HostileTest, AI soak, campaign, fares, soaks, Boot PASS
- 2026-11-27 main (laptop): **Step 27 DONE**. Formats Jobs.cs (MISSIL, A/B jobs by position, JobRules; 3 tests), JobSystem (kinds 1,3,5-13), FareSystem job offers/A-B/pay/progress, last job = password + fares stop. JobsBatch PASS (all 11 shipped kinds); data finding: kinds 10-13 ship, B blocks mislabelled, FARE1 5/7-line blocks (FORMATS Q27). 651 xUnit; all regression batches PASS
- 2026-11-27 main (laptop): pushed step 27. Step 28 planned. Finding: 0x2FBDC(3) = HUD ticker message (DS:137AA, strings DS:7164), not a game over; job clock out ends the job only
- 2026-11-27 main (desktop): pulled steps 20, 25-27 and the step 28 plan. Step 28 split into two lanes: cutscene (T02) and story (T01, T03-T05), with the Cutscene stub as the contract
- 2026-11-27 main (desktop): **Step 28 DONE** (16800ac cutscenes, db86298 saves/game over/passwords). Main re-ran: 657 xUnit, StoryBatch 7/7, CutsceneTest, FoundationBatch PASS, cockpit byte-identical; ending text frame looked at. Behaviour change: the numeric international exit codes now also need the alternate-passwords setting (default off)
- 2026-11-27 user: keep the numeric international exit codes behind the alternate-passwords setting (default off)
- 2026-11-28 user: optional dynamic passwords (a toggle, off by default): generated per campaign, handed over by the special jobs; with it on, only those open the gates.
- 2026-11-28 user: first launch uses the original game's settings (AI Original, handling Original); users change away from them.
- 2026-11-28 user: in-game shortcuts are Ctrl+F1–F5 (plain F1–F7 are the shops'); the key-hint line can be hidden.
- 2026-11-28 user: no toggle: the alternate spellings and the numeric codes always open the exit gate (supersedes the line above; setting removed)
- 2026-11-28 main: S29 Phase D release polish done (gamepad gaps, menu focus, colour-blind radar, README); tests + build.ps1 pass.
