# Decompilation log (step 11, branch ClC/step11-decomp)

Working log for reverse-engineering `SKIPIT.EXE` in Ghidra. Findings that hold up move to `docs/RESEARCH.md` / `docs/TRAFFIC.md`.
Confidence: **Verified** (read from the bytes / decompiled and checked), **Likely**, **Unknown**.
Setup: `docs/SETUP.md` ▸ Ghidra. Function names partly come from Seabrook's disassembly (MIT), applied by `tools/ghidra_scripts/ApplyQuarantineLabels.java`.

## 2026-11-26: setup
- `SKIPIT.EXE`: MZ stub + **LE** header at file `0x2998` (DOS/4GW; `DOS4GW.EXE` sits next to it). Ghidra 12.1.4 + LxLoader imports it as "Linear Executable (LE-Style DOS)", x86:LE:32. Auto-analysis finds 1,094 functions; entry `0x539F0`.
- LE objects (from the object table, matches the loader): 1 = code, base `0x10000`, file `0x2A600`; 2 = 16-bit gameport code, base `0x70000`, file `0x7C600`; 3 = data, base `0x80000`, file `0x7D600`. **Verified.**
- `DS:xxxx` in our docs = data-object offset = Ghidra `0x80000 + xxxx`. **Verified** (the label script's marker-table self-check passes; `Textures.cs` reads the same offsets from file `0x7D600`).
- Labels applied: 196 Seabrook function names (non-provisional ones), 18 DS tables, 31 distinct spawn-marker init callbacks (`marker_init_mNN[_mNN]`, named by the markers that use them).

### Discrepancy: marker callback addresses (docs/TRAFFIC.md)
- `docs/TRAFFIC.md` says markers 1–3 use callback `0x3C758`. That's the raw u32 in the file at `DS:5D70`. The LE fixup for that slot makes it **`0x4C758`** at run time (the loader applies it; Ghidra shows `0x4C758`).
- Check: `0x4C758` starts with `53 52 55 89 E5` (push ebx/edx/ebp; mov ebp,esp), a Watcom prologue. `0x3C758` is mid-instruction. **Verified.**
- So every code pointer read raw from the data object is 0x10000 low. Raw callbacks elsewhere in TRAFFIC.md (the table dump) need the same +0x10000. Seabrook addresses (`0x44D40` etc.) are already run-time addresses.

## 2026-11-26: step 11, actor system, traffic and pedestrian AI

Method: Ghidra MCP (renames go into the main project) plus a throwaway headless copy of the project in the session scratchpad to dump code at addresses Ghidra never made into functions (`0x17AA0`, `0x1B3EC`, `0x1E1A8` are reached only through pointers). Watcom passes args in EAX/EDX/EBX/ECX, so every claim below was checked against the disassembly where the decompiler's parameter lists looked wrong. Addresses are run-time (code `0x1xxxx–0x5xxxx`, data `0x8xxxx–0x9xxxx`). Numbers are in game units: a MAP cell is 512 units, Z is negative up, headings are degrees.

### The actor system (Verified)
- **50 slots** of 124 bytes. The record really starts at `0x8FC20` (= `DS:FC20`), not `DS:FC28`: `+0x00` is a **handler pointer**, `+0x08/+0x0C` are x/y (Seabrook's `actor_pool` = `DS:FC28` is the x field). Field offsets below are from `0x8FC20`.
- `run_actor_handlers` (`0x32B78`) calls `handler(slot)` for every slot whose handler is non-zero, once per game frame, storing the slot in `DS:394E`. A handler changes state by replacing itself (`set_current_actor_handler` `0x32B38`, `set_actor_handler` `0x32B5C`). `free_current_actor_slot` (`0x32BC0`) clears it.
- Slot ranges (`DS:8C40` table, `alloc_actor_slot_from_top/bottom` `0x32A60/0x32ACC`): class 0 = slots 0–9, 1 = 10–29, 2 = 30–49, 3 = 0–19. The scanner uses an index list at `DS:30F8`: **slots 0–9 are vehicles, 10–19 pedestrians and marker actors** (`alloc_free_scan_slot` `0x254E0`).
- **Marker callbacks are one-shot initialisers.** `allocate_map_marker_actor` (`0x253E8`) stores the `DS:5D64` callback as the slot's handler, sets x/y to the cell corner, `+0x34` = the table's selector word, `+0x48` = 1, and sets bit `0x80` of the MAP word (`mark_map_cell_marker_used` `0x44B4C`) so the cell won't spawn again while the actor lives. On its first frame the callback initialises the record and installs the real per-frame handler.
- Shared fields: `+0x04` z (word), `+0x24` collision class (0 pushable, 3 vehicle, 4 pedestrian, 5 mine, 6/10 explosive, 8 tough hazard), `+0x28` actor type, `+0x46` hit points, `+0x48` sub-state, `+0x4C` speed, `+0x4E` target speed, `+0x52/+0x54` heading / wanted heading (degrees), `+0x6C` the MAP cell pointer, `+0x70` "persistent/counted" flag.
- Random numbers: `next_actor_random_byte` (`0x41460`) steps through a fixed **256-byte table** at `DS:AA7E` (counter `0xA1664`); it preserves EDX.
- **Retirement:** `actor_out_of_range_6cells` (`0x1C9DC`) and `vehicle_retire_if_far` (`0x197A4`): an actor dies when it is **≥ 6 cells** from the player on either axis (wrecked vehicles: ≥ 4). Type 11 and actors with `+0x70` set are exempt. `retire_current_actor` (`0x19E58`) clears the MAP cell's `0x80` bit, so the marker can spawn again.
- Angles: `atan2_deg` (`0x30980`) is a standard atan2 in degrees (counter-clockwise from +x). Aiming code uses `heading = atan2(dx, −dy) + 90`, so **heading 0 = +y, 90 = +x, 180 = −y, 270 = −x** (Likely; derived from code that turns actors to face the player).

### Data files read by the AI (Verified)
- `load_district_collision_and_trigger_tables` (`0x2C5F8`): **COLLDAT.DAT** row `district×128` → the per-block **road class** (`DS:31C0`); **TRIGDAT.DAT** row → the per-block **spawn class** (`DS:E8B0`). Ambient cars need TRIGDAT 1 or 3; ambient pedestrians need TRIGDAT 2 or 3. So TRIGDAT = 0 none, 1 cars, 2 peds, 3 both.
- `load_enemy_enc` (`0x45748`) reads **ENEMY.ENC** as plain little-endian words (2,730 bytes, no encryption):
  - words 0–34: `DS:3660`, the vehicle type for each (district, kind), 5 districts × 7 kinds, 99 = none.
  - words 35–69: `0xA9188`, where each kind may spawn (3 anywhere, 1 on road classes 1–11, 2 off-road).
  - words 70–194: `DS:36A6`, 25 types × 5 words (size `+0x3E`, height offset where a value over 100 means negative, `+0x68`, `+0x16`, `+0x42`; meanings partly Unknown).
  - words 195–244: `0xA9160`, 10 per-district words (Unknown).
  - words `245 + district×224`: `DS:EE40`, **28 records × 8 words per district** (index = kind×4 + variant): hit points, **cruise speed**, **acceleration**, **deceleration**, two words copied to `+0x5C/+0x5E` (Unknown), two unused.
- District index (`DS:66B0` MAP name table): **0 CITY, 1 KCITY, 2 PCITY, 3 JCITY, 4 WCITY, 5 SCITY**. Verified; this answers RESEARCH §21 Q7. ENEMY.ENC covers 0–4, and the scanner is off in SCITY.
- `load_game_enc` (`0x455FC`) reads GAME.ENC (366 bytes) into fare/score tables; not AI.
- **Units (Verified, `0x10844`):** at start-up and whenever the measured frame rate `fps` changes by more than 3, the game rebuilds two 256-entry tables. `DS:F9A0[i] = i·12/fps` (at least 1) is the distance per frame for speed value i, so **speed i = 12·i units per second**. `DS:F790[i] = fps·i/12` (at least 1) converts twelfths of a second to frames. So `DS:F792` = 1/12 s, `F796` = 0.25 s, `F79A` = 5/12 s, `F7A0` = 2/3 s, `F7CC` = 2.5 s, `F808[rand%60]` = 5–10 s, `F858` = 8.3 s, `F880[rand%60]` = 10–15 s. The sine table at `DS:71A8` (1440 steps per 90°, amplitude 2048) turns speed and heading into dx/dy (`0x2D67C`, `0x30AE4`).

### The scanner and spawners (Verified)
`actor_scanner_5phase` (`0x25240`) runs once per frame while playing, outside SCITY, and cycles phases 0–4:
- 0: `select_actor_scan_cell` + `scan_district_block_actor` (wall guns).
- 1 and 4: `select_actor_scan_cell` + `allocate_map_marker_actor` (MAP markers, 5 cells ahead).
- **2: `spawn_ambient_vehicle_if_slot_free` (`0x259AC`)**: if any of slots 0–9 is free, `0x16F20` → `pick_vehicle_spawn_direction` (`0x16F38`) + `try_spawn_vehicle_5_cells_out` (`0x170D8`).
- **3: `spawn_ambient_pedestrian` (`0x25828`)**.
- Every 40 scanner frames in PCITY/JCITY: `spawn_ambient_flyer` (`0x48A40`).

**Ambient vehicle spawn**
1. The direction rotates 0/90/180/270 on successive calls; the first call uses the player's heading. KCITY bridge blocks and CITY blocks 0x27–0x2C use a fixed-axis variant (`0x1A374`, `0x1A3F8`, `0x1A44C`).
2. `walk_road_cells_from_player` (`0x25A3C`) walks **5 cells** from the player's cell along the road graph:
   - straights keep their axis;
   - corners take the exit from the table at `DS:8CD6`;
   - T-junctions and crossings pick an exit at random;
   - plazas, parks, piers and buildings (classes 12–15, 17) are crossed, turning at random 2 times in 3 after the 3rd step;
   - it fails on class 16 or above 17, and on class 0 after 3 steps.
   - Straights don't look at the next cell, so the walk can run off a road into a plaza. That is where most TRIGDAT pedestrian blocks are, which makes ambient pedestrians rare in PCITY, JCITY and WCITY (Likely; seen in our port's soak, not by eye).
3. The cell must have TRIGDAT 1 or 3, and no actor may be within ±384 units (`0x26B58`).
4. `place_vehicle_lane_heading_toward_player` (`0x171F8`) sets the heading **toward the player** along the road axis. When the spawn direction equals the player's heading, it is 50/50 oncoming or same-way (Likely; garbled register in the decompile).
5. The lane position from the cell corner: heading 0 → x+176, y+256; 180 → x+336; 270 → y+176; 90 → y+336.
6. `pick_vehicle_kind_round_robin` (`0x17A18`) steps through the district's 7 kinds, skipping 99 and kinds not allowed on this road class. It then calls `init_enemy_vehicle_from_enemy_enc` (`0x1759C`): sub-state 2 (drive), random variant 0–3, hit points from the record, target speed = cruise + rand%8.
7. The handler is `0x17AA0`. **Max 10 ambient vehicles** (slots 0–9), at most one spawn attempt every 5 frames.

**Ambient pedestrian spawn** (`0x25828`)
- It walks **4 or 5** road cells along the player's heading, then needs a free slot in 10–19 and TRIGDAT ≥ 2. The position is the cell corner.
- The type is chosen by rand%3: 0 → type 4 (`marker_init_m43`, standing), 1 → type 7 walker (`0x1E1A8`; in PCITY a 1 becomes 2, so PCITY gets no type-7 walkers), 2 → type 8 armed (`marker_init_m42_m45`).

**Flyers** (`0x48A40`)
- The kind comes from `DS:B4EC[district]`, sub-state 22, altitude −140 − rand(64).
- Heading: toward the player + 90.
- These are probably the blimps and helicopters (Likely).

### Vehicle AI: handler `0x17AA0` (Verified unless noted)
Each frame the handler:
1. copies the record into globals;
2. reads the cell's road class (`read_actor_cell_road_class` `0x266E0`) and the floor height (`find_floor_below_point` `0x41594`);
3. calls `actor_relation_to_player` (`0x214C4`): the player-relative position `/32` into `DS:3878` (lateral) and `DS:387A` (depth), plus facing flags;
4. dispatches on the sub-state;
5. does collisions (`vehicle_collide_with_actors` `0x15658`) and movement;
6. eases speed (`vehicle_approach_target_speed` `0x19010`: +accel or −decel per frame toward `+0x4E`, per-kind ENEMY.ENC values);
7. checks range.

If the floor is more than 20 above the vehicle (it drove under or into a building), the sub-state becomes 13 (crash). Road class 16 → sub-state 23.

Sub-state 2 = driving, `vehicle_drive_by_road_class` (`0x18DFC`), by COLLDAT class:
- **1/2 (straight N–S / E–W):**
  - On the wrong axis it picks one of the two road directions at random.
  - `vehicle_look_ahead_for_cars` (`0x15908`) looks for another vehicle within ±32 laterally and 48–512 ahead:
    - if that car is stopped or wrecked (sub-state 8/14/17): a 1-in-4 chance per frame of `0x16314` (Likely: turn or reverse);
    - if it is driving and slower: overtake (`0x19658` lane change).
  - A probe **224 units ahead** (`0x26854`) that hits a non-road block also triggers `0x16314`.
  - Honk (`vehicle_honk_at_player` `0x1A750`, sound 15) when the player is just ahead or behind (depth 1–4, lateral < 2) and either is fast; there is a cooldown.
  - KCITY bridge blocks let the car change lane at random (1 in 10 / 1 in 24 per frame; lanes x = 144/256/368).
- **Lane keeping (`vehicle_keep_lane` `0x190CC`):** the lane line depends on the heading:

  | Heading | Lane line (within the cell) |
  |---|---|
  | 0 (+y) | x = **176** |
  | 180 (−y) | x = **336** |
  | 90 (+x) | y = **336** |
  | 270 (−x) | y = **176** |

  So the lane is **±80 from the centre line, always on the same side relative to travel**. The car slides toward the line at speed value 6 (72 units/s = 4.5 m/s sideways; `DS:F9AC` = speed table[6]) when it is more than speed table[8] (96/fps units) off it.
- **3 (crossroads), `vehicle_at_crossroads` (`0x16770`):** once per junction (`+0x4C` = 0):
  - 50%: **stop** (sub-state 6, target speed 0) in the junction; once stopped (and a bit of `DS:37CC` is set, Unknown) it resumes at the cruise speed. `+0x4C` = 60 frames is a cooldown before the car decides again in this junction;
  - otherwise pick an exit: rand%3 is 0 or 1 → the exit from `DS:8CD6`, 2 → straight on.
  - The turn starts when the car is 164 units into the cell (`0x164F0`) and is an arc (sub-state 5, `0x16450`).
- **4–7 (corners):** the forced exit from `DS:8CD6`; the turn starts at 164 units.
- **8–11 (T-junctions):** a random one of the two exits (−1 = none).
- **12/14/17 (open areas), `vehicle_wander_open_area` (`0x1AB08`):**
  - if the probe 224 ahead is blocked, turn 180°;
  - otherwise, per frame: 1/32 chance of a goal from `0x46AE0` (Unknown), or about 50% chance of a random heading.
- **13/15:** turn to face the player.
- **Anything else:** `0x48694`, the crash/destroy path (sub-state 3).

Other sub-states: 3 wreck (`0x3DBDC`), 5 turning arc, 6 stopped, 8 `0x19A48`, 9 `0x4879C`, 13 crash (`0x1ABC4`), 16 `0x22440`, 17 `0x19AC8`, 19 `0x1A1C0`, 22 flyer (`0x48E8C`), 23 `0x1AC80`. Not decoded: Unknown.

Weapons/aggression for vehicles live in `0x4690C` (dispatch on `+0x64`, 8 cases) and `0x18154`/`0x18CAC`. **Not decoded (Unknown).**

### Vehicle weapons and attack modes (2026-11-26, Verified unless noted)
Distances below are in the cab-relative units of `actor_relation_to_player`: the car's position in the cab's frame, divided by 32 (1 step = 2 m). "Ahead" means the car is in front of the cab, within 10 steps laterally and 0–63 steps (126 m) deep; "behind" is the same zone behind the cab. "Same way" and "oncoming" compare the car's and the cab's headings, snapped to 90°.

**Weapons per kind (ENEMY.ENC).** Words 4 and 5 of each kind record (index kind·4 + variant) are the front gun (`+0x5C`) and the rear weapon (`+0x5E`).

`vehicle_fire_front_weapon` (`0x227D8`), front gun types:

| Front gun | What | Numbers |
|---|---|---|
| 1 | **Volley** (attack mode 4, `0x22894`) | A scripted burst of bullets from per-sprite muzzle offsets (`DS:5B60`, `DS:5B74/5B78`); after it, a 10–15 s rest. |
| 2 | **Rocket** (`spawn_enemy_rocket` `0x21968`, handler `0x2161C`) | Starts at speed 48 (36 m/s) and loses 1 per frame. It explodes at speed 0 or on a wall. A hit costs damage word 3 and bounces the cab up. |
| 3 | **Missile** (`spawn_enemy_missile` `0x22258`, handler `0x21FF0`) | Speed 96 (72 m/s), 100-frame life. A hit costs damage word 4. |
| 6 | **Homing missile** (same, homing flag) | Starts at speed 32 and turns toward the cab. |

`vehicle_fire_rear_weapon` (`0x2265C`), rear weapon types:

| Rear weapon | What | Numbers |
|---|---|---|
| 1 | **Bomb trail** (attack mode 5, `0x229CC`) | Bullets dropped behind on a pattern (`DS:5C34`); then a 1–3 s rest. |
| 2 | **Spin and fire** (sub-state 16, `vehicle_spin_attack` `0x22440`) | Only on straights: the car spins 22° per frame for 15 frames and fires backward on frame 8 (`0x21D8C`, speed 48–55, ±4°). Then a 10–15 s rest. |
| 3 | **Rocket backward** | As front type 2. |
| 4 | **Missile backward** | As front type 3, with a 5/12 s rest only. |
| 5 | **Dropped mine** (`drop_enemy_mine` `0x22FBC`, handler `0x22D3C`) | Tossed out behind, falls to the floor, lives 8.3 s. Contact bounces the cab up for damage word 9 (0 in every district). |

- After a front or rear shot the car waits **6.7 s** (`DS:F830` = 80 twelfths) before firing again.
- Enemy bullets (`spawn_enemy_bullet` `0x22B2C`, handler `0x4E370`): speed 64 (48 m/s), 1.5 s life (about 72 m). A hit costs damage word 0.
- Damage words are per district: ENEMY.ENC words `195 + 10·district` (`0xA9160`). The map mine (`detonate_map_mine_on_contact`) also uses word 3, so word 3 is the explosion damage.

  | | Word 0 bullet | 3 explosion | 4 missile | 5 | 7 | 8 |
  |---|---|---|---|---|---|---|
  | CITY | 9 | 40 | 80 | 30 | 40 | 30 |
  | KCITY | 7 | 30 | 70 | 15 | 40 | 30 |
  | PCITY | 8 | 40 | 75 | 25 | 35 | 30 |
  | JCITY | 10 | 50 | 85 | 40 | 50 | 50 |
  | WCITY | 15 | 60 | 45 | 45 | 60 | 50 |

  Words 5, 7 and 8 are used elsewhere (Unknown: probably wall guns and turrets).
- **Who carries what.** Variant 0 is always unarmed except where noted, and higher variants carry more. For example, CAB1SPR in CITY: only variant 2 has a rear rocket; CUBVSPR in WCITY: volley + mine on every variant; MAKOCAM in JCITY: homing missiles on variants 2–3. The full table is in `docs/TRAFFIC.md` ▸ "Original weapons".

**Attack modes** (`+0x64`). `vehicle_attack_mode_dispatch` (`0x4690C`) runs every frame except in sub-states 3 and 13. In mode 0, `vehicle_pick_attack_mode_by_type` (`0x467E0`) picks a mode for a car that is driving or parked (sub-state 2/14) on road classes 1/2/12/14/17:
- **mode 2** for types 2, 4, 14, 15, 18 (CYCTSPR, CYCTWIN, CHOPSPR1, RMBKSPR, YZBKSPR);
- **mode 7** for type 8 (CAB1SPR);
- **BOSSGUY** (type 1) uses `attack_boss_bombs` (`0x22C20`): a bomb trail when the cab is close;
- persistent actors (`+0x70` = 2) get **mode 6**;
- every other type gets **mode 3**.

| Mode | Behaviour |
|---|---|
| 3 opportunist (`0x2259C`) | When its cooldown is over: head-on (ahead, oncoming) or tailing the cab (behind, same way) at 6–24 steps (12–48 m) and within 2 laterally → **front gun**. Driving ahead of the cab the same way at 3–18 steps (6–36 m), within 4 laterally → **rear weapon**. Otherwise it just drives. |
| 2 ram and mine (`0x1A8EC`) | Behind the cab, same way → **flat out** (target speed = cruise cap: rams from behind). Behind, oncoming, more than 12 steps → U-turn when it can. Ahead, oncoming, 10–50 steps → U-turn (to get in front). Ahead, same way → flat out; within 65 steps and 3 laterally → **rear weapon**; beyond 65 steps → U-turn. |
| 7 rival cab (`0x46F28`) | Behind, oncoming, more than 2 steps → U-turn. Behind, same way → flat out (overtakes the cab). Ahead, same way, more than 32 steps → U-turn. Never fires. |
| 1 tail and shoot (`0x1A7DC`) | Lines up 100 units behind the cab (`0x1AA84`). Holds 15–40 steps back (cab speed −6 when too close, +12 when too far). Fires the front gun within 8 laterally. U-turns to get behind. **Who sets mode 1 is Unknown** (not `0x467E0`). |
| 6 scripted area (`0x46E48`) | Wanders inside a box (`DS:38F4..3902`) toward goals (`0x46AE0`), firing when aimed and its goal kind is 2. Mission actors (Likely). |
| 4 / 5 | The volley and bomb-trail sequences above, which then return to mode 0. |

- U-turns (`vehicle_start_u_turn` `0x16314`) happen only where the car is on a lane line where turning fits (`0x194EC`). They use the turning arc (sub-state 5).
- **Contact.** Car vs car (`vehicle_vehicle_collision` `0x15C34`): a mass-weighted bounce (mass = `+0x66` word, from the 25-type table); both lose 1 hit point and spin out (sub-state 8).
- Car vs cab (`vehicle_hits_cab` `0x14A6C`): also a mass-weighted bounce. The car loses min(cab speed / 64, 5) hit points.
  - A head-on or rear hit sets the car to sub-state 19.
  - A side hit costs the cab (mass / 10) × (impact speed / 4) through `0x31F88` (Likely: the cab's damage routine).
  - Hard hits play sound 16.
- Not weapons: `0x18154` draws the car (8 or 16 views, with firing frames in mode 4/5), and `0x18CAC` draws smoke below 8 hit points.

### Pedestrian and small-actor AI: handler `0x1B3EC` (Verified unless noted)
`init_vehicle_actor` (`0x1EEA8`, name kept from the first guess; it is the generic small-actor init) sets:
- the handler `0x1B3EC`;
- type = arg;
- collision class 4;
- hit points 1;
- turn timer 0;
- `+0x16` = 0x180.

Each frame the handler:
1. retires the actor at ≥ 6 cells;
2. reads the road class;
3. calls `actor_relation_to_player`;
4. `ped_check_killed` (`0x1F670`): at hit points ≤ 0 the actor becomes type 2 (death animation), with the sub-state set by the hit kind;
5. applies any pending turn (`ped_apply_pending_turn` `0x200C4`: heading −= the pending turn, then the next timer = 60 + rand%20 frames);
6. dispatches on the type;
7. moves by speed × heading (`0x2D67C`).

If the floor is more than 30 above the actor, it becomes type 14.

| Type | Spawned by | Behaviour | Confidence |
|---|---|---|---|
| 1 | m31/32, and after death | Wreck/body on the ground. A timer counts down, then it sinks (z+1 per frame) and is retired at +14. | Likely |
| 2 | death of any type | Death animations: sub-states 4/6/7/8 by hit kind; 5/7 are knocked into the air and fall back. | Verified |
| 3 | m41 | Pop-up turret. It waits until the player is within 14 (×32 units) on both axes, plays a 5-stage animation, and on frame 7 fires `0x22B2C` toward the player (sound 11). Then a random rest from `DS:F7CC`. | Likely |
| 4 | m43, ambient | Standing figure; animation only. | Likely |
| 5 | m36 (×1), `0x1E540` (×3 in lanes 0/1/2) | Gunner: waits, then a shooting animation with a projectile toward the player. | Likely |
| 6 | spawners `0x1D1BC` (m40), `0x1D316` (m37), `0x20DD4`, `0x2106C`, `0x212B0` | Dropped from above: falls until 20 above the floor, plays a landing animation, then becomes **type 8** facing the player. | Likely |
| 7 | ambient, `0x1E1A8`; `0x20AC8` (fixed spawn points, ≤ 50) | **Ordinary walker.** Speed 3. Follows the road graph by COLLDAT class like the cars, but on the **sidewalk lines** (`set_lane_offsets_for_block` `0x201E8`: ±160 from centre, or ±112 on blocks 0x43–44/0x49–4D/0x52–55). On straights it has a 1/128 chance per frame to cross to the other sidewalk (`0x1F2BC`, speed 4), then resumes. 8 directions × 4 walk frames from the district's second ped bank. | Verified (motion), Likely (crossing) |
| 8 | m42/45, ambient, type 6 landing | **Armed thug**, speed 4. Walks the roads (`ped_walk_by_road_class` `0x1BDB0`): a blocked probe at 32 units → turn 150–213°; random turns at junctions (`0x1FDB8`: ±45–89°, timer 16–31 frames). When the player is 2–15 (×32) ahead and within 6 laterally, it rolls rand&7: 0 → throw a grenade (sub-state 3, `0x1F040`: spawns `0x4D2A0` aimed at the player on frame 4); otherwise it may shoot (sub-state 2 → the type-5 routine). Cooldowns from `DS:F808`/`DS:F880`. PCITY uses a goal-seeking variant (`0x469B8`/`0x46AE0`, Unknown). Draws from the district's first ped bank. | Verified (structure), Likely (meaning) |
| 9 | m44 | Waits until the player is within 8 laterally and 32 in depth, then the grenade routine. | Likely |
| 10 | m60–63 | **Waiting fare.** Alternates two hail frames every 10 frames. When the cab is in its marker cell, it starts a fare (`select_district_fare_record`, timer 30 + rand%10), then sub-state 3 = `update_waiting_fare_pickup`. Only spawns when `DS:38DC` ≠ 0 (Likely: no passenger aboard). | Verified |
| 11 | ? | Exempt from range checks; large routine `0x13614`. | Unknown |
| 12–15 | various | `0x203B8`, `0x206B8`, `0x20830` (14 = fell inside geometry), `0x2096C`. | Unknown |

- Ped sprite banks (`DS:689C/68C4/68F4`, chosen per district by `DS:6980`), loaded into slots `0x933AC…0x933BC`:
  - CITY, KCITY, SCITY: PEDH1–4;
  - PCITY, WCITY: PEDK1–3 + PEDH4 + HOVRSET;
  - JCITY: PEDL1–3 + PEDH4 + SLUMLORD.
  - Verified from the tables. The district list there is `[CITY, KCITY, PCITY, JCITY, WCITY, SCITY] = [H, H, K, L, K, H]`.

### Vehicle sprite banks per type (Likely)
- The list at `DS:6858` holds 21 groups of {SPR name, slot} for vehicle types 0–20.
- Types:

  | Type | Bank | Type | Bank | Type | Bank |
  |---|---|---|---|---|---|
  | 0 | PUMTFR1 | 7 | CUBVSPR1/2 | 14 | CHOPSPR1 |
  | 1 | BOSSGUY1/2 | 8 | CAB1SPR | 15 | RMBKSPR |
  | 2 | CYCTSPR | 9 | COMPSPR | 16 | NOMTSPR |
  | 3 | 4X4SPR1 | 10 | OFF2 | 17 | TARGSPR1/2 |
  | 4 | CYCTWIN | 11 | SPINSPR1/2 | 18 | YZBKSPR |
  | 5 | MAKOCAM | 12 | BLIMSPR1/2 | 19 | MONSTSPR |
  | 6 | BTANKER1/2 | 13 | FALCSPR | 20 | JITNSPR |

- ENEMY.ENC kinds per district (type numbers):

  | District | Kinds 0–6 |
  |---|---|
  | CITY | 8, 6, 2, 4, 5, 18, 12 |
  | KCITY | 8, 0, 2, 4, 9, 13, 12 |
  | PCITY | 19, 15, 18, 3, 10, 11, – |
  | JCITY | 8, 16, 14, 1, 11, 5, – |
  | WCITY | 12, 17, 7, 20, 15, 14, – |

  So the yellow cab (type 8) is kind 0 in CITY, KCITY and JCITY.
- The group index = type mapping is Likely (21 groups for 21 types); not checked by rendering.

### Marker callbacks (DS:5D64): what each spawns
| Markers | Callback | Spawns | Confidence |
|---|---|---|---|
| 1–3 | `0x4C758` `marker_init_mine` | Mine (class 5, z 14), lane by selector 0/1/2 | Verified |
| 4–6 | `0x4CEEC` | Pushable obstacle (`init_hazard_pushable_cls0` `0x4CF18`: 2 hp, pushed along by cars) in lane | Likely |
| 7–9 | `0x4C9F4` | Explosive hazard, class 6 (`0x4CA38`, z −24), cell centre | Likely |
| 10–12 | `0x4CB54` | Explosive hazard, class 10 (`0x4CB7C`, z −12) | Likely |
| 13–18 | `0x4E780` | Tough hazard, class 8 (`0x4E7F4`, 1000 hp, z 16); a negative selector sets a flag | Likely |
| 19–30 | `0x4E944` / `0x4E918` / `0x4E870` / `0x4E970` / `0x4E99C` / `0x4EA2C` / `0x4E8BC` / `0x4E9C8` | Combinations: a second actor from `0x4EAA4`/`0x4EB1C`/`0x4EB8C`/`0x4EBFC`/`0x4EC6C` plus a mine or hazard | Likely |
| 31–32 | `0x1DF04` | Type-1 wreck at a random spot in the cell | Likely |
| 33 | `0x1788C` | ENEMY.ENC vehicle, kind 0, sub-state 3 (pre-wrecked) | Likely |
| 34 | `0x177AC` | **Parked vehicle**: kind `DS:42C6[district]`, sub-state 14 (target speed 0), heading along the road from `DS:42B2` | Likely |
| 35 | `0x17920` | Stopped vehicle, kind `DS:42D0[district][rand&1]`, random heading, sub-state 11 | Likely |
| 36 | `0x1E4C0` | Type-5 gunner | Likely |
| 37 | `0x1D474` | Spawner (`0x1D318`): drops a type 6 every 15–30 frames while the player is within 17 | Likely |
| 38 | `0x49894` | Flyer, kind `DS:B4EC[district]`, sub-state 22 | Likely |
| 39 | `0x4D0E8` | Road-only (class 1/2) actor, handler `0x4CF98`, class 2 | Unknown |
| 40 | `0x1D2B0` | Spawner (`0x1D1BC`): drops a type 6 every 30 frames from z −100 | Likely |
| 41 | `0x1DF98` | Type-3 pop-up turret | Likely |
| 42, 45 | `0x1E020` | Type-8 armed thug | Verified |
| 43 | `0x1E430` | Type-4 standing figure | Verified |
| 44 | `0x1E6A4` | Type-9 grenadier | Likely |
| 48 | `0x48CD4` | Flyer, kind 5; selector 1 = patrol along the road (Likely) | Likely |
| 50, 53 | `0x4EDF0` | Turret facing the road/player (handler `0x4ECDC`) | Likely |
| 51, 55 | `0x4DF6C` | Handler `0x4DD90` | Unknown |
| 54 | `0x4E574` | PCITY only, handler `0x4E430` | Unknown |
| 60–63 | `0x1E62C` | **Waiting fare** (type 10) | Verified |
| 46, 47, 49, 52, 56–59 | none | – | Verified |

### Corrections to earlier docs
- `select_traffic_vehicle_sprite_parts` (`0x44D40`) is called **only from `show_city_map`** (`0x50D80`, `0x50DEA`). It builds the passenger (BODA) portrait, not traffic. RESEARCH §19 "traffic vehicles are layered BODA sprites" is wrong. Verified by xrefs.
- `DS:FC28` is the x field of a record that starts at `DS:FC20`.
- Marker callback addresses in TRAFFIC.md are +0x10000 (fixed there).

### Unknown / not done
- The game's frame rate (it is measured at run time; only raw frame counts depend on it).
- Vehicle sub-states 8 (spun out, Likely), 9, 17, 19 (hit by the cab, Likely), 22 (flyer), 23. Who sets attack mode 1. The volley and bomb-trail pattern tables (`DS:5B60`, `DS:5C34`). ENEMY.ENC damage words 5, 7, 8.
- Types 11–15.
- `0x16314` (Likely: turn around).
- Marker 39, 51/55 and 54 handlers.
- Nothing was confirmed at run time (no DOSBox debugger session).

## 2026-11-26: fares (pay, timer, destinations)
Builds on Seabrook's notes on pickup and fare selection (SB README:173-182). Addresses are run-time. Confidence: Verified unless marked.

**Constants from GAME.ENC.** `load_game_enc` (`0x455FC`) reads GAME.ENC as 183 plain words. `reset_district_state_table` (`0x45340`) copies the per-district values when a district starts.

| | CITY | KCITY | PCITY | JCITY | WCITY |
|---|---|---|---|---|---|
| Rate per cell (words 173–177 → `DS:8C4E`) | 20 | 15 | 15 | 30 | 40 |
| Time factor (words 178–182 → `DS:37A0`) | 70 | 140 | 55 | 90 | 100 |

- Word 0 is the starting cash (`DS:3926` = 10).
- Words 5–124 and 125–172 are two 4-word tables (30 and 12 rows) that look like the shop stock: price, then three values, e.g. 549/3/300/1 (Likely; not decoded).

**The fare flow:**
1. **Hail.** A fare (type-10 actor from markers 60–63, `fare_waiting_hail_update` `0x1F918`) waves until the cab is in its marker cell. Then the passenger is chosen (Seabrook: a special job, or an ordinary fare `rand%80 + 1` whose line comes from FARE.ENC), the elapsed time (`DS:34FE`) is reset, and the time limit `DS:3500` = **30 + rand%10 s**. The actor waits (sub-state 3).
2. **Boarding.** `update_waiting_fare_pickup` (`0x1FA7C`) sets "pending" while the cab is in that cell with |speed| < 10. The map screen (`show_city_map` `0x50260`) then takes the passenger aboard (`DS:8C4C` = 1, sound 28). The map shows the BODA portrait (`select_traffic_vehicle_sprite_parts`).
3. **Destination.** `pick_fare_destination_marker_cell` (`0x52FEC`) scans the MAP from a cursor that persists between calls. It stops at a cell whose marker is 60–63 when `rand < 20` (about 8% per candidate) and returns that cell's centre. The draw is repeated until the destination is **8–49 cells** from the cab (straight-line, in cells) and is not the cab's own cell. Special jobs instead use a fixed cell or a mission box, by the first hex digit of their dialogue line.
4. **Price.** With d = the rounded straight-line distance in cells: base = rate × d, and price = base + base × (rand(0–15) − 7) / 256, so **±3 %** (`DS:38E8`).
   - Example: a 30-cell CITY fare pays about 600.
   - Fare kinds 2, 3 and 5 keep a fixed price from their job record.
5. **Time limit.** `DS:3500` += time factor × (d × 11 / 10) / 100 seconds.
   - Example: CITY 30 cells → 30–39 + 23 = 53–62 s; KCITY 30 cells → 30–39 + 46 s.
   - In WCITY while `DS:38DC` < 20, the limit is instead elapsed + **600 s**.
6. **Clock.** `fare_timer_tick_late_penalty` (`0x53108`) adds 1 to the elapsed time each time the game clock `DS:33F4` changes (seconds: the dash shows limit − elapsed as MM:SS, `draw_dash_fare_timer_and_cash` `0x2F3A0`). Once the limit has passed, **the fare drops by 10 every second**, down to 0. The dash shows the running fare while a passenger is aboard, the cash otherwise.
7. **Delivery.** The map screen opens on the destination cell (`DS:34F8`). Within the limit the result is state 3 (on time); after it, state 6 (late). A special job pays 0 when late. Any other cell gives state 4 (wrong place, nothing paid).
8. **Payout.** The fare counts into the cash 5 per frame (1 per frame below 5). The passenger actor is then retired. A late special job marks its alternate record (`0x45B58`); otherwise the special index advances (`0x45B18`) and `DS:38E2` (fares done, Likely) increments.

**Special jobs** (`update_special_job_state` `0x4601C`; job records from FARE%d.ENC and `MISSIL%d.IMG` via `load_missil_job_record` `0x454E8`):
- A minutes:seconds job clock (`DS:38F4`/`38FA`, 59 s per minute). When it runs out, the job is cancelled (mission state `DS:390A` and the kill count = 0) and ticker message 3 is shown (`0x2FBDC(3)`): the job fails, play goes on (corrected 2026-11-28; it is not a game over).
- The target is a cell box (`DS:3902..38FA` × `38FE..38F4`). Results: 1 = failed (the cab takes 100 damage via `0x31F88`), 2 = done (`0x466C4`), 4 = time up.
- The job kinds 0–12 in the map screen switch set the mission state `DS:390A`, e.g. kind 2 adds 30 s per item, kind 7 adds 30 s.
- `DS:38DC` starts at 60 (`initialize_district_for_play`) and is re-read from the job file. Ambient fares only spawn while it is non-zero (`marker_init_m60_m63`). Its meaning is **Unknown** (a quota or a day clock, Likely).

**Unknown:**
- The cab's speed units in the "< 10" pickup test (the dash speed value, Likely).
- What exactly `DS:38DC` counts.
- The shop tables in GAME.ENC.
- The job-kind meanings 0–12.

## 2026-11-26: shops (BSTOCK.ENC, GAME.ENC stock tables)
> **Corrected 2026-11-28 (follow-up 2 ▸ 5):** the row names in this section are one row late (the texts were read from DS:3CB8 instead of DS:3CA4). Rows are 0 roof cannons, 1 hood, 2 missiles, 3 mines, 4 saw and bumper bombs, 5 headlight guns. The numbers and the per-slot behaviours are right.

**BSTOCK.ENC** (500 bytes = 250 plain words, all 0/1; Verified). `load_bstock_enc` (`0x12BB4`) reads 50 words per district (`district × 50`):
- words 0–29 → `DS:3C40`: the **weapons shop** stock, 6 rows × 5 columns;
- words 30–49 → `DS:3C7C`: the **repair shop** stock, 4 rows × 5.

1 means the item is for sale in that district. The shop cursor (`shop_next_item_in_stock` / `shop_prev_item_in_stock`, `0x12768`/`0x127D8`) skips columns whose flag is 0. Column 4 is always 0.

**Prices** (`shop_draw_price` `0x1166C`; GAME.ENC words 5–124 → `DS:25B0`, 30 × 4 words, and words 125–172 → `DS:1558`, 12 × 4; Verified formulas):
- **Weapons shop** (shop type `DS:3C34` = 3), item = row × 5 + column:
  - buying the item costs word 0;
  - ammo for rows 0–4 costs quantity × word 3;
  - for row 5 the cost is ceil(quantity / word 2).
- **Repair shop** (type 1), entry = row × 3 + column:
  - row 0 (repairs) costs quantity × entry 0's word 3 (**5 per unit**);
  - other rows cost word 0, or quantity × word 3 in the quantity mode.

**Items.** Names come from the shop text tables `weapon_shop_item_text` (`DS:3CB8`) and `repair_shop_item_text` (`DS:3D94`).
- The weapons-shop alignment is **Likely**: it fits all zero-price slots except two. Slots 17 and 18 have a price but "EMPTY" text, and the HMG 50 slot has text but no price.
- The four words per weapon item are **price, damage per hit, max ammo, ammo price per unit** (Verified 2026-11-26: see "Cab weapons" below). For row 5, word 2 is also the purchase divisor and word 3 the quantity step.

| Weapons shop | Col 0 | Col 1 | Col 2 | Col 3 |
|---|---|---|---|---|
| Row 0 hood weapons | Gel lobber 549 (3, 300, ammo 1) | Flamethrower 249 (10, 35, 3) | Mortar 849 (6, 300, 2) | Photon spinner 1199 (0, 5, 100) |
| Row 1 missiles | Ballistic 399 (10, 50, 4) | Targeted 949 (1, 400, 1) | Remote bomber 2599 (0, 5, 500) | Multi-target 999 (8, 50, 10) |
| Row 2 mines | Hover mine 349 (20, 10, 18) | Matter disruptor 529 (30, 15, 20) | Spike mine 439 (50, 10, 30) | Roller mine 989 (30, 10, 70) |
| Row 3 close range | Power saw 399 (10, 10, 5) | Bumper bombs 1899 (0, 10, 50) | ? 199 (10, 30, 4) | ? 699 (20, 25, 20) |
| Row 4 front guns | Headlight MG 22 cal 899 (1, 150, 5) | MG 33 cal 899 (0, 3, 200) | MG 50 cal (no price) | – |
| Row 5 shells | 20 mm 199 (1, 250, 10) | 10 gauge 899 (2, 300, 5) | 60 mm 1099 (3, 350, 5) | Shocker ammo (no price) |

| Repair shop | Col 0 | Col 1 | Col 2 |
|---|---|---|---|
| Row 0 | Repairs, 5 per unit | – | – |
| Row 1 batteries (Likely, from the text) | 249 (30) | 799 (60) | 2099 (90) |
| Row 2 armour | Steel 349 (100) | Titanium 899 (200) | Plastisteel 1099 (400) |
| Row 3 | Nitro, 100 each (3) | – | – |

The bracketed numbers in the weapons table are (damage, max ammo, ammo price per unit). In the repair table they are word 2, the item's maximum (Verified: `shop_adjust_quantity` caps the bought amount at it; Likely battery capacity and armour points).

**What each district sells** (BSTOCK; the first item of every row is always stocked):
- **CITY:** gel lobber, flamethrower, mortar; ballistic, targeted, multi-target missiles; hover mine, matter disruptor, roller mine; saw, slot 17; MG 22; all three shells. Repair shop: repairs, all three batteries, steel + titanium armour, nitro.
- **KCITY:** gel lobber, ballistic missile, hover mine, saw, slot 17, MG 22, 20 mm and 10 gauge. Repair shop: repairs, the first battery, steel armour, nitro.
- **PCITY:** gel lobber, flamethrower; ballistic, multi-target; hover mine, disruptor; saw, slot 17; MG 22; 20 mm, 10 gauge. Repair shop: as CITY.
- **JCITY:** everything except bumper bombs, MG 50 and the Shocker. Repair shop: all items.
- **WCITY:** everything JCITY has, plus bumper bombs. Repair shop: all items.

Damage and ammo are in GAME.ENC (see "Cab weapons"). The descriptions give flavour ranges, e.g. ballistic missile 1.7 km, mortar 28 m, gel lobber 40 m.

## 2026-11-26: cab weapons
> **Corrected 2026-11-28 (follow-up 2 ▸ 5):** the row names in this section are one row late (the texts were read from DS:3CB8 instead of DS:3CA4). Rows are 0 roof cannons, 1 hood, 2 missiles, 3 mines, 4 saw and bumper bombs, 5 headlight guns. The numbers and the per-slot behaviours are right.

**Inventory** (`DS:15B8`, one 8-byte slot per weapon row 0–5): `+0` = the fitted item (1-based column, 0 = none), `+4` = ammo.
- `shop_install_weapon` (`0x1200C`) fits an item with full ammo (word 2) and makes its row the selected weapon (`DS:3884`, except row 5).
- `shop_adjust_quantity` (`0x123E8`) caps ammo buys at word 2. `shop_confirm_purchase` (`0x1284C`) takes the cash.
- The repair shop fills the `DS:258C` rows (batteries, armour, nitro) up to their word 2, and repairs (`DS:3920` += quantity × 4) up to 100.

**Firing.** `handle_driving_action_keys` → `cab_fire_weapon_row` (`0x2D454`, the selected row, only with ammo > 0).
- Every hit goes through `cab_projectile_hit_test` (`0x2DD18`: actor overlap first, then the wall trace).
- `apply_cab_weapon_damage` (`0x2E1F8`) subtracts the fitted item's **word 1** (GAME.ENC) from the target's hit points and stores the hit kind (row + 1). The hit kind picks the target's death animation (`ped_check_killed`). **Verified.**
- The reload between shots (`cab_start_weapon_reload` `0x2E100`) comes from a per-item table at `DS:7038`, in twelfths of a second:
  - hood weapons: flamethrower 0.5 s;
  - missiles: ballistic 0.42 s, remote bomber 1.67 s, multi-target 1/12 s;
  - mines: 0.83 s each;
  - power saw 0.83 s, bumper bombs 3.3 s, and the other two row-3 items 0.83 s.
  
  The gel lobber, mortar, targeted missile and front guns have their own rules, below.

| Row | Item | Damage | Max ammo | Behaviour (Verified structure; ranges Likely) |
|---|---|---|---|---|
| 0 hood | Gel lobber | 3 | 300 | Hold to fire: a stream of gel blobs (±1° spread), 1 ammo per frame. Each frame also does a 20-step hitscan of 56 units (`0x29044`, about 70 m). |
| 0 | Flamethrower | 10 | 35 | A short flame (handler `0x294F8`): grows over 5 frames, then travels at speed 112 for up to 5 s; it ends at a wall. |
| 0 | Mortar | 6 | 300 | Like the gel lobber, but each shot is a shell with a random arc from `DS:6480`. |
| 0 | Photon spinner | 0 | 5 | Centred on the cab with a 512-unit (one-cell) hit box (`0x297BC`). How it does damage is Unknown (it isn't word 1). |
| 1 missiles | Ballistic | 10 | 50 | Launch speed 8, then its own flight (`0x299B8`). |
| 1 | Targeted | 1 | 400 | One in flight at a time. Hit box 80; steers (`0x2A1E8`). |
| 1 | Remote bomber | 0 | 5 | Launched like the ballistic; drops bombs (`0x29CC8`). The bomb damage isn't word 1 (Unknown). |
| 1 | Multi-target | 8 × charge | 50 | One at a time. Hold fire to charge up to 8. Damage is word 1 × charge, and the charge also sets the hit box (`DS:64A4/64AA`). |
| 2 mines | Hover mine | 20 | 10 | Thrown 100 units ahead along the cab's heading (`0x278B8`). |
| 2 | Matter disruptor | 30 | 15 | Hit box 32, lies on the floor (`0x282D0`). |
| 2 | Spike mine | 50 | 10 | Dropped behind (`0x27A80`). |
| 2 | Roller mine | 30 | 10 | Rolls along the heading (`0x27A80`). |
| 3 close | Power saw | 10 | 10 | Hit box 24×32 at bumper height, 90-unit reach (`0x23A08`). It runs 90 frames per ammo, then stops at a wall or after hitting. |
| 3 | Bumper bombs | 0 | 10 | Hit box 256; arms for 60 frames, 80 units ahead (`0x23DF0`). Damage Unknown (not word 1). |
| 3 | Slot 17 (no text) | 10 | 30 | Three shots at −16°, 0° and +16°, reach 90 (`0x23BD0`). |
| 3 | Slot 18 (no text) | 20 | 25 | Hit box 24×32, moves along the heading (`0x2452C`). |
| 4 front | Headlight MG 22 cal | 1 | 150 | While fire is held: 1 ammo per 8 frames, muzzle flash on. The hit itself is handled elsewhere (Unknown). |
| 4 | Headlight MG 33 cal | 0 | 3 | Fires the selected shell type (`DS:15DC`, from row 5) alternately from the left and right gun (`0x235EB`, table `DS:7010`). |
| 5 shells | 20 mm / 10 gauge / 60 mm | 1 / 2 / 3 | 250 / 300 / 350 | The **roof gun**, fired with Space (see "closing the remaining unknowns"). |

- Hood, missile and mine shots use sound 7 or 19; the flamethrower uses 29; the photon spinner 22.
- Damage scale: cars have 10–56 hit points (ENEMY.ENC). So a spike mine (50) kills almost anything, and the 22-cal gun (1) needs 10–50 hits.

**Unknown:**
- How the photon spinner, remote-bomber bombs and bumper bombs do their damage.
- The 22-cal gun's hit code.
- The flight handlers' speeds and turn rates (`0x299B8`, `0x2A1E8`, `0x29CC8`).
- The names of slots 17/18.
- The fire keys (in `handle_driving_action_keys`, not read).

## 2026-11-26: mission scripting (special jobs)
There is no script language. A mission is a **special fare**: a dialogue line in `FARE%d.ENC` plus a numeric record in `MISSIL%d.IMG`, run by a fixed state machine in the EXE. Confidence: Verified unless marked.

**Files** (per district, `%d` = district index):
- **`FARE%d.ENC`** (XOR 0x55 text). Each job is a `/ TITLE` line and 6 quoted lines: offer, refusal, briefing, contents, success, failure. There are A and B variants of each.
  - The first two characters of the offer line are hex digits: **job kind**, then **MISSIL record**.
  - Examples: `TELECOM GADGET A` = `70` (kind 7, record 0); `TANKER A` = `31`.
  - `read_fare_dialogue` picks the A/B variant, and `show_city_map` parses the digits into `DS:390E` (kind) and `load_missil_job_record` (`0x454E8`).
- **`MISSIL%d.IMG`** is text, not an image. Records are separated by `:`, and the values are `,`-prefixed integers. `load_missil_job_record` (`0x454E8`) skips to record N, reads the first value into `DS:38DC`, and the rest into `DS:3140[]`:
  - **v0–v3:** the target box (x from v0 to v1, y from v2 to v3, in cells; `DS:3902/38FA/38FE/38F4`). A single cell is a destination; a box is a zone.
  - **v4:** the pay. 500 or 1000 in the shipped files; jobs pay this fixed amount instead of the distance fare.
  - **v5:** the number of target actors (kind 3), which also adds v5 × 30 s to the fare limit. Delivery records have 10 here (use Unknown).
  - **v6…:** for each target, **9 values**: x cell, y cell, ENEMY.ENC vehicle kind (0–6), variant/flag (`+0x66` byte), heading (degrees), front gun type, rear weapon type, hit points, cruise speed.
    - Example: `,62,25,1,0,270,0,0,100,24` = a kind-1 vehicle (BTANKER in CITY) at (62, 25) facing 270°, unarmed, 100 hp, cruise 24.
    - Target vehicles are persistent (`+0x70` = 2), so they aren't retired by distance, and they use attack mode 6 (wander inside the box).
  - **The first value** is 60 for an ordinary job and 10 for the **district's last job** (Likely). After a job with a value under 20 is delivered, `DS:38DC` becomes 0 and no more fares spawn. In WCITY a value under 20 also gives a 10-minute limit.

**Job order** (`select_district_fare_record` `0x45AA4`, SB):
- The progress byte `DS:38D8` (low 7 bits) is the next job index. There are **CITY 7, KCITY 7, PCITY 9, JCITY 11, WCITY 8** jobs (`DS:AE3D[district]`), matching the record counts in MISSIL0–3.
- A job is offered only when the cooldown `DS:37AC` is below 0. After an offer it is set to `DS:AE38[district]` = 1, and each finished fare lowers it by 1. So there are **two ordinary fares between jobs** (Likely from the arithmetic).
- Delivering on time advances the index (`fare_done_advance_special_index`). A late or failed job sets bit 7 (`fare_late_mark_special_alternate`), so the job is offered again with its B text.

**Job kinds** (`show_city_map` switch on kind − 1 → mission state `DS:390A`; `start_special_job` `0x45B9C` → `update_special_job_state` `0x4601C`):

| Kind | Example titles | Setup | Win / lose |
|---|---|---|---|
| 1 | BOULEVARD, YELLOW BIKE HIT, PARKDALE GUY, TANK BOSS | Spawns **one target vehicle** from the first actor line at the destination (state 4); job clock 50:00 | Win when it is destroyed (`DS:390C` counts live targets; each kill lowers it) |
| 3 | TANKER, RESERVOIR, DRIVE IN HIT, BANG GANG, CANYON, CHOPPERS, CARBON GANG, ROSEDALE GANG, FORKLIFT, CUBE VAN | Spawns the **v5 target vehicles**, one per frame (state −1 → 1); clock 30:00; +v5 × 30 s on the fare limit | Win when all are destroyed |
| 5 | TOWER, DISTILLERY, TV STATION BOMB, SCHOOL, WATER BOMB, FINAL | **Bomb** run (state 3); clock 50:00 | Drop the bomb inside the box → blast there (`job_bomb_blast_at_target`) and win. Dropped outside → lost. If the clock runs out first, the bomb goes off in the cab: **100 damage** and no pay |
| 7 | TELECOM GADGET, UNMARKED PACKAGE, DELIVER CD'S, PIZZA, BEER, PLUTONIUM, FOOTBALL, COFFIN, DOUGHNUTS | **Delivery** to the box cell (state 7); clock 50:00 | Delivered on time pays v4; late pays 0 |
| 8 | HOVERBOY, HOVER BOY 2 | Spawns a **rival hover-boarder** (type 11, `job_spawn_hoverboy_rival`) at the destination (state 5); clock 5:00; +30 s on the fare limit | Win when it is destroyed (Likely) |
| 6 | RING O TREES | Spawner `0x20DD4` (state 6, up to 30, clock 50:00); +60 s on the fare limit | Unknown |
| 9 | DUMP A LUMP | Spawner `0x4F524` (state 9, count 15, clock 5:00) | Unknown |
| 2, 4, 10–13 | none in the shipped files: 2 and 4 have no setup; 11 is a box drop (state 2, win if dropped inside the box); 10 and 13 use fixed-position droppers (`0x2106C`/`0x212B0`); 12 is a pedestrian crowd (`0x20AC8`); 10, 12 and 13 add +60 s | | |

- **Job clock:** `DS:38FA` minutes and `DS:38F4` seconds, ticked once per real second (`DS:33F4` = BIOS ticks × 5 / 91). When it reaches 0:00 the job is cancelled and ticker message 3 shows (`0x2FBDC(3)`, corrected 2026-11-28: not a game over).
- **Box results** (`DS:31B8`): 1 = blew up in the cab, 2 = done, 3/4 = wrong place or time up.
- **HUD:** `DS:37C0` = 2 and a message number `DS:7156` (6–15) show the job's on-screen text (`0x2FBBC`).

**Unknown:**
- What kinds 6 and 9 ask the player to do.
- The use of v5 in delivery records.
- The variant/flag value in actor lines.
- How the bomb is dropped (which key, `DS:31BC`).
- What winning the district's last job unlocks (the exit/password flow: `WELCOME TO THE EXIT` strings at `DS:411C`).

## 2026-11-26: bays, the exit password and the district order
Builds on Seabrook's `level_exit` functions (the password text input and compare). Confidence: Verified unless marked.

**Bays.** `check_enter_bay` (`0x26514`) runs when the cab moves into a new cell.
- It looks the cell up in the district's bay table (`DS:625C[district]`: triples of cell x, cell y, type; 99 ends the list).
- The cab's heading must be within ±30° of the bay's own heading. If not, nothing happens.
- What the bay type opens, through the screen request `DS:380C`, which `game_main` dispatches (table `0x1014C`):

| Bay type | Opens |
|---|---|
| 4 | The **exit gate** (request 3, `run_exit_password_screen`). |
| 10–14 | A **bay link** straight to another district (`bay_link_to_district` `0x31D70`, table `0x310D0`): 10 → CITY, 11 → KCITY, 12 → JCITY, 13 → PCITY, 14 → WCITY. `0x31174` places the cab at the matching bay. |
| Anything else | A **shop** (request 1, `run_shop_screen` `0x10DF4`, Likely; weapons or repair, by bay). |

- Request 2 is the city map (a fare boarding or delivering). Request 4 is leaving the tunnel (below).

**The exit gate** (`run_exit_password_screen` `0x12D04`, `exit_password_screen_tick` `0x12F94`, `process_exit_password_input` `0x1317C`, `compare_exit_password` `0x13374`):
- It plays `BAYLINK.KPG` and asks for a password of up to 40 characters. The check compares against the district's entry in `DS:413C` (corrected 2026-11-27: it is a prefix match, and the screen only types capitals; see "the tunnel exit, the exit screen texts").
- **Wrong:** "INCORRECT...2 ATTEMPTS LEFT", then "THIS IS YOUR FINAL ATTEMPT". The third failure throws you out of the screen; the code shows no other penalty. **Escape** aborts.
- **Right:** "ACCESS TUNNEL OPENED", or in WCITY "EXTERNAL ACCESS GRANTED". Then `enter_access_tunnel` (`0x2C750`) runs:
  - it saves the current district in `DS:313E`;
  - it loads **district 5, SCITY** (the access tunnel: SCITY is the link between districts, not a district of its own);
  - it puts the cab at a tunnel start cell that depends on the district you came from (`DS:6D78`): CITY (3, 1), KCITY (58, 7), PCITY (85, 4), JCITY (90, 2), WCITY (118, 3).
- **The passwords** are the exit table's strings. The game hands each one out in the success text of that district's **last job** (`FARE%d.ENC`):

  | District | Password |
  |---|---|
  | CITY | 'THE MEEK SHALL INHERIT ZILCH' |
  | KCITY | 'OMNICORP IS ALL KNOWING' |
  | PCITY | 'KEEP THE OPRESSOR OPRESSING' (sic) |
  | JCITY | 'HAVE YOU HAD YOUR HYDERGINE TODAY' |
  | WCITY | 'KEMO CITY A NICE PLACE TO VISIT' (the final one) |

  A failed last job's text says "NO EXIT PASSWORD FOR YOU!".

**Leaving the tunnel.** Request 4 is raised at `0x3FD2F` when a per-block state byte (`DS:A1570`, reset per district by `reset_district_state_table`) goes above 0x94. Likely: when the cab reaches the tunnel's far end. `game_main` (`0x10574`) then:
- **from WCITY** (saved district 4): `play_ending` (`0x10918`), which plays `END.FLI`, the story stills, the scrolling ending text and the 4 credit images (`CRED1.IMG`…);
- **otherwise:** `leave_tunnel_to_next_district` (`0x2C854`) loads the next district from `DS:6DA0[saved]` = [3, 2, 0, 4, 1].

**So the campaign order is KCITY → PCITY → CITY → JCITY → WCITY → ending** (Downtown → Parklands → Old Kemo → Projects → Wharf). This matches the review order in the roadmap. Each move goes through the SCITY tunnel.

**Dropping a package or bomb.** In `handle_driving_action_keys` (`0x2CE2F`), an action key calls `job_drop_package` (`0x3224C`). It works only in job states 2, 3 and 7 (box drop, bomb, delivery), once per job (`DS:E9C8`), with sound 38.
- The package is thrown from the cab with the cab's velocity ÷ 8, upward speed −5 and forward speed 48.
- `dropped_package_update` (`0x32324`) lets it fall. When it lands it records its cell (`DS:31BC/31BE`), and `update_special_job_state` checks that cell against the job box.
- Dropping the package in a delivery job (state 7) cancels the job (Likely).

**Unknown:**
- Which key drops; the scan code is read before `0x2CDF0`.
- The exact tunnel-end trigger.
- Bay tables `DS:625C` per district (not dumped).
- What the third failed password does beyond closing the screen.
- How SCITY's own map is used (traffic is off there: `actor_scanner_5phase` skips district 5).

## 2026-11-26: closing the remaining unknowns
These results correct or complete the earlier sections. Confidence: Verified unless marked.

**Driving keys** (`handle_driving_action_keys` `0x2CB64`). The key flags are an array indexed by scan code at `DS:1458`; the base is anchored by Seabrook's note that Enter (1Ch) is the horn.

| Key | Scan code | Action |
|---|---|---|
| Ctrl | 1Dh | Fire the selected weapon (hold) |
| Alt | 38h | Select the next fitted weapon row 0–4 (`0x2D4CC`) |
| Space | 39h | Fire the **roof gun**: the row-5 shell weapon, a burst of 4–6 rounds, one burst at a time (`0x26D40` → handler `0x26F28`) |
| Tab | 0Fh | **Nitro**: speed 700 for 40 frames, uses one nitro from the repair shop (sound 30) |
| Z | 2Ch | Hover hop (`start_player_hover(32)`) |
| E | 12h | **Drop**: in a bomb, box or delivery job (states 2, 3, 7) it throws the package or bomb (`job_drop_package`). With any other passenger aboard it **throws the passenger out** (the fare is lost). With no passenger it is `0x2EB28` (Unknown) |
| M | 32h | City map (not in SCITY or after a game over) |
| Enter | 1Ch | Horn (sound 15; SB) |
| C | 2Eh | Next CD track |
| T | 14h | During a destroy-targets job (state 1): `0x2FE20` (Likely: show the targets) |
| Q / W | 10h / 11h | `0x3D224` / `0x3D274` (Unknown; they also reset `DS:33EC`) |
| P | 19h | Pause (Likely) |
| Esc | 01h | Quit request (`DS:393C`) |
| F10 | 44h | Sound 34 (Unknown) |

**Corrections to "cab weapons":**
- Row 5 (the 20 mm, 10 gauge and 60 mm shells) is the **roof gun on Space**, separate from the Ctrl weapon. It is not ammo for the 33-cal gun.
- The row-4 guns fire with Ctrl like the other rows.

**Corrections to "bays":**
- A bay is a **wall face**. `check_enter_bay` matches the texture bank and image that the cab's wall contact last hit (`DS:3914`/`DS:3908`, written by `trace_district_wall_contact`) against the district's bay table (`DS:625C`: bank, image, type; 99 ends it).
- **Bay types** (= the shop-type codes): 1 = repair shop, 3 = weapons shop, 4 = exit gate. Types 10–14 (district links) appear in no shipped table, and SCITY's table is empty.

  | District | Repair shop | Weapons shop | Exit |
  |---|---|---|---|
  | CITY | bank 5 images 2–3 | bank 12 images 6–7 | bank 5 images 4–5 |
  | KCITY | 5/2–3 | 10/6–7 | 10/9–10 |
  | PCITY | 3/8–9 | 2/6–7 | 3/10–11 |
  | JCITY | 3/0–1 | 2/8–9 | 2/10–11 |
  | WCITY | 1/2–3 | 1/6–7 | 1/4–5 |

- **Tunnel exit:** request 4 is raised when the cab's block has a value above 0x94 in the per-block state table `DS:A1570`. That table is filled per district by `reset_district_state_table` from the list at `DS:AE20`. Likely: SCITY's tunnel-end blocks carry these values.

**Weapon damage, completed:**
- The ENEMY.ENC damage words are used as follows:
  - word 0: enemy bullets;
  - word 3: explosions (rockets, map mines);
  - word 4: enemy missiles;
  - word 5: the spin-attack shots (`0x21E90`);
  - word 7: **pedestrian grenades** (`0x4D488`, inside the grenade handler `0x4D2A0`; corrected 2026-11-27, it was first logged as the wall-gun tracers);
  - word 8: the bombs of the marker-53 low bomber (`0x4F17F`, inside the bomb handler `0x4F07C`);
  - word 9: dropped mines (0).
  
  Each is read as a dword shifted right 16, i.e. the next word.
- **Bumper bombs** (`0x23DF0`) set the hit points of any car or pedestrian they touch to 0: an instant kill (hit kind 7 for cars, 2 for pedestrians).
- **Remote bomber** (`0x29CC8`): after its flight the bombs drop. For 3 frames, `DS:3894` = 1 kills every non-wreck actor inside a 1024-unit (64 m) box around the bomb (`0x20164`).
- **Photon spinner** (`0x296AC`): steps an animation table (`DS:423E`). At step 7 it launches a beam (`0x354B4`) at speed 240, and `0x243AC(1)` applies the effect. The effect itself is Unknown (Likely an area kill like the bomber).
- **Attack mode 1** (tail and shoot) is **never assigned**: every writer of `+0x64` sets 0, 2, 3 or 4. Likely dead code.

**Job kinds 6 and 9 (Likely):**
- **RING O TREES** (kind 6): a spawner (`0x20DD4`) drops up to 60 gang members from the sky, one every 5/12–9/12 s. They land and turn into armed thugs. The job is won after **30 kills** (`DS:390C` = 30, lowered by each kill of a counted actor). The success text ("YOU ROPED THEM DOGIES") fits.
- **DUMP A LUMP** (kind 9): a spawner (`0x4F524`) places **15 objects** (marker-54 actors: collision class 7, 1 hp, persistent) at fixed park positions (`DS:C6C2` + 0x4700/0x2B00). Destroy them all.

**Remaining markers and types (Likely):**
- **Marker 39** (`0x4CF98`): a road trap. While the cab is in the same 3-cell (4 cells when fast) square, it throws a grenade (`0x4D2A0`) every 1.7 s.
- **Markers 51/55** (`0x4DD90`): a missile post. Every 2.5 s it fires an enemy missile toward the cab's side (east or west), sweeping 8 angles.
- **Marker 54** (`0x4E430`): the PCITY "lump" object above.
- **Type 11:** the hoverboy rival (job kind 8).
- **Type 12** (`0x203B8`): a timed bomb on the ground; when its timer ends it does 12 damage to the cab within 200 units.
- **Type 13** (`0x206B8`): a dropped thug landing; it then becomes type 8.
- **Type 14** (`0x20830`): falls under gravity, then becomes a type-1 wreck.
- **Type 15** (`0x2096C`): sinks below the floor and is retired.

**Still Unknown after this pass:**
- The photon spinner's damage; the 22-cal gun's hit code; the missiles' flight speeds and turn rates.
- Keys Q, W, F10 and E with no passenger.
- The hoverboy rival's behaviour.
- The volley and bomb-trail pattern tables (`DS:5B60`, `DS:5C34`).
- What v5 means in delivery job records.
- The original's frame rate.
- Run-time confirmation of anything.

## 2026-11-26: the marker scan and marker vehicles (for roadmap B2)
Confidence: Verified (disassembly, and the tables are checked against SKIPIT.EXE by `Marker_tables_match_the_exe`) unless marked.

**Which cell is scanned** (`select_actor_scan_cell` `0x25590`, used by scanner phases 1 and 4):
- The cell is **5 cells ahead** of the cab along its heading, snapped to 90° (heading 0 = +y, 90 = +x, 180 = −y, 270 = −x).
- Sideways it is offset by column − 2 (−2…+2). The offset always counts along the positive x or y axis, whichever way the cab faces (offset table `DS:6064`: 4 headings × 5 columns of (dx, dy)).
- The column steps through the list at `DS:60B4`: 2,2,2,1,2,3,2,2,1,2,3,1,2,2,2,1,0,3,2,3,1, then 99, which wraps it to the start. So the centre column is scanned most often.

**Spawning** (`allocate_map_marker_actor` `0x253E8`):
- The MAP word must have a marker (word >> 10 ≠ 0) and its used bit 0x80 clear.
- The actor goes into the first free slot of the 20-entry list at `DS:30F8`. So marker actors share their slots with the ambient cars and pedestrians.

**Marker 34, parked vehicle** (`0x177AC`):
- kind = `DS:42C6[district]` = CITY 1, KCITY 1, PCITY 0, JCITY 3, WCITY 1 (BTANKER, PUMTFR1, MONSTSPR, BOSSGUY, TARGSPR1);
- variant 3 (the best-armed one), sub-state 14;
- placed at the cell centre (corner + 256 on both axes).
- Its heading is the word at `DS:42B2 + 12·(class − 1)`, where class is the COLLDAT class of the cell (`read_current_district_cell` → `DS:37BE`). That gives class 1 → 270 and class 2 → 0; any other class reads past the table into `DS:42C6`.
- **Open question:** by our naming, class 1 is a N–S straight, yet 270 is along −x. Either the parked car faces across the road, or our axis naming is off for this table. The port faces it along the lane until this is checked by eye.

**Marker 35, stopped vehicle** (`0x17920`):
- kind = `DS:42D0[district][rand & 1]`: CITY 4/5, KCITY 1/3, PCITY 0/3, JCITY 1/2, WCITY 4/5;
- variant rand % 4, sub-state 11;
- random heading (a random byte);
- cell centre.

**Markers 38 flyers:** kind = `DS:B4EC[district]` = 6, 6, 5, 4, 0. Those are the blimp in CITY, KCITY and WCITY and the spinner in PCITY and JCITY.

## 2026-11-27: pedestrian combat
Confidence: Verified (decompile) unless marked. The two animation tables are checked against SKIPIT.EXE by `Ped_combat_tables_match_the_exe`.

**Armed thug (type 8, `0x1B7EC`)**, sub-state 1 = walking:
- Its timer `+0x52` counts down each frame. Once it is out, the thug checks the cab: 2–15 relation steps away in depth and under 6 across (`actor_relation_to_player` `0x214C4`: `DS:3826` 0 ahead / 1 behind, `DS:3834` 0 same heading / 1 opposite / 2 crossing).
- **In front of the cab and facing it:** it rolls rand & 7.
  - 0: **grenade** (sub-state 3), timer `F808` 5–10 s.
  - Otherwise it compares the roll with a register the decompiler garbled. On a match it **shoots** (sub-state 2), timer 5–10 s. Likely a 1-in-8 chance.
- **Behind the cab and facing the other way:** it **shoots**, timer `F880` 10–15 s.
- **Same heading, cab ahead:** a random turn at the junction (`0x1FDB8`).

**Shooting** (`0x1D588`):
- It steps through the table at `DS:5890`, one entry per frame: 0,1,2,2,0,0,0,1,2,2,0,0, then 99. A bullet leaves on each 1, so 2 bullets 6 frames apart.
- The bullet is `spawn_enemy_bullet` from the pedestrian at **the cab's heading + 180°**, straight back down the cab's line, not aimed at the cab. Its speed is 64 and it costs damage word 0.
- At the end of the table the rest timer is `F7CC` = 2.5 s.

**Gunner (type 5, marker 36)** uses the same routine:
- it waits 30 frames, shoots the sequence, rests 2.5 s, and repeats;
- it checks no distance.
- `0x1E540` places three gunners at once, in lanes 0/1/2; we haven't found its caller (Likely missions).

**Grenade throw** (`0x1F040`):
- The table at `DS:594C` runs 0,1,1,1,2,2,2,2,2,2,1,0, then 99. On frame 4 a grenade actor (handler `0x4D2A0`) starts 15 units above the thrower, heading at the cab.
- Half the time it is a flat throw: upward speed 4–5 units per frame and horizontal counter 48–63. Otherwise it is a lob: upward 12–15, counter 32–43.
- At the end of the table the thrower holds still for `F7A0` = 2/3 s.

**Grenade flight** (`0x4D2A0`):
- It moves horizontally at counter / 2 speed values, and the counter drops by 1 per frame.
- Its vertical speed grows by 1 unit per frame every 1/12 s (`F792`), capped at `F7A8`.
- On reaching the floor it turns into an explosion (`0x3DA4C`, inside `0x3D9B0`: 12 animation frames). No damage was found for that.
- While above the floor, if `0x2694C` holds, it explodes on the cab for **damage word 7** (`0x31F88`). The test is: within 48 units of the cab on x and y, and not higher than 25 units.

**Grenadier (type 9, marker 44)** (Likely):
- it spawns at a random spot in its cell;
- it throws when the cab is within 8 steps across and 32 in depth.

**Droppers** (Likely, from the marker table):
- Marker 40 (`0x1D1BC`) drops a type-6 thug every 30 frames from 100 units up.
- Marker 37 (`0x1D318`) drops one every 15–30 frames while the cab is within 17 steps.
- The thug lands and becomes a type 8 facing the cab.

## 2026-11-27: marker hazards, flyers and wrecks
Confidence: Verified (decompile) unless marked. The turret tables and the 50/53 selectors are checked against SKIPIT.EXE by `Marker_hazard_tables_match_the_exe`.

**Timers round to whole frames.** `DS:F790[i]` = fps·i/12 frames, at least 1. So "1/12 s" is one frame at 20 fps, and the grenade's gravity (+1 unit per frame every `F792`) is 25 m/s² there, not 15. `OriginalAi.TimerFrames` does this rounding.

**Marker 41, pop-up turret (type 3, `0x1CAEC`):**
- **Placement:** cell corner + 224–287 units on each axis.
- **Wait:** `F7B8` (20 units, 1.67 s), then until the cab is within 14 relation steps on both axes.
- **Animation:** steps of 1/12 s (`F792`) through four tables, each ending in 99: rise `DS:5838` = 0,1,2,2; fire `DS:5842` = 7,3,3,3,3,3,7,3,3,3; hold `DS:5858` (16 steps, after sound 11); lower `DS:587A` = 2,1,0.
- **Rest:** `F7CC[rand % 30]` = 2.5–4.9 s.
- **Firing:** on each 7 it fires `spawn_enemy_bullet` along the cab's heading + 180°: 2 bullets per cycle.
- **Sprites:** the values pick frames from pointer table `DS:56B8`, which are **PEDx3 frames 17 + value**. Value 7 is frame 20, drawn with a flash flag. Slot `DS:133B4` is the third ped file.

**Markers 50 and 53, low bomber** (`0x4EDF0`, handler `0x4ECDC`). These are not turrets as first logged.
- **Placement:** cell centre, 80–99 units up.
- **Heading:** toward the cab along a straight (COLLDAT class 1: 0° or 180°; class 2: 90° or 270°), or straight at the cab elsewhere.
- **Flight:** speed 48 (36 m/s). Every `F7A0` (2/3 s) it drops a mine (selector 0, marker 50: `drop_enemy_mine` `0x22FBC`) or a bomb (selector 1, marker 53: `0x4EF90`). After `F858` (8.3 s) it is gone.
- **Bombs** (`0x4F07C`): fall straight down, the fall speed growing 1 unit per frame up to `DS:F9C0` (speed value 16), spinning. On the cab (`0x2694C`: within 48 units, no more than 25 up) a bomb costs **damage word 8**. On the floor it bursts.
- **Sprites:** the bomber and its bombs both draw 9 views from pointer table `DS:63E8` = **EMISSILE.SPR frames 7–15** (slot `DS:13378`, `load_shared_sprite_assets` `0x2C328`). The table's view-0 entry points into the neighbouring table at `DS:6344`.

**Flyers, markers 38/48 and the ambient flyer** (vehicle sub-state 22, `0x48E8C`). Likely in outline; not ported yet.
- **Marker 38** spawns the district's flyer kind (`DS:B4EC`) at the cell centre, 220 units up.
- **Marker 48** spawns kind 5 at 120 units. With selector 1 it patrols toward a cell 5 cells along the road.
- **Ambient flyer** (`0x48A40`, every 40 scanner frames in PCITY/JCITY): 140–203 units up, facing the cab.
- **Blimps** (`0x49968`, every district but PCITY/JCITY): bob on the table `DS:B516`. In WCITY only, when the cab is within 32 steps on both axes, they turn to it and fire `0x49AF4` every `F79A` (5/12 s): a shell 32 units below the blimp, aimed at the cab ±16°, speed 4–35, handler `0x21A38` (Unknown).
- **Spinners** (PCITY/JCITY, mode `+0x84`):
  - 0 (`0x48EF4`): idles on the heading table `DS:B4F6`. Within 40 steps it turns to the cab; once within 15° it fires `0x4969C` every 2/3 s. That is a projectile (handler `0x49778`, Unknown) along its heading, with a speed scaled by the distance to the cab. Past 56 steps it goes back to idling.
  - 1 (`0x4947C`): flies to its patrol target.
  - 2 (`0x49158`): spins 1° per frame, playing sound 10 near the cab.
  - 3 (`0x493D4`): descends 12 per frame and crashes (`0x48694`).
  - 4 (`0x49228`): climbs 8 per frame and is removed above 400.
  - 5 (`0x49290`): an attack run, firing within 32 steps when low, then mode 4.
- **Projectile damage:** decoded the next day (below): flat 3 for the spinner bomb, 20 for the blimp shell.

**Wrecks:**
- **Markers 31/32** (`0x1DF04`): a type-1 small actor at a random spot in the cell, sub-state 2 or 3 by the selector, with the 8.3 s timer (`F858`). It sinks when the timer ends.
- **Marker 33** (`0x1788C`): an ENEMY.ENC kind-0 vehicle at a random spot, sub-state 3, which is the vehicle handler's wreck state.
- **Sprites, found the next day:** the type-1 wreck draws PEDx3 frame 28 in sub-state 2 (`DS:56AC`), or flickers PEDx3 26/27 every frame in sub-state 3 (`DS:56B0`, burning; `0x1F548`). The marker table selector picks the sub-state: 31 → 0 → sub-state 3 (burning), 32 → 1 → sub-state 2. After the 8.3 s timer it sinks 1 unit per frame and is retired past 14. Marker 33's vehicle wreck frames are still not mapped.

## 2026-11-27: grenade trap, missile posts and flyer weapons
Confidence: Verified (decompile) unless marked. The sweep table is checked against SKIPIT.EXE by `Trap_post_and_flyer_tables_match_the_exe`.

**Marker 39, grenade trap** (`marker_init_m39` `0x4D0E8`, handler `0x4CF98`):
- **Where it spawns:** it is invisible, and it retires at once unless the cell's COLLDAT class is 1 or a class without bit 2 (so not on class 2, 3, 6, 7, …). Its throw values come from `0x4D184` (Unknown).
- **The trigger:** after 30 frames, whenever the cab lies in the same *aligned* block as the trap (x / 0x600 and y / 0x600 equal: 3 cells, or 4 cells (0x800) when the cab's speed value is 100 or more), it spawns a grenade (`0x4D2A0`, the pedestrian grenade) with its own throw values.
- **The wait:** then `F7B8` (20 units).

**Markers 51/55, missile post** (`0x4DF6C`, handler `0x4DD90`):
- **Placement:** invisible, at the cell centre, 80 units up.
- **Fire:** every `F7CC` (2.5 s) it fires an enemy missile (handler `0x21FF0`). The missile flies at speed 10 with `+0x54` = 1 (the homing flag, Likely) and `+0x5A` = 100.
- **Aim:** heading 90° when the post is west of the cab, else 270°, plus the sweep `DS:C608[step]` = 0, 5, 0, −5, 0, 10, 0, −10 degrees, stepping 0–7.

**Spinner bomb** (`0x4969C`, handler `0x49778`):
- **Launch:** it starts at the spinner along its heading, at a speed of (distance to the cab) × the float at `DS:3300`.
- **Flight:** it falls at speed value 18 (`F9C4`) per frame step.
- **Hits:** on the cab (`0x2694C`) it costs a flat **3 points** (`0x31F88(3)`) and nudges the cab. On the floor it vanishes. It is drawn from EPLASMA frame 8.

**WCITY blimp shell** (`0x49AF4`, handler `0x21A38`):
- **Launch:** it starts 32 units below the blimp, aimed at the cab with a random −15…+16° offset (rand & 31), at speed value 4–35.
- **Flight:** the speed drops by 1 per frame. It starts rising 1 unit per frame and falls 1 more each frame, up to 8.
- **Hits:** on the cab it costs a flat **20 points**. On a wall or the floor it explodes (BLAMMOG). It is drawn from EPLASMA frame 7.

## 2026-11-27: JUNK.SET and GAME.ENC words 1–4
- **JUNK.SET is not used by the game** (Verified by search):
  - No file in the install mentions it. SKIPIT.EXE contains no `junk` and no `.set` string at all.
  - Only `INSTALL.EXE` on the CD names it, in its list of files to copy (next to `JSKY.img` and `JWALL1.spr`).
  - It holds 62,998 bytes of small 16-bit values that look like 8-byte records, e.g. (128, 5, 0, 8), (80, 21, 0, 9). That leaves 6 bytes over, so 8 is not the exact record size; likely a leftover tool file.
  - Nothing needs porting.
- **GAME.ENC words 1–4** (`load_game_enc` `0x455FC`):
  - Word 1 (32) is read into a local and never stored.
  - Words 2–4 (54, 19, 80) go to `DS:38D2`, `DS:38E0` and `DS:38D4`. Those addresses are only ever **written**: by `load_game_enc` and by `0x326A8` (Likely the new-game reset). Ghidra finds no read, including through the neighbouring addresses.
  - So all four are unused (Likely; a read through a computed pointer can't be ruled out completely).

## 2026-11-27: the tunnel exit, the exit screen texts and the bay banks (for step 24)
Confidence: Verified unless marked. `CampaignTests` checks the tables against SKIPIT.EXE.

**Block scripts.**
- The BSP walker calls a per-face script byte through the table `DS:A96C + 4·script` (the call `0x3FE93`). Script 0 is empty, and 20 entries follow.
- `reset_district_state_table` (`0x45340`) fills `DS:A4EC[district·128 + block + 1]` from the district's (block, script) list at `DS:AE20[district]` and clears the counters `DS:A1570[block]`. The lists are:
  - CITY (99, 2) (96, 7) (23, 4) (24, 4);
  - KCITY (54, 4) (55, 4);
  - PCITY none;
  - JCITY (97, 10) (23, 4) (24, 4);
  - WCITY (23, 4) (24, 4) (64, 5);
  - SCITY (7, 6).
- The stepper near `0x41100` advances the counters of the listed blocks every `F792` frames.

**The tunnel exit** is script 6 (`0x3FCE0`; SCITY's block 7):
- It reads the cab's cell (`read_current_district_cell`). Unless the cab's own block (`DS:37B0`) is 8, it resets block 7's counter to 0.
- Once the counter passes 0x94, it raises request 4 (`DS:380C`), "leave the tunnel".
- So the cab must stay in a block-8 cell for 149 stepper ticks, about 7.4 s at 20 fps (Likely: the stepper rate).
- SCITY has block-8 cells near every tunnel start.

**The exit screen's texts** (`DS:411C`, 8 pointers):
| Index | Text |
|---|---|
| 0 | welcome |
| 1 | the password prompt |
| 2 | aborted |
| 3 | tunnel opened |
| 4 | 2 attempts left |
| 5 | final attempt |
| 6 | "TAMPERING DETECTED...SECURITY ALERTED" |
| 7 | external access granted |

- After message 6 (the third wrong password) the screen closes.
- **The compare** (`compare_exit_password` `0x13374`) walks the password and returns true once every one of its characters matches the typed buffer. So anything typed after a correct password still passes. The key table at `DS:4160` (digits, then QWERTY rows) only produces capitals, digits and space, so the case can't matter.
- **No numeric codes:** neither SKIPIT.EXE (CD) nor `Q.EXE` (the Dec-1994 DOS build) has them; both hold the same five text passwords. The numeric "international" codes the user found online come from a build we don't have, so they are accepted as extras and marked unverified (`Campaign.AlsoAccepted`).
- The passwords follow as pointers 8–12 (`DS:413C`). The texts are space-padded, and they are read at run time, never stored.

**Bay banks.** The bay table's bank number is the index into the EXE's own wall-bank list. That is our `DistrictInfo.Banks` / `MeshFace.Bank`, not a 1-based WALL number.
- Matching the table that way gives one exit-gate cell per district: CITY (25, 12), KCITY (121, 6), PCITY (18, 9), JCITY (26, 56), and in WCITY (12, 36) and (65, 37).
- It also gives a handful of repair and weapons bay cells.
- The 1-based reading would match hundreds of ordinary walls.

## 2026-11-28: follow-up 1–5 (game over, collision damage, ped hits, drift, volley patterns)
Prompt: `Prompts/DECOMP_FOLLOWUP.md`. Confidence per line.

### 1. Cab destroyed / game over (Verified)
- **Damage routine** `0x31F88(points)`:
  - While the armour points (`DS:259A`) last, they absorb the hit first. The integrity loss is then `points >> shift`, with the shift taken from the per-armour-type table at `DS:8C34`.
  - **Integrity** (`DS:3920`) runs **0–400** and clamps at 0. The dash colours it by the thresholds 120 and 240 (`0x2EF18`).
  - Every hit also adds to the capped shake/flash counter `DS:EC22` (`0x2EEF0`).
- **The cab's life cycle** `DS:393A` (in the per-frame cab update, `0x31392`): 0 waiting to start → 1 start sequence (`0x31604`) → 2 playing (the actor scanner only runs in 2) → 3 destroyed → 4.
  - Integrity ≤ 0 sets state 3 (`0x31537`).
  - **In state 3**, `DS:392A` = 2 makes `game_main` draw the **"GAME OVER"** text at (96, 88) each frame (`0x3D340`, string pointer `DS:9E34`). `0x3EE34` adds a **screen crack** every 1/12 s (sound 0, `DAMAGE.SPR` at the positions in `DS:A002`; drawn in the cockpit view), up to 10. It then counts 20 more steps (`DS:89FA4`), so about 2.5 s in all.
  - **State 4** runs 3 frames, then sets `DS:3956` = 2, which ends the play loop.
- **`game_main` after the loop:**
  - it stops the engine and fades out;
  - shows `FOLDERF5.IMG`, fades in, waits 120 retraces (about 1.7 s);
  - shows `FOLDERF6.IMG` with sound 13;
  - waits for **any key**, then fades out.
- **Then** it goes back to the top: `DS:3918` = 1 (KCITY), `0x326A8` (the new-game reset) and `0x3297C` (clears the weapon rows), then `run_options_menu(0)`. **There is no continue.** The player starts a new game or loads a save from the options menu.
- **`0x2FBDC(n)` is only the HUD ticker.** It queues message *n* (text table `DS:7164`, 19 characters, scrolled by `0x2FC04`) if no message is showing. Its callers are `fare_waiting_hail_update` and `update_special_job_state`. So the "job clock out → `0x2FBDC(3)`" in "mission scripting" is a ticker message, **not a game over**: at 0:00 `update_special_job_state` sets the mission state `DS:390A` and the kill count `DS:390C` to 0 (the job is dropped) and shows message 3. (Both earlier lines corrected.)
- **`0x133B0`** (`DS:3938`, set by the driving keys) shows a full-screen picture and waits for any key: the **pause** screen (Likely), not a game over.

### 2. Cab collision damage (Verified)
- **The cab's speed unit:** velocity = speed word >> 8; 8 velocity units = 1 m/s; top speed 544 = 68 m/s (`HovercabTuning`).
- **Walls** (`resolve_player_wall_contact` `0x260C8`):
  - A **glancing** contact (the travel direction within ±45° of the wall face) costs nothing; the heading is nudged 5° along the wall.
  - A **head-on** contact above velocity 48 (6 m/s) costs **velocity >> 7 points** (of 400). That is 0 points below 16 m/s, 1 at 16–32 m/s, 2 at 32–48, 3 at 48–64, and 4 (1 %) at 64–68 m/s.
  - The cab then bounces back at −¼ speed, with sound 16.
  - So wall hits are almost harmless in the original.
- **Cars** (`vehicle_hits_cab` `0x14A6C`, chosen by the relation `0x15070`):
  - **The cab hits a car's back:** the car loses min(cab velocity / 64, 5) hit points. A stopped car spins out (sub-state 8); a car going the same way is pushed (+2 speed) and the cab drops to 1/16 speed. **No cab damage.**
  - **Head-on:** both stop. The car loses that same amount and goes to sub-state 19; the cab gets a camera jolt (`0x32068`). **No cab damage.**
  - **A car rear-ends the cab:** the cab is shoved forward by the car's speed × 8. **No damage.**
  - **Side hit:** the only car contact that hurts. It costs **(the car's mass / 10) × (the car's speed / 4)** points, with a shake when the car's speed is above 8. (Corrected 2026-11-28: the mass is the word at `+0x68` (linear `0x8FC88`), which `init_enemy_vehicle_from_enemy_enc` (`0x1759C`) copies from word 2 of the vehicle type's ENEMY.ENC record (`DS:36AA + 10·type`, values 7–100). The speed is the word at `+0x4C` (linear `0x8FC6C`). `EnemyTables.Mass` reads the mass.)
- **Other damage** through `0x31F88`:
  - push blocks (class 0, `0x4DCC4`): 12 points while the block moves, else a bounce;
  - mines and hazards (classes 5/6/8/10);
  - `0x32114`: 1 point at a time while on COLLDAT class 14/15 (Likely: water or a hazard floor) once a shield counter runs out, with sound 39.

### 3. The pedestrian hit rule (Verified)
- **The dispatch:** `dispatch_player_actor_contact` (`0x26C48`) switches on the actor's collision class. Class 4 (pedestrians) goes to `0x1DCD4`.
- **Every contact kills** (the pedestrian's type becomes 2, death). The cab always loses half its speed. **There is no shove-only case.**
- **Below velocity 181 (22.6 m/s):** half the time a knock-down (death sub-state 3, sliding at velocity / 8 + 32), half the time thrown into the air (sub-state 7, upward speed from `F796`, sliding at velocity / 8 + 16–23), with three camera bumps.
- **At 181 and above:** death sub-state 2 with no momentum (Likely the gib).
- **Standing figures (type 4), fares (10), pop-up turrets (3)** and actors with `+0x7C` set always get the sliding death (sub-state 2 at velocity / 8 along the cab's heading).
- **Others:** wrecks and bodies (types 1/2) are ignored, and the hoverboy (11) goes to its own routine (`0x142C8`).
- A kill also lowers the job kill counter `DS:390C` when the actor counted for a job.

### 4. Hover drift (Verified)
- **The rules** are Seabrook's port (`update_player_driving` `0x1AD98`, the `driving.js` yaw slip). The slip rate grows by steering × 3 × alignment / `DS:8CC8` (75) per tick while the skid flag `DS:342C` is set. The damping is `DS:8CCC` (320) per second, and the cap is `DS:8CD0` (20) × 64. **All three constants Verified in the bytes.**
- **The trigger:** `DS:342C` is set to 1 only by the **joystick** reader (`0x2FFA8` and `0x30194`, which read the gameport `IN 0x201`), whenever the stick's throttle axis is pushed past its dead zone (axis < 40 of the calibrated range).
- **Clearing it:** keyboard throttle never sets it. It is cleared when neither throttle nor brake is held (`0x1AEAE`), on a head-on wall hit, on entering a bay, and by push blocks.
- **So the original slides only when driven with an analog joystick throttle.** On the keyboard it never drifts, which is why Seabrook's keyboard port never sets `skidMode`.

### 5. Enemy patterns and sub-states (Verified unless marked)
- **Volley** (`attack_mode4_volley` `0x22894`): it steps the table `DS:5B60` once per frame: 99, 99, 0, 99, 99, 99, 0, 99, then 999 to end, so **2 bullets, on frames 2 and 6**.
  - Each comes from a muzzle chosen by (step & 1) + 2 × the car's sprite state (`DS:5B74`/`5B78`, 16-byte entries: ±20° at 20 units; 25 and 10 for the other states). The bullet flies along the car's heading (+180° for a rear volley).
  - Then the rest `F880` = 10 s.
- **Bomb trail** (`attack_mode5_bomb_trail` `0x229CC`): the table `DS:5C34` (4-byte stride) is 0, 99, 99, 99, 99, 2, 99, 99, 99, 99, 0, then 999. Every non-99 entry spawns a bullet **40 units behind** the car, so **3 bullets, on frames 0, 5 and 10**.
  - The bullets head backward (Likely: the heading expression reads a relation word).
  - Then the rest `F7A8[rand % 24]` = 1–2.9 s.
- **Attack mode 1:** still never assigned (as before).
- **Damage words 5/7/8:** all assigned (spin shot, grenade, bomber bomb; earlier entries).
- **Vehicle sub-states:**
  - 8: spun out, stopped (no handler of its own);
  - 9: a 5-way sub-mode table (`DS:48788`) filled at run time (Unknown);
  - 13: falls with +3 gravity per frame, then crashes into a wreck (`0x48694`) on the floor (`0x1ABC4`; e.g. a shot-down flyer);
  - 17: steers to a target heading, then rejoins sub-state 2 once back inside the cell (`0x19AC8`, Likely: back onto its lane after a knock);
  - 19: hit by the cab; waits until its knock-back speed is 0, then U-turns half the time and drives off at full speed (`0x1A1C0`);
  - 22: flyer;
  - 23: falls with growing speed and is retired below the floor (`0x1AC80`, Likely: off a ledge).

## 2026-11-28: follow-up 6–7 (special jobs, campaign weapons)
Prompt: `Prompts/DECOMP_FOLLOWUP.md`. Confidence per line.

### 6. Special jobs (Verified unless marked)
- **Kind 10** (`0x20F98`, the job start):
  - a fixed **dropper** at (0x3B00, 0x5E40);
  - quota (the counter `DS:390C`) **30**;
  - the job clock is 5:00, and the fare's time limit gets +60 s;
  - HUD message 14; mission state 10.
  - **Spawner** `0x2106C`: up to **50** type-6 armed thugs, dropped from z −204 at the dropper, one every `F79A[rand % 5]`.
- **Kind 13** (`0x211DC`): the same scheme with the dropper at (0x9700, 0xA620), quota **40**, message 15. **Spawner** `0x212B0`: up to **60**.
- **Kind 12** (`0x209E8`): a **crowd** at the destination, quota **30**, message 12, mission state 8. **Spawner** `0x20AC8`: up to 50 type-7 walkers that count for the job, placed from the tables `DS:5994`/`59A0`/`59A6`.
- **Win rule:** mission states 8–11 win when the counter `DS:390C` reaches 0. A kill lowers it only for actors that counted for the job (see follow-up 3).
- **The hoverboy rival:**
  - **Spawn** (`job_spawn_hoverboy_rival` `0x13460`): one type-11 actor, collision class 4, hp from `DS:1314C` = the record's value after the count (Values[7]: PCITY 350, JCITY 250; Verified, follow-up 4); mission state 5, counter 1, clock 5:00, message 10.
  - **Behaviour** (`0x13614`):
    - it bobs up and down and steers to goal points (`0x46DAC`);
    - in JCITY it fires a homing missile (`0x22258(0, 1)`) every `F7F0`;
    - it changes to random sub-states 1 and 5 and `0x13F9C` (Likely: dodges);
    - when the job is dropped it climbs away and is retired;
    - at hp 0 it explodes, and the counter goes to 0 (the job is won).
  - **22-cal hits** take 1 hp each (`0x2E240`, below).
  - **Cab contact** (`0x142C8`) is a mass bounce that stops the cab. It kills the hoverboy only if `DS:388A` == 1 (what sets `388A` is Unknown).
- **Job targets move:** they run attack mode 6 like other actors (Verified).
- **FORMATS Q27:** kinds 10, 12 and 13 are coded in the EXE as above and ship in the FARE files. That answers Q27's code side.

### 7. Campaign weapons (Verified unless marked)
- **Hood launcher** (`0x28D40`): items 1 and 3 (gel and mortar) share the handler `0x28F08`; item 2 goes to `0x294F8` and item 4 to `0x297BC`.
- **`0x28F08`**, for gel and mortar:
  - It counts down a refire timer (reloaded from `F794`, sound 0x13).
  - Every `F792` frames it calls `0x292B4` when the row's type `DS:915B8` is 1, else `0x293AC`.
  - Each shot runs the hitscan `0x29044` and spends 1 ammo. Type 1 fires again only after `DS:389A` passes `F792`.
  - It stops when ammo runs out.
  - Which of `0x292B4`/`0x293AC` draws the mortar's arc (`DS:6480`) is not read (Unknown).
- **Gel hitscan** (`0x29044`): 20 steps of 56 units along the heading. The first actor hit takes the damage (`0x2E1F8`).
- **Ballistic missile** (`0x299B8`):
  - horizontal speed `+0x70`;
  - the fall speed grows by 1 per frame up to 17;
  - it explodes on an actor hit (`0x2DD18(2)`) or on the floor.
- **Remote bomber** (`0x29CC8`): flies until it hits a wall, then plays 6 drop frames (`0x29FE8`). The kill flag `DS:3894` is set from frame 3.
- **Slot 17** (`0x23BCD`): moves for `+0x6C` frames and explodes after `+0x56` frames or on a hit (`0x2DD18(4)`). The damage goes through `0x24C34`.
- **Multi-target** (`0x2A1E5`): the charge builds up to 6 and decays when the key is let go. Each target loses the damage word `DS:25E2` (filled at run time) on every frame it is hit.
- **Photon spinner:**
  - `0x297BC` uses a hit box of 512 around the cab.
  - `0x296AC` steps the animation table `DS:423E`. On step 7 it starts the beam actor `0x354B4`, which moves at speed 240.
  - `0x2DC4C` only carries the spinner along with the cab: it adds the cab's velocity / 8 to the actor's position each frame. It is **not** a damage path. It also throws sparks (`0x243AC(1)`).
  - **Its damage is still Unknown** (`0x354B4` is not read).
- **22-cal roof gun:**
  - `cab_fire_headlight_guns` `0x2DE50` spends 1 ammo every 8 frames and sets `DS:38C6` and `DS:38AE`. `DS:38AE` only drives the cockpit gun sprite (`0x14850`, `0x2D26A`).
  - **The hit** (`0x2E240`, every frame `38C6` is set): a probe (`0x2D834(0, 0x60)`) along the cab's heading, with the cab's slot as a 40-frame shot of class 4. Then `0x26ADC` finds what it touches:
    - **Collision class 4** (pedestrians and fares): **killed outright** (hp = 0, three blood bursts `0x2CFF0(1)`). The hoverboy (type 11) loses only 1 hp.
    - **Class 3** (Likely: vehicles): loses `DS:2652` hp (a word filled at run time, value Unknown).
- **Bumper bombs:** an instant kill (as decoded before).
- **Not decoded:** targeted-missile steering and the speeds and turn rates of the other missiles.

## 2026-11-28: follow-up 8–11 (actor gaps, rendering, .GAM saves, timing)
Prompt: `Prompts/DECOMP_FOLLOWUP.md`. Addresses here are linear (DS:xxxx = 0x80000 + xxxx).

### 8. Actor gaps
- **Already closed by earlier sections:**
  - marker 39 (grenade trap), markers 51/55 (missile post) and the flyer projectile damage (3 for the spinner bomb, 20 for the blimp shell);
  - `0x16314` is `vehicle_start_u_turn`;
  - type 11 is the hoverboy (follow-up 6).
- **Marker 54** (`0x4E430`, the PCITY lump) is as logged; its handler is not read further (Unknown).
- **Type 12** (`0x203B8`, Verified structure, Likely meaning: a time bomb):
  - it draws sprite `DS:5728` and counts down `+0x4C`;
  - at 0, if the cab is within 200 units (`0x269C8(200)`), the cab takes 12 points (`0x31F88(0xC)`) plus a jolt (`0x31F20(0)`);
  - then it explodes (`0x32B5C` with `0x3DB4C`).
- **Type 13** (`0x206B8`, Likely: getting up):
  - it steps the animation table `DS:5980` once per frame;
  - at the 99 entry it becomes **type 8** (an armed thug), faces away from the cab (cab heading +180°) and walks at speed 4;
  - its first rest is `F7A0[rand % 32]`.
- **Type 14** (`0x20830`, Verified; it is set when the floor is more than 30 above the actor, "fell inside geometry"):
  - it moves toward the floor height with a speed growing by 1 per frame up to 24;
  - at floor − 10 it becomes a **type-1 body**, sub-state 2, with the 8.3 s timer `F858`.
- **Type 15** (`0x2096C`, Likely: falls out of the world):
  - it moves with a speed growing by 1 per frame up to 16 (it pauses while `DS:13934` ≠ 0);
  - it is retired (`0x19E58`) once it is 20 past the floor.
- **Goals** (`0x46AE0(kind)`, Verified): kind −1 picks `rand % 3`, and the kind is stored at `+0x72`. Then:
  - **0:** a random cell inside the box `DS:138F4..13902` (the cell centre, +128);
  - **1:** the point `DS:1348C/13490` (Likely: the job or fare destination);
  - **2:** the cab's position (`DS:13480/13484`);
  - **3:** a point 768 units from the cab, at a heading of the cab's heading plus `rand % 20 × 16 + 0x1040` (or +0x500 for odd actor slots).
  - The actor's target heading is set toward the goal. Its speed is `0x16E90()` × 20 for collision class 4 (pedestrians), else × 8.
  - So the PCITY thugs and the scripted-area actors (attack mode 6) walk to a random spot in the mission box, to the destination, straight at the cab, or to a point near the cab.

### 9. Rendering
- **1b, sky scroll** (`draw_district_sky` `0x3932C`, Verified):
  - The sky is copied into the 4-plane back buffer (80 bytes per row per plane, so 320 pixels).
  - The column offset is `(6000 − (heading & 0xFFF0) / 18) mod 80` bytes, with the heading in 1/16° (5760 per turn). One byte is 4 pixels.
  - **So the 320-pixel panorama scrolls in 4-pixel steps (one per 1.125° of turn) and repeats every 90°, 4 times per full turn.** Our port (as Seabrook) wraps it once per 360°.
  - The heading offset is 0 at heading 0. The panorama starts at row `pitch / 4` (`DS:13488 >> 2`) and is drawn down to the horizon row (`DS:8CBC`). Rows below the image and the rest of the sky are filled with colour `DS:13953`.
  - A district whose flag `DS:97AA[district]` is 0 gets only that flat colour. In low detail (`param_1` ≠ 0) only planes 0 and 2 are drawn.
- **1c / 28, the palette snap** (`build_depth_shade_tables` `0x34094`, `find_palette_color_in_range` `0x35BFC`, Verified):
  - Each of the 16 shade levels blends every palette colour toward the fog colour by `DS:8C5A[level] / 16`. The 64 depth bands pick a level from `DS:8C7A`. (This matches DistrictRender.)
  - The snap is a **3-d tree range search** over the palette (`build_palette_search_tree` `0x35950`: the axes cycle R, G, B; the root is the entry nearest mid-grey (31, 31, 31), `0x35E10`).
  - The search takes the entry with the **smallest squared distance** among the nodes it visits whose split-axis value lies within **±10** of the target.
  - If none is found, it returns the tree's sentinel entry (Unknown which; Likely rare).
  - So "nearest palette entry" is right whenever an entry lies within ±10 on each channel (Likely nearly always). The text brightening (FORMATS 28) calls the same routine with range 10, so the same holds there.
- **Not attempted this session:** the per-channel fade steps (`DS:8C56`), wall images 12/13 (FORMATS 0b), the CITY placements past OBJECTS.SPR (FORMATS 0) and MAP bits 10–15 (FORMATS 2). They stay Unknown. 0 and 0b are fastest settled by the screenshots in "How to close the unknowns".

### 10. The .GAM save layout (Verified)
- **The path:** `format_save_slot_path` (`0x46FA0`) builds `%s\save%d.gam` (`DS:3284`).
- **The writer:** `write_save_slot` (`0x479B0`) writes:
  - 1 byte `'1'` (an empty slot starts with `'0'`, as in `0NO GAME SAVED\r\n`);
  - **40 bytes** of description (`DS:E710`, typed at "PLEASE ENTER A BRIEF GAME DESCRIPTION");
  - then the blocks of the table at `DS:AFA0`, in order. Each table entry is 8 bytes: a linear pointer, a byte count and a pad. The list ends at count 0. There are **104 blocks, 6,962 bytes**, so **a used slot is 7,003 bytes**.
- **The reader:** `read_save_slot_state` (`0x47A4C`) first runs the new-game reset (`0x326A8`, `0x3297C`), reads the header, then the same blocks, then calls `0x4672C` (Likely: rebuilds the district).
- **The main blocks** (file offset: linear address, bytes, meaning where known):
  - 0: `0x9391A`, 2: district index (Likely; the scanner tests it for SCITY = 5).
  - 2: `0x93920`, 2: cab integrity (0–400).
  - 4: `0x915B8`, 48: the weapon rows.
  - 52: `0x92588`, 40: the second row table.
  - 92 and 104: `0x93480` and `0x93474`, 12 each: the cab position (Likely).
  - 124: `0x8EC90`, 2: cab heading.
  - 132: `0x9381C`, 2: cab velocity. 134: `0x93418`, 4: the drift slip.
  - 150–157: `0x937CC/937D6/937DE/937CE`: the play clock (seconds, minutes, hours, and the tick counter).
  - 158–163: `0x9390A`, `0x93912`, `0x9390C`: mission state and the job counter.
  - **270: `0x8FC20`, 6,200: the whole actor pool (50 × 124 bytes).**
  - 6470 onward: smaller tables (`0x930F8` 40, `0x934F8` 28, `0x93140` 128, `0x8ED50` 240) and words. Their meaning is not read.
  - The full list (all 104 entries) can be printed from the EXE: `DS:AFA0`, 8-byte entries.
- **For the port:**
  - The import needs the cash, the district and the inventory words, which sit among the unnamed 2-byte blocks.
  - Matching them takes one real save (see "user checks").

### 11. Timing (Verified)
- **The measurement** (in `game_main`, `0x10630`): fps is the average of the last 4 samples (`DS:F998..F99E`), stored at `DS:137D0`. Then `rebuild_speed_and_timer_tables_for_fps` (`0x10844`) rebuilds the tables when it changes by more than 3. A zero fps counts as 10.
- **What scales with the measured fps:**
  - all **movement** (speed values through `F9A0`: 12·v units per second);
  - every **timer** read from `F790` (1/12 s steps);
  - **the cab's own driving.** `update_player_driving` (`0x1AD98`) and the drift code divide by fps (`DS:137D0`) in 16 places, so the cab's acceleration, turning and slip are per second.
- **What counts raw frames** (faster at a higher fps):
  - **AI car acceleration and deceleration** (`vehicle_approach_target_speed` `0x19010`: +accel or −decel speed values per frame, no table);
  - the **crossroads cooldown** (`+0x4C` = 60 frames);
  - the **actor scanner** (`0x25240`), which runs one phase of 5 per frame, so spawn checks and the ambient flyer's "every 40 scanner frames" are per frame;
  - every **per-frame random chance** (1/32 goals, 1/128 crossings, 1 in 4 U-turns, the lane changes);
  - the gravity steps (+1 per frame), the volley and trail tables (one entry per frame), the animation tables and the 22-cal's 1 ammo per 8 frames;
  - the save-restored PIT clock `DS:137CE` is separate: it counts 18 ticks to a second.
- **So `TrafficTuning.originalFrameRate` matters exactly for the raw-frame list above.** The value itself can only be measured (see "user checks").

### Sound and crack tables (read while porting, Verified)
- **The sound index** (`play_indexed_sound_effect` `0x4A865`) indexes the 44-entry VOC name table at `DS:BF36` (`load_voc_effect_bank` `0x4A63A`):
  - 0 44MAG, 1–3 AARGH1–3, 9 GATEOPEN, 10 SPINNER, 13 STAMP, 15 HORN, 16 IMPACT;
  - 36/37 EXPLO1/2, 39 OFFGRID, 43 ENG7.
  - So the game-over picture plays STAMP.VOC, and each screen crack plays 44MAG.VOC.
- **Cracks:** `0x3EE34` draws DAMAGE.SPR at x = word `DS:A004 + 4i`, y = word `DS:A006 + 4i`. That gives (30,100) (50,80) (90,84) (120,90) (140,100) (170,107) (190,120) (210,137) (230,111) (260,90).
  - The sprite frame comes from `DS:F990`, set at run time (Unknown; the port uses frame 0).
  - It draws only when the view mode `DS:13924` is 2 (Likely: the cockpit).

### User checks (follow-up 1–11, in the running original)
1. **Frame rate:**
   - In DOSBox at the cycles setting you normally play with, record 20 s of driving with a screen recorder at 60 fps (for example OBS).
   - Step through one second of the video and count the frames where the picture changes. That count is the game's fps.
   - Tell us the count and the DOSBox cycles value.
2. **A real save:**
   - Start a new game in KCITY. Note the cash and the integrity bar, then drive a little.
   - Save to the first slot with the description `TEST1`. Copy the `SAVE?.GAM` file that just changed (the newest one in the game folder) somewhere outside the repo.
   - Tell us its size (we expect 7,003 bytes), the cash on screen, and the district.
3. **The sky:** park on a straight road and turn slowly on the spot through a full circle. Does the skyline picture repeat 4 times (every quarter turn)?
4. **Kind 13 (ZOO):** take it from FARE2 and count the kills until the job ends. We expect 40.
5. **Hover drift:** if you have a joystick or gamepad, map it in DOSBox and drive with the analog throttle. The cab should slide; on the keyboard it should never slide.

## 2026-11-28: follow-up 2 (the rules the port was guessing)
Prompt: `Prompts/DECOMP_FOLLOWUP2.md`. Addresses are linear (DS:xxxx = 0x80000 + xxxx). Ported items name the commit's file.

### 1. The battery (Verified; ported, `Battery.cs`)
- **The routine:** `0x32114`, every frame, right after `read_current_district_cell` (`0x26744`) has set DS:137B0 = the cab cell's MAP block id (word & 0x7F) and DS:137BE = its COLLDAT class (DS:131C0[block]).
- **Where it lives:** the charge is the word DS:2594, which is row 1 of the inventory table DS:2588 (+0 = the fitted battery, 1-based column; +4 = the charge). The maximum is word 2 of the fitted battery's repair entry (DS:156C + 8 × item = 30 / 60 / 90).
- **On a class 14 or 15 cell** (parkland):
  - while charged: −1 once per play-clock second (DS:137CC changes), with sound 39 (OFFGRID.VOC);
  - flat: a frame counter DS:8C3C runs, and each time it passes F798 (= fps × 4/12, so every 1/3 s) the cab takes `0x31F88(1)`: 1 integrity point of 400, armour first. Sound 39 again.
  - Nothing else happens at 0: no speed loss, no hop block.
- **On any other cell:** +1 per second, +2 on MAP block 113 (0x71), up to the maximum, only while a battery is fitted.
  - Block 113 is class 17 in PCITY (100 cells), class 1 in KCITY (5 cells), and absent from the other districts.
- **Shops:** `run_shop_screen` (`0x10DF4`, at `0x10E7D`) sets the charge to the maximum on every shop visit.
- **New game** (`0x3297C`): battery 1, charge 30.
- **The hop:** nothing else reads or writes DS:2594 (only the shop, the new-game reset, this routine and the dash), so the Z hop does not use the battery.
- **Dash** (`0x2F738`): two digits at (126, 142) and (134, 142). While the cab is on parkland, every other draw uses the alternate digit set 0xA0, so the counter blinks (Likely a colour change).
- **Cell counts** (COLLDAT, from the map files): class 14/15 cells: CITY 79, KCITY 752, PCITY 6,861, JCITY 0, WCITY 0.

### 2. The hop and the frame rate (Verified; ported, `HovercabController.FollowFloor`)
- **Z** (`handle_driving_action_keys`, key byte DS:11484) calls `start_player_hover(32)` (`0x31F44`), only when not already hopping (DS:137E0 = 0). The key is a press latch: holding Z does nothing more.
- **Start:** the speed word DS:137EC (high word, units = high >> 6) = 512; DS:137E0 = 1; DS:137F2 = −1 (rising); DS:137F0 = 64 (the "landing counter").
- **Rising** (`update_player_vertical_motion` `0x316C0`):
  - every frame the cab goes up by speed >> 6;
  - the speed drops by 0xC0 **only when DS:13934 = 0**;
  - DS:13934 (decremented at `0x3136A`) is a 1/12 s tick: it counts down every frame and reloads with F792 (= fps / 12, at least 1) below 0, so it hits 0 once every F792 + 1 frames;
  - a ceiling (`find_player_ceiling`) less than 50 units above ends the climb.
- **So the hop climbs 15 units per frame of the tick period:** 30 units (1.9 m) at 12–23 fps, 45 at 24–35, 90 at 60–71. The free-running tick's phase gives 22–30 at 12 fps. This is why the original's hop goes higher than our old 15 units.
- **Falling:** down by speed >> 6, the speed +0xC0 per frame up to 0x300 (0, 3, 6, 9, 12, 12... units).
- **Landing:** the counter goes 64 → 63 and a bounce speed of 63 × 2 is set, but the normal branch zeroes it at once on the floor. So there is no bounce, and the "landing counter 64" does nothing in practice.
- **Off a ledge** (no hop): the speed high word += DS:8FAE0 (F9A0[160] = 1920 / fps) per frame and the cab moves speed >> 6 per frame (half-scaled for the frame rate).
- **In the air:** `update_player_driving` never reads DS:137E0, so the speed, steering and friction work as on the ground.
- **The frame rate:** `game_main` takes a sample every 4 frames of 280 / (5 × t) (t = DS:137D2, the timer ticks over those frames). A sample with t = 0 counts as 70, so the measured fps tops out at 70 (the recompilation project's "70 fps clamp"). The main loop has no frame limiter (Likely).

### 3. Water (Verified; ported, `CabDamage.CheckWater`)
- **The start:** in the same routine, when the cab is not hopping, settles on its floor, the cab cell's class is 0x10 (16) and DS:8A6C = 0, it sets DS:8A6C = 1 and loads WAVE.SPR. WAVE.SPR is drawn as the drowning overlay (follow-up 4).
- **Each frame after that:**
  - floor2 = `0x41594(x, z)` (a BLK floor search) − 20;
  - once floor2 is above the cab: stop the CD audio, DS:8A6C = 2, the drift DS:13418 = 0;
  - the cab sinks 2 units per frame, and 50 units past floor2 it sets DS:13956 = 2.
- **The ending:** `game_main` on DS:13956 = 2 fades out, shows FOLDERF5 for 120 retraces, then FOLDERF6 with sound 13 (STAMP), and waits for a key. There are no screen cracks (those belong to the destroyed-cab path).
- **No way out:** only the new-game reset clears DS:8A6C. Driving keeps running while the cab sinks.
- **Classes:** 16 is water (Verified by this branch). 14/15 drain the battery. 17 marks PCITY's block 113, the fast-recharge block, and is an open area everywhere else (follow-up 4).
- **Pushing:** the test is position only, so anything that moves the cab onto a class 16 cell while it is on its floor drowns it (Likely for ramming).

### 4. Ticker messages (Verified; ported, `Ticker.cs`, `JobSystem`, `FareSystem.HailNotice`)
- **State:** DS:137AA = the message number, DS:137A6 = the scroll position, DS:137A2 = the pass counter.
  - `0x2FC04` reads the text pointer at 0x87164 + 4n, using n directly.
  - `0x2FBBC(n)` replaces whatever is showing. `0x2FBDC(n)` starts n only when nothing is showing.
  - These two calls and the new-game reset are the only writers of DS:137AA.
- **Texts:**

  | n | Text | n | Text |
  |---|---|---|---|
  | 0 | blank | 8 | PASSENGER PICKUP |
  | 1 | NOW ENTERING COMMERCIAL ZONE | 9 | PACKAGE EJECTED, EXIT AREA! |
  | 2 | 2 MINUTES FOR ROUGHING | 10 | ENEMIES LEFT =... |
  | 3 | MISSION COMMENCING | 11 | BOSS STRENGTH=...% |
  | 4 | TIME UP...MISSION FAILURE | 12 | KILLING IS NOT NICE |
  | 5 | MISSION COMPLETED | 13 | TOILETS LEFT =... |
  | 6 | PACKAGE EJECTED. | 14 | blank again |
  | 7 | blank | | |

- **Who shows what:**
  - `0x2FBDC(3)`: the job clock runs out (`update_special_job_state`). So the time-out really shows MISSION COMMENCING; TIME UP is never shown (Likely a slip in the original).
  - `0x2FBDC(8)`: `fare_waiting_hail_update` (`0x1F918`), the moment the cab's map cell equals the hailing fare's cell. It also plays sound 24, 25, 26 or 42 (`0x4AB7A`), and the fare starts (DS:1386C = 3, a limit of 30 + rand 10 s).
  - `0x2FBBC`:
    - 5 when a job is won (states 1 and 6–11);
    - 6 on an E drop;
    - 14 (blank) on an E throw-out;
    - 10 at the start of kind 3 (`show_city_map`), kind 6 (`job_spawn_dropper_a`), kind 12 (`job_spawn_ped_crowd`), and kinds 10 and 13 (the fixed droppers);
    - 11 at the start of kind 1 (`start_special_job` case −4) and kind 8 (`job_spawn_hoverboy_rival`);
    - 13 at the start of kind 9 (`job_spawn_dump_a_lump`).
  - **Never shown:** 1, 2, 4, 7, 9 and 12.
- **The counts:** `0x2FD88(n, 14)` writes a 3-digit number over the "..." at offset 14:
  - BOSS strength (states 4/5) = hit points × 100 / the starting hit points (DS:A91CC);
  - ENEMIES (states 1, 6, 8, 10, 11) and TOILETS (state 9) = DS:1390C.
  - Messages 10, 11 and 13 stop scrolling once fully in and stay; the others run through once and clear.
- **Drawing:**
  - 19 cells of 4 px: `blit_opaque_planar_sprite(4 + 4i, (char − 32) << 8 | 42)` from FONT.SPR (DS:13364). The blit's x is in pixels: the shop's money digits sit at 0xAE + 6i.
  - The position steps one cell per 1/12 s tick (12 cells/s = 48 px/s), and the ticker is drawn in the cockpit view only.
  - So it is a 76 × 7 strip at (4, 42) (Likely under the vidcom). The port keeps its own position and speed until that is checked by eye.

### 5. Weapons shop rows (Verified; ported, `Shops.cs`, `ShopScreen`, `WeaponSystem`)
- **How the shop reads its tables:** `0x11548` draws item = row × 5 + column with the text at **DS:3CA4 + 4 × item** (buy mode, DS:E766 = 0) or the ammo text at **DS:3D1C + 4 × item** (DS:E766 ≠ 0). The stats are DS:25B0 + 8 × item, from GAME.ENC words 5 on (`load_game_enc` `0x455FC`). DS:3CB8, which we had read, is item 5's text.
- **Every item's "MAX." line matches its word 2:**

  | Row | Items (max) |
  |---|---|
  | 0 roof cannons | 20 mm rail gun "Punisher" (300), 10 gauge roof shotgun (35), 60 mm rail gun "Banshee" (300), Shocker hover-wave amp (5) |
  | 1 hood | gel lobber (50), flamethrower (400), mortar (5), photon spinner (50) |
  | 2 missiles | ballistic (10), targeted (15), remote bomber (10), multi-target (10) |
  | 3 mines | hover (10), matter disruptor (10), spike (30), roller (25) |
  | 4 close range | power saw (150), bumper bombs (3), then three EMPTY slots |
  | 5 headlight guns (Space) | 22 cal (250), 33 cal (300), 50 cal (350), and a "#GUNS" placeholder |

- **Ammo texts:** row 0 = 20 MM / 10 GAUGE / 60 MM shells / the Shocker's charges. Row 5 = REGULAR 22, HEAVY DUTY 33 and ARMOR PIERCING 50 ("works with sub machine gun").
- **Correction:** every row name in "shops" and "cab weapons" (2026-11-26) and in follow-up 1 ▸ 7 is one row late. So are the Ghidra names `cab_fire_hood_weapon`, `cab_fire_missile`, `cab_drop_mine`, `cab_fire_close_weapon`, `cab_fire_headlight_guns` and `cab_fire_shell_gun`. The behaviours decoded per slot are right.
  - `cab_fire_weapon_row` (`0x2D454`): row 0 → `0x28D40` (the roof cannons: the two rail guns share the stream `0x28F08`, the shotgun is `0x294F8`, the Shocker's 512-unit box is `0x297BC`); row 1 → the hood weapons; row 2 → the missiles; row 3 → the mines.
  - Row 4, item 1 → `0x2DE50`, the **power saw**: 1 fuel per 8 frames and the `0x2E240` probe 0x60 ahead (pedestrians die, cars lose DS:2652). Item 2 → the bumper bombs (left/right table DS:7010).
  - Row 5 (Space, `0x26D40`) = the headlight machine guns (the old "roof gun").
- **New game:** row 5 item 1 (22 cal) with 250 rounds. Rows 0–4 are empty.
- **The side arm:** the 33 and 50 cal texts say "FREE SUB MACHINE GUN!" (see 6).

### 6. Views and the drive-by screen (Verified unless marked; ported, `DriveBy.cs`)
- **Keys** (`select_cockpit_keyboard_view` `0x2CF0C`):
  - F1 → view DS:13924 = 0 and look +90 (DS:13930);
  - F3 → view 1 and look −90;
  - F2 → view 2, the cockpit;
  - each change redraws 3 pages.
- **The door pictures:** `0x2B9A4` loads LDOOR35.IMG into DS:13340 and mirrors it left-right into DS:13344. `0x31E08` shows DS:13340 for view 0, DS:13344 for view 1, and the cockpit for view 2.
- **When the Uzi shows:** it is drawn (`0x27258`, from `0x2D23B`) only when the view is not 2 and DS:15E0 (the row-5 item) > 1, that is with the 33 or 50 cal. Firing in a side view (`0x26E10`) sets DS:138C4.
- **What `0x27258` draws:**
  - **The gun:** UZISPR (DS:8F760, a linear sprite, centred, scale 0x100) frame k (DS:86276, 0–2, +1 per shot) at (127, 130), (128, 130), (125, 131) on the left. On the right it uses the other draw (`0x3D0A0`, Likely mirrored) at (194, 130), (193, 130), (193, 131).
  - **UZISPR2** (DS:8F764, drawn by the *planar* transparent blitter `0x232CC`, which is why it exports as noise): frame k (+3 on the right), top-left at (54, 156) / (182, 156). Likely the arm.
  - **The muzzle flash:** when k wraps to 0, UZISPR frame 3 + j (DS:86274) at (159, 107), (160, 105), (159, 107), near the screen centre.
  - Nothing in it reads an aim input.
- **Unknown:** the Uzi's hit and damage, and its ammo (the shot code near `0x26D90` was not read; Likely the row-5 rounds).

### 7. Dashboard and wayfinder (Verified unless marked)
- **What the cockpit dash draws** (`0x2E380`, cockpit view only):

  | Readout | Where | Source |
  |---|---|---|
  | Steering indicator | (89, 3) | DS:137FC, −350..350 → 7 frames |
  | Hood-gun rounds | (178/186/194, 144) | DS:15E4, a rolling counter |
  | Battery | (126, 142) | see 1 |
  | Radar | centre (197, 16) | below |
  | Nitro count | (66, 31) | DS:125A4; blinks while the nitro runs (DS:137D8) |
  | Special-weapon ammo | (104/108/112, 11) | the selected row DS:13882 |
  | Weapon icon | (76, 18) | redrawn when the selection changes |
  | Armour icon | (240, 5) | the armour type; flashes when hit |
  | Cyan 3 digits | (272/276/280, 28) | the armour points DS:1259C, shifted per type (DS:7158) |
  | ~~Speed~~ Integrity % (corrected in follow-up 3 ▸ 4) | (265/273/282, 6) | DS:1391E >> 18 = integrity / 4; coloured by integrity (< 120, < 240, else) |
  | Compass | (138, 11) | DS:70D2 by heading |
  | CD track | one digit at (34, 30) | C changes the track (`advance_cd_track`) |

- **The radar** (`0x2EBEC`): it scans the 20-actor list DS:130F8:
  - vehicles (class 3) show as frame 9, or 8 for the hoverboy;
  - class 4 actors in state 2 (Likely waiting fares) show as frame 10;
  - the range is about 700 units (relative position >> 6 within ±11 × ±10).
  - **So the radar does show fares.**
- **The wayfinder** (`draw_cockpit_wayfinder` `0x2E4E0`):
  - **Labels**, DS:7114[DS:7156]: 0 FOR HIRE, 1 REPAIR, 2 WEAPON, 3 PICK UP, 4 EXIT, 5 GANG JOB, 6 HIT CAR, 7 PACKAGE, 8 BOMB JOB, 9 DROP OFF, 10 FLY BOSS, 11 MAD MOB!, 12 ZOMBIES!, 13 TOILETS!, 14 FOOTBALL, 15 ZOO MOB!.
  - **Targets**, by DS:137C0:
    - 0 = none, or PICK UP toward a waiting fare. Every waiting fare (`update_waiting_fare_pickup` `0x1FA7C`) writes its position each frame, so the last one updated wins: no nearest search (Likely);
    - 1 = REPAIR and 3 = WEAPON: the bay picked on the map;
    - 2 = the job: its target actor, the T-selected target (state 1) or the destination;
    - district state 5 = EXIT (DS:6D8A).
  - **Display:** an 8-way arrow, and the distance in cells × DS:2AE2 in 4 digits at (270–286, 28).
- **The map:** with no passenger (opened with M), the arrow keys call `select_directional_map_waypoint`.
- **T** (`0x2FE20`): moves DS:70AE to the next live class-3 job target, and the wayfinder follows it.
- **Boarding** (`0x1FA7C`): the cab is in the fare's cell and |DS:1381A| < 10. That is 1.25 m/s if DS:1381A is the speed word that nitro sets to 700 (Likely); the port uses 0.625 m/s.
- **Not read:** the vidcom.

### 8. Fares (Verified unless marked; ported, `FareSystem`, `JobSystem.Delivered`)
- **The offer:** boarding opens `show_city_map(1)` with sound 0x1C and DS:138D6 = 2. `handle_city_map_input` then waits for an answer:
  - Y, Space or Esc → DS:138CC = 7 (accept);
  - N → 8 (decline).
  - After 420 loop iterations, 8 retires the passenger and clears the job with **no penalty**, and 7 starts the fare or job.
- **E** (`0x2CE10`):
  - in a drop job (states 2, 3 and 7): `job_drop_package` and ticker 6;
  - otherwise: sound 38, the ticker and wayfinder clear, DS:7156 = DS:8C4C = DS:1390A = 0, and `0x1E720` throws the passenger out ahead of the cab (a new actor at the cab, at the cab's heading and speed + 56).
  - **No penalty counter is touched.** The fan wiki's delay isn't in this code.
- **Arriving late** (DS:138D6 = 6, past the fare limit): a job pays 0 (DS:138E8 = 0) and runs `fare_late_mark_special_alternate`, so it comes back with its B text. On time runs `fare_done_advance_special_index`. **So kind 7 late is a failure, not "late pays 0 but completes".**
- **Fare text lines 1 and 2** (refused / accepted): Likely shown during the 420-iteration wait (the draw isn't read).
- **The "first job after 4 fares" claim:** not re-checked; the cooldown arithmetic in "mission scripting" stands.

### 9. Armour (Verified; the port already does this, `CabDamage.Armour`)
- **`0x31F88(points)`, while the armour points DS:259C > 0:**
  - the armour loses the **full** points;
  - the integrity loses points >> shift (the word DS:8C34 + 2 × armour type);
  - if the armour reaches ≤ 0, the type and points go to 0, and the excess is not carried over.
- **Without armour:** the integrity takes the points in full.
- **Always:** integrity is clamped at 0, then `0x2EEF0` runs the hit effects.

### 10. Keys (Verified; `handle_driving_action_keys` `0x2CB64`, key bytes DS:11458 + scan code)

| Key | What it does |
|---|---|
| Tab (0F) | Nitro: needs DS:125A4 > 0 and none running; 40 frames at speed 700, drift 0x2BC00, sound 30, one nitro used |
| N | Never read while driving (only the map's decline) |
| Q (10) / W (11) | `0x3D224` / `0x3D274` swap the renderer routine pointers (DS:132D8 the frame renderer, DS:132E4 the sprite scaler, and others). These are the card's high / low modes; which one is "high" is Likely Q |
| T (14) | Next target, in state 1 only |
| M (32) | Map, not in state 99 or the tunnel |
| Enter (1C) | Horn (sound 15) |
| Esc (01) | The options menu (DS:1393C = 1) |
| P (19) | Pause (DS:13938 = 1; `game_main` loops in `0x133B0`) |
| Alt (38) | Next weapon |
| Z (2C) | Hop |
| Space (39) | The headlight guns / Uzi (held) |
| E (12) | Drop / eject |
| Ctrl (1D) | Fire the selected row (held) |
| C (2E) | Next CD track |
| F10 (44) | Sound 34 |

### 11. Still open from follow-up 1
- **Not attempted this session:** the weapon flights, the hoverboy's behaviour, the volley and bomb-trail patterns, and DS:2652.
- **Re-read the weapon flights with the corrected names in 5.** For example, the "ballistic missile" flight `0x299B8` belongs to the gel lobber, the "remote bomber" `0x29CC8` to the mortar's scatterbomb, and the "multi-target charge" `0x2A1E5` to the photon spinner's variable strength.

### User checks (follow-up 2, in the running original)
1. **Battery:**
   - In PCITY, drive onto the parkland (the grass) and watch the red counter: it should drop 1 per second and blink.
   - Stay until it reads 00: the integrity bar should start to fall slowly (about 0.75% a second) with the OFFGRID sound.
   - Drive back to a road: it should climb 1 per second.
   - Visit a shop: it should be full again.
2. **The hop:** park on a flat road and press Z once. Does the cab rise about two car heights and land without a bounce? Hold Z: is it the same?
3. **Drowning:** in the Wharf, drive into the harbour channel. The cab should sink for about a second, then the FOLDERF5 / FOLDERF6 case-file screens should follow, without the screen-crack sequence.
4. **Ticker:**
   - Let a special job's clock run out: we expect "MISSION COMMENCING" on the ticker, not "TIME UP".
   - Note where on the screen the ticker strip is (we expect a small strip at the top left, under the round vidcom).
5. **Shop:** in a weapons shop, the first row should be the roof cannons (rail guns, shotgun, Shocker) and the last row the headlight machine guns.
6. **Drive-by:** with the 33 or 50 cal guns, press F1 then F3. Is the right view a mirror of the left? Does the Uzi fire straight ahead with no aiming?
7. **Offer keys:** when a passenger gets in, press Esc at the offer. We expect it to accept (Y, Space and Esc all accept; only N declines).

## 2026-11-29: follow-up 3 (weapons, enemies, the last dash details)
Prompt: `Prompts/DECOMP_FOLLOWUP3.md`. Addresses are linear (DS:xxxx = 0x80000 + xxxx). Row names are the corrected ones (follow-up 2 ▸ 5).

**Method.** Most weapon and enemy handlers are actor callbacks that Ghidra never made into functions, so the MCP tools can't decompile them. They were decompiled headless:
- `analyzeHeadless` imports SKIPIT.EXE into a scratch project, outside the repo, with `ApplyQuarantineLabels.java`;
- a small post-script (`DumpAt.java`, kept in the session scratchpad) creates functions at given addresses and prints their C.
- To repeat it, use the same `analyzeHeadless` call as `tools\ghidra_project.ps1`, with `-postScript DumpAt.java <out> <addresses>`.

**Shared rules** (Verified):
- `0x2E1F8(target, kind)`: the target loses word 1 of the fitted item in row kind − 1. Hit kind 1 = row 0 … 6 = row 5.
- Movement `0x2D67C` / `0x2D50C(heading, speed)` goes through F9A0, so a speed value v moves 12·v units per second (0.75·v m/s).
- Vertical steps (+0x24) are raw units per frame.
- Hit test: `cab_projectile_hit_test` `0x2DD18` → the actor overlap `0x26ADC` first, then the wall trace.
- Reload: `cab_start_weapon_reload` (DS:7038 + 0x18 × row + 4 × item, F790 twelfths).

### 1. Special weapons, rows 0–4 (Verified unless marked; ported, `WeaponSystem.CampaignWeapon`)
**Row 0, roof cannons** (`0x28D40`):
- **20 mm and 60 mm rail guns** (items 1 and 3):
  - an actor `0x28F08` runs while Ctrl is held, with sound 19 every F794;
  - every F792 frames it adds a visual tracer (`0x292B4` for the 20 mm, ±1° spread; `0x293AC` for the 60 mm, its speed from DS:6480[rand % 6]);
  - the hit is the hitscan `0x29044`: 20 steps of 56 units (70 m) along the heading, where the first actor takes hit kind 1 and a spark is left at the hit or the wall;
  - 1 round per hitscan. The 60 mm hitscans every frame, the 20 mm every F792 + 2 frames.
- **10 gauge shotgun** (item 2, `0x294F8`):
  - one per press, with a reload, sound 29;
  - on its 2nd step it becomes a shot at speed 112, 16 below the cab, hit box 32, for F808 (5 s), sinking 1 unit a frame;
  - it damages (kind 1) whatever it overlaps and keeps going; only a wall ends it.
- **Shocker** (item 4, `0x297BC` → `0x296AC`): damage word 0.
  - a 512-unit box, carried with the cab (`0x2DC4C`);
  - it steps the animation table DS:423E; at step 7, `0x354B4` sets the whole palette white (a flash) and restores it;
  - it moves at speed 240 along the look heading and throws sparks (`0x243AC`, 12 slots DS:E7A0).
  - **How it pushes or hurts cars is Unknown** (nothing in it hit-tests).

**Row 1, hood** (`0x29840`, jump table `0x29830`):
- **Gel lobber** (`0x29B94` → `0x299B8`):
  - launched at speed 48, 3 below the cab, starting 4 units/frame upward;
  - the drop speed grows by 1 per tick up to 17;
  - an actor hit (kind 2) → the blast `0x3DA4C`; the floor → a splat `0x3DACC` (×2 size);
  - bank DS:8F73C, sound 7, one per press.
- **Flamethrower** (`0x2A5A4` → `0x2A1E8`), held:
  - a stream of up to 6 segments that grows while Ctrl is held and shrinks after;
  - 1 fuel per frame, sound 8 every 6 frames;
  - the first actor at its end loses DS:25E2 (the flamethrower's word 1) every frame.
  - The cockpit flame sprite is DS:8F714 at (276, 106).
- **Mortar** (`0x29EC4` → `0x29CC8`):
  - speed 50, starting 7 units/frame upward;
  - at the top of the arc it bursts: a big blast (`0x2A63C`, ×8), plus 4 bomblets per frame for 6 frames (`0x29FE8` → `0x2A0EC`: random heading, speed 16–23, falling, splat on the floor);
  - the kill flag DS:13894 is on for frames 3–5 at the blast point (DS:1344C); what reads it is Likely the box kill decoded before;
  - a wall ends it early. Sound 4.
- **Photon spinner** (`0x2A6F4`):
  - hold Ctrl to charge, up to 8 ticks; the size and hit box come from DS:64A4 / DS:64AA by charge >> 2;
  - release to fire: sound 31, ammo −(charge >> 2) − 1, speed 64;
  - damage = word 1 × (charge >> 2 + 1) (×1–×3); blast on a hit or a wall.

**Row 2, missiles** (`0x277C0`, jump table `0x277B0`; set up by `0x27F50`: 4 below the cab, hit box 20, sound 7; each lives F844 = 7.5 s):
- **Ballistic** (`0x27A08` → `0x278B8`): speed 100, straight, on the height profile DS:640C (frames DS:6430). Kind 3 hit → blast.
- **Targeted** (`0x28558` → `0x282D0`):
  - it climbs on the profile DS:6458 at speed 32, then cruises at 48 (or the cab's speed once that is over 0x1C0);
  - it scans for cars within ±24 (`0x2817C` → `0x285E0`), Likely a lock-on;
  - after F858 (8 s) it sinks 2 a frame, and blows at F880.
- **Remote bomber** (`0x27E60`) and **multi-target** (`0x27EE8`) → `0x27A80`:
  - both follow the roads with the traffic AI's own corner and junction routines, at speed 96, drawn in 8 directions (DS:6344 / DS:63E8);
  - the bomber (+0x48 = 0), on a straight, looks for a car in a box ahead (`0x28050`), calls `0x288BC` (Likely the 8 bombs) and blows up;
  - the multi-target (+0x48 = 1) homes on its target (DS:1386C = 1, the atan to the target actor).
  - **The split into 3 is not read.**

**Row 3, mines** (`0x238B0`, jump table `0x238A0`):
- **Hover mine** (`0x23B10` → `0x23A08`): speed 90 along the heading, 18 below the cab, box 24 × 32, following the floor (`0x24C34`) for up to 90 frames; on a hit (kind 4) or at the end → blast.
- **Matter disruptor** (`0x24014` → `0x23DF0`):
  - speed 80, 12 below the cab, box 256;
  - armed for 60 ticks (5 s), following the floor, then it sinks and is retired;
  - contact **kills outright**: cars get hit kind 7 and hit points 0, people kind 2 and 0. Sound 6.
- **Spike mine** (`0x23D04` → `0x23BD0`): **three** at headings 0, +16 and −16 (one round), speed 90 for 24 frames, then they wait 45 ticks (3.75 s) and blow. Contact (kind 4) blows them.
- **Roller mine** (`0x24934` → `0x2452C`): follows the roads with the traffic AI at speed 80 for 7.5 s (and homes when DS:1386C = 1); contact (kind 4) → blast.

**Row 4:**
- **Power saw** (item 1, `0x2DE50` + `0x2E240`), held:
  - 1 fuel per 9 frames;
  - a probe 0x60 (6 m) ahead with box 0x28;
  - people (class 4) die at once (hit kind 100, three blood bursts), except the hoverboy, who loses 1;
  - cars lose **DS:2652 per frame**. DS:2652 is the saw's own word 1 (entry 20 + 2), which is 1.
  - The cockpit saw is DS:8F720, frames 1–5 at (95, 104).
- **Bumper bombs** (item 2, `0x2DEA0`): one charge per press while DS:7010[charges] ≠ 0, drawn alternately left and right (DS:1388A low word toggles; DS:8F720 frames 0x481 / 0x581), sound 5. See 3 for the hoverboy. Their effect on cars is Unknown.

**Damage words** (word 1 of the GAME.ENC entry; the rows are corrected):

| Row | Item 1 | Item 2 | Item 3 | Item 4 |
|---|---|---|---|---|
| 0 | 20 mm 3 | 10 gauge 10 | 60 mm 6 | Shocker 0 |
| 1 | gel 10 | flame 1 | mortar 0 (bomblets + box) | photon 8 (×1–3) |
| 2 | ballistic 20 | targeted 30 | bomber 50 | multi 30 |
| 3 | hover 10 | disruptor 0 (kills) | spike 10 | roller 20 |
| 4 | saw 1 | bumper 0 | – | – |

Word 2 is the maximum ammo, word 3 the ammo price.

### 2. Headlight guns and the Uzi (Verified; ported)
- **The burst:** Space (`0x26D40`, while rounds are left and no burst is running) starts the actor `0x26F28` → `0x26D88`: a burst of 4–6 frames, renewed while Space is held, with sound 14.
- **Each frame:**
  - in the cockpit, the left and right gun flashes alternate;
  - in a side view with DS:15E0 > 1, the Uzi recoil flag DS:138C4 is set;
  - every F794 a tracer / casing visual (`0x274AC`);
  - every F792 + 1 frames the hit `0x26F78` and 1 round.
- **The hit:** 20 steps of 48 units (60 m) along:
  - the cab's heading for the 22 cal;
  - for the 33 and 50 cal, the look heading DS:1388A, offset ∓8° in the side views.
  - The first actor of any class (cars and people) takes hit kind 6 (22 cal 1, 33 cal 2, 50 cal 3).
- **So the Uzi is not a separate gun.** In a side view, the 33/50 cal's shots go out of the window and spend the row-5 rounds.
- **UZISPR2:** loaded by the planar loader `0x32C10` and drawn with frame k / k + 3 at (54, 156) / (182, 156) (follow-up 2 ▸ 6). Likely the arm; not checked by eye.

### 3. Enemies
- **The hoverboy rival** (type 11, `0x13614`, Verified):
  - **at 0 hit points:** state 99, it explodes within 2 frames (`0x3DB4C`, ×4) and DS:1390C = 0, so the job is won;
  - **job dropped:** state 8, it climbs 4 a frame and is retired 200 up;
  - **steering:** it heads for goal points (`0x46DAC`). At a goal: state 6, speed 32, and a new goal toward the cab (`0x46AE0(0)`);
  - **sub-states:**
    - 1: bobs ±4–5 a frame; in JCITY it fires a homing missile (`0x22258(0, 1)`) every F7F0 (4 s);
    - 3: at its height, picks at random: ½ state 5 (chase the cab), ¼ the dodge `0x13F9C`, ¼ state 1;
    - 7: drops in when within 0x300 of the cab (`0x269C8`).
  - **Cab contact** (`0x142C8`): if DS:1388A's low word is 1 (the bumper-bomb side flag) and `0x15070` says so, the bumper bomb blows (`0x2DF1C`), the cab is jolted and the hoverboy's hit points go to 0. **So bumper bombs kill it on contact.** Otherwise a mass-weighted bounce stops the cab.
  - **Not ported** (the port's stand-in is a parked car).
- **Volley and bomb-trail patterns:** see "Volley and bomb-trail patterns" below.
- **Pedestrian types** (from "Pedestrian and small-actor AI"):

  | Manual's description | Type | Spawned by |
  |---|---|---|
  | people standing in the road | 4 | m43 and ambient |
  | jaywalkers | 7 (walkers that cross) | the 1/128 crossing chance |
  | armed "psychos" | 8 (thugs, guns) and 9 (the grenade/molotov thrower, m44) | markers |
  | people jumping off buildings | 6 (dropped from above, then a type-8 thug) | markers 37/40 and the job droppers |

  Ported (Original ped AI): types 4, 7 (with jaywalking, 2026-11-29), 8 (ambient and markers), 5, 9 and 6 (rooftop droppers and job thugs).

### 4. Dashboard
- **DS:1391E:** a dword whose high word is the integrity DS:13920. `>> 18` = integrity / 4, so **the big top-right digits are the integrity in percent** (100 at full). The decomp's "speed" label in follow-up 2 was wrong. The shop's repair readout uses the same dword.
- **The coordinate frame** (Likely):
  - `FUN_23690` writes all three VGA pages at 0xA0FA0 + y × 80 (50 rows into each page);
  - `blit_opaque_planar_sprite` writes at the caller's base (EBX);
  - the readouts that only line up 150 px lower in the reference shots (the TRK digit, the nitro count, the wayfinder digits, the ticker) are all drawn with `blit_opaque_planar_sprite`. So that routine targets the 50-line dash panel shown from screen row 150.
  - The ticker at (4, 42) is then at screen (4, 192): the bottom of the screen, as the manual says.
  - The VGA split setup that proves it was not read.
- **Sprite banks** (`load_shared_sprite_assets` `0x2C328`): WHEELSPR (DS:13360), CABFONT (DS:13354), FONT (DS:13364), WAYP2 (DS:8F5D8), RADAR2 (DS:13348), UZISPR (DS:8F760, linear), UZISPR2 (DS:8F764, planar), DAMAGE (DS:8F990), SHAD8DK (DS:8F5DC), EFFECTS, EPLASMA, EMISSILE, ETRACERS, EMINES, MINEWALK, CITYOBJ, CITYGUN, MFLASH, SPIKE.
- **Not yet drawn by the port:**
  - the steering indicator: WHEELSPR, 7 frames by DS:137FC, at (89, 3);
  - the armour icon: RADAR2 frame = armour type, frame + 4 while flashing (DS:8EC22 counts down; the flash is every other 2 frames), at (240, 5);
  - the nitro count: WAYP2 frame 0x21 + count, alternating with 0x22 + count while the nitro runs, at (66, 31).
- **DS:7158 is not a table.** It is the wayfinder's last-label cache (DS:7156/7158), read at the byte offset of the armour type. So the shift is effectively 0, and the cyan digits show the raw armour points (as the port does). Likely an original bug.
- **The vidcom:** not read (Unknown).

### 5. Fares and the wayfinder (Verified unless marked; ported, `Wayfinder.JobLabel`)
- **The refused / accepted lines:** not read (Unknown).
- **Labels:**
  - `start_special_job`: kind 1 → 6 HIT CAR, 5 → 8 BOMB JOB, 7 → 7 PACKAGE, 11 → 7 PACKAGE;
  - `show_city_map`: kind 3 → 5 GANG JOB, an ordinary fare → 9 DROP OFF;
  - the spawners: 8 → 10 FLY BOSS, 10 → 14 FOOTBALL, 12 → 12 ZOMBIES!, 13 → 15 ZOO MOB!;
  - 9 → 13 TOILETS! and 6 → 11 MAD MOB! are Likely (their values sit in registers set earlier).
- **`select_directional_map_waypoint`** (`0x517D4`): from the current pick (or the cab), the nearest map marker (the list DS:1331C, 40-byte entries, count DS:C724) whose bearing lies in the arrow's 90° sector. Its type becomes the wayfinder mode (1 REPAIR, 3 WEAPON, 4 EXIT; type 2 → 4). So the exits can be picked.
- **PICK UP:** confirmed. Every waiting fare's handler (`0x1FA7C`) writes its position each frame, and the last one updated wins.

### 6. Water and class 17
- **WAVE.SPR**: the drowning overlay, decoded in follow-up 4.
- **Class 17:** an open area; see follow-up 4.

### 7. Cheats
- **This SKIPIT.EXE has no `-cheater`, `-invince`, `-infinite` or `-nocar` strings.** `game_main` only reads `sassy version` and `noengine`. The cheats belong to another build (or to Q.EXE); not checked.

### Follow-up 3, second pass (2026-11-29)
- **Bumper bombs** (Verified; ported, `WeaponSystem.OnCabImpact`):
  - `cab_fire_shell_gun` (`0x2DEA0`) toggles DS:1388A's low word on each Ctrl press, which arms or disarms the charges ("REMOTE ARM/DISARM"; sound 5 = CLICKER.VOC);
  - in `vehicle_hits_cab` (`0x14A6C`), armed and with the car in front (`0x15070` = 1), `0x2DF1C` disarms them, uses one charge (DS:15DC) and spawns a blast (`0x3E4D8`); the car is jolted and destroyed (`0x20F44`, sub-state 3);
  - the hoverboy's contact `0x142C8` does the same.
  - The port's front test is a 90° sector (the exact bounds of `0x15070` are Unknown).
- **Spike mines** (three per round) and the **photon charge** (release fires, × charge / 4 + 1): ported.
- **Dash placement:** each spot was checked by matching the sprite's resting frame against CAB.IMG (a scratch tool on the user's data):

  | Readout | Where | Match |
  |---|---|---|
  | WHEELSPR frame 3 | (89, 153) | 4130 of 6580 pixels (3% at (89, 3)) |
  | RADAR2 frame 0 (the armour icon) | (240, 5) | 1380 of 1776 |
  | WAYP2 frame 0x21 (nitro 0) | (66, 181) | 63 of 63 |

  - So the blit base (EBX) differs per call: some readouts go 150 rows down into the dash panel, others don't.
  - Ported: the steering wheel by DS:137FC, the armour icon by type, and the nitro count (blinking while a nitro runs).
- **The vidcom** (`0x4F734`, Verified): 40 × 45 pixels of the composed passenger, each turned into grey level (R + G + B) / 6 of its 0–63 DAC colour (max 31) and stored as palette index 79 − level (CAB.IMG 48–79 runs white to black). Ported as a grey portrait; the crop stays ours.
- **Fare text lines** (`draw_city_map_status_panel` `0x523AC`, Verified): the map's status panel types a line at (52, 5):

  | Line | When |
  |---|---|
  | 0 | the offer |
  | 1 | declined |
  | 2 | accepted |
  | 3 | the map opened mid-ride (ported) |
  | 4 | on time |
  | 5 | late |

  Bomb and box-drop jobs show 4 or 5 by the result.
- **Map arrows:** ported as decoded in ▸ 5 (any bay or exit, by sector, from the last pick).

- **Missile homing** (Verified; ported, `WeaponSystem.Home`):
  - **Targeted:** the scan `0x2817C` → `0x28250` puts cars into the missile's frame (>> 5). A car within ±24 (about 48 m) gets `0x285E0`: a new shot aimed straight at it, its speed set from the distance (× DS:1968).
  - **Remote bomber:** a car in the box ahead (`0x28050`: −6..6 across, 2..10 ahead, in 32-unit steps) gets 3 bombs (`0x288BC`: ±8 scatter, speed 80–95).
  - **Multi-target:** locks a car in the same box (DS:1386C = 1, the target at +0x34), then turns toward it with `0x169AC(12)`: F9A0[12] = 144°/s. Road corners use rates 6 and 9 (72 and 108°/s).
  - **Port:** shots lock a car within LockRange in a 30° cone and turn toward it (720°/s = straight for the targeted missile and the bomber, 144°/s for the multi).
- **The Shocker** (Verified; ported, `WeaponSystem.FireCampaign`): every car's handler runs `0x1A5E8`.
  - While the Shocker's wave is active (DS:13890 = 1), a car within an 800 × 800 box round the wave (DS:13470 / DS:1346C) goes to state 99: thrown along the wave's heading at speed 0x3000 + rand, and destroyed.
  - While the mortar's kill flag DS:13894 is set, a car within a 1024 × 1024 box round DS:1344C / DS:13450 is destroyed (`0x48694`). That settles the mortar's box kill.
  - **Port:** one ±25 m box 25 m ahead of the cab destroys every car in it (shortcut: the wave doesn't sweep forward).
- **Road-following** (ported, `WeaponSystem.FollowLane`): the remote bomber, multi-target and roller mine head for the end of their lane edge and take the traffic's next edge (shortcut: node to node). Once they lock a car, they home.
- **Job targets drive** (attack mode 6, `0x46E48`; ported, `TrafficSystem.SetJobBox`): they drive the lanes inside the job box grown by 2 cells. Shortcut: no goal kinds and no firing at the cab.
- **Job targets' goals and fire** (attack mode 6, `0x46E48`, Verified; ported, `TrafficSystem.JobTargetAttack`):
  - outside the box the goal is the destination;
  - inside, a 1 in 32 chance per frame re-picks it among 0 (a random cell), 1 (the destination) and 2 (the cab);
  - with the cab as its goal and facing it, the target fires its front weapon (`0x227D8`).
  - The MISSIL actor line's own front gun and rear weapon (`+0x7C` / `+0x7E`, the ENEMY.ENC codes) are now used.
- **The hoverboy flies** (ported, `TrafficSystem.HoverboyTick`):
  - it picks its goals as in ▸ 3 and flies at speed 32, bobbing;
  - in JCITY it fires a homing missile every 4 s;
  - our numbers: a 144°/s turn, a ±1.2 m bob and a 3 m height;
  - since ported (2026-11-29, PROGRESS): the HOVRSET / SLUMLORD sprite (Likely, from the 5th ped bank slot) and wall sliding (our design; the original's flight collision is not decoded).

- **Volley and bomb-trail patterns** (Verified; ported, `TrafficSystem.TickBurst`): both step a table one entry per frame (99 = no shot, 999 = the end).
  - **Volley** (`attack_mode4_volley` `0x22894`, DS:5B60 = 99, 99, 0, 99, 99, 99, 0, 99, 999): bullets on frames 2 and 6, at heading offset 0 (+180 for the rear mode). They come from the muzzle table DS:5B74 / DS:5B78, indexed by (step & 1) + 2 × DS:1386A: ±20° at 20 units (other rows: 25 and 10 units). The end sets the cooldown F880 (10 s).
  - **Bomb trail** (`attack_mode5_bomb_trail` `0x229CC`, DS:5C34 every 4 bytes = 0, 99, 99, 99, 99, 2, 99, 99, 99, 99, 0, 999): bullets on frames 0, 5 and 10, fired backwards from 40 units behind. The end sets F7A8[rand % 24] = F790[12..35] (1–2.9 s).

### Follow-up 4 (2026-11-29)
- **Hoverboy hit points** (Verified; ported, `JobSystem` case 8): `job_spawn_hoverboy_rival` (`0x13460`) sets hp = `DS:1314C`, which `load_missil_job_record` fills with the MISSIL record's value after the target count. The kind-8 records: PCITY record 6 = 60, 41, 47, 21, 25, 500, 10, **350**; JCITY record 2 = 60, 29, 33, 57, 61, 500, 10, **250**. The spawn also sets message 11, map label 10 (FLY BOSS), state 5, a 5:00 clock, a 0x18 × 0x20 box and scale 0x200.

- **The drowning waves** (Verified; ported, `CockpitOverlay.WaveTop`):
  - `update_player_vertical_motion` loads `wave.spr` (the string at DS:82B00) into the scratch buffer DS:9334C (pointer kept in DS:8ED40) when DS:8A6C goes to 1;
  - the renderer (`0x41176`, no defined function), while DS:8A6C ≠ 0, takes depth = floor (`0x41594`) − cab z and y = 100 + 2 × depth. Sinking adds to z, so y = 100 − 2 × the units sunk;
  - while 0 < y < 180 it blits two frames with the transparent mode-X blit `0x3E88C` (EAX bank, EDX frame, EBX x, ECX y, a pushed screen): frame t % 3 at x 160 and (t + 1) % 3 at x 0, where t is the timer word DS:937D4 (the FLI player paces by it; its rate is Unknown).
  - The file has 3 planar frames of 160 × 20 (7 + 3 × 3200 = 9607 bytes), so the strip spans the screen and rises from mid-screen to the top over the 25 frames of the sink.
  - **Port:** drawn into the dash texture over the windscreen only (Likely: the dash covers it); t runs at 20 Hz (shortcut).
- **COLLDAT class 17** (Verified; a scan of every read of the cell class DS:137BE and the class table DS:131C0): no routine tests for 17 by itself. Every class switch sends it to a branch shared with other classes:

  | Routine | Table | Class 17 goes with |
  |---|---|---|
  | `vehicle_drive_by_road_class` `0x18DFC` | `0x18DB8` (class − 1) | 12, 14: `vehicle_wander_open_area` |
  | `0x19CCC` | `0x19C88` | 3, 12, 14 |
  | `ped_walk_by_road_class` `0x1BDB0` | `0x1BD6C` | 3, 15 |
  | `ped_type7_walker_update` `0x1C25C` | `0x1C218` | 12–15 |
  | `walk_road_cells_from_player` `0x25A3C` | `0x259F4` | 12–15 (the default) |

  - So 17 is open ground: plain parkland without the battery drain of 14/15. The battery's +2 recharge keys on MAP block 113, which is class 17 only in PCITY.
  - Class 15 drives like 13 (turn to face the player), while 14 drives like 12.
  - **Port:** `OriginalAi.WalkRoad` already crosses 17. `TrafficMap.TagOf` still leaves 14, 15 and 17 untagged, so our pedestrians don't walk PCITY's parkland (6,861 cells of 14/15). That is a choice for the user.
- **Reload table DS:7038:** already decoded (cab weapons ▸ firing) and ported in `WeaponSystem`; nothing new.

### User checks (follow-up 3, in the running original)
1. **Mortar:** fire it on a straight road. It should burst in the air at the top of its arc into a spray of bomblets, not on impact.
2. **Photon spinner:** hold Ctrl a second before letting go. The shot should be bigger and hit harder than a tap.
3. **Spike mines:** one press should drop three spikes in a fan.
4. **Hoverboy (HOVER BOY job):** fit bumper bombs and ram it. We expect it to blow up at once.
5. **Uzi:** with the 33 or 50 cal, look out of the side (F1) and fire at a car. The row-5 bullet count should drop and the car should take hits.
6. **The big top-right digits:** take some damage. They should drop with the integrity bar (they are integrity, not speed).
7. **Ticker position:** confirm the ticker runs along the very bottom of the screen.

## How to close the unknowns
| Unknown | Method | Who | Cost |
|---|---|---|---|
| ~~Vehicle weapons/aggression~~ (done 2026-11-26); the remaining sub-states, the volley/bomb pattern tables, damage words 5/7/8 | Static RE, as before. | Claude | half a session |
| Types 11–15; marker 39, 51/55, 54 handlers; `0x16314`; `0x46AE0` goals | Static RE, as above. | Claude | 1 session |
| What the 21 vehicle types and the type-4/5/9 pedestrians look like | Render each `DS:6858` bank and the frames the handlers draw (`DS:5638` slot tables) in the Explorer, then compare with the original. | Claude, then the user checks by eye | small |
| The original's frame rate (it only affects raw frame counts: the spawn cadence, the crossroads cooldown, acceleration, the 1/128 crossing chance) | Record 10–20 s of the original in DOSBox (OBS or DOSBox-X's video capture) at the user's usual cycles, then count distinct frames with ffmpeg `mpdecimate`. Set `TrafficTuning.originalFrameRate` from that. | the user records, Claude counts | small |
| Handedness on screen, spawn pop-in at 5 cells, crossroads stops | Watch the original side by side with our Original profile (`tools/run_original.bat`). | the user | small |
| Run-time confirmation of fields (the actor pool, sub-states, timers) | DOSBox-X debugger build: find the LE load base by searching memory for the bytes at `0x32B78`, then watch the actor pool at that base + `DS:FC20`. Optional: Verified in code is already strong. | the user drives DOSBox (we don't automate it) | medium |

## Next
- Port: TRAFFIC.md ▸ "Original AI (step 11 RE)" has the porting summary; step 22's Original profile uses it (`Formats/OriginalAi.cs`).
