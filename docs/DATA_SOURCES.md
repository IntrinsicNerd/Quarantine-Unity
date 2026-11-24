# Data sources

Originals live in `C:\Games\Quarantine_src\` and are never modified. Everything below was checked with SHA-1 hashes on 2026-11-23.

## The three sources

### `iso/`: CD version (GameTek, data files dated 1994-09-26, disc 1994-09-29)
- `Quarantine.nrg`: Nero v5 image (508 MB), **mixed-mode**:
  - Track 1: data (ISO 9660, 2048-byte sectors, 29,428 sectors, 551 files).
  - Tracks 2–12: **11 Red Book audio tracks**, ~42 minutes total. This is the in-game CD music (the installer says `C` changes track in-game). Audio is stored little-endian.
- `Files/`: a pre-extracted copy of track 1. It is byte-identical to what 7-Zip extracts from the `.nrg` (all 551 SHA-1s match).
- Main executable `SKIPIT.EXE`: 572,501 bytes, SHA-256 `27039b62…24ba1`. This is **the same build the Seabrook research documents** (docs/RESEARCH.md §2).
- `INSTALL.EXE` (Borland C++, `CDINST.C`) offers a basic install (1 MB) or a complete install (15 MB, everything on disk, needed for "play your own CD" music).
  - It writes `CD.DAT` (output of `cd` on the CD drive, e.g. `D:\`), `CDTYPE.DAT` (`01 00` after a complete install), `NORMAL.DAT` (install path plus a trailing space, e.g. `C:\Q `) and `Q.BAT`, `QVIDAUD.BAT`, `QVIDEO.BAT`.
  - `QVIDAUD`/`QVIDEO` play the intro and outro AVIs with Duck TrueMotion players (`DUKDOS.EXE`/`DUKDOSNA.EXE`, VESA mode 110h) from the CD.
  - Not installed: the two AVIs, the Duck players, `INSTALL.EXE`, `NORTON.INI`, `README.TXT`.

### `patch/`: CD patch (folder dated 2018-08-06)
- Two **replacement files**, no patcher program:

| File | Before (CD) | After (patch) |
|------|-------------|---------------|
| `SETUP.EXE` | `f49449ec3a6048123d958ae3b0bd1ec5661dcd1f` (24,534) | `e3aedb14d94e36f3a2a051054244e5f4f6c18ad6` (21,462) |
| `DOS4GW.EXE` | `a7f5060bfb54a8b3208298a43dc487acc2f7582a` (221,045) | `b6c2bed388c6ea1b3c02b941c9541500598f2de0` (254,556) |

- Why: there's no readme. Likely a newer DOS/4GW extender for compatibility, and a sound/input setup program that matches the later DOS release (the patch's `SETUP.EXE` is byte-identical to the one in `dos/`). **Unverified.**
- The patch touches no game data (MAP/BLK/BSP/SPR).

### `dos/`: DOS version (15 MB, 542 files, most dated 1994-12-03)
- **Not a stripped rip of the CD.** It's a later build:
  - Its executable is `Q.EXE` (562,233 bytes) instead of `SKIPIT.EXE`, with the same game text strings.
  - It has its own `DOS4GW.EXE` (265,420 bytes, a third build) and the patched `SETUP.EXE`.
  - It adds `A32SBDG.DLL`, `A32SBPDG.DLL`, `A32SPKR.DLL` (sound drivers), `BANSHEE.VOC`, `MISSILE.VOC`, `SETUP.PIF` and `Manual/MANUAL.TXT`.
- It lacks: the AVIs and Duck players, `SKIPIT.EXE`, `INSTALL.EXE`, `CRED1-4.IMG`, `SAVE0-4.GAM`, `README.TXT`, `NORTON.INI`. It has no CD music.
- Likely the floppy or "budget" release; nothing in it names a version. **Unverified.**

## ⚠ Game data that differs between versions
| File | CD (canonical) | DOS version | Notes |
|------|----------------|-------------|-------|
| `CITY.MAP` | 9,202 bytes | 9,202 bytes | **One byte differs**: offset 7,856 (0x1EB0) is 28 on CD vs 27 in DOS. If the MAP header is 4 bytes, this is the low byte of tile word 3,926. |
| `CITYGUN.SPR` | 1,103 bytes | 42,521 bytes | Very different. Check in step 02. |
| `CITYOBJ.SPR` | 16,949 bytes | 26,867 bytes | Different. Check in step 02. |
| `SOUND.DAT` | 2 bytes | 2 bytes | Sound card choice; config, not game data. |

All other files with the same name are byte-identical. No `BLK` or `BSP` differs.

## Inventory vs. the references
`docs/DATA_INVENTORY.md` (made by `Quarantine.Cli inventory`) lists the canonical folder: 550 files. Compared with the Seabrook corpus counts (docs/RESEARCH.md §2):
- **Exact match:** SPR 366 / 7,739,993 bytes, IMG 48 / 881,437, VOC 38 / 564,100, BLK/BSP/MAP 6 each with the same byte totals, KPG 4, ZZZ 4, ENC 10, FLI 3.
- DAT is 43 here vs 40, because the installer generates `CD.DAT`, `CDTYPE.DAT` and `NORMAL.DAT`. Without them it's 40 files / 14,743 bytes, an exact match.
- The 555-file total also counts the CD-only files that aren't installed (AVIs, Duck players, `INSTALL.EXE`...).
- `SKIPIT.EXE` matches Seabrook's SHA-256.

**Conclusion: the references describe this exact CD version.** No version warning is needed.

## Canonical layout
```
C:\Games\Quarantine\Q\          <- QUARANTINE_DOS_DIR  (complete CD install + patch, 550 files)
C:\Games\Quarantine_work\cdimage\   <- QUARANTINE_CD_DIR (quarantine.cue + track01.iso + track02-12.bin)
C:\Games\Quarantine_work\cd\    extracted CD data track (551 files)
C:\Games\Quarantine_work\install\Q\  unpatched complete install (kept for comparison)
C:\Games\Quarantine_dosrip\     copy of the DOS version, for comparison
```
- How it was built: the real `INSTALL.EXE` was run in DOSBox Staging (`tools/install_original.bat`; complete install to `C:\Q`, CD on `D:`). Then the two patch files were copied over the install.
- The game expects to live at `C:\Q` with the CD on `D:` (`NORMAL.DAT` = `C:\Q `, `CD.DAT` = `D:\`), so `tools/run_original.bat` mounts `C:\Games\Quarantine` as `C:` and the cue sheet as `D:`.
- The cue sheet was made from the `.nrg` with a one-off script. It splits the NRG's track table (`DAOX` chunk) into an ISO plus raw audio tracks, keeping track 2's 2-second pregap so sector addresses match the disc.
