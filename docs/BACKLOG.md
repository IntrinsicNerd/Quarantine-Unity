# Backlog: original bugs and quality-of-life toggles

Source: Ross's Game Dungeon, "Quarantine" (video transcript, reviewed 2026-11-23). These are one reviewer's observations; **none is verified against the game or `SKIPIT.EXE` yet.**

Scope: CLAUDE.md puts full gameplay (fares, missions, combat, shops) out of scope. The "In scope now" items fit the ambient-city plan; the rest only applies if a later prompt adds gameplay.

## Bugs reported in the original
| # | Bug | Where | Fix idea | Scope |
|---|---|---|---|---|
| B1 | Opening the map during the Parklands boss fight sends the boss's health off the meter and reports him 35 km away, outside the map. | PCITY boss mission | Keep the boss state independent of the map screen; clamp positions to map bounds. | Gameplay |
| B2 | The radar/destination marker points at the wrong street, often behind a large building. | All fare/mission destinations | Snap destinations to the nearest drivable road cell (COLLDAT lane class). **Free Roam fares: done in step 17** (`TrafficSystem.PickDestination`, a lane of the cab's connected island). | Gameplay (helper could be reused for traffic) |
| B3 | The widely copied final password "KEMO CITY IS A NICE PLACE TO VISIT" is wrong. The working code is "KEMO CITY A NICE PLACE TO VISIT". | Password screen | Not a game bug. If a level select is added, accept both spellings, plus the easter-egg third spelling "KEMO SITY A NICE PLACE TO VISIT" (GameRevolution's typo in the review; user request). Compare case-insensitively. | Gameplay |
| B4 | A boss killed after the timer expires doesn't count. | Timed boss missions | A design choice; make it a toggle (G3). | Gameplay |
| B5 | Bought armor seems to vanish almost instantly; he suspects the AI targets armored cabs more. Unproven. | Shops/damage | Check the damage code in SKIPIT.EXE before porting combat. | Gameplay |
| B6 | Small, cluttered viewport; weapons cover the view; low-res mode. | HUD | **Done in step 07**: clean no-HUD mode and widescreen. | — |

## In scope now (cab and ambient city)
| ID | Toggle / feature | Why | Where |
|---|---|---|---|
| Q1 | **Collision bounce strength** (Original 25% … soft) | "Ricochet backwards… like an air hockey puck". Our cab reproduces the original 25% bounce. | `HovercabTuning` (step 07 follow-up) |
| Q2 | **Hover drift** (Original / Arcade grip) | Heavy drift when braking or turning. **Our step 07 cab doesn't model drift**, so it is probably tighter than the original. A faithful port should add it as the Original default. | Step 07 follow-up |
| Q3 | **Rear-view mirror / look back** | Constantly rear-ended with no way to see behind. | Camera, small |
| Q4 | **Traffic aggression** (Original / Calm) | Rear-ending, ramming, mine-dropping. "Calm" likely suits an ambient city. | Step 08 |
| Q5 | **Traffic density** | "Road rage simulator". | Step 08 (settings toggle exists) |
| Q6 | **Pedestrian types**: hailing a cab, standing in the road, jaywalking, "psychos" (guns, molotovs), people jumping off buildings and walking over | The original's behaviours, as observed. | Step 09 |
| Q7 | **Surveillance blimps** as ambient flyers (`BLIMSPR1/2.SPR`) | Part of the original's atmosphere. | Step 08 or 10 |
| Q8 | **Your own music** alongside the 11 CD tracks | The installer itself suggested playing your own CDs. | Step 10 |

## If gameplay is added later
| ID | Toggle | Why |
|---|---|---|
| G1 | Damage taken ×0.25 / ×0.5 / ×1, plus invulnerable | The strongest armor is gone before you cross town. **Done (step 13):** Settings → Gameplay → Cab durability: Fragile ½× / Normal / Tough 2× / Very tough 4× / Tank 10× / Invulnerable. |
| G2 | Armor strength multiplier; auto-repair or cheaper repairs | Constant trips to the repair bay. |
| G3 | Mission timers off / ×1.5 / ×2; "late kill still counts" | Every job is timed; bosses must die before the clock runs out (B4). |
| G4 | No "two more fares" penalty after a failure | He calls the core fare loop tedious. |
| G5 | Mine/hazard density (mines, blimp drops, snipers) | Relentless hazards. |
| G6 | Unlimited ammo; unlimited battery (no power-grid limit); nitro always available | Resource upkeep. |
| G7 | Accurate radar (B2) | Wrong destination markers. |
| G8 | Level select; final password accepts all three spellings (B3): "KEMO CITY A NICE PLACE TO VISIT" (real), "KEMO CITY IS A NICE PLACE TO VISIT" (the widely copied version), "KEMO SITY A NICE PLACE TO VISIT" (easter egg) | Keep the easter egg even if nothing else from G8 is built. |
| G9 | No copy-protection prompt | Our port has none anyway. |

## Status after step 19 (2026-11-27)
Every toggle lives in Settings (pause ▸ Settings, or the title screen) and applies live.

| ID | Status |
|---|---|
| Q1 | **Working toggle (step 19):** Gameplay ▸ Wall bounce: Original (25%, default) / Medium 15% / Low 8% / Soft 0%. |
| Q2 | **Working toggle (step 19):** Gameplay ▸ Handling: Arcade (default: the step 07 grip the user likes) / Original (hover drift: the nose turns, the travel direction lags up to 20°, slower while braking). The 20° cap, thrust × cos(slip) and the low-speed fold are from Seabrook's `driving.js`; what starts a skid and the grip rates are our design. |
| Q3 | **Working toggle (step 19):** Camera ▸ Rear-view inset (off by default): a framed rear camera at the top of the windscreen (Original HUD) or top centre (Clean HUD); **B** (pad right-stick click) held = look back. |
| Q4 | Delivered in step 15 (Traffic aggression Calm / Original, Hostile drivers %). |
| Q5 | Delivered in steps 07/08 (World ▸ Traffic, density, radius, max cars). |
| Q6 | Delivered under Ped AI ▸ Original: standing figures, jaywalkers (2026-11-29), armed "psychos" (thugs, gunners, grenadiers) and rooftop jumpers. Hailing, fleeing and crossing are in every profile (step 09); hits and gore (step 14). |
| Q7 | Delivered in step 08 (blimps; shootable since step 18). |
| Q8 | Delivered in steps 10 and 21 (CD tracks + any number of own folders, jukebox). |
| G1 | Delivered in steps 13/14 (Gameplay ▸ Cab durability: Fragile ½× … Tank 10×, Invulnerable). |
| G2 | n/a until Phase C (no armor shop or repairs yet). |
| G3 | n/a until Phase C (no mission timers; Free Roam's fare timer is optional and never fails, step 17). |
| G4 | n/a until Phase C (Free Roam fares never fail). |
| G5 | Delivered in step 15 (Gameplay ▸ Hazards: Auto / Off / Mines only / Mines + guns). |
| G6 | Unlimited ammo delivered in step 18 (Gameplay ▸ Ammo). Battery (power grid) and nitro: n/a until Phase C (neither exists yet). |
| G7 | Free Roam fares: delivered in step 17 (B2 fix). Mission markers: n/a until Phase C. |
| G8 | **Passwords done (step 28):** the exit gate always accepts the EXE password, all three B3 spellings case-blind, and the unverified numeric codes (no setting, user decision 2026-11-28). Level select: not built. |
| G9 | n/a: the port has no copy protection. |
| Extra | **Chase camera (step 19):** Camera ▸ Camera view Cockpit (default) / Chase, **V** (pad d-pad up) switches; the cab is CAB1SPR as a directional billboard, or the `CAB1SPR` prefab slot in TrafficTuning if one is set. **Fare subtitles (step 19):** Gameplay ▸ Fare subtitles Off (default) / Small / Medium / Large repeats the passenger's line in large text. Screen shake and dash flashes toggles: step 13. |
