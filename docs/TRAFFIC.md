# Traffic research (step 08, task S08-T01)

What the original *Quarantine* does for traffic, and what our traffic system (steps 2–4) can build on.
Labels: **Documented** (Seabrook disassembly/README), **Verified** (we checked against the real files),
**Observed** (review video, user screenshots), **Unknown**. We cannot watch the original ourselves; see the last section.

## Sources
- `docs/RESEARCH.md` §9 and §19, and `docs/FORMATS.md` (MAP marker bits, COLLDAT/TRIGDAT pages).
- `reference/seabrook-quarantine` (MIT): `disassembly/SKIPIT/src/functions/traffic/select_traffic_vehicle_sprite_parts.asm` (0x44D40);
  `unresolved/00044ee0_fun_00044ee0.asm` and `00045108_fun_00045108.asm` (the BODA layer drawers);
  `runtime/` `allocate_map_marker_actor`, `select_actor_scan_cell`, `scan_district_block_actor`, `place_actor_in_road_lane`,
  `actor_outside_activation_range`, `dispatch_player_actor_contact`, `initialize_map_mine`; `README.md` lines 149, 322–331, 523;
  `Qwebgpu/district-hazards.js` and `Qwebgpu/dos-assets.js:44-57` (where the scanner tables sit in the EXE).
- Game data in `C:\Games\Quarantine\Q`, read with `Quarantine.Formats` from a throwaway console project (outside the repo).
  EXE tables were read at file offset `0x7D600 + DS offset` (the mapping `dos-assets.js:3` uses).
- Review transcript: "Ross's Game Dungeon: Quarantine" (YouTube, user-supplied subtitles). `docs/BACKLOG.md` Q4/Q5/Q7.
  User screenshots `docs/screenshots/reference/image0003.png`, `image0004.png` (gitignored).

## What the original does

| Topic | Finding | Status |
|---|---|---|
| Actor pool | Actor records are 124 bytes (31 dwords at `DS:FC28`). A save holds 50. The contact dispatcher scans 20 active indices. | Documented |
| Activation | A 5-phase scanner (`0x25240`) samples one MAP cell on phases 0, 1 and 4. The cell is always **5 cells ahead** of the cab, in a 5-cell-wide strip across the heading. There are 4 headings, and the column comes from a 21-entry cycle that favours the centre. We read the offsets from the EXE: heading 0 gives `(-2..2, +5)`. | Documented + Verified (table values) |
| Retirement | An actor is dropped when it is more than ±5 cells from the cab on either axis. So everything lives in an 11×11-cell window. A cell is 512 units, which is 32 m at our 16 units/m, so the window is ±160 m. | Documented |
| What spawns | A MAP cell's marker (bits 10–15, values 1–63) indexes a 64-entry, 12-byte table at `DS:5D64`: an `u32` init callback, a lane selector `i16`, and two radii. Markers 1–3 are mines (callback `0x3C758`, selectors 0/1/2). Families share one callback and differ only by selector: 4–6, 7–9, 10–12, 13–18 (selectors 0, 1, 2, −1, −2, −3), 21–22, 25–26, 27–28, 29–30, 31–32. **Markers 60–63 share one callback**, and 46, 47, 49, 52, 56–59 have none. Only the mines' callback is named. | Verified (table dump); meanings Unknown |
| Wall guns | A second scan matches the block ID against the per-district list at `DS:60E8` (for example CITY `29,30,31,32`). It places a gun at a fixed edge offset. | Documented |
| Lane placement | Selector 0 centres the actor in its cell (256, 256). Selectors 1 and 2 use the COLLDAT class (1 or 2; any other value picks 1 or 2 at random) and the table at `DS:614C`. We read the table: class 1 → x = **156 or 356**, y = 256. Class 2 → y = **156 or 356**, x = 256. So every road cell has **two lanes, ±100 units (±6.25 m) either side of the centre line**. | Documented + Verified (values) |
| Traffic AI | Steering, path choice, speeds and spawn timing are **not recovered** by Seabrook (README:523). Seabrook says the original reacts when attacked. | Unknown |
| Behaviour toward the player | Many cars are hostile. They rear-end you within seconds, ram you, drop mines constantly, and sometimes shoot. Hitting a car makes you "ricochet" back like an air-hockey puck. Some drivers are slow, which causes "consecutive small traffic jams". Traffic is dense ("too many people on the road"). Surveillance blimps ("airships") drop things on you. | Observed (review) |
| Parked cab | Shots 3 and 4 (KCITY, near the spawn) show the same yellow cab (the `CAB1SPR` model) standing on the right-hand side of the road, seen from two headings. The radar shows 2–3 dots. | Observed (screenshots) |

