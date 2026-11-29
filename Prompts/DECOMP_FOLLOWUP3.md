# Decomp follow-up 3: weapons, enemies and the last dash details (Ghidra)

Paste this into the Claude Code session that has the Ghidra MCP connected.

---

You are continuing the reverse engineering of SKIPIT.EXE (CD build, 572,501 bytes) for the Quarantine (1994) Unity port, repo
`C:\Users\Nick\Documents\GitHub\Quarantine Unity`.

## Start
1. Read `CLAUDE.md` (no game data in the repo; trust the bytes; disagreements go into `docs/FORMATS.md` "Open questions").
2. Bring your branch up to date with `main` (local `main` if nothing is pushed). Read the top of `docs/PROGRESS.md`, `docs/DECOMP_LOG.md` "follow-up 2" (especially ▸ 5: every weapon-row name before it was one row late), and `docs/MANUAL_FACTS.md`.
3. Own branch, small commits, explicit paths only (never `git add -A`), messages ending `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Don't push unless the user says so. Never run or drive DOSBox; give the user exact steps instead. After any Unity run, `git restore UnityProject/ProjectSettings/`. If you change `src/Quarantine.Formats`, run `tools\sync_formats_to_unity.ps1` before any Unity batch.

## Goal
As before: for each item, record in `docs/DECOMP_LOG.md` the addresses and DS tables, the rule in plain words and a confidence (Verified / Likely / Unknown); update the matching "our design" lines in `docs/PROGRESS.md`, `docs/FORMATS.md` and the code comments; port Verified or Likely items, one commit per item; mark the rest Unknown with the DOSBox check that would close it.

## Work list (highest value first)

### 1. Every special weapon's flight and hit (rows 0–4, corrected names)
Today most items fly like one of six stand-ins (`WeaponSystem.CampaignWeapon`, `IconOfSlot`). For each item give: launch position and speed, flight (straight, arc, homing, rolling, dropped), lifetime or range, hit box, damage (and whether it isn't word 1), area effect, the sprite bank and frames it draws (which SPR), and its sound (VOC table DS:BF36 index).
- **Row 0, roof cannons:** the two rail guns (stream `0x28F08`), the 10 gauge shotgun (`0x294F8`), the Shocker (512-unit box, `0x297BC`).
- **Row 1, hood:** gel lobber (the flight once called "ballistic", `0x299B8`), flamethrower, mortar (the scatterbomb once called "remote bomber", `0x29CC8`; which of `0x292B4`/`0x293AC` draws the arc, `DS:6480`), photon spinner (the "multi-target charge" `0x2A1E5` = its variable strength; the beam `0x354B4` and its damage).
- **Row 2, missiles:** ballistic, targeted (steering `0x2A1E8`), remote bomber (its bombs' damage), multi-target (the split into 3, infra-red tracking). Speeds and turn rates.
- **Row 3, mines:** hover mine (thrown 100 ahead, `0x278B8`), matter disruptor (`0x282D0`), spike mine and roller mine (`0x27A80`).
- **Row 4, close range:** power saw (`0x2DE50`, the `0x2E240` probe; `DS:2652` = what a car loses per hit) and bumper bombs (left/right table `DS:7010`; damage).
- **Which damage words** the shop's ammo-price / max columns really are per row now that the rows are corrected.

### 2. The hood guns and the Uzi
- The headlight machine guns (row 5, Space, `0x26D40`): fire rate per calibre, damage per hit (22 / 33 / 50 cal), range, tracer sprite, sound.
- The Uzi in the side views (shot code near `0x26D90`, `0x26E10`): its hit test, range, damage and what ammo it spends. Can it hit cars or only pedestrians?
- `UZISPR2.SPR` (planar, drawn by `0x232CC`): confirm it is the arm, and its frame order.

### 3. Enemies
- **The hoverboy rival** (type 11, behaviour `0x13614`, hp from `DS:314C`, what sets `DS:388A` so a cab contact kills it). Movement, attacks, the "boss strength" ticker updates.
- **The Parklands boss map glitch** (`docs/BACKLOG.md` B1, reported by players): opening the map during the PCITY boss fight sends the boss's health off the meter and reports him 35 km away, outside the map. Find what `show_city_map` / `handle_city_map_input` write that the boss reads (its actor fields, the wayfinder target `DS:70AE`, the starting hp `DS:A91CC` that BOSS STRENGTH divides by). Say which job is the boss (the hoverboy, kind 8, or another) and what the port must keep apart so it can't happen.
- **Volley and bomb-trail patterns** (`DS:5B60`, `DS:5C34`, attack modes 4 and 5), ENEMY.ENC damage words 5/7/8, and vehicle sub-states 9 (the `DS:48788` table), 17, 19, 22, 23.
- **Pedestrian types** not ported: people standing in the road, jaywalkers, armed "psychos" (guns, molotovs), people jumping off buildings. Which actor types and markers they are, and their rules (the port has walkers, hailers, fleers, gunners from markers, and the grenadier).

### 4. Dashboard leftovers
- **The big top-right digits** (265/273/282, 6): follow-up 2 calls them speed (`DS:1391E >> 18`, coloured by integrity), but the reference shots read 100 at rest, which fits integrity (400 as 16.16 → 100). Settle what `DS:1391E` holds.
- **The coordinate frame:** some readouts only line up with the dash 150 px lower (CD digit (34, 30) → TRK at (34, 180); nitro (66, 31); the wayfinder digits (270–286, 28) vs our (270–286, 178)). Which buffer / offset does each draw use?
- **Not yet drawn by the port:** the armour icon (240, 5; which sprite, how it flashes), the nitro count (sprite and position), the steering indicator (89, 3; `DS:137FC` → 7 frames of which sprite).
- **`DS:7158`:** the armour-points shift table: how it is indexed (it reads −1, 0, 0, 1, 2 around there).
- **The vidcom:** how the passenger is drawn in the round monitor (sprite, scale, crop, any animation or black-and-white look).

### 5. Fares and the wayfinder
- The passenger's refused / accepted lines (fare text lines 1 and 2): where and when they show during the 420-iteration offer wait.
- **Wayfinder labels per job kind** (who writes `DS:7156` for each kind). The port guesses by name (`Wayfinder.JobLabel`).
- `select_directional_map_waypoint`: how an arrow key picks the next bay (by direction from what?), and whether it can pick the exit or other places.
- PICK UP: confirm the "last fare updated wins" reading.

### 6. Water and class 17
- Where `WAVE.SPR` is drawn while the cab sinks.
- Any other use of COLLDAT class 17 (PCITY block 113 recharges the battery twice as fast).

### 7. Optional: cheats
The `-cheater` command-line gate and its sub-flags (`-invince`, `-infinite`, `-nocar`), toggled with Alt+Ctrl+F7: where they are parsed and what each switches (useful for the user's DOSBox checks).

## Report back
Per item: what was found, the confidence, what the port should change (file and function), and what is still Unknown. End with a short list of DOSBox checks only the user can do, with exact steps.
