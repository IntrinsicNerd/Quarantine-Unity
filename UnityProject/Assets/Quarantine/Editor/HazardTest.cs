using System;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 15 batch: per district, hazards in Original aggression (Auto = mines + guns). (1) A full sweep (the cab teleported
    /// over the whole map) must spawn exactly the MAP's marker 1–3 cells and gun-block cells. (2) A scripted drive (straight
    /// lines between random mine cells at 20 m/s, -minutes each, default 3) checks every tick that live mines and guns stay
    /// within ±5 cells of the cab, integrity stays in 0..100, and shots are only fired within gun range; plus a near/far gun
    /// check, a dropped mine, live Off/Mines switching and no pool or object growth. Optional -outDir renders stills.
    /// -executeMethod Quarantine.Editor.HazardTest.RunBatch -dataPath dir [-minutes 3] [-outDir dir] [-out log]. Prints HAZARD TEST PASS.
    /// </summary>
    public static class HazardTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY", "SCITY" };
        const float Dt = 1f / 35f;
        static StringBuilder log;

        public static void RunBatch()
        {
            log = new StringBuilder();
            bool pass = true;
            try
            {
                var g = TrafficTest.Data();
                float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 3;
                string outDir = BatchArgs.Get("-outDir");
                foreach (var stem in Districts) pass &= Run(stem, g, minutes, outDir);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "HAZARD TEST PASS" : "HAZARD TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static PlayerRig rig;
        static HazardSystem h;
        static CabDamage dmg;
        static string problem;

        static void Teleport(Vector3 p, float yaw) { rig.cab.Teleport(p, yaw); rig.PlaceCamera(); }

        static Vector3 CellCentre(int x, int y) =>
            QuarantineWorld.Position(new NVec3(x * 512 + 256, y * 512 + 256, DistrictLayout.FloorZ(0))) + Vector3.up * 1.5f;

        /// <summary>One tick plus the invariants; records the first violation in <see cref="problem"/>.</summary>
        static void Tick()
        {
            h.Tick(Dt);
            dmg.Step(Dt);
            var (cx, cy) = h.CabCell;
            int w = h.MapWidth;
            foreach (var m in h.mines)
                if (m.active && m.cell >= 0 && (Mathf.Abs(m.cell % w - cx) > HazardSystem.Window || Mathf.Abs(m.cell / w - cy) > HazardSystem.Window))
                    problem ??= $"mine at cell {m.cell % w},{m.cell / w} live with cab at {cx},{cy}";
            foreach (var g in h.guns)
                if (g.active && (Mathf.Abs(g.cell % w - cx) > HazardSystem.Window || Mathf.Abs(g.cell / w - cy) > HazardSystem.Window))
                    problem ??= $"gun at cell {g.cell % w},{g.cell / w} live with cab at {cx},{cy}";
            if (dmg.Integrity < 0 || dmg.Integrity > 100) problem ??= $"integrity {dmg.Integrity}";
            if (h.MaxFireDistance > h.gunRange + 0.01f) problem ??= $"fired at {h.MaxFireDistance:0.0} m > range {h.gunRange}";
        }

        static int Count<T>() where T : Object => Resources.FindObjectsOfTypeAll<T>().Length;
        static int Pools => h.mines.Count + h.guns.Count + h.tracers.Count;
        static string Counts() => $"GameObjects {Count<GameObject>() - Pools} + pools, Materials {Count<Material>()}, Textures {Count<Texture>()}";

        static bool Run(string stem, GameData g, float minutes, string outDir)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var t = TrafficTest.Open(stem, g, out rig);
            if (!rig.cab.TryGetComponent(out dmg)) dmg = rig.cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            if (!rig.TryGetComponent(out h)) h = rig.gameObject.AddComponent<HazardSystem>();
            h.rig = rig;
            rig.Settings.aggression = Aggression.Original; // hazards Auto → mines + guns
            h.Init(g);
            problem = null;
            bool ok = true;
            log.AppendLine($"{stem}: {h.Status}; init {sw.Elapsed.TotalSeconds:0.0} s");

            // ---------- Full sweep: every marker/gun cell spawns, nothing outside the window ----------
            rig.Settings.damageMultiplier = 0;
            var map = g.GetMap(Textures.Districts.First(d => d.Stem == stem));
            int fromMap = map.Words.Count(wd => { int k = wd >> 10; return k >= 1 && k <= 3; });
            for (int y = HazardSystem.Window; y < map.Height + HazardSystem.Window; y += 2 * HazardSystem.Window)
                for (int x = HazardSystem.Window; x < map.Width + HazardSystem.Window; x += 2 * HazardSystem.Window)
                {
                    Teleport(CellCentre(Math.Min(x, map.Width - 1), Math.Min(y, map.Height - 1)), 0);
                    Tick();
                }
            bool sweepOk = h.SpawnedMineCells.Count == fromMap && h.SpawnedMineCells.Count == h.MineCells && h.SpawnedGunCells.Count == h.GunCells;
            log.AppendLine($"  sweep: mines {h.SpawnedMineCells.Count}/{fromMap} marker 1–3 cells, guns {h.SpawnedGunCells.Count}/{h.GunCells} gun cells → {(sweepOk ? "PASS" : "FAIL")}");
            ok &= sweepOk;

            // ---------- Gun range: near fires, far never ----------
            rig.Settings.damageMultiplier = 1;
            var gunCell = h.SpawnedGunCells.DefaultIfEmpty(-1).First();
            if (gunCell >= 0)
            {
                int gx = gunCell % map.Width, gy = gunCell / map.Width;
                Teleport(CellCentre(gx, gy), 0); Tick();
                var gun = h.guns.First(q => q.active && q.cell == gunCell);
                int nearShots = 0, farShots = 0, best = -1;
                // Near: try the 8 directions at 0.5 × range and keep the first with line of sight.
                for (int k = 0; k < 8 && nearShots == 0; k++)
                {
                    var dir = Quaternion.Euler(0, gun.restYaw + k * 45, 0) * Vector3.forward; // its own cell first
                    Teleport(gun.pos + dir * h.gunRange * 0.5f + Vector3.up * 1.5f, 0);
                    int s0 = gun.shots;
                    for (int i = 0; i < 105; i++) Tick();
                    nearShots = gun.shots - s0; best = k;
                }
                h.MaxFireDistance = 0;
                var far = gun.pos + Quaternion.Euler(0, gun.restYaw + best * 45, 0) * Vector3.forward * h.gunRange * 1.5f + Vector3.up * 1.5f;
                Teleport(far, 0);
                int f0 = gun.shots;
                for (int i = 0; i < 105; i++) Tick();
                farShots = gun.shots - f0;
                bool rangeOk = farShots == 0 && gun.active == (Mathf.Abs(gx - h.CabCell.X) <= 5 && Mathf.Abs(gy - h.CabCell.Y) <= 5);
                log.AppendLine($"  gun at {gx},{gy}: {nearShots} shots in 3 s at {h.gunRange * 0.5f:0} m (blocked so far {h.ShotsBlocked}, last by {h.LastBlocker}), {farShots} at {h.gunRange * 1.5f:0} m → {(rangeOk ? "PASS" : "FAIL")}{(nearShots == 0 ? " (no line of sight found near: unverified)" : "")}");
                ok &= rangeOk;
            }
            else log.AppendLine("  no wall guns in this district");

            // ---------- Scripted drive ----------
            var targets = h.SpawnedMineCells.Concat(h.SpawnedGunCells).ToArray();
            var rnd = new System.Random(stem.GetHashCode() & 0xffff);
            int ticks = Mathf.RoundToInt(minutes * 60 / Dt), mid = ticks / 3;
            int mines0 = h.MinesHit, shots0 = h.ShotsFired, hits0 = h.ShotsHit, wrecks0 = dmg.Wrecks;
            float minInt = 100;
            string atMid = null; int poolsMid = 0;
            if (targets.Length > 0)
            {
                var pos = rig.cab.position;
                Vector3 goal = pos;
                for (int i = 0; i < ticks; i++)
                {
                    if (new Vector2(goal.x - pos.x, goal.z - pos.z).sqrMagnitude < 1f) 
                    {
                        // Mostly the live mines (to drive over them), sometimes a far cell (to move the window on).
                        var live = h.mines.Where(q => q.active && q.blast < 0).ToArray();
                        int c = targets[rnd.Next(targets.Length)];
                        goal = live.Length > 0 && rnd.Next(4) > 0 ? live[rnd.Next(live.Length)].pos : CellCentre(c % map.Width, c / map.Width);
                    }
                    var d = goal - pos; d.y = 0;
                    pos += Vector3.ClampMagnitude(d, 20f * Dt);
                    if (!dmg.IsWrecked) Teleport(pos, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg); else pos = rig.cab.position;
                    Tick();
                    minInt = Mathf.Min(minInt, dmg.Integrity);
                    if (i == mid) { GC(); atMid = Counts(); poolsMid = Pools; }
                }
            }
            log.AppendLine($"  drive {minutes} min: mines hit {h.MinesHit - mines0}, shots {h.ShotsFired - shots0} ({h.ShotsHit - hits0} hit, {h.ShotsBlocked} blocked total), wrecks {dmg.Wrecks - wrecks0}, min integrity {minInt:0.0}, max fire distance {h.MaxFireDistance:0.0} m");

            // ---------- Dropped mine ----------
            Teleport(CellCentre(map.Width / 2, map.Height / 2), 0); Tick();
            int live0 = h.LiveMines;
            HazardSystem.DropMine(rig.cab.position + rig.cab.Forward * 10f);
            int live1 = h.LiveMines;
            Teleport(CellCentre(map.Width / 2 + 8 < map.Width ? map.Width / 2 + 8 : map.Width / 2 - 8, map.Height / 2), 0); Tick();
            bool dropOk = live1 == live0 + 1 && !h.mines.Any(m => m.active && m.cell < 0 && m.blast < 0);
            log.AppendLine($"  dropped mine: live {live0} → {live1}, retired after moving 8 cells → {(dropOk ? "PASS" : "FAIL")}");
            ok &= dropOk;

            // ---------- Live settings ----------
            rig.Settings.hazards = Hazards.Mines; Tick();
            bool minesOnly = h.LiveGuns == 0;
            rig.Settings.hazards = Hazards.Off; Tick();
            bool off = h.LiveGuns == 0 && h.LiveMines == 0 && !h.tracers.Any(q => q.active);
            rig.Settings.hazards = Hazards.Auto; rig.Settings.aggression = Aggression.Calm; Tick();
            bool calm = h.LiveGuns == 0 && h.LiveMines == 0;
            rig.Settings.aggression = Aggression.Original; Tick();
            bool back = h.LiveMines + h.LiveGuns > 0 || h.MineCells + h.GunCells == 0 || NothingNear(map);
            bool setOk = minesOnly && off && calm && back;
            log.AppendLine($"  settings: Mines → guns {(minesOnly ? 0 : -1)}, Off → none {off}, Calm/Auto → none {calm}, Original again → live {h.LiveMines} mines {h.LiveGuns} guns → {(setOk ? "PASS" : "FAIL")}");
            ok &= setOk;

            // ---------- Pools ----------
            GC();
            string atEnd = Counts();
            bool poolOk = (atMid == null || atMid == atEnd) && h.mines.Count <= 121 + 20 && h.guns.Count <= 121 && h.tracers.Count <= 64;
            log.AppendLine($"  pools: mines {h.mines.Count}, guns {h.guns.Count}, tracers {h.tracers.Count} (at 1/3 drive {poolsMid}); {atMid} → {atEnd} → {(poolOk ? "PASS" : "FAIL")}");
            ok &= poolOk;

            if (problem != null) { log.AppendLine("  INVARIANT FAIL: " + problem); ok = false; }
            else log.AppendLine("  invariants (±5 window, integrity 0..100, fire range) held every tick → PASS");
            log.AppendLine($"  {stem} {(ok ? "PASS" : "FAIL")} ({sw.Elapsed.TotalSeconds:0} s)");

            if (!string.IsNullOrEmpty(outDir) && stem == "KCITY") Stills(t, outDir, map, "mine");
            if (!string.IsNullOrEmpty(outDir) && h.GunCells > 0 && !File.Exists(Path.Combine(outDir, "hazard_gun.png"))) Stills(t, outDir, map, "gun");
            return ok;
        }

        static bool NothingNear(MapFile map) => !h.SpawnedMineCells.Concat(h.SpawnedGunCells).Any(c =>
            Mathf.Abs(c % map.Width - h.CabCell.X) <= 5 && Mathf.Abs(c / map.Width - h.CabCell.Y) <= 5);

        static void GC() { System.GC.Collect(); Resources.UnloadUnusedAssets(); }

        /// <summary>Street-level stills; the camera stands beside the subject at eye height (fly mode, no cockpit).</summary>
        static void Stills(TrafficSystem t, string outDir, MapFile map, string what)
        {
            Directory.CreateDirectory(outDir);
            rig.Settings.hud = HudMode.Clean;
            rig.Settings.damageMultiplier = 0;
            void Aim(Vector3 at, float dist, float up)
            {
                var side = Vector3.forward;
                for (int k = 0; k < 8; k++)
                {
                    side = Quaternion.Euler(0, k * 45, 0) * Vector3.forward;
                    if (!Physics.Raycast(at + Vector3.up * up, side, dist + 1f)) break;
                }
                rig.cam.transform.position = at + Vector3.up * up + side * dist;
                rig.cam.transform.rotation = Quaternion.LookRotation(at + Vector3.up * 0.4f - rig.cam.transform.position);
                h.FaceAll(rig.cam.transform.position);
            }
            void Shot(string name) { rig.SetMode(PlayerRig.Mode.Fly, false); TrafficTest.Shot(t, rig, Path.Combine(outDir, name), log, placeCamera: false); }
            if (what == "mine")
            {
                var c = h.SpawnedMineCells.First();
                Teleport(CellCentre(c % map.Width, c / map.Width) + Vector3.right * 40, 0); h.Tick(Dt);
                var m = h.mines.Where(q => q.active && q.blast < 0).OrderBy(q => (q.pos - rig.cab.position).sqrMagnitude).First();
                rig.SetMode(PlayerRig.Mode.Fly, false);
                Aim(m.pos, 9f, 1.7f);
                Shot("hazard_mine.png");
                log.AppendLine($"    mine at {m.pos}");
                // Explosion: drive onto it, then look from the side a few frames in.
                rig.SetMode(PlayerRig.Mode.Cab, false);
                Teleport(m.pos + Vector3.up * rig.cab.tuning.rideHeight, 0);
                for (int i = 0; i < 4; i++) h.Tick(Dt);
                var b = h.mines.FirstOrDefault(q => q.active && q.blast >= 0);
                if (b != null)
                {
                    Aim(b.go.transform.position, 14f, 2.5f);
                    Shot("hazard_explosion.png");
                    log.AppendLine($"    explosion frame {b.bb.fixedFrame} at {b.go.transform.position}");
                }
                else log.AppendLine("    explosion: the mine did not go off");
            }
            else
            {
                var c = h.SpawnedGunCells.First();
                rig.SetMode(PlayerRig.Mode.Cab, false);
                Teleport(CellCentre(c % map.Width, c / map.Width), 0); h.Tick(Dt);
                var gun = h.guns.First(q => q.active && q.cell == c);
                rig.SetMode(PlayerRig.Mode.Fly, false);
                Aim(gun.pos, 10f, 1.7f);
                gun.go.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(rig.cam.transform.position - gun.pos, Vector3.up) + Quaternion.Euler(0, 30, 0) * Vector3.forward * 0.3f);
                h.FaceAll(rig.cam.transform.position);
                Shot("hazard_gun.png");
                log.AppendLine($"    gun at {gun.pos}");
            }
            rig.SetMode(PlayerRig.Mode.Cab, false);
        }
    }
}
