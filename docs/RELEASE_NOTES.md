# Quarantine (1994): KEMO City in Unity: v0.1.0 (pre-release)

This is a fan remake of the city of KEMO from *Quarantine* (Imagexcel / GameTek, 1994), rebuilt from the original game files.
It runs at modern resolutions with unlimited draw distance, and the streets have traffic and pedestrians.

> **You need your own copy of Quarantine.** This download contains only our code: no maps, textures, sprites, sounds or
> music from the original. The game reads all of that from your copy (the CD or the DOS version) each time it starts.

## Install
1. Unzip `Quarantine-Port-v0.1.0-win64.zip` anywhere and run `Quarantine.exe` (Windows 10/11, x64).
2. On first launch, point it at your Quarantine folder (the one containing `SKIPIT.EXE`) with **Browse…**, then **Use this folder**.
3. Optional CD music: Settings ▸ Audio ▸ CD image, pointed at a BIN/CUE dump that includes the audio tracks. You can also pick your
   own music folders.

Settings are saved per user. Campaign saves go to `%USERPROFILE%\AppData\LocalLow\Quarantine Port\Quarantine\Saves`.

## What's in it
- **Campaign:** the original story: the intro, fares and money, special jobs, shops and bays, district passwords, saves, game over
  and the ending.
- **Free Roam:** drive the hovercab or fly around all six districts, with optional fares, weapons and hostile traffic.
- **Faithful or enhanced:** the Original look is pixel-faithful; Enhanced adds lighting, fog and display filters.
- **Choose the rules:** the original game's settings are the defaults on first launch (rules, AI, handling, look and HUD). Settings ▸ Gameplay lets you switch many of them to
  our own versions (crash damage, pedestrian hits, AI profiles, handling).
- **HUD and map:** the original dashboard or a clean HUD, route guidance to fares, the map and radar, and a rear-view mirror.
- **Controls:** keyboard and mouse, gamepad (including the menus), and steering wheels with a set-up wizard.
- **Accessibility:** a colour-blind radar, screen shake and flashes you can turn off, and subtitle sizes.

The full controls table is in the [README](../README.md#controls).

## Known limitations
These parts aren't decoded from the original yet, so they are our own design:
- Hover drift in "Original" handling (the default). What starts the slide and how fast it grips again are a guess at the
  feel; Settings ▸ Gameplay ▸ Handling ▸ Arcade turns it off.
- Several campaign weapons fly like one of six stand-in weapons: the gel stream, mortar arcs, the multi-target charge,
  missile flights and the 3-way shot. The photon spinner's damage is a stand-in.
- Hostile drivers' attack patterns (volleys, bomb trails), wall-gun timing, and the hoverboy rival in its special job.
- Most weapon and AI numbers that the decomp didn't settle (car hit points, blast radii, heat amounts).
- The cutscenes have no sound, and the intro's AVI videos are skipped.
- Original `.GAM` saves can't be imported.
- There's no texture upscaling.

These still need checking in play, so expect rough edges:
- how the game feels to drive, and how the Smart and Reactive AI profiles behave
- the music jukebox
- the pace of the ending sequence

Please report problems on the issue tracker, with a screenshot and which district you were in.

## Credits
- *Quarantine* © 1994 Imagexcel, published by GameTek. All original content belongs to its rights holders. This project isn't
  affiliated with or endorsed by them.
- Format and engine research: [mattseabrook/Quarantine](https://github.com/mattseabrook/Quarantine) (see THIRD_PARTY_NOTICES.md)
  and [colinbourassa/quarantine-decode](https://github.com/colinbourassa/quarantine-decode) (read for reference only).
