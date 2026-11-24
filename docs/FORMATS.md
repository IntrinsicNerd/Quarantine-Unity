# Quarantine file formats

The spec later steps build on. Detail and citations for anything marked *Documented* are in `docs/RESEARCH.md` (§ numbers below).

**Confidence levels**
- **Verified** = we checked it against **every** file of that type in the canonical install (`C:\Games\Quarantine\Q`, patched CD v1994-09) with a structural script on 2026-11-23.
- **Documented** = a reference says so, but we haven't checked the bytes.
- **Guess** = our inference.

**Abbreviations.** SB = mattseabrook/Quarantine (MIT). QD = quarantine-decode (GPL, no code used). MW = ModdingWiki.

All integers are little-endian unless stated.

## Coordinates and units (Documented, SB; RESEARCH §3)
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

**MAP → BLK mapping.**
- Rule: block ID N → BLK slot N−1. ID 0 = empty (Documented, SB).
- **Verified for 5 districts:** every used ID has a non-empty slot N−1. In PCITY, 106 IDs map one-to-one onto 106 non-empty slots.
  - The direct reading (slot N) fails: CITY ID 100, PCITY 41/49/116 and JCITY 85/112 would land on empty slots.
- **Exception: SCITY ID 19.** It's used by 4 cells, but SCITY has only slots 0–10 filled, so neither rule gives it a block. See open questions.
- In the CD build, the EXE's 128-entry table (`DS:ABA8`) is authoritative. Step 04 will check this visually.

## BLK: block geometry library (6 files) — header and sizes **Verified**, records Documented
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

## BSP: precomputed split trees (6 files) — Documented
- According to SB, the game *writes* this at load time from BLK, so it's build output.
- It's a recursive stream with big-endian i32 planes (RESEARCH §6).
- **Hex check:** all six start with a plausible stream (`00` splitter, big-endian height, then ±1 bytes). We didn't parse further.
- A Unity depth buffer makes it unnecessary. Low priority.

## SPR: image bank (366 files) — **Verified**
| Offset | Type | Field |
|---|---|---|
| 0 | u8 | count N |
| 1 + 2i | u8, u8 | width, height of entry i |
| 1 + 2N | bytes | the pixels of each entry, `w*h` palette indices each, back to back |
- **Verified:** size = `1 + 2N + Σ w·h` for **all 366** files. There are no zero-size entries.
- **Verified:** all 83 files of 49,177 bytes are wall banks of 12 × 64×64.
- Pixel order (Documented, SB):
  - Wall and object banks are row-major (linear).
  - UI and font banks are 4-plane VGA, with `w/4` bytes per row per plane.
  - Which files are which isn't fully listed. Step 02 decides by eye.
- **New: `GUN1.NEW` (179 bytes) is an SPR-format file.** It's 1 entry of 11×16, and `1+2+176 = 179`. (Verified)

## IMG: full-screen picture (48 files) — **Verified**
- 43 files: GIF87a with the signature replaced by `IMAGEX`.
  - Width and height at 0x06/0x08 are 320×200 in all 43.
  - Flags at 0x0A & 0x87 = 0x87 in all 43, i.e. a global 256-colour table at 0x0D.
  - Then come standard GIF blocks and LZW (Documented, MW and SB).
- 5 files, `MISSIL0-4.IMG`, are **text**, not images. They're colon/comma-separated integers, e.g. `:` `,60` `,41,41,24,24` `,500,10`. Their meaning is unknown.
- Floor atlases (`*FLOOR.IMG`): 5×3 tiles of 64×64 (Documented).

