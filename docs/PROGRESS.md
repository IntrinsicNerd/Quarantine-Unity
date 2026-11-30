# Progress

## The flying boss: its own sprite, and no more flying through walls (2026-11-29)
- **Look (Likely):** the kind-8 rival now draws the district's boss sprite, HOVRSET in PCITY (and WCITY) and SLUMLORD in JCITY: the 5th ped bank slot (DS:689C/68C4/68F4), loaded only in those districts. Both are one front view whose hover discs light up over 3 frames; we cycle them at 8 fps (our design). Other districts keep the record's vehicle. `TrafficSystem.BuildBanks` / `SpawnHoverboy` / `HoverboyTick`.
  - Which bank the type-11 handler (`0x13614`) draws isn't decoded; the slot and the two sprites are the evidence.
- **Walls (our design):** the original's flight collision isn't decoded. Ours checks a 1.5 m clearance ahead at body and foot height, slides along a wall it meets and picks a new goal (`TrafficSystem.WallAhead`).
- **Fixed:** a pooled car that had been the boss kept its fixed sprite frame; car spawns now clear it.
- **Verified:**
  - `JobTargetTest`: PASS. With the cab parked behind a building, the rival met the wall 201 times in 15 s and passed through it 0 times. In PCITY it draws HOVRSET and cycles frames 0–2.
  - `CampaignTest.JobsBatch` PASS (the PCITY hoverboy job, 350 hp).
- **Not checked in play:** its size next to the cab (we scale it like a pedestrian: 66 px, about 2 m) and its hit box (still car-sized).

## Original ambient pedestrians spawn everywhere they should (2026-11-29, user request)
- **Cause 1, PCITY:** all its TRIGDAT ped blocks are parkland (COLLDAT 14/15). Our walk graph left parkland out, so no ambient ped could ever spawn there.
  - **Fix:** the walk graph now treats 14 and 17 as open ground, as the original's walker class switches do (DECOMP_LOG follow-up 4); `TrafficMap.IsOpenGround`, used by `SidewalkGraph.Build`. Tags are unchanged, so the map and cars are unaffected.
  - PCITY walk nodes went from 5,481 to 11,517, so peds walk the parks in every ped AI profile.
- **Cause 2, KCITY (a test artefact):** the soak's random drive circled the east end, where every block is cars-only. Over the whole map, 12% of KCITY spawn walks end on a ped block (offline simulation of `OriginalAi.WalkRoad` from every road cell).
  - **Fix:** the soak now jumps to a random road every 20 s and logs `OriginalSpawned`.
- **Faithful rarity (Likely):** WCITY's ped blocks are almost all plazas off the road, so only about 0.2% of the original's walks end on one; JCITY 5%, PCITY 3%, KCITY 12%, CITY 42%. Ambient peds stay rare there by the decoded rule; markers and job spawners still add theirs. Whether the original looks that empty is a DOSBox check.
- **Verified:**
  - `PedTest.PedSoakBatch -pedAi Original`, 5 min per district: PASS. Ambient spawns: CITY 192, KCITY 62, PCITY 17, JCITY 19, WCITY 0. No off-floor or car overlaps.
  - Calm soak: PASS.
  - `AiProfileTest` Original, Marker and PedCombat soaks: PASS. `PedHitTest`: PASS. Formats tests: 659 PASS.

## Pedestrian types: jaywalkers, dropped gang members (2026-11-29, user request)
- **Already ported, found while checking:** under the Original ped AI the ambient mix is the decoded one (standing figures = type 4, walkers = type 7, armed thugs = type 8; PCITY walkers are thugs), marker 43 standers, 42/45 thugs, 36 gunners, 44 grenadiers and the 37/40 rooftop droppers (type 6, landing as a thug facing the cab). DECOMP_LOG's "types 4 and 6 and wandering thugs are not ported" was out of date.
- **New: jaywalking** (type 7, `0x1F2BC`): a plain walker on a sidewalk edge has the original's 1/128 chance per frame to cross the road at speed 4 to the other sidewalk, then walks on (`PedestrianSystem.TryJaywalk` / `StepJaywalk`, Original profile only).
  - Our design: it needs straight road (`RoadTag.Road`) all the way across, a floor within a kerb's step and no wall; the far side is the nearest walk node straight across (the original walks to its fixed sidewalk line). It won't step out with a car body on the line and holds while one stands right ahead; cars brake for it as for any ped.
- **New: job gang members drop from the sky** (the job spawners `0x20DD4` / `0x2106C` / `0x212B0` make type 6): `SpawnJobThug` drops them like the rooftop droppers.
- **Verified:**
  - `PedTest.PedSoakBatch -pedAi Original` (new option, plus `-districts`), 5 min per district: PASS. CITY: 33 jaywalks, 0 off-floor, 0 car overlaps.
  - Calm soak: PASS.
  - `CampaignTest.JobsBatch` PASS, with the kill jobs' 30 / 40 kills now made with dropped thugs.
- **Found (fixed in the next entry above):** under Original, ambient peds almost never spawn in KCITY, PCITY or WCITY. In the soak every spawn try there failed the TRIGDAT ped-block test (1,199 of 1,199).
  - Ped-block road cells: CITY 863 of 2,102, KCITY 431 of 3,324, JCITY 99 of 1,948, WCITY 82 of 2,659, PCITY 0 of 909 (its ped blocks are all parkland, COLLDAT 14/15, which has no walk graph).
  - The spawn walk (4–5 road cells ahead) Likely misses them, or our TRIGDAT block lookup differs from the original's. Needs checking against `0x25828`. Debug: `PedestrianSystem.PedRoadCells`, and the soak logs `OriginalSpawnFails`.

## Full test re-run, class 17 (2026-11-29)
- **Every batch re-run** (44 Unity batches plus the 659 Formats tests), after follow-ups 3 and 4:
  - all pass except the CITY traffic soak (fixed below);
  - three tests were fixed:
    - `WeaponTest` homing: it now picks a car with a clear lane behind it. The decoded volleys change which cars live, and the old pick put the launch point behind a corner.
    - `DriveTest.PlayModeBatch`: it places the camera itself (as `CleanHudTest` does), because a batch-mode editor doesn't run LateUpdate between its steps.
    - `CleanHudTest` only needed its output folder.
  - `SmokeTest` needs `-smokeOut`, and the six play-mode batches must run without `-quit`.
- **The CITY traffic soak failure is fixed:** junction starvation at CITY's double-width crossings.
  - A car waiting inside one junction for the next junction edge was starved by steady cross traffic until the 8 s stuck respawn: 4 times in one minute at cell (34,48).
  - **Fix (`TrafficSystem.TryReserve`):** a car may not reserve a junction edge that conflicts with one another car has waited longer for (over 2 s). The longest waiter never yields, so waiters can't deadlock.
  - CITY stuck respawns went from 33 to 19 per 10 minutes; all five districts pass.
- **Two fixes the re-run turned up:**
  - **Pedestrians:** a pedestrian on a crosswalk now holds while a car body stands across its next step. Before, a car that braked late for it could stop on the crosswalk, and the pedestrian walked through it (Gentle, CITY: 40 overlap ticks). `PedestrianSystem.Step`.
  - **Road-following shots:** the roller mine, remote bomber and multi-target missile could pick a lane on another road. `LaneEdgeAlong` took the nearest graph node's out-edges, and on CITY's long straight edges that node can be on a cross street: the roller headed 251 m to the side and hit a wall. It now takes the nearest edge running the same way.
- **Soak diagnostics:**
  - `TrafficSoakBatch` takes `-districts CITY` and lists each stuck respawn's time and cell;
  - `-probeCell x,y -probeFrom s` dumps the cars at one junction (`TrafficSystem.DebugJunction`).
- **Verified (2026-11-29, after the fixes):**
  - every Unity batch passes: 33 edit-mode, 7 play-mode, plus the renders;
  - the Formats tests pass (659).
- **COLLDAT class 17 decoded:** an open area like 12/14 (DECOMP_LOG follow-up 4). Our pedestrians still don't walk 14/15/17 parkland (`TrafficMap.TagOf`, a choice for you).

## Decomp follow-up 4: hoverboy hit points, drowning waves (2026-11-29)
- **Hoverboy hit points:** they come from the job record (350 in PCITY, 250 in JCITY), not 20. `JobSystem` case 8; `CampaignTest.JobsBatch` checks it (PASS).
- **Drowning waves:** WAVE.SPR is the water rising over the windscreen while the cab sinks: two 160×20 strips, animated over 3 frames, rising from mid-screen to the top (`CockpitOverlay.WaveTop`). `CrashTest.DrownBatch` checks it in PCITY and WCITY (PASS).
- **Unverified:**
  - the waves' animation rate (20 Hz, ours);
  - whether the dash covers them (we draw them on the windscreen only).
- **Also:** the reload table DS:7038 was already decoded and ported. `upscale_textures.ps1` now works from a worktree.

## Enemy volleys and bomb trails decoded (2026-11-29)
- **Volley:** 2 bullets on frames 2 and 6, from alternating ±20° muzzles, then 10 s before the next.
- **Bomb trail:** 3 backward bullets on frames 0, 5 and 10, then 1–2.9 s.
- This replaces our 5-bullet burst (DECOMP_LOG follow-up 3, `TrafficSystem.TickBurst`).
- **Fixed:** the hoverboy no longer climbs away (its floor probe hit its own collider).
- **Verified:** JobTargetTest, AiProfileTest WeaponsSoak and OriginalSoak PASS.

