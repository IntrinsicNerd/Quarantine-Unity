# Step 27 — Special jobs (the story missions)

Read `CLAUDE.md`, `docs/DECOMP_LOG.md` "mission scripting" and "closing the remaining unknowns" (job kinds 6 and 9), and step 23's `Guidance.SetTarget` (mission guidance reuses it). Requires steps 24, 25 and 23.

**Scope:** the jobs that make the story. There is no script language: a job is a special fare = a FARE%d.ENC dialogue (A/B variants) + a MISSIL%d.IMG record + a fixed state machine.

## 1. Data (Formats)
- **`MissilFile`:** records separated by `:`, values `,`-prefixed (`load_missil_job_record` `0x454E8`):
  - value 0 = the first value (60 ordinary, 10 = the district's last job, Likely);
  - v0–v3 = the target box in cells;
  - v4 = the pay;
  - v5 = the target count;
  - then 9 values per target actor: x, y, ENEMY.ENC kind, variant/flag, heading, front gun, rear weapon, hit points, cruise.
- **`FareDialogue`:** `/ TITLE` plus 6 quoted lines (offer, refusal, briefing, contents, success, failure), A and B. The first two characters of the offer are the job kind and the MISSIL record, in hex.
- Tests check record counts per district (CITY 7, KCITY 7, PCITY 9, JCITY 11, WCITY 8) and that every job's kind is one of 1, 3, 5, 6, 7, 8, 9. No text is asserted.

## 2. Offer and progress
- A job is offered as the next fare when the cooldown is below 0 (step 25). The offer and refusal lines are shown on the map screen.
- Winning advances the job index; failing or being late sets bit 7, so the B variant is offered next time.
- When the district's last job (first value under 20) is delivered, `DS:38DC` = 0: no more fares. Its success text holds the exit password (step 24 shows it as "known").

## 3. Job kinds (DECOMP_LOG table)
- **1 (boss hit):** one target vehicle from the first actor line at the destination. 50:00 clock. Win when it is destroyed.
- **3 (wipe out):** v5 target vehicles, persistent, attack mode 6 (wander inside the box). 30:00 clock. +v5 × 30 s on the fare limit. Win when all are destroyed.
- **5 (bomb run):** E drops the bomb (`job_drop_package` `0x3224C`: thrown at the cab's velocity ÷ 8, speed 48 forward, −5 up). Win if it lands inside the box. Dropped outside → lost. Clock out first → it goes off in the cab: 100 damage, no pay.
- **7 (delivery):** deliver to the box cell in time for v4. Late pays 0.
- **8 (hoverboy):** a rival hover-boarder (type 11) at the destination. 5:00 clock. Win when it is destroyed. Its behaviour (`0x13614`) is Unknown: decode it first, or mark a stand-in clearly.
- **6 (RING O TREES):** a spawner drops up to 60 gang members, one every 5/12–9/12 s, which land as armed thugs (roadmap B2's droppers and ped combat). Win after 30 kills.
- **9 (DUMP A LUMP):** 15 marker-54 objects (1 hp, persistent) at fixed park positions (`DS:C6C2`). Destroy them all.
- **Job clock:** minutes:seconds, ticked once per second. At 0:00 the game-over path runs (`0x2FBDC(3)`). The HUD message numbers 6–15 (`DS:7156`) show the job's text.
- **Guidance:** set the target with `Guidance.SetTarget`, and show the box on the map and radar.

## 4. Tests
- **Formats:** MISSIL parsing for all five districts, the dialogue split, and the kind/record digits.
- **Batch** (`CampaignTest.JobsBatch`): in KCITY, script the first job of each kind present. Accept it, meet its win condition by direct calls (destroy targets, drop inside the box, deliver), and check the pay and the index advance. A failed run sets bit 7 and the next offer uses the B text (by index). The last job sets the password known.
- **LOOK** at one briefing screen and one HUD job message.

## Acceptance
- Every shipped job kind can be offered, played and won or lost, with the original's pay, clocks and A/B re-offers.
- Commit: `Step 27: special jobs`.
