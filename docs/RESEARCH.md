# RESEARCH: public knowledge of Quarantine (1994) formats and engine

Written for sub-task S01-T04, 2026-11-23. This file collects what other people have published. It is **not** verified against our own copy of the game data. Each claim is tagged `Documented-by-<source>` with these tags:

- **SB** = Seabrook repo (`reference/seabrook-quarantine`, local clone at commit `54833ca`, dated 2026-11-23)
- **QD** = quarantine-decode (`reference/quarantine-decode`)
- **CAM** = Camoto gamegraphics.js
- **MW** = ModdingWiki
- **CB** = Colin Bourassa's web page

Unless this file says otherwise, paths are relative to the repo root. A "SB README" citation means `reference/seabrook-quarantine/README.md:<line>`. Runtime addresses such as `0x4289C` are SKIPIT.EXE linear addresses, as SB uses them.

When our own bytes disagree with anything below, trust the bytes and record the difference in `docs/FORMATS.md` under "Open questions" (CLAUDE.md rule 2).

---

## 1. Sources

| # | Source | URL | License | Covers |
|---|---|---|---|---|
| SB | mattseabrook/Quarantine | https://github.com/mattseabrook/Quarantine | **MIT** (`reference/seabrook-quarantine/LICENSE`, "Copyright (c) 2026 Matt Seabrook"). Its vendored TrueMotion decoder `Qwebgpu/vendor/truemotion1/` is LGPL-2.1+. | Byte-identical NASM disassembly of retail `SKIPIT.EXE`. Format reference for every resource family in its README. A WebGPU browser port (`Qwebgpu/*.js`) with working MAP/BLK/BSP/SPR/IMG/FLI/ZZZ/DAT/VOC/AVI readers. Engine, driving and actor notes. |
| SB-asm | the same repo, `disassembly/SKIPIT/src/functions/**` | MIT | One file per routine. The header comment gives the address, name and evidence. |
| QD | colinbourassa/quarantine-decode | https://github.com/colinbourassa/quarantine-decode | **GPL-3.0**. Describe only, never copy. | `spr2ppm.c`: an SPR to PPM extractor that takes its palette from an IMG. Its README says it is no longer maintained and was folded into Camoto. |
| CAM | camoto-project/gamegraphicsjs | https://github.com/camoto-project/gamegraphicsjs (`formats/tls-quarantine-spr.js`) | **GPL-3.0** (package.json). Describe only. | SPR handler "Quarantine Texture Tiles", plus `img-imagex` for IMG. |
| MW | ModdingWiki: Quarantine | https://moddingwiki.shikadi.net/wiki/Quarantine (revision 10227, 2022-01-20) | wiki text | FLI = FLIC, IMG = GIF with an `IMAGEX` signature, SPR = "package of Raw VGA Images", FARE?.ENC = XOR 0x55. The level format, marked "preliminary", covers the MAP header only. |
| CB | Colin Bourassa, "Quarantine .SPR graphics file format" | https://colinbourassa.github.io/software/quarantine | page text | High-level SPR notes. The decoder was built from a xentax forum thread, and xentax is now offline. |
| — | Web searches for Quarantine II: Road Warrior RE, other reimplementations, forum threads | — | — | **Nothing found** on formats. The ZDoom "Zero's Resources" thread (https://forum.zdoom.org/viewtopic.php?p=515273) lists texture rips for Quarantine and Quarantine 2, with no format information. |

**License note.** Our CLAUDE.md (rule 3) says the Seabrook repo is Apache-2.0. The `LICENSE` file in the clone says **MIT**. Under both licenses we can port its logic if we keep attribution in `THIRD_PARTY_NOTICES.md`. The user should fix CLAUDE.md.

**Asset warning.** The Seabrook repo itself contains copyrighted game material:
- `disassembly/SKIPIT.EXE`
- `Qwebgpu/graphics/*.png`, PNG exports of game art
- `DEMO/quarant.zip`
- `PS1/Hard Rock Cab (Japan).cue`
- `Qwebgpu/MS-DOS`, a symlink to a game folder

None of these may ever be copied into this repo.

---

## 2. Game version the references describe

- **SB** targets the "September 28, 1994 retail `SKIPIT.EXE`": 572,501 bytes, SHA-256 `27039b622c990d9e56fbc3c5213137828550f3b6c4e0534a29870eec0e024ba1` (SB README:3,19). Documented-by-SB.
  - `Qwebgpu/dos-assets.js:4` refuses any SKIPIT.EXE that is not exactly 572,501 bytes. Every executable data offset in that file (`0x7D600`-based) is specific to this build.
- The SB corpus is a **CD-era retail install**:
  - It includes the AVI wrapper videos, the Duck players built 26/27 Sep 1994, and MSCDEX CD-audio routines (SB README:300-310, 678-733).
  - SB substitutes the CD audio from the PS1 *Hard Rock Cab* disc (Qwebgpu/README.md:305-322), so the CD audio itself may not have come from the DOS disc.
  - SB never states whether the install is patched. Floppy releases are not discussed.
- Version-sensitive hint: old cheat lists claim switches (`-cheater`, `-infinite`, `-nocar`, `-invince`) that do not exist in this binary. SB suggests they "may describe another release" (SB README:344-347).
- Other platform releases are separate corpora and out of scope: PS1 *Hard Rock Cab* (Japan) and Saturn *Death Throttle* (SB README:1114-1116).
- QD, CAM, MW and CB name no version.

### Expected file counts (retail corpus, Documented-by-SB README:579-593)

| Family | Files | Bytes total | Min–max |
|---|---:|---:|---:|
| SPR | 366 | 7,739,993 | 135–59,570 |
| IMG | 48 (43 IMAGEX rasters + 5 text `MISSIL*.IMG`) | 881,437 | 409–39,838 |
| DAT | 40 | 14,743 | 1–1,840 |
| VOC | 38 | 564,100 | 1,105–89,287 |
| BLK / BSP / MAP | 6 each | 456,824 / 115,718 / 103,588 | see §4 |
| KPG | 4 | 127,581 | 30,897–33,075 |
| ZZZ | 4 | 29,521 | 7,081–7,833 |
| FLI | 3 | — | — |
| AVI | 2 | — | — |
| ENC | 10 | — | — |
| executables | 6 | — | — |
| **all files** | **555** | | |

Our parsers should report counts so they can be compared with this table. They should not assert these counts.

---

## 3. Coordinates, units and engine architecture

Documented-by-SB unless marked otherwise.

**Engine and platform**
- Watcom C/C++32 code, DOS/4GW 1.6, MZ+LE executable. VGA Mode-X style 320×200, with three rotating pages (SB README:252-290, 545-553).

**World units**
- One MAP cell = **512 world units**.
- A cell centre is `(cell << 9) + 256` (SB README:869-871, 498).
- Block-local geometry is placed by adding `(cellX*512, cellY*512)` (SB README:751-752).

**Z axis: negative is up**
- Floor height = `20 + 4*signedHeightByte`.
- A wall's top edge = `baseZ - span`.
- In the structure east of spawn, a height byte of −32 gives Z = −108 for the *upper* deck. Its upper walls run from −108 to −236 (SB README:797-799, 887-895).
- The cab origin is the supporting floor minus 20 (SB README:853).

**Projection**
- `screenX = 160 + 256*side/max(depth,12)` and `screenY = 100 + 256*(height − eyeZ)/depth`.
- The horizontal FOV is about 64° (SB README:537-541).

**Heading**
- `Qwebgpu/driving.js:9` uses 5760 units per turn (`fullTurn = 5760`, `quarter = 1440`).
- The spawn heading word is in degrees and is multiplied by 16 (`driving.js:25`).
- The sine table holds 1441 words (`dos-assets.js:66`).

**Spawn**
- New Game writes district **1** = **KCITY** ("the Core").
- The player spawns at cell (135,19), world (69376, 9984, 0), heading 90° (SB README:489-498).

**Draw distance**
- DOS draws only a **7×7 neighbourhood (49 cells)** around the camera, using an offset table at `DS:0xA9BA` (SB README:903).
- It uses 16 depth-shade palette remaps, chosen through 64 depth bands (SB README:904; `district-worker.js:185-214`).
- Qwebgpu draws the whole MAP. This is the precedent for our "unlimited draw distance" goal.

**Simulation timing**
- Qwebgpu runs a fixed 35 Hz step. DOS used a measured frame-rate divisor (Qwebgpu/README.md:195-197).

---

## 4. MAP (`CITY.MAP`, `JCITY.MAP`, `KCITY.MAP`, `PCITY.MAP`, `SCITY.MAP`, `WCITY.MAP`)

**Layout.** Documented-by-SB (README:759-763; `Qwebgpu/district-worker.js:5-14`), Documented-by-MW.

| Offset | Type | Field |
|---|---|---|
| 0x00 | u16 LE | width (columns) |
| 0x02 | u16 LE | height (rows) |
| 0x04 | u16 LE × width×height | tile words, row-major. Cell (x,y) is at `4 + 2*(x + y*width)`. |

- The file size must be exactly `4 + 2*w*h`. `district-worker.js:10` rejects any other size.
- MW agrees with the header, gives no bit meanings, and marks the level format "preliminary".

### Tile-word bits (Documented-by-SB)

| Bits | Mask | Meaning | Evidence |
|---|---|---|---|
| 0–6 | `0x007F` | MAP block ID. 0 = empty cell. | `0x4044C`; `disassembly/SKIPIT/src/functions/graphics/queue_district_map_cell.asm:1-5`; JS uses `word & 127` everywhere (e.g. `Qwebgpu/district-mesh.js:70-72`, `driving.js:173`) |
| 7 | `0x0080` | Cell "latch". The actor scanner skips cells with this bit set. | `Qwebgpu/district-hazards.js:25-26` (`!(tile&128)`); `runtime/allocate_map_marker_actor.asm` header ("tests the cell latch") |
| 8–9 | `0x0300` | Material variant 0–3. Selects one of four material lists in the BLK slot. | `0x40480–0x40489` (SB README:748, 872); JS `(word>>>8)&3` |
| 10–15 | `0xFC00` | Map-marker actor type. Values 1–3 spawn mines in KCITY. | `runtime/allocate_map_marker_actor.asm` header ("Reads MAP bits 10 through 15"); `district-hazards.js:24,33` (`tile>>>10`, marker 1..3) |

- KCITY contains 211 type-1 markers, 65 type-2 and 42 type-3 (`disassembly/SKIPIT/README.md:158`).
- SB still calls the full bit assignment "open" (README:736-738).
- Example: the spawn cell word at byte 7,836 of KCITY.MAP is `0x0024`. The cell two to the east is `0x026E`, which is ID 0x6E, variant 2 (README:740-743, 887-889).

### MAP→BLK indexing rule (Documented-by-SB)

The engine does **not** index the BLK directory with the raw ID. It looks the ID up in a 128-entry pointer table in the executable:

- `0x4044F` dereferences `DS:ABA8[id]`. The floor and wall routines at `0x414C4` and `0x436C2` use the same table.
- Entry 0 is null. Entry 1 points to the first 40-byte runtime BLK descriptor at `DS:27270` (SB README:743-747).
- `Qwebgpu/dos-assets.js:37-40` rebuilds this from the EXE: `record = pointer ? (pointer - 0x27270)/40 : -1`. `district-worker.js:264` then remaps blocks with `start.blockRecords.map(...)`.
- In SB's account (README:745-746, 888-889), **ID N → zero-based BLK slot N−1**: ID 36 → record 35, ID 0x6E → record 0x6D, ID 0x61 → record 0x60.
- SB notes that "the earlier direct-index interpretation" (ID = slot) produced wrong geometry (README:894-899).
- Caveat: SB reads the table from the EXE instead of hard-coding `N−1`. The docs do not state whether every entry follows `N−1`. Our parser should use `id−1` (1-based) and validate it against rendered geometry. Reading SKIPIT.EXE is version-locked (see §2).

**High bits in the rendering path.**
- Only bits 0–6 (block) and 8–9 (variant) are used for geometry.
- Bit 7 and bits 10–15 are used only by the actor and hazard scanner. All other code paths ignore them.
- `runtime/read_current_district_cell.asm` (`0x26744`) stores the raw word, the 7-bit ID, the variant and a "block attribute" (meaning undocumented).

### Districts (Documented-by-SB README:765-772)

| Stem | Grid (w×h) | MAP bytes | BLK bytes | BSP bytes | Distinct MAP words |
|---|---:|---:|---:|---:|---:|
| CITY | 73×63 | 9,202 | 80,588 | 19,932 | 493 |
| JCITY | 100×77 | 15,404 | 147,944 | 41,877 | 444 |
| KCITY | 199×63 | 25,078 | 126,596 | 30,159 | 749 |
| PCITY | 100×100 | 20,004 | 36,648 | 7,000 | 279 |
| SCITY | 120×46 | 11,044 | 8,670 | 2,003 | 13 |
| WCITY | 197×58 | 22,856 | 56,378 | 14,747 | 295 |

- District index 0 = CITY ("Old Kemo") and 1 = KCITY ("the Core") (SB README:491-492).
- The index for the other four stems is **not documented**. SB reads the filename tables (MAP `DS:0x66B0`, BLK `DS:0xADAC`, BSP `DS:0xADC4`, floor `DS:0x6680`, sky `DS:0x6698`) and the district names (`DS:0xC7DC`) from the EXE (`dos-assets.js:34,79`).
- Numbered per-district files (`TEXTURE%d`, `DATA%d`, `ANIM%d`, `OBJ%d`, `FLOOR%d`) use the same district index.
- The floor atlases are `FLOOR.IMG`, `JFLOOR`, `KFLOOR`, `PFLOOR`, `SFLOOR` and `WFLOOR` (README:604). The Core sky is `KSKY.IMG`.
- SB gives no in-world names for the J/P/S/W districts.

---

## 5. BLK (district block geometry)

Documented-by-SB (README:774-807; `Qwebgpu/district-worker.js:16-74`; loader `0x4289C`, `disassembly/SKIPIT/src/functions/resource_io/load_city_blocks_and_build_bsp.asm`).

**Header**

| Offset | Type | Field |
|---|---|---|
| 0x00 | u16 | version, must be 1 (checked at `0x42942`) |
| 0x02 | u16 | slot count. 128 in all six files. |
| 0x04 + 8·i | 4 × u16 | n0 floors, n1 walls, n2 material pairs, n3 placements |
| 0x404 | — | slot payloads in slot order. Each slot is `18*n0 + 18*n1 + 2*n2 + 12*n3` bytes. Payload starts at 0x404 for the retail files. |

- The file must be consumed exactly (`district-worker.js:72`).
- The JS also requires `n2 % 16 == 0` (`:30`).

**Group 0: floor record (18 bytes).** Disk offsets:

| Offset | Type | Field |
|---|---|---|
| +0 | i8 | texture scale. 1 = repeat period doubled to 128 units (README:902). |
| +2 | u8 & 3 | texture orientation, as quarter turns |
| +3 | i8 | height byte. Z = `20 + 4*h`. |
| +4 | i8 | vertex count, capped at 4 |
| +6 + 3k | i8, i8, ? | vertex X, Y (scaled ×32). The third byte is unused by the JS. |

Bytes +1, +5 and anything past the vertices are undocumented (`district-worker.js:32-39`).

**Group 1: wall run (18 bytes on disk).** The loader inserts two runtime bytes after byte 0, so runtime offsets are disk offsets + 2 (README:804-807).

| Offset | Type | Field |
|---|---|---|
| +0 | i8 | repeat count |
| +2, +4 | i16 | dx, dy step per repeat |
| +6 | i16 | height span |
| +8, +10 | i16 | start X, start Y |
| +12 | i16 | base Z. Top = `baseZ − span`. |
| +14 | i16 | selector. Negative = "sectioned": one material pair per repeat, otherwise one pair for the whole run. |

Far endpoint = start + repeats·(dx,dy). Bytes +1 and +16..17 are undocumented (`district-worker.js:42-61`).

**Group 2: material pair (2 bytes).**
- Fields: byte bank (wall SPR bank 0–15), byte image index.
- Materials are numbered floors first (one each), then walls.
- **Only the first quarter of the pair bytes is used.** The JS takes `n2/2` bytes and splits them into 4 variants of `n2/16` pairs each. Variant `v` material `m` is at byte `2*(v*n2/16 + m)` (`district-worker.js:62,69`; `district-mesh.js:55-63`).
- The remaining ¾ of the group-2 data has no documented meaning. Open question.

**Group 3: placement (12 bytes).** A camera-facing sprite.

| Offset | Type | Field |
|---|---|---|
| +0, +2, +4 | i16 | local X, Y, bottom Z |
| +6 | i16 | sprite bank. For district 2 SB says this selects a bank. The Core always uses bank 15 = `KOBJECTS.SPR`. |
| +8 | u8 | image (the JS also keeps it as i16 `classImage`) |
| +10 | i16 | scale in 1/64 units. World height = `diskHeight*scale/64`. |

- Origins snap to a 32-unit grid (README:801-802, 877-883; `district-worker.js:64-67`).
- **Wording inconsistency:** README:802 says "District 2 uses the word at +6 to select a bank. The Core uses bank 15". But the Core is district **1** (README:491). Unresolved.

**Wall flags** come from `TEXTURE%d.DAT`, indexed by `bank*14 + image` (`district-worker.js:156-158`):

| Bit | Meaning |
|---|---|
| 0 | transparent texels (index 0) |
| 1 | reverse face is visible / collidable |
| 2 | animated. Recorded by the loader. |
| 3 | non-solid (no collision) |

Sources: README:753-756, 860-862, 945.

---

## 6. BSP

Documented-by-SB (README:912-934; `district-worker.js:76-149`; `0x3EF9C`, `0x3F2B0`, `0x3F008`).

- **The game writes this file.** The loader opens the BSP path in `wb` mode and emits the stream while it builds the tree from BLK geometry. The shipped `.BSP` is therefore build output that the game regenerates at load time. It is not authored data.
- Per block, the initial item list is floors in reverse record order, then walls in reverse record order. The stream is recursive:
  1. `u8` splitter ordinal into the current list. If the ordinal equals the list length, this is a leaf where "no splitter qualifies". An empty list emits nothing.
  2. The plane, as **big-endian signed i32** values. A floor writes its height, and the reader negates it. A wall writes X, Y, normalX, normalY.
  3. One `i8` per remaining item: `-1` = negative child, `+1` = positive child.
  4. The negative child, then the positive child.
- Runtime nodes are 0x24 bytes.
- SB says an exact rebuild of a retail BSP from BLK "still needs a differential test" (README:933-934).
- The JS warns that "some distributed BSPs end with different BLK records" (`district-worker.js:140-141`), so the BSP-to-BLK match can fail. Possibly version-specific.
- **For our port:** the BSP is only needed for painter ordering and coplanar tie-breaking. A Unity depth buffer can ignore it. Low priority.

---

## 7. SPR (sprite / texture banks)

Layout per SB (README:616-644; `Qwebgpu/indexed-screen.js:105-116`), QD (`spr2ppm.c`, described only), CAM and MW:

| Offset | Type | Field |
|---|---|---|
| 0 | u8 | entry count N |
| 1 + 2i | u8 | width of entry i |
| 2 + 2i | u8 | height of entry i |
| 1 + 2N | bytes | pixel payloads, back to back in directory order. Each is `width*height` bytes of palette indices. No palette is stored. |

All four sources agree on this. Sizes are limited to 255×255 and the count to 255 (CAM metadata).

**Where the sources disagree or add detail**

1. **Pixel order.** SB says the order depends on the resource family.
   - **UI and font sprites are planar.** Each entry is four consecutive VGA plane blocks with `width/4` bytes per row, and width must be a multiple of 4. The loader at `0x32D2C` expands this (`indexed-screen.js:111,121-133`; `disassembly/SKIPIT/README.md:190`).
   - **Wall and object banks are stored row-major on disk.** The game transposes them to column-major at load (`0x3305C`, `resource_io/load_column_major_sprite_bank.asm` header). Qwebgpu reads them with `planar:false` (`district-worker.js:248,267`).
   - QD contains a plane-to-linear routine but says it was "unnecessary... the pixel data was already linear" for the files it tested. MW calls the format "raw VGA images", meaning linear.
   - Conclusion: plain linear decoding is right for textures. UI and font SPRs need planar decoding.
2. **Zero-size entries.** QD skips entries whose width or height is 0 (they have no payload). SB's reader throws on width or height 0. It is unknown whether any retail file has zero-size entries. Handle them by skipping.
3. **Palette.** QD reads 768 bytes at IMG offset 0x0D and uses them as 8-bit RGB with no shift. SB shifts IMG palette components right by 2 to get 6-bit DAC values. Same source data, different scaling (see §8).
4. **Wall banks.** SB says all 83 large wall banks have the 25-byte directory `0C` + 24×`40`, which is 12 entries of 64×64 (README:641-643). Qwebgpu loads 16 wall banks per district, with names taken from the EXE at `DS:0x64E8 + district*64` (`dos-assets.js:59`).

Examples: `COPYFONT.SPR` holds 59 entries and is 3,367 bytes, `WALL1.SPR` is 12×64×64 and 49,177 bytes, `OBJECTS.SPR` holds 23 entries and is 49,919 bytes (README:632-639).

---

## 8. IMG and palette

**IMG.** Documented-by-SB (README:595-614; `indexed-screen.js:57-82`), Documented-by-MW, Documented-by-CAM (`img-imagex`).
- 43 of the 48 files are GIF87-style files with `IMAGEX` in place of `GIF87a`.
- Offsets: 0x06 width u16, 0x08 height u16 (all observed files are 320×200), 0x0A packed flags, 0x0B background index, 0x0C aspect, 0x0D global colour table (256×RGB).
- Then come extensions (`0x21`), the image descriptor (`0x2C`), and LZW sub-blocks (LSB-first, up to 12 bits, terminated by a zero-length block).
- The SB reader requires `(flags & 0x87) == 0x87`, i.e. a global table of 256 colours.
- The five `MISSIL*.IMG` files are a colon/comma text format. They are **not** images, and their fields are unknown (README:599-600).

**Floor atlases** (`*FLOOR.IMG`). 5 columns × 3 rows of 64×64 tiles. Tile `i` is at `(64*(i%5), 64*(i/5))`. The bottom 8 scanlines are outside the grid (README:604).

**Palette.** There is no separate palette file.
- The gameplay palette is the district **floor IMG's** global colour table, shifted right by 2 to 6-bit DAC values (README:550, 818-821; `disassembly/SKIPIT/README.md:189`).
- QD instead uses the palette at IMG offset 0x0D with 8-bit components (it suggests "the companion .IMG").
- The sky IMG's palette is decoded separately. The sky is the upper 320×100 of the sky image (README:819).
- Depth shading: the first line of `DATA%d.DAT` gives the shade-target RGB. Sixteen remaps are built (`0x34094`).
- ZZZ files carry their own 6-bit palette (§16).

---

## 9. DAT files

Documented-by-SB README:936-951 unless marked otherwise. Suffix `%d` is the district index 0–5. `BAY` files use 0–4.

| File | Layout as documented | Use |
|---|---|---|
| `FLOOR%d.DAT` | First 15 ASCII digits, then CRLF and optional extra lines | Floor texture attributes (digit − '0'). The meaning of each value is not documented. |
| `TEXTURE%d.DAT` | 15 lines × 12 ASCII hex nibbles, CRLF (`district-worker.js:151-161`) | Wall flags per (bank row, image column); see §5 bits. Row = bank 0–14. |
| `DATA%d.DAT` | Annotated colon-delimited text, 88 bytes. The first line's first token is `label:r:g:b` with fractions × 63 (`district-worker.js:186-187`). | District render parameters. Only the depth-shade RGB is decoded. |
| `ANIM%d.DAT` | `s<mask>` followed by ten `:bank,image` pairs. Bank 99 ends a sequence. The JS reads the first 800 bytes (`district-worker.js:172-183`). | Animated wall textures. Frames advance on a shared phase clock (`0x3609C`). There are 30 slots. |
| `OBJ%d.DAT` | One row of ASCII digits per sprite page, ending at a line `EOF`, with comments after it (`district-worker.js:231-236`) | Interaction class per placement image. Classes 4–6 push sideways (¼, 1, 2× speed), 7 stops, 8 reverses part of the speed, 9 slows (README:867). |
| `COLLDAT.DAT`, `TRIGDAT.DAT` | Text of comma-prefixed decimal ints, ending at `:`. Each district uses 128 words starting at `district*128` (`district-worker.js:163-170`). | Indexed by MAP block ID. For COLLDAT, the JS uses `collision[id]` ∈ {1,2} as the road lane class for actor placement (`district-hazards.js:34`). **TRIGDAT's meaning is undocumented.** |
| `BAY%d.DAT` | Binary records of 40 bytes. +0 i16 type, +2 i16 district, +4 i32 city-wide X, +8 i32 Y. The other 28 bytes are undocumented. (README:949; `map-view.js:62-70`) | Garage/shop bay icons on the map. Type 0 = none, 1–4 = bay kinds. |
| `CONFIG.DAT`, `INPUT.DAT`, `SOUND.DAT` | 1, 2 and 2 bytes | Install settings |

There are 40 DAT files in total (§2). SB does not list every name. The `OBJ?.DAT` and `TEXTURE?.DAT` names used in our task notes match `OBJ%d` and `TEXTURE%d`.

---

## 10. ENC

Documented-by-SB README:353-376, 953-970; Documented-by-MW.

- **`FARE.ENC` and five numbered fare files.** Every byte is XORed with `0x55`. The decoded text holds `/ SPEAKER` lines and quoted-string lines.
  - MW gives regexes for both line types (credit: aybe).
  - SB-asm `read_fare_dialogue.asm` says each record holds up to 6 quoted strings.
- **`PW.ENC`** is 3,744 bytes: 468 records of 4 × u16, each XORed with `0x5555`. The fields are manual group, speed (MPH), pedestrian weight and expected answer. It is used for copy protection and is not needed for our port.
- **`BSTOCK.ENC`, `ENEMY.ENC`, `GAME.ENC`** have unknown fields.
  - Qwebgpu reads one i16 from `ENEMY.ENC` at word index `198 + 10*district` as mine damage. It reads that word directly, with no XOR (`district-worker.js:238`).
- SB counts 10 ENC files in total.

---

## 11. VOC

Documented-by-SB README:705-726; `dos-assets.js:102-115`.
- Standard Creative Voice File. The u16 at 0x14 is the first-block offset (0x1A).
- Block type 1 has: u24 length, a time-constant byte (`rate = 1e6/(256−tc)`), codec 0 = unsigned 8-bit mono PCM, then samples.
- SB's decoder uses only the first type-1 block.
- Effect bank: 44 slots at object-3 offset `0xBF36`, e.g. 15 `HORN.VOC`, 16 `IMPACT.VOC`, 43 `ENG7.VOC` (`disassembly/SKIPIT/README.md:141-147`).
- The engine pitch is a 16.16 step set from absolute speed, capped at 350 (README:528).

## 12. FLI

Documented-by-SB README:646-676, Documented-by-MW (standard FLIC). This is standard Autodesk FLI:

| Item | Value |
|---|---|
| Magic | `0xAF11` |
| Frame size | 320×200×8 |
| Speed | at 0x10; wait = `floor(speed*18/60)` DOS ticks |
| First frame | at 0x80 |
| Frame magic | `0xF1FA` |
| Chunks | 11 COLOR_64, 12 LC, 13 BLACK, 15 BRUN, 16 COPY |
| Files | `TITLE.FLI` 30 frames, `INTRO.FLI` 258 frames, `END.FLI` 201 frames |

Some bytes after the declared frames are not covered.

## 13. AVI

Documented-by-SB README:678-703.
- RIFF AVI. Video is Duck TrueMotion 1 (`DUCK`, 320×184, about 15 fps). Audio is 8-bit unsigned PCM, 22,050 Hz mono.
- Two trailing `DISP` chunks.
- Files: `BQUAR1DK.AVI` (intro) and `BQUAR2DK.AVI` (outro), played by the external Duck player, not by SKIPIT.
- Out of scope for us. FFmpeg can play them.

## 14. KPG

Documented-by-SB README:972-987.
- u16 = 1, u16 frame limit = 33 (playback uses 32 blocks).
- Then repeated `u16 length` + LZSS bytes (§17).
- Each frame decompresses to signed i16 span words: positive = skip, negative = copy |n| from each of the 4 plane payloads. Each plane covers 16,000 positions.
- Used for garage (`BAY*.KPG`) and gate animations. Not needed for our port.

## 15. ZZZ

Documented-by-SB README:989-1000; `map-view.js:6,56-59`.
- `u8[768]` palette, already 6-bit, followed by an LZSS stream (§17). The reader takes up to 8,000 bytes until EOF.
- Each file decodes to 64,000 bytes (320×200).
- `KEMOMAP1..4.ZZZ` are the four quadrants of a 640×400 city map. The first 40 lines of KEMOMAP1 are the instrument strip.

## 16. LZSS (shared by KPG and ZZZ)

Documented-by-SB README:1002-1014; `resource_io/expand_lzss_11bit_distance.asm`.
- A flag byte is read MSB first, one bit per token for up to 8 tokens.
- A clear bit means a literal byte.
- A set bit means a u16 LE: low 11 bits = backward distance (0 means 2048), upper 5 bits + 3 = length. Overlapping copies are allowed.
- There is no terminator. Decoding stops at the end of the input.

## 17. GAM (saves)

Documented-by-SB README:1016-1028.
- `SAVE0..4.GAM`. An empty slot is 16 bytes.
- An occupied slot starts with: byte `'1'`, then a 40-char description, then a state blob walked by a 104-entry address/size table in the EXE. The blob includes 50 records of 124 bytes, which are the actor records.
- The format depends on the EXE. Out of scope.

## 18. SET and other files

- `JUNK.SET` and `GUN1.NEW` are present, but their formats and consumers are unverified (SB README:1038). **Nothing is known about SET.**
- Text files: `README.TXT` holds update notes and `QUARANTN.TXT` is the handbook (README:530-531).

---

## 19. Traffic and pedestrian notes

Documented-by-SB. Little is recovered. SB lists traffic and pedestrians as **not implemented** (README:149, 523).

**Vehicles**
- Civilian/traffic vehicles are **layered `BODA` sprites**, picked at random by `select_traffic_vehicle_sprite_parts` (`0x44D40`, `disassembly/SKIPIT/src/functions/traffic/`).
- The hidden command line `SKIPIT sassy version` changes this selection so that optional parts can be omitted (README:328-331).
- The BODA file names and the layering rules are **not documented**.
- The retail notes say traffic can react after being attacked (README:523).

**Actors**
- Actor records are **124 bytes**, and a save holds 50 of them (README:1028).
- The contact dispatcher scans at most **20 active indices** (`disassembly/SKIPIT/README.md:151-153`). The JS caps mines plus guns at 20 (`district-hazards.js:25`).
- The player's collision box has half extents 32, 32, 10 (`runtime/player_overlaps_actor.asm` header).

**Activation and placement**
- An actor is retired when it is more than ±5 cells from the player (`runtime/actor_outside_activation_range.asm`).
- A five-phase scanner (`0x25240`) samples MAP cells ahead of the cab using heading-dependent offset tables (`DS:0x6064`, columns `DS:0x60B4`). It allocates actors from MAP marker bits 10–15 and from block-ID matches (`DS:0x60E8`) (`district-hazards.js:5-41`).
- Lane placement uses the COLLDAT road class (1 or 2, chosen at random otherwise) and a lane offset table at `DS:0x614C`. Selector 0 centres the actor in the cell (`runtime/place_actor_in_road_lane.asm`).
- This is the only documented hint about where vehicles and pedestrians drive: **COLLDAT per-block lane classes and a lane coordinate table**.

**Fares**
- A waiting fare is picked up when the cab is in the actor's cell with |speed| < 10 (`disassembly/SKIPIT/README.md:173-182`).

**Not recovered:** spawn timing, path selection, AI decisions and the pedestrian sprite banks (README:523).

**Implication:** ambient traffic and pedestrians in our port will be our own design. At best we can seed lanes from COLLDAT, which is unverified.

---

## 20. Porting and license summary

| Source | Can we port logic? |
|---|---|
| SB (MIT; CLAUDE.md wrongly says Apache-2.0) | Yes. MAP/BLK/BSP/TEXTURE/ANIM/OBJ/COLLDAT readers (`Qwebgpu/district-worker.js`), SPR/IMG (`indexed-screen.js`), LZSS, FLI (`fli.js`) and VOC (`dos-assets.js`). Keep attribution in `THIRD_PARTY_NOTICES.md`. Do **not** port `Qwebgpu/vendor/truemotion1` (LGPL). Do **not** depend on the SKIPIT.EXE offsets in `dos-assets.js`, which are tied to one build. |
| QD, CAM (GPL-3.0) | No code. Reimplement from the format description above. The SPR layout is trivial and SB also documents it. |
| MW, CB | Facts only, cited. |

## 21. Open questions to verify against real bytes

1. Do our six MAP sizes and grids match §4? Check that `size == 4 + 2*w*h`.
2. Is the MAP ID → BLK slot mapping `id−1` for all IDs 1..127? It needs a visual check. Do any cells use IDs whose slot is empty?
3. What are the remaining ¾ of BLK group-2 bytes, the undocumented bytes of floor and wall records, and the third vertex byte?
4. Are there zero-size SPR entries? Which SPR files are planar and which are linear?
5. Does each BSP match its BLK (§6)? This is low priority.
6. What do TRIGDAT, FLOOR%d values, the other `DATA%d` lines, the other 28 BAY bytes, and the BODA/pedestrian sprite banks mean? Which files hold traffic and pedestrian sprites?
7. Which district stems map to indices 2–5?
8. README:802 says "District 2" for the Core, but the Core is district 1.
9. Do our file counts match §2 (555 files, 366 SPR, …)? Any difference suggests a different release or patch level.

## 22. Step 11 decompilation results (2026-11-26)

Verified in `SKIPIT.EXE` with Ghidra; details and addresses in `docs/DECOMP_LOG.md`, porting summary in `docs/TRAFFIC.md` ▸ "Original AI".
- **§19 correction:** `select_traffic_vehicle_sprite_parts` (`0x44D40`) is only called by `show_city_map`. The layered BODA figure is the passenger portrait. Traffic uses ordinary vehicle SPR banks chosen per district from **ENEMY.ENC**.
- **§21 Q6/Q7 answered:**
  - TRIGDAT.DAT is the per-block spawn class (0 none, 1 cars, 2 pedestrians, 3 both).
  - The PED banks per district are listed in TRAFFIC.md.
  - The district index is **0 CITY, 1 KCITY, 2 PCITY, 3 JCITY, 4 WCITY, 5 SCITY** (MAP name table `DS:66B0`).
- **ENEMY.ENC** is plain 16-bit words. It holds the district → vehicle-type tables and per-kind hit points, cruise speed, acceleration and deceleration (layout in DECOMP_LOG).
- **Actor records** start at `DS:FC20` with a per-frame handler pointer. `DS:FC28` (Seabrook's pool base) is the x field.
- **Fares** (2026-11-26): price = per-district rate (GAME.ENC words 173–177: 20/15/15/30/40) × straight-line distance in cells, ±3 %. Time limit = 30–39 s + time factor (words 178–182: 70/140/55/90/100) × 1.1 × distance / 100 s. Once the limit passes, the fare loses 10 per second. Destinations are other fare-marker (60–63) cells 8–49 cells away. Starting cash: GAME.ENC word 0 = 10.
- **BSTOCK.ENC** (2026-11-26): 50 0/1 flags per district: a weapons-shop stock grid (6 rows × 5) and a repair-shop grid (4 × 5). Prices are in GAME.ENC words 5–124 (30 weapon items × 4) and 125–172 (12 repair items × 4). Item list and formulas: DECOMP_LOG "shops".
