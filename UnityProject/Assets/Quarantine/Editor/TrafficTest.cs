using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>Batch checks for step 08 traffic. All take -dataPath; the render ones need graphics and -outDir.</summary>
    public static class TrafficTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };

        internal static void Finish(StringBuilder log, bool pass)
        {
            string outPath = BatchArgs.Get("-out");
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, log.ToString());
            if (pass) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.Exit(pass ? 0 : 1);
        }

        internal static GameData Data() => new GameData(BatchArgs.Get("-dataPath") ?? QuarantinePaths.DataPath);

        /// <summary>Opens a district with default settings, the cab parked at the spawn, and traffic initialised.</summary>
        internal static TrafficSystem Open(string stem, GameData g, out PlayerRig rig)
        {
            EditorSceneManager.OpenScene(DistrictImporter.ScenePath(stem), OpenSceneMode.Single);
            rig = Object.FindAnyObjectByType<PlayerRig>() ?? throw new InvalidOperationException($"no Player in {stem}; re-import");
            var spawn = GameObject.Find(DistrictImporter.SpawnName)?.transform ?? throw new InvalidOperationException($"no Spawn in {stem}");
            // Calm AI: the batches were tuned before the first-launch default became Original (hostile cars, mines).
            rig.UseSettings(new GameSettings { prefix = "QuarantineTest.", carAi = AiProfile.Calm, pedAi = AiProfile.Calm });
            Physics.SyncTransforms();
            rig.cab.EnsureProbe();
            rig.cab.Teleport(spawn.position, spawn.eulerAngles.y);
            var t = rig.GetComponent<TrafficSystem>();
            if (t == null) { t = rig.gameObject.AddComponent<TrafficSystem>(); t.rig = rig; }
            t.tuning ??= TileClassifierWindow.EnsureAssets();
            t.rig = rig;
            rig.PlaceCamera();
            t.Init(g);
            return t;
        }

        // ---------- Soak ----------
        /// <summary>-executeMethod Quarantine.Editor.TrafficTest.TrafficSoakBatch -dataPath dir [-minutes 10] [-out log]. Exit 0 = pass.</summary>
        public static void TrafficSoakBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            float minutes = float.TryParse(BatchArgs.Get("-minutes"), out var m) ? m : 10;
            try
            {
                var g = Data();
                var only = BatchArgs.Get("-districts")?.Split(','); // e.g. -districts CITY
                foreach (var stem in Districts) if (only == null || Array.IndexOf(only, stem) >= 0) pass &= Soak(stem, g, minutes, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "TRAFFIC SOAK PASS" : "TRAFFIC SOAK FAIL");
            Finish(log, pass);
        }

        static bool Soak(string stem, GameData g, float minutes, StringBuilder log)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var t = Open(stem, g, out var rig);
            double tInit = sw.Elapsed.TotalSeconds;
            log.AppendLine($"{stem}: {t.Status}; init {tInit:0.0} s, target {t.TargetCars}, live {t.LiveCars}");
            log.AppendLine("   time  live  offroad  floor>1m  overlaps(<2m)  longest-overlap  stuck(+30s)  avg m/s");
            float dt = 1f / t.tuning.tickRate;
            int ticks = Mathf.RoundToInt(minutes * 60 / dt), every = Mathf.RoundToInt(30 / dt);
            var overlapSince = new Dictionary<long, float>();
            var seen = new HashSet<long>();
            float worstOverlap = 0;
            int offRoadTotal = 0, floorTotal = 0, lastStuck = 0, stuckFails = 0, minuteStart = 0;
            float liveSum = 0; int liveSamples = 0;
            var floorHits = new RaycastHit[16];
            var probe = BatchArgs.Get("-probeCell")?.Split(',').Select(int.Parse).ToArray(); float probeFrom = float.TryParse(BatchArgs.Get("-probeFrom"), out var pf) ? pf : 100;
            bool ok = true; int eventCount = 0; var events = new List<string>();
            for (int k = 1; k <= ticks; k++)
            {
                t.Tick(dt, rig.cam);
                float now = k * dt;
                if (probe != null && k % Mathf.RoundToInt(2.5f / dt) == 0 && now >= probeFrom && now <= probeFrom + 30) { log.AppendLine($"    probe {now:0.0}s"); log.Append(t.DebugJunction(probe[0], probe[1])); }
                if (t.StuckRespawns > eventCount) { eventCount = t.StuckRespawns; events.Add($"{now:0}s ({t.LastStuckCell % t.MapWidth},{t.LastStuckCell / t.MapWidth})"); }
                // Overlap pairs every tick (n² over ≤150 cars).
                seen.Clear();
                var cars = t.cars;
                for (int i = 0; i < cars.Count; i++)
                {
                    if (!cars[i].active) continue;
                    for (int j = i + 1; j < cars.Count; j++)
                    {
                        if (!cars[j].active || (cars[i].pos - cars[j].pos).sqrMagnitude >= 4f) continue;
                        long key = i * 100000L + j;
                        seen.Add(key);
                        if (!overlapSince.ContainsKey(key)) overlapSince[key] = now;
                        worstOverlap = Mathf.Max(worstOverlap, now - overlapSince[key]);
                    }
                }
                if (overlapSince.Count != seen.Count) { var drop = new List<long>(); foreach (var kv in overlapSince) if (!seen.Contains(kv.Key)) drop.Add(kv.Key); foreach (var d in drop) overlapSince.Remove(d); }
                liveSum += t.LiveCars; liveSamples++;

                if (k % every == 0)
                {
                    t.SyncTransforms();
                    int offRoad = 0, floorBad = 0;
                    foreach (var c in cars)
                    {
                        if (!c.active) continue;
                        if (!t.IsRoadCell(c.pos, out _, out _)) offRoad++;
                        int n = Physics.RaycastNonAlloc(c.pos + Vector3.up * 1.5f, Vector3.down, floorHits, 50f, rig.cab.mask, QueryTriggerInteraction.Ignore);
                        float best = float.NaN;
                        for (int h = 0; h < n; h++)
                            if (!floorHits[h].collider.transform.IsChildOf(t.transform) && floorHits[h].normal.y > 0.7f && (float.IsNaN(best) || floorHits[h].point.y > best)) best = floorHits[h].point.y;
                        if (float.IsNaN(best) || Mathf.Abs(best - c.pos.y) > 1f)
                        {
                            if (floorBad++ < 3 && k == every) { t.IsRoadCell(c.pos, out int fx, out int fy); log.AppendLine($"    floor sample: car y {c.pos.y:0.00} floor {best:0.00} cell ({fx},{fy}) edge {c.edge} hits {n}"); }
                        }
                    }
                    offRoadTotal += offRoad; floorTotal += floorBad;
                    int stuck = t.StuckRespawns - lastStuck; lastStuck = t.StuckRespawns;
                    log.AppendLine($"  {now,5:0}s  {t.LiveCars,4}  {offRoad,7}  {floorBad,8}  {seen.Count,13}  {worstOverlap,14:0.00}s  {stuck,11}  {t.AverageSpeed,7:0.0}");
                    if (k % (every * 2) == 0)
                    {
                        float avgLive = liveSum / Mathf.Max(1, liveSamples);
                        int perMinute = t.StuckRespawns - minuteStart; minuteStart = t.StuckRespawns;
                        if (perMinute > 0.05f * avgLive) stuckFails++;
                        liveSum = 0; liveSamples = 0;
                    }
                }
            }
            ok = offRoadTotal == 0 && worstOverlap <= 2f && stuckFails == 0 && t.LiveCars > 0;
            log.AppendLine("    stuck events: " + string.Join(", ", events));
            foreach (var kv in t.StuckAt.OrderByDescending(kv => kv.Value).Take(8))
                log.AppendLine($"    stuck at cell ({kv.Key.cell % t.MapWidth},{kv.Key.cell / t.MapWidth}) cause {kv.Key.cause}: {kv.Value}");
            log.AppendLine($"  {stem}: off-road {offRoadTotal}, floor mismatches {floorTotal} (info), longest overlap {worstOverlap:0.00} s, stuck respawns {t.StuckRespawns} " +
                           $"(by cause none/junction/car/player {string.Join("/", t.StuckBy)}; minutes over 5%: {stuckFails}), {sw.Elapsed.TotalSeconds:0} s wall → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        // ---------- Billboard angles ----------
        /// <summary>-executeMethod Quarantine.Editor.TrafficTest.BillboardAngleBatch -dataPath dir -outDir dir (graphics).
        /// A parked car (red bar = its nose direction, +Z) seen from 16 cameras; tile k (row-major) has the camera k·22.5°
        /// clockwise (from above) from the nose.</summary>
        public static void BillboardAngleBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = Data();
                var tuning = TileClassifierWindow.EnsureAssets();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var mat = new Material(tuning.vehicleShader);
                var red = new Material(Shader.Find("Universal Render Pipeline/Unlit")); red.SetColor("_BaseColor", Color.red);
                var grey = new Material(Shader.Find("Universal Render Pipeline/Unlit")); grey.SetColor("_BaseColor", new Color(0.35f, 0.35f, 0.4f));
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 3; floor.GetComponent<Renderer>().sharedMaterial = grey;
                var nose = GameObject.CreatePrimitive(PrimitiveType.Cube); nose.transform.position = new Vector3(0, 0.05f, 3.2f); nose.transform.localScale = new Vector3(0.2f, 0.1f, 1.2f);
                nose.GetComponent<Renderer>().sharedMaterial = red;
                var cam = DistrictImporter.CreateCamera("Angle Camera", 200);
                cam.fieldOfView = 40;
                foreach (var name in new[] { "CAB1SPR", "4X4SPR1" })
                {
                    var def = Array.Find(VehicleSprites.Types, d => d.Name == name);
                    var bank = VehicleSprites.Build(g, def, g.GetPalette(), QuarantineWorld.Metres(tuning.unitsPerPixel));
                    var car = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                    var bb = car.AddComponent<DirectionalBillboard>();
                    bb.Init(bank, def.Cab ? 0 : 2, mat);
                    const int tw = 320, th = 240;
                    var grid = new Texture2D(tw * 4, th * 4, TextureFormat.RGB24, false);
                    var rt = new RenderTexture(tw, th, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                    var tile = new Texture2D(tw, th, TextureFormat.RGB24, false);
                    var sb = new StringBuilder($"{name} size {bank.Size.x:0.00}x{bank.Size.y:0.00} m: ");
                    for (int k = 0; k < 16; k++)
                    {
                        float a = k * 22.5f * Mathf.Deg2Rad;
                        var p = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 9f + Vector3.up * 2.5f;
                        cam.transform.position = p;
                        cam.transform.LookAt(new Vector3(0, 0.8f, 0));
                        bb.Face(p);
                        sb.Append($"{k}:f{bb.Frame}{(bb.Flipped ? "m" : "")} ");
                        cam.targetTexture = rt; cam.Render();
                        RenderTexture.active = rt; tile.ReadPixels(new Rect(0, 0, tw, th), 0, 0); tile.Apply();
                        RenderTexture.active = null; cam.targetTexture = null;
                        grid.SetPixels(k % 4 * tw, (3 - k / 4) * th, tw, th, tile.GetPixels());
                    }
                    grid.Apply();
                    string path = Path.Combine(outDir, $"billboard_angles_{name}.png");
                    File.WriteAllBytes(path, grid.EncodeToPNG());
                    log.AppendLine(sb.ToString()).AppendLine("  wrote " + path);
                    Object.DestroyImmediate(car);
                }
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            Finish(log, pass);
        }

        // ---------- KCITY render ----------
        /// <summary>-executeMethod Quarantine.Editor.TrafficTest.TrafficRenderBatch -dataPath dir -outDir dir (graphics).</summary>
        public static void TrafficRenderBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var t = Open("KCITY", Data(), out var rig);
                rig.Settings.hud = HudMode.Clean;
                float dt = 1f / t.tuning.tickRate;
                for (int k = 0; k < 90 * 35; k++) t.Tick(dt, rig.cam);
                t.SyncTransforms();
                rig.cab.ApplyTransform(1);
                rig.PlaceCamera();
                log.AppendLine($"{t.Status}; live {t.LiveCars}, avg {t.AverageSpeed:0.0} m/s, stuck {t.StuckRespawns}");
                Shot(t, rig, Path.Combine(outDir, "traffic_kcity_spawn.png"), log);
                // Oblique: 30 m up and 40 m behind the spawn, looking down the street.
                rig.SetMode(PlayerRig.Mode.Fly, false);
                var fwd = rig.cab.Forward;
                rig.cam.transform.position = rig.cab.position - fwd * 40 + Vector3.up * 30;
                rig.cam.transform.rotation = Quaternion.LookRotation(rig.cab.position + fwd * 60 - rig.cam.transform.position);
                Shot(t, rig, Path.Combine(outDir, "traffic_kcity_oblique.png"), log, placeCamera: false);
                // Close-up: 25 m behind and 6 m up from the car nearest the spawn, looking along its lane (size / lane side check).
                TrafficSystem.Car near = null;
                foreach (var c in t.cars) if (c.active && (near == null || (c.pos - rig.cab.position).sqrMagnitude < (near.pos - rig.cab.position).sqrMagnitude)) near = c;
                rig.cam.transform.position = near.pos - near.fwd * 25 + Vector3.up * 6;
                rig.cam.transform.rotation = Quaternion.LookRotation(near.pos + near.fwd * 10 - rig.cam.transform.position);
                Shot(t, rig, Path.Combine(outDir, "traffic_kcity_closeup.png"), log, placeCamera: false);
                log.AppendLine($"close-up car #{t.cars.IndexOf(near)} '{near.billboard.Bank.Name}' at {near.pos}, heading {near.fwd}");
                t.SetLanesVisible(true);
                rig.cam.transform.position = rig.cab.position - fwd * 40 + Vector3.up * 30;
                rig.cam.transform.rotation = Quaternion.LookRotation(rig.cab.position + fwd * 60 - rig.cam.transform.position);
                Shot(t, rig, Path.Combine(outDir, "traffic_kcity_lanes.png"), log, placeCamera: false);
                rig.Settings.traffic = false;
                t.Tick(dt, rig.cam);
                log.AppendLine($"traffic toggled off: live {t.LiveCars}");
                pass &= t.LiveCars == 0;
                rig.Settings.traffic = true;
                for (int k = 0; k < 35; k++) t.Tick(dt, rig.cam);
                log.AppendLine($"traffic back on after 1 s: live {t.LiveCars}/{t.TargetCars} (spawns out of view, {t.tuning.spawnsPerTick}/tick)");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            Finish(log, pass);
        }

        internal static void Shot(TrafficSystem t, PlayerRig rig, string path, StringBuilder log, bool placeCamera = true)
        {
            const int w = 1920, h = 1080;
            var cam = rig.cam;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            if (placeCamera) rig.PlaceCamera();
            else { rig.cockpit.SetVisible(false); cam.ResetProjectionMatrix(); cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(64, 4f / 3f); }
            t.FaceAll(cam.transform.position);
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int visible = 0; float nearest = float.MaxValue;
            foreach (var c in t.cars)
                if (c.active && GeometryUtility.TestPlanesAABB(planes, new Bounds(c.pos + Vector3.up, Vector3.one * 2))) { visible++; nearest = Mathf.Min(nearest, Vector3.Distance(c.pos, cam.transform.position)); }
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null; rt.Release();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            log.AppendLine($"rendered {path}: camera {cam.transform.position}, {visible} cars in the frustum, nearest {nearest:0} m");
        }
    }
}