## Vehicle sprites

Every vehicle bank stores **9 views: frame 0 = front, frame 4 = side profile, frame 8 = rear**, in 22.5° steps.
In frames 1–7 the vehicle's nose points to screen-right. The other 7 of the 16 directions are the same frames mirrored.
**Verified** by eye on CAB1SPR, 4X4SPR1, TARGSPR2, SPINSPR1 and BLIMSPR1, and from the frame-width curves of the rest (narrow → wide → narrow).
Seabrook's tracer code uses the same rule: `side = 0..15; flip = side > 8; image = f(min(side, 16 − side))` (`district-hazards.js`).
**Layout: linear** (clean as linear, noise as planar, checked by eye). `SprFile.KnownLayout` can add these names.

| Bank(s) | Frames | Views | What it is (by eye) |
|---|---|---|---|
| CAB1SPR | 9 | 9 | Checker-style taxi with a roof light. This is the parked cab in shots 3 and 4. |
| JITNSPR | 9 | 9 | Jitney (utility/forklift-like hauler) |
| 4X4SPR1 | **12** | 9 + 3 | Monster 4×4 with a roll bar. Frames 9–11 show the nose to the left (rear-¾, side, front-¾). This vehicle is probably asymmetric, so those three views must not be mirrored. Unknown. |
| FALCSPR, PUMTFR1, NOMTSPR | 9 each | 9 | Sports car, rounded coupe, armed buggy |
| RMBKSPR, YZBKSPR, CYCTSPR | 9 each | 9 | Hover bikes/cycles |
| MONSTSPR, CHOPSPR1, TARGSPR1 | 9 each | 9 | Large walker/hover craft, chopper-like flyer, flat hover craft |
| CUBVSPR1+2, BTANKER1+2 | 7+2 | 9 | Box van and tanker truck. A view set is split across two files; concatenate them. |
| BLIMSPR1+2 | 5+4 | 9 | Surveillance blimp (BACKLOG Q7) |
| SPINSPR1 + SPINSPR2[0] | 8+1 | 9 | Spiky hover attacker. SPINSPR2 frames 1–8 are small debris/particle sprites. |
| SHAD8DK | 9 | 9 | Dark ground shadow, one per view (probably drawn under vehicles) |
| TARGSPR2 | 9 | 9 | Wall/roof gun turret (not a vehicle) |
| WHEELSPR | 7 | — | Cockpit steering wheel, 140×47, **planar** (not a vehicle) |
| PEDH1–4, PEDK1–3, PEDL1–3 | 34 each | — | Pedestrians (step 09). Identical size tables. |

