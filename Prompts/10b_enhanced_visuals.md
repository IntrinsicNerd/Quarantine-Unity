# Step 10b — "Enhanced" visual mode (optional, toggleable)

Read `CLAUDE.md`, `docs/PROGRESS.md` first. Run this after step 07 at the earliest (the settings menu must exist); after step 10 is ideal.

Goal: an optional modern look alongside the default **Original** look, switchable live from the settings menu. Stay on **URP**. Don't switch to HDRP (Unity has put HDRP in maintenance mode with no new features; URP is where development is going).

## Ground rules
- **Original stays the default** and must look identical to before this step. Enhanced is a preset layered on top: a separate URP Volume profile + renderer settings + optional material keyword toggles.
- The source art is small 8-bit textures with lighting painted in and no normal/specular data. Real-time lighting on top of that can look flat or "plastic". Every effect below needs a before/after screenshot pair in `docs/screenshots/enhanced/` (gitignored) so the user can judge each one, and each effect gets its own toggle under Settings ▸ Enhanced.

## 1. Post-processing (URP Volume, cheap, do first)
Tonemapping (Neutral/ACES selectable), color grading with a few LUT presets ("Original-ish", "Neon noir", "Smog"), bloom (tuned so only bright/emissive pixels glow), SSAO (helps the blocky geometry read as solid), vignette, film grain, optional motion blur and chromatic aberration (off by default). Use URP's built-in upscaler (STP, if the installed Unity version has it) for the render-scale option.

## 2. Auto-generated material maps (the biggest payoff)
Write an import-time step (Editor + runtime importer, same code) that derives extra maps from the original textures. No hand-authoring.
- **Emissive masks from palette indices.** Many DOS games reserve palette ranges for "lit" colors (windows, neon, lamps, signs). Analyze the palette and texture usage. Build an Explorer view (step 03 tool) that highlights chosen palette indices across all textures so the user can pick which indices glow. Save the choice as a small committed config (indices only, no art). Generate emissive textures from those indices. Combined with bloom, this makes a night-city look without touching the art.
- **Normal/height maps**: derive from luminance (Sobel), with a strength slider. Toggleable, since it can look wrong on painted detail.
- **Roughness**: flat per-material default, with road/floor surfaces slightly glossier.

## 3. Lighting
- **Time of day** preset: Day / Dusk / Night (directional light + ambient + sky color). Night pairs with the emissive masks.
- **Street lights**: spawn point/spot lights at street-fixture placements whose fixture type looks like a lamp (tag fixture types in a small config, like the tile classifier). Use URP **Forward+** so hundreds of lights are affordable; cap the shadowed count.
- Headlights on the hovercab and on AI cars (cheap spot lights, no shadows on AI cars).
- Realtime shadows from the directional light; cascade settings tuned for the full draw distance.

## 4. Atmosphere
- Height/distance fog with color matched to time of day (separate from the Original mode's fog toggle).
- Optional volumetric-style light shafts/fog: URP has no built-in volumetrics, so implement a simple custom renderer feature or use a well-maintained open-source URP volumetric fog package (check the license, prefer MIT). Off by default.
- Optional rain: particle rain + wet-road shader (darken albedo, raise smoothness, screen-space reflection via a small custom renderer feature or reflection probes). Off by default.

## 5. Retro filters (cheap, people love these)
A post-process "Display" option: None / CRT (scanlines, slight curvature, phosphor mask) / VGA (render at 320×200 internally with point upscale and palette-quantize the output). These double as a fun "show the client the original vs. modern" comparison.

## 6. Performance
Enhanced must still run well at 1440p on mid-range hardware. Record frame times for Original vs. Enhanced (each sub-option) in PROGRESS.md.

## Acceptance
- Settings has Visual Mode: Original / Enhanced, plus per-effect toggles; switching is live and persists.
- Original mode is pixel-identical to before this step (compare screenshots).
- Before/after screenshots exist for each effect, for the user to review with the client.
- Commit: `Step 10b: optional enhanced visual mode`.
