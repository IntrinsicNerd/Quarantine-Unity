using System;
using System.Collections.Generic;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 22 batches (docs/TRAFFIC.md "AI profiles"). The cab is scripted along the lanes at 20 m/s (invulnerable).
    /// <para><c>-executeMethod Quarantine.Editor.AiProfileSoakTest.ProfileSoakBatch -dataPath dir [-minutes 10] [-out log]</c>:
    /// every district × Calm/Original/Smart/Gentle (cars and peds on the same profile), then a live switch
    /// Calm → Smart → Gentle → Original per district. Fails on: a car off the road, a ped in a wall or off the floor for 1 s,
    /// a car within 1 m of a ped, a car or ped jumping more than 3 m in a tick (teleport), an error logged, any hostile event
    /// in Gentle, or Smart not below Original on stuck respawns and queues (per car-minute, all districts together).</para>
    /// <para><c>-executeMethod Quarantine.Editor.AiProfileSoakTest.HeatBatch -dataPath dir [-out log]</c>: reactive heat.</para>
    /// </summary>
    public static class AiProfileSoakTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };
        static readonly AiProfile[] Profiles = { AiProfile.Calm, AiProfile.Original, AiProfile.Smart, AiProfile.Gentle };

        sealed class Stats { public double carMinutes, queuedCarTicks, junctionCarTicks, carTicks; public int stuck, hostile; }

        public static void ProfileSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 10;
            var totals = new Dictionary<AiProfile, Stats>();
            foreach (var p in Profiles) totals[p] = new Stats();
            int errors = 0;
            void OnLog(string msg, string trace, LogType type) { if (type == LogType.Error || type == LogType.Exception) { errors++; if (errors <= 5) log.AppendLine("  LOGGED ERROR: " + msg); } }
            Application.logMessageReceived += OnLog;
            try
            {
                var g = TrafficTest.Data();
                var only = BatchArgs.Get("-profiles"); var dist = BatchArgs.Get("-districts");
                foreach (var stem in dist != null ? dist.Split(',') : Districts)
                {
                    foreach (var p in Profiles) if (only == null || only.Contains(p.ToString())) pass &= Soak(stem, g, p, minutes, log, totals[p]);
                    pass &= LiveSwitch(stem, g, log);
                }
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            Application.logMessageReceived -= OnLog;
            log.AppendLine("Per car-minute, all districts:");
            foreach (var p in Profiles)
            {
                var s = totals[p];
                log.AppendLine($"  {p,-8}: stuck respawns {s.stuck} = {Per100(s.stuck, s.carMinutes):0.00} per 100 car-min, queued {Share(s.queuedCarTicks, s.carTicks):P2} of car-ticks, " +
                               $"junction waits {Share(s.junctionCarTicks, s.carTicks):P2}, hostile events {s.hostile}, car-minutes {s.carMinutes:0}");
            }
            var sm = totals[AiProfile.Smart]; var og = totals[AiProfile.Original];
            bool smarter = Per100(sm.stuck, sm.carMinutes) < Per100(og.stuck, og.carMinutes) || (sm.stuck == 0 && og.stuck == 0);
            bool fewerQueues = Share(sm.queuedCarTicks + sm.junctionCarTicks, sm.carTicks) < Share(og.queuedCarTicks + og.junctionCarTicks, og.carTicks);
            bool gentle = totals[AiProfile.Gentle].hostile == 0;
            log.AppendLine($"Smart < Original: stuck {(smarter ? "yes" : "NO")}, queues + junction waits {(fewerQueues ? "yes" : "NO")}; Gentle hostile events {totals[AiProfile.Gentle].hostile}; errors logged {errors}");
            pass &= smarter && fewerQueues && gentle && errors == 0;
            log.AppendLine(pass ? "AI PROFILE SOAK PASS" : "AI PROFILE SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static double Per100(double n, double carMinutes) => carMinutes > 0 ? 100 * n / carMinutes : 0;
        static double Share(double n, double of) => of > 0 ? n / of : 0;

        /// <summary>Opens a district with the combat parts the Original profile needs, the cab invulnerable.</summary>
        static TrafficSystem Open(string stem, GameData g, out PlayerRig rig, out HazardSystem h)
        {
            var t = TrafficTest.Open(stem, g, out rig);
            var cab = rig.cab;
            if (!cab.TryGetComponent(out CabDamage dmg)) dmg = cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            if (!rig.TryGetComponent(out h)) h = rig.gameObject.AddComponent<HazardSystem>();
            h.rig = rig; h.Init(g);
            var s = rig.Settings;
            s.damageMultiplier = 0; s.enemyWeapons = true; s.markerActors = true;
            return t;
        }

        /// <summary>The scripted cab: along the lanes at 20 m/s (traffic's own random turns), its speed set so cars see it move.</summary>
        sealed class Driver
        {
            readonly TrafficSystem t; readonly System.Random rnd; int edge; float s;
            public Driver(TrafficSystem t, int seed) { this.t = t; rnd = new System.Random(seed); edge = t.RandomLaneEdge(rnd); }
            public void Step(PlayerRig rig, float dt)
            {
                const float speed = 20;
                s += speed * dt;
                while (s >= t.LaneEdgeLength(edge)) { s -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, s, out var cf);
                rig.cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); rig.cab.speed = speed;
                rig.PlaceCamera();
            }
        }

        static int HostileEvents(TrafficSystem t) =>
            t.HostileHits + t.MinesDropped + t.FrontShots + t.RearShots + t.FlatOutTicks + t.HostileShots + t.peds.PedShots + t.peds.PedGrenades + t.peds.ThugsDropped;

        /// <summary>Teleports this tick: cars or peds that moved more than 3 m since the tick began (a respawn starts at prevPos).</summary>
        static int Jumps(TrafficSystem t, StringBuilder log)
        {
            int n = 0;
            foreach (var c in t.cars) if (c.active && (c.pos - c.prevPos).sqrMagnitude > 9f && n++ < 3) log?.AppendLine($"    car jump {(c.pos - c.prevPos).magnitude:0.0} m: hostile {c.hostile} side {c.side:0.0} knock {c.knock.magnitude:0.0} block {c.block} parked {c.parked} flyer {c.flyer} speed {c.speed:0.0}");
            foreach (var p in t.peds.peds) if (p.active && (p.pos - p.prevPos).sqrMagnitude > 9f && n++ < 3) log?.AppendLine($"    ped jump {(p.pos - p.prevPos).magnitude:0.0} m: state {p.state} fleeing {p.fleeing} combat {p.combat}");
            return n;
        }

        static bool Soak(string stem, GameData g, AiProfile profile, float minutes, StringBuilder log, Stats total)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var t = Open(stem, g, out var rig, out var h);
            var s = rig.Settings;
            s.carAi = profile; s.pedAi = profile;
            var peds = t.peds;
            var drive = new Driver(t, 22);
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt), sample = Mathf.RoundToInt(1 / dt);
            var hits = new RaycastHit[16];
            var badWall = new Dictionary<PedestrianSystem.Ped, int>(); var badFloor = new Dictionary<PedestrianSystem.Ped, int>();
            int offRoad = 0, overlaps = 0, jumps = 0, wallRuns = 0, floorRuns = 0, maxHostileCars = 0;
            double queued = 0, junction = 0, carTicks = 0;
            for (int k = 1; k <= ticks; k++)
            {
                drive.Step(rig, dt);
                t.Tick(dt, rig.cam);
                h.Tick(dt);
                if (k > 1) jumps += Jumps(t, jumps < 3 ? log : null);
                queued += t.Queued; junction += t.JunctionWaits;
                int moving = 0, hostileCars = 0;
                foreach (var c in t.cars) if (c.active && !c.parked) { moving++; if (c.hostile) hostileCars++; }
                carTicks += moving; maxHostileCars = Mathf.Max(maxHostileCars, hostileCars);
                foreach (var c in t.cars)
                {
                    if (!c.active) continue;
                    foreach (var p in peds.peds)
                    {
                        if (!p.active) continue;
                        var d = p.pos - c.pos;
                        if (Mathf.Abs(d.y) < 3 && d.x * d.x + d.z * d.z < 1f) { if (overlaps++ < 3) log.AppendLine($"    overlap: car speed {c.speed:0.0} block {c.block} parked {c.parked} hostile {c.hostile} side {c.side:0.0}, ped state {p.state} at {p.pos}"); }
                    }
                }
                if (k % sample != 0) continue;
                t.SyncTransforms();
                foreach (var c in t.cars)
                    if (c.active && !c.flyer && !c.parked && !t.IsRoadCell(c.pos, out _, out _)) offRoad++;
                foreach (var p in peds.peds)
                {
                    if (!p.active || p.drop > 0) { badWall.Remove(p); badFloor.Remove(p); continue; }
                    var e = DistrictLayout.UnityToEngine(new NVec3(p.pos.x, p.pos.y, p.pos.z) * QuarantineWorld.EngineUnitsPerMetre);
                    bool wall = peds.Probe.WallDistance(e.X, e.Y, e.Z) < SidewalkGraph.Clearance * 0.9f;
                    int n = Physics.RaycastNonAlloc(p.pos + Vector3.up * 1.5f, Vector3.down, hits, 50f, rig.cab.mask, QueryTriggerInteraction.Ignore);
                    float best = float.NaN;
                    for (int i = 0; i < n; i++)
                        if (!hits[i].collider.transform.IsChildOf(t.transform) && hits[i].normal.y > 0.7f && (float.IsNaN(best) || hits[i].point.y > best)) best = hits[i].point.y;
                    bool off = float.IsNaN(best) || Mathf.Abs(best - p.pos.y) > 0.3f;
                    if (Run(badWall, p, wall)) wallRuns++;
                    if (Run(badFloor, p, off)) floorRuns++;
                }
            }
            int hostile = HostileEvents(t) + (profile == AiProfile.Gentle ? maxHostileCars : 0);
            double carMinutes = carTicks * dt / 60;
            total.carMinutes += carMinutes; total.carTicks += carTicks; total.queuedCarTicks += queued; total.junctionCarTicks += junction;
            total.stuck += t.StuckRespawns; total.hostile += hostile;
            bool ok = offRoad == 0 && overlaps == 0 && jumps == 0 && wallRuns == 0 && floorRuns == 0 && (profile != AiProfile.Gentle || hostile == 0) && t.LiveCars > 0;
            log.AppendLine($"{stem} [{profile}]: avg cars {carTicks / ticks:0.0}, stuck respawns {t.StuckRespawns} ({Per100(t.StuckRespawns, carMinutes):0.00}/100 car-min; " +
                           $"none/junction/car/player/ped {string.Join("/", t.StuckBy)}), queued {Share(queued, carTicks):P2}, junction waits {Share(junction, carTicks):P2}, " +
                           $"off-road {offRoad}, car-ped overlaps {overlaps}, jumps {jumps}, ped wall/floor runs ≥1 s {wallRuns}/{floorRuns}, " +
                           $"hostile events {HostileEvents(t)} (max hostile cars {maxHostileCars}), flee {peds.FleeEvents}, kerb hails {peds.KerbHails}, gathers {peds.GatherEvents}, " +
                           $"killed {peds.Killed}, {sw.Elapsed.TotalSeconds:0} s wall → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        /// <summary>Counts consecutive 1 s bad samples per ped; true once when a run reaches 2 samples (≥ 1 s).</summary>
        static bool Run(Dictionary<PedestrianSystem.Ped, int> runs, PedestrianSystem.Ped p, bool bad)
        {
            if (!bad) { runs.Remove(p); return false; }
            runs.TryGetValue(p, out int n);
            runs[p] = ++n;
            return n == 2;
        }

        /// <summary>Calm → Smart → Gentle → Original, 30 s each, switched live in one session.</summary>
        static bool LiveSwitch(string stem, GameData g, StringBuilder log)
        {
            var t = Open(stem, g, out var rig, out var h);
            var s = rig.Settings;
            var order = new[] { AiProfile.Calm, AiProfile.Smart, AiProfile.Gentle, AiProfile.Original };
            var drive = new Driver(t, 23);
            float dt = 1f / t.tuning.tickRate;
            int per = Mathf.RoundToInt(30 / dt), jumps = 0, offRoad = 0, gentleHostile = 0;
            var live = new List<string>();
            for (int k = 0; k < per * order.Length; k++)
            {
                var p = order[k / per];
                s.carAi = p; s.pedAi = p;
                drive.Step(rig, dt);
                int before = HostileEvents(t);
                t.Tick(dt, rig.cam);
                h.Tick(dt);
                if (k > 0) jumps += Jumps(t, jumps < 3 ? log : null);
                if (p == AiProfile.Gentle) { gentleHostile += HostileEvents(t) - before; foreach (var c in t.cars) if (c.active && c.hostile) gentleHostile++; }
                if (k % per == per - 1)
                {
                    foreach (var c in t.cars) if (c.active && !c.flyer && !c.parked && !t.IsRoadCell(c.pos, out _, out _)) offRoad++;
                    live.Add($"{p} {t.LiveCars} cars/{t.peds.LivePeds} peds");
                }
            }
            bool ok = jumps == 0 && offRoad == 0 && gentleHostile == 0;
            log.AppendLine($"{stem} [live switch]: {string.Join(" → ", live)}; jumps {jumps}, off-road {offRoad}, Gentle hostile {gentleHostile} → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        // ---------- Heat ----------
        public static void HeatBatch()
        {
            var log = new StringBuilder();
            bool pass;
            try { pass = Heat(TrafficTest.Data(), log); }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "HEAT PASS" : "HEAT FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool Heat(GameData g, StringBuilder log)
        {
            var t = Open("CITY", g, out var rig, out var h);
            var s = rig.Settings; var heat = t.Heat; var peds = t.peds;
            s.carAi = AiProfile.Smart; s.pedAi = AiProfile.Smart; s.hostileShare = 1f; s.hazards = Hazards.Off;
            s.aggressionSource = AggressionSource.Reactive; s.heatQuietSeconds = 120; s.heatDecaySeconds = 10;
            float dt = 1f / t.tuning.tickRate;
            bool ok = true;
            void Run(float seconds) { for (int k = Mathf.RoundToInt(seconds / dt); k > 0; k--) { t.Tick(dt, rig.cam); h.Tick(dt); } }
            void Check(string what, bool cond) { log.AppendLine($"  {(cond ? "ok  " : "FAIL")} {what}"); ok &= cond; }
            int HostileCars() { int n = 0; foreach (var c in t.cars) if (c.active && c.hostile) n++; return n; }
            bool SharePolicy() { float sh = t.EffectiveShare; foreach (var c in t.cars) if (c.active && !c.parked && c.hostile != (c.hostileRoll < sh)) return false; return true; }
            TrafficSystem.Car Calm() { foreach (var c in t.cars) if (c.active && !c.hostile && !c.parked && c.bumpCooldown <= 0) return c; return null; }
            PedestrianSystem.Ped CalmPed() { foreach (var p in peds.peds) if (p.active && p.combat == OriginalAi.PedCombat.None) return p; return null; }
            void Ram(TrafficSystem.Car c) => rig.cab.ReportImpact(c.go.GetComponent<Collider>(), c.fwd, -c.fwd * 12f); // closing 12 m/s > the 5 m/s deadzone
            Vector3 Mid(TrafficSystem.Car c) => c.pos + Vector3.up * (t.tuning.hover + t.tuning.colliderSize.y / 2);

            Run(10);
            Check($"start: heat {heat.Value}, hostile cars {HostileCars()} of {t.LiveCars}, share {t.EffectiveShare}", heat.Value == 0 && HostileCars() == 0);
            for (int i = 0; i < 3; i++) { var p = CalmPed(); if (p != null) peds.ShootPeds(p.pos, p.pos, 0.2f, false, HitMode.Nearest); }
            Check($"3 calm peds killed: heat {heat.Value} (want 30), killed {peds.Killed}", Mathf.Approximately(heat.Value, 30));
            var rammed = Calm(); Ram(rammed);
            Check($"calm car rammed: heat {heat.Value} (want 45)", Mathf.Approximately(heat.Value, 45));
            var shot = Calm(); t.ShootCars(Mid(shot), Mid(shot), 0.2f, 1, HitMode.Nearest, null);
            Check($"calm car shot (not wrecked): heat {heat.Value} (want 60)", Mathf.Approximately(heat.Value, 60));
            Ram(rammed);
            Check($"same car rammed again within 1 s: heat {heat.Value} (want 60)", Mathf.Approximately(heat.Value, 60));
            Run(1);
            int hostile = HostileCars(), liveCars = 0; foreach (var c in t.cars) if (c.active && !c.parked) liveCars++;
            Check($"share follows heat: share {t.EffectiveShare:0.00} (want 0.60), hostile cars {hostile}/{liveCars} = {(float)hostile / Mathf.Max(1, liveCars):0.00}, every car's flag matches its roll",
                  Mathf.Approximately(t.EffectiveShare, 0.6f) && SharePolicy() && hostile > 0 && Mathf.Abs((float)hostile / liveCars - 0.6f) < 0.2f);

            // Self-defence: hitting aggro'd actors changes nothing.
            TrafficSystem.Car aggro = null; foreach (var c in t.cars) if (c.active && c.hostile && !c.parked && c.bumpCooldown <= 0 && c != rammed && c != shot) { aggro = c; break; } // not one hit in the last second (1 s heat cooldown per car)
            float before = heat.Value; int sd = heat.SelfDefence;
            Ram(aggro); t.ShootCars(Mid(aggro), Mid(aggro), 0.2f, 1, HitMode.Nearest, null);
            Check($"hostile car rammed and shot: heat {heat.Value} (want {before}), self-defence hits {heat.SelfDefence - sd}", heat.Value == before && heat.SelfDefence - sd >= 1);
            // An armed thug that is fighting (Original peds, heat over the 0.3 threshold).
            s.pedAi = AiProfile.Original;
            s.pedestrians = false; Run(dt); s.pedestrians = true; // clear the density peds so the Original window's 10 slots fill
            PedestrianSystem.Ped thug = null;
            for (int k = 0; k < 60 && thug == null; k++) { Run(0.5f); foreach (var p in peds.peds) if (p.active && p.combat == OriginalAi.PedCombat.Thug && p.drop == 0) { thug = p; break; } }
            if (thug != null)
            {
                before = heat.Value; sd = heat.SelfDefence;
                peds.ShootPeds(thug.pos, thug.pos, 0.05f, false, HitMode.Nearest);
                Check($"armed thug (fighting) killed: heat {heat.Value} (want {before}), self-defence {heat.SelfDefence - sd}", heat.Value == before && heat.SelfDefence - sd == 1);
            }
            else Check("an armed thug spawned within 30 s (Original peds)", false);
            s.pedAi = AiProfile.Smart;

            var wreck = Calm(); int destroyed = t.CarsDestroyed;
            before = heat.Value;
            t.ShootCars(Mid(wreck), Mid(wreck), 0.2f, 1000, HitMode.Nearest, null);
            Check($"calm car wrecked: heat {before} → {heat.Value} (+15 hit +25 wreck, capped at 100), destroyed {t.CarsDestroyed - destroyed}",
                  t.CarsDestroyed - destroyed == 1 && Mathf.Approximately(heat.Value, Mathf.Min(100, before + 40)));
            Run(1);
            Check($"hot: share {t.EffectiveShare:0.00}, hostile cars {HostileCars()}, chase/mine/ram scaled (radius ×{Mathf.Lerp(0.5f, 1.5f, heat.Value / 100):0.00})", SharePolicy() && HostileCars() > hostile);

            // Quiet time, then decay to 0.
            s.heatQuietSeconds = 5;
            float peak = heat.Value;
            Run(3);
            Check($"inside the quiet time: heat {heat.Value} (want {peak})", heat.Value == peak);
            Run(3 + 10 * peak / 100 + 1);
            Check($"after quiet + decay: heat {heat.Value}, share {t.EffectiveShare}, hostile cars {HostileCars()}", heat.Value == 0 && t.EffectiveShare == 0 && HostileCars() == 0);

            // Gentle caps heat at 0.
            s.carAi = AiProfile.Gentle; s.pedAi = AiProfile.Gentle;
            Run(1);
            var gp = CalmPed(); if (gp != null) peds.ShootPeds(gp.pos, gp.pos, 0.2f, false, HitMode.Nearest);
            var gc = Calm(); if (gc != null) Ram(gc);
            Check($"Gentle: ped killed and car rammed, heat {heat.Value}", heat.Value == 0 && gp != null && gc != null);
            // Fixed: heat stays 0, share = the slider.
            s.carAi = AiProfile.Smart; s.pedAi = AiProfile.Smart; s.aggressionSource = AggressionSource.Fixed;
            var fp = CalmPed(); if (fp != null) peds.ShootPeds(fp.pos, fp.pos, 0.2f, false, HitMode.Nearest);
            Run(1);
            Check($"Fixed: heat {heat.Value}, share {t.EffectiveShare} (= slider 1.0)", heat.Value == 0 && t.EffectiveShare == 1f);

            // Smart peds (not heat): park the cab by a walker, and put a wreck where it stands. Walkers reaching a kerb node near
            // the stopped cab should wave, and walkers near the wreck should stop and look.
            PedestrianSystem.Ped walker = null;
            foreach (var p in peds.peds) if (p.active && p.state == PedestrianSystem.State.Walk && !p.fleeing) { walker = p; break; }
            int hails = peds.KerbHails, gathers = peds.GatherEvents;
            if (walker != null)
            {
                rig.cab.Teleport(walker.pos + Vector3.up * 2, rig.cab.yaw); rig.cab.speed = 0; rig.PlaceCamera();
                peds.NoteWreck(walker.pos);
                Run(30);
            }
            Check($"Smart peds by a stopped cab and a fresh wreck, 30 s: kerb hails {peds.KerbHails - hails}, gathered {peds.GatherEvents - gathers}",
                  walker != null && peds.KerbHails > hails && peds.GatherEvents > gathers);
            return ok;
        }
    }
}
