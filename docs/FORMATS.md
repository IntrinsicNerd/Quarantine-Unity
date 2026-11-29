# Quarantine file formats

The spec later steps build on. Detail and citations for anything marked *Documented* are in `docs/RESEARCH.md` (§ numbers below).

**Confidence levels**
- **Verified** = we checked it against **every** file of that type in the canonical install (`C:\Games\Quarantine\Q`, patched CD v1994-09) with a structural script on 2026-11-23.
- **Documented** = a reference says so, but we haven't checked the bytes.
- **Guess** = our inference.

**Abbreviations.** SB = mattseabrook/Quarantine (MIT). QD = quarantine-decode (GPL, no code used). MW = ModdingWiki.

**Step 02 (2026-11-23):** every format below has a parser in `src/Quarantine.Formats`. **Verified** now also means a `Quarantine.Formats.Tests` test parses every real file of that type and accounts for every byte (576 tests).

## Districts and textures — **Verified** (decoded from SKIPIT.EXE, `Textures.cs`; test re-reads the EXE)
| Index | Stem | In-game name | Floor atlas | Sky | Wall banks 0–14 | Bank 15 (placements) |
|---|---|---|---|---|---|---|
| 0 | CITY | Old Kemo | FLOOR.IMG | SKY.IMG | WALL1–15 | OBJECTS.SPR |
| 1 | KCITY | Downtown Core | KFLOOR.IMG | KSKY.IMG | KWALL1–15 | KOBJECTS.SPR |
| 2 | PCITY | The Parklands | PFLOOR.IMG | PSKY.IMG | PWALL1–6, then POBJECT1–9 as banks 6–14 | POBJECT9.SPR (placements use bank 6 + Placement.Bank) |
| 3 | JCITY | The Projects | JFLOOR.IMG | JSKY.IMG | JWALL1–15 | JOBJECTS.SPR |
| 4 | WCITY | The Wharf | WFLOOR.IMG | WSKY.IMG | WWALL1–15 | WOBJECTS.SPR |
| 5 | SCITY | The Underground | SFLOOR.IMG | SKY.IMG (flat colour) | SWALL1–15 | SOBJECTS.SPR (no placements) |

- Sources: EXE tables DS:66B0 (MAP), ADAC (BLK), ADC4 (BSP), 6680 (floor), 6698 (sky), C7DC (names), and 64E8 + 64·district (banks). The `%d` in TEXTURE/DATA/ANIM/OBJ/FLOOR`%d`.DAT is this index.
- **Floor materials:** the image byte is the atlas tile (0–14). All 9,156 floor refs resolve.
- **Wall materials:** 27,381 of 27,388 resolve. Seven point at image 12 or 13 of a 12-entry bank; the exact list is asserted in WorldTests.
  - CITY slot 73 (bank 1, image 13)
  - JCITY slot 32 (bank 1, image 13)
  - JCITY slot 52 (bank 5, image 12)
- **Placements:** 3,278 of 3,292 resolve. The 14 that don't are all in CITY (see open questions).
- `KWALL.SPR` and `KWALL0.SPR` are never referenced by the EXE.
- The EXE's MAP→BLK table DS:ABA8 is exactly id−1 for all 128 IDs.

All integers are little-endian unless stated.

## Coordinates and units — **Verified** (step 04: spawn render matches the original game; code in `DistrictLayout.cs`)
- Engine: **X = east, Y = south, Z = down** (right-handed). Unity: `(x, −z, −y)` gives X = east, Y = up, Z = north, with no mirroring.
- Heading: 0 = south, 90 = east, counter-clockwise seen from above; 5,760 units per turn.
- Eye = cab origin = 20 units above the supporting floor. Horizontal FOV is 64° (`2·atan(160/256)`).

The original notes from SB (RESEARCH §3) are kept below.
- One MAP cell is 512 world units. Block-local geometry is offset by `(cellX*512, cellY*512)`.
- **Z is negative-up.** Floor Z = `20 + 4*heightByte`.
- Heading: 5760 units per full turn.
- The original engine draws a 7×7-cell neighbourhood only. We will draw the whole map.

## Palette
- There is no palette file. Each IMAGEX image has a 256-colour table at offset 0x0D, and gameplay uses the **district floor IMG's** table (Documented, SB).
- **Verified: the stored values are 8-bit.** 40 of the 43 IMAGEX files have components up to 255. For VGA, shift right by 2; for modern colour, use the values as they are. This settles the SB/QD difference: both start from the same 8-bit data.
- ZZZ files carry their own **6-bit** palette (Verified: max component is 63 in all 4).

## MAP: district tile grid (6 files) — **Verified**
| Offset | Type | Field |
|---|---|---|
| 0 | u16 | width |
| 2 | u16 | height |
| 4 | u16 × w×h | tile words, row-major |
- **Verified:** size = `4 + 2wh` for all six files, and the grids and distinct-word counts match SB:

| District | Grid | Distinct words |
|---|---:|---:|
| CITY | 73×63 | 493 |
| JCITY | 100×77 | 444 |
| KCITY | 199×63 | 749 |
| PCITY | 100×100 | 279 |
| SCITY | 120×46 | 13 |
| WCITY | 197×58 | 295 |