**BODA is not traffic.** This corrects Seabrook's label and our RESEARCH §19.
- `BODA1..102.SPR` each hold **4 frames = 4 body types** (slim woman, man, heavy woman, heavy man), 32–52 px wide and up to 138 px tall. They are not view angles.
- They are **planar** (verified by eye: BODA1 is clean only when deplanarised).
- They are layered character figures: BODA1 is the bare body, and the other files are heads, hair, clothing and accessories.
- They are drawn only by 2D screens: `show_city_map` (0x50D80, 0x50DEA, 0x5143D), `game_main` (0x103A7), `0x11198` and `0x2AF8E`. Most likely this is the passenger/fare figure.
- The layering rule, from the asm (the reads are `dword >> 16`, so each field is the word 2 bytes higher). The format string at `DS:2EA8` is `boda%d`:
  - body type = `rand % 4` (the frame used in every layer)
  - layer order: `BODA1`, then `BODA2+rand%16`, `BODA18+rand%45`, `BODA63+rand%14`*, `BODA77+rand%6`*, `BODA83+rand%13`*, `BODA96+rand%7`
  - The starred layers are skipped when their selector is −1. Ranges total exactly 1+16+45+14+6+13+7 = **102 files**.
- `sassy version` (flag `DS:29150`) picks one of four patterns that drop some clothing layers or limit layer 4 to BODA74–76. In other words, it is an undress easter egg, not traffic variety.
- The layer pixel offsets are passed to the draw routine `0x23361` and are not decoded.

**Recommendation for `DirectionalBillboard`:**
- Use 16 directions from 9 frames.
- `rel` = the angle from the vehicle's forward axis to the camera, in degrees, wrapped to 0–360 (0 = the camera is in front of the car).
- `side = round(rel / 22.5) mod 16`; `frame = min(side, 16 − side)`; `flipX = side > 8`.
- Whether `side` grows clockwise or counter-clockwise has to be checked once by eye (nose-right on frames 1–7 fixes it).
- Bottom-align each frame (heights differ by a few pixels).
- Support concatenated banks and a per-bank "no-mirror extra frames" override for 4X4SPR1.

## Lane and road data (all Verified against the real files)

COLLDAT holds values 0–17 and TRIGDAT holds 0–3, in 5 pages (CITY, KCITY, PCITY, JCITY, WCITY). SCITY has no page.
**COLLDAT is a road-piece type per block**, consistent in every district. Block IDs 1–23 repeat the same pattern everywhere (1→1, 2→2, 3→3, 4–7→4–7, 8–11→8–11, 12/13→1, 14/15→2, 16–19→8–11, 20–23→4–7):

| COLLDAT | Meaning (from the coloured map render and the lane table) | Cells (CITY / KCITY / WCITY) |
|---|---|---|
| 1 | Straight road along the map Y axis (lanes split in X) | 473 / 835 / 872 |
| 2 | Straight road along the X axis (lanes split in Y) | 1278 / 1894 / 1461 |
| 3 | 4-way crossing | 32 / 99 / 83 |
| 4–7 | Corners (four orientations) | ~150 / ~160 / ~90 |
| 8–11 | T-junctions (four orientations) | ~170 / ~330 / ~150 |
| 12 | Open, non-road ground (plazas, lots, water) | 720 / 351 / 1392 |
| 13 | Building blocks | 1683 / 8110 / 6048 |
| 14–17 | District extras: PCITY parkland (14 = 5936 cells), WCITY 16 (piers?) | — |

The rendered map (red = 1, green = 2, yellow = corners, cyan = T, blue = crossing) shows a clean, connected street grid.
Many road blocks also have walls (kerbs, barriers), so "floor-only block" is **not** a usable road test. COLLDAT is.

**TRIGDAT** (0–3) is still unknown.
- Each junction type exists as two blocks: one with TRIGDAT 1 and no walls, and one with TRIGDAT 0 and walls.
- Straights 1, 2 and 12–15 have values 2 or 3.
- The 3 in CITY/KCITY marks a large open block.
- It is not lane data. One guess is a floor/trigger class.

**Markers vs. roads.** Marker cells lie on road pieces (COLLDAT 1–11) far more than chance would give:

| District | Marker cells | On road | Road share of the map | Marker 60 on road |
|---|---|---|---|---|
| CITY | 914 | 74% | 46% | 162/167 |
| KCITY | 1575 | 82% | 27% | 234/250 |
| WCITY | 1606 | 79% | ~23% | 224/244 |
| JCITY | 1346 | 55% | ~25% | 111/127 |
| PCITY | 1080 | 36% (most are on parkland, class 14) | ~9% | 129/162 |

