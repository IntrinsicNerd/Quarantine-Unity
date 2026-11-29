# Facts from the original manual and reference card

Sources: the Quarantine "Kemo Driver's Handbook" manual (pasted by the user, 2026-11-28) and the DOS reference card
(`quarantine_dos_reference-card_en_9vd.pdf`, the user's copy). Both are copyrighted; this file paraphrases the facts only.
Where they disagree with `DECOMP_LOG.md`, both are listed and the disagreement goes into `FORMATS.md` Open questions.

## Controls
| Key | Manual / card | Decomp (`handle_driving_action_keys`) | Port |
|---|---|---|---|
| Arrows | accelerate, brake, turn | – | as before |
| Z | jump / "boost hover coils" | hover hop `start_player_hover(32)`: 15 units per frame of the 1/12 s tick, no bounce, no battery cost (follow-up 2 ▸ 2) | as decoded (30 units at 12 fps) |
| Space | forward (hood) machine guns; the Uzi in a side view | row 5, the headlight machine guns (follow-up 2 ▸ 5) | hood guns in both modes; Uzi in side views |
| Ctrl | fire the special weapon | fire the selected row 0–4 | as before |
| Alt | cycle special weapons | next fitted row | as before |
| N | turbo boost (card) | **Tab** (scan 0Fh) is nitro; N is never read while driving (Verified, follow-up 2 ▸ 10) | both N and Tab |
| E | eject passenger / package, cancel the fare or mission | drop / throw the passenger out | as before |
| T | next target in a multi-target mission | `0x2FE20`: the wayfinder moves to the next live target (Verified) | not ported |
| F1 / F2 / F3 | look left / forward / right | – | side views; with a side arm the side view is the drive-by screen |
| M | map | map | as before |
| Q / W | high / low resolution mode (the card prints "M" for low, Likely a typo) | `0x3D224` / `0x3D274` swap the renderer routines (Verified) | not ported (modern resolutions) |
| P | pause | pause (Verified: DS:13938); Esc opens the options menu | Esc |
| F10 | curse words | sound 34 | not ported |
| Enter | horn | horn | as before |

## Dashboard
- **Bullet count** for the hood guns is "right above the steering wheel": the beige 3-digit counter (it reads 250 at a new
  game = the 20 mm's 250 rounds in the weapons table).
- **Battery power** = off-road power remaining: the red 2-digit counter (30 at a new game = the smallest battery's 30).
- **Special weapon display** at the top of the screen: the selected special weapon and its ammo.
- Compass, radar (hover vehicles only, not buildings or streets), wayfinder (points at the target, with its name and distance),
  speedometer, vidcom (the passenger's picture), fare meter (time left and the fare's worth; it ticks down once time runs out).

## Fares
- A hailing passenger shows "PASSENGER PICKUP" scrolling along the bottom. Stop next to them and they get in by themselves;
  the map then shows the destination or mission, and you **accept or decline** it.
- E throws an unwanted passenger out.

## Weapons and shops
- Weapons are bought at weapons shops; armour (steel, reinforced steel, plastisteel) and turbo boosts at the repair shop.
- A **side arm** makes the side views the drive-by screen, where Space fires the Uzi. The decomp (follow-up 2 ▸ 5–6): the 33 and
  50 cal headlight guns ("free sub machine gun"); the Uzi is drawn only in the side views with one of them fitted.
