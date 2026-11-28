# Decomp follow-up: close the static unknowns (Ghidra)

Paste this into the Claude Code thread that has the Ghidra MCP connected.

---

You are continuing the step 11 reverse engineering of SKIPIT.EXE for the Quarantine (1994) Unity port, repo `C:\Users\Nick\Documents\GitHub\Quarantine Unity`.

## Start
1. Read `CLAUDE.md` (hard rules: no game assets or derived data in the repo; trust the bytes; write disagreements into `docs/FORMATS.md` "Open questions").
2. `git fetch` and bring your branch up to date with `origin/main`. Main has moved a long way: steps 20 and 22–28 are done, including saves, game over, cutscenes, shops and special jobs. Read `docs/PROGRESS.md` (newest first) and `Prompts/STATE.md` to see what was built on guesses.
3. Work on your own branch, not main. Commit small, with explicit paths only (never `git add -A`), and end each message with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Don't push unless the user says so.

## Goal
Replace "our design" stand-ins with decoded rules where the answer is in the EXE. For every item, record in `docs/DECOMP_LOG.md`:
- the function addresses and DS tables
- the rule in plain words
- a confidence: Verified (read from code and checked against the data), Likely, or Unknown

Then update the matching "our design" / "Unknown" lines in `docs/TRAFFIC.md`, `docs/PROGRESS.md` and `docs/FORMATS.md`. Decode first and port later. Porting into Unity is a separate commit per item, and only for items that are Verified or Likely.

## Work list (highest value first)
1. **Cab-destroyed path / game over.** What happens when the cab's integrity reaches 0: what it shows, whether it offers a continue or a reload, and what state it resets. Today's game-over screen is our design (`CabDamage`, `CampaignDirector`). Also confirm that `0x2FBDC(3)` is only the HUD ticker message, not a game over.
2. **Cab collision damage.** How the original computes damage from wall and car hits. Ours is `loss = 100·((closing−5)/70)^1.5` with a 5 m/s deadzone, which is our design (`docs/PROGRESS.md` step 13).
3. **The pedestrian hit rule.** At what speed or contact a pedestrian dies or is pushed, if the EXE has one. Ours: shove below 8 m/s, gib above 20 m/s (`PedHits.cs`).
4. **Hover drift / cab handling.** What starts the slide (the skid flag), and the grip or recovery rates. Ours is a guess on top of Seabrook's 20° cap (`HovercabTuning` ▸ Drift).
5. **Enemy volley and bomb-trail patterns:** `DS:5B60`, `DS:5C34`, attack modes 4/5. Also which code sets attack mode 1, ENEMY.ENC damage words 5/7/8, and vehicle sub-states 8, 9, 17, 19, 22, 23.
6. **Special jobs.** The hoverboy rival (type 11, routine `0x13614`), the fixed droppers and crowds of job kinds 10/12/13 (our stand-in wins at 30 kills), whether job targets move, and FORMATS.md Open question 27 (the FARE data disagrees with DECOMP_LOG for kinds 10–13).
7. **Campaign weapons not ported.** How each of these flies and hits:
   - the gel stream
   - mortar arcs
   - the multi-target charge
   - slot 17's 3-way shot
   - remote-bomber and bumper bombs
   - the photon spinner's damage
   - the 22-cal gun's hit code
   - missile speeds and turn rates
   
   Today most of these fly like one of step 18's six stand-ins.
8. **Actor gaps:**
   - types 11–15
   - markers 39, 51/55 and 54 (the PCITY job object)
   - `0x16314` (Likely: turn around)
   - the `0x46AE0` goals
   - flyer projectile damage
9. **Rendering details:**
   - FORMATS 1b: the sky panorama scroll rate
   - FORMATS 1c: the depth-shading snap at `0x34094` and its band table
   - FORMATS 28: the text-brightening colour search, and the per-channel fade steps (`DS:8C56`)
   - wall images 12/13 (FORMATS 0b)
   - whether CITY placements past OBJECTS.SPR are drawn or skipped (FORMATS 0)
   - MAP bits 10–15, if any values are still unexplained (FORMATS 2)
10. **The .GAM save layout.** Find the writer and record its field layout. Step 28 skipped the import because no real original save existed to check against. The user can make one if you say what to save; see `docs/RESEARCH.md` / `FORMATS.md` GAM.
11. **Timing.** The game measures `fps` at run time (`0x10844`). Find how raw frame counts are scaled: does the spawn cadence, crossroads cooldown or acceleration depend on the measured fps or on fixed frames? If you can't settle it statically, say exactly what to measure in DOSBox.

## Rules
- Don't guess: if the code doesn't settle it, mark it Unknown and write how to close it, either by a run-time check in DOSBox or by a screenshot the user can take.
- No game text, images or data in the repo. Cite by file, offset and index.
- Never run or drive DOSBox yourself. Give the user exact steps instead.
- After any Unity run (if you port anything), `git restore UnityProject/ProjectSettings/`.

## Report back
Per item: what was found, the confidence, and what is still Unknown. Then give a short list of things only the user can check in the running original, with exact steps.
