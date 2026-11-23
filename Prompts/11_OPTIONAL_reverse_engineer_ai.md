# Step 11 (OPTIONAL) — Reverse-engineer the original traffic & pedestrian logic

Only do this if the client wants the AI to behave *exactly* like the original. Read `CLAUDE.md`, `docs/TRAFFIC.md`, `docs/PROGRESS.md` first.

## Tooling (install yourself, note in `docs/SETUP.md`)
- **Ghidra** (latest release from the official GitHub, plus a compatible JDK, e.g. `winget install EclipseAdoptium.Temurin.21.JDK`).
- An **LE/LX executable loader** for Ghidra. The game EXE is a 32-bit Linear Executable for DOS4GW, built with Watcom C/C++. Search GitHub for a maintained Ghidra LX/LE loader extension that matches the installed Ghidra version and install it. If none builds, fall back to unwrapping the LE with a DOS extender tool and loading the raw 32-bit image at the right base.
- Watcom calling convention: Watcom passes arguments in registers (EAX, EDX, EBX, ECX). Set this up in Ghidra (a custom calling convention / `__watcall` spec if available) or the decompiler output will be badly wrong.
- **DOSBox-X or DOSBox debugger build** for runtime confirmation (breakpoints, memory watch).

## Method
1. Load the EXE, apply known addresses from the Seabrook docs (they cite offsets such as the MAP/BLK filename pointers and load routines) and label them.
2. Find the AI update loop: start from the vehicle/pedestrian sprite loading, or from per-frame entity tables, and follow the cross-references. Name functions as you go and export a symbol map to `docs/re/symbols.csv` (addresses + names only, no code dumps of the original).
3. Document behavior, not code: write `docs/re/TRAFFIC_AI.md` describing the original's algorithms in plain language and pseudocode: spawn rules, path choice, speeds, reactions to the player, despawn rules, any per-district tables in the data files.
4. Confirm key findings at runtime in the DOSBox debugger (e.g. watch an entity's position/state fields change).
5. Reimplement in Unity as an alternate AI mode (`AI Mode: Ambient (ours) / Original`) using the documented behavior. Keep our step 08/09 systems as the fallback.

## Legal hygiene
Clean-room style: the RE notes describe behavior; the Unity code is written from the notes. Don't paste decompiled code into the repo.

## Acceptance
- `docs/re/TRAFFIC_AI.md` explains the original logic with confidence levels.
- The "Original" AI mode matches the original side-by-side to the user's satisfaction.
- Commit: `Step 11: original AI behavior (RE-informed)`.
