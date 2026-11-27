# Step 28 — Story flow: saves, cutscenes, game over and the ending

Read `CLAUDE.md`, `docs/ROADMAP.md` Phase C, `docs/FORMATS.md` (FLI, GAM), `docs/BACKLOG.md` B3/G8 (passwords), and `docs/DECOMP_LOG.md` "bays, the exit password" (the ending). Requires steps 24–27.

**Scope:** everything that wraps the campaign: start, save, lose, win.

## 1. Saves
- Decode the original's save (`GAM` files; FORMATS.md has the container). Find the writer in SKIPIT.EXE with the Ghidra MCP and record the field layout in DECOMP_LOG.
- Our own save is a JSON of `CampaignState` (step 24) in the user's save folder. Importing an original `.GAM` is a bonus if the layout is fully decoded; otherwise skip it and say so.
- Save and load from the pause menu (Campaign only); one autosave when entering each district.

## 2. Cutscenes
- **Intro:** `INTRO.FLI` (FLI player from step 02's frame walk: decode to textures at run time) and the intro AVIs if present, with skip.
- **Ending** (`play_ending` `0x10918`): `END.FLI`, the story stills, the scrolling ending text, and the 4 credit images (`CRED1.IMG`…). Read each from the player's data at run time.
- No game imagery or text is ever committed.

## 3. Game over
- The cab wrecked (integrity 0) or a job clock out (`0x2FBDC(3)`): the original's game-over path. Decode what it shows and whether it offers a continue. Then offer "load last save" or "back to the title".

## 4. Passwords (BACKLOG B3/G8)
- The exit passwords are the EXE's strings (step 24). Support all three spellings BACKLOG lists if the 1994 releases differ, as a setting. Keep the original's case sensitivity as the default.

## 5. Tests
- **Batch** (`CampaignTest.StoryBatch`):
  - save mid-KCITY, change cash and job, load, and check that the state is identical;
  - an autosave appears on district entry;
  - the intro and END.FLI decode their first and last frames;
  - a wrecked cab shows game over, and "load" restores the save.
- **LOOK:** the first intro frame, the ending text scroll, one credit image.

## Acceptance
- A full campaign runs from the intro to the credits, with saves and a working game over.
- Commit: `Step 28: story, saves and cutscenes`.