**Tile-word bits.**
- **Bits 0–6** = block ID (Documented). Highest ID used: 125 (KCITY).
- **Bit 7** = actor-scanner latch (Documented). **Verified: never set in any shipped MAP.** It's probably a runtime flag.
- **Bits 8–9** = material variant 0–3 (Documented). All four values occur. SCITY uses only variant 0.
- **Bits 10–15** = map marker (Documented: mine types 1–3 in KCITY). Verified KCITY counts: 211 / 65 / 42, as SB says.
  - **New: markers are not just mines.** Every district except SCITY has many marker values (up to 63). Value 60 is the most common in most districts.
  - What they mean is an open question, and they may matter for traffic and pedestrian spawns (step 08).
  - **Step 15 (Verified, `Hazards.cs`, test re-reads the EXE):** markers 1–3 index the 12-byte table at DS:5D64 (u32 callback, i16 lane selector, two radii). All three have callback **0x3C758** and selectors **0, 1, 2**. Lane positions DS:614C (6 × i16 x, y, cell-local, indexed 2·class + selector − 1): (256,256) (256,256) **(156,256) (356,256) (256,156) (256,356)**.

**Wall guns (step 15, Verified from SKIPIT.EXE, `HazardTables`).** DS:60E8 + 20·district holds 4 i16 block IDs; the index (slot 0–3) picks the edge.
| District | Gun block IDs (slot 0, 1, 2, 3) |
|---|---|
| CITY | 29, 30, 31, 32 |
| KCITY | 102, 103, 104, 105 |
| PCITY | 20, 21, 22, 23 |
| JCITY | 29, 30, 31, 32 |
| WCITY | 29, 30, 31, 32 |
| SCITY | 256 ×4 (no 7-bit block ID can match: no guns) |
- Edge offsets per slot (cell-local x, y, facing heading in degrees, 0 = south): (32, 256, 90) west edge facing east, (480, 256, 270), (256, 32, 0), (256, 480, 180). These are code constants, not a DS table; taken from SB `Qwebgpu/district-hazards.js:33` (MIT). **Documented** (not re-read from the code bytes).
- **Mine damage:** `ENEMY.ENC` word 198 + 10·district (SB `district-worker.js:238`): CITY 40, KCITY 30, PCITY 40, JCITY 50, WCITY 60, SCITY 8. SB's cab starts with 400 health (`driving.js:26`, unverified by us), so we take damage/400 as the percent.

**MAP → BLK mapping.**
- Rule: block ID N → BLK slot N−1. ID 0 = empty (Documented, SB).
- **Verified for 5 districts:** every used ID has a non-empty slot N−1. In PCITY, 106 IDs map one-to-one onto 106 non-empty slots.
  - The direct reading (slot N) fails: CITY ID 100, PCITY 41/49/116 and JCITY 85/112 would land on empty slots.
- **Exception: SCITY ID 19.** It's used by 4 cells, but SCITY has only slots 0–10 filled. The EXE table is plain id−1, so those 4 cells really have no block (probably empty in-game). Step 04 will confirm visually.

## BLK: block geometry library (6 files) — **Verified** structure; field meanings Documented
`Blk.cs` parses every record losslessly (raw bytes kept, unknowns named `Unknown0x..`). For every non-empty slot, floors + wall material counts (sectioned walls take one per repeat) fill exactly n2/16 pairs, which confirms the 4-variant material layout.
| Offset | Type | Field |
|---|---|---|
| 0 | u16 | version = 1 |
| 2 | u16 | slot count = 128 |
| 4 + 8i | 4 × u16 | n0 floors, n1 walls, n2 material pairs, n3 placements |
| 0x404 | | slot payloads in order: `18·n0 + 18·n1 + 2·n2 + 12·n3` bytes each |
- **Verified (all 6):** version is 1, there are 128 slots, the payload sums consume the file exactly, and `n2 % 16 == 0` for every slot.
- Empty slots per file: CITY 27, JCITY 16, KCITY 0, PCITY 22, SCITY 117, WCITY 45.
- Record layouts (Documented, RESEARCH §5):
  - Floor (18 bytes): scale, orientation, height byte, ≤4 vertices × (x, y) ×32.
  - Wall run (18 bytes): repeats, dx/dy, span, start, base Z, selector.
  - Material pair: bank, image. Only the first quarter of the pairs is used, as 4 variants.
  - Placement (12 bytes): x, y, z, bank, image, scale/64.
- Wall flags come from `TEXTURE%d.DAT`.

## BSP: precomputed split trees (6 files) — **Verified** structure; 4 of 6 files are stale
- The game *writes* this at load time from BLK (SB), so the shipped files are build output.
- Recursive stream: u8 splitter ordinal, big-endian i32 plane (item type 0 = wall: 4 ints; 2 = floor: 1 int), one ±1 side byte per remaining item, then the children.
- **KCITY and SCITY** decode exactly against their BLKs.
- **CITY, JCITY, PCITY and WCITY diverge** (CITY slot 55, JCITY 126, PCITY 114, WCITY 126). They contain side bytes the EXE's builder can't write, so they came from older BLKs. `Bsp.cs` reports the divergence point instead of throwing.
- Not needed in Unity: the depth buffer replaces it, and the game rebuilds it anyway.

