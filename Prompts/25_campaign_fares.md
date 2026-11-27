# Step 25 — Campaign fares (the original's rules)

Read `CLAUDE.md`, `docs/DECOMP_LOG.md` "fares", and step 17's `FareSystem` / `Formats/Fares.cs` (the free roam fares this extends). Requires step 24.

**Scope:** in Campaign, fares follow the decoded rules exactly. Free Roam's fares (step 17) keep their own rules; share code, not behaviour.

## 1. Who hails
- In Campaign, fares come only from MAP markers 60–63 (type-10 actors, `marker_init_m60_m63` `0x1E62C`), spawned by the Original marker scan (`TrafficSystem.ScanMarker`, roadmap B2). They spawn only while `DS:38DC` ≠ 0.
- They alternate two hail frames every 10 frames.
- Ambient hailers (step 09) don't carry fares in Campaign.

## 2. The fare flow (DECOMP_LOG "fares", Verified)
1. **Boarding:** the cab stops in the marker cell (|speed| < 10, dash speed units, Likely). The map screen (step 16) opens and takes the passenger aboard with the BODA portrait (step 17).
2. **Passenger:** either the district's next special job (step 27: when the cooldown `DS:37AC` < 0) or an ordinary fare `rand % 80 + 1` from FARE.ENC.
3. **Destination:** scan the MAP from a cursor that persists between calls. Stop at a marker 60–63 cell when rand < 20 (about 8 %), and repeat until the cell is 8–49 cells from the cab (straight line) and not its own cell.
4. **Price:** d = the rounded distance in cells. base = rate × d (GAME.ENC words 173–177: CITY 20, KCITY 15, PCITY 15, JCITY 30, WCITY 40), price = base + base × (rand(0–15) − 7) / 256.
5. **Time limit:** 30 + rand % 10 s, plus the time factor × (d × 11 / 10) / 100 s (factors in words 178–182: 70, 140, 55, 90, 100). In WCITY while `DS:38DC` < 20 the limit is elapsed + 600 s instead.
6. **Late:** once the limit passes, the fare drops by 10 every second, down to 0. The dash shows the running fare while a passenger is aboard, the cash otherwise (`draw_dash_fare_timer_and_cash` `0x2F3A0`; step 13/16's dash readouts).
7. **Delivery:** the map screen at the destination. On time → paid. Late → the reduced fare is paid (a special job pays 0). Any other cell pays nothing.
8. **Payout:** the cash counts up 5 per frame (1 per frame below 5). Each finished fare lowers the cooldown by 1 (two ordinary fares between jobs).

## 3. Code
- The pure rules go in Formats (`Fares.cs`: price, limit, late decay, destination acceptance), with xUnit tests on fixed RNG values.
- `FareSystem` gets a Campaign rule set selected by `GameMode`. Remove nothing from Free Roam.
- Cash lives in `CampaignState` (step 24).
- The "two more fares on failure" variant (BACKLOG G4) is **not** the original's rule: the original re-offers a failed job's B text after the cooldown. Keep G4 as an optional toggle only if the backlog still asks for it, default off.

## 4. Tests
- **Formats:**
  - price and limit for a 30-cell fare in CITY and KCITY match the DECOMP_LOG examples (about 600; 53–62 s; 30–39 + 46 s);
  - the late decay;
  - the destination rule rejects 7 and 50 cells.
- **Batch** (`CampaignTest.FaresBatch`): in each district, a scripted pick-up at a marker 60–63 cell and delivery on time:
  - cash rises by the price;
  - the cooldown drops;
  - a deliberately late delivery pays the decayed amount;
  - a wrong-cell stop pays 0.

## Acceptance
- Campaign fares pay and time like the original; Free Roam fares are unchanged (re-run `FareTest`).
- Commit: `Step 25: campaign fares`.
