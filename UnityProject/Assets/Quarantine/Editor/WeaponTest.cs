using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 18 batch (edit mode, like HostileTest): -executeMethod Quarantine.Editor.WeaponTest.RunBatch -dataPath dir
    /// [-district KCITY] [-minutes 5] [-outDir dir] [-out log]. Prints WEAPON TEST PASS.
    /// (1) Every weapon at a car, a pedestrian and a wall: hits land, damage applies, destroyed cars explode and the pool
    /// refills them. (2) Wall guns and blimps are destroyable (and come back). (3) Weapons Off: Fire does nothing. Ammo Limited
    /// runs dry. (4) Hostile return fire: Original fires at the cab and the damage applies; Calm fires nothing. (5) A soak with
    /// every weapon cycling, Original traffic firing back: pools plateau, tick times reported. Optional stills.
    /// </summary>
    public static class WeaponTest
    {
        const float Dt = 1f / 35f;
        static StringBuilder log;
        static PlayerRig rig;
        static TrafficSystem t;
        static HazardSystem h;
        static WeaponSystem ws;
        static CabDamage dmg;

        public static void RunBatch()
        {
            log = new StringBuilder();
            bool pass = true;
            try
            {
                var g = TrafficTest.Data();
                string stem = BatchArgs.Get("-district") ?? "KCITY";
                float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 5;
                Setup(stem, g);
                if (BatchArgs.Get("-stillsOnly") != null) { Stills(BatchArgs.Get("-outDir")); TrafficTest.Finish(log, true); return; }
                pass &= Targets();
                pass &= GunsAndBlimps(g);
                pass &= OffAndAmmo();
                pass &= ReturnFire(g);
                pass &= Lobbed(g);
                pass &= Homing(g);
                string outDir = BatchArgs.Get("-outDir");
                if (!string.IsNullOrEmpty(outDir)) Stills(outDir);
                pass &= Soak(minutes);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "WEAPON TEST PASS" : "WEAPON TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static void Setup(string stem, GameData g)
        {
            t = TrafficTest.Open(stem, g, out rig);
            if (!rig.cab.TryGetComponent(out dmg)) dmg = rig.cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            if (!rig.TryGetComponent(out h)) h = rig.gameObject.AddComponent<HazardSystem>();
            h.rig = rig; h.Init(g);
            if (!rig.TryGetComponent(out ws)) ws = rig.gameObject.AddComponent<WeaponSystem>();
            ws.rig = rig; ws.standIns = true; ws.Init(g); // this batch checks step 18's six stand-ins, not the Free Roam arsenal
            var s = rig.Settings;
            s.weapons = true; s.ammo = Ammo.Unlimited; s.damageMultiplier = 0; s.hazards = Hazards.MinesAndGuns;
            t.Tick(Dt, rig.cam);
            log.AppendLine($"{stem}: {t.Status}; {h.Status}; {ws.Status}; live cars {t.LiveCars}, peds {t.peds.LivePeds}, blimps {t.LiveBlimps}");
        }

        static void Face(Vector3 cabPos, Vector3 at)
        {
            var d = at - cabPos;
            rig.cab.Teleport(cabPos, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            rig.cab.ApplyTransform(1); // edit mode: the camera follows the cab's transform, which only Update moves
            rig.PlaceCamera();
        }

        static bool Clear(Vector3 a, Vector3 b)
        {
            foreach (var hit in Physics.RaycastAll(a, b - a, (b - a).magnitude, rig.cab.mask, QueryTriggerInteraction.Ignore))
                if (hit.collider.attachedRigidbody == null && !hit.collider.transform.IsChildOf(rig.transform)) return false;
            return true;
        }

        /// <summary>Holds fire (weapons only ticking: targets stand still) until <paramref name="done"/> or the timeout.</summary>
        static bool FireUntil(Func<bool> done, float seconds)
        {
            ws.trigger = true;
            for (int i = 0; i < seconds / Dt; i++) { ws.Tick(Dt); h.Tick(Dt); if (done()) { ws.trigger = false; return true; } }
            ws.trigger = false;
            return false;
        }

        /// <summary>Follow-up 3: the mortar climbs and bursts at the top of its arc (about 0.6 s); the gel lobber comes down and lands.</summary>
        static bool Lobbed(GameData g)
        {
            var shop = ShopTables.Read(System.IO.File.ReadAllBytes(g.PathOf("GAME.ENC")), System.IO.File.ReadAllBytes(g.PathOf("BSTOCK.ENC")));
            var launch = typeof(WeaponSystem).GetMethod("Launch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            bool ok = true;
            foreach (var (col, name, burst) in new[] { (2, "mortar", true), (0, "gel", false) })
            {
                var w = WeaponSystem.CampaignWeapon(1, col, shop.Weapon(1, col), out int look);
                Settle(2);
                int blasts = ws.Blasts, live = ws.LiveShots;
                launch.Invoke(ws, new object[] { w, look, rig.cab.position + Vector3.up * 2, rig.cab.Forward });
                float tEnd = -1, peak = float.MinValue, y0 = float.NaN;
                for (float s = 0; s < 6 && tEnd < 0; s += Dt)
                {
                    ws.Tick(Dt);
                    foreach (var p in ws.shots) if (p.active && p.vy != 0 || p.active && p.gravity != 0) { if (float.IsNaN(y0)) y0 = p.pos.y; peak = Mathf.Max(peak, p.pos.y); }
                    if (ws.LiveShots <= live) tEnd = s;
                }
                bool good = tEnd > 0 && peak > y0 && (burst ? ws.Blasts > blasts && tEnd > 0.4f && tEnd < 0.8f : tEnd < 6);
                log.AppendLine($"  lobbed {name}: up {w.Up:0.0} m/s, gravity {w.Gravity}, ended after {tEnd:0.00} s, rose {peak - y0:0.00} m, blasts +{ws.Blasts - blasts} → {(good ? "PASS" : "FAIL")}");
                ok &= good;
            }
            return ok;
        }

        /// <summary>Follow-up 3: the targeted missile, fired 20° off a car 15 m away, locks and hits it; a straight ballistic one misses.</summary>
        static bool Homing(GameData g)
        {
            var shop = ShopTables.Read(System.IO.File.ReadAllBytes(g.PathOf("GAME.ENC")), System.IO.File.ReadAllBytes(g.PathOf("BSTOCK.ENC")));
            var launch = typeof(WeaponSystem).GetMethod("Launch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            TrafficSystem.Car car = null;
            t.SyncTransforms();
            bool Clear(Vector3 a, Vector3 b) // no wall or floor between (cars don't count)
            {
                foreach (var h in Physics.RaycastAll(a, b - a, (b - a).magnitude, rig.cab.mask, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(t.transform)) return false;
                return true;
            }
            foreach (var c in t.cars) // a driving car with a clear 15 m of lane behind it (the shots start there)
            {
                if (!c.active || c.parked) continue;
                var tgt = c.pos + Vector3.up; var ln = new Vector3(c.fwd.x, 0, c.fwd.z).normalized;
                if (Clear(tgt - ln * 15f, tgt) && Clear(tgt - ln * 15f, tgt - ln * 15f + Quaternion.Euler(0, 20, 0) * ln * 5f)) { car = c; break; }
            }
            if (car == null) { log.AppendLine("  homing: no car → FAIL"); return false; }
            bool Shoot(int col)
            {
                Settle(1);
                var w = WeaponSystem.CampaignWeapon(2, col, shop.Weapon(2, col), out int look);
                w.Damage = 0; // aim test only: keep the car
                var target = car.pos + Vector3.up * 1f;
                var lane = new Vector3(car.fwd.x, 0, car.fwd.z).normalized;
                var from = target - lane * 15f;                          // 15 m behind it in its lane
                var dir = Quaternion.Euler(0, 20, 0) * lane;             // aimed 20° off
                int hits = ws.TargetHits, walls = ws.WallHits;
                launch.Invoke(ws, new object[] { w, look, from, dir });
                WeaponSystem.Shot shot = null;
                foreach (var p in ws.shots) if (p.active && (shot == null || p.age < shot.age)) shot = p;
                var locked = shot?.target; float closest = float.MaxValue;
                for (float s = 0; s < 2 && ws.TargetHits == hits; s += Dt)
                {
                    ws.Tick(Dt);
                    if (shot != null && shot.active) { locked ??= shot.target; closest = Mathf.Min(closest, Vector3.Distance(shot.pos, target)); }
                }
                log.AppendLine($"    shot col {col}: turn {w.Turn}, lock range {w.LockRange}, locked {(locked == null ? "none" : locked == car ? "the car" : "another car")}, closest {closest:0.0} m, wall hits +{ws.WallHits - walls}, car y {car.pos.y:0.0} from y {from.y:0.0}");
                return ws.TargetHits > hits;
            }
            bool homed = Shoot(1), straight = Shoot(0);
            // The roller mine (row 3 item 4) follows the lanes: it takes several lane edges.
            Settle(1);
            var rw = WeaponSystem.CampaignWeapon(3, 3, shop.Weapon(3, 3), out int rlook);
            rw.Damage = 0; rw.LockRange = 0;
            int before = ws.shots.Count;
            var rcar = car; // a car with no other car in the 30 m of lane the roller starts on (one there would stop it at once)
            foreach (var c in t.cars)
            {
                if (!c.active || c.parked) continue;
                var l = new Vector3(c.fwd.x, 0, c.fwd.z).normalized;
                var from = c.pos + l * 10f + Vector3.up; int e = t.LaneEdgeAlong(from, l);
                // and a straight run to its lane's end: the roller flies node to node at a fixed height, so a ramp or a bend would stop it
                if (e >= 0 && !t.AnyCarNear(c.pos + l * 10f, c.pos + l * 40f, 3f) && Clear(from, t.LaneEnd(e) + Vector3.up)) { rcar = c; break; }
            }
            var lane0 = new Vector3(rcar.fwd.x, 0, rcar.fwd.z).normalized;
            launch.Invoke(ws, new object[] { rw, rlook, rcar.pos + lane0 * 10f + Vector3.up, lane0 });
            WeaponSystem.Shot roller = null;
            foreach (var p in ws.shots) if (p.active && p.lane >= 0) roller = p;
            var lanes = new System.Collections.Generic.HashSet<int>();
            if (roller != null && roller.lane >= 0) lanes.Add(roller.lane);
            int rh = ws.TargetHits, rw0 = ws.WallHits; float rs = 0; var r0 = roller != null ? roller.pos : Vector3.zero;
            for (; rs < 3 && roller != null && roller.active; rs += Dt) { ws.Tick(Dt); if (roller.lane >= 0) lanes.Add(roller.lane); }
            log.AppendLine($"    roller: {(roller == null ? "none" : $"ran {rs:0.00} s, {(roller.active ? "still going" : "ended")}, moved {Vector3.Distance(roller.pos, r0):0.0} m from {r0} to {roller.pos} dir {roller.dir} speed {roller.speed:0.0} vy {roller.vy:0.0} grav {roller.gravity:0.0}, lane {roller.lane} end {(roller.lane >= 0 ? t.LaneEnd(roller.lane).ToString() : "-")}")}, hits +{ws.TargetHits - rh}, wall hits +{ws.WallHits - rw0}, other car chosen {rcar != car}");
            // It stays on the road for 3 s, taking the next lane edge when its own ends (CITY's straights can be one 2 km edge).
            bool follows = roller != null && ws.WallHits == rw0 && (lanes.Count >= 2 || roller.active);
            bool ok = homed && !straight && follows;
            log.AppendLine($"  homing: targeted missile hit {homed}, straight ballistic hit {straight}; roller took {lanes.Count} lane edges → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        static void Settle(float seconds) { for (int i = 0; i < seconds / Dt; i++) ws.Tick(Dt); }

        // ---------- (1) every weapon at a car, a ped and a wall ----------
        static bool Targets()
        {
            bool ok = true;
            var rnd = new System.Random(3);
            for (int wi = 0; wi < WeaponSystem.Weapons.Length; wi++)
            {
                ws.Selected = wi;
                var w = WeaponSystem.Weapons[wi];
                bool mine = w.Kind == WeaponSystem.Kind.Mine;

                // Car: from 14 m behind it (the mine: dropped from 5 m in front of it, cab facing away).
                string car = "no clear car";
                foreach (var c in t.cars.Where(c => c.active).OrderBy(_ => rnd.Next()).Take(40))
                {
                    var centre = c.pos + Vector3.up * 1.05f;
                    var from = mine ? c.pos + c.fwd * 5f : c.pos - c.fwd * 14f;
                    if (!Clear(from + Vector3.up * 1.2f, centre)) continue;
                    if (mine) rig.cab.Teleport(from + Vector3.up * 1.25f, Mathf.Atan2(c.fwd.x, c.fwd.z) * Mathf.Rad2Deg);
                    else Face(from + Vector3.up * 1.25f, centre);
                    int destroyed = t.CarsDestroyed, hits = ws.TargetHits, fx = ws.LiveFx;
                    float hpBefore = c.hp;
                    bool killed = FireUntil(() => t.CarsDestroyed > destroyed, 40f);
                    int fxAfter = ws.LiveFx;
                    if (ws.TargetHits == hits) continue; // something in the way: try another car
                    car = $"hits {ws.TargetHits - hits}, car hp {hpBefore:0}→{(c.active ? c.hp : 0):0}, destroyed {killed}, explosion fx {fxAfter}";
                    ok &= killed && fxAfter > 0;
                    break;
                }
                if (car == "no clear car") ok = false;
                Settle(3);

                // Pedestrian: from 8 m in the first clear direction (the mine: dropped beside it).
                string ped = "no clear ped";
                for (int i = 0; i < 30 / Dt && t.peds.LivePeds < 3; i++) t.Tick(Dt, rig.cam); // the pool refills (killed peds leave it)
                foreach (var p in t.peds.peds.Where(p => p.active).OrderBy(_ => rnd.Next()).Take(60))
                {
                    var centre = p.pos + Vector3.up * 0.85f;
                    bool found = false;
                    for (int k = 0; k < 8 && !found; k++)
                    {
                        var d = Quaternion.Euler(0, k * 45, 0) * Vector3.forward;
                        var from = p.pos + d * (mine ? 3.9f : 8f) + Vector3.up * 1.25f;
                        if (!Clear(from, centre) || !Clear(from, from + d * 3f)) continue;
                        if (mine) rig.cab.Teleport(from, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg); else Face(from, centre);
                        found = true;
                    }
                    if (!found) continue;
                    int killedBefore = t.peds.Killed, hits = ws.TargetHits;
                    bool killed = FireUntil(() => t.peds.Killed > killedBefore, 5f);
                    if (!killed) continue;
                    ped = $"killed (corpses {t.peds.Corpses})";
                    break;
                }
                if (ped == "no clear ped") ok = false;
                Settle(3);

                // Wall: the first wall 8–40 m from a lane point.
                string wall = "n/a (mines are dropped, not fired)";
                if (!mine)
                {
                    wall = "no wall found";
                    for (int tries = 0; tries < 50 && wall == "no wall found"; tries++)
                    {
                        int e = t.RandomLaneEdge(rnd);
                        var from = t.Eval(e, 0, out _) + Vector3.up * 1.25f;
                        for (int k = 0; k < 16; k++)
                        {
                            var d = Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward;
                            if (!Physics.Raycast(from - Vector3.up * 0.3f, d, out var hit, 40f, rig.cab.mask, QueryTriggerInteraction.Ignore) || hit.distance < 8 || hit.collider.attachedRigidbody != null) continue;
                            if (t.ShootCars(from, hit.point, 1.5f, 0, HitMode.Probe, null) >= 0 || t.peds.ShootPeds(from, hit.point, 1.5f, false, HitMode.Probe) >= 0) continue;
                            Face(from, from + d);
                            int wh = ws.WallHits;
                            bool hitWall = FireUntil(() => ws.WallHits > wh, 3f);
                            wall = hitWall ? $"hit at {hit.distance:0} m" : "missed";
                            ok &= hitWall;
                            break;
                        }
                    }
                    if (wall == "no wall found") ok = false;
                }
                Settle(3);
                log.AppendLine($"  {w.Name,-12}: car {car}; ped {ped}; wall {wall}");
            }
            // Destroyed cars come back through the pool's refill.
            int target = t.TargetCars;
            for (int i = 0; i < 30 / Dt && t.LiveCars < target; i++) t.Tick(Dt, rig.cam);
            bool refill = t.LiveCars >= target;
            log.AppendLine($"  cars destroyed {t.CarsDestroyed}; after 30 s live {t.LiveCars}/{target} → respawned {refill}");
            ok &= refill && t.CarsDestroyed >= WeaponSystem.Weapons.Length;
            log.AppendLine($"  (1) targets → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        // ---------- (2) wall guns and blimps ----------
        static bool GunsAndBlimps(GameData g)
        {
            bool ok = true;
            var map = g.GetMap(Textures.Districts[Object.FindAnyObjectByType<DistrictRoot>().districtIndex]);
            // Sweep until guns are live.
            HazardSystem.Gun gun = null;
            for (int y = 2; y < map.Height && gun == null; y += 6)
                for (int x = 2; x < map.Width && gun == null; x += 6)
                {
                    rig.cab.Teleport(QuarantineWorld.Position(new System.Numerics.Vector3(x * 512 + 256, y * 512 + 256, DistrictLayout.FloorZ(0))) + Vector3.up * 1.5f, 0);
                    h.Tick(Dt);
                    foreach (var q in h.guns)
                    {
                        if (!q.active) continue;
                        var dir = Quaternion.Euler(0, q.restYaw, 0) * Vector3.forward;
                        var from = q.pos + dir * 12f + Vector3.up * 1.25f;
                        if (!Clear(from, from - dir * 8f)) continue;
                        gun = q;
                        ws.Selected = (int)WeaponSystem.Kind.HoodGun;
                        Face(from, q.pos + Vector3.up * 1f);
                        break;
                    }
                }
            if (gun == null) { log.AppendLine("  (2) no wall gun in reach (district has none?) → SKIP guns"); }
            else
            {
                int before = h.GunsDestroyed, cell = gun.cell;
                bool killed = FireUntil(() => h.GunsDestroyed > before, 20f);
                h.Tick(Dt);
                bool staysDown = !h.guns.Any(q => q.active && q.cell == cell);
                log.AppendLine($"  wall gun at {gun.pos}: destroyed {killed} (hood gun, {HazardSystem.GunHitPoints} hp), stays down while in the window {staysDown}");
                ok &= killed && staysDown;
            }
            // Blimp: 30 m away horizontally, missiles lift toward it.
            if (t.BlimpCount == 0) { log.AppendLine("  no blimps in this district"); }
            else
            {
                var b = t.BlimpPosition(0);
                ws.Selected = (int)WeaponSystem.Kind.Missile;
                int before = t.BlimpsDestroyed;
                bool killed = false;
                for (int k = 0; k < 8 && !killed; k++)
                {
                    var d = Quaternion.Euler(0, k * 45, 0) * Vector3.forward;
                    b = t.BlimpPosition(0);
                    var from = new Vector3(b.x, 0, b.z) - d * 30f;
                    from.y = rig.cab.position.y;
                    Face(from, new Vector3(b.x, from.y, b.z));
                    killed = FireUntil(() => t.BlimpsDestroyed > before, 15f);
                }
                Settle(3);
                int live = t.LiveBlimps;
                for (int i = 0; i < (TrafficSystem.BlimpRespawnSeconds + 2) / Dt; i++) t.Tick(Dt, rig.cam);
                bool back = t.LiveBlimps == t.BlimpCount;
                log.AppendLine($"  blimp: destroyed {killed} (missiles, {TrafficSystem.BlimpHitPoints} hp), live after {live}, after {TrafficSystem.BlimpRespawnSeconds} s {t.LiveBlimps}/{t.BlimpCount}");
                ok &= killed && back;
            }
            log.AppendLine($"  (2) guns and blimps → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        // ---------- (3) Weapons Off; ammo ----------
        static bool OffAndAmmo()
        {
            var s = rig.Settings;
            s.weapons = false;
            int fired = ws.ShotsFired;
            ws.trigger = true; for (int i = 0; i < 5 / Dt; i++) ws.Tick(Dt); ws.trigger = false;
            bool off = ws.ShotsFired == fired && ws.shots.All(p => !p.active || p.enemy);
            s.weapons = true; s.ammo = Ammo.Limited; ws.Refill();
            ws.Selected = (int)WeaponSystem.Kind.Mine;
            fired = ws.ShotsFired;
            ws.trigger = true; for (int i = 0; i < 20 / Dt; i++) ws.Tick(Dt); ws.trigger = false;
            bool dry = ws.Ammo[ws.Selected] == 0 && ws.ShotsFired - fired == WeaponSystem.Weapons[ws.Selected].MaxAmmo;
            s.ammo = Ammo.Unlimited;
            bool ok = off && dry;
            log.AppendLine($"  (3) Weapons Off: 5 s of Fire fired {(off ? "nothing" : "SOMETHING")}; Limited mines: {ws.ShotsFired - fired} shots then dry {dry} → {(ok ? "PASS" : "FAIL")}");
            Settle(65); // the mines expire
            return ok;
        }

        // ---------- (4) hostile return fire ----------
        static bool ReturnFire(GameData g)
        {
            bool ok = true;
            foreach (var aggression in new[] { Aggression.Original, Aggression.Calm })
            {
                var s = rig.Settings;
                s.weapons = false; // the player's guns are off: hostile cars still fire (the original's behaviour)
                // Since step 22 the live setting is carAi (aggression only migrates old saves). Every hostile shot goes through
                // HazardSystem since step 26 (B1's ENEMY.ENC weapons and step 18's stand-in guns alike).
                s.aggression = aggression; s.carAi = aggression == Aggression.Original ? AiProfile.Original : AiProfile.Calm;
                s.hostileShare = 1f; s.hazards = Hazards.Off; s.damageMultiplier = 1f;
                var hz = HazardSystem.Instance;
                int shots = hz != null ? hz.EnemyShots : 0, hits = hz != null ? hz.EnemyHits : 0, points = hz != null ? hz.EnemyDamagePoints : 0;
                int fired = ws.ShotsFired;
                float lost = 0;
                Drive(120, () => { }, ref lost);
                int n = (hz != null ? hz.EnemyShots : 0) - shots, k = (hz != null ? hz.EnemyHits : 0) - hits, dp = (hz != null ? hz.EnemyDamagePoints : 0) - points;
                bool pass = aggression == Aggression.Original ? n > 0 && k > 0 && (dp > 0 || lost > 0) : n == 0;
                pass &= ws.ShotsFired == fired;
                log.AppendLine($"  {aggression}: 2 min drive, hostile shots {n}, hits {k}, damage {dp} points, " +
                               $"integrity lost {lost:0.0}%, wrecks {dmg.Wrecks}, player shots {ws.ShotsFired - fired} → {(pass ? "PASS" : "FAIL")}");
                ok &= pass;
            }
            rig.Settings.weapons = true; rig.Settings.damageMultiplier = 0; rig.Settings.hazards = Hazards.MinesAndGuns;
            log.AppendLine($"  (4) return fire → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        /// <summary>The cab teleported along the lanes at 20 m/s (HostileTest's drive), everything ticking.</summary>
        static void Drive(float seconds, Action perTick, ref float integrityLost)
        {
            var rnd = new System.Random(7);
            int edge = t.RandomLaneEdge(rnd); float s = 0; const float cabSpeed = 20;
            for (int k = 0; k < seconds / Dt; k++)
            {
                s += cabSpeed * Dt;
                while (s >= t.LaneEdgeLength(edge)) { s -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, s, out var cf);
                if (!dmg.IsWrecked) { rig.cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); rig.cab.speed = cabSpeed; }
                rig.PlaceCamera();
                float before = dmg.Integrity;
                t.Tick(Dt, rig.cam); h.Tick(Dt); ws.Tick(Dt); dmg.Step(Dt);
                if (dmg.Integrity < before) integrityLost += before - dmg.Integrity;
                perTick();
            }
        }

        // ---------- (5) soak ----------
        static bool Soak(float minutes)
        {
            var s = rig.Settings;
            s.weapons = true; s.ammo = Ammo.Unlimited; s.aggression = Aggression.Original; s.hostileShare = 1f; s.damageMultiplier = 0.5f; // every car hostile: their shots soak too
            var swW = new Stopwatch(); var swT = new Stopwatch();
            double maxW = 0, maxT = 0; int ticks = 0;
            int midShots = 0, midFx = 0, maxLive = 0;
            int every = Mathf.RoundToInt(5 / Dt), total = Mathf.RoundToInt(minutes * 60 / Dt);
            var rnd = new System.Random(11);
            int edge = t.RandomLaneEdge(rnd); float sl = 0; const float cabSpeed = 20;
            int fired = ws.ShotsFired, hits = ws.TargetHits, cars = t.CarsDestroyed, enemy = HazardSystem.Instance != null ? HazardSystem.Instance.EnemyShots : 0;
            ws.trigger = true;
            for (int k = 1; k <= total; k++)
            {
                if (k % every == 0) ws.Selected = (ws.Selected + 1) % WeaponSystem.Weapons.Length;
                sl += cabSpeed * Dt;
                while (sl >= t.LaneEdgeLength(edge)) { sl -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, sl, out var cf);
                if (!dmg.IsWrecked) { rig.cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); rig.cab.speed = cabSpeed; }
                rig.PlaceCamera();
                swT.Restart(); t.Tick(Dt, rig.cam); h.Tick(Dt); swT.Stop();
                swW.Restart(); ws.Tick(Dt); swW.Stop();
                dmg.Step(Dt);
                maxW = Math.Max(maxW, swW.Elapsed.TotalMilliseconds); maxT = Math.Max(maxT, swT.Elapsed.TotalMilliseconds);
                sumW += swW.Elapsed.TotalMilliseconds; sumT += swT.Elapsed.TotalMilliseconds; ticks++;
                maxLive = Math.Max(maxLive, ws.LiveShots + ws.LiveFx);
                if (k == total / 3) { midShots = ws.shots.Count; midFx = ws.fxs.Count; }
            }
            ws.trigger = false;
            Settle(70); // in-flight shots, mines and blasts run out
            // No leak: every pooled object comes back (drained), and the pools stop growing after the first third.
            bool plateau = ws.shots.Count + ws.fxs.Count <= midShots + midFx + 4 && ws.shots.Count + ws.fxs.Count <= 64;
            bool drained = ws.LiveShots == 0 && ws.LiveFx == 0;
            double avgW = sumW / ticks, avgT = sumT / ticks;
            bool budget = avgW < 0.5 && avgW + avgT < 16.7 / 2; // weapons ≪ a frame; weapons + AI under half a 60 fps frame
            bool ok = plateau && drained && budget && ws.TargetHits > hits;
            log.AppendLine($"  (5) soak {minutes} min: player shots {ws.ShotsFired - fired}, target hits {ws.TargetHits - hits}, cars destroyed {t.CarsDestroyed - cars}, hostile shots {(HazardSystem.Instance != null ? HazardSystem.Instance.EnemyShots : 0) - enemy}, " +
                           $"wrecks {dmg.Wrecks}; pools shots {midShots}→{ws.shots.Count}, fx {midFx}→{ws.fxs.Count}, peak live {maxLive}, drained {drained}; " +
                           $"weapons tick avg {avgW:0.000} ms max {maxW:0.00} ms, traffic+peds+hazards tick avg {avgT:0.000} ms max {maxT:0.00} ms → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }
        static double sumW, sumT;

        // ---------- Stills ----------
        static void Stills(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var s = rig.Settings;
            s.hud = HudMode.Original;
            var g = TrafficTest.Data();
            rig.cockpit.Load(g);
            // A car ahead on a straight lane, the cab 25 m behind it.
            var c = t.cars.Where(q => q.active).OrderBy(q => q.pos.x).First(q => Clear(q.pos - q.fwd * 25f + Vector3.up * 1.2f, q.pos + Vector3.up));
            Face(c.pos - c.fwd * 25f + Vector3.up * 1.25f, c.pos + Vector3.up * 1.05f);
            void Shot(string name, int uzi)
            {
                rig.cockpit.SetReadouts(0, dmg.Integrity, 0, 0, rig.cab.yaw, false, null, null, uzi);
                rig.PlaceCamera();
                t.SyncTransforms();
                t.FaceAll(rig.cam.transform.position); ws.FaceAll(rig.cam.transform.position); h.FaceAll(rig.cam.transform.position);
                DriveTest.Render(rig, Path.Combine(outDir, name), 1920, 1080, log);
            }
            Shot("weapon_cockpit_uzi.png", -1);
            Shot("weapon_cockpit_uzi_flash.png", 4);
            ws.Selected = (int)WeaponSystem.Kind.Missile;
            ws.trigger = true; ws.Tick(Dt); ws.trigger = false;
            for (int i = 0; i < 6; i++) ws.Tick(Dt);
            var ms = ws.shots.First(q => q.active && !q.enemy);
            log.AppendLine($"    cab {rig.cab.position} yaw {rig.cab.yaw:0.0} fwd {rig.cab.Forward}; cam {rig.cam.transform.position} fwd {rig.cam.transform.forward}; car {c.pos}; missile {ms.pos} dir {ms.dir}");
            Shot("weapon_missile_flight.png", -2);
            int blasts = ws.Blasts;
            for (int i = 0; i < 60 && ws.Blasts == blasts; i++) ws.Tick(Dt);
            for (int i = 0; i < 4; i++) ws.Tick(Dt);
            Shot("weapon_explosion.png", -2);
            ws.Selected = (int)WeaponSystem.Kind.Flamethrower;
            ws.trigger = true; ws.Tick(Dt); ws.trigger = false;
            for (int i = 0; i < 3; i++) ws.Tick(Dt);
            Shot("weapon_flame_flight.png", -2);
            ws.Selected = (int)WeaponSystem.Kind.Plasma;
            ws.trigger = true; ws.Tick(Dt); ws.trigger = false;
            for (int i = 0; i < 8; i++) ws.Tick(Dt);
            Shot("weapon_plasma_flight.png", -2);
            Settle(5);
            rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false);
        }
    }
}
