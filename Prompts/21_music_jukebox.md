# Step 21 — Music jukebox

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), and `docs/PROGRESS.md` step 10 (`MusicPlayer`: CD tracks from a BIN/CUE dump, or the player's own folder of .ogg/.wav/.mp3).

**Scope:** music playback options. Works in every mode. No music files in the repo: CD tracks and the player's own files are read at runtime, as today.

## 1. Sources together
- Replace the single "Music" source choice with two toggles: **Original soundtrack** (CD tracks) and **Custom music** (own folder). Both on = one combined library; both off = no music.
- Settings migration: an old `musicSource` of CD / Folder / Off maps to the matching toggles.

## 2. Order
- **Play order:** In order / Shuffle. Shuffle is a real shuffle (each track once per cycle, no immediate repeat across cycles), not random picks.
- Repeat all (default) / Repeat one.

## 3. Track list
- A **Music** page (pause menu and Settings) listing every track in the library: source, title (CD track number or file name), length.
- Per track: **Exclude** (never plays; saved per track, keyed by source + track number or file name), **Play now**, and **Queue**.
- The queue plays before the normal order resumes. Show it with a remove button per entry and "Clear queue".
- Next / previous track keys (C is "next" today; add a "previous" key) and a "now playing" line on the page and the F3 HUD.

## 4. Tests
- Batch: a fake library (generated tones written to a temp folder, plus a fake CD track list, no game data) checks the following:
  - Shuffle plays every non-excluded track exactly once per cycle.
  - Excluded tracks never play.
  - The queue plays first and in order.
  - Toggling either source live rebuilds the library without a restart.
- Settings round-trip for the new fields (the SettingsBatch pattern), including the old `musicSource` migration.

## Acceptance
- You can mix the original and custom music, shuffle or play in order, exclude tracks, play a track now and queue tracks.
- Commit: `Step 21: music jukebox`.
