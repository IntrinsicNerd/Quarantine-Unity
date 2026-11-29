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
| What spawns | A MAP cell's marker (bits 10–15, values 1–63) indexes a 64-entry, 12-byte table at `DS:5D64`: an `u32` init callback, a lane selector `i16`, and two radii. Markers 1–3 are mines (callback `0x4C758`, selectors 0/1/2; every raw callback in the file is 0x10000 lower than the run-time address, see `docs/DECOMP_LOG.md`). Families share one callback and differ only by selector: 4–6, 7–9, 10–12, 13–18 (selectors 0, 1, 2, −1, −2, −3), 21–22, 25–26, 27–28, 29–30, 31–32. **Markers 60–63 share one callback**, and 46, 47, 49, 52, 56–59 have none. Only the mines' callback is named. | Verified (table dump); meanings Unknown |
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
- **Layer placement (Verified from the asm, step 17):** `0x44EE0` passes the same x and y to `blit_transparent_map_sprite` (`0x23361`) for all 7 layers, with the frame number (= body type) packed above the row. So every layer is drawn at **one top-left**, index 0 transparent; the files are cut so that this lines up (checked by eye on 6 figures: heads, hair, tops, trousers, jackets and shoes sit right). With the map palette (the screen that draws them) the colours are natural skin and clothing, not thermal.
- The normal path always draws all 7 layers; only the "sassy" patterns set some selectors to −1.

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
| 14–17 | District extras: PCITY parkland (14 = 5936 cells, 15 and 17 smaller patches). **16 = water** (2026-11-28): it exists only in PCITY (400 cells: the central lake and the north–south river) and WCITY (1327: the harbour channel, crossed by road cells = bridges and piers), the two districts the sources say you can drown in. | — |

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

## Hostile drivers (step 15, S15-T01, our design)
- **Settings → Gameplay:** Traffic aggression Calm (default) / Original, Hostile drivers 10/30/50/100% (default 30%), Hazards Auto / Off / Mines only / Mines + guns. All switch live: a change of aggression or share re-rolls every live car's hostile flag (own RNG, so Calm consumes exactly the step 08 random sequence and behaves as before).
- **Per car:** in Original each spawn is hostile with probability `hostileShare`. The slow drivers (15%) are unchanged and can be hostile too.
- **Within 120 m of the cab (`chaseRadius`), same floor level:**
  - Cab ahead: cruise up to 32 m/s (`chaseSpeed`; turns, junctions, other cars and peds still limit it), skip the "brake behind the player" rule, and slide sideways toward the cab's line. Contact goes through the step 13 path (`RearEndCheck` → `cab.ReportImpact` → CabDamage, cab shoved). Alongside, the slide speeds up to 8 m/s and a sideways contact is a side ram (normal = the car's side). After any hit the car backs off for 1.5–4 s (normal following).
  - Cab behind, closer than 25 m and following: cut into its path and slow to 60% of the cab's speed. While the cab is behind, drop a mine every 4–12 s, 1 m behind the car's tail.
- **Lanes only:** the car never leaves its lane edge; the sideways offset is at most 3.5 m and is cut short when the body would leave a road cell or meet a wall (same ray test as the step 13 knock).
- **Mine contract:** `TrafficSystem.MineDropped` (static `event Action<Vector3>`, floor position) is raised only when `GameSettings.EffectiveHazards != Off`; HazardSystem subscribes and places the mine. `TrafficSystem.MinesDropped` and `HostileHits` count them.
- **Test:** `HostileTest.SoakBatch` (10 min per district, Original then Calm, cab scripted along the lanes at 20 m/s).

## Pedestrians (step 09, S09-T01)

### PED sprite banks (Verified by eye, renders outside the repo)
**Correction to the bank table above:** the PED files are *not* 34 frames each. Per series, file 1 has 34 frames, file 2 has 31 and
file 3 has 32 (PEDH also has a 10-frame PEDH4). Sizes match across series file-for-file. **Layout: linear** (planar is noise).
The EXE loads them in the vehicle-bank name list (`pedh1..4`, `pedk1..3`, `pedl1..3`; SKIPIT data at raw 0x7F78E); which district
uses which series is not decoded. Seabrook has no ped code (README:523; the disassembly only has the file names).

Read a series as one list `PEDx1 + PEDx2 + PEDx3` (97 frames):

| Joined frames | File frames | Content |
|---|---|---|
| 0–15 | x1 0–15 | **Walker A** (hooded man, teal jacket): 2 walk phases × 8 views. Frame = phase·8 + view; view 0 faces the camera and the views turn clockwise seen from above (view 2 = walking screen-right, 4 = back, 6 = walking screen-left). |
| 16–33 | x1 16–33 | Walker A actions, front view only: 16 aims (camera/gun at face), 17 gun raised, 18–21 shot/blown down to a corpse, 22 hands up, 23 arms out (startled), 24 and 29 cower, 25–26 waves (side-on), 27 scratching head, 28 throws (molotov?), 30 doubled over, 31 standing, 32 hands on hips (idle), 33 squatting. |
| 34–49 | x2 0–15 | Front-only character poses: several distinct people standing and waving (e.g. 35–36, 38–39, 44–45, 48–49), two armed men (34, 40–41), long coats (42, 46). Probably fares and special characters. |
| 50–65 | x2 16–30, x3 0 | **Walker B** (long hair, teal T-shirt): 2 phases × 8 views, same order as A. |
| 66–76 | x3 1–11 | Front waving pairs: B-like man 66–67, walker A 68–69, walker A hands on hips 70, black "jumper" silhouettes 71–72 (falling/flailing: the roof jumpers in BACKLOG Q6?), gas-mask man 73, "Q"-shirt man 74, woman waving 75–76. |
| 77–82 | x3 12–17 | Gib burst and flying debris (run over). |
| 83 | x3 18 | Ground shadow ellipse (22×4). |
| 84–90 | x3 19–25 | A figure climbing up out of the ground (a manhole/hatch?). |
| 91–96 | x3 26–31 | Burning person standing (2), burning on the ground (2), charred corpse, and three spark/flash stars. |
| PEDH4 0–9 | | A 10-frame body explosion (blood and bones). |

- **Walk cycle: 2 frames per view, 8 views, no mirroring.** There is no separate run cycle; fleeing peds use the walk frames faster.
- **Idle:** A has front-only idle poses (31, 32/70). **Hail/wave:** yes (66–69 front, 25–26 side). **Flee:** no dedicated frame (cower 24/29 is front-only). **Death:** 18–21, gibs, burning, PEDH4.
- **Series:** K and L are the same poses redrawn: L1 recolours A's black trousers to the blue ramp (73–79 → 121–127); K1 adds a long coat and changes 21 of 31 frames of file 2. File 3 is shared (L3 = H3 byte for byte; K3 differs in 2 frames). Wardrobe variety, not different animations.
- Clothes use the same **teal ramp 144–159** as the vehicles, so we recolour them with the vehicle ramps (our design).
- **Height:** a walk frame is ~57 px including a 2–3 px shadow. At the vehicle factor (78/136 units per pixel) that is **2.0 m**, so a ped would stand taller than the 1.7 m cab. We default `pedScale = 0.85` (≈ **1.74 m**) in TrafficTuning. Which one the original used is unknown: check by eye.

