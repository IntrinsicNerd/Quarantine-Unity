# Step 09 — Pedestrians

Read `CLAUDE.md`, `docs/TRAFFIC.md`, `docs/PROGRESS.md` first. Reuse `DirectionalBillboard`, the tile classification, and the spawning/pooling system from step 08.

## Tasks
1. **Research**: identify pedestrian sprite sets (walk cycles, angles, idle, death/flee if present). Note how the original behaves: wandering, fleeing from the cab, waving for fares. Add the findings to `docs/TRAFFIC.md`.
2. **Sidewalk nav graph**: from `Sidewalk` tiles, build a walkable graph (or bake a Unity NavMesh restricted to sidewalk surfaces; pick whichever is simpler and more robust, and justify the choice in the doc). Crosswalk links across roads at intersections.
3. **Behavior**: wander between random nodes with walk animation timed to speed, occasional idle, flee/scatter when the player's cab gets close and fast. Fare-hailing pedestrians are optional flavor: a ped that stands at the curb waving if that animation exists.
4. **Animation**: frame selection = angle (from `DirectionalBillboard`) × animation frame (from the walk cycle timer). Set the sprite pivot at the feet so they sit on the ground correctly.
5. **Spawning/density**: same system as traffic, with its own settings slider.
6. **Interaction with traffic**: AI cars brake for pedestrians on crosswalks. (Keep it cheap: a sensor check against peds in the lane ahead.)

## Acceptance
- Pedestrians walk the sidewalks of every district, animate correctly from all angles, and scatter from the cab.
- No pedestrians walk inside buildings or float.
- Commit: `Step 09: pedestrians`.
