# Step 20 — Fidelity gaps

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), and the "Gaps" and "Open questions" lists in `docs/PROGRESS.md` and `docs/FORMATS.md`.

**Scope:** make the city look and behave more like the original, in both Visual Modes. **Original-mode changes are intentional here:** update the Original baselines and record before/after pairs for the user to approve, effect by effect. Each item gets a toggle while it's being reviewed.

## Items
1. **Roof fill:** enclosed buildings show the sky through their tops. Seabrook's renderer fills roofs (`roofPatches`/`enclosedRoofCells`, MIT); port that approach into `DistrictMesh` (Formats, with tests) so the importer and the runtime builder both get it.
2. **Distance darkening:** the original shades with distance through 16 palette remaps and the `DATA%d.DAT` shade colour (RESEARCH §3). Add it as Original mode's depth cue, a setting that defaults On if the user approves the pairs.
3. **Sky panorama:** `*SKY.IMG` (upper 320×100) behind the city, scrolling with heading like the original (SCITY: flat colour, panorama flag 0).
4. **Animated wall textures:** `ANIM%d.DAT` sequences (decoded in step 02) cycle the wall-bank images on the original's shared phase clock.
5. **Open map questions**, settled by eye against the running original (`tools/run_original.bat`; ask the user for screenshots if needed):
   - the CITY placements past `OBJECTS.SPR` (is `KOBJECTS` the real bank?)
   - wall images 12/13
   - SCITY block ID 19
   - the missing COLLDAT page for SCITY (traffic and pedestrians there?)
6. **Traffic gaps:** PCITY's small islands (cars on them?), and cars following ramps inside a cell (lane height from `SupportZ` along the edge, not linear).

## Tests
- Formats tests for the roof fill (every enclosed cell gets a roof, no roof over open road).
- Before/after pairs per item, plus the step 06/08/09 soak tests still pass.

## Acceptance
- Each item is done, or left as an open question with evidence, and the user has approved the Original-mode look changes.
- Commit: `Step 20: fidelity gaps`.
