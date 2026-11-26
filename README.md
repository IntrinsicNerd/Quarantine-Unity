# Quarantine (1994): KEMO City in Unity

A Unity remake of the city of KEMO from *Quarantine* (Imagexcel / GameTek, 1994), rebuilt from the original game files.
It runs at modern resolutions with unlimited draw distance, and the streets have ambient traffic and pedestrians.
This release is a **free-drive mode**: drive the hovercab or fly around any of the six districts. Fares, missions, shops
and combat aren't in this version.

> **No game assets are included.** This repository and its builds contain only our code. You need your own copy of
> Quarantine (the CD version, or the DOS version). The game reads its maps, textures, sprites and sounds from your copy
> each time it starts.

## Running a build
1. Run `Quarantine.exe` (from `Builds\Win64\` after building, or from the release you were given).
2. On first launch it asks for your Quarantine folder, the one containing `SKIPIT.EXE` (an installed game, e.g. `C:\Q`, or the
   CD's files). Click **Browse…** or type the path, then **Use this folder**. The game remembers it.
3. It builds the district from your files (a few seconds) and drops you in the cab at the new-game spawn in Downtown Core.

**Music (optional):** the original game plays its CD audio tracks. Point **Settings ▸ Audio ▸ CD image** at a BIN/CUE dump
of the CD that includes the audio tracks (an `.iso` has none). You can also pick a folder of your own `.ogg/.wav/.mp3` files.
If you have the `.nrg` image, the Explorer's **Tools ▸ NRG → cue/bin** converts it.

## Controls
| Key | Action |
|---|---|
| Arrows / WASD | Drive (in fly mode: move) |
| Mouse | Look (fly mode) |
| Z | Hop |
| F1 | Free-fly camera on/off (the cab stays put) |
| F2 | Switch cab ↔ fly (leaving fly drops the cab where the camera is) |
| F3 | Debug HUD (FPS, cell, block, traffic/peds, audio) |
| F4 | Show the traffic lane graph |
| H | Original dashboard ↔ clean view |
| C | Next music track |
| Esc | Settings |

## Settings (Esc)
- **Display:** resolution, window mode, VSync, frame cap.
- **Camera:** FOV, draw distance, HUD style, stretched dashboard.
- **Graphics:** fog, mipmaps, render scale, lighting.
- **World:** district (reloads), traffic density/radius/max, pedestrian density/radius/max, lane graph.
- **Audio:** master/effects/music volume, music source (Off / CD / own folder), CD image path, music folder.

Settings are saved per user (Unity PlayerPrefs).

## Building from source
Setup is in [docs/SETUP.md](docs/SETUP.md): Unity 6000.0.45f1, the .NET SDK, and `QUARANTINE_DOS_DIR` pointing at your copy of the game.
- Windows x64 build: close the Unity editor, then run `powershell -ExecutionPolicy Bypass -File tools\build.ps1`. The script builds into
  `Builds\Win64\`, then scans the output for original game file types and data headers, and fails if it finds any.
- The build contains only `Assets/Quarantine/Scenes/Boot.unity`. The build fails if any scene in it depends on `Assets/_Imported/`
  (editor-imported districts, which are derived from game data and gitignored).
- In the editor: **Quarantine ▸ Build ▸ Play Boot Scene** runs the same import path as a build. **Quarantine ▸ Import ▸ All Districts** makes
  editor scenes for debugging (Tile Inspector, tests).
- Tools: `src/Quarantine.Explorer` (asset explorer GUI), `src/Quarantine.Cli` (export/validate), `src/Quarantine.Formats` (parsers, shared with Unity).

## Credits
- *Quarantine* © 1994 Imagexcel, published by GameTek. All original content belongs to its rights holders.
- Format and engine research: [mattseabrook/Quarantine](https://github.com/mattseabrook/Quarantine) (MIT; ported parts are listed
  in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)) and [colinbourassa/quarantine-decode](https://github.com/colinbourassa/quarantine-decode)
  (GPL-3.0, read for reference only; no code copied).
- Ross's Game Dungeon's *Quarantine* video, for the list of original bugs and quality-of-life ideas ([docs/BACKLOG.md](docs/BACKLOG.md)).
