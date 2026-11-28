using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>Step 16 batch checks (edit mode, use -quit is not needed: they exit themselves). Both take -dataPath and -outDir.</summary>
    public static class MapTest
    {
        /// <summary>-executeMethod Quarantine.Editor.MapTest.MapBatch: the map screen with the cab at every district's Spawn
        /// (map_STEM.png, plus KCITY at 2× and 4×). Fails if the spawn cell isn't road, the map pixel under the fitted cab
        /// position isn't road-black, or the panel doesn't name the district.</summary>
        public static void MapBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                var md = MapDisplay.ReadFromExe(File.ReadAllBytes(g.PathOf("SKIPIT.EXE")));
                var city = CityMap.Load(g);
                foreach (var d in Textures.Districts)
                {
                    EditorSceneManager.OpenScene(DistrictImporter.ScenePath(d.Stem), OpenSceneMode.Single);
                    var rig = Object.FindAnyObjectByType<PlayerRig>() ?? throw new InvalidOperationException($"no Player in {d.Stem}");
                    var spawn = GameObject.Find(DistrictImporter.SpawnName)?.transform ?? throw new InvalidOperationException($"no Spawn in {d.Stem}");
                    rig.UseSettings(new GameSettings { prefix = "QuarantineTest." });
                    rig.cab.Teleport(spawn.position, spawn.eulerAngles.y);
                    var ms = rig.GetComponent<MapScreen>() ?? rig.gameObject.AddComponent<MapScreen>();
                    ms.rig = rig;
                    if (!ms.Load(g, d.Index)) throw new InvalidOperationException("map did not load");
                    var e = DistrictLayout.UnityToEngine(new System.Numerics.Vector3(spawn.position.x, spawn.position.y, spawn.position.z) * QuarantineWorld.EngineUnitsPerMetre);
                    int sx = Mathf.FloorToInt(e.X / 512), sy = Mathf.FloorToInt(e.Y / 512);
                    var near = ms.NearestRoad(sx, sy);
                    // 1) the Spawn as built; 2) the cab moved to the COLLDAT road cell nearest the Spawn: that one must be on road-black.
                    bool Check(string label, int cx, int cy, bool mustBeRoad)
                    {
                        var u = QuarantineWorld.Position(new System.Numerics.Vector3(cx * 512 + 256, cy * 512 + 256, (float)e.Z));
                        rig.cab.Teleport(new Vector3(u.x, spawn.position.y, u.z), spawn.eulerAngles.y);
                        ms.Render();
                        File.WriteAllBytes(Path.Combine(outDir, $"map_{d.Stem}{label}.png"), ms.Frame.EncodeToPNG());
                        var r = ms.NearestRoad(cx, cy);
                        bool onRoad = r.HasValue && r.Value == (cx, cy);
                        bool ok = ms.Lines.Length > 1 && ms.Lines[1] == d.Name;
                        string s = $"{d.Stem}{label}: cell ({cx},{cy}) heading {180 - rig.cab.yaw:0}, panel [{string.Join(" | ", ms.Lines)}], COLLDAT road {onRoad}";
                        if (d.Index < MapDisplay.RoadFit.Length)
                        {
                            // the cell's 2x2 map pixels (its top-left is offset + RoadFit + 2*cell): road-black if any is index 0
                            int bx = md.Offsets[d.Index].X + MapDisplay.RoadFit[d.Index].X + 2 * cx, by = md.Offsets[d.Index].Y + MapDisplay.RoadFit[d.Index].Y + 2 * cy, black = 0;
                            for (int k = 0; k < 4; k++) if (city.Pixels[(by + k / 2) * CityMap.Width + bx + k % 2] == 0) black++;
                            s += $", map pixels ({bx},{by}) road-black {black}/4";
                            if (mustBeRoad) ok &= onRoad && black > 0;
                        }
                        log.AppendLine((ok ? "ok   " : "FAIL ") + s);
                        return ok;
                    }
                    pass &= Check("", sx, sy, false);
                    if (near.HasValue) pass &= Check("_road", near.Value.x, near.Value.y, true);
                    else log.AppendLine($"{d.Stem}: no COLLDAT road within 6 cells of the Spawn");
                    rig.cab.Teleport(spawn.position, spawn.eulerAngles.y);
                    if (d.Stem == "KCITY")
                    {
                        ms.zoom = 4;
                        ms.Render();
                        File.WriteAllBytes(Path.Combine(outDir, "map_KCITY_zoom4.png"), ms.Frame.EncodeToPNG());
                    }
                    Object.DestroyImmediate(ms);
                }
            }
            catch (Exception ex) { log.AppendLine("EXCEPTION " + ex); pass = false; }
            log.AppendLine(pass ? "MAP TEST PASS" : "MAP TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        /// <summary>-executeMethod Quarantine.Editor.MapTest.RadarBatch: KCITY with traffic and peds running; at several ranges the
        /// radar dot count must equal an independent count of live cars + peds within range, and the drawn dash must differ from
        /// the plain dash exactly at radar-screen pixels. Saves dash_radar_RANGE.png (320×200).</summary>
        public static void RadarBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                var t = TrafficTest.Open("KCITY", g, out var rig);
                if (!rig.cockpit.Load(g)) throw new InvalidOperationException("cockpit did not load");
                float dt = 1f / t.tuning.tickRate;
                for (int k = 0; k < 30 * 35; k++) t.Tick(dt, rig.cam);
                rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false);
                var plain = rig.cockpit.Texture.GetPixels32();
                var dots = new List<Radar.Dot>();
                foreach (float range in new[] { 50f, 150f, 500f })
                {
                    rig.Settings.radarRange = range;
                    Radar.Collect(rig, dots);
                    var c = new Vector2(rig.cab.position.x, rig.cab.position.z);
                    bool In(Vector3 p) => (new Vector2(p.x, p.z) - c).sqrMagnitude <= range * range;
                    int cars = t.cars.Count(x => x.active && In(x.pos)), peds = t.peds.peds.Count(x => x.active && In(x.pos) && (x.state == PedestrianSystem.State.Hail || x.fareMarker)); // fares only
                    rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false, dots);
                    var px = rig.cockpit.Texture.GetPixels32();
                    int changed = 0, outside = 0;
                    for (int i = 0; i < px.Length; i++)
                        if (!px[i].Equals(plain[i]))
                        {
                            changed++;
                            int x = i % 320, y = 199 - i / 320;
                            if (x < 181 || x > 215 || y < 6 || y > 30) outside++;
                        }
                    File.WriteAllBytes(Path.Combine(outDir, $"dash_radar_{range:0}.png"), rig.cockpit.Texture.EncodeToPNG());
                    bool ok = dots.Count == cars + peds && dots.Count(d => d.ped) == peds && outside == 0 && (dots.Count == 0) == (changed == 0);
                    log.AppendLine($"{(ok ? "ok  " : "FAIL")} range {range} m: dots {dots.Count} (cars {dots.Count(d => !d.ped)}, peds {dots.Count(d => d.ped)}); " +
                                   $"independent count cars {cars} + peds {peds}; live total cars {t.LiveCars}, peds {t.peds.LivePeds}; changed px {changed}, outside radar {outside}");
                    pass &= ok;
                }
                pass &= dots.Count > 0; // at 500 m there must be something to see
                rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false, new List<Radar.Dot>());
                bool same = rig.cockpit.Texture.GetPixels32().SequenceEqual(plain);
                log.AppendLine($"empty radar leaves the dash identical: {same}");
                pass &= same;
            }
            catch (Exception ex) { log.AppendLine("EXCEPTION " + ex); pass = false; }
            log.AppendLine(pass ? "RADAR TEST PASS" : "RADAR TEST FAIL");
            TrafficTest.Finish(log, pass);
        }
    }
}
