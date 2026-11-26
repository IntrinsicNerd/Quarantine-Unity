# Step 15 — Hostile traffic and map hazards

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), `docs/TRAFFIC.md` ("What the original does": markers, wall guns, lane table), `docs/BACKLOG.md` Q4, and `docs/FORMATS.md` (MAP marker bits 10–15).

**Scope:** Free Roam gameplay. Behaviour is our design unless the data or step 11 says otherwise; mark it as such.

## 1. Traffic aggression: Calm / Original (BACKLOG Q4)
- **Original** approximates what the review describes: some drivers tailgate and rear-end the cab, ram it from the side, cut in, and occasionally drop mines behind them. Some are "slow drivers" that cause jams (already present).
- Keep it per-car (a share of hostile drivers, default 30% in Original) on top of the step 08 AI. Hostile cars still use the lane graph; they just chase the cab within a radius and accept collisions (step 13 damage).
- Setting: Calm (default) / Original, plus "hostile share".

## 2. Mines from map markers
- MAP markers 1–3 are mines (`docs/TRAFFIC.md`: the init callback is known, with selectors 0/1/2 for the lane position). Spawn them from the markers in view range, exactly like the original's scanner: 5 cells ahead, retired at ±5 cells.
- Use the original's sprites (find the mine banks: `MINE1–4.SPR`, `EMINES.SPR`; check by eye) and an explosion on contact (step 13 damage, `EXPLO.SPR`, sounds).
- Mines dropped by hostile cars (from section 1) use the same object.

## 3. Wall guns
- The per-district block-ID list at `DS:60E8` (CITY: 29, 30, 31, 32; decode the rest from the EXE as step 02 did for textures) places guns at fixed edge offsets. Spawn the turret sprite (`TARGSPR2`, 9 views) there.
- Free Roam behaviour (our design): it tracks the cab within range and fires tracers (`ETRACERS.SPR`) with a hit chance; damage goes through step 13.

## 4. Settings
"Hazards": Off / Mines only / Mines + guns. Default: Mines + guns in Original aggression, Off in Calm.

## 5. Tests
- Batch: a 10-minute soak per district in Original. Hostile cars never leave the road or tunnel through walls, mines spawn and retire within the ±5-cell window, guns only fire in range, and the cab's damage stays consistent.
- The marker → mine count matches the MAP data (KCITY has 211/65/42 type-1/2/3 markers).

## Acceptance
- Original aggression feels like the review's description, Calm stays as now, and both are switchable live.
- Commit: `Step 15: hostile traffic and hazards`.