Marker 60 is the most common value everywhere, sits on road 87–97% of the time, and shares its callback with 61–63.
It is the best candidate for a traffic/fare/pedestrian spawn point, but its handler (object offset `0xE62C`) is not decoded.
Markers 42 and 44–45 are common on class 12 (open ground).

**Auto-classifier recommendation:**
- Road = COLLDAT page[blockId] ∈ 1..11. This is the most reliable signal: it is exact, per block, and agrees with the lane table.
- The direction comes from the value: 1 → Y axis, 2 → X axis.
- For corners and T-junctions, get the exits from which of the 4 neighbours are road cells, rather than hard-coding the 4–7 / 8–11 orientation. This is cheap and robust.
- Lanes are at cell centre ±100 units (±6.25 m).
- SCITY has no data. Spawn no traffic there (it is the Underground) unless the user wants it.
- Use marker 60 cells as optional spawn hints only.

## Path data verdict

**There is no real path or node data.**
- No file holds a waypoint list, graph or spline.
- The DATs are per-block tables (COLLDAT, TRIGDAT) or bay records (BAY: position and type only).
- MAP markers are per-cell spawn IDs.
- The EXE tables we read are scan offsets, lane offsets and gun blocks.
- The wayfinder (`get_wayfinder_cell_delta`) works from cell deltas.

The road network is **implicit**: COLLDAT piece types on the MAP grid form a graph of cells with known exits.
Our traffic should build that graph at import time and route on it.

## Recommendations for steps 2–4
- **Handedness:** there is no evidence in the code. The lane table is symmetric, and which lane a car uses is not decoded. The only hint is weak: the stationary cab in shots 3–4 is on the right.
  - Default to **right-hand traffic**: lane at +100 units to the right of the travel direction.
  - Make it a setting, since it costs one sign flip.
- **Activation:** use the original's model as our "Original" baseline: spawn about 5 cells (160 m) ahead and despawn beyond about 6 cells.
  - With unlimited draw distance, cars popping in at 160 m would be visible.
  - Make the radii settings (default spawn 200–300 m, outside fog/haze where possible) and keep the per-road-cell density constant.
- **Density (BACKLOG Q5):**
  - Original: up to 20 actors in the 11×11 window, shared with mines, guns and pedestrians. About **1 car per 3 road cells**, cap 20 vehicles near the player.
  - Calm: about **1 per 8 road cells**, cap 8.
  - Both are our design, tuned by eye.
- **Aggression (BACKLOG Q4):**
  - Original: tailgate and ram, occasional mine drop and shots, plus a 10–20% share of "slow drivers" that cause queues.
  - Calm (default for an ambient city): keep the distance, brake behind the player, no weapons.
  - Contact uses our existing 25% bounce (Q1).
- **Speeds:** the cab's top speed is 68 m/s (4.25 cells/s).
  - Normal cruise 18–25 m/s (about 30–35%, which lets the player overtake easily).
  - Slow drivers 8–12 m/s.
  - Corners at ≤ 8 m/s, with turns as arcs within the cell (radius ≈ 16 m ± lane offset).
  - Blimps: 5–8 m/s at 40–60 m altitude, ignoring roads (Q7).
- **Vehicle mix:** draw from the 14 ground banks above plus CAB1SPR, scaled from sprite pixels using the same factor as placements. Leave out TARGSPR2, WHEELSPR, BODA and SPINSPR2's debris frames.

