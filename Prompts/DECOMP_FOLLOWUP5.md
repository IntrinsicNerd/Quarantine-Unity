# Decomp follow-up 5: the last unknowns the port is guessing (Ghidra)

Paste this into the Claude Code session that has the Ghidra MCP connected.

---

You are continuing the reverse engineering of SKIPIT.EXE (CD build, 572,501 bytes) for the Quarantine (1994) Unity port, repo
`C:\Users\Nick\Documents\GitHub\Quarantine Unity`.

## Start
1. Read `CLAUDE.md` (no game data in the repo; trust the bytes; disagreements go into `docs/FORMATS.md` "Open questions").
2. Bring your branch up to date with local `main` (nothing is pushed). Read the top of `docs/PROGRESS.md` (the four 2026-11-29
   entries on pedestrians and the flying boss) and `docs/DECOMP_LOG.md` "follow-up 3" and "Follow-up 4".
3. Own branch, small commits, explicit paths only (never `git add -A`), messages ending
   `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Don't push unless the user says so. Never run or drive DOSBox; give the
   user exact steps instead. After any Unity run, `git restore UnityProject/ProjectSettings/`. If you change `src/Quarantine.Formats`,
   run `tools\sync_formats_to_unity.ps1` before any Unity batch.

## Goal
As before: for each item record in `docs/DECOMP_LOG.md` the addresses, DS tables, the rule in plain words and a confidence
(Verified / Likely / Unknown); update the matching "our design" / "shortcut:" lines in `docs/PROGRESS.md`, `docs/FORMATS.md` and the
code comments; port Verified or Likely items, one commit per item; mark the rest Unknown with the DOSBox check that would close it.

## Work list (highest value first)

### 1. The flying boss (type 11, `0x13614`)
- **The map glitch** (`docs/BACKLOG.md` B1, reported by players): opening the map during the PCITY boss fight sends the boss's
  health off the meter and reports him 35 km away, outside the map. Find what `show_city_map` / `handle_city_map_input` write that
  the boss reads (its actor fields, the wayfinder target `DS:70AE`, the starting hp that BOSS STRENGTH divides by). Say what the port
  must keep apart so it can't happen.
- **Its sprite:** which bank and frames the handler draws. The port guesses the 5th ped bank slot (HOVRSET in PCITY/WCITY, SLUMLORD
  in JCITY, 3 frames each, `TrafficSystem.BuildBanks`). Confirm the slot, the frame order and the animation rate.
- **Flight collision:** what stops it at walls (or whether it flies through them in the original). The port slides along walls
  (`TrafficSystem.WallAhead`, our design).
- **What sets `DS:388A`** so a cab contact kills it without bumper bombs.

### 2. Pedestrians
- **Ambient spawn position** (`0x25828`): the log says "the cell corner". Which corner, and does a type-4 standing figure stand on the
  road there (the manual's "people standing in the road")? The port puts every ambient ped on a walkway node of the cell.
- **Parkland:** do type-7 walkers and type-8 thugs walk COLLDAT 14/15/17 cells, and how (the port treats 14 and 17 as open ground,
  `TrafficMap.IsOpenGround`)? PCITY's ped blocks are all parkland.
- **Rarity:** under the decoded rule only ~0.2% of WCITY spawn walks end on a ped block (KCITY 12%, PCITY 3%). Check
  `walk_road_cells_from_player` (`0x25A3C`) once more for the ped call: same 4–5 steps? any retry? Is the TRIGDAT test on the end
  cell only?
- **Jaywalking** (`0x1F2BC`): where the crossing ends (the other sidewalk line, ±160 / ±112) and what "a straight" is exactly (the
  block's road class 1/2?). The port's version is in `PedestrianSystem.TryJaywalk`.
- **The PCITY goal-seeking thug variant** (`0x469B8` / `0x46AE0`).
- Types 12, 13 and 15 (`0x203B8`, `0x206B8`, `0x2096C`): what they are and who spawns them.

### 3. Weapon effects still guessed
- **Photon spinner beam** `0x354B4`: its hit test and damage.
- **Power saw:** the value of `DS:2652` (hp a car loses per hit; filled at run time) and who fills it.
- **Bumper bombs on ordinary cars** (the port: armed, ramming a car in front destroys it).
- **Multi-target missile:** the split into 3.
- **Mortar:** which of `0x292B4` / `0x293AC` draws the arc from `DS:6480`.
- **The Shocker's wave:** how it moves forward (the port uses one fixed box ahead).

### 4. Cars
- Vehicle sub-state 9's 5-way table `DS:48788` (who fills it, what each mode does).
- Who sets attack mode 1 (never seen assigned).
- The front-sector bounds of `0x15070`.

### 5. Fares
- The passenger's refused / accepted lines (fare text lines 1 and 2): where and when they show during the 420-iteration offer wait.
  The port shows them in its own amber bar.

### 6. Markers
- Marker 39 (grenade trap), 51 / 55 (missile posts) and 54 (the PCITY lump) handlers: the port has stand-ins or nothing.

## Report back
Per item: what was found, the confidence, what the port should change (file and function), and what is still Unknown. End with a
short list of DOSBox checks only the user can do, with exact steps.
