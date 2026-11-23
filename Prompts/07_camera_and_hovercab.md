# Step 07 — Cameras, hovercab, settings menu

Read `CLAUDE.md`, `docs/PROGRESS.md` first. Use the new Input System package (keyboard/mouse + gamepad).

## 1. Free-fly camera
WASD + mouse look, Q/E down/up, Shift fast, scroll to change speed. Toggle with F1. This is the "tour the city" mode.

## 2. Hovercab
- A first-person driving controller that *feels* like the original: hovering at a fixed height above the floor (raycast down, spring to target height), arcade steering, collision with walls (slide along them, minor bounce). Don't simulate wheels.
- Reference: run the original (`tools/run_original.bat`) and match speed, turn rate, and camera height by eye. Expose all tuning values on a ScriptableObject so the user can tweak them live in Play mode.
- Show the dashboard overlay from the original as a toggleable UI layer if it's in the decoded sprites (stretch it properly for widescreen, or offer a "no HUD" clean mode).
- Spawn point: the player's start location in the first district (find it in the data if possible; otherwise a sensible road tile, and note it).
- F2 toggles between hovercab and free-fly.

## 3. Settings menu (Esc)
- Resolution + fullscreen mode, VSync, frame cap
- FOV slider (the original ran at 4:3; default to an equivalent horizontal FOV for widescreen)
- Fog on/off + distance
- Draw distance (camera far clip)
- Mipmaps on/off, render scale (allow >1 for supersampling)
- Lighting preset: Original / Enhanced
- Toggles for traffic and pedestrians (wired up in steps 08–09)
Persist settings to `PlayerPrefs`.

## 4. Debug HUD (F3)
FPS, current district, tile under the cab, BlockId, position. Very useful for the later steps.

## Acceptance
- You can drive the hovercab around a district without falling through floors or clipping through walls.
- All settings apply live and persist.
- Commit: `Step 07: camera, hovercab, settings`.
