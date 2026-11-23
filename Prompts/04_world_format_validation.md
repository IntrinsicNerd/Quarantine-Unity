# Step 04 — World format validation (the critical gate)

Read `CLAUDE.md`, `docs/FORMATS.md`, `docs/PROGRESS.md` first.

Goal: prove we understand MAP + BLK + textures well enough to rebuild the city correctly **before** touching Unity. Do it inside the Explorer so the user can see it too.

## 1. Top-down map view (Explorer, MAP files)
- Render the district grid: one cell per tile, colored by BlockId (stable hash → color), with optional overlays toggled by checkboxes:
  - BlockId numbers
  - high-bit flags (rotation/flip/whatever they are) as arrows/letters
  - a "top-down texture" mode that draws each block's floor faces textured from above
  - grid lines
- Hover: tile x/y, raw word, decoded fields, BLK record summary.
- Click a tile → select its BLK record in the 3D preview below.

## 2. Block 3D preview (Explorer, BLK records)
- Embed a simple 3D viewport. Use a lightweight option that works in WinForms: e.g. OpenTK's GLControl, or Silk.NET. Pick whichever is quickest to get textured triangles on screen, and install via NuGet.
- Show the selected block as textured geometry (floor faces + wall segments) with orbit camera, wireframe toggle, normals toggle, per-face material-ID labels.
- "Neighborhood" mode: render the selected tile and its 8 neighbors, all placed using the same transform logic Unity will use. Seams, gaps, or mismatched walls here mean the placement math or the rotation bits are wrong.
- "Whole district" button: render the full district (it's small enough). Free-fly camera (WASD + mouse).

Put the tile → world transform (cell size, height units, axis orientation, rotation decoding) into a **single shared class in `Quarantine.Formats`** (e.g. `DistrictLayout`), so Unity reuses the exact verified math.

## 3. Compare against the original
- Use `tools/run_original.bat` to run the game. Take reference screenshots at a few recognizable spots in the first district (start location, the garage, a tunnel entrance, a distinctive building). If you can't drive the game interactively, write clear instructions for the user to take them and save to `docs/screenshots/reference/`.
- Match the viewpoints in the Explorer's district view and compare. Note mismatches in PROGRESS.md.
- Check the in-game KEMOMAP overlay (the navigation map) against our top-down render as an extra layout check.

## 4. Fixtures and BSP
- Render street fixtures from their BLK placements. Note what the OBJ contact classes look like (they'll likely become colliders later).
- Check whether any coplanar z-fighting appears in the 3D preview. If so, document how BSP order resolves it (Unity will likely need a small depth bias or render-queue offset for those faces).

## Acceptance
- All 6 districts render fully in the Explorer with no obvious gaps, flipped walls, or missing textures.
- The user has confirmed (ask them!) that at least 2 viewpoints match the original game.
- `DistrictLayout` exists in the Formats library with tests for the rotation/placement decoding.
- Commit: `Step 04: world rendering validated in explorer`.

**Do not proceed to Unity work if the user hasn't confirmed the comparison.** Stop and ask.
