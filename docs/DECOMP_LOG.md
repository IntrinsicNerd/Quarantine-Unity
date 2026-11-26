# Decompilation log (step 11, branch ClC/step11-decomp)

Working log for reverse-engineering `SKIPIT.EXE` in Ghidra. Findings that hold up move to `docs/RESEARCH.md` / `docs/TRAFFIC.md`.
Confidence: **Verified** (read from the bytes / decompiled and checked), **Likely**, **Unknown**.
Setup: `docs/SETUP.md` ▸ Ghidra. Function names partly come from Seabrook's disassembly (MIT), applied by `tools/ghidra_scripts/ApplyQuarantineLabels.java`.

## 2026-11-26: setup
- `SKIPIT.EXE`: MZ stub + **LE** header at file `0x2998` (DOS/4GW; `DOS4GW.EXE` sits next to it). Ghidra 12.1.4 + LxLoader imports it as "Linear Executable (LE-Style DOS)", x86:LE:32. Auto-analysis finds 1,094 functions; entry `0x539F0`.
- LE objects (from the object table, matches the loader): 1 = code, base `0x10000`, file `0x2A600`; 2 = 16-bit gameport code, base `0x70000`, file `0x7C600`; 3 = data, base `0x80000`, file `0x7D600`. **Verified.**
- `DS:xxxx` in our docs = data-object offset = Ghidra `0x80000 + xxxx`. **Verified** (the label script's marker-table self-check passes; `Textures.cs` reads the same offsets from file `0x7D600`).
- Labels applied: 196 Seabrook function names (non-provisional ones), 18 DS tables, 31 distinct spawn-marker init callbacks (`marker_init_mNN[_mNN]`, named by the markers that use them).

### Discrepancy: marker callback addresses (docs/TRAFFIC.md)
- `docs/TRAFFIC.md` says markers 1–3 use callback `0x3C758`. That's the raw u32 in the file at `DS:5D70`. The LE fixup for that slot makes it **`0x4C758`** at run time (the loader applies it; Ghidra shows `0x4C758`).
- Check: `0x4C758` starts with `53 52 55 89 E5` (push ebx/edx/ebp; mov ebp,esp), a Watcom prologue. `0x3C758` is mid-instruction. **Verified.**
- So every code pointer read raw from the data object is 0x10000 low. Raw callbacks elsewhere in TRAFFIC.md (the table dump) need the same +0x10000. Seabrook addresses (`0x44D40` etc.) are already run-time addresses.

## Next
- Step 11 proper: traffic AI and pedestrian AI routines, then the marker callbacks (`marker_init_*`), per `Prompts/11_OPTIONAL_reverse_engineer_ai.md`.
