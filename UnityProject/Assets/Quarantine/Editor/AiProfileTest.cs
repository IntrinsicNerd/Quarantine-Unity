using System;
using System.Text;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>Step 22 batch: the Original car and pedestrian profiles (step 11 decode), the cab scripted along the lanes at
    /// 20 m/s. -executeMethod Quarantine.Editor.AiProfileTest.OriginalSoakBatch -dataPath dir [-minutes 3] [-out log].
    /// Fails if more than 10 cars or 10 peds are live, an actor is live 6+ cells from the cab after a tick, a car leaves the
    /// road, nothing spawns, or the live switch Original → Calm → Original throws.</summary>
    public static class AiProfileTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };

        public static void OriginalSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 3;
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in Districts) pass &= Soak(stem, g, minutes, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "AI PROFILE SOAK PASS" : "AI PROFILE SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool Soak(string stem, GameData g, float minutes, StringBuilder log)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            var peds = t.peds;
            var cab = rig.cab;
            rig.Settings.carAi = AiProfile.Original; rig.Settings.pedAi = AiProfile.Original;
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt);
            var rnd = new System.Random(11);
            int edge = t.RandomLaneEdge(rnd); float s = 0; const float cabSpeed = 20;
            int maxCars = 0, maxPeds = 0, farCars = 0, farPeds = 0, offRoad = 0, carSpawnSum = 0, pedSpawnSum = 0;
            float spawnCellSum = 0; int spawnSamples = 0;
            for (int k = 1; k <= ticks; k++)
            {
                s += cabSpeed * dt;
                while (s >= t.LaneEdgeLength(edge)) { s -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, s, out var cf);
                cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); cab.speed = cabSpeed;
                rig.PlaceCamera();
                // The live switch: a minute of Calm in the middle (density model), then Original again.
                if (k == ticks / 3) { rig.Settings.carAi = AiProfile.Calm; rig.Settings.pedAi = AiProfile.Calm; }
                if (k == ticks / 2) { rig.Settings.carAi = AiProfile.Original; rig.Settings.pedAi = AiProfile.Original; }
                bool original = rig.Settings.carAi == AiProfile.Original;
                int liveBefore = t.LiveCars, pedsBefore = peds != null ? peds.LivePeds : 0;
                t.Tick(dt, rig.cam);
                if (t.LiveCars > liveBefore) carSpawnSum += t.LiveCars - liveBefore;
                if (peds != null && peds.LivePeds > pedsBefore) pedSpawnSum += peds.LivePeds - pedsBefore;
                if (!original || k < ticks / 2 + Mathf.RoundToInt(60 / dt)) continue; // let the window settle after the switch back
                t.IsRoadCell(cab.position, out int cx, out int cy);
                maxCars = Mathf.Max(maxCars, t.LiveCars);
                foreach (var c in t.cars)
                {
                    if (!c.active) continue;
                    t.IsRoadCell(c.pos, out int x, out int y);
                    if (OriginalAi.Retire(x - cx, y - cy)) farCars++;
                    if (!t.IsRoadCell(c.pos, out _, out _)) offRoad++;
                    int d = Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(y - cy));
                    spawnCellSum += d; spawnSamples++;
                }
                if (peds != null)
                {
                    maxPeds = Mathf.Max(maxPeds, peds.LivePeds);
                    foreach (var p in peds.peds)
                    {
                        if (!p.active) continue;
                        t.IsRoadCell(p.pos, out int x, out int y);
                        if (OriginalAi.Retire(x - cx, y - cy)) farPeds++;
                    }
                }
            }
            bool ok = maxCars <= OriginalAi.VehicleSlots && maxPeds <= OriginalAi.PedSlots && farCars == 0 && farPeds == 0 && offRoad == 0
                      && carSpawnSum > 0 && pedSpawnSum > 0;
            log.AppendLine($"{stem} [Original]: {t.Status}; max live cars {maxCars}, max live peds {maxPeds}, far cars {farCars}, far peds {farPeds}, " +
                           $"off-road {offRoad}, car spawns {carSpawnSum}, ped spawns {pedSpawnSum}, mean car cell distance {(spawnSamples > 0 ? spawnCellSum / spawnSamples : 0):0.0}, " +
                           $"stuck respawns {t.StuckRespawns}, ped spawn fails walk/trig/nodes/crosswalk {(peds != null ? string.Join("/", peds.OriginalSpawnFails) : "-")} → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }
    }
}
