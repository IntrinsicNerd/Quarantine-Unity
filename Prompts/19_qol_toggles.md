# Step 19 — Quality-of-life toggles

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), and **`docs/BACKLOG.md`** (the Q items and the gameplay G items that apply to Free Roam).

**Scope:** settings that make Free Roam more comfortable. Each is a toggle; the default is the original's behaviour unless the user says otherwise.

## Toggles (skip any an earlier step already delivered; note which)
- **Q1 Collision bounce strength:** Original (25%) … Soft. `HovercabTuning` already has the value; expose it in Settings.
- **Q2 Hover drift:** Original / Arcade grip. Our cab doesn't model drift yet (PROGRESS step 07), so add the original's slide (Seabrook's `driving.js` notes, if they cover it) as the "Original" setting, and keep today's grip as "Arcade".
- **Q3 Rear-view mirror / look back:** a small rear camera inset in the dash area (Original HUD) or the top centre (Clean HUD), plus a hold-to-look-back key.
- **G1 Damage multiplier / invulnerable:** check step 13 already covers it.
- **G6 Unlimited ammo, unlimited battery (no power-grid limit), nitro always available:** the battery and nitro only exist if a step adds them. Otherwise note "n/a until Phase C".
- **Camera:** an optional chase camera (third person) alongside the cockpit view, using the cab's sprite (`CAB1SPR`, step 08 directional billboard) or a later 3D replacement slot.
- **Accessibility:** a subtitle size for the fare dialogue (step 17), and turning off screen shake and flashes (step 13).

## Tests
- Settings round-trip for every new field (the existing SettingsBatch pattern).
- The drift setting: a scripted slalom shows a measurably wider path in Original than in Arcade, and Arcade matches today's numbers.

## Acceptance
- Every applicable BACKLOG item is either a working toggle or explicitly noted as n/a, in `docs/BACKLOG.md`.
- Commit: `Step 19: quality-of-life toggles`.
