# Step 16 — City map screen and dash radar

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), `docs/FORMATS.md` (ZZZ: four 320×200 quadrants of a 640×400 city map; BAY files), and the user's reference shot of the in-game map, `docs/screenshots/reference/image0007.png`.

**Scope:** Free Roam gameplay (navigation only, no objectives).

## 1. Map screen (Tab or M; also from the pause menu)
- Assemble `KEMOMAP1–4.ZZZ` into the 640×400 map at runtime with its own 6-bit palette. Match the original's layout (`image0007.png`): the map plus the bottom panel (money, current location, dist/fare/time, legend).
- Show the cab's position and heading. The map covers all of KEMO, so work out each district's placement on it. That's an open question. Try the `BAY%d.DAT` city-wide coordinates (they carry a district plus city-wide x/y; see `docs/FORMATS.md`) to fit an offset and scale per district, and verify by eye against road shapes.
- Legend markers: weapon/repair bays from `BAY%d.DAT` (types 1–3), using the original's icon colours if `MAPICONS.SPR` has them.
- Zoom and pan. "Current location" shows the district and nearest street block.

## 2. Dash radar
- The small dash screen (top centre in the cockpit art) shows nearby cars and pedestrians as dots and the cab as the centre point, rotated to the heading, like the original's radar dots in the reference shots. Range is a setting.

## 3. Findings
- Write the district → city-map transform into `docs/FORMATS.md` (Verified if the road shapes line up, otherwise an open question with the residual error).

## 4. Tests
- Batch: render the map with the cab at each district's Spawn. LOOK: the cab marker sits on a road and the location text names the right district.
- The radar shows dots for live cars within range, with the right count.

## Acceptance
- The map screen looks like the original's, shows where you are in every district, and the radar works.
- Commit: `Step 16: map screen and radar`.
