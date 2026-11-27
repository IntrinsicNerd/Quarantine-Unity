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

## 2. Reactive aggression ("heat"), a Free Roam option
- **Aggression source** setting: **Fixed** (today: the hostile share is a slider) / **Reactive**.
- In Reactive, a **heat** value rises with your violence. Our design:
  - each pedestrian killed: about +10
  - each attack on a car: about +15 (a ram above the step 13 deadzone, or later step 18 weapon hits)
  - a wreck you cause: more again
- Heat **decays** after a quiet period (default 30 s with no heat-raising act), then falls steadily back to 0 (default about 2 minutes from max). Both times are settings.
- Heat drives the AI. As it rises:
  - the hostile share of drivers climbs (from 0 at no heat up to the Original/Smart maximum)
  - chase radius and ram frequency grow
  - mines drop more often
  - pedestrians flee earlier, and armed peds (the step 09 bank's armed-men frames, if step 18 is done) turn on you
- **Self-defence doesn't count:** hitting a car or pedestrian that is currently aggro'd toward you (hostile and chasing, or attacking) adds **no** heat. You can fight your way out and still cool down.
- Feedback: a small heat meter on the Clean HUD (step 23) and in the F3 line. Original HUD: no new art. Optionally, the dash's unknown red "30" display, if step 11 shows it was a threat level.
- Works with every profile in section 1; Gentle caps heat at 0.

## 3. Tests
- A soak per district and per profile (10 minutes, cars and peds), with three checks:
  - **Shared invariants:** no off-road or in-wall positions, and no car–ped overlaps except the cab's own hits.
  - **Behaviour:** Smart has fewer stuck respawns and queues than Original, and Gentle has zero hostile events.
  - **Calm is unchanged:** Calm numbers match today's soak.
- A live switch during the soak (Calm → Smart → Gentle → Original) with no errors and no teleporting cars.
- Heat batch (scripted), checking each of these:
  - Killing calm peds and ramming calm cars raises heat, and the hostile share follows it.
  - Hitting cars and peds that are already aggro'd leaves heat unchanged.
  - After the quiet period, heat decays to 0 and the hostile share returns to 0.

## Acceptance
- Cars and pedestrians each have Calm, Original, Smart and Gentle profiles, switchable live, and Smart is measurably smarter than Original.
- Reactive aggression ramps up with your violence, ignores self-defence, and fades when you stop.
- Commit: `Step 22: AI profiles`.
