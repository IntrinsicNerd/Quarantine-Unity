# Quarantine (1994): KEMO City in Unity

A Unity remake of the city of KEMO from *Quarantine* (Imagexcel / GameTek, 1994), rebuilt from the original game files.
It runs at modern resolutions with unlimited draw distance, and the streets have traffic and pedestrians. There are two modes:
- **Campaign:** the original story. The intro, fares and money, the special jobs, the shops and bays, district passwords,
  saves, the game-over sequence and the ending. Rules decoded from the original are the defaults; Settings ▸ Gameplay
  lists the ones you can switch to our own versions.
- **Free Roam:** drive the hovercab or fly around any of the six districts, with optional fares, weapons and hostile traffic.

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
| Keyboard / mouse | Gamepad | Action |
|---|---|---|
| W / S or ↑ / ↓ | Right / left trigger | Throttle / brake (fly mode: W A S D move) |
| A / D or ← / → | Left stick | Steer |
| Mouse | Right stick | Look (fly mode) |
| Q / E | Left / right bumper | Down / up (fly mode) |
| Left Shift | Left stick click | Fast (fly mode) |
| Z | A | Hop |
| Space | Right bumper | Hood machine guns (the beige bullet count above the wheel); in a side view, the Uzi |
| Ctrl / left mouse | X | Fire the special weapon (its ammo shows in the top-left weapon screen) |
| Alt | B | Next special weapon |
| Tab or N | Left bumper | Nitro (campaign) |
| E | D-pad left | Eject the passenger (cancels the fare or job); in bomb and box-drop jobs, drop the package |
| Y / N | A / B | Accept / decline a passenger's offer |
| F1 / F2 / F3 | – | Look out of the left window / ahead / right. A side view is the drive-by screen: aim with the mouse or right stick, Space fires the Uzi |
| B (hold) | Right stick click | Look back |
| V | D-pad up | Cockpit ↔ chase view |
| M (Tab in Free Roam) | D-pad down | Map: pan with the arrows or the stick, zoom with + / − or the bumpers, close with Esc or B |
| H | Y | Original dashboard ↔ clean HUD |
| C / X | D-pad right / – | Next / previous music track |
| Esc | Start | Pause menu (the d-pad or stick moves through it, A selects) |
| Ctrl+F1 | – | Free-fly camera on/off (the cab stays put) |
| Ctrl+F2 | Back | Switch cab ↔ fly (leaving fly drops the cab where the camera is) |
| Ctrl+F3 / Ctrl+F4 | – | Debug HUD / the traffic lane graph |
| Ctrl+F5 | – | Show / hide the key hints along the bottom (also Settings ▸ HUD) |

In a shop, the arrows (or the d-pad/stick) move, Enter (or A) buys, Esc (or B) leaves, and F1–F7 jump to a tab. Any key, a
click or a gamepad button skips a cutscene section or closes a passenger screen; holding one skips the whole cutscene.

**Steering wheels.** A wheel that runs as an Xbox controller works like a gamepad. For any other wheel, open Settings ▸ Wheel,
press *Set up wheel* and follow the prompts: turn to full lock, press the accelerator, then the brake (Skip if you have none).
Where you hold the wheel during set-up is full lock, so that sets the steering range. *Direct steering* (on by default) makes the
cab follow the wheel at once instead of the original's key ramp. There is no force feedback.

## Settings (Esc ▸ Settings)
- **Display:** resolution, window mode, VSync, frame cap.
- **Camera:** FOV, draw distance, dashboard style and stretch, radar range, the colour-blind radar.
- **HUD:** clean-HUD scale, opacity and elements, route guidance.
- **Graphics / Enhanced:** Original (pixel-faithful) or Enhanced lighting, fog, mipmaps, render scale, retro display filters, and
  optional upscaled walls and floors (made on your machine by `tools\upscale_textures.ps1`; see `docs/SETUP.md`).
- **Gameplay:** cab durability, crash and pedestrian rules (Original = decoded from the game), car and pedestrian AI profiles,
  hazards, fares, weapons, handling, the rear-view mirror, subtitles.
- **Accessibility:** screen shake and the dash's low-integrity flashes can be turned off (Gameplay); the colour-blind radar
  draws cars blue instead of red (Camera); subtitles for fare speech come in sizes up to Large (Gameplay); the clean HUD scales (HUD).
- **Wheel:** steering wheel and pedal set-up, with a live readout.
- **World:** traffic and pedestrian density, radius and maximum.
- **Audio:** volumes, CD music, your own music folders, and the jukebox order (Shuffle / In order / Repeat one).

Settings are saved per user (Unity PlayerPrefs). Campaign saves are JSON files in `%USERPROFILE%\AppData\LocalLow\Quarantine Port\Quarantine\Saves`.

## Building from source
Setup is in [docs/SETUP.md](docs/SETUP.md): Unity 6000.6.10f1, the .NET SDK, and `QUARANTINE_DOS_DIR` pointing at your copy of the game.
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
