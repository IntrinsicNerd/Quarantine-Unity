# Step 14 — Hitting pedestrians

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), and `docs/TRAFFIC.md` (the Pedestrians section: frame layout, poses, effects).

**Scope:** Free Roam gameplay. Violent content is part of the original game; keep it toggleable.

## 1. Collisions
- Pedestrians get a small trigger volume. The cab hitting one above ~3 m/s kills them. Below that, they're shoved aside and stumble (a cower frame) and then carry on.
- AI cars never hit pedestrians (they already brake); keep it that way.

## 2. Death presentation (frames from `TRAFFIC.md`)
- On impact: the shot/fall frames (18–21) play out, then the corpse frame stays on the ground. Fast hits (above ~20 m/s) use the gib frames or the `PEDH4` body explosion instead.
- Sounds: `AARGH1–3.VOC` (random), positional.
- A ground **splat decal** (our design: a dark red blob in the district palette; no new art).
- Corpses and decals fade out after a setting (default 60 s, cap 30 at once, pooled).

## 3. Crowd reaction
- Pedestrians within ~20 m of a death flee (the existing flee code), even if the cab is slow.

## 4. Settings
- "Pedestrian hits": On / Off (off = cab passes through, as now). Default On in Free Roam.
- "Gore": Full / Reduced (reduced = corpse frame only, no gibs or splat). The original was violent; the default is Full.
- A Free Roam counter (pedestrians hit) on the debug HUD only. No scoring.

## 5. Tests
- Batch: drive through 10 placed pedestrians at 5, 15 and 40 m/s. The right frames are chosen per speed, corpses lie on the floor (no floating), the pool caps hold, and nothing leaks after 5 minutes.
- An angle check for corpse and death frames (they're front-only poses; billboard them without direction selection).

## Acceptance
- Hitting pedestrians works with the original's frames and sounds, toggleable, with no leaks.
- Commit: `Step 14: pedestrian hits`.
