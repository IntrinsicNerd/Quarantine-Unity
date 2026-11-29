# Decomp follow-up 2: rules the port is guessing (Ghidra)

Paste this into the Claude Code session that has the Ghidra MCP connected.

---

You are continuing the reverse engineering of SKIPIT.EXE (CD build, 572,501 bytes) for the Quarantine (1994) Unity port, repo
`C:\Users\Nick\Documents\GitHub\Quarantine Unity`.

## Start
1. Read `CLAUDE.md` (hard rules: no game data in the repo, trust the bytes, write disagreements into `docs/FORMATS.md` "Open questions").
2. `git fetch` and bring your branch up to date with `origin/main` (or with local `main` if nothing is pushed). Read the top of `docs/PROGRESS.md` (newest first), `docs/MANUAL_FACTS.md` (what the manual and reference card say) and `docs/DECOMP_LOG.md`.
3. Work on your own branch. Commit small, explicit paths only (never `git add -A`), messages ending `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Don't push unless the user says so. Never run or drive DOSBox; give the user exact steps instead.

## Goal
Each item below is something the port currently does as **our design** or **Likely**. Decode the real rule. For every item, record in `docs/DECOMP_LOG.md`: the function addresses and DS tables, the rule in plain words, and a confidence (Verified / Likely / Unknown). Then fix the matching lines in `docs/PROGRESS.md`, `docs/FORMATS.md` and the code comments named below. Port only Verified or Likely items, one commit per item. Where the code doesn't settle it, mark it Unknown and write the exact DOSBox check for the user.

## Work list (highest value first)

### 1. The battery (off-road power)
The dash's red counter (`CockpitOverlay` RedSmall at (126,142); 30 at a new game; repair shop row 1 sells 30/60/90). The port's `Battery.cs` is all our design: drain 1/s off a road cell, recharge 1/s on one, flat + off road = crawl at 4 m/s, a Z hop costs 1 unit.
- Lead: `0x32114` costs 1 point at a time "while on COLLDAT class 14/15 once a shield counter runs out, with sound 39 (OFFGRID.VOC)". Is that "shield counter" the battery? Which address holds it, and what is its maximum and unit?
- Which cells drain it: only COLLDAT 14/15 (the Park's grass), anything that isn't a road class 1–11, or something else? At what rate, and does it recharge on the road, and how fast?
- What happens at 0: integrity loss (how many points how often), speed loss, no hop, or something else?
- Does the Z hop (`start_player_hover(32)`) spend battery, how much, and is it refused when empty? (Seabrook's README says the boost "draws on battery power"; nothing confirmed.)
- What do the bought batteries (repair row 1, word 2 = 30/60/90) set: the maximum, the current charge, or both?

### 2. The hop and the frame rate
- `start_player_hover(32)` and the per-frame rise/fall steps (Seabrook `driving.js` followFloor: rise 8, 5, 2 units; fall +3 per frame to 12). Confirm the constants and whether any of them go through the fps tables (`DS:F9A0`/`DS:F790`). The port runs them at `HovercabTuning.hopFrameRate` = 12 (the tables' reference rate); the user says the original hop goes higher and carries further.
- Does holding Z do anything (longer lift, a second boost)? Does the cab keep its speed in the air (no friction)?
- Seabrook notes "the Z-key impulse sets the retail landing counter to 64": what is that counter?
- If you can find the frame limiter or the typical frame time, note it (the recompilation project claims a 70 fps clamp). The port assumes 20 fps for AI raw-frame counts (`TrafficTuning.originalFrameRate`).

### 3. Water and drowning
The port treats COLLDAT class 16 as water (only PCITY: lake + river, WCITY: harbour channel) and ends the run when the cab is on its support in such a cell (`CabDamage.CheckWater`). Sources say the original's "Case Closed" screen follows falling in the water.
- Find the original's water check: which class or floor test, instant or gradual, which sound and screen, and whether ramming cars can push the cab in.
- Is class 16 really water? What are classes 15 and 17?

### 4. Ticker messages
Texts at the pointer table `DS:7164` (14 entries: 1 NOW ENTERING COMMERCIAL ZONE, 2 2 MINUTES FOR ROUGHING, 3 MISSION COMMENCING, 4 TIME UP...MISSION FAILURE, 5 MISSION COMPLETED, 6 PACKAGE EJECTED, 8 PASSENGER PICKUP, 9 PACKAGE EJECTED EXIT AREA, 10 ENEMIES LEFT =..., 11 BOSS STRENGTH=...%, 12 KILLING IS NOT NICE, 13 TOILETS LEFT =...). The decomp's clock-out call is `0x2FBDC(3)` but text 3 is "commencing" (FORMATS open question 32).
- Is `0x2FBDC(n)` 1-based, or is the table read with an offset? List every caller and which message it shows, especially PASSENGER PICKUP (how near the hailer must be), ENEMIES LEFT, KILLING IS NOT NICE, ROUGHING, COMMERCIAL ZONE.
- Where and how fast does the ticker scroll (`0x2FC04`), and in which font and colour?

### 5. Weapons shop rows 4 and 5 (FORMATS open question 33)
The item texts for row 4 (headlight machine guns 22/33/50 cal, "MAX. AMMO 250/300/350", 22 cal "standard cab issue", 33/50 "free sub machine gun") match the **stats of row 5** (fired with Space, max 250/300/350), and the row-5 texts (20 mm / 10 gauge / 60 mm / Shocker shells for the Punisher / Banshee roof cannons) don't match row 5's numbers.
- Confirm the text-table vs stats-table alignment for every row.
- What does a new game fit (`0x326A8` new-game reset, `0x3297C` clears the weapon rows)? The port fits row 5 col 0 with 250 rounds.
- What is the side arm (the Uzi the drive-by screen uses)? The port assumes the 33/50 cal hood guns ("free sub machine gun"). What ammo does the Uzi spend?

### 6. Views and the drive-by screen
- F1/F2/F3 handling (look left/forward/right). Where is `LDOOR35.IMG` drawn, is it mirrored for the right view, and how is the Uzi (`UZISPR.SPR` frames 0–5) placed and aimed? Can the player aim at all, and how do Uzi shots hit (damage, range)?
- What is `UZISPR2.SPR` (exports as noise, probably planar)?

### 7. Dashboard and wayfinder
- The weapon screen in the top-left monitor: does it draw a `CWICON` frame, at what position and scale, and which frame per shop item? The port's mapping is `WeaponSystem.IconOfSlot` (Likely by order for missiles and mines).
- The vidcom (round monitor at the far top left): how is the passenger drawn there?
- The other dash digits: the cyan "000" under the integrity (272,28), "TRK 0" (34,180), and whether anything shows speed.
- The wayfinder: its targets and labels (WAYP2 frames 16 REPAIR, 17 PICK UP, 18 WEAPON, 19 EXIT, 20 DROP OFF). How does the map screen's arrow-key waypoint selection work, which targets can be picked, and what does it point at with no passenger (the port: the nearest waiting fare within 800 m)? Does the radar show fares?

### 8. Fares, accept/decline, eject
- The accept/decline step after boarding (manual: "you are then offered the chance to accept or decline"): which keys, what happens on decline (the passenger leaves? turns hostile? a penalty?), and what the fare texts' lines 1 and 2 (refused/accepted) are used for.
- E with a passenger (`job_drop_package` / throw-out): does the passenger die, is there a penalty counter that delays special jobs (a fan wiki claims so)?
- The readme says the first special job comes after 4 regular fares; check the fare-gate / cooldown counters against that (`DS:38DC` starts at 60, `DS:AE38`).
- Kind-7 delivery late: confirm "late pays 0 but completes" (the port now does this; before it failed the job).

### 9. Armour
`0x31F88`: "while the armour points (`DS:259A`) last they absorb the hit first; integrity loss is points >> shift (`DS:8C34` = 0,1,2,3)". The port subtracts the hit's full points from the armour and takes points >> shift from the integrity. Confirm exactly how much the armour loses per hit, and what the integrity loses once the armour is gone.

### 10. Keys
- N vs Tab for nitro (the reference card says N; the decomp found Tab, scan 0Fh): check the scan-code table for both (FORMATS open question 30).
- T (`0x2FE20`, "next target"): what it does on screen and to the wayfinder.
- Q/W (`0x3D224`/`0x3D274`): the card says high/low resolution; confirm.
- P pause and Esc.

### 11. Still open from follow-up 1 (`Prompts/DECOMP_FOLLOWUP.md`)
Weapon flights (gel stream, mortar arcs, multi-target charge, missile speeds and steering, slot 17's 3-way shot, remote-bomber and bumper-bomb damage, the photon spinner's damage), the hoverboy rival (type 11, `0x13614`), enemy volley and bomb-trail patterns, and `DS:2652` (vehicle hit points lost to the 22 cal).

## Report back
Per item: what was found, the confidence, what the port should change (file and function), and what is still Unknown. End with a short list of DOSBox checks only the user can do, with exact steps (what to press, what to watch, what to note).
