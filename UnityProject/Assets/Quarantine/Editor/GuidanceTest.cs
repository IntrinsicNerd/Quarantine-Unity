using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace Quarantine.Editor
{
    /// <summary>Step 23 route guidance batch (edit mode, with graphics, exits by itself).
    /// -executeMethod Quarantine.Editor.GuidanceTest.RunBatch -dataPath dir -outDir dir.
    /// Per district, 10 random reachable targets from random lane spots: the route is a chain of lane-graph edges on road cells
    /// ending at the target; walking the cab along it, the ribbon is never under the floor (or over 0.5 m above it) nor through a
    /// wall, and the arrow points along the route's next 12 m. Leaving the route re-plans. KCITY also renders Arrow / Lines / Both
    /// in both HUDs and both Visual Modes, and the map with the route.</summary>
    public static class GuidanceTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY", "SCITY" };

        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                foreach (var stem in BatchArgs.Get("-districts")?.Split(',') ?? Districts) pass &= District(stem, g, log);
                if (BatchArgs.Get("-districts") == null) pass &= Renders(g, outDir, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "GUIDANCE TEST PASS" : "GUIDANCE TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static Guidance Attach(PlayerRig rig)
        {
            var gd = rig.GetComponent<Guidance>() ?? rig.gameObject.AddComponent<Guidance>();
            gd.Bind(rig);
            return gd;
        }

        static readonly RaycastHit[] hits = new RaycastHit[32];

        /// <summary>Highest upward-facing non-traffic floor below p + 1.5 m (NaN = none).</summary>
        static float Floor(Vector3 p, PlayerRig rig, Transform traffic)
        {
            // A point exactly on a floor polygon's edge (cell boundaries) is ambiguous for a ray: also try 2 cm off each way, keep the highest.
            float best = FloorAt(p, rig, traffic);
            foreach (var o in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                float f = FloorAt(p + o * 0.02f, rig, traffic);
                if (!float.IsNaN(f) && (float.IsNaN(best) || f > best)) best = f;
            }
            return best;
        }

        static float FloorAt(Vector3 p, PlayerRig rig, Transform traffic)
        {
            // Step down past each hit: a ray reports one hit per collider, so a chunk's ceiling would hide its floor.
            var o = p + Vector3.up * 1.5f; float left = 50f;
            for (int k = 0; k < 16 && left > 0; k++)
            {
                if (!Physics.Raycast(o, Vector3.down, out var hit, left, rig.cab.mask, QueryTriggerInteraction.Ignore)) break;
                if (hit.normal.y > 0.7f && hit.collider is MeshCollider && !hit.collider.transform.IsChildOf(traffic)) return hit.point.y; // district floors only
                // A zero-thickness deck: its underside can be reported where its top face lies at the same height. Look again from just above.
                if (hit.normal.y < -0.7f && hit.collider is MeshCollider && Physics.Raycast(hit.point + Vector3.up * 0.05f, Vector3.down, out var top, 0.1f, rig.cab.mask, QueryTriggerInteraction.Ignore) && top.normal.y > 0.7f) return top.point.y;
                o.y -= hit.distance + 0.01f; left -= hit.distance + 0.01f;
            }
            return float.NaN;
        }

        static string Walk(Vector3 o, PlayerRig rig)
        {
            var sb = new StringBuilder(); float left = 15;
            for (int k = 0; k < 10 && left > 0; k++)
            {
                if (!Physics.Raycast(o, Vector3.down, out var h, left, rig.cab.mask, QueryTriggerInteraction.Ignore)) break;
                sb.Append($"{h.collider.name}({h.collider.GetType().Name}):{h.point.y:0.00}/n{h.normal.y:0.0} ");
                o.y -= h.distance + 0.01f; left -= h.distance + 0.01f;
            }
            return sb.ToString();
        }

        static string lastWall;
        /// <summary>0 = clear, 1 = a district wall (chunk mesh collider), 2 = only a placement box (Contact_*: poles, signs; the lane graph ignores them).</summary>
        static int WallBetween(Vector3 a, Vector3 b, PlayerRig rig, Transform traffic, float lift = 0.3f)
        {
            var up = Vector3.up * lift; var d = b + up - (a + up);
            int n = Physics.RaycastNonAlloc(a + up, d.normalized, hits, d.magnitude, rig.cab.mask, QueryTriggerInteraction.Ignore);
            int r = 0;
            for (int h = 0; h < n; h++)
                if (!hits[h].collider.transform.IsChildOf(traffic) && Mathf.Abs(hits[h].normal.y) < 0.7f)
                {
                    lastWall = $"{hits[h].collider.name} n {hits[h].normal} at {hits[h].point}";
                    if (hits[h].collider is MeshCollider) return 1;
                    r = 2;
                }
            return r;
        }

        /// <summary>Whether the route edge nearest p is one <see cref="TrafficSystem.Blocked"/> flags (the router only takes those when there is no other way).</summary>
        static bool OnBlockedEdge(TrafficSystem t, Guidance gd, Vector3 p)
        {
            int best = -1; float bd = float.MaxValue;
            foreach (int e in gd.Edges)
                for (int k = 0; k <= 8; k++) { var q = t.Eval(e, t.LaneEdgeLength(e) * k / 8, out _) - p; q.y = 0; if (q.sqrMagnitude < bd) { bd = q.sqrMagnitude; best = e; } }
            return best >= 0 && t.Blocked(best);
        }

        static (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x * 10), Mathf.RoundToInt(p.y * 10), Mathf.RoundToInt(p.z * 10));

        static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;

        static bool District(string stem, Quarantine.Formats.GameData g, StringBuilder log)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            if (t.EligibleEdgeCount == 0) { log.AppendLine($"skip {stem}: no lanes ({t.Status})"); return true; }
            var gd = Attach(rig);
            rig.Settings.guidance = GuidanceStyle.Both;
            var r = new Random(stem.GetHashCode());
            int noFloor = 0, props = 0, blockedEdges = 0, unavoidable = 0, replanSkipped = 0, steps = 0; var seen = new HashSet<(int, int, int)>();
            int walkReplans = 0, progressBack = 0, sideReplans = 0, sideArrowBad = 0, sideOtherLevel = 0;
            int routes = 0, fails = 0, notChained = 0, offRoad = 0, endMiss = 0, under = 0, high = 0, walls = 0, arrowBad = 0, arrowTurned = 0, samples = 0, replanOk = 0, ribbonPts = 0;
            float worstArrow = 0, worstUnder = 0, worstHigh = 0, total = 0;
            double planMs = 0;
            var centre = new List<Vector3>();
            var sw = new Stopwatch();
            for (int k = 0; k < 10; k++)
            {
                int e0 = t.RandomLaneEdge(r);
                var p0 = t.Eval(e0, t.LaneEdgeLength(e0) / 2, out var tan0);
                rig.cab.Teleport(p0, Yaw(tan0));
                if (!t.PickDestination(rig.cab.position, 2, 1000, r, out var dest, out _)) { fails++; log.AppendLine($"  {stem} #{k}: no destination"); continue; }
                gd.Set(dest);
                sw.Restart(); gd.Plan(); sw.Stop(); planMs += sw.Elapsed.TotalMilliseconds;
                if (!gd.Valid) { fails++; log.AppendLine($"  {stem} #{k}: no route to {dest}"); continue; }
                routes++; total += gd.Length;
                foreach (int e in gd.Edges) if (t.Blocked(e)) blockedEdges++;
                for (int i = 0; i + 1 < gd.Edges.Count; i++) if (t.EdgeTo(gd.Edges[i]) != t.EdgeFrom(gd.Edges[i + 1])) notChained++;
                foreach (var p in gd.Points) if (!t.IsRoadCell(p, out _, out _)) offRoad++;
                var last = gd.Points[gd.Points.Count - 1] - dest; last.y = 0;
                if (last.magnitude > 2f) endMiss++;

                // Walk the cab along the route every 25 m, facing along it.
                int plansBefore = gd.Plans; float lastProgress = -1;
                for (float d = 0; d < gd.Length - 2; d += 25)
                {
                    var at = gd.PointAt(d); var dir = gd.PointAt(d + 2) - at;
                    rig.cab.Teleport(at + Vector3.up * 0.5f, Yaw(dir));
                    rig.PlaceCamera();
                    gd.Refresh(1000 + d);
                    samples++;
                    if (gd.Progress < lastProgress - 2f) progressBack++;
                    lastProgress = gd.Progress;
                    gd.RibbonCentre(centre);
                    var rvs = gd.RibbonVertices;
                    for (int i = 0; i < rvs.Count; i++)
                    {
                        var q = rvs[i];
                        if (!seen.Add(Key(q))) continue;
                        ribbonPts++;
                        float f = Floor(q, rig, t.transform);
                        if (float.IsNaN(f)) { noFloor++; continue; }
                        if (q.y < f - 0.01f) { if (under < 3) log.AppendLine($"    under: {q} floor {f:0.00}"); under++; worstUnder = Mathf.Max(worstUnder, f - q.y); }
                        else if (q.y > f + 0.5f) { if (high < 3) log.AppendLine($"    high: {q} floor {f:0.00}, SurfaceY now {gd.SurfaceY(q - Vector3.up * Guidance.RibbonLift):0.00}, steps from +3: " + Walk(q + Vector3.up * 3, rig)); high++; worstHigh = Mathf.Max(worstHigh, q.y - f); }
                        if (i < 3) continue;
                        var a = rvs[i - 3]; // the same strand (left, centre or right) one point back
                        int w = WallBetween(a, q, rig, t.transform);
                        if (w == 1)
                        {
                            // A riser between two floors the ribbon drapes over (a ramp foot, a kerb step) is not a wall: re-test level at the higher end.
                            float top = Mathf.Max(a.y, q.y);
                            if (WallBetween(new Vector3(a.x, top, a.z), new Vector3(q.x, top, q.z), rig, t.transform) != 1) { steps++; w = 0; }
                        }
                        if (w == 1 && OnBlockedEdge(t, gd, (a + q) / 2)) unavoidable++;
                        else if (w == 1) { if (walls < 3) log.AppendLine($"    wall: {a} -> {q}: {lastWall}"); walls++; }
                        else if (w == 2) { if (props < 2) log.AppendLine($"    placement box: {a} -> {q}: {lastWall}"); props++; }
                    }
                    // Arrow: along the route's next 12 m from the cab's spot.
                    var want = gd.PointAt(gd.Progress + Guidance.ArrowLookAhead) - gd.PointAt(gd.Progress); want.y = 0;
                    if (gd.Direct || gd.Length - gd.Progress < 1f || want.sqrMagnitude < 1e-4f || gd.Arrow == null || !gd.Arrow.activeSelf) continue; // near the goal it points straight at it
                    float err = Vector3.Angle(gd.ArrowWorldDirection(), want);
                    worstArrow = Mathf.Max(worstArrow, err);
                    if (err > 1f) arrowBad++;
                    var straight = dest - rig.cab.position; straight.y = 0;
                    if (Vector3.Angle(want, straight) > 30f) arrowTurned++;
                }

                if (gd.Plans != plansBefore) { walkReplans++; log.AppendLine($"    re-planned while on the route: plans {plansBefore}->{gd.Plans}"); }

                // The same walk 5 m to the side of the lane (the cab drives the road, not the lane line): no re-plan, and the arrow
                // stays within 20° of the route (it only leans toward the route from 4 m off). Re-plan from the start first: the
                // walk above left the cab at the far end.
                {
                    var s0 = gd.PointAt(0); var s1 = gd.PointAt(2) - s0;
                    rig.cab.Teleport(s0 + Vector3.up * 0.5f, Yaw(s1));
                    gd.Plan(2999);
                }
                float lastSide = 0;
                for (float d = 0; d < gd.Length - 2; d += 25)
                {
                    var at = gd.PointAt(d); var dir = gd.PointAt(d + 2) - at; dir.y = 0;
                    if (dir.sqrMagnitude < 1e-4f) continue;
                    var side = at + Vector3.Cross(Vector3.up, dir.normalized) * 5f;
                    float routeFloor = gd.SurfaceY(at), sideFloor = gd.SurfaceY(side, routeFloor);
                    if (Mathf.Abs(sideFloor - routeFloor) > 1.5f) { sideOtherLevel++; continue; } // off a deck edge: re-planning there is right
                    side.y = sideFloor;
                    rig.cab.Teleport(side + Vector3.up * (0.5f + rig.cab.tuning.rideHeight), Yaw(dir));
                    rig.PlaceCamera();
                    int plansHere = gd.Plans;
                    gd.Refresh(3000 + d);
                    // A re-plan only counts after a step of <= 50 m: skipped spots (other level) can jump the cab past the tracker's reach.
                    if (gd.Plans != plansHere && d - lastSide <= 50f) { sideReplans++; log.AppendLine($"    re-planned 5 m beside the route at {side} (route {at}, {d:0} m along)"); }
                    lastSide = d;
                    if (gd.Arrow == null || !gd.Arrow.activeSelf || gd.Direct || gd.Length - gd.Progress < 1f) continue;
                    var want = gd.PointAt(gd.Progress + Guidance.ArrowLookAhead) - gd.PointAt(gd.Progress); want.y = 0;
                    if (want.sqrMagnitude > 1e-4f && Vector3.Angle(gd.ArrowWorldDirection(), want) > 20f) sideArrowBad++;
                }

                // Off the route: a lane spot 2-6 cells from its middle and over 15 m from every route point re-plans from there.
                // Plan from the route start first (the side walk may have re-planned from a spot it jumped to).
                {
                    var s0 = gd.PointAt(0); var s1 = gd.PointAt(2) - s0;
                    rig.cab.Teleport(s0 + Vector3.up * 0.5f, Yaw(s1));
                    gd.Plan(4999);
                    gd.Refresh(4999.1f);
                }
                int plans = gd.Plans;
                var mid = gd.PointAt(gd.Length / 2);
                bool tried = false;
                for (int tries = 0; tries < 30; tries++)
                {
                    if (!t.PickDestination(mid, 2, 6, r, out var off, out _) || gd.Points.Min(p => (p - off).magnitude) < 15f) continue;
                    tried = true;
                    rig.cab.Teleport(off + Vector3.up * 0.5f, rig.cab.yaw);
                    gd.Refresh(5000);
                    var first = gd.Valid ? gd.Points[0] - off : Vector3.one * 99; first.y = 0;
                    if (gd.Plans > plans && first.magnitude < 12f) replanOk++;
                    else log.AppendLine($"    re-plan miss: cab at {off}, plans {plans}->{gd.Plans}, valid {gd.Valid}, route starts {first.magnitude:0.0} m away");
                    break;
                }
                if (!tried) { replanSkipped++; log.AppendLine($"    re-plan check skipped: no lane spot 2-6 cells from the route middle and 15 m off it"); }
            }
            int floorBad = under + high + walls;
            bool ok = routes >= 10 && fails == 0 && notChained == 0 && offRoad == 0 && endMiss == 0 && floorBad == 0 && arrowBad == 0 && replanOk + replanSkipped == routes
                      && walkReplans == 0 && progressBack == 0 && sideReplans == 0 && sideArrowBad == 0;
            log.AppendLine($"{(ok ? "ok   " : "FAIL ")}{stem}: {routes}/10 routes ({fails} failed), avg {total / Math.Max(1, routes):0} m, plan avg {planMs / Math.Max(1, routes):0.0} ms; " +
                           $"edge chain breaks {notChained}, points off road {offRoad}, end > 2 m from target {endMiss}, edges that still touch a collider {blockedEdges}; " +
                           $"{samples} cab spots, {ribbonPts} distinct ribbon vertices ({noFloor} with no floor below): under floor {under} (worst {worstUnder:0.00} m), > 0.5 m above {high} (worst {worstHigh:0.00} m), through a wall {walls} (plus {unavoidable} on lane edges that pass a wall with no way around), through a placement box (pole/sign, not a wall) {props}, draped over a floor step {steps}; " +
                           $"arrow off the route > 1° {arrowBad} (worst {worstArrow:0.00}°), arrow ≠ straight line to target by > 30° in {arrowTurned}; re-planned from a lane spot off the route {replanOk}/{routes - replanSkipped}; " +
                           $"re-plans while on the route {walkReplans}, progress went back {progressBack}, re-plans 5 m beside it {sideReplans} ({sideOtherLevel} spots skipped: another level), arrow > 20° off there {sideArrowBad}");
            Object.DestroyImmediate(gd);
            return ok;
        }

        static bool Renders(Quarantine.Formats.GameData g, string outDir, StringBuilder log)
        {
            var t = TrafficTest.Open("KCITY", g, out var rig);
            if (!rig.cockpit.Load(g)) throw new InvalidOperationException("cockpit did not load");
            var gd = Attach(rig);
            var ms = rig.GetComponent<MapScreen>() ?? rig.gameObject.AddComponent<MapScreen>();
            ms.rig = rig;
            if (!ms.Load(g)) throw new InvalidOperationException("map did not load");
            // A target with a turn in its route: the first destination whose first 60 m turn by more than 45°.
            var r = new Random(23);
            Vector3 dest = default;
            for (int k = 0; k < 50; k++)
            {
                if (!t.PickDestination(rig.cab.position, 6, 30, r, out dest, out _)) continue;
                gd.Set(dest); gd.Plan();
                if (gd.Valid && Vector3.Angle(gd.PointAt(5) - gd.PointAt(0), gd.PointAt(60) - gd.PointAt(45)) > 45f) break;
            }
            bool ok = gd.Valid;
            log.AppendLine($"render route: {gd.Length:0} m, {gd.Edges.Count} edges, to {dest}");
            t.SyncTransforms(); t.FaceAll(rig.cam.transform.position);
            foreach (var mode in new[] { LightingPreset.Original, LightingPreset.Enhanced })
            {
                rig.Settings.lighting = mode; rig.ApplySettings();
                foreach (var hud in new[] { HudMode.Clean, HudMode.Original })
                    foreach (var style in new[] { GuidanceStyle.Arrow, GuidanceStyle.Lines, GuidanceStyle.Both })
                    {
                        rig.Settings.hud = hud; rig.Settings.guidance = style;
                        rig.PlaceCamera(); gd.Refresh(0);
                        rig.cockpit.RefreshReadouts();
                        DriveTest.Render(rig, Path.Combine(outDir, $"guidance_{style}_{hud}_{mode}_1920x1080.png"), 1920, 1080, log);
                    }
            }
            // Mid-route, after the turn, in the Clean HUD with the rear inset (the arrow must sit under it).
            rig.Settings.lighting = LightingPreset.Original; rig.ApplySettings();
            var at = gd.PointAt(Mathf.Min(gd.Length - 5, 40)); var ad = gd.PointAt(Mathf.Min(gd.Length - 3, 42)) - at;
            rig.cab.Teleport(at + Vector3.up * 0.5f, Yaw(ad));
            rig.Settings.hud = HudMode.Clean; rig.Settings.guidance = GuidanceStyle.Both; rig.Settings.rearView = true;
            rig.PlaceCamera(); gd.Refresh(10);
            t.FaceAll(rig.cam.transform.position);
            DriveTest.Render(rig, Path.Combine(outDir, "guidance_Both_Clean_rear_middrive_1920x1080.png"), 1920, 1080, log);
            rig.Settings.rearView = false;
            // Off: nothing drawn.
            rig.Settings.guidance = GuidanceStyle.Off; gd.Refresh(11);
            ok &= (gd.Arrow == null || !gd.Arrow.activeSelf) && (gd.Ribbon == null || !gd.Ribbon.activeSelf);
            // The map with the full route (no fare in this test: the route alone).
            rig.cab.Teleport(gd.PointAt(0) + Vector3.up * 0.5f, rig.cab.yaw);
            gd.Plan();
            foreach (int z in new[] { 1, 2 })
            {
                ms.zoom = z; ms.Render();
                File.WriteAllBytes(Path.Combine(outDir, $"map_route_KCITY_z{z}.png"), ms.Frame.EncodeToPNG());
                log.AppendLine($"map zoom {z}: route pixels {ms.RoutePixels}");
                ok &= ms.RoutePixels > (z == 1 ? 20 : 10);
            }
            gd.Unset();
            ms.Render();
            ok &= ms.RoutePixels == 0;
            log.AppendLine($"{(ok ? "ok   " : "FAIL ")}renders: Off hides arrow and ribbon, map draws the route and none after Clear");
            Object.DestroyImmediate(gd);
            return ok;
        }
    }
}
