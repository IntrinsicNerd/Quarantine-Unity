# Step 08 — Traffic

Read `CLAUDE.md`, `docs/FORMATS.md`, `docs/PROGRESS.md` first.

Goal: believable AI hovercars driving the streets. This step uses **our own traffic logic** built from the map layout. Copying the original AI exactly is optional step 11.

## 1. Find out what the original does (research, ~1 hour max)
- Re-read the Seabrook docs' "Traffic and pedestrians" notes and any data-file evidence: is there a spawn table, path/node data, per-district vehicle lists? Check sprite names for vehicle sets (how many angles per vehicle? 8? 16?).
- Watch the original running for a few minutes and note: car density, speed, whether cars obey lanes, whether they turn at intersections, how they react to the player. Write the findings to `docs/TRAFFIC.md`.
- If the data contains real path/node info, use it. Otherwise continue with step 2.

## 2. Tile classification tool (Editor window `Quarantine ▸ Tile Classifier`)
- Shows each distinct BlockId used in a district (thumbnail from the step-04/06 renders + top-down) and lets the user/you tag it: `Road`, `Intersection`, `Sidewalk`, `Building`, `Tunnel`, `Garage`, `Other`, plus a road direction/connectivity mask (N/E/S/W).
- **Auto-classify first**: guess from geometry (flat floor with no walls = road, etc.) and the texture used, then let the user fix mistakes by clicking. Highlight the tagged tiles on the district in Scene view.
- Save as a ScriptableObject per district (`TileClassification`). It's derived data with no game assets in it, so it can be committed. Ask the user whether they want that.

## 3. Lane graph
- Generate a directed lane graph from the classification: two lanes per road tile (right-hand traffic unless the original does otherwise), connections through intersections (straight/left/right), dead ends get U-turn links.
- Gizmo visualization: lanes as arrows, nodes as dots, toggle in the debug HUD.

## 4. Vehicles
- Vehicle visuals: if the original cars are **multi-angle sprites**, render them as billboards that pick the frame from the angle between the car's heading and the camera (standard Doom-style 8/16-direction selection). Put this in a reusable `DirectionalBillboard` component; pedestrians use it too. Add an option for later 3D replacements (a prefab slot per vehicle type).
- AI: follow the lane graph with a simple speed controller, keep a following distance (raycast/sensor ahead), pick random turns at intersections, avoid the player, and give up/respawn if stuck.
- Spawning: maintain a target density within a radius around the camera, spawn out of view, despawn far away. With full draw distance you may want cars across the whole district. Make the radius a setting, with a cap on the total count.
- Pooling, so there are no GC spikes.

## Acceptance
- Cars drive continuously around a district for 10+ minutes without piling up, leaving the road, or getting stuck permanently.
- Billboards show the correct angle frames (check by circling a parked test car with the free-fly cam).
- Traffic toggle and density work from the settings menu.
- Commit: `Step 08: tile classifier, lane graph, traffic`.
