# Step 23 — Minimal Clean HUD and route guidance

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), and `docs/PROGRESS.md` for:
- step 07: the HUD modes, Original (the cockpit dash) and Clean (no dash)
- step 13: the dash readouts
- step 16: the map and radar
- step 17: fare destinations
- step 19: the rear view

**Scope:** HUD and navigation options. The Original HUD stays pixel-identical.

## 1. Minimal Clean HUD
The Clean view has no dash, so the information it carries has to live somewhere. Design a small, modern overlay (UI Toolkit) that shows everything important without covering the city.
- **Corners:**
  - integrity bar and %
  - speed
  - compass heading
  - money
  - clock
  - fare state (passenger, destination distance, timer if on)
  - weapon and ammo, if step 18 is done
- **Radar:** a small circular minimap (step 16) with cars, peds and the destination.
- **Damage:** a low-integrity warning that respects `flashes` (step 13).
- **Settings:** HUD scale, opacity, and a per-element on/off list.
- Readable at every resolution and in both Visual Modes, and kept clear of the rear-view inset (step 19).

## 2. Route guidance (optional, off by default)
- A route from the cab to the current destination along the lane graph (A* on the connected island). Today's destination is the fare drop-off (step 17); Phase C missions will use the same API: `Guidance.SetTarget(Vector3)` / `Clear()`.
- **Styles** (setting):
  - **Off**
  - **Arrow**: a 3D arrow at the top of the view, pointing along the route, not straight at the target
  - **Lines**: a glowing ribbon on the road surface along the route for the next ~150 m
  - **Both**
- The route re-plans when the cab leaves it. The lines follow road heights (`SupportZ`), sit just above the floor, and work in both Visual Modes and in both HUD modes.
- The map screen (step 16) draws the full route.

## 3. Tests
- Batch: with each HUD element on and off, render the Clean HUD at 1280×720, 1920×1080 and 3440×1440. LOOK: nothing overlaps or is cut off.
- Guidance batch: a route to 10 random reachable targets per district. Each route stays on the lane graph, the ribbon never goes under the floor or through a wall, and the arrow's direction matches the route's next segment.
- Original HUD cockpit render: PSNR inf vs the baseline.

## Acceptance
- Clean mode shows all the important information in a minimal overlay, and guidance can show the way to the destination as an arrow, lines or both.
- Commit: `Step 23: clean HUD and guidance`.
