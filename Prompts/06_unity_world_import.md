# Step 06 — Import the city into Unity

Read `CLAUDE.md`, `docs/FORMATS.md`, `docs/PROGRESS.md` first. Reuse `DistrictLayout` from the Formats library for all placement math. Don't re-derive it.

## Importer (Editor)
Menu `Quarantine ▸ Import ▸ All Districts` (plus per-district items). Generated assets go under `Assets/_Imported/<District>/`.

1. **Textures**: convert every texture the BLK files reference to a `Texture2D` asset: point filter, clamp/repeat as the original requires, **no compression**, mipmaps **on** (with point filtering this keeps distant surfaces from shimmering at high draw distance). Add a toggle for "mipmaps off" for purists. Pack textures into a few atlases or a `Texture2DArray` if the material count gets large. One material per texture is fine to start.
2. **Block meshes**: one `Mesh` asset per BLK record (floors + walls, correct UVs and normals). Flag-dependent variants (rotation/flip) are applied at placement via transforms, not baked, unless the flags change UVs. If they do, generate variant meshes.
3. **District assembly**: for each MAP, instantiate block meshes per tile, then **combine into chunks** (e.g. 8×8 tiles per chunk, grouped by material) to keep draw calls low. Keep an uncombined "debug" option where each tile is a separate GameObject named `Tile_x_y_Block_N` with a component that shows its raw data in the inspector.
4. **Fixtures**: place street fixtures from BLK placements as separate objects (they may need billboards if they're sprites) with colliders derived from OBJ contact classes.
5. **Colliders**: MeshColliders from simplified wall/floor geometry per chunk, so the hovercab and AI in later steps have something to hit.
6. **Coplanar faces**: apply whatever step 04 found (depth offset or render-queue ordering) so there's no z-fighting.
7. Save each district as a prefab and a scene `Assets/Quarantine/Scenes/District_<Name>.unity`. Also make one `KEMO_All.unity` that loads all districts in their correct relative positions, if the original has a global layout. If districts are separate spaces joined by tunnels, keep them as separate scenes and note it.

## Rendering for "high draw distance / resolution"
- Camera far clip high enough to see an entire district (calculate from the largest district's extent, then add margin).
- Fog: off by default, with a toggle and distance slider (the original almost certainly used heavy fog/short draw distance to hide pop-in).
- Lighting: start unlit/flat-shaded (URP Unlit or Simple Lit with baked ambient) to match the original look. Add an "Enhanced" lighting preset later as an option. Don't make it the default.
- Pixel-art crispness: point filtering everywhere; MSAA on; no TAA/bloom by default.

## Debug tools
- Scene-view overlay (editor window `Quarantine ▸ Tile Inspector`): click any surface → shows tile coords, BlockId, flags, material ID, texture preview.
- Toggle: show chunk boundaries; show colliders.

## Acceptance
- Every district imports in one click, and re-import is idempotent (deletes and regenerates `_Imported/<District>`).
- Flying around in Scene view, the city matches the Explorer's district render from step 04.
- A district holds a high frame rate in Play mode at 1440p/4K with fog off (log draw calls/batches in PROGRESS.md).
- Commit: `Step 06: district importer + scenes`.