## Open questions for the user (check by eye with `tools/run_original.bat`)
1. Do cars drive on the **right or left**? Do two cars ever pass each other in opposite directions in one road cell?
2. Do moving cars turn at junctions, or only go straight? Do they stop for anything (other cars, the player, lights)?
3. Roughly how many cars are visible at once on a KCITY straight? Do they appear about 5 cells ahead (pop-in), or come from behind too?
4. Is the yellow cab in shots 3–4 ever moving, or is it always parked (a marker-60 actor?)?
5. **Colour:** our renders of CAB1SPR and 4X4SPR1 come out **teal** with both FLOOR.IMG and KFLOOR.IMG palettes, but the cab is yellow in game.
   - **Main checked (2026-11-24):** the CAB.IMG palette makes no difference. It is near-identical to FLOOR.IMG on every index the sprite uses (e.g. 148 = (4,160,132), 154 = (0,92,92)).
   - So the body is a recolourable teal ramp that the game remaps per vehicle when drawing. The remap table hasn't been found (probably in SKIPIT.EXE; optional step 11).
   - **Our approach (step 08):** remap the teal ramp ourselves. Yellow for cab sprites (`CAB1SPR`), random ramps from the palette for other cars. Marked as our design, not the original's.
6. Mirroring: when a car drives toward you and then away, does the nose point the way the 9-frame rule predicts? Does the 4×4 look different on its left and right sides?
7. What do blimps drop, and do they follow streets?
8. Where do you see the **BODA figure** (passenger pick-up screen, map screen)? Do its colours look "thermal" (green/orange) in game, as they do with the floor palettes?

## Lane graph results (S08-T02, `Formats/Traffic.cs`)
- Masks: straights (1, 2) ask for links along their axis only; other road pieces ask for all four sides. Two road neighbours link if either one asks, which keeps mislabelled district blocks connected (see FORMATS.md 5c). The piece → mask decode is in FORMATS.md.
- Right-hand lanes at ±100 units (`LaneGraph.LaneOffset`), with a `leftHand` option. U-turns only at dead ends.

| District | Nodes | Edges | Largest strongly connected share | Why it's lower |
|---|---:|---:|---:|---|
| CITY | 4740 | 7130 | 97.9% | |
| KCITY | 7254 | 9819 | 99.0% | |
| PCITY | 1846 | 2008 | 62.8% | the street networks only touch across parkland (COLLDAT 14) |
| JCITY | 4134 | 5171 | 90.0% | an estate (top left) and an east strip are cut off by open ground |
| WCITY | 5522 | 6992 | 94.2% | |
| SCITY | 0 | 0 | no COLLDAT page, so no traffic | |

Traffic should spawn per strongly connected island, so cars on a small island loop around it rather than getting stuck.

## Unity traffic as built (S08-T03)
- **Sprites:** 16 directions from 9 views plus mirroring (`DirectionalBillboard`), checked by eye in a 16-angle grid. 4X4SPR1 sides 10/12/14 use its unmirrored frames 9–11.
- **Scale:** 78/136 engine units per sprite pixel. CAB1SPR's 136-px side view equals the cab's 78-unit length, so the cab is 4.88 m long. The same factor applies to every vehicle. Blimps are drawn at 4×.
- **Colour (our design):** the teal ramp is palette 144–159 (the same in all districts). Cabs map to the yellow ramp 1–15; other vehicles get a random ramp from teal, red 96–111, blue 112–127, cream 160–175, grey, or tan 128–143.
- **AI ("Calm"):**
  - Speeds: cruise 18–25 m/s, 15% slow drivers at 8–12 m/s, turns at 8 m/s.
  - Following: path look-ahead plus a sensor; cars stop behind the player and never ram.
  - Junctions: per-edge reservations with three anti-deadlock rules (first in lane, don't block the box, re-route after 4 s). A car stuck for more than 8 s respawns.
- **Spawning:** density × road cells, capped at 150, out of view. Only islands of 40 or more nodes get cars, in proportion to their size, and cars stay on their island. Pooled.
- **Blimps:** 2 per district, at 40–60 m.
- **Soak (10 simulated min per district, re-run by main):** 0 off-road, 0 overlaps, stuck respawns 5–30 per district (never over 5%/min).
  - About 7% of CITY cars float above or below ramps, because lane height is interpolated linearly between nodes (logged as information, not a failure).
