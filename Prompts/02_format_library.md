# Step 02 — Quarantine.Formats library

Read `CLAUDE.md`, `docs/FORMATS.md`, and `docs/PROGRESS.md` first.

Build `src/Quarantine.Formats` (netstandard2.1, no external deps beyond what Unity can load; avoid `System.Drawing`) with a parser for every format, plus tests that run against the real game data.

## Design
- Pure data in, plain C# objects out. No rendering or file-export code in this library (that goes in Explorer/Cli/Unity).
- Each parser: `static X Read(Stream s)` plus `static X Load(string path)`. Throw a descriptive `FormatException` (file, offset, what was expected) on bad data. Never silently clamp.
- Keep parsed structures **lossless**: retain unknown fields as raw bytes/ints with names like `Unknown0x0C` so later steps can investigate them without re-parsing.
- `GameData` class: given the root dir (default `QUARANTINE_DOS_DIR`), discovers files case-insensitively and exposes typed accessors (`GetDistricts()`, `GetSprite(name)`, `GetPalette()`…).

## Formats (priority order)
1. **Palette**: locate it (in a dedicated file, inside IMG, or hardcoded in the EXE; FORMATS.md should say which). Expose as 256 RGBA32, converting 6-bit VGA to 8-bit if needed.
2. **MAP**: width, height, `ushort[]` tiles. Decode each tile word into fields (`BlockId`, plus whatever the high bits are, e.g. rotation/flip/flags, from the Seabrook docs). Keep the raw word too.
3. **BLK**: block records: floor faces, wall segments, material/texture references, placements of street fixtures. Follow the Seabrook docs closely, and verify the record count against the max BlockId used in the matching MAP.
4. **BSP**: per-block draw-order/coplanar resolution data. Parse the structure even if Unity won't strictly need it (a z-buffer handles most ordering). It may still matter for decals and coplanar surfaces.
5. **OBJ** (or wherever "contact classes" for fixtures live, per Seabrook).
6. **SPR**: frames with width/height/offsets/indexed pixels and transparency index. Cross-check against quarantine-decode's output.
7. **IMG**: GIF with the `IMAGEX` signature. Patch the signature in memory and decode with a small embedded LZW GIF decoder (write it, or use a permissively licensed single-file one; netstandard2.1 compatible).
8. **Textures**: wherever the wall/floor textures referenced by BLK live (SPR? a texture bank?). This is critical for step 06, so find it.
9. **VOC**: Creative Voice → PCM samples + sample rate.
10. **ENC**: XOR 0x55 → text.
11. **FLI/FLC**: thin wrapper only. Conversion goes through ffmpeg in the CLI, so here just read the header (frame count, size, speed).

## Tests (`Quarantine.Formats.Tests`, xUnit)
- Use a `[SkippableFact]`-style pattern: if `QUARANTINE_DOS_DIR` is unset, tests skip with a message instead of failing.
- For **every** file of each type in the data folder: parse without exceptions, and the parsed byte count consumes the whole file (or exactly accounts for trailing data, documented).
- Cross-file invariants: every MAP BlockId < BLK record count; every BLK material ref resolves to a real texture; every SPR frame's pixel buffer = w×h.
- A golden test for at least one sprite: decode it, compute a hash of the indexed pixels, and compare to quarantine-decode's output for the same file (run their tool once to get the reference; isolate any Python in a venv inside `tools/`).

## Update docs
Promote every format in `docs/FORMATS.md` to "Verified-by-us" where the tests prove it, and record any new unknowns.

## Acceptance
- `dotnet test` passes with the data present (and skips cleanly without it).
- No format is skipped. If one can't be decoded, the test is marked skipped with a clear reason and it's listed in PROGRESS.md.
- Commit: `Step 02: format library + data-driven tests`.

Stop and report to the user before step 03 if MAP/BLK/textures aren't fully understood. Those three are the critical path for the whole port.
