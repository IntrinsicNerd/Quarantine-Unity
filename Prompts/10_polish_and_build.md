# Step 10 — Polish and standalone build

Read `CLAUDE.md`, `docs/PROGRESS.md` first.

## 1. Audio
- Engine loop on the hovercab (the original loops an engine VOC; Seabrook notes engine bank slot 43, `ENG7.VOC`). Pitch it by speed.
- 3D positional engine sounds on AI cars (low volume, limited voices), plus ambient city sound effects from the VOC set where they fit.
- Music: the original plays CD audio tracks. Step 01 recorded whether the user's image includes them (a bare .iso usually doesn't; BIN/CUE does). If they exist, add an option to play them (rip to WAV/OGG into the runtime cache at import time). Otherwise skip it, and tell the user they'd need a BIN/CUE dump with audio tracks. Never bundle music.

## 2. Bring-your-own-data runtime
The standalone build must not contain game assets. Implement **runtime import**:
- First launch: a screen asking for the Quarantine folder (folder picker + validation via the Formats library), then generating the districts at runtime with the same code the editor importer uses (refactor the importer into Runtime code with a thin Editor wrapper if you haven't already). Cache the generated meshes/textures in `Application.persistentDataPath` for fast later launches.
- Make sure no `_Imported` asset is referenced by any built scene. Write a build-time check that fails the build if one is.

## 3. Optional: texture upscaling
- Add an option to use upscaled textures: a `tools/upscale_textures.ps1` that downloads **Real-ESRGAN ncnn-vulkan** (portable, GPU, no Python), runs it over the exported textures with a model suited to pixel art/low-res game textures, and writes them to a cache folder the runtime can load as an override set.
- Settings toggle: Original / Upscaled. Keep Original the default.
- Watch for upscaling artifacts on textures that tile. Note any that need manual exclusion.

## 4. Performance pass
Profile a full district at 4K with max traffic/peds. Target a stable high frame rate on mid-range hardware. Record numbers in PROGRESS.md. Typical fixes: GPU instancing on billboards, fewer physics raycasts per AI, LOD-free since the geometry is tiny.

## 4b. In-game benchmark (user request, 2026-11-25)
- Runnable by players, not only in the editor: **Settings ▸ Run benchmark** button, plus a `-benchmark [district]` command-line flag for the standalone build (runs, writes results, quits).
- A fixed, repeatable run: a scripted camera fly-through per district (the spawn street view, a drive along a main road, a high oblique overview of the whole district). About 60 s, with traffic and pedestrians at the current settings and a **fixed random seed** so runs compare fairly.
- Uses the current settings (resolution, Visual Mode, every Enhanced toggle, render scale), so it can compare Original vs. Enhanced or one effect on vs. off.
- Results: average fps, average / 1% low / worst frame time (ms), GPU frame time where `FrameTimingManager` provides it, and the triangle and draw-call counts. Show them in an on-screen results panel, and append them to `benchmark_results.csv` in `Application.persistentDataPath` with the settings used and the hardware (GPU, CPU, resolution).
- Reuse the existing timing code (step 06 `BenchmarkBatch`, step 10b `PerfBatch`) rather than writing a third copy.
- Use it for this step's performance pass numbers in PROGRESS.md.

## 5. Build
- Windows x64 standalone build into `Builds/` (gitignored). Write `tools/build.ps1` that runs a batchmode Unity build.
- Write `README.md` at the repo root: what this is, how to run (point it at your own copy of Quarantine), controls, settings, credits (Imagexcel/GameTek for the original; mattseabrook/Quarantine and colinbourassa/quarantine-decode for research), and a clear statement that no game assets are included.

## Acceptance
- A fresh build on a clean folder asks for the data, imports, and plays: the city with traffic and pedestrians at the chosen resolution.
- The build output contains no original game data (search it for known asset signatures, e.g. `IMAGEX`).
- Commit: `Step 10: audio, runtime import, build`.
