# Roadmap: from city port to full port

Written 2026-11-25, after steps 01–10b. Two playable modes are the goal:
- **Free Roam:** all districts open, no missions, no unlocks, but with the game's physical features (damage, hitting pedestrians, hazards, optional fares). Built from data we have already decoded, plus our own design where the original's rules are unknown.
- **Campaign (full port):** fares with timers, story missions, shops, passwords, cutscenes, the ending. Needs the original's game logic, which lives undecoded in `SKIPIT.EXE`.

## Done (steps 01–10b)
- All 6 districts render at full draw distance, matching the original (confirmed by the user).
- The drivable hovercab (ported physics), fly camera, cockpit dash.
- Calm traffic, pedestrians (wander/flee/hail), blimps.
- Engine and effects audio, CD or own-folder music.
- Runtime import from the player's own data, standalone build.
- Enhanced visual mode, CRT/VGA filters, an in-game benchmark.

Missing: anything that hurts or scores, menus beyond settings, and all game logic.

## Phase A: Free Roam (steps 12–23, prompts written)
| Step | Feature | Size |
|---|---|---|
| 12 | Free Roam foundation: `GameMode` setting, title/pause menu, district select and switching | S |
| 13 | Collisions and damage, armor %, live dash readouts | M |
| 14 | Hitting pedestrians: colliders, death/gib/burn frames, sounds, splats | M |
| 15 | Hostile traffic ("Original" aggression) and map-marker hazards (mines, wall guns) | M |
| 16 | Map screen (KEMOMAP) and a working dash radar | M |
| 17 | Optional fares as a free-roam activity (no story, no unlocks) | M |
| 18 | Weapons sandbox (optional): hood guns, uzi, missiles, explosions; stats now decoded (DECOMP_LOG "cab weapons") | L |
| 19 | QoL toggles from `docs/BACKLOG.md` (damage ×, unlimited ammo, rear view, bounce, hover drift) | S each |
| 20 | Fidelity gaps: roof fill, distance darkening, sky panorama, animated walls, SCITY traffic, open map questions | M |
| 21 | Music jukebox: original + custom music together, shuffle/in order, exclude tracks, play now, queue | S |
| 22 | AI profiles for cars and peds, chosen separately: Calm / Original / Smart (original's personality, without the 1994 limits) / Gentle. Plus **Reactive aggression**: a "heat" level that rises as you kill peds and attack cars, fades after a quiet spell, and ignores self-defence against already-aggro'd cars and peds | M–L |
| 23 | Minimal Clean HUD (all key info without the dash) and optional route guidance (arrow, road lines, or both) | M |

Order: **12 → 13 → 14 → 16** gives a playable free roam fastest. 15, 17, 19 and 20 can follow in any order, and 18 is optional.

**When to do 21–23 (added 2026-11-26 from the user's wishlist):**
- **21 Music jukebox:** depends on nothing new, only `MusicPlayer` and the settings. It can run alongside 16 (the safest parallel pair, since it touches different files). Do it right after 15.
- **23 Clean HUD and guidance:** after **16** (radar, map), **17** (fare destinations to guide to) and **19** (the rear-view inset it has to share the screen with). The Campaign's missions reuse its `Guidance.SetTarget` API, so it must land before Phase C.
- **22 AI profiles (with Reactive aggression):** needs **14** (ped kills) and **15** (hostile drivers, which heat scales); better after **18** if weapons are wanted, so weapon hits count as attacks (without 18, rams and kills drive it). Do it after **15** (it generalises Calm/Original) and after 23 (its heat meter goes on the Clean HUD), so the Smart AI can be judged with the minimap. It's the best late Phase A step. If step 11 runs, re-tune its "Original" profile from the decoded rules.
- Recommended full order: **15 → 16 (+21 in parallel) → 17 → 19 → 23 → 22 → 20**, with 18 optional anywhere after 13. Each step only adds features behind toggles; Original visuals stay pixel-identical.

## Phase B: Reverse engineering (step 11; the campaign depends on it)
Started 2026-11-26 on branch `ClC/step11-decomp-b79025` (Ghidra MCP working). Status per item; details in `docs/DECOMP_LOG.md`:
- **Done:** the traffic/ped AI rules, used by step 22's "Original" profile.
- **Done:** the map-marker callbacks (31 distinct; 4 handlers still Unknown).
- **Done:** `TRIGDAT` = per-block spawn class.
- **Done:** enemy-vehicle weapons and damage (`ENEMY.ENC`).
- **Done:** shop stock and prices (`BSTOCK.ENC`, GAME.ENC tables; DECOMP_LOG "shops").
- **Done (mostly):** the cab's own weapons: damage, ammo, reloads and behaviour per item (DECOMP_LOG "cab weapons"). Step 18 can use these instead of guessed stats.
- **Done:** fare pay and timer rules (GAME.ENC rate and time factor per district, destinations, the late penalty; DECOMP_LOG "fares"). Step 17 can use them.
- **Done (mostly):** mission scripting: special jobs = FARE%d.ENC dialogue + MISSIL%d.IMG records + a fixed state machine with 7 job kinds in the shipped data (DECOMP_LOG "mission scripting"). `MISSIL*.IMG` is decoded with it.
- **Done:** bays, the exit password, the SCITY access tunnel and the campaign order KCITY → PCITY → CITY → JCITY → WCITY → ending (DECOMP_LOG "bays, the exit password").
- **Done:** `JUNK.SET` is not used by the game (only the installer copies it), and GAME.ENC words 1–4 are never read (DECOMP_LOG "JUNK.SET and GAME.ENC words 1–4"). GAME.ENC is fully accounted for.

**Porting the decoded rules (Free Roam)**
- **B1: Original enemy weapons** — **DONE 2026-11-26** (see `docs/TRAFFIC.md` ▸ "Original weapons in Unity" for what is decoded and what is our design). Original plan: In the Original car profile, replace step 15's hostile share with the decoded rules:
  - per-kind front/rear weapons from ENEMY.ENC (variant rolled at spawn);
  - the attack attitudes by vehicle type (opportunist, ram and mine, rival cab);
  - the fire zones and the 6.7 s cooldown;
  - projectile speeds and lifetimes;
  - per-district damage (bullet / explosion / missile);
  - car-car bounces.
  
  Reuse step 15's mine, tracer and explosion objects, and step 18's projectiles if it exists. Calm stays unarmed. Settings stay as they are, plus an "Enemy weapons" toggle. Spec: `docs/TRAFFIC.md` ▸ "Original weapons".
- **B2: Marker actors** (size M) — **DONE (2026-11-27)**, wrecks included (marker 33 drawn as a plain car): the marker scan, parked/stopped cars (34/35), all marker pedestrians with combat (36, 42–45), droppers (37/40), the pop-up turret (41), the low bomber (50/53), the grenade trap (39), missile posts (51/55) and flyers (38/48). See `docs/TRAFFIC.md` ▸ "Marker actors in Unity", "Pedestrian combat in Unity", "Marker hazards in Unity", "Traps, posts and flyers in Unity". Still to do: the PCITY job object 54 (belongs with the campaign's special jobs). Original plan:
  - parked/stopped cars (markers 34/35), wrecks (31–33);
  - marker pedestrians (36, 42–45) and droppers (37/40);
  - pop-up turrets (41), flyers (38/48).
  
  Spec: `docs/DECOMP_LOG.md` marker table.

It can keep running alongside Phase A.

## Phase C: Campaign (steps 24–28, prompts written 2026-11-27 from the Phase B decode)
Phase B decoded the campaign's rules, so each step ports decoded behaviour; the few Unknowns are named in the prompts.

| Step | Feature | Needs | Size |
|---|---|---|---|
| 24 | Campaign foundation: `GameMode.Campaign`, `CampaignState`, the district order KCITY → PCITY → CITY → JCITY → WCITY, the SCITY access tunnel, bays as wall faces, the exit password screen | 12, 16 | M |
| 25 | Campaign fares: markers 60–63, the decoded destination, price, time limit, late decay and cooldown | 24, 17 | M |
| 26 | Shops: weapons and repair bays, GAME.ENC/BSTOCK stock and prices, the inventory rows driving step 18's weapons with the decoded stats | 24, 18 | M–L |
| 27 | Special jobs: MISSIL records + FARE dialogue + the 7 shipped job kinds, job clocks, A/B re-offers, passwords from the last job; guidance via `Guidance.SetTarget` | 24, 25, 23 | L |
| 28 | Story flow: saves (our JSON; the original's GAM if decoded), intro/END.FLI and the credits, game over | 24–27 | M |

**Order:** 24 → 25 → 26 → 27 → 28. Step 23 (Phase A) must land before 27.

**Notes:**
- The decode replaces two earlier guesses:
  - the SCITY "Underground" is the access tunnel between districts;
  - "two more fares on failure" is not the original's rule. The original re-offers a failed job's B text after its cooldown, so BACKLOG G4 stays an optional toggle at most.
- Already ported for the campaign (roadmap B1/B2): enemy weapons, every map-marker actor, and the pedestrian combat.

## Phase D: Release polish
Controller support, accessibility, the texture-upscaling decision (S10-T06, pending the client), a build check that no game data ships, and the README.

## Conventions for steps 12+
- **Scope:** CLAUDE.md puts gameplay out of scope "unless a prompt says otherwise". Steps 12–20 say otherwise for Free Roam features only. Missions, unlocks and story stay out until Phase C prompts exist.
- **Unity** 6000.6.10f1 (Hub default folder on the main machine; `C:\Unity\6000.6.10f1` on the other). One editor per project: close the editor before batch runs.
- **This machine's editor noise:** opening Unity empties the `m_List` of `UniversalRenderPipelineGlobalSettings.asset` and re-saves some ProjectSettings. Run `git restore` on those after each run; never commit them by accident.
- **After pulling Formats changes**, run `tools/sync_formats_to_unity.ps1`. The plugin DLL is gitignored, so a pull doesn't update it.
- **Original must stay pixel-identical.** Compare `DistrictImporter.RenderSpawnBatch` and `DriveTest.CockpitRenderBatch` with `docs/screenshots/enhanced/baseline_6000.6/` (ffmpeg psnr; inf or > 90 dB).
- **No game data in the repo.** Sprites, sounds and text are loaded at runtime via `QuarantinePaths`/`GameData`.
- **Free Roam vs. Campaign:** every gameplay feature reads `GameSettings` (`gameMode` plus its own toggle), so the later Campaign can reuse it with different rules.
