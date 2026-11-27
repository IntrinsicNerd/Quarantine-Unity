# Step 24 — Campaign foundation: mode, progress, district order, exit gate

Read `CLAUDE.md`, `docs/ROADMAP.md` (Phase C), and `docs/DECOMP_LOG.md` sections "bays, the exit password and the district order", "mission scripting" and "fares". Everything here is decoded; where a rule says Likely or Unknown, keep it behind a clearly named constant and say so in a comment.

**Scope:** the skeleton the other campaign steps hang on. No new fares, jobs or shops here (steps 25–27). Free Roam must behave exactly as before.

## 1. Mode and progress state
- `GameMode.Campaign` beside Free Roam (step 12's `GameMode` setting and title menu). "New campaign" starts in **KCITY** with the starting cash from GAME.ENC word 0 (10).
- A `CampaignState` class (plain C#, serialisable, no Unity types) holding what the original keeps:
  - the district index;
  - the cash;
  - the job progress byte per district (`DS:38D8`: the low 7 bits = next job index, bit 7 = offer the B variant);
  - the fare cooldown (`DS:37AC`);
  - the cab's weapon inventory rows 0–5 and the repair stock (`DS:15B8`, `DS:258C`);
  - hit points.
- Put the pure rules (job counts per district `DS:AE3D` = CITY 7, KCITY 7, PCITY 9, JCITY 11, WCITY 8; the order table `DS:6DA0`) in `Quarantine.Formats` (`Campaign.cs`), with xUnit tests against SKIPIT.EXE where the bytes are tables.

## 2. District order and the SCITY tunnel
- The order is **KCITY → PCITY → CITY → JCITY → WCITY → ending** (`DS:6DA0[saved]` = 3, 2, 0, 4, 1).
- Leaving a district goes through the SCITY access tunnel (`enter_access_tunnel` `0x2C750`):
  - save the current district;
  - load SCITY;
  - place the cab at the tunnel start for the district it came from (`DS:6D78`: CITY (3, 1), KCITY (58, 7), PCITY (85, 4), JCITY (90, 2), WCITY (118, 3)).
- The tunnel exit is request 4, raised when the cab's block's state byte (`DS:A1570`, filled by `reset_district_state_table` from `DS:AE20`) is above 0x94. Decode which SCITY blocks those are from the table at `DS:AE20` before building it; if that can't be pinned down, use the tunnel's far end cell and mark it Likely.
- Reaching the exit loads the next district. From WCITY it plays the ending (step 28; a stub screen here).

## 3. The exit gate (bay type 4)
- Bays are wall faces: `check_enter_bay` (`0x26514`) matches the texture bank/image of the wall the cab last touched against the district's bay table (`DS:625C`: bank, image, type; 99 ends). Port the table reading into Formats (with a test that it lists the decoded bays per district), and a Unity `BayTrigger` that raises bay type 1/3/4 when the cab touches such a wall.
- Bay type 4 opens the exit password screen (`run_exit_password_screen` `0x12D04`):
  - up to 40 characters, compared with the district's string (`DS:413C`) as a prefix match, upper-cased (the screen only types capitals);
  - 3 tries: "INCORRECT...2 ATTEMPTS LEFT", "THIS IS YOUR FINAL ATTEMPT", then the screen closes;
  - Escape aborts;
  - right: "ACCESS TUNNEL OPENED" (WCITY: "EXTERNAL ACCESS GRANTED"), then the tunnel.
- Read the passwords and messages from SKIPIT.EXE at run time, never into the repo.
- In Campaign the password is only *known* once the district's last job is won (step 27). Until then the screen still works if the player types it.
- The BAYLINK.KPG animation is optional here.

## 4. Settings and debug
- A debug panel (Campaign only): the district, job index, cash and cooldown; buttons "next district", "give password", "+1000 cash".
- Free Roam ignores `CampaignState` completely.

## 5. Tests
- **Formats:** the order table, job counts, tunnel starts, bay tables and password table offsets, read from SKIPIT.EXE (`GameDataFact`). No strings are asserted in the repo; check lengths and the 99/0 terminators.
- **Batch** (`CampaignTest.FoundationBatch`): new campaign → KCITY with 10 cash. Touch KCITY's exit wall with the correct password → SCITY at (58, 7). Drive to the tunnel end → PCITY. Repeat through WCITY → the ending stub. A wrong password three times closes the screen. Free Roam district switching is unchanged (re-run `FreeRoamTest`).

## Acceptance
- A campaign can be started, passwords open the tunnels, and the five districts follow in the original's order to an ending stub. Free Roam is untouched.
- Commit: `Step 24: campaign foundation`.
