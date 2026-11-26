# Quarantine (1994) → Unity Port — Claude Code Prompt Pack

## How to use

### Folder setup
1. Make a project folder, e.g. `C:\Users\Nick\Desktop\QuarantinePort\`, then copy the `Prompts` folder from this zip into it, giving `QuarantinePort\Prompts\`.
2. Put your raw game files somewhere **outside** the project folder, untouched:
   ```
   C:\Games\Quarantine_src\
       dos\      <- the 6 MB DOS version, as you got it (zip or extracted)
       iso\      <- the 415 MB CD .iso (plus .cue/.bin files if you have them)
       patch\    <- the 147 KB CD patch, as you got it
   ```
   Step 01 extracts the ISO, applies the patch, compares all three, builds one **canonical** data folder, and sets `QUARANTINE_DOS_DIR` for you. Your originals are never modified.
3. Install Unity Hub and sign in (needed by step 05; Claude Code can't log in for you).

### Option A: interactive (you watch)
Open Claude Code in `QuarantinePort\` and paste:
```
Read Prompts/RUNNER.md and follow it. Start from the beginning.
```
It copies `CLAUDE.md` to the project root, adds a "session start" rule to it, creates `Prompts/STATE.md`, and starts step 01. Whenever the context gets long, type `/clear` and then `continue`. It re-reads the runner and state file and picks up at the exact sub-task.

### Option B: hands-free loop
From the project folder:
```
powershell -ExecutionPolicy Bypass -File .\Prompts\run_all.ps1
```
Each loop iteration is a fresh headless Claude Code session (fresh context) that does the next chunk and checkpoints. The loop stops with a popup and beep when it needs you (a gate like step 04's visual check, a Unity login, or 3 failed attempts), when everything is done, or when it stalls.
- To answer a question: write your answer under `## User input` in `Prompts\STATE.md` and re-run the script. Or open `claude` and type `continue`; it will ask you directly.
- Permission mode defaults to `auto` (Claude Code approves safe actions itself and blocks risky ones). If runs stall on permissions, use `-Mode bypassPermissions` (no prompts at all; only do this with Git committed and nothing else important in the folder).
- Optional spend cap per session: `-BudgetPerRun 15`.
- Logs per run: `Prompts\logs\`.

You can mix A and B: run the loop overnight, then work interactively when it stops at a gate.

### Parallel work
The runner splits each step into sub-tasks on a board in `STATE.md` and hands independent ones (with separate files) to subagents automatically. To add a second session of your own, open another Claude Code window in the same folder and say `continue — claim a TODO sub-task as a helper session`. It claims a row on the board before touching anything.

### Checking progress
`Prompts\STATE.md` always shows the current step, the sub-task board, the next action, and a log. `docs\PROGRESS.md` has the per-step results. `git log` shows every checkpoint.

## The steps

| # | File | Result |
|---|------|--------|
| 01 | `01_bootstrap_and_research.md` | Repo skeleton, tools installed, reference repos cloned, consolidated format spec |
| 02 | `02_format_library.md` | C# library that parses every Quarantine format, with tests run against your real data |
| 03 | `03_asset_explorer_gui.md` | Windows GUI to browse/preview/export all assets + a CLI exporter |
| 04 | `04_world_format_validation.md` | Top-down map + 3D block preview inside the explorer, verified against the running game |
| 05 | `05_unity_project_setup.md` | Unity project wired to the format library |
| 06 | `06_unity_world_import.md` | All districts imported as Unity scenes/prefabs at full draw distance |
| 07 | `07_camera_and_hovercab.md` | Free-fly camera + drivable hovercab + settings menu (resolution, FOV, fog) |
| 08 | `08_traffic.md` | Tile classification tool, lane graph, AI cars driving the streets |
| 09 | `09_pedestrians.md` | Pedestrians on sidewalks |
| 10 | `10_polish_and_build.md` | Ambient audio, optional texture upscaling, first-run data picker, standalone build |
| 10b | `10b_enhanced_visuals.md` | Optional: toggleable modern look (post-processing, emissive night city, lights, CRT filter) |
| 11 | `11_OPTIONAL_reverse_engineer_ai.md` | Optional: Ghidra pass to copy the original traffic/ped behavior exactly |
| 12 | `12_free_roam_foundation.md` | Free Roam: game mode, title/pause menus, district select and switching |
| 13 | `13_collisions_and_damage.md` | Cab/car impacts, integrity %, live dash readouts, wreck and respawn |
| 14 | `14_pedestrian_hits.md` | Hitting pedestrians: death/gib frames, sounds, splats, toggles |
| 15 | `15_hostile_traffic_and_hazards.md` | Original-style aggressive traffic, mines from map markers, wall guns |
| 16 | `16_map_and_radar.md` | KEMOMAP city map screen and the dash radar |
| 17 | `17_free_roam_fares.md` | Optional taxi fares with the original passengers and dialogue, no story |
| 18 | `18_OPTIONAL_weapons_sandbox.md` | Optional: weapons with guessed stats |
| 19 | `19_qol_toggles.md` | Quality-of-life toggles from docs/BACKLOG.md |
| 20 | `20_fidelity_gaps.md` | Roof fill, distance darkening, sky panorama, animated walls, open map questions |
| 21 | `21_music_jukebox.md` | Original + custom music together, shuffle/order, exclude, play now, queue |
| 22 | `22_ai_profiles.md` | Car and ped AI profiles: Calm / Original / Smart / Gentle |
| 23 | `23_clean_hud_and_guidance.md` | Minimal Clean HUD and route guidance (arrow/lines) |

Steps 02–04 matter most. If the world formats are decoded and verified there, the Unity side is fairly mechanical.

## What Claude Code fetches itself
- Reference repos: `mattseabrook/Quarantine` (format docs, Apache-2.0) and `colinbourassa/quarantine-decode` (SPR decoder)
- .NET SDK, ffmpeg, DOSBox Staging (for reference screenshots), Ghidra + an LE/LX loader (step 11 only), Real-ESRGAN (step 10, optional)
- Unity editor through Unity Hub's command line. **You** need to install Unity Hub and sign in once, because a Unity license needs a human login.

## What you supply
- The game files, plus `QUARANTINE_DOS_DIR` pointing at them.
- A Unity Hub login.
- Judgment calls when Claude Code stops and asks (the prompts tell it to stop rather than guess when the format docs and real data disagree).
