# Step 13 — Collisions, damage, and live dash readouts

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), `docs/PROGRESS.md` (step 07 cab, step 08 traffic), and `docs/RESEARCH.md`/`docs/TRAFFIC.md` for anything known about damage.

**Scope:** Free Roam gameplay (see ROADMAP). Our own rules wherever the original's are unknown; mark each one "our design" in code comments and the doc.

## 1. Cab vs. world and cars
- Today the cab bounces off walls (ported) and cars are kinematic obstacles. Add **cab ↔ car impacts**: both get pushed apart, cars get knocked off their lane for a moment and then recover. The impact speed drives the damage.
- AI cars hitting the cab from behind (they shouldn't in Calm, but will in step 15's hostile mode) use the same path.

## 2. Damage model (our design until step 11+ decodes the original)
- Cab **integrity 0–100%** (the dash's "100%" readout). Loss = f(impact speed, angle) with a deadzone for scrapes.
- At 0%: the cab is wrecked. Free Roam respawns it at the district Spawn after a short wreck effect (`EXPLO.SPR` + `EXPLO1/2.VOC`). There's no game over.
- Settings: damage multiplier (0 = invulnerable, 0.5, 1, 2), so step 19's QoL list is covered early.

## 3. Dash readouts
- Wire the cockpit overlay's empty displays with sprite digits from the game's fonts or monitor banks (`MONI*.SPR`, `FONT*.SPR`, `CABFONT.SPR`; check which ones the dash uses by eye): speed, integrity %, money (shows 0 in Free Roam unless step 17 is on), clock.
- Draw them in the dash's own pixel grid, so they stay crisp with the pillarbox and stretch HUD modes and under the VGA/CRT filters.

## 4. Feedback
- An impact sound (`IMPACT.VOC`), a screen shake proportional to the hit (with a setting to turn it off), and a dash flash below 25%.

## 5. Tests
- Batch: drive into a wall and into a parked car at 10/30/68 m/s. Integrity drops monotonically with speed, never goes below 0, respawns at 0, and no car ends up inside a wall or under the floor.
- A cockpit render with the readouts filled, compared by eye with the user's reference shot `docs/screenshots/reference/image0001.png`. The digit positions should match.
- Original visuals unchanged apart from the dash readouts. Update the cockpit baseline intentionally and say so.

## Acceptance
- Crashes hurt, the dash shows speed and integrity, and wrecking respawns you.
- Commit: `Step 13: collisions, damage, dash readouts`.
