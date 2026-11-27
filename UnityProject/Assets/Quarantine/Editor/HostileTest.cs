using System;
using System.Collections.Generic;
using System.Text;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>Step 15 batch: hostile traffic soak with the cab scripted along the lanes at 20 m/s (as in PedTest's soak).
    /// -executeMethod Quarantine.Editor.HostileTest.SoakBatch -dataPath dir [-minutes 10] [-aggression Original|Calm|Both] [-out log].
    /// Fails if a car leaves the road, a wall lies between a car and its lane point (knocked or swerved through it), two cars overlap for over 2 s, the cab's integrity
    /// leaves 0..100, a wreck does not respawn at 100 %, no car is ever live, or (Calm) any hostile car, side ram or mine appears (calm cars
    /// already bump the scripted cab from behind at turns; those rear-ends are the step 13 behaviour and must match it).</summary>
    public static class HostileTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };

        public static void SoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 10;
            string which = BatchArgs.Get("-aggression") ?? "Both";
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in Districts)
                {
                    if (which != "Calm") pass &= Soak(stem, g, minutes, AiProfile.Original, log);
                    if (which != "Original") pass &= Soak(stem, g, minutes, AiProfile.Calm, log);
                }
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "HOSTILE SOAK PASS" : "HOSTILE SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool IsWall(Vector3 n) => Mathf.Abs(n.y) < 0.7f;

        static bool Soak(string stem, GameData g, float minutes, AiProfile aggression, StringBuilder log)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var t = TrafficTest.Open(stem, g, out var rig);
            var cab = rig.cab;
            if (!cab.TryGetComponent(out CabDamage dmg)) dmg = cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            rig.Settings.carAi = aggression; // Hostile flags are rolled on the first Tick (the live-switch path)
            log.AppendLine($"{stem} [{aggression}]: {t.Status}; target {t.TargetCars}, live {t.LiveCars}, hostile {Hostile(t)}");

            int rearEnds = 0, rams = 0, mines = 0;
            void OnImpact(Collider other, Vector3 n, Vector3 rel)
            {
                foreach (var c in t.cars)
                    if (c.active && other != null && c.go == other.gameObject) { if (Vector3.Dot(n, c.fwd) > 0.7f) rearEnds++; else rams++; return; }
            }
            void OnMine(Vector3 p) => mines++;
            cab.Impact += OnImpact;
            TrafficSystem.MineDropped += OnMine;
            try
            {
                float dt = 1f / t.tuning.tickRate;
                int ticks = Mathf.RoundToInt(minutes * 60 / dt), every = Mathf.RoundToInt(60 / dt);
                var rnd = new System.Random(7);
                int edge = t.RandomLaneEdge(rnd); float s = 0; const float cabSpeed = 20;
                var overlapSince = new Dictionary<long, float>(); var seen = new HashSet<long>();
                var hits = new RaycastHit[16];
                float worstOverlap = 0, minInt = 100, maxInt = 100, wreckAt = -1;
                int offRoad = 0, wallCross = 0, badRespawn = 0, maxLive = 0, lastR = 0, lastRam = 0, lastM = 0;
                for (int k = 1; k <= ticks; k++)
                {
                    float now = k * dt;
                    s += cabSpeed * dt;
                    while (s >= t.LaneEdgeLength(edge)) { s -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                    var cp = t.Eval(edge, s, out var cf);
                    if (!dmg.IsWrecked) { cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg); cab.speed = cabSpeed; }
                    rig.PlaceCamera();
                    bool wasWrecked = dmg.IsWrecked;
                    t.Tick(dt, rig.cam); maxLive = Mathf.Max(maxLive, t.LiveCars);
                    dmg.Step(dt);
                    if (!wasWrecked && dmg.IsWrecked) wreckAt = now;
                    if (wasWrecked && !dmg.IsWrecked && (dmg.Integrity != 100 || now - wreckAt > dmg.wreckDelay + 0.1f)) badRespawn++;
                    minInt = Mathf.Min(minInt, dmg.Integrity); maxInt = Mathf.Max(maxInt, dmg.Integrity);

                    var cars = t.cars;
                    seen.Clear();
                    for (int i = 0; i < cars.Count; i++)
                    {
                        var c = cars[i];
                        if (!c.active) continue;
                        // Through a wall: the ray from the car's lane point (on the road) to where it is drawn, knocked or swerved.
                        var lift = Vector3.up * (t.tuning.hover + t.tuning.colliderSize.y / 2);
                        var a = t.Eval(c.edge, c.s, out _) + lift; var b = c.pos + lift;
                        if ((b - a).sqrMagnitude > 1e-6f)
                        {
                            int n = Physics.RaycastNonAlloc(a, (b - a).normalized, hits, (b - a).magnitude + t.tuning.colliderSize.x / 2 - 0.05f, cab.mask, QueryTriggerInteraction.Ignore);
                            for (int h = 0; h < n; h++)
                                if (hits[h].collider.attachedRigidbody == null && !hits[h].collider.transform.IsChildOf(rig.transform) && IsWall(hits[h].normal))
                                { if (wallCross++ < 3) log.AppendLine($"    wall crossing at {now:0.0}s: car {i} edge {c.edge} side {c.side:0.00} knock {c.knock.magnitude:0.00} from {a} to {b}"); break; }
                        }
                        for (int j = i + 1; j < cars.Count; j++)
                        {
                            if (!cars[j].active || (c.pos - cars[j].pos).sqrMagnitude >= 4f) continue;
                            long key = i * 100000L + j; seen.Add(key);
                            if (!overlapSince.ContainsKey(key)) overlapSince[key] = now;
                            worstOverlap = Mathf.Max(worstOverlap, now - overlapSince[key]);
                        }
                    }
                    if (overlapSince.Count != seen.Count) { var drop = new List<long>(); foreach (var kv in overlapSince) if (!seen.Contains(kv.Key)) drop.Add(kv.Key); foreach (var d in drop) overlapSince.Remove(d); }
                    if (k % Mathf.RoundToInt(1 / dt) == 0)
                        foreach (var c in cars) if (c.active && !t.IsRoadCell(c.pos, out _, out _)) offRoad++;
                    if (k % every == 0)
                    {
                        log.AppendLine($"  {now,5:0}s live {t.LiveCars,3} hostile {Hostile(t),3} rear-ends {rearEnds - lastR,3} rams {rams - lastRam,3} mines {mines - lastM,3} integrity {dmg.Integrity,5:0.0} wrecks {dmg.Wrecks}");
                        lastR = rearEnds; lastRam = rams; lastM = mines;
                    }
                }
                bool calmClean = aggression != AiProfile.Calm || (rams + mines + t.HostileHits + t.MinesDropped == 0 && Hostile(t) == 0);
                bool ok = offRoad == 0 && wallCross == 0 && worstOverlap <= 2f && minInt >= 0 && maxInt <= 100 && badRespawn == 0 && maxLive > 0 && calmClean;
                log.AppendLine($"  {stem} [{aggression}]: off-road samples {offRoad}, wall crossings {wallCross}, longest overlap {worstOverlap:0.00} s, " +
                               $"rear-ends {rearEnds} ({rearEnds / minutes:0.0}/min), rams {rams} ({rams / minutes:0.0}/min), mines {mines} ({mines / minutes:0.0}/min), " +
                               $"integrity {minInt:0.0}..{maxInt:0.0}, wrecks {dmg.Wrecks} (bad respawns {badRespawn}), hostile hits {t.HostileHits}, stuck respawns {t.StuckRespawns} " +
                               $"({string.Join("/", t.StuckBy)}), knock clamps {t.KnockClamps}, {sw.Elapsed.TotalSeconds:0} s wall → {(ok ? "PASS" : "FAIL")}");
                return ok;
            }
            finally { cab.Impact -= OnImpact; TrafficSystem.MineDropped -= OnMine; }
        }

        static int Hostile(TrafficSystem t) { int n = 0; foreach (var c in t.cars) if (c.active && c.hostile) n++; return n; }
    }
}
