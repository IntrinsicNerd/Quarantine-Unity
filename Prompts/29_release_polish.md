# Step 29 (Phase D): Release polish

ROADMAP Phase D: controller support, accessibility, the texture-upscaling decision, a build check that no game data ships, and the README.

## Sub-tasks
| ID | Task | Owns | Acceptance |
|----|------|------|------------|
| S29-T01 | Gamepad for the screens and keys that were keyboard-only: map (open, pan, zoom, close), shop, fare/game-over/cutscene skip, jukebox next, campaign drop/roof gun/nitro | Runtime (MapScreen, ShopScreen, FareSystem, GameOverSequence, Cutscene, MusicPlayer, JobSystem, WeaponSystem, FreeRoam `Menus`) | compiles; existing batch tests pass; bindings listed in README |
| S29-T02 | Gamepad navigation of the UI Toolkit menus: with no project-wide actions, UI Toolkit already uses the Input System's DefaultInputActions (pad navigate/submit; `InputSystemProvider.cs`), so only focus the first button when a menu opens | PlayerUI, QuarantineBoot, FreeRoam `Menus.FocusFirst` | compiles; the pad itself is a user check |
| S29-T03 | Accessibility: what exists (screen shake, flashes, subtitles, HUD scale/opacity) plus a colour-blind radar palette | GameSettings, PlayerUI, Radar, CleanHud | setting saves/loads; radar draws with it |
| S29-T04 | Build check: run `tools/build.ps1` (it already scans for original file types and data signatures) | tools/build.ps1 | "Build OK … no game data signatures" |
| S29-T05 | README: current features (Free Roam + campaign), controls (keyboard and pad), settings, the no-assets rule | README.md | reads correctly |
| S29-T06 | Texture upscaling (S10-T06) | - | stays skipped: waits for the client's decision |

## Rules
CLAUDE.md applies. No game data in the build or the repo. Original visuals stay pixel-identical (no rendering changes in this step).
