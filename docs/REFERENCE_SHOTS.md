# Taking reference screenshots from the original game (step 04)

We compare our rebuilt city against these. About 10 minutes.

1. Run `tools\run_original.bat`. In DOSBox, click the window to capture the mouse; press **Ctrl+F10** to release it.
2. Start a **New Game**. You spawn in the Downtown Core (KCITY) at cell (135, 19), facing east.
3. Take a screenshot with **Ctrl+F5**. Each press saves two PNGs into `docs\screenshots\reference\`: an exact 320×200 `-raw` image and an upscaled one. That folder is gitignored, because it holds game art.
4. Grab these shots. Stand still for each, and note what you did in `docs\screenshots\reference\notes.txt` (e.g. "shot 3: drove 2 blocks north from spawn, facing north").
   1. **The spawn view.** Take it immediately, before moving. This one matters most, because we know the exact position and heading.
   2. Spawn, after turning 90° left (facing north).
   3. Spawn, after turning 180° (facing west).
   4. The structure just east of spawn (an upper deck/ramp). Drive up close.
   5. Anything distinctive within a few blocks: a garage, a tunnel entrance, a big sign or a landmark building.
   6. The in-game city map (the KEMOMAP overlay), opened with its key from the manual or the instrument panel.
5. Close DOSBox and tell Claude "shots are ready".

Tips:
- Drive slowly with the arrow keys. **Z** is the hover boost.
- If the game asks a copy-protection question (a word from the manual), the answers are in `C:\Games\Quarantine_dosrip\Manual\MANUAL.TXT`.
