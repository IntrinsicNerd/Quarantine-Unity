# Step 12 — Free Roam foundation: game mode, menus, district switching

Read `CLAUDE.md`, `docs/ROADMAP.md` (especially "Conventions for steps 12+"), and `docs/PROGRESS.md` first.

**Scope:** this step starts the Free Roam mode. Gameplay features are now in scope, but only those the Free Roam steps (12–20) describe. No missions, no story, no unlocks.

## 1. Game mode
- Add `GameMode { FreeRoam }` to `GameSettings`, plus the room for a later `Campaign`. All later steps read it.
- Free Roam is the only mode for now. Every district is open from the start.

## 2. Title and pause menus
- **Title screen** (after the Boot data-folder screen): Free Roam, Settings, Quit. Use the original's title art if a suitable IMG/FLI exists (`TITLE.IMG`, `TITLE.FLI`; loaded at runtime, never saved). Otherwise use a clean text menu.
- **Pause menu (Esc)**: Resume, Change district, Settings (the existing menu), Quit to title. Pause means time stops: traffic, pedestrians and the cab freeze. Audio ducks.

## 3. District select and switching
- District select with the in-game names (Downtown Core, Old Kemo, The Parklands, The Projects, The Wharf, The Underground) and a thumbnail rendered at runtime (a top-down render or the district's `KEMOMAP` region).
- Switching unloads the current district and builds the new one with the existing runtime `DistrictBuilder` (Boot path) or loads the imported scene (editor path). It spawns at that district's Spawn, with traffic and pedestrians re-initialised, in under 5 s for the largest district on the main machine.
- Remember the last district played (PlayerPrefs). "Continue" on the title screen resumes there.

## 4. Tests
- A batch test switches through all 6 districts twice, in both the editor-scene and Boot runtime paths. Assert no exceptions, no leaked GameObjects or lights between switches (count them), memory within 10% of the first switch after the second round, and a spawn on a valid floor each time.
- Original visuals unchanged (the ROADMAP PSNR check).

## Acceptance
- From a fresh standalone build: Boot → title → Free Roam → district select → drive → Esc → change district → drive, with no errors.
- Commit: `Step 12: free roam foundation (menus, district switching)`.