## SPR: image bank (366 files) — **Verified**
| Offset | Type | Field |
|---|---|---|
| 0 | u8 | count N |
| 1 + 2i | u8, u8 | width, height of entry i |
| 1 + 2N | bytes | the pixels of each entry, `w*h` palette indices each, back to back |
- **Verified:** size = `1 + 2N + Σ w·h` for **all 366** files. There are no zero-size entries.
- **Verified:** all 83 files of 49,177 bytes are wall banks of 12 × 64×64.
- **Golden check:** our WALL1.SPR decode (with the FLOOR.IMG palette) is RGB-identical to quarantine-decode's `spr2ppm` output. `tools/make_golden.ps1` builds and runs it locally, and only the SHA-256 is stored.
- Pixel order (`SprFile.KnownLayout`):
  - **Linear:** wall banks, *OBJECTS, CITYOBJ, BLAMMOG, CITYGUN, ETRACERS, FONT (from SB's code).
  - **Planar** (4 VGA planes, `w/4` bytes per row): COPYFONT, SAVEFONT, ASKFONT, OPTIONC, WAYP2, MAPICONS, WHEELSPR.
  - **Unknown:** the other 266, including BODA* (vehicles) and PED* (pedestrians). Step 03's Explorer decides by eye.
  - **Step 17 (checked by eye and against the reference shots):** `BODA*` planar (passenger figure, `docs/TRAFFIC.md`); `FONT2` planar (4×5 glyphs, char − 32, green ink 34: the dash's "FOR HIRE" in image0001-raw); `WAYP2` planar (0-7 lit arrows, 8-15 the dim arrows that CAB.IMG already contains at the same spots, 16-20 REPAIR / PICK UP / WEAPON / EXIT / DROP OFF, 21 '.', 22-31 the blue digits, index 116, of the dash's "00.00KM"); `FONT` linear byte masks, 96 proportional glyphs 7 rows tall for chars 32-127, mask values 35-43 (all drawn as ink by us).
- **New: `GUN1.NEW` (179 bytes) is an SPR-format file.** It's 1 entry of 11×16, and `1+2+176 = 179`. (Verified)

## IMG: full-screen picture (48 files) — **Verified**
- 43 files: GIF87a with the signature replaced by `IMAGEX`.
  - Width and height at 0x06/0x08 are 320×200 in all 43.
  - Flags at 0x0A & 0x87 = 0x87 in all 43, i.e. a global 256-colour table at 0x0D.
  - Then come standard GIF blocks and LZW. Our own decoder in `Img.cs` reads them.
  - **Verified:** all 43 are identical in structure: one 320×200 image at 0,0, no extensions, no local table, not interlaced, LZW min code size 8, and every stream ends with the end code, with nothing after the trailer.
- 5 files, `MISSIL0-4.IMG`, are **text**, not images. They're colon/comma-separated integers, e.g. `:` `,60` `,41,41,24,24` `,500,10`. Their meaning is decoded in `docs/DECOMP_LOG.md` "mission scripting": one record per special job (target box, pay, target vehicles).
- Floor atlases (`*FLOOR.IMG`): 5×3 tiles of 64×64 (Documented).

## DAT: small data and config files (43) — **Verified** (all 43 parse and round-trip byte-exact), meanings Documented
- The text files are strict CRLF ASCII. TEXTURE files carry a bit-legend trailer (the files disagree on how they number the bits). We follow 1 = transparent, 2 = double-sided, 4 = animated, 8 = non-solid, as SB does.
- BAY: bytes +12..+35 are always zero, and +36 is an i32 from 1 to 19 (meaning unknown).
| Files | Format (verified) | Meaning (Documented, RESEARCH §9) |
|---|---|---|
| `TEXTURE0-5` | 12 hex digits per line, CRLF | wall flags by bank/image: transparent, back-face, animated, non-solid |
| `FLOOR0-5` | 15 digits + CRLF | floor attributes, meaning unknown |
| `DATA0-5` | text, 88 bytes. Line 1: `:r:g:b  Depth Shade RGB` (fractions) | depth-shade colour |
| `ANIM0-5` | `sNN:bank,image:...` | animated wall textures |
| `OBJ0-5` | one line of digits, then `EOF` and comments | placement interaction class |
| `COLLDAT`, `TRIGDAT` | `,`-prefixed decimal lists, CRLF. **640 values = 5 district pages of 128, not 6**: district 5 (SCITY) has no page | COLLDAT = road-piece type per BlockId, **Verified** (step 08, `Traffic.cs`): see the table below. TRIGDAT unknown |

**COLLDAT road pieces** (decoded from real neighbour connectivity across all 5 districts; shares in brackets):
- 1 = straight along Y (N–S), 2 = straight along X (E–W).
- 3 = crossing.
- Corners: 4 = E+S (82%), 5 = S+W (77%), 6 = N+E (75%), 7 = N+W (81%).
- T-junctions: 8 = N+S+W (90%), 9 = N+E+W (82%), 10 = N+E+S (87%), 11 = E+S+W (84%).
- 12 = open ground, 13 = buildings. 0 and 14–17 = not road (14 is parkland in PCITY).
- The leftover shares are mostly corners or Ts inside double-width roads, which link on all four sides.
- **Caveat:** the 1/2 axis is reliable only for blocks 1–23. Some district-specific blocks contradict it: WCITY block 69 is marked 1 but runs E–W in 77 of 82 cells, and CITY blocks 54–66 mix 1 and 2 in a fine grid.
| `BAY0-4` | binary 40-byte records (BAY0 first record: type 1, district 0, i32 x = 96,512, i32 y = 26,368) | garage/shop map positions |
| `CONFIG` 1 byte (`05`), `INPUT` 2 bytes (`K\n`), `SOUND` 2 bytes | install settings | |
| `CD`, `CDTYPE`, `NORMAL` | written by the installer: `D:\`, `01 00`, `C:\Q ` | CD drive, install type, install path |

## ENC: game text and tables (10) — **Verified** encoding
- `FARE.ENC`, `FARE0-4.ENC`: **XOR 0x55** on every byte, which gives CRLF text (`/ SPEAKER` lines plus quoted lines). Fully printable after decoding.
- **Blocks (Verified, step 17, `Fares.cs`, `FareTests`):** each block is a `/ NAME` header line followed by quoted lines (`"TEXT",`, sometimes with leading or trailing spaces). FARE.ENC has **80 blocks, all of exactly 6 lines** (the original picks `rand % 80 + 1`, from decomp). FARE0-4 have 14/14/18/22/16 = **84 blocks**; two FARE1 blocks have 5 and 7 lines.
- **Story vs. ambient fares (Verified):** every one of the 84 FARE0-4 blocks starts its first line with **two hex digits** (`70`, `31`, `B3`, `5A`, …), and none of the 80 FARE.ENC blocks does. The decomp reads those digits as job kind + `MISSIL%d.IMG` record (from decomp, unverified). So: **ambient fares = FARE.ENC blocks without a hex job code** (all 80); story/mission fares = FARE0-4. Free Roam uses only the ambient set.
- **Line roles (Verified 2026-11-29, `draw_city_map_status_panel` 0x523AC, DECOMP_LOG follow-up 3 ▸ 5):** 0 the request for a ride (the offer), 1 the reply when refused (N), 2 the reply when accepted, 3 shown when the map is opened mid-ride, 4 thanks on arrival, 5 the angry late arrival. The map's status panel types the line at (52, 5). Free Roam shows 0 on pick-up and 4 on arrival (5 when the fare timer is on and you're late).
- The text is never stored in the repo, not even in tests: tests compare lines with an independent XOR decode of the same file and log only file, block and line indices.
- `PW.ENC`: decodes as u16 records XOR 0x5555 (Documented). Copy protection, not needed.
- **`BSTOCK.ENC` and `ENEMY.ENC` are *not* XOR-encoded.** They're plain binary u16 tables (e.g. `01 00 01 00 …`). XOR 0x55 turns them into a "TUTU" pattern, which is clearly wrong. This matches Qwebgpu reading ENEMY.ENC directly. (Verified)
- `GAME.ENC`: 366 bytes = 183 **plain u16** words (not XOR). **Verified in the bytes:** word 0 = 10, words 173-177 = 20/15/15/30/40 and 178-182 = 70/140/55/90/100 (districts CITY…WCITY). The decomp names them start cash, fare rate per cell and fare time factor (from decomp, unverified); the shop-like tables at words 5-172 are unknown. `FareRules` reads them.

## VOC: sound effects (38) — **Verified**
- Every file is exactly one type-1 block (codec 0, 8-bit unsigned mono) plus a terminator, with no trailing bytes. Header version 0x010A, data offset 0x1A.
- Sample rates seen: 8,000, 10,989, 11,111 (most files) and 22,222 Hz.

## FLI: animations (3) — **Verified**
- Standard Autodesk FLI: magic 0xAF11, 320×200×8, speed 5.
- The size field equals the file size, and frame 0 has magic 0xF1FA.
- Frames: TITLE 30, INTRO 258, END 201 (matches SB).
- Each file has exactly one extra frame after the declared ones: the standard FLI loop-back ("ring") frame. That's SB's "uncovered bytes". With it counted, the frames account for every byte.
- ffmpeg decodes this format.
- **Chunks (step 28, `FliDecoder.cs`, Verified):** all three files use only COLOR_64 (type 11) and BYTE_RUN (15) in frame 0, then DELTA_FLI (12) per frame (TITLE 30, INTRO 258, END 200; one END frame has no chunks). No COLOR_256, BLACK, COPY, DELTA_FLC or PSTAMP. The decoder also handles those from the Autodesk layout; they are checked only on a hand-built FLC.
- **ffmpeg check:** every frame of all three files, ring frame included (31/259/202), matches ffmpeg 7.1's flic decoder output (`-fps_mode passthrough -pix_fmt rgb24`) pixel for pixel, palette included. `FliDecoderTests` keeps SHA-256 prefixes of the first and last declared frames.
- **Speed:** the header says 5 (1/70 s = 14.3 fps by the Autodesk spec), but the EXE's player (`0x4B5A0`) waits speed·18/60 = 1 tick of its 18 Hz timer, so the game plays them at about 18 fps. The port uses the EXE's rule.

## Cutscenes (step 28) — **Verified** (decompile + bytes), timings Likely
Read at run time by `StoryScript` (in `FliDecoder.cs`) and played by `Cutscene.cs`. SKIPIT.EXE data pointers are DS offsets; file offset = 0x7D600 + DS.
- **Intro** (game_main's title loop, after TITLE.FLI): `show_story_stills(0)` shows DS:64BC[0..4) = DRAKESS4, DRAKESS2, DRAKESS3, DRAKESS6 (ranges at DS:64D8: mode 0 = 0..4, mode 1 = 4..7), each faded in, held 2 × 19 ticks, faded out; a key skips the rest. Then `scroll_intro_or_ending_text(0)` plays INTRO.FLI (with CD audio) and scrolls the opening text (DS:B540, 2,036 chars) over its last frame.
- **Ending** (`play_ending` 0x10918): END.FLI; `show_story_stills(1)` = ENDSS2, ENDSS3, ENDSS4 (the last one stays: no hold, no fade out); the ending text (DS:BD35, 502 chars) scrolls over ENDSS4; then CRED1–4 (names at DS:3C24), each faded in, held 300 retraces (4.3 s at 70 Hz), faded out. In the original only the intro can be skipped.
- **The scroll** (`draw_story_scroll_window` 0x4A104, `draw_story_glyph_mask` 0x49FD0): FONT.SPR, 13 lines of 8 px from y = 10 − (step & 7), each line centred on x = 160 − width/2. Text is not drawn in a colour: glyph pixels remap the picture under them through 4 tables built from its palette (colour + 40 − 11k per 6-bit channel, clamped, nearest entry); k = 0 in the middle, 1–3 in bands at the window's top and bottom (y < 10/14/18, > 0x6E/0x6A/0x66), nothing outside y 6..0x72. One pixel per 3 ticks (6 px/s). It ends once the text's end has been in view for more than 0x6E (intro) or 0x28 (ending) steps.
- **Timer:** the counter the stills and scroll use counts 18 ticks to a second (`0x30888` wraps it at 0x12 into seconds, minutes). Fades step 9 of 63 per retrace (DS:8C56), about 0.1 s.
- The intro AVIs (`BQUAR1DK.AVI`/`BQUAR2DK.AVI`, Duck TrueMotion) are not used: they are played by the external Duck player, and Unity can't decode them.

## ZZZ: city map screens (4) — **Verified** palette
- 768-byte 6-bit palette, then LZSS (Documented: 11-bit distance; RESEARCH §16).
- **Verified:** each decodes to exactly 64,000 bytes (320×200), using all its input.
- **Verified (step 16, `CityMap.cs`, `MapTests`):** KEMOMAP1–4 are the top-left, top-right, bottom-left and bottom-right quadrants of the 640×400 map, and all four palettes are byte-identical. Rows 0–39 of the left half are the map screen's bottom panel (money, current location, dist/fare/time, legend), not map.

## City map: district → map transform — **Verified** (step 16)
- **EXE tables (SKIPIT.EXE DS, addresses from SB dos-assets.js, values read from the bytes):** scale X/Y = 1 (C700/C704), divisor X/Y = 256 (C708/C70C), per-district i16 offset pairs at C710+4d: CITY (253,85), KCITY (98,205), PCITY (396,30), JCITY (57,90), WCITY (96,282), SCITY (0,0) = not on the map. So `map px = engine/256 + offset`: one 512-unit cell = 2 map pixels.
- **Highlight colours:** C730+4d holds each district's 6-entry palette range on the map (CITY 230–236, KCITY 224–230, PCITY 236–242, JCITY 242–248, WCITY 248–254); C744 holds 18 u16 6-bit values that replace the current district's range (the lighter colours of the current district in image0007). There are only 5 entries: C744 is where a 6th would start.
- **BAY%d.DAT x/y are city-wide:** `local = BAY − offset·256`. All 116 bays (5 files) land inside their district's grid exactly on a cell corner (x, y multiples of 512), with the district field equal to the file number. 99 are within one cell of a COLLDAT road (PCITY only 10 of 23: parkland).
- **Fit against the art:** sliding each district's COLLDAT road cells over the map's black (index 0) pixels, scored as P(black | road) − P(black | not road), gives one clear peak per district. Peak offset from the raw EXE offset, and its score (vs the score at the raw offset):

  | District | Peak | Score | At raw EXE offset | At a uniform (4,4) |
  |---|---|---|---|---|
  | CITY | (4,4) | 0.709 | 0.008 | 0.709 |
  | KCITY | (4,4) | 0.703 | 0.024 | 0.703 |
  | PCITY | (4,4) | 0.813 | −0.081 | 0.813 |
  | JCITY | (6,3) | 0.859 | −0.092 | 0.414 |
  | WCITY | (3,4) | 0.611 | −0.110 | 0.608 |
- The common (4,4) is the EXE's drawing convention: it puts the 8×5 cab icon's top-left at the raw position, so the icon centre lands on the road. **Residual** against that convention: 0 px for CITY/KCITY/PCITY, (+2,−1) px for JCITY, (−1,0) px for WCITY (one map pixel = half a cell), so the original's JCITY marker is about a cell off. We use the fitted offsets (`MapDisplay.RoadFit`). Road overlays checked by eye: the road cells sit on the drawn black streets in all five districts.

## KPG: garage animations (4) — **Verified** header
- u16 1, u16 33, then exactly 32 u16-length-prefixed LZSS blocks per file. **Verified:** they account for the whole file. Not needed.

## GAM: save slots (5) — **Verified** empty form
- An empty slot is 16 bytes: `0NO GAME SAVED\r\n`.
- **An occupied slot** (decoded 2026-11-28, `write_save_slot` `0x479B0`; DECOMP_LOG "follow-up 8–11") is `'1'`, a 40-byte description, then 104 memory blocks listed at `DS:AFA0` (6,962 bytes, including the whole 6,200-byte actor pool): **7,003 bytes**. Not checked against a real save yet.

## SET (`JUNK.SET`, 62,998 bytes) — unknown, and unused by the game
No program in the install reads it; only the CD's `INSTALL.EXE` copies it (DECOMP_LOG 2026-11-27). Its structure stays unknown.
- Binary. It starts with what look like u16 tuples (`80 00 05 00 00 00 08 00 50 00 …`). No reference decodes it. Open question.

## Executables and drivers — not parsed
- `SKIPIT.EXE`: the game, a Watcom LE executable; same SHA-256 as SB's build. Also `SETUP.EXE` and `DOS4GW.EXE` (patched).
- `HMIDET.386`, `HMIDRV.386`, `SOUND.DRV` (an MZ executable): HMI sound drivers.
- `Q.BAT`, `QVIDAUD.BAT`, `QVIDEO.BAT`: launchers written by the installer.

## AVI (CD only, 2) — Documented
- Duck TrueMotion 1, 320×184. Intro and outro videos. Out of scope.

## Weapon sprites and sounds (step 18) — identified by eye
Checked by eye in renders kept outside the repo (scratchpad), with both the linear and the planar decode of each bank. Nothing here is decoded from the EXE: which bank and sound each weapon really uses is not confirmed. "Used for" is what the step 18 sandbox does with it.

| File | Layout | What it shows | Used for |
|---|---|---|---|
| `UZISPR.SPR` | linear | 0–2: a right hand holding an uzi (68×68, three poses); 3–5: the uzi's front with a muzzle flash. **Verified in the bytes:** 3/4/5 overlay frame 0 at (+54,−3)/(+53,−7)/(+54,−4), where 204–227 of their pixels equal frame 0's exactly. | the cockpit uzi (CockpitOverlay) |
| `UZISPR2.SPR` | **planar** | a bare forearm reaching across a dashboard (84×44, 6 frames). The dashboard bits do **not** match CAB.IMG at any offset (best 3.9 % of pixels). | not used (open question 10) |
| `GUN1.NEW` | SPR (1 frame) | an 11×16 yellow/orange flame blob | hood gun and uzi bullets |
| `CITYGUN.SPR` | linear | one 25×44 grey pole turret (what Seabrook draws for wall guns), not a cab hood gun | not used (open question 9/10) |
| `MFLASH.SPR` | linear | 16 muzzle-flash shapes pointing round a full turn | hood gun muzzle flash (as 16 views) |
| `MISSILE1.SPR` | linear | 0: a small missile nose-on; 1–8: orange fireballs | not used |
| `MISSILE2.SPR` | linear | 16 views of a missile with a burning tail, a full turn round (frame 0 nose-on, 4 and 12 side-on, 8 tail-on). **Byte-identical to `EMISSILE.SPR`.** | player and hostile missiles |
| `MISSILE3.SPR` | linear | 0–5 fireballs with a smoke trail; 6 a 64×9 streak; 7–12 small yellow sparks | not used |
| `PLASMA1.SPR` | linear | 7 frames of an orange/yellow plasma burst | plasma impact |
| `PLASMA2.SPR` | linear | 0–2 small flames, 3–6 a big yellow flame burst | not used |
| `PLASMA3.SPR` | linear | 3 views of a grey canister/shell | not used |
| `PLASMA4.SPR` | linear | a green orb growing (8, 16, 20 px) | plasma bolt |
| `EPLASMA.SPR` | linear | 0–6 fireballs, 7 a grey bomb with a red tip, 8 a small green orb | not used (enemy plasma; no enemy plasma weapon is decoded) |
| `FIRE.SPR` | linear | 0–6 upright flames (≈28×28), 7–14 sideways flame jets (51×29) | flamethrower (0–6) |
| `MINE1.SPR` | linear | flat disc, 3 frames | map mines (step 15) |
| `MINE2.SPR` | linear | a silver orb with blue tendrils, 5 frames | not used |
| `MINE3.SPR` | linear | a green spiked star, 5 frames | the dropped (spike) mine |
| `MINE4.SPR` | linear | a wheel rolling, 20 frames (small to large) | not used (likely the roller mine) |
| `EXPLO.SPR` | linear | 13-frame explosion | blasts, destroyed cars, guns, blimps |
| `CWICON1–4.SPR` | **planar** | weapons-shop icons (84×37) with their names: PUNISHER, BANSHEE, SHOCKER, MR. MULCH, FIRE BELCHER, CHARBROILER, CAN MAN, MORTARS, REAPER, OBLITERATER, SNAKEBITE, WIDE N'SHRIEK, DEVASTATER, BACKSTABBER, BUMPER CHARGE, THRASHER, FISSION BOY, HOOD GUNS 22 CAL, HOOD GUNS + UZI 33 CAL / 50 CAL, GROUND ROUND (each with a rack/ammo icon: 20 MM / 60 MM / SHOTGUN SHELLS, 10A / FISSION CELLS, NAPALM GELLS, MAXI FUEL, 2 CYCLE FUEL, .22/.33/.50 CAL BULLETS) | not used; they name the shop's weapons |

Sounds: `HOODGUN.VOC` (hood gun, uzi, missile launch: our pick), `FLAMTHRO.VOC` (flamethrower), `FUSION.VOC` (plasma: our pick by name), `EXPLO1/2.VOC` (blasts). Several VOC names match shop items (`PUNISHER`, `SHOCKER`, `CANMAN`, `FIREBELC`, `THRASHER`/`THRASHIT`, `DEVASTAT`, `SPINNER`), so each shop weapon probably has its own sound; unused for now. Not found in the data: any player tracer sprite (we use GUN1.NEW), a hood-gun sprite mounted on the cab, or which sound the missile launch uses.

## Open questions
- **Parked-car heading table `DS:42B2` (SKIPIT.EXE, 2026-11-26):** marker 34 reads its heading from this table by the cell's COLLDAT class: class 1 → 270, class 2 → 0. By our naming class 1 is a N–S straight, but heading 270 is along −x. So either parked cars face across the road, or the class-to-axis naming differs for this table. The port faces parked cars along the lane. Check by eye in the original (see DECOMP_LOG "marker scan").
0. **CITY placements overrun OBJECTS.SPR.** CITY.BLK placements use images 0–48, but OBJECTS.SPR has 23 entries, so 14 of 539 don't resolve: slots 0, 1, 3, 9, 10, 15, 16, 19, 21, 78, 79 and 80, images 23/26/43/48, all in cells the MAP uses.
   - CITYOBJ.SPR has 14 entries (19 in the DOS release), so it doesn't explain them.
   - `KOBJECTS.SPR` has exactly 49 entries. Maybe a coincidence, maybe the real bank.
   - Settle visually in step 04 by comparing with the running game.
   - **Step 20 (2026-11-27):** far more common than the count suggests. Slots 0 and 1 (images 48 and 43) are used by **328 and 414 CITY cells**, so the missing sprites were magenta squares all over Old Kemo. KOBJECTS frames 23/26/43/48 are a crate, a narrow box, a framed sign or grate, and a flat 36×7 light glow: plausible street furniture, not proof. Seabrook's renderer skips images a bank doesn't have; **we now do the same** (the debug-tiles import still shows magenta). Where to look in the original: slot 0 cells (11,4), (23,4), (23,5) near local (352,480); slot 1 cells (1,5), (2,5), (3,5) near local (96,64). `OpenQuestionTests` prints the full list.
0b. **Wall images 12/13 in 12-entry banks** (7 refs). TEXTURE%d.DAT uses 14 columns per bank, so the engine may allow 14 images per bank. What does the game draw there?
   - **Step 20:** not drawn any more (as Seabrook; the wall keeps its collider). Where to look: CITY slot 73 cells (44,7), (33,31), (38,33) (variant 1) and (42,10), (37,31), (35,33) (variant 2); JCITY slot 52 cells (71,33), (75,35), (14,36). JCITY slot 32's bad material is in variant 1, which no cell uses.
1. **SCITY block ID 19** is used by 4 cells, but SCITY has only BLK slots 0–10, and the EXE table doesn't remap it. Probably empty cells; check visually in step 04.
   - **Step 20:** the cells are (22,22), (21,24), (20,30) and (21,30). Still to check in the original. SCITY also has no COLLDAT page, so no traffic or pedestrians there: also still to confirm against the original (does the Underground have any?).
1b. **Sky panorama scroll rate.** We wrap the 320-pixel panorama once around 360° of heading (as Seabrook) and place it vertically by the DOS projection (horizon mid-screen, top row at slope 100/256). **Decoded 2026-11-28 (DECOMP_LOG "follow-up 8–11"):** `draw_district_sky` (`0x3932C`) offsets the panorama by `(6000 − (heading & 0xFFF0)/18) mod 80` bytes of the planar buffer, so it moves in 4-pixel steps and **repeats every 90° (4 times per turn)**, not once per 360° as we drew it. The heading offset is 0. **Ported 2026-11-28** (`SkyPanorama.shader`: screen-space, smooth scroll; the scroll direction is Likely).
1c. **Depth shading** blends continuously toward the DATA%d.DAT colour; DOS snaps each blended colour to the nearest palette entry (0x34094). **Decoded 2026-11-28:** the snap is a 3-d tree range search (±10 per channel, smallest squared distance among the visited nodes, `0x35BFC`). It agrees with a plain nearest-entry search whenever an entry lies within ±10 per channel. The band table and weights are read from SKIPIT.EXE and verified (DistrictRender).
2. **MAP bits 10–15** take many values (up to 63) in five districts, not just mines 1–3. What are they? Possibly spawn points for pedestrians, traffic or fares. This matters for steps 08–09.
3. MAP bit 7 is never set on disk. Confirm it's runtime-only.
4. The undocumented ¾ of the BLK material-pair bytes, and other unknown record bytes (RESEARCH §21.3).
5. The layout of 266 SPR banks (BODA, PED, fonts, icons) isn't known. The Explorer will show both decodes so it can be decided by eye.
5b. COLLDAT/TRIGDAT have no page for district 5 (SCITY). Does the game read past the end, or does SCITY have no lanes? (For now, our port gives SCITY no traffic.)
5c. COLLDAT 1/2 (straight axis) contradicts the real road direction for some district-specific blocks (WCITY 69, CITY 54–66). The lane graph links two road cells if either one asks for it, so these still connect.
6. `MISSIL*.IMG` text fields, `JUNK.SET`, `GAME.ENC`, `TRIGDAT.DAT`, and the `FLOOR%d.DAT` values.
7. The DOS (Dec 1994) release has a different `CITY.MAP` (one byte), `CITYGUN.SPR` and `CITYOBJ.SPR` (docs/DATA_SOURCES.md). We use the CD files.
8. CLAUDE.md says Seabrook's repo is Apache-2.0, but its LICENSE says **MIT**.
9. **Hazard sprites (step 15).** SB's renderer draws the mine from `CITYOBJ.SPR` frame 12, the blast from `BLAMMOG.SPR` 12–23 and the gun from `CITYGUN.SPR` frame 0 (`district-worker.js:265`), not `MINE*.SPR`/`TARGSPR2.SPR`. `MINE1.SPR` frames look like the same flat disc as CITYOBJ 12. Which banks the DOS game really uses for wall guns is unconfirmed (we use TARGSPR2, see TRAFFIC.md).
10. **Weapons (step 18).** Which bank and sound each cab weapon uses is unconfirmed: the identifications above are by eye. The shop (CWICON) names ~20 weapons; the prompt's list (hood gun, uzi, missiles, plasma, flamethrower, mines) maps onto them only loosely (hood guns + uzi = the 22/33/50 cal items; plasma = Shocker or Fission Boy?). Where the original draws the cockpit uzi (and what `UZISPR2`'s arm-over-a-dash, which matches no part of CAB.IMG, belongs to) is unknown. No hood-gun sprite on the cab was found (`CITYGUN.SPR` is a pole turret).

27. **Special jobs: the data disagrees with DECOMP_LOG** (step 27, checked on the CD files):
   - **Job kinds 10–13 do ship.** DECOMP_LOG says kinds 2, 4 and 10–13 appear in no shipped file, but the offer codes in FARE2.ENC are B3, D4, C5 (MINNOWS kind 11, ZOO kind 13, ZOMBIE kind 12), FARE3.ENC has A9 (FOOTBALL PLAYERS, kind 10) and FARE4.ENC has B6 (PAMPHLETS, kind 11). Records are hex too (FARE3 `5A` = record 10). Kind 11 is the decoded box drop; 10, 12 and 13 (fixed droppers / a pedestrian crowd in DECOMP_LOG) play as kill jobs in our port, a stand-in. **Code side answered (2026-11-28, DECOMP_LOG "follow-up 6–7"):** kind 10 = a dropper at (0x3B00, 0x5E40), 30 kills, up to 50 thugs; kind 13 = a dropper at (0x9700, 0xA620), **40** kills, up to 60; kind 12 = a crowd of up to 50 counted walkers at the destination, 30 kills. So our stand-in's 30 is wrong for kind 13.
   - **A/B pairing is by position, not name.** Two B blocks are labelled "A" (FARE0 TELECOM GADGET, FARE2 RING O TREES) and one pair is "HOVER BOY 2A"/"2B".
   - **FARE1.ENC's second block has 5 quoted lines and its third 7**; every other block has 6. We fall back to the A text for a missing line.
   - The kind-9 lump grid at DS:C6C2 reads as 15 (x, y) pairs from index 1 (5 × 3, 512 apart), plus (0x4700, 0x2B00): Likely.
28. **Cutscene details (step 28):**
   - **FONT.SPR ink:** glyph pixels hold 0 and 0x23 plus 0x25–0x2B. The scroll's glyph test (`0x49FD0`) only takes `'#'` (0x23); `MaskFont` (fare screen) treats every non-zero pixel as ink. The scroll follows the EXE. Which the fare screen's own text routine does is not checked.
   - **Brightening search:** `find_palette_color_in_range(r, g, b, 10)` (`0x35BFC`, decoded 2026-11-28) is a 3-d tree search that keeps the smallest squared distance among entries within ±10 on their split axis; we take the nearest palette entry by squared distance. That is the same result whenever such an entry exists (Likely nearly always).
   - **IMG palettes in the DAC:** we assume load_indexed_img loads the 8-bit GIF table as value >> 2 (Likely; the ENDSS4 tables are built from that).
30. **Turbo key: N (reference card) vs Tab (decomp).** **Answered 2026-11-28 (follow-up 2 ▸ 10, Verified):** `handle_driving_action_keys` reads Tab (key byte DS:11467) for nitro and never reads N while driving; N (DS:11489) is only the map screen's "decline". So the card is wrong for this EXE. The port still binds both (harmless).
31. **Manual facts not yet decoded (2026-11-28):** **Mostly answered by follow-up 2 (DECOMP_LOG):** the battery (item 1: only parkland classes 14/15 drain it, 1 per second; flat there costs 1 integrity point per 1/3 s; it recharges elsewhere and at every shop); the side arm (item 5/6: the 33 and 50 cal headlight guns, row 5 items 2–3); the drive-by screen has no aim (item 6); the special ammo is the 3 digits at (104, 11) (item 7). Still Unknown: the Uzi's hit and which rounds it spends.
32. **Ticker message numbers.** **Answered 2026-11-28 (follow-up 2 ▸ 4, Verified):** message n is entry n (`0x2FC04` reads `[0x87164 + 4n]`), so the clock-out call `0x2FBDC(3)` really shows MISSION COMMENCING, and TIME UP (4) is never shown, nor are 1, 2, 7, 9 and 12. Likely a slip in the original. The port now shows what the EXE shows.
33. **Weapons shop rows 4 and 5: texts vs stats.** **Answered 2026-11-28 (follow-up 2 ▸ 5, Verified):** the shop reads item text from DS:3CA4 and ammo text from DS:3D1C (`0x11548`); we had read DS:3CB8, five entries late. With DS:3CA4 every item's "MAX." line matches its GAME.ENC word 2. Rows: 0 roof cannons (20 mm rail gun, 10 gauge shotgun, 60 mm rail gun, Shocker), 1 hood weapons, 2 missiles, 3 mines, 4 power saw and bumper bombs, 5 headlight machine guns (Space). Every row name in DECOMP_LOG "shops" and "cab weapons" before this date is one row late.