### Walkways: `SidewalkGraph` (Formats/Sidewalk.cs)
- **Why a graph, not a NavMesh:** the same pattern as the lane graph (built from COLLDAT + MAP, no baking step, no Unity dependency), testable in xUnit against the real data, cheap to query, and peds can't leave it, so "never walk into a wall" is a property of the graph.
- **Where the pavement is (Verified on KCITY road blocks):** road floors are **flat**; there is no raised kerb floor. A road block has floor strips at cell-local 0/64–128 (pavement), 128–384 (roadway) and 384–448/512 (pavement), each a separate floor polygon, with facades at 64 and 448 (or at the cell edge). So the walk lines sit at **±160 units from the centre line** (the pavement's middle, 2 m from a facade). ±200 would be 0.5 m from the facades and fail the 1 m wall clearance.
- **Build:** per road cell, four corner nodes at (±160, ±160). An open side links its two corners to boundary nodes shared with the next cell; a closed side links its two corners along the kerb; at junctions (3+ open sides) each open side's two corners are linked across the road as a **crosswalk**. Open ground (COLLDAT 12) gets a node per cell centre, linked to open neighbours and to the facing kerb corners of road neighbours.
- **Validation:** every node needs an upward floor and ≥ 1 m (16 units) to any wall that blocks a standing person (reaches below 2 m above the floor and rises > 4 units). Edges are sampled every 8 units with the same tests, plus the floor within 4 units of the straight line between the end heights (no steps, ledges or water edges). Failures are dropped and the graph renumbered.
- **SCITY:** no COLLDAT page, so **no walkways and no peds** (it is the Underground; a graph over its open floor would need its own road/floor classification). Our choice.

| District | Nodes | Edges | Crosswalks | Dropped nodes / edges | Components | Largest | In components ≥ 40 nodes (spawnable) |
|---|---:|---:|---:|---:|---:|---:|---:|
| CITY | 13510 | 15086 | 1747 | 358 / 2270 | 909 | 85.1% | 87.9% |
| KCITY | 19530 | 21291 | 1649 | 1371 / 2130 | 181 | 94.2% | 98.3% |
| PCITY | 5481 | 5602 | 150 | 28 / 56 | 41 | 34.6% | 95.6% |
| JCITY | 12951 | 14924 | 743 | 576 / 1278 | 333 | 82.6% | 94.2% |
| WCITY | 17344 | 19394 | 1134 | 206 / 629 | 364 | 81.5% | 89.7% |
| SCITY | 0 | 0 | 0 | — | — | — | — |

PCITY's walkways split like its roads (the street networks only meet across parkland, COLLDAT 14, which we don't walk on).

### Behaviour (Unity `PedestrianSystem`, our design)
- **Wander:** node to node at 1.4 ± 0.2 m/s; at each node a random next edge (no U-turns except at dead ends), a crosswalk with weight 0.35, a 10% chance to stand 2–6 s. Walk frames change every 0.8 m walked, so the cycle follows the speed.
- **Crossing:** a ped only steps onto a crosswalk when no car is within 30 m of it; otherwise it waits at the kerb (gives up after 10 s and walks on).
- **Flee:** when the cab is within 15 m and moving faster than 10 m/s (speed from its motion), the ped turns round if it was walking toward the cab and runs at 4 m/s, choosing at each node the edge pointing most directly away. It stays on the graph, so it can't run into a wall; it skips crosswalks with cars near. Lasts 3 s after the threat.
- **Hailers:** 6% of peds spawned at a kerb node stand there 15–40 s playing a front-only waving pair (A: 68–69, B: 66–67), then walk on.
- **Cars:** every car checks a 1.6 m-wide corridor ahead against a 16 m spatial grid of peds and brakes to stop 2.5 m short (`TrafficSystem.Drive`, stuck cause 4 = ped).
- **Hits (step 14, `PedHits.cs`, our design unless noted):** no colliders; each tick every live ped is tested against the cab's swept footprint (its body as a capsule from last tick's position to this one, within the body's height band), speed from the cab's motion. Under **8 m/s** (~29 km/h; 3 m/s before the user playtest, which made slow bumps nearly impossible) the ped is pushed 0.6 m along its walkway away from the cab, shows the startled frame (23; the cower frame 24 read as a corpse) for 0.6 s, then flees from the cab. **8–20 m/s:** death frames **18–21** at 8 fps, then 21 stays on the floor. **Over 20 m/s:** the gib burst **77–82** or the **PEDH4** explosion (50/50, 12 fps), then only the splat. Walker B has no action frames, so it borrows A's (in its own wardrobe colours). All of these are front-only and shown from every angle (no view selection, never mirrored). Each death plays a random `AARGH1–3.VOC` at the body and makes every ped within **20 m** flee (the flee code above). Splat: a vertex-coloured irregular blob (1.1–1.7 m) in two of the district palette's dark reds, 5 cm above the floor; no new art. Corpses and splats are pooled, **cap 30** (the oldest is recycled), and shrink away over the last second after `corpseSeconds` (default 60 s; the sprite shaders are alpha-cut, so no translucent fade). Settings: Pedestrian hits on/off (off = pass through), Gore Full/Reduced (Reduced = frame 21 only, no fall, gibs or splat). Cars don't sense corpses and still never hit live peds. F3 HUD: killed/shoved/corpses. Moves faster than 120 m/s are teleports (respawn, district switch): no hits and no flee.
- **Not done (out of scope or no data):** psychos/combat, roof jumpers, the climbing-out figure, jaywalking mid-block, the 34–49 character poses, burning peds (91–95).
- **Spawning:** like traffic: target = density (default 0.05 per walkway node) × spawnable nodes within the radius (default 250 m), capped (150); spawned out of view and ≥ 30 m from the camera, pooled; live toggle, density/radius/max in the settings menu; F3 HUD line.

## Original AI (step 11 RE, for the "Original" profile)

