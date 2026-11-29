using System;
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

                // The hoverboy flies: it leaves its spawn, stays about 3 m (±1.2) above the floor and stays alive.
                t.SetJobBox(bx - 1, bx + 1, by - 1, by + 1);
                rig.cab.Teleport(at + Vector3.right * 30f, 0);
                var boy = t.SpawnHoverboy(at, 0, 0, 20);
                var boyStart = boy.pos; float boyFar = 0, lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < 10 * 35; i++)
                {
                    t.Tick(1f / 35f, rig.cam);
                    boyFar = Mathf.Max(boyFar, Vector3.Distance(boy.pos, boyStart));
                    float floor = t.SurfaceY(boy.pos);
                    if (!float.IsNaN(floor)) { float hgt = boy.pos.y + t.tuning.hover - floor; lo = Mathf.Min(lo, hgt); hi = Mathf.Max(hi, hgt); }
                }
                bool flies = boy.active && boyFar > 5f && lo > 1f && hi < 5f;
                pass &= flies;
                log.AppendLine($"hoverboy flew up to {boyFar:0.0} m, height {lo:0.0}–{hi:0.0} m above the floor: {flies}");
                t.ReleaseJobTargets();
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "JOB TARGET TEST PASS" : "JOB TARGET TEST FAIL");
            TrafficTest.Finish(log, pass);
        }
    }
}
