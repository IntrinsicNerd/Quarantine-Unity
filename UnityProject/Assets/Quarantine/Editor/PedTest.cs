using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>Batch checks for step 09 pedestrians. All take -dataPath; the render ones need graphics and -outDir.</summary>
    public static class PedTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY", "SCITY" };

        // ---------- Soak ----------
        /// <summary>-executeMethod Quarantine.Editor.PedTest.PedSoakBatch -dataPath dir [-minutes 10] [-pedAi Original] [-districts A,B] [-out log]. Exit 0 = pass.
        /// With -pedAi Original the peds don't flee; the soak then needs jaywalks instead (and checks the jaywalkers' floor and walls).
        /// Traffic on, the cab driven along lanes at 20 m/s so peds flee. Fails if a ped is off the floor (&gt; 0.3 m) or
        /// within 0.9 m of a wall for 1 s or more, or if a car comes within 1 m of a ped.</summary>
        public static void PedSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 10;
            try
            {
                var g = TrafficTest.Data();
                var only = BatchArgs.Get("-districts");
                foreach (var stem in only != null ? only.Split(',') : Districts) pass &= Soak(stem, g, minutes, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "PED SOAK PASS" : "PED SOAK FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool Soak(string stem, GameData g, float minutes, StringBuilder log)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var t = TrafficTest.Open(stem, g, out var rig);
            var p = t.peds;
            bool original = string.Equals(BatchArgs.Get("-pedAi"), "Original", StringComparison.OrdinalIgnoreCase);
            if (original) rig.Settings.pedAi = AiProfile.Original;
            log.AppendLine($"{stem}: {p.Status}; ped height {p.StandingHeight(g):0.00} m; init {sw.Elapsed.TotalSeconds:0.0} s");
            if (!p.Ready)
            {
                bool none = p.LivePeds == 0;
                log.AppendLine($"  {stem}: no walkways, {p.LivePeds} peds → {(none ? "PASS" : "FAIL")}");
                return none;
            }
            log.AppendLine("   time  live  target  off-floor  in-wall  flee(+30s)  car-ped<1m  waiting  hailing  ped-stops(car)");
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt), every = Mathf.RoundToInt(30 / dt), jump = Mathf.RoundToInt(20 / dt), sample = Mathf.Max(1, Mathf.RoundToInt(0.25f / dt));
            var rnd = new System.Random(7);
            int edge = t.RandomLaneEdge(rnd); float s = 0; const float cabSpeed = 20;
            var badFloor = new Dictionary<PedestrianSystem.Ped, float>();
            var badWall = new Dictionary<PedestrianSystem.Ped, float>();
            var hits = new RaycastHit[16];
            int walkers = 0, offTotal = 0, wallTotal = 0, overlapTotal = 0, lastFlee = 0, worstOverlapLogged = 0;
            float worstFloor = 0, worstWall = 0;
            int offWindow = 0, wallWindow = 0, overlapWindow = 0;
            bool ok = true;
            for (int k = 1; k <= ticks; k++)
            {
                // Scripted cab: along the lanes at 20 m/s (traffic's own random turns).
                if (k % jump == 0 && k + jump <= ticks) { edge = t.RandomLaneEdge(rnd); s = 0; } // a random drive can circle one area for minutes
                s += cabSpeed * dt;
                while (s >= t.LaneEdgeLength(edge)) { s -= t.LaneEdgeLength(edge); int n = t.NextLaneEdge(edge); edge = n >= 0 ? n : t.RandomLaneEdge(rnd); }
                var cp = t.Eval(edge, s, out var cf);
                rig.cab.Teleport(cp + Vector3.up * 2, Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg);
                rig.PlaceCamera();
                t.Tick(dt, rig.cam);
                float now = k * dt;

                // Car-ped overlaps every tick.
                foreach (var c in t.cars)
                {
                    if (!c.active) continue;
                    foreach (var ped in p.peds)
                    {
                        if (!ped.active) continue;
                        var d = ped.pos - c.pos;
                        if (Mathf.Abs(d.y) < 3 && d.x * d.x + d.z * d.z < 1f)
                        {
                            overlapTotal++; overlapWindow++;
                            if (worstOverlapLogged++ < 5) log.AppendLine($"    overlap at {now:0.0}s: car {t.cars.IndexOf(c)} speed {c.speed:0.0} block {c.block}, ped {p.peds.IndexOf(ped)} state {ped.state} fleeing {ped.fleeing} at {ped.pos}");
                        }
                    }
                }

                if (k % sample == 0)
                {
                    t.SyncTransforms();
                    foreach (var ped in p.peds)
                    {
                        if (!ped.active) { badFloor.Remove(ped); badWall.Remove(ped); continue; }
                        if (ped.combat == OriginalAi.PedCombat.None && ped.state != PedestrianSystem.State.Idle) walkers++; // samples of walking non-fighters
                        // Floor: the highest upward non-traffic hit below the ped's head.
                        int n = Physics.RaycastNonAlloc(ped.pos + Vector3.up * 1.5f, Vector3.down, hits, 50f, rig.cab.mask, QueryTriggerInteraction.Ignore);
                        float best = float.NaN;
                        for (int h = 0; h < n; h++)
                            if (!hits[h].collider.transform.IsChildOf(t.transform) && hits[h].normal.y > 0.7f && (float.IsNaN(best) || hits[h].point.y > best)) best = hits[h].point.y;
                        bool off = float.IsNaN(best) || Mathf.Abs(best - ped.pos.y) > 0.3f;
                        var e = DistrictLayout.UnityToEngine(new NVec3(ped.pos.x, ped.pos.y, ped.pos.z) * QuarantineWorld.EngineUnitsPerMetre);
                        bool wall = p.Probe.WallDistance(e.X, e.Y, e.Z) < SidewalkGraph.Clearance * 0.9f;
                        if (off) { offTotal++; offWindow++; }
                        if (wall) { wallTotal++; wallWindow++; }
                        Track(badFloor, ped, off, now, ref worstFloor);
                        Track(badWall, ped, wall, now, ref worstWall);
                        if (off && offTotal <= 3) log.AppendLine($"    off-floor sample: ped y {ped.pos.y:0.00} floor {best:0.00} at engine ({e.X:0},{e.Y:0}) state {ped.state}");
                        if (wall && wallTotal <= 3) log.AppendLine($"    wall sample: engine ({e.X:0},{e.Y:0},{e.Z:0}) dist {p.Probe.WallDistance(e.X, e.Y, e.Z):0.0} units");
                    }
                }
                if (k % every == 0)
                {
                    log.AppendLine($"  {now,5:0}s  {p.LivePeds,4}  {p.TargetPeds,6}  {offWindow,9}  {wallWindow,7}  {p.FleeEvents - lastFlee,10}  {overlapWindow,10}  {p.Waiting,7}  {p.Hailing,7}  {t.StuckBy[4],14}");
                    lastFlee = p.FleeEvents; offWindow = wallWindow = overlapWindow = 0;
                }
            }
            ok = worstFloor < 1f && worstWall < 1f && overlapTotal == 0 && // Original: peds only spawn on TRIGDAT ped blocks, which a random drive may hardly pass (KCITY), and PCITY has no plain
            // walkers. 400 samples = 100 walker-seconds ≈ 15 jaywalk rolls at 1/128 per 1/20 s frame, so then one must happen.
            (original ? walkers < 400 || p.Jaywalks > 0 : p.FleeEvents > 0 && p.LivePeds > 0);
            log.AppendLine($"  {stem}: off-floor samples {offTotal} (longest {worstFloor:0.00} s), in-wall samples {wallTotal} (longest {worstWall:0.00} s), " +
                           $"car-ped overlaps {overlapTotal}, flee events {p.FleeEvents}, jaywalks {p.Jaywalks} (no crossing {p.JaywalkFails[0]}, car {p.JaywalkFails[1]}), walkers {walkers}, original spawn fails (road/trig/no node/other) {string.Join("/", p.OriginalSpawnFails)}, marker cars {t.LiveMarkerCars}, road cells (all, ped blocks) {p.PedRoadCells()}, original spawns {p.OriginalSpawned}, thugs dropped {p.ThugsDropped}, run down {p.Killed} (shoved {p.Shoved}), car stuck respawns {t.StuckRespawns} (ped-caused {t.StuckBy[4]}), {sw.Elapsed.TotalSeconds:0} s wall → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        /// <summary>Longest continuous bad run per ped (the sample marks it bad; a good sample clears it).</summary>
        static void Track(Dictionary<PedestrianSystem.Ped, float> since, PedestrianSystem.Ped p, bool bad, float now, ref float worst)
        {
            if (!bad) { since.Remove(p); return; }
            if (!since.TryGetValue(p, out float t0)) since[p] = t0 = now;
            worst = Mathf.Max(worst, now - t0);
        }

        // ---------- Angles ----------
        /// <summary>-executeMethod Quarantine.Editor.PedTest.PedAngleBatch -dataPath dir -outDir dir (graphics).
        /// Columns: camera k·22.5° clockwise (from above) from the ped's facing (red bar). Rows: walker A phase 0, 1; walker B phase 0, 1.</summary>
        public static void PedAngleBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                var tuning = TileClassifierWindow.EnsureAssets();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var mat = new Material(tuning.vehicleShader);
                var red = new Material(Shader.Find("Universal Render Pipeline/Unlit")); red.SetColor("_BaseColor", Color.red);
                var grey = new Material(Shader.Find("Universal Render Pipeline/Unlit")); grey.SetColor("_BaseColor", new Color(0.35f, 0.35f, 0.4f));
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.GetComponent<Renderer>().sharedMaterial = grey;
                var nose = GameObject.CreatePrimitive(PrimitiveType.Cube); nose.transform.position = new Vector3(0, 0.02f, 0.9f); nose.transform.localScale = new Vector3(0.06f, 0.04f, 1f);
                nose.GetComponent<Renderer>().sharedMaterial = red;
                var cam = DistrictImporter.CreateCamera("Angle Camera", 50);
                cam.fieldOfView = 30;
                var bank = PedSprites.Build(g, "H", g.GetPalette(), QuarantineWorld.Metres(tuning.unitsPerPixel) * tuning.pedScale);
                var go = new GameObject("Ped", typeof(MeshFilter), typeof(MeshRenderer));
                var bb = go.AddComponent<DirectionalBillboard>();
                bb.Init(bank, 0, mat);
                const int tw = 160, th = 200;
                var grid = new Texture2D(tw * 16, th * 4, TextureFormat.RGB24, false);
                var rt = new RenderTexture(tw, th, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                var tile = new Texture2D(tw, th, TextureFormat.RGB24, false);
                for (int row = 0; row < 4; row++)
                {
                    bb.frameOffset = PedSprites.WalkBase(row / 2) + (row % 2) * 8;
                    var sb = new StringBuilder($"row {row}: ");
                    for (int k = 0; k < 16; k++)
                    {
                        float a = k * 22.5f * Mathf.Deg2Rad;
                        var p = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 6f + Vector3.up * 1.6f;
                        cam.transform.position = p;
                        cam.transform.LookAt(new Vector3(0, 0.9f, 0));
                        bb.Face(p);
                        sb.Append($"{k}:f{bb.Frame} ");
                        cam.targetTexture = rt; cam.Render();
                        RenderTexture.active = rt; tile.ReadPixels(new Rect(0, 0, tw, th), 0, 0); tile.Apply();
                        RenderTexture.active = null; cam.targetTexture = null;
                        grid.SetPixels(k * tw, (3 - row) * th, tw, th, tile.GetPixels());
                    }
                    log.AppendLine(sb.ToString());
                }
                grid.Apply();
                string path = Path.Combine(outDir, "ped_angles.png");
                File.WriteAllBytes(path, grid.EncodeToPNG());
                log.AppendLine($"bank {bank.Name}: {bank.Frames} frames x {bank.Colours} colours, layer {bank.Size.x:0.00}x{bank.Size.y:0.00} m; wrote {path}");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            TrafficTest.Finish(log, pass);
        }

        // ---------- KCITY render ----------
        /// <summary>-executeMethod Quarantine.Editor.PedTest.PedRenderBatch -dataPath dir -outDir dir (graphics).</summary>
        public static void PedRenderBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                var t = TrafficTest.Open("KCITY", g, out var rig);
                rig.Settings.hud = HudMode.Clean;
                rig.Settings.pedDensity = 0.15f; // busier than default for the picture
                float dt = 1f / t.tuning.tickRate;
                for (int k = 0; k < 60 * 35; k++) t.Tick(dt, rig.cam);
                t.SyncTransforms();
                var p = t.peds;
                log.AppendLine($"{p.Status}; live {p.LivePeds}/{p.TargetPeds}, ped height {p.StandingHeight(g):0.00} m; cars {t.LiveCars}");
                rig.SetMode(PlayerRig.Mode.Fly, false);
                // Shot 1: eye height, 10 m behind the ped nearest the spawn, looking along its walkway.
                var near = Nearest(p, rig.cab.position, null);
                rig.cam.transform.position = near.pos - near.fwd * 10 + Vector3.up * 1.7f;
                rig.cam.transform.rotation = Quaternion.LookRotation(near.pos + near.fwd * 15 + Vector3.up * 0.8f - rig.cam.transform.position);
                TrafficTest.Shot(t, rig, Path.Combine(outDir, "peds_kcity_street.png"), log, placeCamera: false);
                log.AppendLine($"shot 1: ped #{p.peds.IndexOf(near)} state {near.state} at {near.pos}, {CountVisible(p, rig.cam)} peds in frustum");
                // Shot 2: 4 m up, 18 m back from a junction ped (on or waiting at a crosswalk if any), looking at it.
                var j = Nearest(p, rig.cab.position, q => q.state == PedestrianSystem.State.Wait) ?? near;
                var back = Vector3.Cross(Vector3.up, j.fwd);
                rig.cam.transform.position = j.pos + back * 18 + Vector3.up * 4f;
                rig.cam.transform.rotation = Quaternion.LookRotation(j.pos + Vector3.up * 0.9f - rig.cam.transform.position);
                TrafficTest.Shot(t, rig, Path.Combine(outDir, "peds_kcity_junction.png"), log, placeCamera: false);
                log.AppendLine($"shot 2: ped #{p.peds.IndexOf(j)} state {j.state} at {j.pos}, {CountVisible(p, rig.cam)} peds in frustum");
                rig.Settings.pedestrians = false;
                t.Tick(dt, rig.cam);
                log.AppendLine($"peds toggled off: live {p.LivePeds}");
                pass &= p.LivePeds == 0;
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            TrafficTest.Finish(log, pass);
        }

        static PedestrianSystem.Ped Nearest(PedestrianSystem p, Vector3 at, Func<PedestrianSystem.Ped, bool> filter)
        {
            PedestrianSystem.Ped best = null;
            foreach (var q in p.peds)
                if (q.active && (filter == null || filter(q)) && (best == null || (q.pos - at).sqrMagnitude < (best.pos - at).sqrMagnitude)) best = q;
            return best;
        }

        static int CountVisible(PedestrianSystem p, Camera cam)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int n = 0;
            foreach (var q in p.peds) if (q.active && GeometryUtility.TestPlanesAABB(planes, new Bounds(q.pos + Vector3.up, Vector3.one))) n++;
            return n;
        }
    }
}
