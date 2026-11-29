using System;
using System.Linq;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 13 batch: the cab drives head-on into a wall and at 20° into a parked car at 10/30/68 m/s (HovercabTuning is in
    /// m/s; 16 engine units = 1 m). Checks: integrity loss rises with speed, never goes below 0, a wreck respawns at the
    /// Spawn with 100%, the knocked car leaves its lane and comes back, and neither the cab nor the car ends up in a wall or
    /// under the floor. -executeMethod Quarantine.Editor.CrashTest.RunBatch -dataPath dir [-out log]. Prints CRASH TEST PASS.
    /// </summary>
    public static class CrashTest
    {
        static readonly float[] Speeds = { 10, 30, 68 };

        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try { pass = Run(log); }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "CRASH TEST PASS" : "CRASH TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        /// <summary>Drowning (2026-11-28): in PCITY and WCITY the cab set down inside a water cell (COLLDAT 16, with water on all
        /// four sides) drowns; at the Spawn (a road) and in KCITY (no water) it doesn't; with Drowning off it doesn't.
        /// -executeMethod Quarantine.Editor.CrashTest.DrownBatch -dataPath dir</summary>
        public static void DrownBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in new[] { "PCITY", "WCITY", "KCITY" })
                {
                    var t = TrafficTest.Open(stem, g, out var rig);
                    var cab = rig.cab;
                    if (!cab.TryGetComponent(out CabDamage dmg)) dmg = cab.gameObject.AddComponent<CabDamage>();
                    dmg.rig = rig; rig.damage = dmg; dmg.Bind(); dmg.respawnOnWreck = false;
                    rig.Settings.drowning = true;
                    var spawn = cab.position;
                    void Settle() { for (int i = 0; i < 70; i++) { Physics.SyncTransforms(); cab.Advance(1f / 35f, new HovercabInput()); } }
                    Settle(); dmg.Step(0.01f);
                    bool roadSafe = !dmg.Drowned;
                    // An interior water cell.
                    Vector3? water = null; int waterCells = 0;
                    Vector3 At(int x, int y) => QuarantineWorld.Position(new System.Numerics.Vector3(x * 512 + 256, y * 512 + 256, 0));
                    for (int y = 1; y < 200; y++)
                        for (int x = 1; x < 200; x++)
                        {
                            if (t.CellClass(At(x, y)) != TrafficSystem.WaterClass) continue;
                            waterCells++;
                            if (water == null && t.CellClass(At(x + 1, y)) == 16 && t.CellClass(At(x - 1, y)) == 16 && t.CellClass(At(x, y + 1)) == 16 && t.CellClass(At(x, y - 1)) == 16) water = At(x, y);
                        }
                    bool expectWater = stem != "KCITY";
                    bool drowned = false, offSafe = true;
                    if (water.HasValue)
                    {
                        rig.Settings.drowning = false;
                        cab.Teleport(water.Value + Vector3.up * 3f, 0); Settle(); dmg.Step(0.01f);
                        offSafe = !dmg.Drowned && !dmg.IsWrecked;
                        rig.Settings.drowning = true;
                        float top = cab.position.y;
                        dmg.Step(0.01f);
                        bool sinking = dmg.Sinking && !dmg.Drowned; // follow-up 2 ▸ 3: 2 units per frame, ends 50 units under
                        float secs = 0; int waveTop = -1, wavePx = 0;
                        if (rig.cockpit != null && !rig.cockpit.Loaded) rig.cockpit.Load(g);
                        for (; secs < 5 && !dmg.Drowned; secs += 0.05f)
                        {
                            dmg.Step(0.05f); Physics.SyncTransforms(); cab.Advance(0.05f, new HovercabInput());
                            if (waveTop < 0 && secs >= 0.5f && rig.cockpit != null && rig.cockpit.ReadoutsLoaded && !dmg.Drowned)
                            {
                                // Follow-up 4: WAVE.SPR rises over the windscreen while sinking (top y = 100 − 2 × units sunk).
                                rig.cockpit.RefreshReadouts(); waveTop = rig.cockpit.WaveTop;
                                var tex = rig.cockpit.Texture; var now = tex.GetPixels32();
                                var bare = CockpitOverlay.BuildTexture(g.GetImg(CockpitOverlay.DashFile), CockpitOverlay.WindowIndex).GetPixels32();
                                for (int k = 0; k < now.Length; k++) if (bare[k].a == 0 && now[k].a != 0) wavePx++;
                            }
                        }
                        float sunk = top - cab.position.y, expectSecs = CabDamage.SinkDepthUnits / CabDamage.SinkUnitsPerFrame / t.tuning.originalFrameRate;
                        bool waves = waveTop > 0 && waveTop < 100 && wavePx > 1000;
                        drowned = sinking && dmg.Drowned && dmg.IsWrecked && dmg.Integrity == 0 && Mathf.Abs(secs - expectSecs) < 0.1f && waves;
                        log.AppendLine($"  {stem}: sank {sunk:0.00} m in {secs:0.00} s (expect {expectSecs:0.00} s); waves at 0.5 s: top y {waveTop}, {wavePx} windscreen px {waves}");
                    }
                    bool ok = roadSafe && (expectWater ? water.HasValue && drowned && offSafe : waterCells == 0);
                    pass &= ok;
                    log.AppendLine($"{(ok ? "ok  " : "FAIL")} {stem}: water cells {waterCells}, spawn safe {roadSafe}, interior water cell {(water.HasValue ? water.Value.ToString("0") : "none")}: drowned {drowned}, safe with Drowning off {offSafe}");
                }
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "DROWN TEST PASS" : "DROWN TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool IsWall(Vector3 n) => Mathf.Abs(n.y) < 0.7f;

        /// <summary>Highest floor below p (ignoring cars). NaN if none.</summary>
        static float Ground(Vector3 p, LayerMask mask)
        {
            float best = float.NaN;
            foreach (var h in Physics.RaycastAll(p, Vector3.down, 5000f, mask, QueryTriggerInteraction.Ignore))
                if (h.collider.attachedRigidbody == null && !IsWall(h.normal) && (float.IsNaN(best) || h.point.y > best)) best = h.point.y;
            return best;
        }

        static bool CrossesWall(Vector3 a, Vector3 b, LayerMask mask)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-8f) return false;
            return Physics.RaycastAll(a, d.normalized, d.magnitude, mask, QueryTriggerInteraction.Ignore)
                .Any(h => h.collider.attachedRigidbody == null && IsWall(h.normal));
        }

        static bool Run(StringBuilder log)
        {
            var g = TrafficTest.Data();
            var t = TrafficTest.Open("KCITY", g, out var rig);
            var cab = rig.cab;
            if (!cab.TryGetComponent(out CabDamage dmg)) dmg = cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            rig.Settings.damageMultiplier = 1;
            rig.Settings.crashDamage = Rules.Ours; // the checks below are for step 13's curve; the decoded rule is checked at the end
            float dt = cab.TickDt, tdt = 1f / t.tuning.tickRate;
            var spawn = cab.position;
            bool ok = true;
            log.AppendLine($"KCITY: {t.Status}; live cars {t.LiveCars}; damage: deadzone {dmg.deadzone} m/s, full {dmg.fullSpeed} m/s, exponent {dmg.exponent}");

            void Tick(HovercabInput input, bool traffic)
            {
                cab.Tick(input);
                if (traffic) { t.Tick(tdt, rig.cam); t.SyncTransforms(); }
                Physics.SyncTransforms();
            }

            // ---------- Parked car ----------
            var carLoss = new float[Speeds.Length];
            var used = new System.Collections.Generic.HashSet<TrafficSystem.Car>();
            for (int si = 0; si < Speeds.Length; si++)
            {
                float v = Speeds[si];
                TrafficSystem.Car car = null; Vector3 start = default, dir = default;
                t.SyncTransforms();
                float reach = (t.tuning.colliderSize.z + cab.tuning.bodySize.z) / 2 + 3;
                int noFloor = 0, blocked = 0, overlap = 0;
                foreach (var c in t.cars)
                {
                    if (!c.active || used.Contains(c)) continue;
                    dir = Quaternion.Euler(0, -20, 0) * c.fwd;
                    start = c.pos - dir * reach;
                    var eye = start + Vector3.up * cab.tuning.rideHeight;
                    float floor = Ground(eye, cab.mask);
                    if (float.IsNaN(floor) || Mathf.Abs(floor - c.pos.y) > 0.3f) { noFloor++; continue; }
                    var hits = Physics.RaycastAll(eye, dir, reach + 2, cab.mask, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).ToArray();
                    if (hits.Length == 0 || hits[0].collider.gameObject != c.go) { blocked++; continue; }
                    var side = (dir - c.fwd * Vector3.Dot(dir, c.fwd)).normalized; // where the knock goes: want room to see it
                    if (Physics.RaycastAll(c.pos + Vector3.up * (t.tuning.hover + t.tuning.colliderSize.y / 2), side, 5f, cab.mask, QueryTriggerInteraction.Ignore).Any(h => h.collider.attachedRigidbody == null)) { blocked++; continue; }
                    if (Physics.OverlapBox(eye, cab.tuning.bodySize * 0.6f, Quaternion.LookRotation(dir), cab.mask, QueryTriggerInteraction.Ignore).Length > 0) { overlap++; continue; }
                    car = c; break;
                }
                if (car == null) { log.AppendLine($"  car {v} m/s: no suitable parked car found (no floor {noFloor}, ray blocked {blocked}, start overlaps {overlap}) → FAIL"); ok = false; continue; }
                used.Add(car);
                car.speed = 0; car.cruise = 0; // parked
                cab.Teleport(start + Vector3.up * cab.tuning.rideHeight, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg);
                Physics.SyncTransforms();
                dmg.Integrity = 100;
                cab.speed = v;
                int hitsBefore = cab.WallHits; float impactSpeed = 0, maxKnock = 0;
                var cabStart = cab.position;
                for (int k = 0; k < 35 * 2 && cab.WallHits == hitsBefore; k++) { impactSpeed = cab.speed; car.stuck = -100; Tick(default, true); }
                bool hit = cab.WallHits != hitsBefore;
                float kv0 = car.knockVel.magnitude, wallGap = float.NaN;
                { var mid0 = car.pos + Vector3.up * (t.tuning.hover + t.tuning.colliderSize.y / 2); var kd = car.knockVel.normalized; if (kd != Vector3.zero && Physics.Raycast(mid0, kd, out var wh, 50f, cab.mask, QueryTriggerInteraction.Ignore)) wallGap = wh.distance; }
                float lossAtHit = 100 - dmg.Integrity;
                bool cabWall = CrossesWall(cabStart, cab.position, cab.mask);
                bool carWall = false, carUnder = false;
                for (int k = 0; k < 35 * 8; k++)
                {
                    car.stuck = -100;
                    Tick(default, true);
                    if (!car.active) break;
                    maxKnock = Mathf.Max(maxKnock, car.knock.magnitude);
                    var mid = Vector3.up * (t.tuning.hover + t.tuning.colliderSize.y / 2);
                    carWall |= CrossesWall(car.pos - car.knock + mid, car.pos + mid, cab.mask);
                    float floor = Ground(car.pos + Vector3.up * 1.5f, cab.mask);
                    carUnder |= !float.IsNaN(floor) && floor > car.pos.y + 0.1f;
                }
                carLoss[si] = 100 - dmg.Integrity;
                bool recovered = car.active && car.knock.magnitude < 0.05f;
                bool good = hit && (v < 60 || maxKnock > 0.5f) && dmg.Integrity >= 0 && !cabWall && !carWall && !carUnder && car.active && recovered && Mathf.Abs(lossAtHit - carLoss[si]) < 1e-3f;
                log.AppendLine($"  car  {v,2} m/s: impact speed {impactSpeed:0.0}, loss {carLoss[si]:0.00}% (integrity {dmg.Integrity:0.00}), car knocked at {kv0:0.0} m/s sideways (first obstacle that way {wallGap:0.0} m), max {maxKnock:0.00} m off lane, wall clamps {t.KnockClamps}, " +
                               $"recovered {recovered} (offset {car.knock.magnitude:0.000}), cab in wall {cabWall}, car in wall {carWall}, car under floor {carUnder}, car speed {car.speed:0.0} → {(good ? "PASS" : "FAIL")}");
                ok &= good;
            }
            ok &= Monotonic("car", carLoss, log);

            // ---------- Wall (traffic off) ----------
            rig.Settings.traffic = false;
            t.Tick(tdt, rig.cam); t.SyncTransforms();
            if (!FindWall(cab, spawn, out var wallStart, out float wallYaw)) { log.AppendLine("  no wall found from the spawn → FAIL"); return false; }
            var wallLoss = new float[Speeds.Length];
            for (int si = 0; si < Speeds.Length; si++)
            {
                float v = Speeds[si];
                wallLoss[si] = WallHit(cab, dmg, wallStart, wallYaw, v, log, out bool good);
                ok &= good;
            }
            ok &= Monotonic("wall", wallLoss, log);

            // ---------- Step 19: the Wall bounce setting (BACKLOG Q1) ----------
            float[] bounces = { 0.25f, 0.15f, 0.08f, 0f };
            var rebound = new float[bounces.Length];
            for (int bi = 0; bi < bounces.Length; bi++)
            {
                rig.Settings.bounce = bounces[bi];
                rig.ApplyCabSettings();
                cab.Teleport(wallStart, wallYaw);
                Physics.SyncTransforms();
                dmg.Integrity = 100;
                cab.speed = 30;
                int before = cab.WallHits; float impact = 0;
                void OnHit(Collider c, Vector3 n, Vector3 rel) => impact = rel.magnitude; // speed at the moment of contact
                cab.Impact += OnHit;
                for (int k = 0; k < 35 && cab.WallHits == before; k++) cab.Tick(default);
                cab.Impact -= OnHit;
                rebound[bi] = cab.speed; // right after the hit tick
                bool good = cab.WallHits != before && Mathf.Abs(rebound[bi] + impact * bounces[bi]) < 1e-3f;
                log.AppendLine($"  bounce {bounces[bi]:0.00}: impact {impact:0.00} m/s → rebound {rebound[bi]:0.00} m/s (expected {-impact * bounces[bi]:0.00}) → {(good ? "PASS" : "FAIL")}");
                ok &= good;
            }
            for (int bi = 1; bi < bounces.Length; bi++) ok &= Mathf.Abs(rebound[bi]) < Mathf.Abs(rebound[bi - 1]);
            rig.Settings.bounce = 0.25f;
            cab.bounceOverride = -1; // the rest of the test runs as before step 19

            // ---------- Wreck and respawn ----------
            rig.Settings.damageMultiplier = 2;
            WallHit(cab, dmg, wallStart, wallYaw, 68, log, out bool hitOk);
            bool wrecked = dmg.IsWrecked && dmg.Integrity == 0;
            float integrityAtWreck = dmg.Integrity;
            for (float time = 0; time < dmg.wreckDelay + 0.2f; time += dt) dmg.Step(dt);
            float fromSpawn = Vector2.Distance(new Vector2(cab.position.x, cab.position.z), new Vector2(spawn.x, spawn.z));
            bool respawned = !dmg.IsWrecked && dmg.Integrity == 100 && fromSpawn < 0.1f;
            log.AppendLine($"  wreck (x2, 68 m/s): wrecked {wrecked} at integrity {integrityAtWreck}, wrecks {dmg.Wrecks}, after {dmg.wreckDelay} s: integrity {dmg.Integrity}, " +
                           $"{fromSpawn:0.000} m from spawn (rig root {Vector3.Distance(rig.transform.position, spawn):0.000} m) → {(wrecked && respawned ? "PASS" : "FAIL")}");
            ok &= wrecked && respawned;

            // Invulnerable.
            rig.Settings.damageMultiplier = 0;
            float inv = WallHit(cab, dmg, wallStart, wallYaw, 68, log, out _);
            log.AppendLine($"  invulnerable (x0, 68 m/s): loss {inv:0.00}% → {(inv == 0 ? "PASS" : "FAIL")}");
            ok &= inv == 0;

            // The decoded rule (follow-up 1-5): head-on 68 m/s = velocity 544 >> 7 = 4 points of 400 = 1%; under 16 m/s and glancing hits cost 0.
            rig.Settings.damageMultiplier = 1;
            rig.Settings.crashDamage = Rules.Original;
            float OrigHit(Vector3 rel) { dmg.Integrity = 100; cab.ReportImpact(null, Vector3.forward, rel); return 100 - dmg.Integrity; }
            float head = OrigHit(-Vector3.forward * 68), slow = OrigHit(-Vector3.forward * 15),
                  glance = OrigHit(Quaternion.Euler(0, 60, 0) * -Vector3.forward * 68);
            bool origOk = Mathf.Abs(head - 1f) < 1e-3f && slow == 0 && glance == 0;
            log.AppendLine($"  original rule: head-on 68 m/s {head:0.00}%, 15 m/s {slow:0.00}%, 60 deg glancing {glance:0.00}% → {(origOk ? "PASS" : "FAIL")}");
            ok &= origOk;
            dmg.Integrity = 100;
            return ok;
        }

        static bool Monotonic(string what, float[] loss, StringBuilder log)
        {
            bool m = true;
            for (int i = 1; i < loss.Length; i++) m &= loss[i] >= loss[i - 1];
            m &= loss[loss.Length - 1] > loss[0];
            log.AppendLine($"  {what}: loss by speed {string.Join(" / ", loss.Select(l => l.ToString("0.00")))}% → monotonic {m}");
            return m;
        }

        /// <summary>A start point 3 m from a wall, facing it head-on, with a clear straight run (searched around the spawn).</summary>
        static bool FindWall(HovercabController cab, Vector3 spawn, out Vector3 start, out float yaw)
        {
            float half = cab.tuning.bodySize.z / 2;
            for (int a = 0; a < 360; a += 15)
            {
                var d = Quaternion.Euler(0, a, 0) * Vector3.forward;
                if (!Physics.Raycast(spawn, d, out var h, 200f, cab.mask, QueryTriggerInteraction.Ignore) || !IsWall(h.normal) || h.distance < half + 4) continue;
                var n = new Vector3(h.normal.x, 0, h.normal.z).normalized;
                start = h.point + n * (half + 3);
                yaw = Mathf.Atan2(-n.x, -n.z) * Mathf.Rad2Deg;
                if (Physics.OverlapBox(start, cab.tuning.bodySize * 0.6f, Quaternion.Euler(0, yaw, 0), cab.mask, QueryTriggerInteraction.Ignore).Length > 0) continue;
                return true;
            }
            start = default; yaw = 0;
            return false;
        }

        static float WallHit(HovercabController cab, CabDamage dmg, Vector3 start, float yaw, float v, StringBuilder log, out bool good)
        {
            cab.Teleport(start, yaw);
            Physics.SyncTransforms();
            dmg.Integrity = 100;
            cab.speed = v;
            int before = cab.WallHits; float impactSpeed = 0;
            var p0 = cab.position;
            for (int k = 0; k < 35 && cab.WallHits == before; k++) { impactSpeed = cab.speed; cab.Tick(default); }
            for (int k = 0; k < 35; k++) cab.Tick(default);
            float loss = 100 - dmg.Integrity;
            bool wall = CrossesWall(p0, cab.position, cab.mask);
            float floor = Ground(cab.position + Vector3.up * 0.01f, cab.mask);
            bool under = float.IsNaN(floor) || cab.position.y - floor < 0.5f * cab.tuning.rideHeight;
            good = cab.WallHits != before && dmg.Integrity >= 0 && !wall && !under;
            log.AppendLine($"  wall {v,2} m/s: impact speed {impactSpeed:0.0} head-on, loss {loss:0.00}% (integrity {dmg.Integrity:0.00}), bounced to {cab.speed:0.0} m/s, " +
                           $"cab in wall {wall}, under floor {under} → {(good ? "PASS" : "FAIL")}");
            return loss;
        }
    }
}
