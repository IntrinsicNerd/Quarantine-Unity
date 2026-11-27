# Step 26 — Shops: weapons and repair bays

Read `CLAUDE.md`, `docs/DECOMP_LOG.md` "shops", "cab weapons" and "closing the remaining unknowns" (bays are wall faces), and step 18's `WeaponSystem`. Requires step 24 (bays, `CampaignState`).

**Scope:** Campaign shops. Free Roam's weapons sandbox (step 18) keeps its settings; in Campaign the inventory comes from what you buy.

## 1. Bays
- Step 24's `BayTrigger` raises bay type 1 (repair shop) and type 3 (weapons shop). The bays per district are in DECOMP_LOG, e.g. CITY repair = bank 5 images 2–3, weapons = bank 12 images 6–7.
- Entering pauses play and opens the shop screen. Leaving returns the cab outside the bay, facing out.

## 2. Weapons shop (`WEAPKING.IMG`, `BAY*.KPG` optional)
- The stock and prices come from GAME.ENC (words 5–124 → 30 rows × 4: price, damage per hit, max ammo, ammo price per unit) and BSTOCK.ENC (which items each district stocks). Item names and descriptions come from the EXE's text.
- `shop_install_weapon` (`0x1200C`) fits an item with full ammo and selects its row (not row 5). Buying ammo is capped at max ammo (`shop_adjust_quantity` `0x123E8`). The cash is taken on confirm (`shop_confirm_purchase` `0x1284C`).
- One item per row 0–5 (`DS:15B8`: fitted item, ammo).

## 3. Repair shop (`REPAIRMA.IMG`)
- Repairs, armour, batteries and nitro (GAME.ENC words 125–172 → 12 rows × 4). Repair adds quantity × 4 integrity, up to 100. The others fill up to their word 2.

## 4. Campaign weapons
- In Campaign, `WeaponSystem` uses the inventory (rows 0–5) and the decoded per-item stats and reloads (DECOMP_LOG "cab weapons": damage = word 1; reloads from `DS:7038`).
- Ctrl fires the selected row, Alt selects the next fitted row, Space fires the row-5 roof gun.
- Nitro (Tab) and hover hop (Z) use the repair stock.
- The items whose behaviour is still Unknown (photon spinner damage, 22-cal hit code, missile flight numbers) keep step 18's stand-ins, marked in comments.

## 5. Tests
- **Formats:** the GAME.ENC tables parse into 30 + 12 rows with the DECOMP_LOG examples (e.g. ballistic missile damage 10, 50 ammo), and the BSTOCK flags per district match DECOMP_LOG. No item names are asserted in the repo.
- **Batch** (`CampaignTest.ShopsBatch`): give 5000 cash, enter each district's weapons bay and buy the first stocked item and a full load of its ammo. Check that the cash is reduced by exactly price + ammo price × units, the row is fitted and selected, and firing reduces ammo. In the repair bay, buy repairs from 50 % integrity: it rises by quantity × 4, capped at 100.
- **LOOK** at both shop screens in one district: the layout and the text fit.

## Acceptance
- In Campaign you earn cash from fares and spend it in the two shops, and the bought weapons fire with the decoded stats.
- Commit: `Step 26: shops and bays`.