Read from `SKIPIT.EXE` in Ghidra. The addresses, field layout and evidence are in `docs/DECOMP_LOG.md` (2026-11-26). Units: 512 per MAP cell; headings in degrees with **0 = +y, 90 = +x** (Likely). **A speed value v moves 12·v units per second** (`0x10844`; 16 units = 1 m, so cruise 20 = 15 m/s and a walker's 3 = 2.25 m/s). The game's timer tables count in 1/12 s. Some rules count raw frames (noted below); the original's frame rate is Unknown. Confidence: **V** = Verified in code, **L** = Likely.

**Spawning and despawning**
- One spawn attempt per 5 frames for cars and one for pedestrians. **V**
- **Cars:**
  - The cap is **10** (actor slots 0–9). **V**
  - A car spawns **5 road cells** from the player, found by walking the road graph from the player's cell. Successive attempts rotate through N/E/S/W. **V**
  - The target cell needs **TRIGDAT = 1 or 3** and no actor within 384 units. **V**
  - It spawns heading toward the player, in its lane (below). **L**
- **Pedestrians:**
  - The cap is 10 (slots 10–19), shared with MAP-marker actors. **V**
  - A ped spawns **4–5 road cells** ahead along the player's heading, on a cell with **TRIGDAT = 2 or 3**. **V**
  - Mix: ⅓ standing figure, ⅓ walker, ⅓ armed thug. PCITY has no walkers (thugs instead). **V**
- **Despawn:** an actor is removed when it is ≥ **6 cells** from the player on either axis (wrecks: ≥ 4). **V** Its marker cell can spawn again afterwards. **V**
- TRIGDAT.DAT, per district row of 128 block IDs, is the spawn class: **0 none, 1 cars, 2 pedestrians, 3 both**. **V**

**Car driving**
- **Lanes:** one lane per direction, **80 units (5 m) right of the centre line** when y points south on the city map:

  | Heading | Lane line |
  |---|---|
  | +y | x = 176 |
  | −y | x = 336 |
  | +x | y = 336 |
  | −x | y = 176 |

  - The side is fixed relative to travel. **V** for the numbers. **L** for "right": it depends on the y axis pointing south, which isn't checked by eye. If the original shows cars on the left, flip the sign.
  - On some KCITY blocks, cars change lanes at random. **V**
- **Route choice** by COLLDAT road class, per cell: **V**
  - **Straights:** keep going.
  - **Corners:** take the only exit.
  - **T-junctions:** a random exit.
  - **Crossroads:** half the cars **brake to a stop in the junction, then drive on**; the others take a random exit (left, right or straight, a third each). A 60-frame cooldown stops the car deciding again in the same junction. The turn starts 164 units into the cell, as an arc.
  - **Open areas:** wander, turning around when blocked.
  - **Non-road:** the car crashes.
- **Speed:**
  - Each kind has a cruise speed, acceleration and deceleration in **ENEMY.ENC**, per district. **V**
  - Typical cruise values are 10–40 (CAB1SPR in CITY: 18–22) plus rand(0–7); accel 1–8 and decel 8 per frame. **V**
  - So the CAB1SPR kind in CITY cruises at 18–29 × 12 = 216–348 units/s = **13.5–21.8 m/s**. **V**
  - Acceleration and deceleration are per frame, so they depend on the Unknown frame rate (port: `TrafficTuning.originalFrameRate`, default 20). Verified 2026-11-28: speeds and timers scale with the measured fps, but these and the other raw-frame rules (DECOMP_LOG "follow-up 8–11", item 11) don't.
- **Following:** a car looks 48–512 units ahead within ±32 laterally:
  - if the car ahead is slower, it **overtakes** (changes lane);
  - if the car ahead is stopped or wrecked, a 1-in-4 chance per frame to turn off (L).
  - There is no braking queue as such. **V/L**
- **Probe:** a car checks 224 units ahead; if the next block is not road, it turns. **V**
- **Horn:** when the player is right in front or behind and either is fast. **V**
- **Vehicle kinds per district** (ENEMY.ENC, sprite bank by type; **L**):

  | District | Vehicle banks |
  |---|---|
  | CITY | CAB1SPR, BTANKER, CYCTSPR, CYCTWIN, MAKOCAM, YZBKSPR, BLIMSPR |
  | KCITY | CAB1SPR, PUMTFR1, CYCTSPR, CYCTWIN, COMPSPR, FALCSPR, BLIMSPR |
  | PCITY | MONSTSPR, RMBKSPR, YZBKSPR; 4X4SPR1 and OFF2 off-road only; SPINSPR never as traffic |
  | JCITY | CAB1SPR, NOMTSPR, CHOPSPR1, BOSSGUY, SPINSPR, MAKOCAM |
  | WCITY | BLIMSPR, TARGSPR, CUBVSPR, JITNSPR, RMBKSPR, CHOPSPR1 |

  The spawner cycles through the kinds in order. Some kinds are limited to road or off-road cells.
- **Parked cars:** MAP marker 34 places a stationary vehicle aligned with the road (the parked cab in shots 3–4), and 35 a stopped one at a random angle. **L**
- **Aggression:** decoded; see "Original weapons" below. The review's "rams you, drops mines" is confirmed: CYCTSPR-type cars ram from behind and drop rear weapons when ahead, and most armed cars fire when they're head-on or right behind you. **V**

**Pedestrians**
- **Walkers (type 7):**
  - Speed 3; they walk the road graph like cars, but on the **sidewalk lines ±160 from the centre** (±112 on narrow blocks). **V**
  - At corners and junctions they turn as the road does. **V**
  - Random turns of ±30–89° on a timer. **V**
  - On straights, a **1/128 chance per frame to cross to the other sidewalk**, then carry on. **L**
  - They die in one hit. **V**
- **Standing figures (type 4):** stand still and animate. **L**
- **Armed thugs (type 8):**
  - Speed 4. **V**
  - When the player is 64–480 units in front and within 192 laterally, they throw a grenade (1 in 8) or shoot, then wait a cooldown. **L**
  - Some are **dropped from above** by spawner markers 37 and 40, then turn to face the player. **L**
- **Waiting fares** (markers 60–63): hail animation; the fare starts when the cab enters that cell. **V**
- **Sprite banks:**
  - CITY, KCITY, SCITY: PEDH1–4.
  - PCITY, WCITY: PEDK1–3 + PEDH4 + HOVRSET.
  - JCITY: PEDL1–3 + PEDH4 + SLUMLORD.
  - Walkers use the 2nd bank, thugs the 1st. **V**

**MAP markers:** the full list of what each marker spawns is in `docs/DECOMP_LOG.md`. In short:
- 1–30: mines and road hazards, with combinations from 19 up;
- 31–35: wrecks and parked or stopped vehicles;
- 36–45: gunners, spawners, turrets, thugs, standing figures, flyers;
- 48–55: flyers and turrets;
- 60–63: fares.

## Hazards (step 15, S15-T02)
Code: `Formats/Hazards.cs` (`HazardTables`), Unity `Runtime/Traffic/HazardSystem.cs` (on the Player; `PlayerRig.Awake` adds it like `CabDamage`, so the prefab is unchanged and a district switch destroys it with the Player). Test: `Editor/HazardTest.cs`. Tables are in `docs/FORMATS.md` (MAP marker bits, Wall guns).
- **Window (as the original):** a mine or gun is live only while its cell is within ±5 cells of the cab's cell (the 11×11 actor window, `actor_outside_activation_range`). Our scan is simpler than the original's five-phase sampler (`0x25240`, 5 cells ahead by heading): whenever the cab changes cell we retire everything outside the window and spawn every marker 1–3 / gun cell inside it. *Shortcut: no 20-actor cap (the original shares 20 slots between mines and guns); our pool is bounded by the window instead.*
- **Mines (Verified tables):** markers 1–3, selector 0 = cell centre, 1/2 = the DS:614C lane positions for the cell's COLLDAT class (1 or 2; other classes pick 1 or 2 at random), i.e. ±100 units (±6.25 m) either side of the centre line, the same offset as `LaneGraph.LaneOffset`. Floor height from `DistrictMesh.SupportZ`. Contact box ±42 units (2.6 m) and a 20-unit (1.25 m) height band, as `district-hazards.js:46`: hopping over a mine avoids it. On contact: damage, `EXPLO.SPR` at 15 fps 4 m ahead of the nose (the cab is the camera, as `CabDamage`'s wreck blast) and `EXPLO1/2.VOC`; the mine is consumed until its cell leaves and re-enters the window.
- **Mine damage (Documented source, our scale):** `ENEMY.ENC` word 198 + 10·district (40/30/40/50/60/8 points) ÷ SB's 400-point cab health → 10 / 7.5 / 10 / 12.5 / 15 / 2 % of integrity, times the durability setting, through `CabDamage.ApplyDamage`.
- **Dropped mines:** `HazardSystem.DropMine(Vector3)` (subscribed to `TrafficSystem.MineDropped`). Same object; retired outside the window; at most 20 dropped mines live (oldest recycled).
- **Wall guns (Verified block lists, Documented offsets):** a block in the district's DS:60E8 list gets a turret at its slot's edge offset, standing on the floor, resting toward the cell interior. **Our design:** it turns (120°/s) toward the cab within **80 m** (2.5 cells), and with line of sight (a linecast against the district) fires a tracer every 0.6 s (hits closer than 11 m to the muzzle are ignored: gun blocks wrap the gun in low walls, and the original skips the wall test for a tracer's first 3 ticks = 180 units); 35% are aimed at the cab (1% integrity at multiplier 1 on arrival), the rest land 3–6 m off. Tracers fly at 120 m/s. Fire sound `HOODGUN.VOC` (our pick). The original's guns sweep a fixed 17-step pattern and fire straight along their heading (`0x4D4A0`, SB `district-hazards.js:57-77`); we don't copy that.
- **Settings:** `GameSettings.EffectiveHazards` is read every tick: Off releases everything, Mines releases guns.

### Hazard sprites (picked by eye; renders outside the repo)
| Bank | What it shows | Used for |
|---|---|---|
| `MINE1.SPR` (3 frames, 88×25) | a flat grey disc mine, three near-identical frames | **mines** (6 fps cycle, front-only). Same disc as `CITYOBJ.SPR` frame 12, which SB's disassembly-based renderer draws for mines. 0.5 engine units per pixel (SB's mine quad scale) → 2.75 m wide. |
| `EMINES.SPR` (8) | 0–4 a green spiked star tumbling; 5–7 a flat drum with red lights | not used (probably enemy/vehicle-dropped weapons) |
| `MINE2.SPR` (5) | a spiked ball with blue tentacles | not used (a floating mine?) |
| `MINE3.SPR` (5) | the same green star as EMINES 0–4 | not used |
| `MINE4.SPR` (20) | a chrome wheel/disc turning | not used |
| `TARGSPR2.SPR` (9 views) | a teal/grey twin-barrel turret on a base, front (0) to rear (8) | **wall guns** (as the step prompt asks), directional like the cars, 0.75 units/px (SB's gun quad scale). SB draws `CITYGUN.SPR` frame 0 (a pole turret) instead; see FORMATS.md open question 9. |
| `ETRACERS.SPR` (4) | a fire ball: round (head-on) to long (side-on) | **tracers**, 9 views 0,1,2,3,3,3,2,1,0 as SB picks them |
| `EXPLO.SPR` | fire burst | **mine explosion**, 1 unit/px (our scale) |

## AI profiles (step 22)
Settings **Car AI** and **Pedestrian AI** (`GameSettings.carAi`/`pedAi`), each Calm / Original / Smart / Gentle. The step 15 "Traffic aggression" setting migrated to Car AI (a saved Original becomes Car AI Original). Smart and Gentle are our design. Each profile is a data object (`Runtime/Traffic/AiProfiles.cs`: `CarAiProfile`, `PedAiProfile`) read every tick by the shared `TrafficSystem`/`PedestrianSystem` code. There are no forked copies of the lane or walkway logic, and every profile keeps the shared safety rules (junction reservations, the following brake, braking for peds, wall checks).

**Built: Calm** (unchanged, the step 08/09 AI) **and Original** (the step 11 decode, rules in `Formats/OriginalAi.cs`):

| | Calm | Original |
|---|---|---|
| Spawning | Density × radius around the camera, out of view | At most **10 cars / 10 peds**. Cars spawn 5 road cells from the cab, every other try along its heading, the rest N/E/S/W in turn, on TRIGDAT car blocks, heading toward the cab. Peds spawn 4–5 road cells ahead on TRIGDAT ped blocks. One try each per 5 original frames. Actors are retired at **6 cells**. Pop-in at about 160 m is the original's behaviour. |
| Vehicle mix and speeds | Uniform over our banks, 30% cabs; cruise 18–25 m/s | ENEMY.ENC kinds per district, in round-robin order. Cruise (+ rand 0–7) × 12 units/s; per-kind accel and decel. Kinds with no bank in our list (BOSSGUY, CYCTWIN, MAKOCAM, COMPSPR, OFF2) are skipped. |
| Junctions | Straight ×2, turns ×1 | Left/right/straight equal; U-turns only at dead ends; **half the cars brake to a stop at a crossroads, then go** (at the stop line, not inside the junction: our reservations keep the box clear) |
| Hostile drivers | none | step 15's (our design, from the review), unchanged; to be replaced by the decoded attack modes below |
| Peds | wander, idle, hail, flee, wait at crosswalks | a third each standing / walking (2.25 m/s, the series' 2nd file) / armed (3 m/s, 1st file; no attacks yet). One PED series per district. No fleeing, idling, hailing or waiting to cross. |

Shortcuts in Original (in code comments):
- Armed peds don't attack yet.
- Parked/stopped cars from markers 34/35 and the marker pedestrians (36–45) are not spawned.
- A pooled car keeps the 3D prefab of the type it was created with.
- Frame-counted rules use `TrafficTuning.originalFrameRate` (20, Unknown).

**Built: Smart** (OUR DESIGN, on Original's personality without the 1994 limits; `CarAiProfile.Smart`, `PedAiProfile.Smart`):
- Cars:
  - Original's equal left/right/straight turns and hostile drivers (the "Hostile drivers" share), but our density spawning (no 10-car window) and no crossroads stop-and-go;
  - `routePlanning`: each car follows an A* route on the lane graph to a random lane edge of its island (step 23's search, `TrafficSystem.AStar`; car cost = length, U-turn +20 m, +15 m per stopped car on the edge, +200 m into a dead end). A new plan when the route runs out;
  - `replanSeconds` (3 s): stuck that long in a queue or at a junction, and not yet holding the next edge, it re-plans around the edge it was waiting for (+1000 m on it);
  - `yieldToCab`: it does not reserve a junction edge whose cell the cab will drive through in the next 2.5 s (the cab's speed and heading);
  - `coordinatedHostiles`: only the nearest hostile car with the cab ahead lines up to ram; the others come up beside the cab (one body width off its line) and hold its speed, boxing it in. Hostile cars behind the cab still cut in and drop mines (step 15).
  - Hazards Auto gives Mines + guns with Smart, as with Original (Off with Gentle, as Calm).
  - Not built: overtaking through the oncoming lane (lanes are one-way edges; a car in the oncoming lane's space is invisible to oncoming cars' following logic, so it would risk overlaps).
- Peds:
  - `gapAcceptance`: cross only when every approaching car and the cab are further away in time (distance ÷ speed, from 12 m out) than the crossing takes + 1.5 s; any car within 12 m blocks whatever its heading (it may be about to turn onto the crosswalk; 4 m let peds walk into turning cars in the soak);
  - `scatterSideways`: a fleeing ped picks the walkway edge pointing away from the cab's line of travel, not just away from the cab;
  - `gatherAtWrecks`: after a car wreck or a corpse, peds within 60 m (not fleeing) walk toward it and stand 8–12 m away for 8–15 s, facing it, for 40 s after it happened;
  - `kerbHail`: a walker reaching a kerb node waves (25 %, once per ped, Fares on) when the cab is slower than 8 m/s within 40 m; hailers keep waving while it is.

**Shared rules changed in step 22** (found by the profile soak; they apply to every profile, Calm never reaches them):
- Hostile sideways offset (step 15, used by Original and Smart): at most 1 m toward the kerb (further out is the walkway: peds walked into stopped hostile cars), eased out 1.5 s + 2 m ahead of a wall or the road's edge (it used to snap up to 3.5 m in one tick), and back to 0 through junctions (a turn swung it into the corner walls).
- Peds that just cross (Original) still never step onto a crosswalk with a car body within 3 m of it (they walked through cars stopped on crosswalks).

**Built: Gentle** (OUR DESIGN): no hostile drivers (and so no hostile fire or mines); 2× standstill gap and 2× time headway; yields to the cab's path at junctions (as Smart); pulls 2.5 m toward the kerb and halves its speed while the cab follows within 10 m behind, same way, for 2 s. Peds: Calm's, plus never starting to cross while the cab is within 30 m of the crosswalk or heading for it within 6 s; flee at 2× the radius from a cab slower by 2×.

## Reactive aggression ("heat", step 22, OUR DESIGN; `Runtime/Traffic/AggressionHeat.cs`)
- **Settings ▸ Gameplay:** Aggression source Fixed (default; the hostile share is the "Hostile drivers" slider) / Reactive; "Heat: quiet time before it cools" 10/30/60/120 s (default 30); "Heat: time to cool from full" 30 s/1/2/5 min (default 2 min). All live.
- **Heat 0–100**, raised by the player's violence: a pedestrian killed +10 (cab hit or weapon); an attack on a car +15 (the cab ramming it above the step 13 damage deadzone of 5 m/s, or a step 18 weapon hit; at most once per car per second); a car wrecked by a weapon +25 more. A car running into the cab is not an attack.
- **Self-defence:** no heat for hitting a car that is aggro'd (hostile, or a decoded B1 attack in the last 3 s) or a fighting pedestrian (gunner, grenadier, or an armed thug with heat over 30). Counted as `SelfDefence`.
- **Decay:** after the quiet time with no heat-raising act, heat falls linearly from 100 to 0 in the decay time.
- **What heat drives** (Reactive only; Fixed behaves exactly as before):
  - hostile share = slider × heat/100. Each car keeps one hostile roll from spawn (the step 15 draw), and is hostile while that roll is under the share, so rising heat only adds hostiles and falling heat removes them;
  - chase radius 0.5×–1.5× of 120 m; ram back-off and mine interval 1.5×–0.5×;
  - pedestrians flee from up to 2× further;
  - Original's armed thugs attack only from heat 30 up; Original's decoded car attacks only from cars the heat made hostile.
- **Gentle caps heat at 0:** a system whose profile is Gentle reads heat as 0, and heat never rises while both profiles are Gentle.
- **Feedback:** a HEAT bar and number under the integrity bar on the Clean HUD (Reactive only), and an F3 line (`AI cars … / peds …, aggression …: heat, quiet, hostile share, self-defence hits`). Nothing new on the Original HUD.

Tests (step 22): `Editor/AiProfileSoakTest.ProfileSoakBatch` (every district × profile, the shared invariants, Smart < Original, Gentle = 0 hostile events, a live Calm → Smart → Gentle → Original switch per district) and `AiProfileSoakTest.HeatBatch`; Calm is checked unchanged with `TrafficTest.TrafficSoakBatch` and `PedTest.PedSoakBatch` (identical logs before and after). `AiProfileTest.OriginalSoakBatch` still checks the Original window.


## Original weapons (step 11 decode, details in docs/DECOMP_LOG.md "Vehicle weapons and attack modes")
Every armed car fires only when the cab is in a narrow zone, and waits **6.7 s** between shots. Distances are from the cab.

**Who carries what.** ENEMY.ENC lists front gun / rear weapon for variants 0–3 of each kind (one variant is rolled per spawn). A dash means none.

| District | Kind (bank): variants 0 / 1 / 2 / 3 |
|---|---|
| CITY | CAB1SPR: – / – / –,rocket back / –. BTANKER: – / – / –,mine / –,bombs. CYCTSPR and CYCTWIN: – / –,spin / volley,spin / volley,spin. MAKOCAM: – / –,rocket back / volley,rocket back ×2. YZBKSPR: – / volley,spin ×3. |
| KCITY | CAB1SPR: unarmed. PUMTFR1: – / – / volley / volley. CYCTSPR and CYCTWIN: – / – / volley,spin ×2. COMPSPR: – / volley / volley,rocket back ×2. FALCSPR: – / –,rocket back / volley,rocket back ×2. |
| PCITY | MONSTSPR: – / – / volley,mine ×2. RMBKSPR and YZBKSPR: – / –,spin / volley,spin ×2. (4X4SPR1 and OFF2 are off-road kinds.) |
| JCITY | CAB1SPR: unarmed. NOMTSPR: volley,rocket back ×4. CHOPSPR1 and BOSSGUY: volley,spin ×4. MAKOCAM: volley,spin ×2 / homing,spin ×2. |
| WCITY | TARGSPR1: unarmed. CUBVSPR: volley,mine ×4. JITNSPR: – / –,rocket back / volley,rocket back / missile,rocket back. RMBKSPR and CHOPSPR1: volley,spin ×4. |

**Weapons:**
- **Volley:** a burst of bullets. Bullets fly at 48 m/s for 1.5 s.
- **Rocket:** 36 m/s, slowing down; it bounces the cab.
- **Missile:** 72 m/s.
- **Homing missile:** slower, and steers at the cab.
- **Spin:** the car spins once in about a second and fires backward; straights only.
- **Bombs:** a trail of shots dropped behind.
- **Mine:** dropped behind and lies there 8.3 s. It bounces the cab up; it does no damage.

**Damage per hit:**

| | Bullet | Rocket / map mine | Missile |
|---|---|---|---|
| CITY | 9 | 40 | 80 |
| KCITY | 7 | 30 | 70 |
| PCITY | 8 | 40 | 75 |
| JCITY | 10 | 50 | 85 |
| WCITY | 15 | 60 | 45 |

On Seabrook's 400-point cab scale, a missile in CITY takes 20 % of the cab's integrity.

**Driving attitude** (attack mode, by vehicle type):
- **Opportunist** (most types): fires the front gun when head-on or tailing the cab at 12–48 m and lined up, and the rear weapon when driving ahead of the cab at 6–36 m.
- **Ram and mine** (CYCTSPR, CYCTWIN, CHOPSPR1, RMBKSPR, YZBKSPR):
  - Behind the cab, it goes flat out (rams).
  - Oncoming or far ahead, it U-turns to get in front.
  - In front within about 130 m, it uses the rear weapon.
- **Rival cab** (CAB1SPR): overtakes the cab flat out, and U-turns to come back when it is far ahead or passing the other way. It never fires.
- **Tail and shoot** (set by something not yet found): sits 30–80 m behind the cab and fires when lined up.

**Contact:**
- Cars bounce off each other by mass, lose a hit point and spin out.
- A car rammed by the cab loses up to 5 hit points.
- A side hit damages the cab by mass × speed.

**Port plan:** the Original car profile should replace step 15's hostile share with these rules: per-kind weapons from ENEMY.ENC, the three attitudes, the fire zones and cooldown, and the per-district damage. Step 15's mine, tracer and explosion objects can be reused.

## Original weapons in Unity (roadmap B1, 2026-11-26)
In the **Original** car profile every car spawned from ENEMY.ENC gets its variant's front gun and rear weapon and its type's attack mode. Settings ▸ "Enemy weapons (Original)" turns the firing off (default on). The step 15 hostile drivers are now an extra on top, "Extra hostile drivers (Original, our design)", which has a new Off option.

Code: `OriginalAi.Decide`/`AttackFor` and `EnemyTables.Weapons`/`Damage` (Formats); `TrafficSystem.OriginalAttack`/`Fire`; projectiles in `HazardSystem` (`EnemyShots.cs`).

**As decoded:**
- the fire zones per mode (opportunist head-on/tailing front gun at 12–48 m within 4 m, rear weapon ahead at 6–36 m), the ram-and-mine and rival-cab flat-out rule;
- the 6.7 s cooldown (5/12 s after a rear missile), the 10–15 s rest after a volley or spin, and 1–3 s after a bomb trail;
- speeds and lives: bullet 48 m/s for 1.5 s, rocket 36 m/s losing 1 speed value per frame, missile 72 m/s for 100 frames, homing 24 m/s, spin shot 36–41 m/s ±4°;
- damage per district from ENEMY.ENC (bullet word 0, rocket word 3, missile word 4, spin shot word 5, dropped mine word 9 = 0), on the 400-point cab scale;
- dropped mines lie 8.3 s and bounce the cab up; rockets bounce it up too.

**Our design / shortcuts (marked `shortcut:` in the code):**
- volley and bomb trail: 5 bullets 0.1 s apart (the pattern tables `DS:5B60`/`DS:5C34` are not decoded);
- the homing turn rate (90°/s), the hit radius (2.5 m) and the bounce (6 m/s up);
- "flat out" uses our `chaseSpeed`; no U-turns (lane cars only turn at junctions);
- the spin itself is not animated, only its backward shot;
- rockets and missiles use the tracer sprite and explode without area damage;
- BOSSGUY is an opportunist (the original's close-range bomb trail is skipped); car-car bounces are not ported (step 13's bumps stay).
- Test: `AiProfileTest.WeaponsSoakBatch`.

## Marker actors in Unity (roadmap B2, first slice, 2026-11-26)
In the **Original** car profile, `TrafficSystem` now runs the marker scan as the original does:
- two scans per 5-frame scanner cycle;
- each looks at one MAP cell 5 cells ahead of the cab, with the column pattern from `DS:60B4`;
- a marker spawns only while no live actor holds its cell.

Settings ▸ "Map-marker actors (Original)" turns it off (default on).

**Ported markers:**
- **34, parked car:** the district's kind from `DS:42C6`, variant 3, standing still at the cell centre beside its lane. It still uses its weapons (B1): parked variant-3 cars are armed.
- **35, stopped car:** one of the district's two kinds (`DS:42D0`), random variant and heading, standing still.
- **42/45, armed thug, and 43, standing figure:** placed on a walkway node of the marker cell through `PedestrianSystem.SpawnMarkerPed`. The armed thugs walk like the ambient armed pedestrians (they don't shoot yet).
- Marker actors retire at 6 cells like everything else, and the cell can spawn again afterwards.

**Shortcuts:**
- **Slots:** marker cars share the 10 pedestrian slots; ambient cars keep their own 10. The original takes any free slot of its 20-entry list.
- **Cells without a lane edge** (plazas, lots) get no marker car.
- **Parked heading:** cars face along the lane. The raw `DS:42B2` value is an open question (FORMATS.md).
- **Missing sprite bank:** JCITY's parked kind (BOSSGUY) and its other missing types have no traffic sprite bank yet, so they don't spawn.

**Not ported yet:**
- wrecks (31–33);
- the gunner (36) and grenadier (44);
- the droppers (37/40);
- the pop-up turret (41);
- the flyers (38/48);
- the trap and missile posts (39, 51/55);
- the turrets (50/53);
- the PCITY lump (54).

These need the pedestrian combat (shots and grenades) or sprites that aren't decoded yet.

Test: `AiProfileTest.MarkerSoakBatch`.

## Pedestrian combat in Unity (2026-11-27)
In the **Original** pedestrian profile, with "Enemy weapons (Original)" on, `PedestrianSystem` (`PedCombat.cs`) runs these attacks:
- **Armed thugs** (ambient and markers 42/45, and the ones droppers drop):
  - with the cab 4–30 m away, under 12 m across, and the thug facing it head-on: a grenade (1 in 8) or a 2-bullet burst (1 in 8), then a 5–10 s rest;
  - from behind the cab: a burst, then 10–15 s.
- **Gunners (marker 36):** stand still; first shot after 1.5 s, then a 2-bullet burst every 2.5 s.
- **Grenadiers (marker 44):** stand still and throw when the cab is within 64 m in depth and 16 m across.
- **Droppers (markers 37/40):** invisible. They drop an armed thug from 6 m up every 1.5 s (37: every 0.75–1.5 s while the cab is within about 2 cells).
- **Bullets** fly back along the cab's line at 48 m/s for the district's bullet damage. **Grenades** follow the decoded arc: thrown at the cab, slowing, falling at 25 m/s² (1 unit per frame each 1/12 s, a whole frame at 20 fps). They burst on the cab within 3 m for damage word 7 (CITY 40, KCITY 40, PCITY 35, JCITY 50, WCITY 60).

**Our design / shortcuts:**
- **Sprites:** no throw or shoot frames. Gunners and grenadiers draw as armed walkers standing on a walkway node.
- **Thug fall:** uses the grenade's gravity.
- **Grenades and walls:** a grenade stops at a wall (the original's passes through; no wall test was found).
- **Floor bursts** do no damage.
- **Frame rate:** frame counts run at our assumed 20 fps.
- **Dropper 37's range** is measured in whole cells.

Test: `AiProfileTest.PedCombatSoakBatch`.

## Marker hazards in Unity (2026-11-27)
In the **Original** car profile, the marker scan now also spawns these hazards (in `HazardSystem`, `MarkerHazards.cs`):
- **Pop-up turret (41):** a PEDx3 turret near the cell centre. It wakes 1.67 s after spawning, once the cab is within 28 m on both axes. Then it rises, fires 2 bullets back along the cab's line (the bullet damage word), holds, lowers, and rests 2.5–4.9 s.
- **Low bomber (50 mines, 53 bombs):** EMISSILE frames 7–15, 5–6 m up. It flies at 36 m/s toward the cab along the road and drops a mine (8.3 s, bounces the cab) or a bomb every 2/3 s, for 8.3 s. A bomb hitting the cab costs damage word 8 (CITY 30, KCITY 30, PCITY 30, JCITY 50, WCITY 50).
- Both are quiet while "Enemy weapons" is off. They retire at 6 cells, and switching to Calm clears them.

**Shortcuts:**
- **Animation steps:** the turret's run at one frame each (1/12 s rounds to a frame at our assumed 20 fps).
- **Bomber view 0:** taken as EMISSILE frame 15, because its table entry is broken.
- **No sounds:** the turret's sound 11 isn't played.

**Not ported yet** (decoded in outline, DECOMP_LOG "marker hazards, flyers and wrecks"):
- **Flyers (38/48):** their projectile damage is Unknown.
- **Wrecks (31–33):** sprites not mapped.
- **Grenade trap (39) and missile posts (51/55):** decoded behaviour; their projectiles' damage and the missile flight are not decoded.
- **The PCITY lump (54):** a job object.

Test: `AiProfileTest.MarkerHazardsBatch`.

## Traps, posts and flyers in Unity (2026-11-27)
The Original marker scan now also spawns:
- **Grenade trap (39):** invisible. It throws a grenade at the cab (damage word 7) whenever the cab is in the trap's aligned 3-cell block (4 when the cab is fast), then waits 1.67 s. Only on the road classes the original allows.
- **Missile post (51/55):** invisible, 5 m up. Every 2.5 s it fires a homing missile east or west toward the cab, sweeping 0/±5/±10°, at speed 10 (damage word 4).
- **Flyers (38/48):** marker 38 is the district's flyer kind 13.75 m up, marker 48 is kind 5 at 7.5 m. Both hover over the cell.
  - PCITY/JCITY spinners: within 40 relation steps they turn to the cab and, once within 15°, drop a spinner bomb every 2/3 s (a flat 3 points).
  - WCITY blimps: within 32 steps they fire a shell every 5/12 s (a flat 20 points).
  - The blimps of other districts never attack.

**Shortcuts / our design:**
- **Placement:** the trap sits at the cell centre and throws like a thug; its own throw values (`0x4D184`) are not decoded.
- **Spinner bomb speed:** set so the bomb lands on the cab (the original's distance scale is a float at `DS:3300` we did not read).
- **Flyer motion:**
  - the turn rate is 90°/s;
  - no patrol (marker 48's selector 1);
  - no spin, crash or climb-away modes;
  - no blimp bob.
- **Flyer cells:** a flyer needs a lane in its cell for the floor height.
- **Sprites:** shells and spinner bombs use the tracer sprite.

**Still not ported:** the wrecks (31–33: sprites not mapped) and the PCITY lump (54, a job object).

Test: `AiProfileTest.MarkerHazardsBatch` (now also checks the post, trap and flyers).

## Wrecks in Unity (2026-11-27)
- **Markers 31/32:** a wreck at a random spot in the cell. 31 burns (PEDx3 26/27, flickering every frame), 32 lies still (PEDx3 28). After 8.3 s it sinks out of sight. It is scenery only; it does no damage.
- **Marker 33:** a stationary, unarmed kind-0 car. shortcut: drawn as an ordinary car (the vehicle wreck frames are not mapped), and placed on its cell's lane, not at the original's random spot.
- With this, every map marker the original spawns from is ported except the PCITY job object (54).
## Fares (step 17, Free Roam; `Runtime/Player/FareSystem.cs`, `Formats/Fares.cs`)
What the original does comes from the step 11 decomp branch (`docs/DECOMP_LOG.md` there, not merged, not checked against the game): **from decomp, unverified** unless marked.
- **Original (from decomp):** fares are map-marker 60–63 actors that wave until the cab is in their cell with |speed| < 10; the passenger is `rand % 80 + 1` from FARE.ENC (or a story job from FARE%d.ENC); the destination is another marker 60–63 cell **8–49 cells** away; price = rate × cells ± 3 % (GAME.ENC rates, Verified values); limit = 30 + rand%10 s + time factor × cells·1.1 / 100; late = −10 per second. The map screen shows the BODA figure on boarding.
- **Pick-up (ours):** our step 09 hailers are the fares (not markers 60–63). Stop (|speed| < 10 engine units/s = 0.625 m/s) with a waving ped within **8 m** and they get in (the ped leaves the street). With Settings ▸ Fares off, no ped waves (checked by `FareTest`) and nobody gets in; switching it off mid-ride drops the passenger unpaid.
- **Destination (fixes BACKLOG B2):** `TrafficSystem.PickDestination` takes the lane node nearest the cab (in an island big enough for cars), then the middle of a random non-junction lane edge in the **same strongly connected island** whose cell is 8–49 cells away in a straight line (2–49 if the island has none that far). So it is always on a drivable lane that the cab can reach and leave.
- **Pay:** the original's formula with the GAME.ENC rates (CITY 20, KCITY 15, PCITY 15, JCITY 30, WCITY 40 per cell; e.g. a 30-cell CITY ride ≈ $600). **Timer** (Settings ▸ Fare timer, default Off): the original's limit; arriving in time adds a **20 % tip** (our design); late changes only the passenger's line. Nothing ever fails or locks.
- **Drop-off:** stop (same speed test) within 16 m (half a cell) of the destination. Money goes straight into `DashReadouts.Money` (the original counts it in 5 per frame).
- **Passenger screen:** the map screen (time stopped) with the BODA figure 90 px right of and 90 px above the cab marker (`show_city_map` passes x+0x5A, y−0x5A at 0x50D80; Likely), kept inside the view, and the line in FONT.SPR wrapped into the panel's big black box (≤ 4 lines; every FARE.ENC line fits, `FareTests`). Any key or click closes it, or 8 s.
- **Dash (only while riding; otherwise byte-identical):** WAYP2 "DROP OFF" where the shots show "FOR HIRE", the straight-line distance as `dd.dd` km in WAYP2's blue digits before the art's "KM", and the lit WAYP2 arrow toward the destination on the dash's diamond (8 directions, ahead = up). With the timer on, the clock shows the time left as MM:SS. The radar shows the destination as a white dot, pinned to the screen's edge when out of range. The map marks it with MAPICONS 118 (a cross, our pick) and fills DIST / FARE / TIME.
- **Not done:** story fares, the "two more fares" rule, refusing a fare, the late penalty, throwing a passenger out (E), fares in SCITY (no peds).

## Weapons (step 18, optional; `Runtime/Player/WeaponSystem.cs`, `Runtime/Traffic/TrafficWeapons.cs`)
Free Roam weapons sandbox. **Settings ▸ Gameplay ▸ Weapons** (default Off) and **Ammo** (Limited / Unlimited). Keys: **Ctrl / left mouse / pad X** fire (hold), **Alt / pad B** next weapon (the original's Ctrl and Alt, from decomp). The selected weapon and its ammo show beside the key hints. Sprites and sounds are identified by eye in `docs/FORMATS.md` "Weapon sprites and sounds".

**Weapons.** "decomp" = the unmerged step 11 decomp (DECOMP_LOG "cab weapons", GAME.ENC words and the DS:7038 reloads), **unverified**; everything else is **our design**.

| Weapon | Sprite | Damage (hp) | Ammo | Interval | Speed / life | Notes |
|---|---|---|---|---|---|---|
| Hood gun | GUN1.NEW bullet, MFLASH flash | 1 (decomp, MG 22 cal) | 150 (decomp) | 0.4 s (decomp: 1 per 8 frames) | 96 m/s, 1.5 s (ours) | |
| Uzi | GUN1.NEW; UZISPR in the cockpit | 1 (decomp, 20 mm roof gun) | 250 (decomp) | 0.12 s (ours; decomp has 4–6 round bursts) | 96 m/s, 1.5 s | uzi = roof gun is our guess |
| Missile | MISSILE2 (16 views) | 10 (decomp, ballistic) | 50 (decomp) | 5/12 s (decomp) | 60 m/s, 4 s (ours) | 4 m blast (ours); lifts toward a blimp within 10° and 120 m (ours) |
| Plasma | PLASMA4 bolt, PLASMA1 burst | 15 | 30 | 0.6 s | 45 m/s, 3 s | all ours (no decomp match); 3 m blast, lifts toward blimps |
| Flamethrower | FIRE 0–6 | 10 (decomp) | 35 (decomp) | 0.5 s (decomp) | 84 m/s (decomp: 112 speed values), 5 s (decomp) | ends at a wall (decomp) or the first target (ours) |
| Mine | MINE3 (spike) | 50 (decomp, spike mine) | 10 (decomp) | 10/12 s (decomp) | dropped behind, lives 60 s (ours) | arms after 1 s, triggers within 2.5 m of a car or ped, 4 m blast (ours) |

- **Targets (our design):** cars 30 hp (the decomp puts cars at 10–56 in ENEMY.ENC, not yet mapped to our sprite types), blimps 40, wall guns 10, pedestrians die on any hit (blasts gib or explode them, bullets drop them: the step 14 deaths, Gore setting respected). Hit tests are flat (segment vs. circle) with a 2.5 m height band, like the original's box tests. A destroyed car shows EXPLO.SPR and leaves the pool; the normal out-of-view refill brings a replacement. A destroyed blimp comes back after 60 s, a destroyed wall gun when its cell leaves the ±5 window and returns (as a consumed mine). Shots stop at walls (district geometry; cars and the cab ignored by the ray), a wall gun's own low walls don't shield it (3 m grace). The player's weapons never hurt the cab.
- **Ammo:** Limited starts full and refills after a wreck; at 0 the weapon is silent. Unlimited never counts down.
- **Cockpit:** with the Uzi selected, UZISPR's hand is drawn into the dash texture at the bottom right of the windscreen (position ours), with frames 3–5 as the muzzle flash at their verified offsets. No other weapon has cockpit art we could identify. With Weapons Off (or another weapon) the dash is byte-identical to before.
- **Hostile cars fire back** in Original aggression, whatever the player's Weapons setting (the original's behaviour; the user asked for it). From decomp, unverified (attack mode 3 "opportunist"): the zones measured in the cab's frame in 2 m steps — **front gun** when the car is 6–24 steps ahead and oncoming, or 6–24 behind going the same way, within 2 laterally; **rear weapon** when it is 3–18 steps ahead going the same way, within 4 — and the 6.7 s rest after a shot. Shots: bullets 48 m/s for 1.5 s, missiles 72 m/s for 5 s, damage ENEMY.ENC words 195 / 199 + 10·district in the 400-point cab scale (CITY 2.25 % / 20 %, KCITY 1.75 % / 17.5 %; SCITY uses CITY's row). Our design: every hostile car's front gun is a 5-bullet volley (0.1 s apart, ±1°; the decomp branch's B1 port does the same) and its rear weapon a missile; the per-car ENEMY.ENC weapons are not mapped onto our traffic. A shot hits the cab within 2.5 m; enemy shots pass through other cars. Calm has no hostile cars, so no shots.
- Everything is pooled (shots, effects); `WeaponTest.RunBatch` checks that the pools drain and stop growing.
