# Step 03 — Quarantine Asset Explorer (GUI) + CLI exporter

Read `CLAUDE.md`, `docs/FORMATS.md`, `docs/PROGRESS.md` first.

## Explorer (`src/Quarantine.Explorer`, WinForms, .NET 8)
A debugging tool first and an exporter second. It should make it fast to answer "what's in this file and did we decode it right?"

**Layout**
- Left: tree of game files grouped by type (from `GameData`), with a search box. On first launch, if `QUARANTINE_DOS_DIR` is unset, show a folder picker and remember the choice in a user settings file.
- Center: preview pane that changes by type:
  - **SPR**: frame strip + large zoomed view (nearest-neighbor, zoom 1–16×), frame stepper, play-animation toggle with fps slider, transparency checkerboard, palette-index tooltip on hover (show x, y, index, RGB).
  - **IMG**: image at zoom, same hover tooltip.
  - **Palette**: 16×16 swatch grid with index labels.
  - **Textures**: grid of all textures with their IDs, so BLK material refs can be matched by eye.
  - **VOC**: waveform + play/stop.
  - **ENC**: decoded text.
  - **FLI**: play via ffmpeg-decoded frames (or just "Export to MP4" + open).
  - **MAP/BLK/BSP**: placeholder for now ("see step 04").
- Right: **properties/raw panel**: parsed fields (including all `Unknown…` fields) in a property grid, plus a hex view of the selected structure with the bytes highlighted.
- Bottom: log pane showing parser warnings.

**Export menu**: export selected or all as PNG (sprites → one PNG per frame + a sheet + JSON metadata with offsets), WAV, TXT, MP4 (FLI via ffmpeg), JSON (any parsed structure). Output goes to `extracted/` by default.

## CLI (`src/Quarantine.Cli`)
Commands: `inventory` (from step 01), `export --type spr|img|voc|enc|fli|all --out extracted/`, `dump-json <file>`, `validate` (runs every parser over the whole data dir and prints a pass/fail table, like the tests, but for quick runs).

## Acceptance
- Every sprite in the game can be browsed and looks right (colors correct = palette correct; no shearing = width/stride correct).
- `Quarantine.Cli export --type all` runs without errors and the output folder is gitignored.
- Take 3–4 screenshots of the explorer showing sprites/textures and save them to `docs/screenshots/` (gitignored if they show game art) for the user to review.
- Commit: `Step 03: asset explorer GUI + CLI exporter`.
