# Step 18 (OPTIONAL) — Weapons sandbox

Only do this if the user opts in (the runner marks it SKIPPED until then). Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), and `docs/TRAFFIC.md`.

**Scope:** Free Roam weapons with **guessed** stats (our design). Real stats need step 11+ to decode `BSTOCK.ENC`/`ENEMY.ENC` and the EXE's weapon tables; replace the guesses then.

## 1. Weapons
- From the sprites and sounds in the data (identify by eye and name): hood guns (`CITYGUN.SPR`, `GUN1.NEW`, `HOODGUN.VOC`), uzi (`UZISPR`, `UZISPR2`), missiles (`MISSILE1–3.SPR`), plasma (`PLASMA1–4.SPR`, `EPLASMA`), flamethrower (`FIRE.SPR`, `FLAMTHRO.VOC`), mines (`MINE*.SPR`), muzzle flash (`MFLASH.SPR`), explosions (`EXPLO.SPR`).
- Each weapon: fire rate, projectile speed, damage, ammo (settings: Unlimited / Limited).
- Show it in the cockpit the way the original does (the weapon sprite mounted on the dash/hood, if the art supports that).

## 2. Targets
- Cars: integrity per car, then destroyed (explosion, wreck sprite if one exists, otherwise fade) and respawned later.
- Pedestrians: step 14 death presentation.
- Wall guns and blimps: destroyable.
- Hostile cars return fire only in Original aggression (step 15).

## 3. Settings
"Weapons": Off (default) / On; "Ammo": Limited / Unlimited.

## 4. Tests
- Batch: fire every weapon at a car, a pedestrian and a wall. Projectiles hit, damage applies, and pooled projectiles and explosions don't leak over a 5-minute soak. Frame time stays within the step 10 performance budget.

## Acceptance
- Every weapon found in the data fires and hits, toggleable and off by default.
- Commit: `Step 18: weapons sandbox`.
