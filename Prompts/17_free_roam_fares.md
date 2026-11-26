# Step 17 — Optional fares as a Free Roam activity

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), `docs/TRAFFIC.md` (hailers and the BODA passenger figure layering), and `docs/FORMATS.md` (ENC: FARE text is XOR 0x55; FARE0–4 are per-level fare sets).

**Scope:** Free Roam only. A taxi activity with **no story, no unlocks, no "two more fares" penalty**. Campaign fare rules come later (Phase C, after step 11+).

## 1. Pick-up and drop-off
- Hailing pedestrians (step 09) become fares. Stop next to one (|speed| < ~10 engine units/s, as the original does; see `docs/TRAFFIC.md`, "Fares") within a few metres and they get in.
- A destination is chosen on a reachable road cell in the same district (use the lane graph's connected island, which fixes BACKLOG B2's "radar points behind a building"). It's shown on the map and radar (step 16) and as the dash's DIST readout.
- Drop-off: stop at the destination and the fare is paid into the Free Roam money counter. The amount is our design (distance-based) until the original's pay rule is decoded.

## 2. Passenger and dialogue
- On pick-up, show the passenger screen with the **BODA layered figure** (the rule in `TRAFFIC.md`: body type plus 6 random layers, planar banks) and one dialogue line from the decoded `FARE*.ENC` text, loaded at runtime and never stored in the repo.
- Show the text with the game's own fonts (`ASKFONT`/`FONT` banks; planar where known), in the original's style. A short "thanks" line on arrival.
- **Do not** use the story/mission fares (identify them in the FARE files and skip them; document how they were told apart).

## 3. Timer (optional)
- A timer with a tip for being fast is a setting: Off (default) / On. Being late never fails anything in Free Roam.

## 4. Settings
"Fares": On / Off. Default On, with hailers only waving when it's on.

## 5. Tests
- Batch: a scripted pick-up and drop-off in each district. The destination is reachable, money increases, and the passenger screen renders. LOOK at 3 passenger screens: the layers line up and the text fits.
- The FARE text in the dialogue matches the decoded line it came from (an index check, no text in the repo).

## Acceptance
- You can drive around picking up fares for money, with the original's passengers and dialogue, and nothing is locked or failed.
- Commit: `Step 17: free roam fares`.
