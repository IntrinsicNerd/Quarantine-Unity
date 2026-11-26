# Step 22 — AI profiles for cars and pedestrians

Read `CLAUDE.md`, `docs/ROADMAP.md` (conventions), `docs/TRAFFIC.md` (step 08 car AI, step 09 pedestrian behaviour, step 14 hits, step 15 hostile drivers), and `docs/BACKLOG.md` Q4.

**Scope:** selectable behaviour sets, chosen separately for **cars** and **pedestrians**. Everything is our design unless step 11 has decoded the original's AI. If it has, "Original" follows the decoded rules.

## 1. Profiles
| Profile | Cars | Pedestrians |
|---|---|---|
| **Calm** | Today's Calm traffic: no hostility, brakes for everything. | Today's walkers: wander, flee a fast cab. |
| **Original** | Step 15's Original aggression, tuned to match the original (the review, and step 11 if done). | The original's behaviour as far as known (no smarter than the original). |
| **Smart** | Original's personality without the 1994 limits. Look ahead several cells, plan routes, signal and merge, avoid queues and dead ends, react to the cab's speed and heading, and stop getting stuck. Hostile drivers flank and box you in instead of just tailgating. | Use crosswalks, look before crossing, scatter sideways from a fast cab instead of running along the road, gather and look at wrecks, and hailers step to the kerb as the cab slows. |
| **Gentle** (less aggressive) | No hostile drivers. Cars give way to the cab, keep long gaps and pull aside if you tailgate. | Never step in front of the cab; flee earlier. |

- The settings are **Car AI** and **Pedestrian AI**, each one of the four profiles, and both switch live.
- The step 15 "Traffic aggression" setting becomes Car AI Calm/Original. Migrate the old value and keep the hostile-share slider for Original and Smart.
- Keep each profile as its own data/tuning object over shared movement code. No forked copies of the lane-graph or walkway logic.

## 2. Tests
- A soak per district and per profile (10 minutes, cars and peds), with three checks:
  - **Shared invariants:** no off-road or in-wall positions, and no car–ped overlaps except the cab's own hits.
  - **Behaviour:** Smart has fewer stuck respawns and queues than Original, and Gentle has zero hostile events.
  - **Calm is unchanged:** Calm numbers match today's soak.
- A live switch during the soak (Calm → Smart → Gentle → Original) with no errors and no teleporting cars.

## Acceptance
- Cars and pedestrians each have Calm, Original, Smart and Gentle profiles, switchable live, and Smart is measurably smarter than Original.
- Commit: `Step 22: AI profiles`.
