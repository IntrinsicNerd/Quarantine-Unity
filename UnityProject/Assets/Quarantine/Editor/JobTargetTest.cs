using System;
using System.Collections.Generic;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine.Editor
{
    /// <summary>
    /// Follow-up 3: a job target drives (attack mode 6) and stays within its job box grown by 2 cells; a lump (drives: false) stays put.
    /// -executeMethod Quarantine.Editor.JobTargetTest.RunBatch -dataPath dir [-out log]. Prints JOB TARGET TEST PASS.
    /// </summary>
    public static class JobTargetTest
    {
        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass;
            try
            {
                var t = TrafficTest.Open("KCITY", TrafficTest.Data(), out var rig);
                // A box of 3 × 3 cells round the first road cell that has a lane.
                var at = rig.cab.position; // the spawn is on a road
                t.IsRoadCell(at, out int bx, out int by);
                t.SetJobBox(bx - 1, bx + 1, by - 1, by + 1);
                var car = t.SpawnJobTarget(at, 0, 1, 0, 50);
                var lump = t.SpawnJobTarget(at + Vector3.right * 4, 0, 0, 0, 1, drives: false);
                var start = car.pos; var lumpAt = lump.pos;
                float far = 0; int outside = 0;
                for (int i = 0; i < 20 * 35; i++)
                {
                    t.Tick(1f / 35f, rig.cam);
                    far = Mathf.Max(far, (car.pos - start).magnitude);
                    t.IsRoadCell(car.pos, out int cx, out int cy);
                    if (cx < bx - 3 || cx > bx + 3 || cy < by - 3 || cy > by + 3) outside++;
                }
                bool drives = !car.parked && far > 10f, stays = outside == 0, still = (lump.pos - lumpAt).magnitude < 0.01f && car.active && lump.active;
                pass = drives && stays && still;
                log.AppendLine($"parked {car.parked}, speed {car.speed:0.0}, edge {car.edge}; box ({bx},{by}) ±1: target drove up to {far:0.0} m {drives}, frames outside box+2: {outside} {stays}; lump still {still}");
                t.ReleaseJobTargets();

                // An armed target (rocket front gun) whose goal is the cab fires once it faces it (attack mode 6).
                var g = TrafficTest.Data();
                if (!rig.TryGetComponent(out HazardSystem h)) h = rig.gameObject.AddComponent<HazardSystem>();
                h.rig = rig; h.Init(g); rig.Settings.enemyWeapons = true;
                t.SetJobBox(bx - 1, bx + 1, by - 1, by + 1);
                var gunner = t.SpawnJobTarget(at, 0, 1, 0, 50, frontGun: (int)OriginalAi.FrontGun.Rocket);
                int shots0 = t.FrontShots; bool fired = false;
                for (int i = 0; i < 20 * 35 && !fired; i++)
                {
                    gunner.jobGoal = 2;
                    rig.cab.Teleport(gunner.pos + new Vector3(gunner.fwd.x, 0, gunner.fwd.z).normalized * 20f + Vector3.up * 2f, 0);
                    t.Tick(1f / 35f, rig.cam); h.Tick(1f / 35f);
                    fired = t.FrontShots > shots0;
                }
                pass &= fired;
                log.AppendLine($"armed target with the cab as goal fired its front gun: {fired}");
                t.ReleaseJobTargets();

                // The volley (DS:5B60): one front-gun firing puts out exactly 2 bullets, then a 10 s cooldown.
                t.SetJobBox(bx - 1, bx + 1, by - 1, by + 1);
                var volley = t.SpawnJobTarget(at, 0, 1, 0, 50, frontGun: (int)OriginalAi.FrontGun.Volley);
                int bullets0 = t.BurstBullets, firings0 = t.FrontShots;
                for (int i = 0; i < 3 * 35; i++)
                {
                    volley.jobGoal = 2;
                    rig.cab.Teleport(volley.pos + new Vector3(volley.fwd.x, 0, volley.fwd.z).normalized * 20f + Vector3.up * 2f, 0);
                    t.Tick(1f / 35f, rig.cam); h.Tick(1f / 35f);
                }
                bool twoShots = t.FrontShots == firings0 + 1 && t.BurstBullets == bullets0 + 2;
                pass &= twoShots;
                log.AppendLine($"volley: {t.FrontShots - firings0} firing(s), {t.BurstBullets - bullets0} bullets in 3 s (expect 1 and 2): {twoShots}");
                t.ReleaseJobTargets();

                // The hoverboy flies: it leaves its spawn, stays about 3 m (±1.2) above the floor and stays alive.
                t.SetJobBox(bx - 1, bx + 1, by - 1, by + 1);
                rig.cab.Teleport(at + Vector3.right * 30f, 0);
                var boy = t.SpawnHoverboy(at, 0, 0, 20);
                var boyStart = boy.pos; int crossed = 0; float boyFar = 0, lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < 10 * 35; i++)
                {
                    var before = boy.pos;
                    t.Tick(1f / 35f, rig.cam);
                    if (ThroughWall(before, boy.pos)) crossed++;
                    boyFar = Mathf.Max(boyFar, Vector3.Distance(boy.pos, boyStart));
                    float floor = float.NaN; // as HoverboyTick: the highest flat non-car surface below
                    foreach (var hit in Physics.RaycastAll(boy.pos + Vector3.up * 40f, Vector3.down, 200f, ~0, QueryTriggerInteraction.Ignore))
                        if (hit.collider.attachedRigidbody == null && hit.normal.y > 0.7f && (float.IsNaN(floor) || hit.point.y > floor) && hit.point.y < boy.pos.y + 2f) floor = hit.point.y;
                    if (!float.IsNaN(floor)) { float hgt = boy.pos.y + t.tuning.hover - floor; lo = Mathf.Min(lo, hgt); hi = Mathf.Max(hi, hgt); }
                }
                bool flies = boy.active && boyFar > 5f && lo > 1f && hi < 5f;
                pass &= flies;
                log.AppendLine($"hoverboy flew up to {boyFar:0.0} m, height {lo:0.0}–{hi:0.0} m above the floor: {flies}");

                // Walls: with the cab parked behind the nearest building the rival keeps heading through it; it must never pass a wall.
                Vector3 wallDir = default; float wallAt = float.MaxValue;
                for (int a = 0; a < 16; a++)
                {
                    var d = Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward;
                    if (Physics.Raycast(boy.pos, d, out var w, 40f, ~0, QueryTriggerInteraction.Ignore) && w.collider.attachedRigidbody == null && Mathf.Abs(w.normal.y) < 0.7f && w.distance < wallAt) { wallAt = w.distance; wallDir = d; }
                }
                bool sawWall = wallAt < float.MaxValue; int hits0 = t.HoverboyWallHits;
                for (int i = 0; sawWall && i < 15 * 35; i++)
                {
                    rig.cab.Teleport(boy.pos + wallDir * (wallAt + 40f), 0);
                    var before = boy.pos;
                    t.Tick(1f / 35f, rig.cam);
                    if (ThroughWall(before, boy.pos)) crossed++;
                }
                bool walls = sawWall && crossed == 0 && boy.active && t.HoverboyWallHits > hits0;
                pass &= walls;
                log.AppendLine($"hoverboy and walls: wall found {sawWall} at {wallAt:0.0} m, frames through a wall {crossed}, wall contacts {t.HoverboyWallHits - hits0}: {walls}");
                t.ReleaseJobTargets();

                // Its look: the district's boss bank (PCITY: HOVRSET), its hover discs cycling the 3 frames.
                var tp = TrafficTest.Open("PCITY", TrafficTest.Data(), out var rigP);
                var pb = tp.SpawnHoverboy(rigP.cab.position, 0, 0, 20);
                var frames = new HashSet<int>();
                for (int i = 0; i < 35; i++) { tp.Tick(1f / 35f, rigP.cam); frames.Add(pb.billboard.fixedFrame); }
                bool look = pb.billboard.Bank != null && pb.billboard.Bank.Name == "HOVRSET" && frames.Count == 3;
                pass &= look;
                log.AppendLine($"PCITY hoverboy draws {pb.billboard.Bank?.Name}, frames seen {string.Join(",", frames)}: {look}");
                tp.ReleaseJobTargets();
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "JOB TARGET TEST PASS" : "JOB TARGET TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        /// <summary>A steep static surface between two positions of the flying rival (its body height and 1 m lower).</summary>
        static bool ThroughWall(Vector3 a, Vector3 b)
        {
            for (int k = 0; k < 2; k++)
                foreach (var h in Physics.RaycastAll(a + Vector3.down * k, b - a, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider.attachedRigidbody == null && Mathf.Abs(h.normal.y) < 0.7f) return true;
            return false;
        }
    }
}