## Texture upscaling, S10-T06 (2026-11-29, user decision: build it)
- **`tools\upscale_textures.ps1`:**
  - downloads Real-ESRGAN ncnn-vulkan (BSD-3) into the gitignored `tools\realesrgan\`;
  - exports each district's 64×64 walls and floors (the new CLI command `export-surfaces`, `Quarantine.Export.SurfaceExport`);
  - upscales them 4× into `LocalLow\Quarantine Port\Quarantine\Upscaled\<district>\`.
  - It runs on your machine only; nothing derived goes into the repo or the build.
- **Seams:** each surface is exported tiled 3 × 3, and the game keeps the centre third of the upscaled image, so repeating walls and floors join up the way they tile.
- **Game:** Settings ▸ Graphics ▸ "Upscaled walls and floors", off by default; it takes effect from the next district load.
  - `DistrictBuilder.BuildUpscaledSurfaceArray` builds 256×256 bilinear layers; a missing file falls back to the original scaled ×4.
  - Original stays the default.
- **Not covered:** sprites (cars, people, objects, the dash) stay original.
- **Verified:** `UpscaleTest` (new) PASS, using hand-made PNGs: the layers are 256×256, the centre thirds are used the right way up, and the ×4 fallback works. The CLI export writes 1,062 surfaces (KCITY 195).
- **Run (2026-11-29):** the script upscaled every district (KCITY 195 surfaces, PCITY 87, 768×768 each). The look in play is not checked yet.

## Original side views (2026-11-29, user request)
- With the Original HUD, F1 / F3 now always show the original's door frame (LDOOR35, mirrored on the right; 0x31E08 shows it for views 0 and 1 whatever is fitted) with the dash's DOS camera framing; the Uzi and crosshair only with the side arm (33 / 50 cal). With the Clean HUD the side views keep the clean HUD (and the Uzi with the side arm). H switches, as for the dash. "Stretch dashboard to screen width" stretches the frame too.
- New debug option `-look left|right` with `-screenshot`. Checked in the build: Original left / right (mirrored) and Clean left, 0 exceptions.

## Decomp follow-up 3, second pass: more ports (2026-11-29)
- **Bumper bombs:** Ctrl arms and disarms them. Armed, ramming a car in front destroys it, uses one charge and disarms them (the hoverboy too).
- **Spike mines:** three per round, in a fan.
- **Photon spinner:** hold to charge, release to fire (×1–×3).
- **Dash:** the steering wheel turns with the steering (WHEELSPR), the armour icon (RADAR2) sits under the integrity digits, and the nitro count shows in the NITRO window. Each spot is verified against CAB.IMG.
- **Vidcom:** the passenger is grey, as the original.
- **Map:** opening it mid-ride shows the passenger's line 3, and the arrows pick bays and exits by direction (the wayfinder follows).
- **Verified:** CampaignTest ShopsBatch (new checks: photon, spikes, bumper toggle, map picks), JobsBatch, FaresBatch; MapTest MapBatch; FareTest; DriveTest.CockpitRenderBatch renders the new readouts.
- **Not checked in play:** the ramming kill (it needs a collision), the vidcom in a real ride, and the wheel's steering scale (cab steering × 400, Likely).
- **Missile homing:** the targeted missile and the remote bomber re-aim straight at a car they lock onto. The multi-target turns toward its lock at 144°/s.
- **Shocker:** destroys every car in a ±25 m box ahead (decoded: the wave flings cars away within ±400 units). WeaponTest has a homing check; CampaignTest checks the Shocker uses a charge.
- **Road-following:** the remote bomber, multi-target and roller mine follow the lanes until they lock. WeaponTest: the roller takes 7 lane edges in 3 s.
- **Job targets** drive inside their job box (attack mode 6) instead of standing parked; DUMP A LUMP's objects stay put. JobTargetTest (new): PASS.
- **Job targets** carry their MISSIL weapons, re-pick goals as the original and fire the front gun at the cab when it is their goal.
- **The hoverboy flies** after the cab or around the box, bobbing, with JCITY homing missiles every 4 s. JobTargetTest checks both.
- **Still not ported:** the hoverboy's boarder sprite and its wall collisions in flight.

## Decomp follow-up 3: weapons, enemies, dash details (2026-11-29)
Prompt: `Prompts/DECOMP_FOLLOWUP3.md`. Decoded in DECOMP_LOG "follow-up 3"; the actor handlers were decompiled headless (method there).

**Done (ported)**
- **Special weapons** (`WeaponSystem.CampaignWeapon`): every row 0–4 item now uses its decoded speed, life, arc and damage. Shots can climb and fall (`Weapon.Up`, `Gravity`), and the mortar bursts at the top of its arc. Still stand-ins: homing, road-following (bomber, multi, roller), the photon charge, the three spike mines and the Shocker's push.
- **Headlight guns / Uzi:** a 60 m hit every 0.1 s, damage 1/2/3 by calibre. The Uzi is the same guns firing out of a side window.
- **Wayfinder labels per job kind** (`Wayfinder.JobLabel`): 10 FOOTBALL, 11 PACKAGE, 12 ZOMBIES! (were guessed by name).

**Verified**
- WeaponTest PASS, with a new lobbed check: the mortar bursts at 0.57 s and the gel lands.
- CampaignTest Jobs and Shops PASS. MapTest RadarBatch PASS.

**Decoded, not ported**
- The hoverboy: its states, a JCITY homing missile every 4 s, and bumper bombs kill it on contact.
- The steering-wheel indicator (WHEELSPR), the armour icon (RADAR2) and the nitro count (WAYP2).
- The map's arrow-key waypoint picking.
- The integrity digits: the decomp's "speed" label was wrong; the port already shows integrity.
- DS:7158 is not a shift table (the shift is effectively 0).

**Unknown / not attempted**
- The vidcom, the fare reply lines, WAVE.SPR's drawing, class 17, the volley patterns, the bumper bombs on cars, and the Shocker's effect.
- This EXE has no cheat flags.
- The DOSBox checks at the end of DECOMP_LOG "follow-up 3".

## Dashboard motion blur (2026-11-29, user request)
- Settings ▸ Enhanced ▸ "Dashboard motion blur" (0–1, default 0.3): with Enhanced motion blur on, `CockpitOverlay` enqueues a pass after post-processing (`DashSharpPass`, RenderGraph raster pass, the dash shader's new "Sharp" pass) that redraws the dash at 1 − that opacity, so the blur shows on the dash only that much (0 = a sharp dash). The Display filter still runs after it.
- Checked in the build: Enhanced + motion blur during the benchmark spin, dash blur 1 vs 0: the sharp copy lines up exactly and the wayfinder reads cleanly; 0 exceptions.

## Decomp follow-up 2 ports: wayfinder, dash, radar, ticker (2026-11-29)
**Done** (DECOMP_LOG follow-up 2 ▸ 4 and ▸ 7):
- **Wayfinder** (`Wayfinder.cs`): the label is the EXE's DS:7114 string (FOR HIRE, REPAIR, WEAPON, PICK UP, EXIT, GANG JOB, HIT CAR, PACKAGE, BOMB JOB, DROP OFF, FLY BOSS, MAD MOB!, ZOMBIES!, TOILETS!, FOOTBALL, ZOO MOB!) drawn in BFONT1 (planar 4×5 glyphs, the 32-px label slot). Targets: a fare's destination (DROP OFF), a job's destination or its live target (job label by kind: our matching by name), with no passenger the bay picked on the map (REPAIR / WEAPON), EXIT once the district's last job is won, else the nearest waiting fare (PICK UP; the original takes the last fare updated). **T** steps a destroy-targets job's wayfinder through its live targets. **Map:** in the campaign with no passenger, Left / Right pick the bay (automatic → REPAIR → WEAPON; the original picks by direction); A / D and Up / Down still pan.
- **Dash:** the cyan digits under the integrity show the armour's points (the per-type shift table DS:7158 is ambiguous, so the raw points); the "TRK" digit shows the CD track playing; the weapon icon's top-left is the decoded (76, 18), still half size.
- **Kept on purpose:** the decomp labels the big top-right digits "speed" (DS:1391E >> 18, coloured by integrity), but the reference shots read 100 at rest, which fits integrity points (400 as 16.16 → 100). We keep integrity there; open question. Not ported (the sprite or position isn't settled): the armour icon (240, 5), the nitro count, the steering indicator, and the coordinates in the 150-px-offset frame (CD digit, nitro).
- **Radar:** the original's 4×4 RADAR2 dots (frame 9 vehicles, 10 waiting fares; the colour-blind option and our fare-destination dot keep the 2×2 dots), default range 44 m (the original's ~700 units; slider 30–500 m; saved settings keep theirs).
- **Ticker** on the Original dash: the original's 76×7 strip at (4, 42) under the vidcom, stepping one 4-px cell per 1/12 s (48 px/s). Clean HUD and chase view keep the wide band.
- **Boarding** speed: under 1.25 m/s (|speed word| < 10), was 0.625.
- The Unity copy of `Quarantine.Formats.dll` was stale after the decomp merge (`ShopTables.ReadAmmoText`, `TrafficMap.Blocks`): re-synced.
**Verified:** `MapTest.RadarBatch`, `FareTest`, `CampaignTest.JobsBatch`, `DriveTest.SettingsBatch`, `CockpitRenderBatch`, `HopBatch`, `CrashTest.DrownBatch` PASS. **Not checked in play:** the labels and T on the dash, the map bay picking, the ticker strip's look.

## Decomp follow-up 2: the rules the port was guessing (2026-11-28)
Prompt: `Prompts/DECOMP_FOLLOWUP2.md`. Decoded in DECOMP_LOG "follow-up 2" (items 1–10; 11 not attempted). One commit per ported item.

**Done (ported)**
- **Battery** (`Battery.cs`): only parkland (COLLDAT 14/15) drains it, 1 per second; flat there costs 1 integrity point of 400 every 1/3 s; elsewhere it recharges 1 per second (2 on block 113); every shop visit fills it; the hop is free. Our earlier crawl-when-flat and hop cost are gone.
- **Hop** (`HovercabController`): the rise slows only on the 1/12 s tick, so it climbs 30 units (1.9 m) at 12 fps instead of 15; a ceiling within 50 units stops it; no bounce.
- **Drowning** (`CabDamage`): the cab sinks 2 units per frame for 50 units (1.25 s at 20 fps) before the run ends; the campaign game over then skips the screen cracks.
- **Ticker** (`Ticker`, `JobSystem`, `FareSystem`): replace vs queue as the EXE; counting jobs keep BOSS STRENGTH / ENEMIES LEFT / TOILETS LEFT on screen with a live number; the clock-out shows MISSION COMMENCING (the EXE's text 3); campaign PASSENGER PICKUP when the cab enters a waiting fare's cell.
- **Shop texts** (`Shops.cs`, `ShopScreen`, `WeaponSystem`): the weapon texts were read five entries late (DS:3CB8 instead of DS:3CA4); fixed, plus the ammo texts (DS:3D1C). The weapon-screen icons and the slot comments now use the right names. FORMATS open question 33 closed.
- **Drive-by** (`DriveBy`): the gun and the muzzle flash sit where the original draws them; the crosshair stays as our improvement.
- **Fares** (`FareSystem`, `JobSystem`): Y, Space or Esc accept an offer, only N declines; a late kind-7 delivery fails (B retry) instead of completing unpaid.
- **Armour**: the port's rule was already the original's; now Verified.

**Verified**
- Formats tests: 659 pass.
- Batch tests: BatteryTest, DriveTest (run and hop), CrashTest.DrownBatch, TickerTest, CampaignTest Jobs, Fares and Shops: all PASS.

**Unverified / Unknown**
- The ticker's real position (Likely a 76 × 7 strip at (4, 42)) and speed (12 cells/s); the port keeps its own.
- UZISPR2 (Likely the arm; a planar sprite we don't draw), the Uzi's hit and ammo, the vidcom, WAVE.SPR's use, class 17.
- Item 11 (weapon flights, hoverboy, volley patterns, DS:2652): not attempted; the weapon flights must be re-read with the corrected row names.
- The DOSBox checks at the end of DECOMP_LOG "follow-up 2".

## Play-test fixes (2026-11-28, user report)
- **Wayfinder pickups:** with no passenger the dash wayfinder shows "PICK UP" (WAYP2 frame 17), the arrow and the distance to the nearest waiting fare within 800 m; the clean HUD's fare box shows the same.
- **Guidance near the goal:** within 60 m of it the arrow points straight at it and the route is not re-planned (passing the goal no longer sends you round the block); the ribbon keeps the last route. The arrow sits higher: dash pixel y 50 (86 with the rear-view inset), clean HUD 0.88 (0.80 with the inset). Off-road drop-offs: the ribbon still ends at the road (a straight tail crossed walls and decks).
- **Delivery jobs failing early:** a late kind-7 delivery failed the job against the fare timer while the HUD showed the 50:00 job clock. The decomp says late deliveries pay 0 and still count: now they complete, unpaid.
- **Hop:** its per-frame steps run at 12 fps, the rate the original's speed and timer tables are built around (`i·12/fps`): airtime 0.57 s (was 0.34), peak still the decoded 0.94 m. It costs 1 battery unit and needs one (Seabrook's README says the hover boost draws on the battery; not decoded).
- **Clean HUD:** a battery bar (red while draining off road) and the passenger's picture (toggles under HUD).
- **Free Roam weapons:** a one-time settings migration turns Weapons on (saves from before kept the old "off").
- **Your own music:** a separate level (Audio ▸ Your own music: level), 0.45 by default.
- Verified: `GuidanceTest`, `DriveTest.HopBatch` (0.57 s), `CampaignTest.JobsBatch`, `FareTest`, `DriveTest.SettingsBatch`, `CleanHudTest` PASS.

## Drowning (2026-11-28, user request)
- Water is COLLDAT class 16: only the Park (lake, river) and the Wharf (harbour channel) have it, matching the sources that say you can drown there (MobyGames, TV Tropes; the original's code for it isn't decoded). `CabDamage` ends the run when the cab is on its support in a class-16 cell: integrity 0, no explosion, OOF.VOC, then the usual path (Free Roam respawn, campaign game-over screen). A hop over the river is safe while airborne; bridges and piers are road cells. Settings ▸ Gameplay ▸ Drowning (on).
- `CrashTest.DrownBatch` (new) PASS: PCITY and WCITY drown in an interior water cell and not at the spawn or with Drowning off; KCITY has no water cells.
- Not checked: whether walls keep the cab out of the water in places, and enemies ramming the cab in (the sources say they can).

## Dynamic passwords (2026-11-28, user request)
- Settings ▸ Gameplay ▸ "Campaign: new passwords every playthrough" (off by default; applies to new campaigns). A new campaign then gets five generated passwords (`PasswordGenerator`, Formats: themed word lists and sentence shapes of our own, upper case, at most 32 characters, distinct, seeded per campaign, saved with it). Each district's last special job hands over its own password: the quoted phrase after "PASSWORD" in the job's success text (every shipped FARE*.ENC password line has that shape) is swapped for the generated one. The gate then accepts only that password (no original passwords, alternate spellings or numeric codes).
- Verified: `PasswordGeneratorTests` (deterministic, distinct, typeable, the swap); `CampaignTest.JobsBatch`, `FaresBatch`, `FareTest` PASS with the change. Not checked in play: a full dynamic campaign.

## Campaign gaps from the manual (2026-11-28, part 2)
**Done**
- **Armour** (`CabDamage.Armour`, decoded 0x31F88): while the armour's points last they take a hit's points and the integrity loses points >> shift, the shift per type from DS:8C34 (0/1/2/3, read from the EXE). The type is stored when armour is bought (`CampaignState.armourType`). That the armour loses the full points is our reading (Likely).
- **Ticker** (`Ticker.cs`): the EXE's 14 ticker texts in FONT.SPR, scrolling along the windscreen's bottom; PASSENGER PICKUP (+ TAXI1-4.VOC) when a hailer is within 40 m, MISSION COMMENCING / COMPLETED / TIME UP, PACKAGE EJECTED, ENEMIES LEFT =n. Triggers and placement are ours (open question 32).
- **Weapon screen:** the selected special weapon's CWICON icon (half size, WEAPKING palette) under its ammo; icon per shop slot in `WeaponSystem.IconOfSlot` (some certain, the rest by order: Likely).
- **Vidcom:** the passenger's head and shoulders in the round monitor at the top left while riding.
- **Fare meter:** the campaign always shows the time left.
- **Side arm:** the drive-by screen needs the 33 or 50 cal hood guns (their 'free sub machine gun'; open question 33). Free Roam has the 50 cal.
- **Sounds** from the EXE's sound table: Enter horn (HORN.VOC), F10 curse (UPYERS.VOC), CARDOOR on accepting a fare, THANKS on a paid delivery, EJECT3 when a passenger leaves.
**Verified:** compiles; `CampaignTest.ShopsBatch` PASS. **Not run since:** the other batches, a build, any look at the new dash parts.
**Not done:** choosing the wayfinder target on the map (REPAIR / WEAPON / EXIT labels are WAYP2 frames 16, 18, 19; PICK UP 17, DROP OFF 20) and T for the next target.

## Original controls and dash from the manual (2026-11-28, user request)
Sources: the user's play memory, the original manual and DOS reference card (facts paraphrased in `docs/MANUAL_FACTS.md`), the decomp.
**Done**
- **Free Roam starts with every weapon:** with shop data, Weapons (now on by default) gives every special weapon in the weapons-shop table (rows 0–4, every item with a price and ammo; Alt cycles them, Ctrl fires) and the hood guns with the strongest shells (Space), all at full ammo, refilled on respawn. Without the shop tables it falls back to step 18's six stand-ins. Saved settings keep their old Weapons value.
- **Campaign starts with the hood guns:** a new campaign has the 20 mm shells fitted with their max ammo (250 from the table; the new-game shots read 250 above the wheel). Likely: manual + shots + the user; the new-game reset `0x326A8` isn't read.
- **Space** fires the hood guns in both modes (it was campaign-only). **N** joins Tab for nitro (card says N, decomp Tab: FORMATS open question 30).
- **Dash** (manual pages 5 and 10 label it): the beige counter is now the hood guns' bullet count (was speed, our design), the red one the battery, the green digits in the top-left weapon screen the special weapon's ammo. Spawn renders are unchanged (same digits at a new game).
- **Battery** (`Battery.cs`, our design for the rates and the flat effect): off a COLLDAT road cell it drains 1/s, on the road it recharges 1/s, capacity 30 or the bought battery (30/60/90). Flat and off road, the cab can't go faster than 4 m/s. Settings ▸ Gameplay: `battery` (on).
- **Fares:** the offer screen now asks "ACCEPT? (Y)ES / (N)O" and waits (pad A / B; Esc declines). Yes shows the passenger's accepted line and starts the ride (a special job's clock starts only then); No shows the refused line and the passenger leaves (a declined job stays untaken: our design). **E** ejects an ordinary passenger (fare lost) or cancels a non-drop special job (it fails); drop jobs keep E for the package.
- **Radar:** cars plus people hailing a cab (yellow); other pedestrians are no longer shown (manual: hover vehicles only; the user: fares too).
- **Views:** F1 / F2 / F3 look left / ahead / right (plain F keys; not while a shop or passenger screen is open). The dash hides in a side view.
- **Drive-by screen** (`DriveBy.cs`): a side view shows `LDOOR35.IMG` (mirrored on the right) with the `UZISPR` arm and muzzle flashes; our improvement: a crosshair moved by the mouse or right stick inside the window, and Space fires the Uzi along it (spending the hood guns' rounds: our design). Every cab has the side arm (which shop item it is: Unknown).
- **Hop (user: "underwhelming"):** two fixes. (1) It now steps per original frame like the code (rising 8, 5, 2 engine units, falling 0, 3, 6, 9, 12…), interpolated for display: the smooth version we had peaked at ~0.67 m, the decoded steps peak at 15 units = 0.94 m. (2) Those steps are raw frames (DECOMP_LOG "Timing"), so they now run at `HovercabTuning.hopFrameRate` = 20, the same unmeasured original frame rate as the other raw-frame counts, instead of Seabrook's 35 Hz tick: airtime 0.15 s → 0.34 s. Plus the landing bump: on touchdown the cockpit eye follows the original's displacement pattern (SKIPIT.EXE `DS:8B90` row 4, read at run time; Seabrook's `landingOffsets`), about a 0.3 m dip and recovery.
**Verified**
- `DriveTest.HopBatch` (new) PASS: peak 0.938 m, airtime 0.34 s, lands on the support. `CampaignTest.FaresBatch`, `JobsBatch`, `ShopsBatch`, `FareTest`, `WeaponTest` (pinned to the stand-ins), `MapTest.RadarBatch`, `DriveTest.SettingsBatch` PASS.
- Test fixes: the jobs batch compares the offer text (`FareSystem.OfferText`), and its kill loop ran to 30 kills while kind 13 needs 40 (`KillQuota`).
- The Y/N prompt is its own amber bar at the top of the passenger screen (appended to the text it fell off the 4-line box in WCITY).
**Not verified / needs a human**
- How all of it feels: the drive-by aim, the landing bump, the battery drain, the Y/N prompt wording.

## Release build v0.1.0 (2026-11-28, not published)
- `tools\build.ps1` from `cc38f83`: build OK, 101.6 MB, no game data signatures. Zipped as `Builds\Quarantine-Port-v0.1.0-win64.zip` (37.9 MB, without the `_BurstDebugInformation`/`BackUpThisFolder` do-not-ship folder).
- **Black-screen fix:** the first build showed only black: URP strips SSAO's resources when the feature is stored inactive (ours is, for Original), then throws a NullReferenceException creating the renderer every frame. `BuildTool.Build` now sets SSAO active in memory during the build only (`PostFx.Apply` sets it from the settings at run time). The fixed exe runs windowed with 0 exceptions in Player.log. The `-batchmode` benchmark missed this because batchmode doesn't render.
- **Verified:** 657 xUnit pass; the built exe loads KCITY from the game data and runs `-batchmode -benchmark 5` (500 cars, 1000 peds, avg 2.48 ms at 3840×2160 internal) and quits cleanly.
- **Not checked:** the first-run folder picker on a machine with no saved path; the Unity play-mode batches weren't re-run after the step 29 merge.
- **Enhanced too dark in builds:** URP keeps its HDR colour-grading post variants only when the asset is set to HDR; ours is LDR (Original) and Enhanced switches the runtime copy to HDR, so builds graded every frame far too dark (dash included). `BuildTool.Build` now sets HDR grading during the build only, like SSAO. Found with the new `-screenshot file.png` player flag (one frame 5 s after the district loads, then quit). Rebuilt and checked: a KCITY night capture from the build now matches the editor's Enhanced look, dash at full brightness, 0 exceptions. The reported UI blur didn't show in the capture.
- **Passwords:** the alternate spellings and numeric codes now always open the exit gate; the setting is gone (user decision). StoryBatch updated, not re-run.
- Release notes drafted in `docs/RELEASE_NOTES.md`. Not tagged or published, and the repo has no LICENSE file yet.
- **Invisible sidewalk objects in builds:** `District.shader` declared `_BILLBOARD` as `shader_feature_local`; the billboard material is made at run time, so the build stripped the variant and every billboard (lamp posts, signs, litter) drew zero-width while its collider and lamp light stayed. Now `multi_compile_local`. Rebuilt: a KCITY capture shows the posts and signs, 0 exceptions.
- **Route guidance (user report: confused re-routing, arrow not quite right):**
  - `NearestEdge` sampled each lane at 5 points, so a long lane's start/end spot could be a quarter of its length off, and a short parallel lane could win. Now every ≤ 2 m, after a 5-sample pass that skips lanes that can't be nearest (plan times back to 17–89 ms).
  - A re-plan whose route started > 10 m from the cab counted as off route at once and re-planned every 0.5 s (each up to ~90 ms). The tracker now allows that starting gap (up to 20 m extra) until the cab reaches the route, and re-plans every 2 s while the gap lasts.
  - Where a route passes the cab again on the other lane, the tracker could snap to that leg; legs running against the cab's heading now score 8 m further, later legs 1 m per 50 m.
  - The arrow leans toward the route when the cab is more than 4 m off it (fully at 10 m), instead of pointing parallel to it.
  - `GuidanceTest` adds: no re-plans and no backward progress while on the route; the same walk 5 m beside the route (same level) with no re-plans and the arrow within 20°. PASS in CITY, KCITY, PCITY, JCITY, WCITY. Not checked: the feel while driving.
- **Keys:** F1–F4 (fly, cab↔fly, debug, lanes) are now Ctrl+F1–F4, so plain F keys are free for the shops (the original's tabs). Ctrl+F5 or Settings ▸ HUD ▸ *Show key hints* hides the hint line (the weapon readout stays). Left Ctrl is also Fire, so Ctrl+F with the left Ctrl fires once when weapons are on; right Ctrl doesn't. Not checked in play.
- **Menus restyled (user request: less generic, more in-game):** the title, pause, settings, saves, music and district pages share one look in `UI/QuarantineRuntimeTheme.tss` (our design): dark bevelled panels with an amber top edge, steel buttons with a cyan hover and an amber gamepad/keyboard focus, amber toggles and sliders, lit settings tab. Headings are drawn in the original FONT.SPR (read from the player's data at run time, never saved; plain text without it). Title buttons now size to their text (the long "Continue (district)" was cut off). Checked from the build at 1280×720 with the new `-menu title|pause|settings` option to `-screenshot`: all three render, 0 exceptions. Not done: the IMGUI loading/folder-picker screens, the shop and map screens (already original art), and the dropdown pop-up list.
- **Anti-aliasing options (user request: as much as possible):** Settings ▸ Graphics now has *MSAA* (Off / 2× / 4× / 8×; 4× stays the default, as before), *post AA* (Off / FXAA / SMAA Low, Medium, High / TAA at Very High; post AA turns the camera's post stack on in Original too, with the Enhanced volume still off), and *Smooth sprite and cut-out edges* (alpha-to-coverage in `District.shader` and `Vehicle.shader`: a second, linearly filtered alpha sample ramps MSAA coverage over one screen pixel inside the opaque texel, so colours stay point-sampled; needs MSAA, off under TAA, which turns MSAA off). Render scale up to 2× is supersampling; 2 is URP's ceiling. Max = MSAA 8×, smooth edges, SMAA High, render scale 2. New debug option `-settingsJson '{...}'` overrides settings for one run without saving. Checked from the build, KCITY at 1280×720 in 7 setups (off, MSAA 8×, +smooth edges, FXAA, SMAA High, TAA, max): all render, 0 errors, and each changes the frame (smooth edges vs MSAA 8× alone: 1,843 pixels). Rendered benchmarks (`-benchmark 15 -settingsJson`, KCITY, 1920×1080, RTX 4060 + Ryzen 5 5500): with normal traffic (150 cars), max AA at 3840×2160 internal runs 429 fps avg / 3.6 ms 1% low in Original and 189 fps / 7.9 ms in Enhanced (Enhanced without AA at 1080p: 525 fps). Under the 500-car / 1000-ped stress load the 1% lows sit at 15–18 ms with or without AA (CPU-side traffic), and max AA adds ~1.5 ms over 4K-internal no-AA. Nothing to optimise for AA on this machine.
- **Benchmark fix:** since the first-launch AI default became Original, the stress benchmark only spawned the original's 10 cars / 10 peds; it now pins the density-based AI (500 / 1000 again). It also accepts `-settingsJson` and prints the AA settings.
- **Startup hang (seen twice in benchmark runs, not reproduced in 8 windowed launches):** both runs started in the saved Exclusive Full Screen mode from a background process and stopped before the district build with nothing in the log; likely the exclusive-fullscreen focus stall. Boot now logs why the game data folder was rejected when it falls back to the folder picker. Watch for it on a double-click launch.
- **First-launch defaults are the original game's** (user decision): car and pedestrian AI Original (were Calm), handling Original (was Arcade); everything else already defaulted to the original. Saved settings are untouched, so existing installs keep theirs. `DriveTest.SettingsBatch` PASS (checks the defaults); the traffic batches pin Calm AI so their results stay comparable.

## Steering wheel support (2026-11-28, user request after step 29)
**Done**
- `WheelInput.cs`: any axis of any connected device (not the keyboard or mouse) can be calibrated as steering, accelerator and
  brake. Each stores the control path and its rest and full values, so inverted, 0..1, -1..1 and combined-pedal axes all work.
- Settings ▸ Wheel: *Set up wheel* snapshots everything at rest, then per step waits for a return to rest and takes the axis
  that moves furthest and holds for 1 s. Skip per step, Clear, and a live steer/throttle readout.
- Driving: the wheel wins unless a key or pad is pushed further. *Direct steering* (default on) sets the cab's steering straight
  from the wheel, skipping the original's 2.04/s key ramp (`HovercabInput.direct`).
- Wheels in Xbox mode keep working through the existing pad bindings.

**Verified**
- `WheelTest.RunBatch`: mapping, the set-up steps on made-up samples, and a virtual Input System joystick (found, read, unplugged).

**Unverified (needs a real wheel)**
- How real wheels expose their axes (HID names, pedal ranges), and the driving feel. No force feedback.

## Step 29 (Phase D): release polish — gamepad, accessibility, README (2026-11-28)
Plan: `Prompts/29_release_polish.md`.

**Done**
- **Gamepad** (`PadInput.cs`, a null-safe helper):
  - map: d-pad down opens it, the stick pans, the bumpers zoom, and B or Start closes it;
  - shop: the d-pad or stick moves, A buys, B leaves;
  - fare, game-over and cutscene screens: any face button or Start skips, and holding one skips the whole cutscene;
  - jukebox: d-pad right plays the next track;
  - campaign: drop on d-pad left, the roof gun on the right bumper, nitro on the left bumper.
- **Menus with a pad:** UI Toolkit already falls back to the Input System's `DefaultInputActions` (pad navigate and submit) when there are no project-wide actions (`InputSystemProvider.cs`). So the only change is `Menus.FocusFirst`: with a pad connected, it focuses the first button whenever the pause, settings, music, saves, districts or title menu opens.
- **Accessibility:** Settings ▸ Camera ▸ "Colour-blind radar (cars blue)" covers the dash radar and the clean-HUD radar. Screen shake, dash flashes, subtitle sizes and HUD scale were already in.
- **README:** the campaign and Free Roam modes, a keyboard and gamepad controls table, the settings and accessibility options, the save folder and the Unity version.
- **Texture upscaling (S10-T06):** still skipped until the client decides.

**Verified**
- MapTest, RadarTest, FareTest, CutsceneTest, CampaignTest.ShopsBatch and CampaignTest.StoryBatch pass, with no compile errors.
- `tools/build.ps1`: Build OK, 101.6 MB, no game data signatures.

**Unverified (user checks; no pad in batch runs)**
- Every gamepad binding, and moving through the menus with a pad (focus, A to select).
- The colour-blind radar's look on the dash: in some district palettes the nearest blue may be dark.

## Decomp follow-up ports: game over, crash damage, ped hits, kind 13, sky — DONE (2026-11-28)
Ported the Verified items from `Prompts/DECOMP_FOLLOWUP.md` (decoded in DECOMP_LOG "follow-up 1–5" to "8–11"), one commit each.

**Done**
- **Kind 13 (ZOO)** wins at **40** kills (`JobRules.KillQuota`). Kinds 10 and 13 have a 5:00 job clock.
- **Sky** (`SkyPanorama.shader`): screen-space like DOS. The 320-pixel image spans one 320-pixel DOS screen (eye 256 from it) and repeats every 90° of turn. DOS scrolls in 4-pixel steps; we scroll smoothly.
- **Crash damage** (`CabDamage`, Settings ▸ Gameplay ▸ "Crash damage", default Original):
  - Walls: a head-on hit (within 45° of the normal) costs velocity >> 7 points of 400 (68 m/s = 1%); a glancing hit costs nothing.
  - Cars: only side hits cost points, (mass / 10) × (car speed value / 4), with the mass from ENEMY.ENC (`EnemyTables.Mass`). The side test is our stand-in (headings more than 45° apart).
  - "Ours" keeps step 13's curve.
- **Pedestrian hits** (`PedHits.cs`, Settings ▸ Gameplay ▸ "Pedestrian hit rule", default Original): every contact kills (no shove) and halves the cab's speed. Peds gib from 22.6 m/s and fall below that. "Ours" keeps step 14's rule.
- **Game over** (`GameOverSequence.cs`):
  - the EXE's "GAME OVER" string at DOS (96, 88);
  - 10 DAMAGE.SPR cracks, one per 1/12 s, with 44MAG.VOC (cockpit view only), then 20 more steps;
  - FOLDERF5.IMG for 120 retraces, then FOLDERF6.IMG with STAMP.VOC until any key;
  - then our menu (load the last save, or the title), standing in for the original's options menu.

**Verified**
- Formats tests: 657 pass.
- `CrashTest`: PASS, with new checks for the original rule (head-on 68 m/s = 1.00%, 15 m/s = 0, 60° glancing = 0).
- `PedHitTest`: PASS, with new checks for the original rule (2/5/15 m/s all kill and fall, no shoves; 30 m/s gibs).
- `CampaignTest.StoryBatch`: PASS (the sequence reaches FOLDERF6 after 10 cracks).
- `FidelityTest` sky shot in WCITY renders the panorama.

**Unverified (our stand-ins)**
- The crack sprite frame (0), its anchor (top-left) and the text's ink colour (white).
- The sky's scroll direction.
- The car side-hit test.
- Whether a parked cab kills a ped who walks into it (we still need 0.5 m/s).

## Step 28 (story part, S28-T01/T03/T04/T05): saves, game over, passwords — DONE (2026-11-27)
**Done**
- **Saves** (`CampaignSaves.cs`, our design): JSON of `CampaignState` plus the cab's integrity (`CampaignState.integrity`), one file per slot in `Application.persistentDataPath/Saves` (`save_auto.json`, `save_1…3.json`; written to a temp file, then replaced). The autosave is written on every district entry (not in the SCITY tunnel). Pause ▸ **Save / Load** (Campaign only; replaces "Change district" there): each slot's summary with Save here / Load. Title ▸ Continue campaign loads the newest slot (the old PlayerPrefs copy is the fallback). A load puts its integrity back on the cab. Batch mode (the test harnesses) writes to `%TEMP%/QuarantineTestSaves` instead, so tests never touch the player's saves.
- **.GAM import skipped**: no occupied original save to verify a field layout against.
- **Game over** (our design at the time; the original's cab-destroyed path is now decoded in DECOMP_LOG "follow-up 1–5": GAME OVER text, 10 screen cracks, the FOLDERF5/F6 pictures, any key, then a new-game reset to the options menu; no continue): in a campaign a wreck no longer respawns (`CabDamage.respawnOnWreck` off). The blast plays for the wreck delay, then time stops under a GAME OVER screen with "Load last save" (the newest slot) and "Back to the title". Free Roam keeps its respawn. A job clock-out stays a job failure only (0x2FBDC(3) is a HUD ticker message, S28 board decision).
- **Passwords** (BACKLOG B3/G8): Gameplay ▸ "Campaign: accept alternate passwords", off by default. Off: only the EXE's password, by the original's rule (prefix match; its key table types capitals only, so typed text is upper-cased). On: also `Campaign.AlsoAccepted`, which holds WCITY's "KEMO CITY IS A …" and "KEMO SITY …" (whole match, any case) and the unverified numeric codes. **Change:** the numeric codes used to be always accepted; they are now behind this setting as well.
- **Cutscenes wired**: New campaign = `Cutscene.PlayIntro`, then KCITY (`QuarantineBoot.NewCampaign`). Leaving the tunnel after WCITY = `Cutscene.PlayEnding`, then the title; the IMGUI ending stub is gone.
- Test: `CampaignTest.StoryBatch` (play mode, no `-quit`).

**Verified**
- `CampaignTest.StoryBatch` PASS, 7/7 checks, with the real cutscene player (each cutscene runs 10 frames, then the test skips it):
  - the intro (DRAKESS4.IMG on screen) reaches its done and KCITY;
  - the autosave on KCITY entry equals the live state;
  - save slot 1 at integrity 63, change cash/job/ammo/integrity, load: JSON identical, integrity 63;
  - a wreck shows game over, stays wrecked, stops time and doesn't respawn (3 s past the delay); Load last save (the autosave) restores cash 787 and integrity 63;
  - 0/8 alternates open with the setting off, 8/8 with it on; the 5 EXE passwords open either way;
  - the ending (END.FLI) reaches the title;
  - a Free Roam wreck still respawns at 100 %.
  - 0 errors.
- Re-runs PASS: `CampaignTest.FoundationBatch` (with both the stub and the real ending), `FaresBatch`, `ShopsBatch`, `JobsBatch`, `FreeRoamTest.SwitchBatch` (slowest switch 4.17 s), `DriveTest.CockpitRenderBatch`: `cockpit_spawn_original_1920x1080.png` **byte-identical** to `baseline_6000.6`.

**Not verified / open**
- What the original shows when the cab is destroyed, and whether it offers a continue: not decoded (the Ghidra MCP was not connected this session).
- Integrity is not carried between districts (a new district starts at 100 %, as before). Only a load restores it.
- The Save / Load page and the game-over screen were not looked at by hand.

## Step 28 (cutscene part, S28-T02): FLI decoder, intro and ending — DONE (2026-11-27)
**Done**
- **Formats** `FliDecoder.cs`: FLI/FLC chunk decoder from the Autodesk layout (COLOR_64, COLOR_256, BLACK, BRUN, DELTA_FLI, DELTA_FLC, COPY; PSTAMP skipped). `StoryScript`: still order, credit names and both story texts read from SKIPIT.EXE, and the EXE's scroll renderer (centred FONT.SPR lines brightening the picture). Not copied from any reference repo (quarantine-decode is GPL).
- **`Cutscene.cs`** (API unchanged: `PlayIntro(done)` / `PlayEnding(done)`; added `Playing` and `Begin(dataPath, intro, done)` for tests). Its own host object and OnGUI screen (320×200 at 4:3), decoding at run time. Intro: DRAKESS4/2/3/6, INTRO.FLI, opening text over its last frame. Ending: END.FLI, ENDSS2/3, ENDSS4 with the ending text over it, CRED1–4. Esc/Enter/click skips a section, holding any key 1 s skips all. No data → `done` at once. Timings from the EXE (18 Hz timer, docs/FORMATS.md "Cutscenes").
- Tests: `FliDecoderTests` (6), `CutsceneTest.RunBatch`.

**Verified**
- Every frame of TITLE/INTRO/END.FLI matches ffmpeg 7.1 pixel for pixel (31 + 259 + 202 frames); hashes of first/last frames in the tests.
- The sequence (files, order, last still kept, text pointers, tails, credit hold) from the decompile of 0x10918, 0x2ADFC, 0x4A210, 0x4A104, 0x49FD0.
- `CutsceneTest.RunBatch` PASS: INTRO/END first and last frames decode; the ending runs to done in 91.6 s simulated (9 sections in play_ending's order), the intro in 138.3 s; skip-a-section ends all 9 sections in 11 steps; skip-all ends in 2 steps; `done` is called exactly once; no data calls it at once. xUnit 657 pass.
- Looked at: the first intro frame, an ending text frame and CRED1 (PNGs in the scratchpad, not in the repo).

**Not verified / shortcuts**
- Not compared with the running original: scroll speed, still hold and fade length are from the decompile (the 18 Hz timer rate is the PIT default, Likely). Fades are linear 0.1 s, not the EXE's per-channel steps.
- No sound: the intro's CD audio and TITLE.FLI's voice aren't played. The intro AVIs (Duck TrueMotion) can't be played by Unity, so they are skipped.
- TITLE.FLI (the title-screen loop) is not part of `PlayIntro`.
- Brightening tables use the nearest palette colour (FORMATS.md Open question 28).

## Step 27: special jobs — DONE (2026-11-27)
The story missions: a job is a special fare = FARE%d.ENC dialogue (A/B) + a MISSIL%d.IMG record + a fixed state machine per kind (docs/DECOMP_LOG.md "mission scripting").

**Done**
- **Formats** (`Jobs.cs`): `MissilFile` (box, pay, count, 9-value actor lines; actors capped at what the record holds), `SpecialJob` (A/B blocks paired by position, kind + record from the offer's hex digits, text without the digits, missing-line fallback), `JobRules` (job clocks 50:00 / 30:00 for kind 3 / 5:00 for kinds 8 and 9, extra fare time, the progress byte: win = next index, fail = bit 7 → B text, the lump grid).
- **Offer:** when the cooldown is below 0 the next passenger is the district's next job: its A or B text on the passenger screen, the record's box as the destination, the record's pay as the price, the kind's extra fare time; the cooldown goes to 1 (two ordinary fares between jobs).
- **`JobSystem`** (per kind): 1 = one target from the first actor line at the destination; 3 = every actor line's target at its cell; 8 = the hoverboy rival (behaviour Unknown: a parked stand-in from the actor line); 9 = 15 one-hit objects on the decoded grid; 5 = bomb run, 11 = box drop (E drops; inside the box wins, outside loses; kind 5's clock running out does 100 damage in the cab); 7 = delivery (stop in the box: on time pays, late pays 0); 6 = RING O TREES (armed thugs appear near the box, win at 30 kills); 10, 12, 13 play like 6 (stand-in). Job clock ticks once a second; at 0:00 the job fails. HUD job message: title, clock, goal and the job's "contents" line.
- **Results:** a win pays the record's pay and advances the index; a fail or late delivery sets bit 7 so the B text is offered next. The district's last job (first value under 20) makes its password known and stops fares (fare gate 0).
- Job targets are persistent parked cars (only weapons remove them; they may exceed the traffic cap); job thugs' kills are counted.
- Tests: `JobTests` (3: MISSIL parsing, progress byte and clocks, every district's 7/7/9/11/8 jobs and records), `CampaignTest.JobsBatch`.

**Verified**
- `CampaignTest.JobsBatch` PASS: the first job of every kind in the shipped files (1, 3, 5, 6, 7, 8, 9, 10, 11, 12, 13) offered and won, paying exactly the record's pay (500 or 1000) and advancing the index; KCITY job 0 failed by clock → bit 7 → re-offered with the B text → won; KCITY's last job (kind 3, 4 targets) made the password known and stopped fares.
- The briefing screen looked at (CITY job 0: offer line without its code digits, passenger figure, $500 in the fare box). The HUD job message is IMGUI (not rendered in batch); its text is logged, e.g. "TANKER 30:00 targets left 3".
- Regression: 651 xUnit; CampaignTest fares, shops and foundation, FareTest, WeaponTest, AI profile soak, traffic and ped soaks, Boot play test all PASS.
- **Data finding (FORMATS.md Open question 27):** kinds 10–13 do ship (DECOMP_LOG says they don't); two B blocks are labelled "A"; FARE1 has a 5- and a 7-line block.

**Shortcuts / open**
- Targets stand still (the original's attack mode 6 wanders inside the box); targets with no mapped sprite bank borrow the first one; lumps and the hoverboy are drawn as vehicles.
- Job thugs appear on walkways near the box (or near the cab in parkland) instead of dropping from the sky.
- Kinds 10, 12, 13 win at 30 kills (our stand-in). Now decoded (DECOMP_LOG "follow-up 6–7", not ported yet): 10 = dropper, 30 kills; 13 = dropper, **40** kills; 12 = a crowd, 30 kills. The hoverboy's behaviour (0x13614) is decoded too: it bobs, steers to goals, fires homing missiles in JCITY, and 22-cal hits take 1 hp each.
- The bomb/box throw isn't simulated: it lands 3 m ahead. The refusal line isn't used (no decline mechanic is decoded).
- A job clock reaching 0:00 fails the job. (Corrected 2026-11-28: the original's `0x2FBDC(3)` is only a HUD ticker message; at 0:00 it drops the job and play goes on, no game over. See DECOMP_LOG "follow-up 1–5".)

## Step 26: shops and bays — DONE (2026-11-27)
In Campaign, fare cash buys weapons, ammo, repairs, batteries, armour and nitro in the two bay shops, and the cab fires what you bought. Free Roam's weapons sandbox (step 18) keeps its settings.

**Done**
- **Formats** (`Shops.cs`): `ShopTables` reads GAME.ENC words 5–124 (30 weapon entries: price, damage, max ammo, ammo price) and 125–172 (12 repair entries), BSTOCK.ENC (stock per district), and the item text from SKIPIT.EXE at runtime only (DS:3CB8 / DS:3D94, '#' = line break, up to 5 lines). Prices as decoded (row 5 ammo = ceil(quantity / word 2), repairs 5 per unit). `Shop`: install (full ammo, select the row except the roof gun row), ammo capped at max, repairs +4 % per unit up to 100, batteries/armour/nitro filled to their maximum; nothing is taken unless the whole purchase is affordable.
- **Shop screens** (`ShopScreen`): the original WEAPKING.IMG / REPAIRMA.IMG with FONT.SPR text: fitted rows (weapons) or stock (repair) in the left bars, the item's text in the box, its price after "$", money and integrity in their fields. Keys (ours; the picture shows CYCLE ←→, BUY ↵, EXIT ESC): Up/Down row, Left/Right item (repairs: amount), Enter buy, F1–F7 / F1–F4 tabs (CANNON and FIRE both open the hood row, Likely), Esc leave. Entering a bay pauses play; leaving puts the cab 6 m outside the bay face, facing out.
- **Campaign weapons** (`WeaponSystem`): rows 0–5 from the inventory with the decoded damage (word 1), max ammo (word 2) and reloads (DS:7038). Ctrl fires the selected row, Alt picks the next fitted row 0–4, Space fires the row-5 roof gun, Tab uses a nitro (87.5 m/s for 2 s; the map stays on M in Campaign). Shots now carry their own damage and hit/blast radius, so an item can differ from the stand-in it looks like. HUD shows the fitted item and ammo.
- **One enemy projectile system:** step 18's stand-in hostile guns now fire `HazardSystem.FireEnemy` (decoded speeds 64/96 and ENEMY.ENC damage, as B1) instead of a copy in `WeaponSystem`.
- Tests: `ShopTests` (4: DECOMP prices/stats, BSTOCK per district, item text shape, purchases), `CampaignTest.ShopsBatch`.

**Verified**
- `CampaignTest.ShopsBatch` PASS in all five road districts: the cab touching the weapons-bay face is in that bay; the first stocked item (gel lobber) costs exactly 549 with 300/300 ammo and its row selected; 18 rounds fired in 1 s; the top-up cost exactly 18 × 1; repairs from 50 % reached 100 for 65 (13 units × 5).
- Both shop screens looked at (KCITY): every field inside its box, the 5-line text fits.
- Regression: 648 xUnit; WeaponTest PASS (Free Roam sandbox unchanged; return fire now all through HazardSystem: Original 19 hostile shots / 12 hits in 2 min, Calm 0; 5-min soak pools flat 23 → 23, drained), HostileTest soak, AI profile Original soak, CampaignTest foundation + fares, FareTest, traffic and ped soaks, Boot play test all PASS.

**Shortcuts / open**
- Most items fly like one of step 18's six stand-ins: the gel stream, mortar arcs, missile flights, the multi-target charge, mine throws (all dropped behind) and slot 17's 3-way shot aren't ported. Photon spinner damage is Unknown (plasma stand-in; still Unknown after follow-up 7, `0x354B4` not read); remote bomber (64 m box kill) and bumper bombs (instant kill) use their decoded effects. Roof gun bursts of 4–6 aren't ported (steady fire).
- Batteries are bought and stored but nothing uses them yet (the original's power grid isn't decoded).
- The repair screen shows only the first line of the repair text plus the amount.

## Step 25: campaign fares — DONE (2026-11-27)
In Campaign, fares follow the decoded original rules (docs/DECOMP_LOG.md "fares"); Free Roam keeps step 17's rules (shared code, separate behaviour).

**Done**
- **Formats** (`Fares.cs`): `FareRules.CampaignLimitSeconds` (WCITY: elapsed + 600 s while the fare gate is under 20), `LateFare` (−10 per second past the limit, down to 0), `PayStep` (5 per frame, 1 below 5), and `FareDestinationScan` (persistent MAP cursor, stop at a marker 60–63 cell when rand < 20 of 256, accept 8–49 cells and not the cab's own cell). `OriginalAi.MarkerKind` 60–63 = `Fare`.
- **Who hails:** markers 60–63 spawn waiting fares from the original's marker scan, only in Campaign and only while the fare gate (`CampaignState.fareGate`, DS:38DC, starts at 60) is non-zero. Under the other car AI profiles the Campaign still runs the scan for fares only, and with marker actors switched off too, so fares never disappear. Waiting fares hail until picked up and don't scatter. Ambient (step 09/22) hailers don't hail in Campaign.
- **Fare flow** (`FareSystem`, Campaign branch): stop in the fare's cell → passenger screen, ordinary fare from FARE.ENC (`rand % 80 + 1`), destination from the scan, price = rate × cells ± 3 %, limit = 30 + rand%10 s + factor × cells·11/10 / 100. Stop in the destination cell: on time = price, late = decayed fare. Stop in another fare cell: nothing paid, passenger stays. The payout counts into `CampaignState.cash` at the original's rate; each finished fare lowers the cooldown (`fareCooldown`) by 1. The dash shows the running fare while riding, the cash otherwise.
- Tests: `CampaignFareTests` (7: DECOMP examples CITY 30 cells = 584–618 and 53–62 s, KCITY 76–85 s; WCITY 600 s; late decay; payout; 8–49 acceptance; the scan on a synthetic map; every road district has fare markers). `CampaignTest.FaresBatch`.

**Verified**
- `CampaignTest.FaresBatch` PASS in CITY, KCITY, PCITY, JCITY and WCITY: the marker scan spawns a waiting fare; no ambient hailers; pick-up; destination is a fare cell 8–49 cells away; on-time delivery pays exactly the price (e.g. CITY 33.4 cells → 680, limit 59 s) and drops the cooldown by 1; 30 s late pays price − 300 (e.g. WCITY 530 → 230); a stop at another fare cell pays 0 and keeps the passenger.

**Shortcuts / open**
- Special jobs (when the cooldown is below 0) are step 27: until then every passenger is an ordinary fare, and a late job's 0 pay isn't modelled.
- Stopping right beside a waiting fare (within 4 m) boards it even across the cell edge, because our fares stand on walkway nodes that can sit on the edge (the original: the cab in the marker cell).
- The wrong-cell result has no screen yet (the original shows the map with a message; its text isn't mapped).
- The pick-up speed test uses step 17's 10 units/s (the original's unit is Likely the dash speed value).
- The original alternates two hail frames every 10 frames; we reuse the step 09 wave animation.

## Step 20: fidelity gaps — DONE (2026-11-27)
**The user approved all Original-look changes** (2026-11-27). Each item has a live toggle in **Settings ▸ Graphics**; all default **on**. Pairs: `Quarantine.Editor.FidelityTest.ShotsBatch -outDir <dir>` (street / high / oblique per district; images contain game art, keep them out of the repo).

**Done**
- **Roof fill** (T01): Seabrook's `roofPatches` + `enclosedRoofCells` (MIT) ported into `DistrictMesh.BuildRoofs()`, separate from `BuildCell` so lanes, walkways and `SupportZ` never see roofs. Built into per-chunk `Roofs` children (no collider) so the toggle is live. Street views are pixel-identical (the original's camera is below roofs); high and oblique views lose the sky showing through building tops.
- **Distance darkening** (T02): Formats `DistrictRender` reads the DATA%d.DAT shade colour and SKIPIT.EXE's 16 remap weights (DS:8C5A) and 64 depth bands (DS:8C7A) (offsets from Seabrook, values checked: weights 0–15, bands 0→15). Shader keyword `QUARANTINE_DEPTHSHADE` (district and vehicle shaders, Original mode only): band = min(4·depth/110, 63), blend toward the shade colour by weight/16. **Darkening reach** slider from **original (108 m, default)**, where the DOS renderer's 7×7-cell view ends, up to **unlimited** (no darkening; verified pixel-identical to darkening off).
- **Sky panorama** (T03): the upper 320×100 of `*SKY.IMG` through the gameplay palette (as SKIPIT), on a camera-following sphere drawn first (`Quarantine/SkyPanorama`, `SkyPanorama.cs`, works in the rear-view inset). Wraps once around 360° (Seabrook); vertical placement from the DOS projection (horizon mid-screen, top row at slope 100/256). SCITY (panorama flag 0) gets the palette entry nearest its shade colour.
- **Animated walls** (T04): materials with TEXTURE flag 4 take ANIM%d.DAT rows in bank/image order; wall vertices carry the slot (uv1.w), `WallAnimator` runs the DOS phase clock (0x3609C: a phase step every 3 ticks at 35 Hz; a sequence advances when `phase & mask == 0`). Slots per district: CITY 8, KCITY 8, PCITY 3, JCITY 10, WCITY 7, SCITY 1.
- **Missing images** (T05, partly): placements and wall textures the bank doesn't have (14 CITY placement records used by hundreds of cells; 7 wall refs to images 12/13) are no longer drawn, as Seabrook does: the magenta squares all over Old Kemo are gone. The debug-tiles import still shows magenta; unresolved walls keep their colliders.
- **Lane heights** (T06): 9 floor-height samples per lane edge (`SupportZ` along the curve), so cars follow stepped ramps inside a cell. `SupportZ` now caches each cell's upward floors.
- Tests: `RoofTests` (no roof over any of 23,496 lane nodes; none on empty cells that reach the map edge; KCITY's 1,701 enclosed empty cells all roofed), `DistrictRenderTests`, `OpenQuestionTests` (prints where each open map question is). 636 xUnit.

**Verified**
- 636 xUnit pass. Unity batches PASS: drive (3 districts), traffic soak and ped soak (1 min per district), guidance, fares, Boot-scene play test, KCITY play test.
- Traffic floor mismatches (1-minute soak, before → after): CITY 28 → 14, KCITY 3 → 3, PCITY 0 → 0, JCITY 5 → 5, WCITY 5 → 2.
- Before/after pairs rendered for every item in all six districts and looked at.

**Why images are missing:** not a ripping problem. `OBJECTS.SPR`, `WALL2.SPR`, `JWALL6.SPR`, `CITY.BLK` and `SCITY.BLK` are byte-identical (SHA-1) in the CD install, the extracted CD and the DOS release, and every byte of each parses. The original's own data points past the end of complete files: CITY.BLK placement records use OBJECTS.SPR images 23–48 when it holds 23 (0–22), three wall materials ask for images 12/13 of 12-image banks, and SCITY.MAP uses block ID 19 with no BLK slot. Most likely authoring leftovers (art removed or renumbered after the maps were built). What the DOS engine shows there is still to be seen in the running game.

**Optional user check**
- In the running original (`tools/run_original.bat`), at the cells listed in FORMATS.md Open questions 0, 0b, 1: what is drawn where the CITY placements and wall images 12/13 are missing, what SCITY's block-ID-19 cells look like, and whether the Underground has traffic or pedestrians. Also the sky: how far it scrolls per turn and how high the skyline sits.

**Open / not done**
- **PCITY small islands:** still no cars on lane islands under 40 nodes. The step 11 decode says PCITY's off-road kinds (4X4SPR1, OFF2) drive the parkland (COLLDAT 14) that joins them; porting off-road driving is a feature of its own.
- Enclosed empty cells with no neighbouring roof edge stay open (JCITY 9, WCITY 88, SCITY 8), as in Seabrook; WCITY's are a large walled area.
- Depth shading blends continuously; DOS snaps to the nearest palette entry (needs indexed textures).
- Remaining traffic floor mismatches are most likely cars under decks (`SupportZ` returns the street level).

## Step 22: AI profiles — DONE (2026-11-27)
- **Built (our design, docs/TRAFFIC.md "AI profiles" and "Reactive aggression"):**
  - **Smart** cars: Original's turn weights and hostile drivers on our density spawning; A* route planning on the lane graph (step 23's search, now shared as `TrafficSystem.AStar`, with car costs for queues and dead ends); re-plan after 3 s in a queue; yield to the cab's predicted path at junctions; coordinated hostiles (one rams, the others box the cab in). Smart peds: time-gap crossing, scatter sideways from the cab's line, gather at wrecks/corpses, kerb hails at a slow cab.
  - **Gentle**: no hostile drivers, 2× gap and headway, yield to the cab, pull aside when tailgated. Gentle peds: never cross in front of the cab, flee from 2× as far.
  - **Reactive aggression** (`AggressionHeat`): +10 per ped killed, +15 per car attack (ram above the 5 m/s deadzone or weapon hit, once per car per second), +25 more for a wreck; nothing for self-defence; quiet time then linear decay. Heat drives the hostile share, chase radius, ram back-off, mine interval, ped flee radius and Original's armed thugs (from heat 30). Gentle reads heat as 0.
  - Settings ▸ Gameplay: Car AI and Pedestrian AI (all four), Hostile drivers (the maximum in Reactive), Aggression source, the two heat times. Hazards Auto = Mines + guns with Smart too.
  - Heat meter on the Clean HUD (Reactive only) and an F3 line (profiles, heat, quiet time, hostile share, self-defence hits, queued cars). Nothing new on the Original HUD.
- **Shared fixes found by the new soak** (Original showed them before this step): hostile cars at most 1 m toward the kerb, ease their offset out before walls and back to the lane through junctions (they used to snap up to 3.5 m in a tick); peds that just cross (Original) never step onto a crosswalk with a car within 3 m of it.
- **Verified:**
  - `AiProfileSoakTest.ProfileSoakBatch -minutes 10` PASS: 5 districts × 4 profiles, plus a live Calm → Smart → Gentle → Original switch per district (0 jumps, 0 off-road, 0 errors). Every run: 0 off-road, 0 car–ped overlaps, 0 jumps over 3 m, 0 ped wall/floor runs.
    - Per 100 car-minutes, all districts: stuck respawns Calm 0.93, Original 8.26, **Smart 1.10**, Gentle 1.07. Share of car-ticks queued + waiting at junctions: Original 0.21 % + 4.58 %, **Smart 0.06 % + 0.96 %**, Calm 0.01 % + 1.07 %, Gentle 0.01 % + 1.16 %.
    - Gentle: 0 hostile events, 0 hostile cars. Smart: 4–18 hostile events per district.
  - **Calm unchanged:** `TrafficTest.TrafficSoakBatch` and `PedTest.PedSoakBatch` (10 min) logs identical to the run on ed0700f before the change (apart from wall-clock times).
  - `AiProfileSoakTest.HeatBatch` PASS (CITY): 3 kills → 30, a ram → 45, a weapon hit → 60, a second ram within 1 s → 60; share 0.60 and 96/150 hostile cars, each car's flag matching its roll; ramming/shooting a hostile car and killing a fighting thug leave heat at 60; a wreck → 100; after the quiet time and decay heat 0, share 0, 0 hostile cars; Gentle stays 0; Fixed stays 0. Smart peds by a stopped cab and a fresh wreck: kerb hail and gathering both happened.
  - Re-runs PASS: `AiProfileTest.OriginalSoakBatch -minutes 3`, `HostileTest.SoakBatch -minutes 3 -aggression Both`, `PedHitTest`, `WeaponTest`, `AiProfileTest.PedCombatSoakBatch -minutes 3`, `CleanHudTest` (two new heat shots). `DriveTest.CockpitRenderBatch`: `cockpit_spawn_original_1920x1080.png` **byte-identical** to `baseline_6000.6`.
- **Unverified / not built:** Smart overtaking through the oncoming lane (not built: oncoming cars would not see it); scatter-sideways and gathering only checked by a scripted case, not by eye; Smart is not better than Calm on stuck respawns (only measured against Original, as asked); heat amounts and decay times are our guesses for feel; no play-mode feel test.

## Step 24: campaign foundation — DONE (2026-11-27, branch ClC/step11-decomp-b79025)
- **Decoded** (DECOMP_LOG "the tunnel exit, the exit screen texts and the bay banks"):
  - the block-script table;
  - the tunnel exit: stay in a SCITY block-8 cell for 149 stepper ticks;
  - the exit screen's 8 texts, including "TAMPERING DETECTED" on the third try;
  - the bay bank numbering (the EXE's own bank index: one exit-gate cell per district).
- **Corrected:** the password check is a prefix match, and the screen only types capitals. It is not an exact, case-sensitive compare.
- **Formats** (`Campaign.cs`):
  - the order, tunnel starts, job counts, bay table, texts and passwords (all read from SKIPIT.EXE, never stored);
  - `ExitGate` (3 tries, abort, the "passwords must be earned" lock) and `TunnelExitCounter`.

  Tests: `CampaignTests` (EXE tables, an exit gate per district, block-8 cells near every tunnel start).
- **Extra codes (user request):**
  - every district also takes one numeric international code from a list the user found online (levels 2–5 and End = the exits of KCITY, PCITY, CITY, JCITY, WCITY);
  - WCITY also takes "KEMO CITY IS A NICE PLACE TO VISIT" and the "KEMO SITY" easter egg (BACKLOG B3/G8).

  The numeric codes are **unverified**: neither known build (CD SKIPIT.EXE, DOS Q.EXE) contains them.
- **Unity:**
  - `CampaignState` (district, cash, job progress, cooldown, passwords known, inventory slots; mirrored to PlayerPrefs for Continue);
  - `CampaignDirector` on the Player:
    - bays are wall faces matched by texture; touching or passing through one raises its type;
    - the exit password screen (IMGUI, texts from the EXE);
    - the SCITY tunnel at the decoded start cell, then the exit to the next district, or an ending stub after WCITY;
    - an F8 debug panel.
  - Title: "New campaign" and "Continue campaign". The pause menu hides "Change district" in a campaign.
  - Settings ▸ Gameplay: "Campaign: passwords must be earned" (off by default). When on, every code is refused until the district's password is unlocked in play (step 27; the debug panel can grant it).
- **Verified:** `CampaignTest.FoundationBatch` PASS (play mode, with graphics, no `-quit`; the harness turns on `runInBackground` and clears the editor's Error Pause). New campaign → KCITY with 10 cash. In every district, driving into the exit bay wall opens the screen; three wrong tries close it; with "passwords must be earned" on, the real password is refused until unlocked. The right password lands at the decoded tunnel start (KCITY (58,7), PCITY (85,4), CITY (3,1), JCITY (90,2), WCITY (118,3)). Parking on a block-8 cell leaves for PCITY → CITY → JCITY → WCITY → the ending stub. Free Roam afterwards has no director; 0 errors.
- Regressions: `FreeRoamTest.SwitchBatch` PASS (identical counts between rounds; slowest switch 4.49 s), after two harness fixes it needed too (Error Pause, `runInBackground`). It also caught a texture leak from roadmap B2 (the turret, wreck and bomber banks were never freed): fixed. `FareTest` PASS; Formats 633 PASS.
- **Unverified:** the look of the exit screen (IMGUI, not the original's BAYLINK.KPG art); the ending is a stub until step 28.

## Phase C started: main merged, step prompts 24–28 written (2026-11-27, branch ClC/step11-decomp-b79025)
- **Merged main** (steps 16, 17, 18, 21) into the decomp branch. The overlap with roadmap B1/B2 is resolved:
  - **Car fields:** one set of fire/burst fields on `Car`, plus step 18's `hp`.
  - **Hit points:** in the Original profile, cars take them from ENEMY.ENC (10–56, the scale of step 18's decoded weapon damage). Step 18's `CarHitPoints` stays for Calm.
  - **Hostile fire:** step 18's stand-in (`TrafficWeapons.HostileFire`) now runs only for hostile cars without decoded weapons. The B1 weapons fire the rest, so no car fires twice.
  - **Muzzle:** one shared `Muzzle(Car, int)`.
  - **WeaponTest:** the return-fire check sets `carAi` (the live setting since step 22) and counts both projectile systems (step 18's WeaponSystem and B1's HazardSystem shots).
- **Known overlap, not merged:** there are two enemy projectile systems. Step 18's `WeaponSystem.FireEnemy` serves the stand-in hostile guns; `HazardSystem.FireEnemy` serves B1/B2. Unifying them is a follow-up for step 26, when the campaign weapons land.
- **Phase C prompts** (`Prompts/24_…` to `28_…`, ROADMAP Phase C): campaign foundation, campaign fares, shops and bays, special jobs, story/saves/cutscenes. They are grounded in the Phase B decode. Step 23 must land before 27.
- **Verified after the merge:** the Formats tests (626), and the Music, Weapons, Marker, MarkerHazards, PedCombat, OriginalSoak, Hostile, Hazard, PedSoak, PedHit and Calm TrafficSoak tests. WeaponTest (5 min), FareTest, MapTest and RadarTest all PASS too.
- `Prompts/STATE.md` is not touched: the runner adds steps 24–28 to its board when Phase C starts there.

## Phase B leftovers: JUNK.SET and GAME.ENC words 1–4 — CLOSED (2026-11-27)
- `JUNK.SET` is never read by the game; only the installer copies it.
- GAME.ENC words 1–4 are never read (word 1 is skipped; words 2–4 are only written).
- With roadmap B1/B2 done, Phase B is complete. What remains is in DECOMP_LOG "How to close the unknowns": the frame rate, the volley/bomb patterns and some sprite mappings.

## Wrecks (markers 31–33) — DONE (2026-11-27, branch ClC/step11-decomp-b79025)
- **Decoded:** the type-1 wreck's sprites (PEDx3 26/27 burning, 28 still) and the 31/32 selectors (checked against SKIPIT.EXE).
- **Unity:** `HazardSystem.SpawnWreck` (31/32: flicker, then sink after 8.3 s). Marker 33 is a stationary, unarmed kind-0 car (its wreck frames are not mapped).
- **Verified:** `AiProfileTest.MarkerHazardsBatch` PASS in all 5 districts: the burning wreck flickers, the still one stays on its frame, and both are gone 8.3–9.3 s after spawning. MarkerSoak, OriginalSoak, Hazard and the Calm TrafficSoak still PASS.
- **Roadmap B2 is done**, except the PCITY job object (54).

## Traps, posts and flyers — DONE (2026-11-27, branch ClC/step11-decomp-b79025)
- **Decoded** (DECOMP_LOG "grenade trap, missile posts and flyer weapons"):
  - the marker 39 trap trigger (the aligned 3- or 4-cell block);
  - the marker 51/55 missile post and its sweep table;
  - the spinner bomb (a flat 3 points) and the WCITY blimp shell (a flat 20 points).
- **Formats:** `OriginalAi.Trap*`, `Post*`, `Spinner*`, `Blimp*`, `Marker38/48*`, and the marker kinds GrenadeTrap, MissilePost and Flyer. Test: `Trap_post_and_flyer_tables_match_the_exe`.
- **Unity:**
  - the traps and posts (`MarkerHazards.cs`);
  - the flyers as hovering marker cars (`TrafficSystem.SpawnMarkerFlyer`/`FlyerTick`). The blimp bank is now in the car bank list (after the ambient weights, so Calm traffic is unchanged);
  - spinner bombs and shells (`EnemyShots.cs`).
- **Verified:** `AiProfileTest.MarkerHazardsBatch` PASS in all 5 districts:
  - every post fired 3 missiles and every trap threw 2 grenades;
  - the spinners dropped 11 bombs in PCITY and JCITY, and the blimp fired 19 shells in WCITY;
  - the CITY and KCITY blimps stayed passive.

  The MarkerSoak, PedCombat, Weapons, OriginalSoak, Hazard, Hostile, PedSoak, PedHit and Calm TrafficSoak tests still PASS.
- **Not ported:** wrecks 31–33 (sprites) and the PCITY lump 54.

## Marker hazards: pop-up turret and low bomber — DONE (2026-11-27, branch ClC/step11-decomp-b79025)
- **Decoded** (DECOMP_LOG "marker hazards, flyers and wrecks"):
  - the pop-up turret (41) cycle and sprites (PEDx3 17–23);
  - markers 50/53, which are a low bomber, not turrets: mines or bombs, EMISSILE 7–15, damage word 8 = its bombs;
  - timers round to whole frames, so the grenade gravity is corrected to 25 m/s² at 20 fps;
  - the flyers and wrecks in outline.
- **Formats:** `OriginalAi.Popup*`, `Bomber*`, `Bomb*`, `TimerFrames`, and the marker kinds PopupTurret and Bomber. Test: `Marker_hazard_tables_match_the_exe`.
- **Unity:** `MarkerHazards.cs` (turret and bomber), bombs in `EnemyShots.cs`, and spawning from `TrafficSystem.ScanMarker`.
- **Verified:** `AiProfileTest.MarkerHazardsBatch` PASS in all 5 districts:
  - the turret's first shot comes at 1.91 s, as expected;
  - both bombers drop 12 times in 8.3 s and are then gone;
  - a bomb hits the cab;
  - nothing fires with weapons off.

  The Marker, PedCombat, Weapons, Hazard and Hostile tests still PASS.
- **Not ported yet:** flyers (38/48: projectile damage Unknown) and wrecks (31–33: sprites Unknown). Also markers 39, 51/55 and 54.

## Pedestrian combat (Original) — DONE (2026-11-27, branch ClC/step11-decomp-b79025)
- **Decoded** (DECOMP_LOG "pedestrian combat"): the armed-thug attack rules (`0x1B7EC`), the shooting and throwing sequences (`DS:5890`, `DS:594C`), the grenade flight (`0x4D2A0`), the gunner loop, and the grenadier and dropper rules. ENEMY.ENC damage word 7 turned out to be the grenade (it was first logged as the wall-gun tracers).
- **Formats:** `OriginalAi.ThugDecide`, `GrenadeThrow`, the sequences, timers and constants, and the new marker kinds (Gunner, Grenadier, Dropper). New tests: `Ped_combat_tables_match_the_exe` and `Thug_attacks`.
- **Unity** (`PedCombat.cs`, grenades in `EnemyShots.cs`):
  - armed thugs shoot and throw grenades;
  - marker 36 gunners and 44 grenadiers;
  - marker 37/40 droppers drop thugs from above.
  
  Gated by "Enemy weapons (Original)".
- **Verified:** `AiProfileTest.PedCombatSoakBatch` PASS. Over 3 minutes per district: 22 ped bullets and 10 grenades in total, and 28 thugs dropped in KCITY. Damage is always the district's word; Calm and weapons-off fire nothing. The Marker, Weapons, OriginalSoak, Hostile, Hazard, PedSoak and PedHit tests still PASS.
- **Unverified:** how it looks in play. There are no throw or shoot animation frames yet. The thug's "shoot" roll is Likely (garbled compare).

## Roadmap B2: marker actors — FIRST SLICE DONE (2026-11-26, branch ClC/step11-decomp-b79025)
- **Decoded:**
  - the marker scan (`select_actor_scan_cell` `0x25590`: 5 cells ahead, column pattern `DS:60B4`, offsets `DS:6064`);
  - the parked and stopped car kinds (`DS:42C6`, `DS:42D0`);
  - the flyer kinds (`DS:B4EC`).

  See DECOMP_LOG "the marker scan and marker vehicles".
- **Open question:** the parked-car heading table `DS:42B2` (FORMATS.md).
- **Formats:** `OriginalAi.MarkerScanColumns`, `MarkerScanOffset`, `ParkedKind`, `StoppedKinds`, `FlyerKind`, `MarkerKind`. Test `Marker_tables_match_the_exe` checks them against SKIPIT.EXE.
- **Unity:**
  - `TrafficSystem.ScanMarker` spawns parked and stopped cars (34/35), which stand still and use their B1 weapons;
  - `PedestrianSystem.SpawnMarkerPed` spawns marker 42/45 thugs and 43 standing figures;
  - a new setting, "Map-marker actors (Original)".
- **Verified:** `AiProfileTest.MarkerSoakBatch` PASS. Over 2 minutes per district on a scripted lane route:
  - a few marker cars and up to 22 marker pedestrians (WCITY);
  - no marker car moved;
  - no marker cell was used twice;
  - nothing was live 6+ cells away, and nothing was live in Calm.

  The OriginalSoak, Weapons, Hostile and Hazard tests still PASS.
- **Unverified:** how often marker actors appear in real play. The scripted route rarely puts a marker cell exactly in the scanned row. Not checked by eye.
- **Not ported yet:** markers 31–33, 36–41, 44, 48, 50–55 (see TRAFFIC.md).

## Roadmap B1: Original enemy weapons — DONE (2026-11-26, branch ClC/step11-decomp-b79025)
- **Formats:** `EnemyTables.Weapons` (front gun and rear weapon per variant) and `Damage` (per-district damage words); `OriginalAi.AttackFor`, `Decide` (the fire zones), and the weapon constants. Tests: `Enemy_weapons_and_damage_match_the_decoded_values`, `Attack_modes_and_fire_zones`.
- **Unity:** Original cars roll their weapons at spawn, use the decoded attack modes, and fire bullets, rockets, missiles, homing missiles, spin shots and mines (`TrafficSystem.OriginalAttack`, `HazardSystem` `EnemyShots.cs`). New setting "Enemy weapons (Original)"; the step 15 hostile share is now "Extra hostile drivers" with an Off option.
- **Verified:** xUnit tests; `AiProfileTest.WeaponsSoakBatch` PASS in all 5 districts (2 min each: 3–14 shots, 1–10 cab hits per district, damage always the district word; Calm and weapons-off fire nothing). HazardTest, HostileTest and AiProfileTest still PASS. HostileTest now checks "cars were live at some point" instead of "live at the end" (the Original window can be empty for a moment).
- **Unverified:** how it feels in play; the volley/bomb-trail patterns, homing turn rate, hit radius and bounce are our design (TRAFFIC.md lists them).

## Step 11: reverse engineering (decompilation) — PARTLY DONE (2026-11-26, branch ClC/step11-decomp-b79025)
**Done** (details and addresses in `docs/DECOMP_LOG.md`, porting summaries in `docs/TRAFFIC.md`)
- Ghidra 12.1.4 + LX loader project with Seabrook's names. About 110 more functions named over the Ghidra MCP; none of the project files are committed.
- **Actor system:** 50 slots with per-frame handler pointers (record at `DS:FC20`), the 5-phase scanner, retirement at 6 cells, the slot ranges.
- **Traffic AI:**
  - ambient spawn (10 cars, 5 road cells out);
  - the lane rule (80 units right of the centre line);
  - junction rules;
  - per-kind speeds from ENEMY.ENC.
- **Pedestrian AI:**
  - spawn mix (standing / walker / armed);
  - sidewalk lines;
  - per-district PED series;
  - waiting fares (markers 60–63).
- **Map markers:** all 31 marker callbacks mapped to what they spawn.
- **Data files:** TRIGDAT = the per-block spawn class. ENEMY.ENC layout (vehicle kinds, stats, weapons, damage). District index order.
- **Units:** speed value v = 12·v units/s; timers in 1/12 s (`0x10844`).
- **Vehicle weapons and attack modes:**
  - front and rear weapon per kind;
  - projectile speeds;
  - the 6.7 s cooldown;
  - per-district damage;
  - opportunist / ram-and-mine / rival-cab / tail-and-shoot attitudes;
  - car-car and car-cab contact.
- **Fares:** per-district rate and time factor from GAME.ENC, price = rate × distance ±3 %, time limit, −10 per second when late, destinations = fare-marker cells 8–49 cells away, payout and special-job results.
- **Shops:** BSTOCK.ENC = per-district stock flags for the weapons and repair shops; GAME.ENC price tables and price formulas; item names from the EXE's shop texts.
- **Cab weapons:** inventory and firing per weapon row; GAME.ENC item words = price, damage, max ammo, ammo price; reload table; per-item behaviour.
- **Missions:** special jobs: FARE%d.ENC kind/record digits, MISSIL%d.IMG records (target box, pay, target vehicles), job order and cooldown, the job kinds and their win/lose rules, the job clock.
- **Exit flow:** bay types (exit gate, district links, shops), the exit password check, the passwords from each district's last job, SCITY as the access tunnel, the district order and the ending, the package/bomb drop.
- **Loose ends:**
  - driving keys (fire, weapon select, roof gun, nitro, drop/eject);
  - bays as wall textures, with types 1 repair / 3 weapons / 4 exit;
  - the remaining ENEMY.ENC damage words;
  - the bumper, bomber and photon weapons;
  - attack mode 1 never used;
  - job kinds 6 and 9;
  - markers 39/51/54/55 and types 11–15.
- **Corrections:** BODA sprites are the passenger portrait, not traffic. TRAFFIC.md's marker callback addresses are +0x10000.
- Started step 22 on the same branch: Car AI / Pedestrian AI settings with Calm and **Original** built from the decode (`Formats/OriginalAi.cs`, `Runtime/Traffic/AiProfiles.cs`); step 15's aggression setting migrates to Car AI.

**Verified**
- Everything above is read from the code and the real data files. Confidence per item is in DECOMP_LOG.
- Formats tests 609 pass (incl. OriginalAiTests against ENEMY.ENC).
- `AiProfileTest.OriginalSoakBatch` 3 min × 5 districts PASS: ≤ 10 cars / 10 peds, none at 6+ cells, no off-road, live switch.
- `HostileTest` (1 min, Calm and Original) and `HazardTest` PASS.

**Not verified / Unknown**
- Nothing confirmed at run time or by eye: which side cars drive on, pop-in, crossroads stops, how many pedestrians the original shows in PCITY/JCITY/WCITY.
- The original's frame rate (`TrafficTuning.originalFrameRate` guesses 20). Follow-up 11 settles which rules use it: AI acceleration, the crossroads cooldown, the scanner cadence and per-frame chances count raw frames; movement, timers and the cab's driving scale with the measured fps.
- Some vehicle sub-states, who sets attack mode 1, the volley/bomb pattern tables, types 11–15, markers 39/51/54/55.
- Calm was not re-compared number-for-number after the step 22 changes (it is unchanged by construction).
- How to close each unknown: DECOMP_LOG "How to close the unknowns".
## Step 23: clean HUD and route guidance — DONE (2026-11-27)
**Done** (defaults keep the old behaviour: guidance Off, Original HUD unchanged)
- **Clean HUD** (`Runtime/Player/CleanHud.cs`, UI Toolkit, our design), owned by `PlayerUI`. Shown in cab mode whenever the dash is not (Clean HUD, chase view, or no CAB.IMG), hidden under the menus, map and passenger screen. Four corners, top centre left free for the step 19 rear inset:
  - top left: integrity bar and % (green/yellow/red as the dash) and a LOW INTEGRITY warning below 25 % (blinks at 2 Hz with Dash flashes on, steady with it off);
  - top right: round radar (cars red, peds yellow, fare destination white and pinned to the rim; `Radar.Dot.n` added, the dash radar is unchanged), compass (`E 090°`) and clock (play time, as the dash);
  - bottom left: money and speed (km/h); bottom right: fare state (FOR HIRE / PASSENGER · DROP OFF, km, price, time left with the fare timer) and weapon + ammo (Weapons on). Bottom corners sit above the key-hint line.
- **Settings ▸ HUD** (new tab): Route guidance Off/Arrow/Lines/Both, Clean HUD scale (0.5–2) and opacity (0.2–1), and an on/off per element (`GameSettings.hudShow`).
- **Route guidance** (`Runtime/Player/Guidance.cs`, added by `PlayerRig.Awake`): `Guidance.SetTarget(Vector3)` / `Guidance.Clear()`. `FareSystem` sets the drop-off on boarding and clears it on arrival (and when Fares is switched off mid-ride). The route is A* on the lane graph inside the start's strongly connected island (`TrafficSystem.Route`, new `TrafficSystem.Route.cs`): cost = lane length, U-turns +20 m, and +5000 m for an edge whose ribbon would run into a collider (`TrafficSystem.Blocked`, checked lazily and cached), so such edges are used only when there is no other way. The start is the nearest lane edge running within 75° of the cab's heading. It re-plans (at most twice a second) when the cab is over 10 m from the route or 4 m off it vertically.
  - **Arrow:** a 3D chevron arrow, 3 m ahead at the top of the view (Clean: viewport (0.5, 0.76), under the rear inset; Original HUD: dash pixel (160, 88), in the windscreen), leaning 65° toward the camera so it reads from behind. It points along the route from the cab's spot to 12 m further on, not at the target.
  - **Lines:** a glowing cyan ribbon (1.6 m wide, three strands, fading in over 4 m and out over the last 40 m) for the next 150 m, 0.12 m above the road. Heights: `TrafficSystem.SurfaceY`, the first upward district floor face (mesh colliders, the faces SupportZ reads) from 2.5 m above the lane point to 3.5 m below, else the nearest floor. It steps past each hit because a ray reports only one hit per collider. Lane heights alone were up to 6 m off on ramps and the WCITY docks (lane nodes blend linearly between GroundZ heights that can sit on different levels).
  - Both reuse the `Quarantine/DebugLines` shader, which now has blend/ZTest/cull properties (the defaults are the old fixed state, so the lane-graph overlay and splats are unchanged).
  - **Map screen:** the whole route as a 1-px line (palette entry nearest cyan, our pick), kept off the cab and destination icons.
- New batches: `GuidanceTest.RunBatch` (edit mode; `-districts A,B` limits it and skips the renders) and `CleanHudTest.RunBatch` (play mode; it exits by itself, so don't pass `-quit`). The HUD panel renders into its own texture through a cloned PanelSettings, then gets composited over the camera image.

**Verified** (6000.6.10f1)
- `CleanHudTest.RunBatch` PASS, 26 shots: all elements on and all off at 1280×720, 1920×1080 and 3440×1440 in Original and Enhanced; each element off alone; low integrity at 1920×1080 and 3440×1440; scale 1.5 + opacity 0.7 at 1280×720; guidance Both; chase view with the Original HUD. Each shot was riding a fare, with the uzi, the fare timer and the rear inset on. Layout checked in panel units for every shot: no corner off screen, no corner overlapping another or the rear inset (inset 608–992 × 27–135 at 16:9, 817–1333 at 21:9), and the panel drew every time. Looked at: all-on 1920×1080, low integrity 3440×1440, scale 1.5 1280×720.
- `GuidanceTest.RunBatch`, 10 random reachable targets per district (SCITY skipped: it has no lanes). In all 50 routes: every route found, 0 edge-chain breaks, 0 points off road, 0 ends more than 2 m from the target. Arrow vs the route's next 12 m: worst 0.03°, and it differed from the straight line to the target by more than 30° in 495–1000 cab spots per district. Re-planned from a lane spot off the route in 49/49 tries (1 skipped: no such spot). A* average 17–92 ms per plan.
  - KCITY, PCITY, JCITY, CITY PASS: 0 ribbon vertices under the floor or more than 0.5 m above it, and 0 through a wall. In CITY, 11 vertices sit on lane edges that pass a wall with no way around (lane-graph defects the router avoids where it can), 1 crosses a placement box (pole or sign; those don't count as walls).
  - **WCITY FAIL**: of 69,249 ribbon vertices, 3 (one route point at x = 2928.00, exactly on a cell edge) read 4.1 m above the test's floor. The test's ray sees only the underside of a slab at -5.25 there, while `SurfaceY`'s ray (started higher) reports an upward face at the same height. Unexplained, probably ray ambiguity on a polygon edge. 0 through a wall, 18 through placement boxes.
- Looked at: Arrow / Lines / Both in the Clean and Original HUD and both Visual Modes, mid-route with the rear inset (the arrow sits under it, the ribbon curves into the next turn), and the map with the route at 1× and 2×.
- `DriveTest.CockpitRenderBatch`: `cockpit_spawn_original_1920x1080.png` **byte-identical** to `baseline_6000.6`. `FareTest.RunBatch`, `MapTest.MapBatch`, `MapTest.RadarBatch` and `DriveTest.SettingsBatch` PASS.

**Not verified / known limits**
- Nothing tried by hand in play mode: the HUD while driving, the settings tab, the arrow and ribbon while moving and re-planning, how the guidance looks at night in Enhanced mode, and the HUD with the F3 debug overlay (both use the top left).
- At the spawn (an open street cell) the route starts at the nearest aligned lane, which can be off to the side.
- The arrow looks only 12 m ahead, so it turns late on fast approaches. Tuning (`Guidance.ArrowLookAhead`) is our design.
- The lane graph itself crosses walls in a few CITY and WCITY spots and has wrong heights on some ramps and decks (pre-existing; cars use it too). Guidance avoids those edges where it can, but it does not fix the graph.
- A* with first-use wall checks can take ~100 ms for a cross-district route (KCITY). That's a one-off hitch on pickup and on going off the route.

- **Fix (2026-11-27): WCITY ribbon points.** Where a route point's lane height sat between two levels (WCITY x = 2928: a −5.25 deck edge over the −9.25 street), the ribbon took the deck. The ribbon now follows one level from the cab's floor: each point takes the floor nearest the previous point (`TrafficSystem.SurfaceY(p, near)`). GuidanceTest now PASSES in all 5 districts: 0 points under the floor, 0 more than 0.5 m above it, 0 through a wall. CleanHudTest and FareTest still PASS.

## Step 19: quality-of-life toggles — DONE (2026-11-27)
**Done** (every default keeps the behaviour before step 19; status of every BACKLOG item: `docs/BACKLOG.md` "Status after step 19")
- **Wall bounce** (Q1): Settings ▸ Gameplay ▸ Wall bounce, Original 25 % (default) / 15 / 8 / Soft 0 %. `HovercabController.bounceOverride`, set by `PlayerRig.ApplyCabSettings` every frame.
- **Handling** (Q2): Arcade (default, the step 07 grip) / Original (hover drift). In Original the nose turns as before, but the travel direction lags it by `slip`, catching up at 45 °/s (15 °/s while braking), never more than 20° behind; thrust is scaled by cos(slip); below 1.25 m/s and on a head-on wall hit the slip resets. From `driving.js` (Seabrook, MIT): the 20° cap (426-432), thrust × alignment (378), the low-speed fold (419-422), the reset on a head-on hit (469). **Our design:** what starts the slide (Seabrook's port carries `skidMode` but never sets it) and both grip rates. Tunable in `HovercabTuning` ▸ Drift. The F3 HUD shows the slip.
- **Rear view** (Q3): Settings ▸ Camera ▸ Rear-view inset (off by default). A second camera (30° FOV, not mirrored) with a dark frame camera behind it: at the top of the windscreen in the Original HUD (dash pixels 124-196 × 54-78, under the cables, clear of every readout, the radar and the uzi) and top centre in the Clean HUD. The dash quad moved to the built-in UI layer so the inset leaves it out. **B** (pad right-stick click) held looks back (the dash and inset hide meanwhile). Cockpit view only.
- **Chase camera**: Settings ▸ Camera ▸ Camera view Cockpit (default) / Chase, **V** (pad d-pad up) switches. 9 m behind, 2.5 m up, yaw easing in (our design). The cab is `CAB1SPR` in yellow as a `DirectionalBillboard` (`TrafficSystem.MakePlayerCab`), or the `CAB1SPR` 3D prefab slot in `TrafficTuning` when one is set.
- **Fare subtitles** (accessibility): Settings ▸ Gameplay ▸ Fare subtitles Off (default) / Small / Medium / Large: the passenger's line again in large white text on a dark band along the bottom of the passenger screen.
- Already delivered, not redone: Cab durability incl. Invulnerable (G1, steps 13/14), Screen shake and Dash flashes (step 13), Unlimited ammo (G6, step 18). Battery and nitro: n/a until Phase C.
- Hint line: `B look back · V cockpit/chase`. New input actions `LookBack`, `ToggleView`.
- New batches: `DriveTest.SlalomBatch`, `DriveTest.QolRenderBatch`; `SettingsBatch`, `CrashTest` and `PlayModeBatch` extended.

**Verified** (KCITY, 6000.6.10f1)
- `DriveTest.SettingsBatch` PASS: all 5 new fields round-trip; defaults are bounce 0.25 / Arcade / inset off / Cockpit / subtitles Off.
- `DriveTest.RunBatch` PASS and its log is **identical** to a run of the pre-step-19 code (KCITY / CITY / WCITY end positions, wall contacts, speeds), so Arcade = today's handling.
- `DriveTest.SlalomBatch` PASS (3 s run-up to 32.40 m/s, then 6 s steering the nose ±20° on a 1.5 s period, same input rule both times, 0 wall contacts):
  - Arcade: 316.6 m, travel turned 331°, mean radius 54.76 m, lateral -3.07..7.45 m, slip 0.
  - Original: 315.7 m, travel turned 263°, mean radius 68.83 m, lateral 0.00..7.35 m, max slip 20.0°.
  - Original's path is 1.26× wider (radius); the end points are 5.90 m apart.
- `CrashTest.RunBatch` PASS with the step 13 numbers unchanged (wall 1.12 / 20.71 / 84.87 %, car 1.18 / 20.71 / 84.87 %). New bounce check at 29.50 m/s impact: rebound -7.38 / -4.43 / -2.36 / 0.00 m/s for 25 / 15 / 8 / 0 %, each exactly impact × bounce.
- `DriveTest.CockpitRenderBatch`: `cockpit_spawn_original_1920x1080.png` **byte-identical** to `baseline_6000.6` (default settings).
- `DriveTest.QolRenderBatch` PASS. Looked at: the inset in the Original HUD (inside the windscreen, below the cables, no readout or radar covered, a parked cab 15 m behind visible in it), in the Clean HUD (top centre), look back (the parked cab, no dash), chase at the spawn and mid-drive (cab sprite seen from behind, sitting on the road).
- `DriveTest.PlayModeBatch` PASS (now also runs Chase, then Cockpit with the inset and Original handling: cab sprite shown, inset camera on, 0 errors).

**Not verified / known limits**
- Nothing tried by hand in play mode: drift feel, the B / V keys and pad buttons, the chase camera's easing, the inset in a real window (two URP cameras), the subtitles (IMGUI, not in batch renders).
- The original's drift trigger and grip are unknown (not in Seabrook or the decomp log); "Original" handling is a guess at its feel.
- The inset is a rear camera, not a mirror (flipping the image needs culling changes in District.shader). In Enhanced mode it has no post-processing of its own; with a CRT/VGA filter it is unchecked.
- Chase view: the cab sprite only appears once traffic has built its banks (no game data → no sprite). Fly mode still shows no cab (unchanged).
- The Arcade slalom numbers above are new (no pre-19 slalom existed); Arcade's identity with the old code rests on the identical `RunBatch` log.

## Step 18 (optional): weapons sandbox — DONE (2026-11-27)
**Done**
- **Weapons** (`Runtime/Player/WeaponSystem.cs`, added to the Player by `PlayerRig.Awake`): Hood gun, Uzi, Missile, Plasma, Flamethrower, Mine. Off by default (Settings ▸ Gameplay ▸ Weapons; Ammo Limited / Unlimited). Ctrl / left mouse / pad X fires, Alt / pad B cycles (new `Fire` and `NextWeapon` actions); the hint line shows the weapon and its ammo. Stats, sprites and what is decomp vs. our design: `docs/TRAFFIC.md` "Weapons (step 18)".
- **Sprite and sound identification** by eye, written to `docs/FORMATS.md` "Weapon sprites and sounds": UZISPR (hand + uzi, flash offsets verified in the bytes), UZISPR2 (planar arm over a dash that is not CAB.IMG), MISSILE2 = EMISSILE (16 views), PLASMA1/4, FIRE, MINE2/3/4, MFLASH, GUN1.NEW, CWICON1–4 (planar shop icons naming ~20 weapons). Open question 10 records what is not identified (no cab-mounted hood-gun sprite; CITYGUN is a pole turret).
- **Targets:** cars (30 hp, explode, the pool refills them), blimps (40 hp, back after 60 s), wall guns (10 hp, back when their cell re-enters the window), pedestrians (step 14 deaths), walls (shots stop).
- **Cockpit:** the Uzi's hand in the windscreen with its muzzle flash (dash texture; nothing drawn when Weapons is off or another weapon is selected).
- **Hostile cars fire back** in Original aggression even with Weapons off (decomp's opportunist zones and 6.7 s rest; bullets and missiles with ENEMY.ENC damage; our volley/missile loadout). Calm fires nothing.
- New batch `WeaponTest.RunBatch`. `DriveTest.Render` is now internal (reused for the stills).

**Verified** (KCITY, edit-mode batches, 6000.6.10f1)
- `WeaponTest.RunBatch -minutes 5` PASS:
  - every weapon at a car (destroyed each time, explosion shown: hood gun / uzi 30 hits, missile 3, plasma 2, flamethrower 3, mine 1), a pedestrian (6/6 killed) and a wall (5/5 hit at 10–32 m; the mine is dropped, n/a); 6 cars destroyed, back to 150/150 live within 30 s;
  - a wall gun destroyed (hood gun) and stays down in the window; a blimp destroyed (missiles) and back after 60 s (2/2);
  - Weapons Off: 5 s of Fire fired nothing; Limited: 10 mines then dry;
  - return fire, 2 min scripted drive, every car hostile: Original 20 shots, 10 hits, 17.5 % damage from shots (player fired 0 with Weapons off); Calm 0 shots;
  - 5 min soak (every weapon cycling, every car hostile): 809 player shots, 5 hostile shots, pools 23 shots / 5→7 effects, peak 24 live, all drained at the end; weapons tick avg 0.12 ms (max 1.41 ms), traffic + peds + hazards avg 0.97 ms (max 2.22 ms) per tick, against the 16.7 ms frame of step 10's budget.
- Re-runs: `HostileTest.SoakBatch -minutes 3 -aggression Both` PASS (5 districts × 2), `PedHitTest` PASS, `CrashTest` PASS. `DriveTest.CockpitRenderBatch`: `cockpit_spawn_original_1920x1080.png` **byte-identical** to `baseline_6000.6` (Weapons off).
- Looked at (scratchpad, not committed): cockpit with the uzi and with its flash, a missile in flight toward a cab ahead, the explosion on it, a flamethrower flame, a plasma burst.

**Not verified / known limits**
- Nothing tried in Play mode: the keys, holding fire, feel of each weapon, the sounds, the hint line.
- All weapon↔sprite and weapon↔sound pairings are by eye or our pick; damage/ammo/reloads quoted from the decomp are unverified, and the car hp, speeds, blast radii and the plasma are our design.
- Hostile fire was exercised in KCITY only (HostileTest has no WeaponSystem in edit mode). It is fairly rare (decomp's narrow zones: ~10 shots/min with every car hostile, fewer at the default 30 %).
- The per-car ENEMY.ENC weapons and hit points (decomp branch B1) are not mapped onto our traffic types; every hostile car has the same loadout.
- Shots fly level; only missiles and plasma lift toward a blimp within 10°/120 m. The cab can't be hurt by its own weapons.

## Step 17: free roam fares — DONE (2026-11-27)
**Done**
- **Fares** (`Runtime/Player/FareSystem.cs`, added to the Player by `PlayerRig.Awake`): stop by a waving pedestrian and they get in; a destination 8–49 cells away on a lane of the same connected road island (`TrafficSystem.PickDestination`, fixes BACKLOG B2); stop there to be paid. No story, no unlocks, nothing fails. Details in `docs/TRAFFIC.md` "Fares".
- **Passenger screen:** the map screen with the layered BODA figure (7 layers at one top-left, Verified from the asm) and the passenger's FARE.ENC line in FONT.SPR inside the panel's big box; a thanks line on arrival.
- **Story fares skipped:** FARE0–4 blocks all start with a hex job code, FARE.ENC blocks never do (Verified, `docs/FORMATS.md` ENC). Only FARE.ENC is used.
- **Pay:** the original's rate × cells ± 3 % with GAME.ENC rates (values Verified in the bytes, formula from decomp, unverified). **Fare timer** setting (default Off): the original's limit, 20 % tip when on time (our design).
- **Dash** (only while riding): WAYP2 "DROP OFF", the distance `dd.dd` km and the lit direction arrow in the bottom-right panel (positions Verified against CAB.IMG and image0001-raw); the clock shows time left with the timer on. **Radar:** destination as a white dot (edge-pinned). **Map:** destination cross and DIST/FARE/TIME filled.
- Hailers only spawn waving when Fares is On. F3 HUD line: fares done, earned, current ride.
- Formats: `Fares.cs` (`FareText`, `FareRules`, `BodaFigure`, `MaskFont`), `MapView` destination/fare box/`DrawPassenger`.

**Verified**
- xUnit: 615 pass (6 new `FareTests`: 80 ambient / 84 job blocks, the index check against an independent XOR decode, every ambient line wraps into ≤ 4 lines of the box, GAME.ENC constants, BODA composition, passenger-screen pixels only in the figure and the box).
- `FareTest.RunBatch` PASS in CITY, KCITY (also with the timer), PCITY, JCITY, WCITY: boarded, dialogue = its decoded FARE.ENC line (by index), screen renders (figure in view, text only in the box), destination on a road lane reachable both ways, money rises by exactly the price (price + tip with the timer), thanks line matches; dash panel changes only its corner and goes back to identical; hailers: 29 with fares on, 0 with fares off (hailShare 1).
- Looked at 6 passenger screens (KCITY, WCITY, CITY arrival, PCITY, JCITY, KCITY timer): layers line up, text fits in the box, the DIST/FARE/TIME box reads right. Dash panel looked at.
- Cockpit 1920×1080 render byte-identical to `baseline_6000.6` (no fare). `MapTest.MapBatch`, `MapTest.RadarBatch` PASS. Ped soak (10 min × 6 districts) PASS: 0 off-floor, 0 in-wall, 0 car–ped overlaps.

**Not verified / known limits**
- Nothing tried in Play mode: stopping by a hailer in real driving, the screen's key handling, the arrow's direction while driving, the timer feel.
- Where the original draws the dialogue and the exact figure position are unknown (we put the text in the panel's big box); the line roles are read from the text, not decoded. The pay and limit formulas are from the unmerged decomp.
- The destination is a lane point, not the original's marker 60–63 cell. Hailers are our step 09 peds, not marker actors.

## Step 16: map screen and dash radar — DONE (2026-11-26)
- **Map screen** (Tab / M, or pause ▸ Map): KEMOMAP1–4.ZZZ assembled at runtime with the original bottom panel (money, current location + nearest block, dist/fare/time, legend). Cab icon, current district's weapon/repair bays, pan and 1×/2×/4× zoom. Details in `docs/MAP.md`.
- **District → map transform: Verified.** Read from the EXE table (`map px = engine/256 + offset`, 2 px per cell) and confirmed by fitting COLLDAT road cells to the map's road pixels: one clear peak per district, residual ≤ 2 px. SCITY is not on the map. See `docs/FORMATS.md`.
- **Dash radar:** cars (red) and peds (yellow, our addition) within `radarRange`, rotated to the heading. An empty radar leaves the dash byte-identical.
- **Verified by main:** 609 xUnit pass; `MapTest.MapBatch` PASS (right district in all 6, markers on road pixels); `MapTest.RadarBatch` PASS (dot count = independent count at 50/150/500 m); cockpit 1920×1080 render byte-identical to the baseline. Map render looked at: matches `image0007.png` layout.
- **Unverified:** the map in real play (open/close keys, pan, zoom); cab icon octant vs the original; which bay type gets which colour. Only KCITY's Spawn is on a COLLDAT road cell (the others are open street cells 2–3 cells from a road, which is what the data says), so the batch checks the nearest road cell.
- The 1600×1200 and mid-drive cockpit baselines predate step 13's readouts (PSNR ~29): stale baselines, not a regression.

## Step 21: music jukebox — DONE (2026-11-26)
**Done**
- `MusicLibrary` (plain C# in `MusicPlayer.cs`): one library of CD tracks (`cd:02`…) then custom-folder files (`file:<full path>`), built from the two toggles. Order: queue first, then Repeat one / In order / Shuffle. Shuffle is a Fisher-Yates cycle over the playable tracks; a new cycle never starts with the track that just played. Exclusions (`musicExcluded`) are skipped everywhere. Previous (X) walks a play history.
- `MusicPlayer`: rebuilds the library live when a toggle, the CD path or the folder changes, keeping the queue and the current track (by key). C = next, X = previous. If everything is excluded it stays silent and looks again every second.
- `MusicPage` (pause menu ▸ Music): now playing, status, queue (Remove per entry, Clear queue), and every track with source, title, length, and Exclude/Include, Play now, Queue. It refreshes while shown.

**Verified**
- `MusicTest.RunBatch` (edit mode, no game data) PASS. It uses 4 generated WAV tones and a fake cue/bin with a data track plus 3 audio tracks. Checked: the combined library and its order; in order skips excluded tracks; shuffle (50 seeds × 20 cycles) plays each track once per cycle, never plays an excluded track, never repeats a track back to back, and really shuffles; the queue plays first and in order; repeat one and previous work; live toggles give CD 3 / both 7 / files 4 / off 0, and the queue survives; the settings round trip and the legacy `musicSource` Off/CD/Folder migration work, with the user's prefs untouched.
- Real CD (`C:\Games\Quarantine_work\cdimage\quarantine.cue`): 11 tracks, 42.2 min, and PCM read from track 02 is non-silent (peak 8804).

**Not verified / known limits**
- Nothing tried in Play mode: nobody has heard it play or used the page. The library is built and the real BIN is read, but CD streaming through an AudioClip, and file loading, were not run in this step.
- Own files show length `?:??` until they have played once (reading the length needs a decode).
- Main added a "Music track list" button to the in-game Settings page (59e418d).
- **Follow-up (user request, 2026-11-27): several custom folders.** `musicFolders` is a list of folders, each with an on/off toggle and Remove, plus "Add folder…" (the Windows picker from the Boot screen, one folder per pick) or a typed path. It is shown in Settings ▸ Audio and on the Music page. Each folder is scanned with its subfolders, so you can pick single albums or a whole collection. Overlapping folders are listed once. File keys are now full paths (two albums can both have "01 Intro.mp3"). The old single `musicFolder` moves into the list on load. MusicTest PASS with new checks: two albums 5, parent with subfolders 5, overlap 5; toggle/remove rebuild live 5/4/1; folder migration. The picker itself was not clicked in a test.

## Step 15: hostile traffic and hazards — DONE (2026-11-26)
**Done**
- **Traffic aggression** (BACKLOG Q4): Calm (default, exactly the step 08 AI, verified by identical soak numbers) / Original. In Original a share of drivers (default 30%, setting 10/30/50/100%) is hostile, our design: within 120 m they speed up behind you and slide into your line (rear-ends), lunge sideways alongside (side rams), cut in ahead and slow down, and drop mines while you follow (every 4–12 s). They stay on their road cell (max 3.5 m off the lane, clipped at walls), back off 1.5–4 s after a hit, and damage goes through the step 13 path.
- **Mines** from MAP markers 1–3 (DS:5D64, lane table DS:614C), spawned and retired in the original's ±5-cell window, pooled. Sprite `MINE1.SPR` (the flat disc; the other mine banks were checked by eye and don't match Seabrook's renderer). Damage from `ENEMY.ENC` word 198 + 10·district ÷ 400 (CITY 10 %, KCITY 7.5 %, PCITY 10 %, JCITY 12.5 %, WCITY 15 %, SCITY 2 %; the 400 is unverified). Dropped mines (`TrafficSystem.MineDropped` → `HazardSystem.DropMine`) use the same object, max 20.
- **Wall guns** from the per-district block lists at DS:60E8 (CITY/JCITY/WCITY 29–32, KCITY 102–105, PCITY 20–23, SCITY none), turret `TARGSPR2.SPR` (9 views), tracers `ETRACERS.SPR`. Our design: within 80 m, turn 120°/s, fire every 0.6 s with line of sight, 35 % hit for 1 % integrity. Which turret bank the original uses is FORMATS open question 9 (Seabrook draws `CITYGUN.SPR`).
- **Settings → Gameplay:** Traffic aggression, Hostile drivers %, Hazards (Auto = Mines + guns in Original, Off in Calm / Off / Mines only / Mines + guns), all live.
- Formats: `HazardTables` (markers, gun lists, lane table, mine damage) with tests. `CabDamage.ApplyDamage` for non-impact damage.

**Verified**
- `HostileTest.SoakBatch` 10 min × 5 districts (workers) and 3 min JCITY/WCITY Both (main): 0 off-road, 0 wall crossings, 0 overlaps, integrity in range, wrecks respawn; Calm matches the pre-change soak exactly. Original: 1.3–7.6 rear-ends/min, up to 1 ram/min, 0.5–1.6 mines/min.
- `HazardTest.RunBatch`, all 6 districts (re-run by main): every marker mine and gun cell found in a full sweep (KCITY 318 mines, 111 guns; marker counts 211/65/42 match the MAP), the ±5 window holds every tick, guns never fire beyond 80 m, settings switch live, pools don't grow. Formats tests 605 pass.
- Crash test and ped soak PASS; spawn render PSNR inf. Stills checked: mine discs on the road, turret at a gun block, explosion.

**Not verified / known limits**
- Nothing tried in Play mode (how Original feels, the guns' pressure: JCITY has 204 gun cells; `hitChance`, `gunDamage`, `gunRange` are tunable).
- The soak's cab is teleported along lanes, so hostile pushes against real cab physics aren't exercised.
- HazardSystem rebuilds the district mesh in `Start` (a few hundred ms per district load, even with hazards Off). No 20-actor cap like the original's scanner.

## Step 14: pedestrian hits — DONE (2026-11-26)
**Done**
- **Hits** (`Runtime/Traffic/PedHits.cs`, no colliders): each ped tick tests live peds against the cab body as a capsule swept since the last tick. Under 8 m/s (~29 km/h, raised from 3 after the user playtest): shoved 0.6 m along the walkway with the startled frame 23 for 0.6 s, then flees the cab (the cower frame read as a corpse, and re-shoves kept it down while the cab touched it). 8–20 m/s: death frames 18–21 at 8 fps, then frame 21 stays as the corpse. Over 20 m/s: gibs 77–82 or the `PEDH4` body explosion (50/50), leaving only the splat. Cab moves over 120 m/s count as teleports (no hits, no flee).
- **Splat** (our design): a flat blob in two dark reds from the district palette, 5 cm above the floor. Corpses and splats are pooled (cap 30, oldest reused) and shrink away after the fade time.
- Positional `AARGH1–3.VOC` per death; every ped within 20 m flees. Walker B uses walker A's action frames in its own colours.
- **Settings → Gameplay:** Pedestrian hits (On/Off), Gore (Full / Reduced = corpse frame only, no gibs or splat), Corpses fade after (15/30/60/120 s). F3 HUD line: killed / shoved / corpses n/30.
- Also: Cab durability setting (Fragile ½× … Tank 10×, Invulnerable; BACKLOG G1), and QuarantineAudio no longer throws every frame without game data.

**Verified**
- `PedHitTest.RunBatch` (KCITY, 10 peds per pass): 2 and 5 m/s shove, 15 m/s fall frames 18–21, 40 m/s explosion/gibs, Gore Reduced corpse only, Hits Off passes through; corpses 0.00 m from the floor; the same frame from 16 camera angles; pool cap 30 holds (35 kills); 5-minute soak (78 kills) leaves GameObject/Material/Texture/Mesh counts unchanged; 0 corpses after 60 s. PASS (re-run by main).
- Crash test, ped soak and traffic soak (3 min) PASS; spawn PSNR inf. Stills checked by eye (death mid-frame, corpse + splat, gibs, explosion).

**Not verified / known limits**
- Nothing tried in Play mode: the scream position, the settings rows, the HUD line.
- The splat is a flat brown-red polygon and isn't fogged; corpses shrink instead of fading (a real fade needs a Vehicle.shader change).
- Cars drive through corpses; a cab pinned against a wall with the throttle held counts as moving fast.

## Step 13: collisions, damage, dash readouts — DONE (2026-11-26)
**Done**
- **Cab ↔ car impacts** (`TrafficSystem.OnCabImpact`, one path for both directions): half the closing speed goes into the car; the sideways part knocks it off its lane, friction stops it, and it returns to the lane at 1.5 m/s. Knocks are ray-clamped against walls (half a car width clear) and horizontal only. A car rear-ending the cab (`RearEndCheck`, for step 15) reports through the same `HovercabController.Impact` event and shoves the cab.
- **Damage (our design, `CabDamage`):** closing speed = speed × cos(angle to the contact normal); loss = 100·((closing−5)/70)^1.5 × damage multiplier, with a 5 m/s scrape deadzone. At 0 % the cab stops, an `EXPLO.SPR` billboard plays with `EXPLO1/2.VOC`, and after 2 s it respawns at the district Spawn with 100 %.
- **Feedback:** `IMPACT.VOC` scaled by hit strength (now also for car hits, `QuarantineAudio`), Perlin camera shake up to 0.4 m / 6°.
- **Settings → Gameplay:** Damage (Invulnerable / 0.5× / 1× / 2×), Screen shake, Dash flashes.
- **Dash readouts** from `CABFONT.SPR`, which is **planar** (the linear exports in `extracted/SPR/CABFONT_*` are scrambled; Formats `KnownLayout()` should list it). Glyphs are stamped into the 320×200 dash texture, so they stay crisp in every HUD mode and filter. Integrity (big green/yellow/red digits, blinks at 2 Hz below 25 % when flashes are on), money ($, 0 in Free Roam), clock (play time HH:MM, our design), compass heading (32 frames, verified "E" at spawn), speed on the beige 3-digit counter (km/h, our design). Frame map and positions are in `CockpitOverlay.cs`.

**Verified**
- `CrashTest.RunBatch` (KCITY): loss 1.12 / 20.71 / 84.87 % at 10 / 30 / 68 m/s into a wall, 1.18 / 20.71 / 84.87 % into a car; monotonic, never below 0, wreck at 2× then respawn at the Spawn with 100 %, 0 % at 0×. No cab or car in a wall or under the floor; knocked cars recover to offset 0. CRASH TEST PASS.
- Traffic soak (10 min, 5 districts) PASS; street-view spawn render PSNR inf vs the baseline.
- Dash digits match the reference shots (`image0001`/`image0008`) pixel for pixel in position and glyph. Cockpit renders are identical to the pre-13 baselines outside the readout rects. **The 1920×1080 cockpit baseline was updated on purpose** (old copy: `cockpit_spawn_original_1920x1080_pre13.png`).

**Not verified / needs a human**
- Nothing tried in Play mode yet: the shake, the impact and explosion sounds, the explosion sprite's look and frame order, the live dash (speed counter, clock, blink).
- What the red "30", the beige counter (reads 250 in every shot), the two "000"s and TRK mean in the original; they're drawn as they appear in the shots. The original's speed is probably the analog needle.
- The 1600×1200 and mid-drive cockpit baselines weren't re-baselined (they differ only inside the readouts).
- A knocked car on a raised road could drift over the edge (knocks only respect walls).

## Step 12: Free Roam foundation — DONE (2026-11-26)
**Done**
- `GameMode { FreeRoam }` in `GameSettings` (room left for Campaign).
- **Title screen** (after the Boot data-folder screen): the original `TITLE.IMG` background, decoded at runtime, with Free Roam / Continue (last district) / Settings / Quit. It's skipped for `-district`, the benchmark, batch mode and the editor's Play KCITY.
- **Pause (Esc):** Resume / Change district / Settings / Quit to title. Time stops (cab, traffic, pedestrians, blimps, lighting updates) and music ducks to 30%.
- **District select:** the six in-game names with map thumbnails built at runtime from the MAP grid and road classification, plus "Back to Spawn".
- **Switching** (`FreeRoam.Go`): the Boot path reloads Boot and builds with `DistrictBuilder`; the editor path loads the imported scene. A single scene load tears everything down.
- **Leaks fixed** (found by the switch test): the cockpit quad mesh (1 per switch), VOC clips never freed, and `MaterialsFx` clones and FX arrays kept forever.
- **Menu labels readable:** the runtime theme drew field labels dark on the dark panels (since step 07). One TSS rule fixes all of them.

**Verified (re-run by main)**
- `FreeRoamTest.SwitchBatch` (run without `-quit`): all 6 districts × 2 rounds, on both the Boot and editor paths.
  - Identical GameObject/light/material/texture/mesh counts between rounds, so no leaks.
  - Slowest switch 4.08 s (KCITY; target < 5 s). 0 errors.
- Original is pixel-identical: spawn and cockpit both PSNR ∞ against `baseline_6000.6`.
- Title, pause, district-select and settings screenshots checked by eye.
- (Agent) the play-mode smoke test on both paths, the menu benchmark, and a standalone build (101 MB) all pass.

**Needs a human**
- The full flow in a real standalone build: Boot → title → Free Roam → district → drive → Esc → change district → Quit to title → Continue. Check the mouse cursor and that music ducks.
- The thumbnails' north/south orientation hasn't been checked against KEMOMAP (marked `shortcut:` in the code).
- **Your Continue district was overwritten to The Underground by the agent's first test run**, before the test learned to restore it. Picking any district once resets it.

## Step 10b: optional enhanced visual mode — DONE (2026-11-25, Unity 6000.6.10f1)
**Done**
- **Visual Mode: Original / Enhanced** in Settings, with a toggle for every effect (Post, Materials, Lighting, Atmosphere) and a Display filter. Live, persisted. Original ignores every Enhanced setting.
- **Post** (`Runtime/Enhanced/PostFx.cs`, Volume built at runtime):
  - Neutral/ACES tonemapping and three grades (Original-ish, Neon noir, Smog).
  - Bloom, SSAO, vignette, grain; motion blur and chromatic aberration off by default.
  - STP upscaling when render scale < 1.
- **Display filters** (`RetroFeature.cs`, both modes, cockpit included):
  - CRT: curvature, scanlines, phosphor mask.
  - VGA: a 320×200 point grid snapped to the district palette through a runtime lookup texture.
- **Lighting and materials** (`LightingRig.cs`, `MaterialsFx.cs`, `EnhancedLighting.hlsl`, all behind `QUARANTINE_ENHANCED`):
  - URP Forward+ main light with 4 shadow cascades out to 400 m, plus additional lights.
  - Day/Dusk/Night presets.
  - Street lights at 24 lamp sprite types (`Settings/Resources/LampFixtures.json`), with the nearest 96 lit.
  - Headlights on the cab and nearby cars.
  - Emissive glow from palette indices (`EmissivePalette.json`), normal maps from luminance, a roughness term.
  - Height fog, and rain (particles plus wet roads).
  - The derived maps are built in memory, so the editor scenes and the Boot runtime build both work without re-importing.
- Explorer ▸ Palette ▸ **Emissive picker** chooses which palette indices glow. Only the index list is committed.
- **Settings ▸ Benchmark ▸ Run benchmark** (user request) runs the step-10 `BenchmarkRunner` with the current settings and shows avg / 1% low / worst on screen and in `benchmark.txt`.
- Before/after pairs are in `docs/screenshots/enhanced/` and `docs/screenshots/enhanced/lighting/` (gitignored, game art).

**Verified**
- **Original is pixel-identical** to the pre-10b baseline on 6000.6.10f1: spawn and cockpit both PSNR ∞, re-measured by main after both lanes landed.
- 0 C# and 0 shader errors in Unity. 603 Formats tests pass.
- Settings round-trip for every field.
- The menu benchmark completes in Enhanced, at 4.9 ms average and 7.6 ms 1% low in a small batch window.

**Frame time at 2560×1440, 4× MSAA, RTX 4060, KCITY spawn (ms)**

| Case | ms |
|---|---:|
| Original | 1.25–1.33 |
| Enhanced: all post off / all night lighting | 2.67 / 3.23 |
| SSAO | +1.2 |
| Rain | +~3 |
| Bloom, grades, vignette, grain, emissive, fog, headlights, street lights | under 0.5 each (noise level) |
| Original + CRT / VGA | 1.72 / 1.82 |

Every case stays well under 16.7 ms.

**User review (2026-11-25):** night darkness is fine. Street lights were far too bright: intensity cut from 16 to 5, and the shader caps 1/d² at ~1.4 m so lamp sprites no longer burn white. The user confirmed in Play mode.

**Needs a human (taste)**
- ACES and Smog strength (Smog turns the sky brown).
- SSAO is subtle.
- CRT strength at 1440p.
- Whether to keep the normal maps and roughness.
- The emissive set (two false positives: yellow road arrows and all-yellow signs).
- Motion blur, which needs Play mode.

**Not verified / skipped**
- The Boot-scene runtime path and Play mode with Enhanced.
- The cab's headlight pool doesn't show in the cockpit batch render (it does in the spawn render).
- No volumetrics or screen-space reflections.
- No emissive on vehicles or pedestrians.
- Rain's particle shader must be added to Always Included Shaders for player builds (marked as a `shortcut:` in the code).
- **On this machine, opening Unity empties `UniversalRenderPipelineGlobalSettings.asset`'s list and re-saves three project-settings files.** Those changes were restored, not committed.

## Step 10: audio, runtime import, build — DONE (2026-11-25)
**Done**
- **Unity moved to 6000.6.10f1** (URP 17.6.0, Input System 1.20.1), because the Hub no longer offers 6000.0.45f1. The only code change needed was replacing the deprecated `FindObjectsSortMode` calls.
- New machine setup: env vars set with `setx`, `fetch_tools.ps1` run, `reference/` re-cloned at the recorded commits, and the Hub's install location moved to `C:\Unity` (its default needs admin). See `docs/SETUP.md`.
- **Runtime import:**
  - `Runtime/DistrictBuilder.cs` holds the importer's mesh, texture and spawn code, building in memory and yielding so a loading bar can draw. `Editor/DistrictImporter.cs` is now a thin wrapper that saves the builder's output as assets.
  - `Scenes/Boot.unity` with `QuarantineBoot`: an IMGUI screen asks for the Quarantine folder (path box, Windows Browse button, validated with `GameData`). The path is saved in PlayerPrefs; builds also read `quarantine_data_path.txt` and the env var.
  - Boot then builds the district and spawns the tracked Player prefab. The Esc menu has a District picker (it reloads Boot) and a Quit button.
  - **No disk cache.** A runtime build takes 1.7–2.0 s for KCITY (0.3–1.4 s per district in the importer), faster than loading a cache would be. The step prompt asked for a `persistentDataPath` cache; skipped on these measurements.
- **Build:**
  - `Editor/BuildTool.cs`: Boot is the only build scene, and `IPreprocessBuildWithReport` fails the build if a build scene depends on anything under `Assets/_Imported`. Product name "Quarantine".
  - `tools/build.ps1`: a batch build into `Builds\Win64`, then a scan that fails on original file types or on the IMG and VOC **data headers** (`IMAGEX` + 320×200, and the VOC magic + header size). Plain `IMAGEX` would match our own Formats DLL.
- **Audio** (`Runtime/Audio/`):
  - `QuarantineAudio`: the cab engine loops `ENG7.VOC`, with pitch = SKIPIT 0x4ACA6's 16.16 step (`0x8BA2 + min(350,|v|)·0x745D/350` at 11 kHz, via Seabrook's `driving-audio.js`), where v is in velocity units at 8 per m/s (HovercabTuning).
  - The 6 nearest AI cars get quiet 3D engine loops. `IMPACT.VOC` plays on wall hits, `HORN.VOC` from cars the cab is blocking, and `AARGH1–3.VOC` when pedestrians scatter.
- **Music** (`MusicPlayer`):
  - CD tracks stream **straight from the user's cue/bin**, so nothing is ripped or shipped. Playback starts at track 02 and continues in order, like a new game (Seabrook: SKIPIT 0x1044E/0x10453). C skips to the next track, as in the original.
  - It can instead play a folder of the user's own .ogg/.wav/.mp3 files (BACKLOG Q8).
  - Formats `CueSheet.cs` parses the cue sheet: one BIN per track, or a whole-disc BIN split at the INDEX entries.
- Settings: an Audio section (volumes, music source, CD path, music folder). The F3 HUD shows audio and music status.
- `README.md` (what this is, running it, controls, settings, building, credits, no game assets). `THIRD_PARTY_NOTICES.md` notes the engine-pitch port.
- Player benchmark: `Quarantine.exe -benchmark 30 [-district X] [-benchOut f] [-benchNative]`.

**Verified**
- 603 Formats tests pass, including the cue sheet against the real image (11 audio tracks, about 42 min) and a synthetic single-BIN case.
- Re-import in 6.6 gives the same 1,451 files as step 06, with the same per-district face counts as step 04.
- Batch: Boot-scene play test PASS (the Player is up 6.3 s after Play, with 150 cars, peds, engine audio and 11 CD tracks found). The KCITY scene play test, drive test (3 districts), traffic soak (5) and ped soak (6) all PASS on 6.6 (soaks shortened to 1 min).
- **Standalone build** (101 MB): the guard reports no `_Imported` dependencies, and the scan finds no game file types or data headers.
  - With `QUARANTINE_DOS_DIR` hidden, the exe shows the folder screen.
  - With the data available, it builds KCITY in 2.0 s and shows the spawn view with the cockpit, matching the step 04 render.
- **Performance** (this machine: Ryzen 7 5700U laptop, **integrated** Radeon; 500 cars and 1,000 peds across the whole district, VSync off, 30 s camera spin):

| District | 3840×2160 internal: avg | 99th pct | worst | 1920×1080: avg | 99th pct |
|---|---|---|---|---|---|
| KCITY | 17.6 ms (57 fps) | 32.2 ms | 46 ms | 10.7 ms (93 fps) | 25.4 ms |
| JCITY | 16.8 ms (59 fps) | 28.4 ms | 48 ms | | |
| WCITY | 18.2 ms (55 fps) | 30.7 ms | 50 ms | | |
| PCITY (435 cars) | 13.7 ms (73 fps) | 22.8 ms | 33 ms | | |
| CITY | 19.5 ms (51 fps) | 33.2 ms | 46 ms | 11.1 ms (90 fps) | 25.6 ms |

  - The average is GPU-bound at 4K on this iGPU. The 99th percentile (about 25 ms at either resolution) is CPU-side: the traffic and ped simulation at max counts.
  - Step 06 measured the geometry alone at 0.7–1.8 ms per frame on an RTX 4060.
  - Earlier "5–6 s worst frames" were the benchmark's own setup frame (the fullscreen and render-scale switch to 4K on the iGPU), not gameplay. Timing now starts after it.

**Not verified (needs a human)**
- Listening: engine pitch feel, car voices, horns and screams, and CD music playback and track skipping (C), plus the own-music folder. Batch runs only confirm the clips and tracks load.
- Clicking **Browse…** and **Use this folder** on the folder screen (shown, but not clicked by automation), and the District picker reload.
- The Unity 6.6 move: open the editor once and check the Tile Inspector and menus still behave.

**Skipped / open**
- **S10-T06 texture upscaling (optional in the prompt): not built.** Waiting on whether the client wants it (it needs a third-party Real-ESRGAN download).
- No disk cache for runtime builds (not needed at 1–2 s).
- Performance: there was no fix to make at default settings. If max-density lows matter, profile `TrafficSystem.Tick` / `PedestrianSystem.Tick` at 500 cars and 1,000 peds.
- Unity 6.6's editor search indexer throws an internal exception on the first batch launch. The play test ignores it.

## Step 09: pedestrians — DONE (2026-11-24)
**Done**
- PED banks decoded (`docs/TRAFFIC.md`, Pedestrians):
  - Two walkers, each 8 views × 2 walk steps, linear.
  - Wave, idle and cower poses.
  - H/K/L are wardrobe variants. Clothes are recoloured from the teal ramp, like the cars.
- Formats `Sidewalk.cs`: walkways down the middle of the pavement (±160 units; the data has no raised kerbs), with crosswalks at junctions and nodes on open ground. Every node and edge is checked to be on a floor and at least 1 m from walls.
- Unity:
  - Wander and idle at walking speed; crossing only when no car is within 30 m.
  - **Scatter** from a fast cab within 15 m.
  - About 6% of pedestrians wave at the kerb.
  - Cars stop 2.5 m short of pedestrians.
  - Settings: on/off, density, radius, max. The F3 HUD shows pedestrian stats.

**Verified**
- 601 Formats tests: 0 walkway points off the floor or near walls in all 5 road districts.
- 10-minute soak per district (with traffic and a cab driving loops):
  - 0 off-floor, 0 in-wall and 0 car-pedestrian overlaps.
  - 29–52 scatter events per district.
  - 0 Unity compile errors.
- The 16-angle walk grid turns consistently. Street renders show pedestrians on pavements, on the ground, about 1.8 m tall (scale 0.85).

**Needs a human:** how it looks in motion, the density, the pedestrian scale (0.85 vs 1.0), and the recolour choices.

**Gaps**
- No pedestrians in SCITY.
- Pedestrians have no collider against the cab: you drive through them, they only flee.
- No jaywalkers, roof jumpers, combat or deaths. The character poses in frames 34–49 aren't used.

## Step 08: tile classifier, lane graph, traffic — DONE (2026-11-24)
**Done**
- Research in `docs/TRAFFIC.md`:
  - Vehicles are 9-view sprites, mirrored to 16 directions.
  - The `BODA` files are the passenger figure, not traffic.
  - There's no path data; COLLDAT road pieces carry the layout. Corner and T orientations are now decoded (FORMATS.md).
- Formats `Traffic.cs`: `TrafficMap` (road tags and connectivity per cell, plus overrides) and `LaneGraph` (right-hand lanes ±6.25 m, turns, U-turns at dead ends).
- Unity:
  - **Tile Classifier** window. Per-district `TileClassification` assets are committed (user-approved: block-ID tags only).
  - Lane gizmos (F4).
  - `DirectionalBillboard`, and CPU recolouring (cabs yellow, as in the game).
  - "Calm" AI with junction reservations, plus spawning and pooling.
  - Settings: traffic on/off, density, radius, max cars. The F3 HUD shows traffic stats.
  - Blimps.

**Verified**
- 597 Formats tests pass.
- Traffic soak, 10 simulated minutes in each of the 5 road districts (re-run by main): 0 cars off-road, 0 overlaps, stuck respawns within limits.
- The 16-angle billboard grid turns consistently. Traffic renders on the right-hand lanes.

**Needs a human**
- The density default (Calm, 1 car per 8 road cells, cap 150) may feel sparse around the player. A radius setting of about 600 m concentrates cars near you.
- Motion feel and junction queueing; car scale next to the cab; the colour ramps; the 4X4's left-side frames.
- The classifier window has never been used interactively.

**Gaps**
- No traffic in SCITY (it has no COLLDAT page).
- PCITY's small islands get no cars.
- Cars don't follow ramps inside a cell.
- No `SHAD8DK` shadows. No "Original" aggression mode (BACKLOG Q4).
- **Deviation:** tags are Road/Intersection/Corner/Junction/Open/Building. The prompt's Sidewalk/Tunnel/Garage tags would need extra data we don't have.

## Step 07: camera, hovercab, settings — DONE (2026-11-23)
**Done**
- Input System 1.14.0 (Input System only) with one actions asset covering keyboard/mouse and gamepad.
- **Free-fly camera** (F1; F2 switches between cab and fly).
- **Hovercab:** a kinematic controller on the original's fixed 35 Hz tick, with constants ported from Seabrook's `driving.js` (MIT, file:line in the code):
  - Top speed 68 m/s, from the thrust table. Brake 29.5 m/s², reverse cap 12.5 m/s, turn radius about 15 m at full lock.
  - Ride height 1.25 m (20 units). Z is a small hop, as in the original, not a boost.
  - A box sweep stops it tunnelling through walls: 25% bounce on head-on hits, a slide on glancing ones.
  - Tuning lives in `Settings/HovercabTuning.asset` and can be edited live.
- **Cockpit overlay:** built from `CAB.IMG` at runtime. Palette index 0 is the windscreen. It can be pillarboxed or stretched, and H gives a clean no-HUD mode. In Original HUD mode the DOS projection is used (64° × 42.7°).
- **Settings (Esc):** resolution/window, VSync, frame cap, FOV, fog and distance, draw distance, mipmaps (a runtime mip bias), render scale up to 2×, Original/Enhanced lighting, and traffic/pedestrian toggles (stored only). They apply live and persist in PlayerPrefs.
- **Debug HUD (F3):** FPS, district, cell, BlockId, raw word/variant/marker, and position in Unity and engine units.
- A `Player` prefab is placed by the importer at each district's Spawn:
  - KCITY uses the real new-game spawn.
  - Other districts use the open street cell nearest the centre.

**Verified (batch)**
- Drive test, 2,800 ticks per district, with full throttle, circles and reversing into walls:
  - **0 failures** in KCITY, CITY and WCITY.
  - Hover held at exactly 1.25 m, never airborne, and no wall ever crossed (linecast every tick).
  - Top speed 68.06 m/s.
- Cockpit render matches the original spawn screenshot.
- The settings round-trip test passes.
- A play-mode smoke test (menu, HUD, fly toggle, settings) has 0 errors. The debug HUD shows cell (135,19), BlockId 36 at spawn.

**Needs a human (not verifiable in batch)**
- Driving feel, gamepad, mouse sensitivity, and how the menu looks.
- Resolution and VSync changes, which only work in a build.
- Ramps and upper decks: the drive test stayed on street level.

**Gaps**
- No hands or steering-wheel sprite, and the dash readouts are empty.
- No cab model in fly mode, no ceiling check during a hop, and no respawn off-map.
- Enhanced lighting is a placeholder.

## Step 06: district importer + scenes — DONE (2026-11-23)
**Done**
- Menu **Quarantine ▸ Import ▸ All Districts** (and one item per district). Each import deletes and regenerates `Assets/_Imported/<STEM>`.
  - It builds geometry with `DistrictMesh`. The scale is 16 engine units = 1 m (`QuarantineWorld.EngineUnitsPerMetre`, the only conversion).
  - It uses 8×8-cell chunks and produces a district prefab and a scene.
- Textures: two `Texture2DArray`s per district, point-filtered with mipmaps on (with an off option):
  - 64×64 surfaces: floor tiles, wall banks and a magenta layer for missing textures.
  - Billboard sprites, padded to equal layer sizes.
- Shader `Quarantine/District`: hand-written URP unlit. It reads the layer index from a UV channel, alpha-clips at 0.5, shades faces as the Explorer does, and turns billboards to face the camera in the vertex shader. Fog is a global keyword, off by default.
- Colliders:
  - Per chunk, a MeshCollider covering floors and solid walls.
  - Street props with contact class 4–8 get BoxColliders; trees (class 9) get triggers.
- Debug:
  - An "uncombined tiles" import mode, with each tile as its own object carrying `TileInfo`.
  - `ChunkInfo` maps each triangle back to its source.
  - **Quarantine ▸ Tile Inspector**: click a surface to see its tile and texture; toggles show chunk boundaries and colliders.
- Batch commands: `ImportAllBatch`, `RenderSpawnBatch`, `BenchmarkBatch`.
- Far clip 8,400 m. MSAA 4×, no TAA, no bloom.
- **Deviation:** the district scenes and prefabs are in `Assets/_Imported/Scenes/` (gitignored), not `Assets/Quarantine/Scenes/`, because they're built from game data (CLAUDE.md rule 1). Re-run the import to recreate them.
- **No `KEMO_All` scene:** no global layout is known, so the districts are separate spaces.

**Verified**
- Re-importing gives the same 1,451 files, with 0 errors and no shader errors.
- Unity's spawn render matches the Explorer render the user confirmed in step 04.
- Benchmark (RTX 4060, 2560×1440, MSAA 4×, GPU-synced, 3 views per district):
  - Every view takes **0.7–1.8 ms per frame**, at 0–337 draws and up to 292k triangles.
  - The worst case is the WCITY oblique view: 1.79 ms, 238 draws, 196k triangles.
  - Memory per district: textures 8–30 MB, meshes 2–69 MB (readable CPU copies included).

**Not verified**
- Nobody has used the interactive editor yet: the Tile Inspector's clicking and preview, the menus and the progress bar.
- There's no Play-mode fly camera; that's step 07.
- Placement colliders are rough boxes (sprite width × height × width), about 32k in PCITY.

**Known gaps:**
- Roofs are open.
- No distance darkening or sky panorama.
- Animated textures show their base frame only.
- Mipmaps may thin out alpha-clipped sprites in the distance.
- `SupportZ` (ground height at a point) is duplicated in the Explorer and the importer. It should move to `DistrictLayout` when step 07 needs it for the cab.

## Step 05: Unity project + Formats DLL integration — DONE (2026-11-23)
**Done**
- `UnityProject/` on Unity 6000.0.45f1 with URP 17.0.4: folders `Assets/Quarantine/{Runtime,Editor,Plugins,Scenes,Settings}`, asmdefs `Quarantine.Runtime` and `Quarantine.Editor` (editor-only), and `Assets/_Imported/` (gitignored).
- DLL sync: a post-build target in the Formats csproj, plus `tools/sync_formats_to_unity.ps1`.
- `GameData.Parse` / `IsDataFormat` moved into Formats, so Unity validates with the same code as the CLI.
- `QuarantinePaths`: in the editor the path comes from EditorPrefs, in builds from `quarantine_data_path.txt` next to the exe, falling back to the env var. `QuarantineSettings` asset (holds no path). Settings window with Validate data. Smoke test menu and `SmokeTest.RunBatch`.

**Verified**
- Batch-mode open: 0 compile errors.
- Validate from inside Unity: 550 files, 0 failures. That's the same result as the CLI.
- Smoke test: WALL1 frame 0 comes out as a 64×64 RGBA32 point-filtered texture with the correct colours (the same image as the Explorer shows).
- Git tracks only scripts, settings and `.meta` files: no Library, `_Imported`, DLL or game data.

**Not verified**
- Nobody has opened the project in the interactive editor yet (the smoke-test scene is only checked in batch mode).
- No VS 2022 IDE package is installed.
- Every Formats build, Debug included, overwrites the plugin DLL.

## Step 04: world rendering validated in Explorer — DONE (2026-11-23, **user confirmed 2 viewpoints match**)
**Done**
- `Quarantine.Formats/DistrictLayout.cs` + `DistrictMesh.cs`: the shared tile→world math Unity will reuse. Ported from Seabrook's `district-mesh.js` (MIT).
  - Engine axes: X = east, Y = south, Z = down. Unity = (x, −z, −y), so east/north/up are kept and nothing is mirrored.
  - Heading: 5,760 units per turn; heading 90° = east.
  - One cell = 512 units. Floor Z = 20 + 4·h. The eye is 20 units above the floor. Horizontal FOV is 64°.
- Explorer:
  - **Top-down map pane:** block IDs, variant/marker overlays, grid, textured view, hover readout, click to select.
  - **OpenTK 3D view:** block, neighbourhood or whole district; free-fly; wireframe, normals, labels, placements, contact-class colours; Spawn view.
  - **Headless renders:** `--render` and `--render-spawn`.
- Reference shots from the original game: `docs/screenshots/reference/` (gitignored), with notes.

**Verified**
- **Spawn pose:** KCITY (135,19), heading east. Our render matches the game's shot: structure position and size, pillars, STOP sign, lamp posts. The user confirmed.
- **About 700 units east, under the structure:** it matches, including the street pickups in the same places. The user confirmed.
- **All 6 districts render** with no gaps or flipped walls, and no vertex leaves its cell. 92.8% of floor edges continue into the neighbouring cell. 592 tests pass in total.

**Mismatches and differences** (all expected, none geometric)
- The game darkens with distance (16 depth-shade remaps; RESEARCH §3); we don't yet.
- The game shows a sky panorama (`*SKY.IMG`, upper 320×100); ours is a flat colour.
- Roofs are open: Seabrook's roof infill wasn't ported. Unity needs a roof fill.
- The top deck sits about 2–3 game pixels higher than in the game. That's within the screenshot's precision.

**Open**
- SCITY has only 387 floors against 3,910 walls. Is that the real data, or are floors dropped while building the mesh? Not investigated.
- 20 unresolved wall faces in JCITY, and 922 CITY placements past `OBJECTS.SPR`. Both show as magenta.
- The BSP filter hides 0 faces. Z-fighting wasn't seen in the renders we checked; Unity may still need a small depth bias for coplanar decals.
- Contact classes seen: 0, 1, 4, 5, 6, 8 and 9 (trees). Classes 4 and 5 (slide) are the most common. They'll become colliders later.

## Step 03: asset explorer GUI + CLI exporter — DONE (2026-11-23)
**Done**
- `src/Quarantine.Explorer` (WinForms):
  - **Left:** file tree with search, plus virtual Palettes/Textures nodes per district.
  - **Center previews:**
    - SPR: zoom, frame strip and stepper, play with fps, checkerboard, hover readout, a **Linear/Planar toggle** and a palette picker.
    - IMG/ZZZ, Palette (16×16 grid), Textures (per-district `bank:image` grid plus floor tiles).
    - VOC (waveform and play), ENC text, FLI (export to MP4 and open). MAP/BLK/BSP have a placeholder until step 04.
  - **Right:** property grid (shows fields and `Unknown…` values) and a hex view that highlights the selected frame's bytes.
  - **Bottom:** log pane.
  - **Menus:** Export (selected / by type / everything / copy JSON / open folder), and Tools (inventory report, validate, NRG → cue/bin).
  - On first run without the env var, a folder picker; the choice is saved in `%APPDATA%\QuarantineExplorer\settings.json`.
  - `--selftest <dir>` renders 9 panes to PNGs.
- `src/Quarantine.Export` (new, net8.0): the PNG writer (no dependencies), WAV, lossless JSON, the palette rule, and the exporter (FLI → MP4 via ffmpeg). It's shared by the Explorer and the CLI.
- CLI commands: `export --type …`, `dump-json`, `validate`.

**Verified**
- `validate`: 550 files, 0 failures (534 parsed, 7 raw/undecoded, 9 non-data).
- `export --type all`: 5,120 files into the gitignored `extracted/` in 8 s, 0 errors.
- `dotnet test`: 583 passed.
- Self-test: all 9 panes render non-blank. Screenshots are in `docs/screenshots/` (gitignored, since they show game art).

**Not verified**
- Nobody has clicked through the live UI yet: export menus, sound playback, MP4 open and the Tools menu.
- Whether all 366 sprites "look right" needs your eye. In particular, the 266 SPR banks with unknown layout need the Linear/Planar toggle.
- GameData isn't thread-safe while a background export runs (marked as a `shortcut:` comment).

## Step 02: format library + data-driven tests — DONE (2026-11-23), paused for the user before step 03
**Done**
- `Quarantine.Formats` (netstandard2.1, no dependencies) has a parser for every file type: MAP, BLK, BSP, SPR, IMG (with our own GIF LZW decoder), palette, all 43 DAT tables, ENC, VOC, FLI (header and frame walk), LZSS, ZZZ, KPG, GAM, plus `RawData` for the formats nobody has decoded (JUNK.SET, GAME.ENC, MISSIL*.IMG).
- Every parser has `Read(Stream)` and `Load(path)`, throws a FormatException naming file and offset, and keeps unknown bytes.
- `Textures.cs` holds the district table (index → stem, name, floor, sky, 16 banks) decoded from SKIPIT.EXE.
- `GameData` gives case-insensitive discovery and cached typed accessors, with clear errors when the folder is wrong.

**Verified** (`dotnet test` with data: 576 passed. Without data: 23 passed, 26 skipped, none failed.)
- Every file of every type parses and is fully accounted for.
- Cross-file checks:
  - Every MAP block ID has a BLK slot, except SCITY ID 19.
  - Every floor material resolves, and 27,381 of 27,388 wall materials resolve.
  - Every SPR frame's pixel buffer is w×h.
- The golden SPR test matches quarantine-decode's output exactly.

**Not verified / known gaps** (details in FORMATS.md, Open questions)
- 14 CITY placements reference OBJECTS.SPR images that don't exist, and 7 wall refs point at image 12 or 13 of 12-image banks.
- 4 of the 6 shipped BSPs are stale. They aren't needed.
- The pixel layout of 266 SPR banks (vehicles, peds, fonts) is unknown. Step 03 decides by eye.
- The meanings of the BLK unknown bytes, the MAP marker bits, TRIGDAT, and the missing district-5 page of COLLDAT/TRIGDAT.
- No format was skipped.

## Step 01: bootstrap, tooling, research — DONE (2026-11-23)
**Done**
- Repo skeleton, `.gitignore` (game extensions, `gamefiles/`, build output), and `Quarantine.sln` with 4 projects. `Formats` targets netstandard2.1.
- Tools: 7-Zip, DOSBox Staging and ffmpeg (`tools/fetch_tools.ps1` can be re-run safely; see `docs/SETUP.md`). .NET SDK 10 builds the net8.0 targets.
- Reference repos cloned into `reference/`, licenses recorded in `THIRD_PARTY_NOTICES.md`.
- Research in `docs/RESEARCH.md`.
- Canonical data: complete CD install plus patch at `C:\Games\Quarantine\Q`, and the CD as cue/bin with 11 music tracks. Env vars `QUARANTINE_DOS_DIR` and `QUARANTINE_CD_DIR` are set. See `docs/DATA_SOURCES.md`.
- `tools/run_original.bat` and `tools/install_original.bat`.
- CLI: `inventory` (writes `docs/DATA_INVENTORY.md`) and `nrg2cue`. Their logic is in `Quarantine.Formats` so the Explorer can reuse it.
- `docs/FORMATS.md`: every file type in the inventory, structurally checked against all real files.

**Verified**
- `dotnet build` passes, and the 3 NRG unit tests pass.
- The C# `nrg2cue` output is byte-identical to the verified one-off split.
- The canonical file counts and byte totals match the Seabrook corpus exactly, and the `SKIPIT.EXE` SHA-256 matches. Same CD build.
- MAP, BLK, SPR, IMG, FLI, VOC, ENC, ZZZ and KPG headers hold for every file (FORMATS.md).
- `run_original.bat` reaches the game's 320×200 graphics mode with no errors (checked in the DOSBox log).

**Not verified**
- Nobody has looked at the game running yet. That's on the user checklist.
- BLK record internals, SPR planar vs linear, and the meaning of MAP marker bits.
- The patch's purpose (it has no readme).

**Open questions:** see `docs/FORMATS.md` → Open questions. The key ones:
- SCITY ID 19 has no block.
- MAP bits 10–15 hold many marker types in every district.
- The DOS release differs in `CITY.MAP`, `CITYGUN.SPR` and `CITYOBJ.SPR`.
- CLAUDE.md lists the wrong license for Seabrook's repo.