## DAT: small data and config files (43) — text formats **Verified** by hex view, meanings Documented
| Files | Format (verified) | Meaning (Documented, RESEARCH §9) |
|---|---|---|
| `TEXTURE0-5` | 12 hex digits per line, CRLF | wall flags by bank/image: transparent, back-face, animated, non-solid |
| `FLOOR0-5` | 15 digits + CRLF | floor attributes, meaning unknown |
| `DATA0-5` | text, 88 bytes. Line 1: `:r:g:b  Depth Shade RGB` (fractions) | depth-shade colour |
| `ANIM0-5` | `sNN:bank,image:...` | animated wall textures |
| `OBJ0-5` | one line of digits, then `EOF` and comments | placement interaction class |
| `COLLDAT`, `TRIGDAT` | `,`-prefixed decimal lists, CRLF | per-block lane/collision class; TRIGDAT unknown |
| `BAY0-4` | binary 40-byte records (BAY0 first record: type 1, district 0, i32 x = 96,512, i32 y = 26,368) | garage/shop map positions |
| `CONFIG` 1 byte (`05`), `INPUT` 2 bytes (`K\n`), `SOUND` 2 bytes | install settings | |
| `CD`, `CDTYPE`, `NORMAL` | written by the installer: `D:\`, `01 00`, `C:\Q ` | CD drive, install type, install path |

## ENC: game text and tables (10) — **Verified** encoding
- `FARE.ENC`, `FARE0-4.ENC`: **XOR 0x55** on every byte, which gives CRLF text (`/ SPEAKER` lines plus quoted lines). Fully printable after decoding. Gameplay text: out of scope except as flavour.
- `PW.ENC`: decodes as u16 records XOR 0x5555 (Documented). Copy protection, not needed.
- **`BSTOCK.ENC` and `ENEMY.ENC` are *not* XOR-encoded.** They're plain binary u16 tables (e.g. `01 00 01 00 …`). XOR 0x55 turns them into a "TUTU" pattern, which is clearly wrong. This matches Qwebgpu reading ENEMY.ENC directly. (Verified)
- `GAME.ENC`: binary, encoding unclear (XOR 0x55 is only 90% printable). Unknown.

## VOC: sound effects (38) — **Verified**
- Every file starts with the `Creative Voice File` magic, the header u16 at 0x14 = 0x1A, and its first block is type 1 (8-bit PCM).
- The rate comes from the time-constant byte (Documented).

## FLI: animations (3) — **Verified**
- Standard Autodesk FLI: magic 0xAF11, 320×200×8, speed 5.
- The size field equals the file size, and frame 0 has magic 0xF1FA.
- Frames: TITLE 30, INTRO 258, END 201 (matches SB).
- ffmpeg decodes this format.

## ZZZ: city map screens (4) — **Verified** palette
- 768-byte 6-bit palette, then LZSS (Documented: 11-bit distance; RESEARCH §16).
- Each file decodes to 320×200, and the four together form the 640×400 KEMO map (Documented).

## KPG: garage animations (4) — **Verified** header
- u16 1, u16 33, then u16-length-prefixed LZSS blocks (Documented). Not needed.

## GAM: save slots (5) — **Verified** empty form
- An empty slot is 16 bytes: `0NO GAME SAVED\r\n`. The layout of an occupied slot depends on the EXE (Documented). Out of scope.

## SET (`JUNK.SET`, 62,998 bytes) — unknown
- Binary. It starts with what look like u16 tuples (`80 00 05 00 00 00 08 00 50 00 …`). No reference decodes it. Open question.

## Executables and drivers — not parsed
- `SKIPIT.EXE`: the game, a Watcom LE executable; same SHA-256 as SB's build. Also `SETUP.EXE` and `DOS4GW.EXE` (patched).
- `HMIDET.386`, `HMIDRV.386`, `SOUND.DRV` (an MZ executable): HMI sound drivers.
- `Q.BAT`, `QVIDAUD.BAT`, `QVIDEO.BAT`: launchers written by the installer.

## AVI (CD only, 2) — Documented
- Duck TrueMotion 1, 320×184. Intro and outro videos. Out of scope.

## Open questions
1. **SCITY block ID 19** is used by 4 cells, but SCITY has only BLK slots 0–10. Is it intentionally empty, or does the EXE's `DS:ABA8` table remap it? Check visually in step 04.
2. **MAP bits 10–15** take many values (up to 63) in five districts, not just mines 1–3. What are they? Possibly spawn points for pedestrians, traffic or fares. This matters for steps 08–09.
3. MAP bit 7 is never set on disk. Confirm it's runtime-only.
4. The undocumented ¾ of the BLK material-pair bytes, and other unknown record bytes (RESEARCH §21.3).
5. Which SPR banks are planar (UI/fonts) and which are linear. Step 02 will check by rendering.
6. `MISSIL*.IMG` text fields, `JUNK.SET`, `GAME.ENC`, `TRIGDAT.DAT`, and the `FLOOR%d.DAT` values.
7. The DOS (Dec 1994) release has a different `CITY.MAP` (one byte), `CITYGUN.SPR` and `CITYOBJ.SPR` (docs/DATA_SOURCES.md). We use the CD files.
8. CLAUDE.md says Seabrook's repo is Apache-2.0, but its LICENSE says **MIT**.
