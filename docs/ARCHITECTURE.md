# Architecture

## Pipeline
```
original files (%QUARANTINE_DOS_DIR%, never in the repo)
   │
   ▼
Quarantine.Formats   netstandard2.1 class library: every parser, no UI deps (same DLL in .NET and Unity)
   │                 (today: Inventory, NrgImage)
   ├──► Quarantine.Export     net8.0: PNG/WAV/JSON writers, palette rule, exporter (shared by the two below)
   ├──► Quarantine.Explorer   WinForms GUI: browse, preview, hex view, export, Tools menu   (step 03)
   ├──► Quarantine.Cli        export / dump-json / validate / inventory / nrg2cue           (step 01+)
   └──► UnityProject (Unity 6000.0.45f1, URP)   the DLL is copied to Assets/Quarantine/Plugins by a post-build step;
        Quarantine.Runtime / Quarantine.Editor asmdefs; the importer (step 06) reads the originals → Assets/_Imported (gitignored)
                                   │
                                   ▼
                              district scenes/prefabs → runtime (camera, cab, traffic, peds)
```
- Unity loads the same `Quarantine.Formats.dll`, so the GUI, CLI and game can never disagree about a format.
- Tests (`Quarantine.Formats.Tests`, xUnit) use synthetic bytes. Real-data tests skip when `QUARANTINE_DOS_DIR` is unset.
- The original game runs under DOSBox Staging (`tools/run_original.bat`) for side-by-side reference screenshots.

## Plan
| Step | Builds | Depends on |
|------|--------|------------|
| 02 | Parsers for MAP, BLK, SPR, IMG (+palette), DAT tables, ENC, VOC, FLI, ZZZ/LZSS; tests against real data | FORMATS.md |
| 03 | Explorer GUI (with the inventory view) + CLI exporters | 02 |
| 04 | Top-down map and 3D block preview in Explorer, checked against the running game (**stop for the user's visual OK**) | 03 |
| 05 | Unity project wired to the Formats DLL | 02 |
| 06 | Importer: every district as scenes/prefabs, full draw distance | 04, 05 |
| 07 | Free-fly camera, drivable hovercab, settings menu | 06 |
| 08 | Tile classification, lane graph (seeded from COLLDAT + MAP marker bits), AI traffic | 07 |
| 09 | Pedestrians on sidewalks | 08 |
| 10 | Ambient audio (VOC + the 11 CD music tracks), optional upscaling, first-run data picker, build | 07 |
| 10b | Optional modern look (post-processing, lights, CRT filter) | 07 |
| 11 | Optional: Ghidra pass on SKIPIT.EXE for original AI (skipped unless you opt in) | — |
