using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 25 batch check (edit mode, exits by itself): -executeMethod Quarantine.Editor.CampaignTest.FaresBatch -dataPath dir.
    /// In each road district, with a fresh campaign: the marker scan spawns a waiting fare at a marker 60–63 cell; a scripted pick-up
    /// there; an on-time delivery (cash += price, cooldown −1); a late delivery (the decayed fare); a stop at another fare cell
    /// (pays nothing, the passenger stays). The player's saved campaign is put back afterwards.
    /// </summary>
    public static partial class CampaignTest
    {
        static readonly string[] FareDistricts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };

        public static void FaresBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            string saved = PlayerPrefs.GetString(CampaignKey, "\u0000");
            try
            {
                var g = TrafficTest.Data();
                foreach (var stem in FareDistricts) pass &= Fares(stem, g, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            finally
            {
                if (saved == "\u0000") PlayerPrefs.DeleteKey(CampaignKey); else PlayerPrefs.SetString(CampaignKey, saved);
                PlayerPrefs.Save();
                CampaignState.End();
                Time.timeScale = 1f;
            }
            log.AppendLine(pass ? "CAMPAIGN FARES PASS" : "CAMPAIGN FARES FAIL");
            TrafficTest.Finish(log, pass);
        }

        static T Ensure<T>(PlayerRig rig) where T : Component => rig.TryGetComponent<T>(out var c) ? c : rig.gameObject.AddComponent<T>();

        /// <summary>Spawns a waiting fare at the fare-marker cell nearest the cab that has a walkway; returns it.</summary>
        static PedestrianSystem.Ped ForceHailer(TrafficSystem t, MapFile map, Vector2Int near, Vector2Int except)
        {
            var cells = new List<Vector2Int>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (FareDestinationScan.IsFareMarker(map[x, y].Marker) && new Vector2Int(x, y) != except) cells.Add(new Vector2Int(x, y));
            foreach (var c in cells.OrderBy(c => (c - near).sqrMagnitude))
            {
                int cell = c.x + c.y * map.Width;
                if (t.peds.MarkerInUse(cell) || !t.peds.SpawnFareHailer(c.x, c.y, cell)) continue;
                return t.peds.peds.First(p => p.active && p.fareMarker && p.markerCell == cell);
            }
            return null;
        }

        static Vector2Int Cell(Vector3 p)
        {
            var e = DistrictLayout.UnityToEngine(new System.Numerics.Vector3(p.x, p.y, p.z) * QuarantineWorld.EngineUnitsPerMetre);
            return new Vector2Int(Mathf.FloorToInt(e.X / DistrictLayout.CellSize), Mathf.FloorToInt(e.Y / DistrictLayout.CellSize));
        }

        static bool Board(FareSystem fare, PlayerRig rig, PedestrianSystem.Ped ped, float dt)
        {
            rig.cab.Teleport(ped.pos, rig.cab.yaw);
            rig.cab.ApplyTransform(1);
            fare.Tick(dt);
            fare.Accept(); fare.CloseScreen(); // Accept: no-op unless the offer is waiting for Y/N
            return fare.Riding && !ped.active;
        }

        static bool Fares(string stem, GameData g, StringBuilder log)
        {
            var st = CampaignState.StartNew(g);
            var t = TrafficTest.Open(stem, g, out var rig);
            var ms = Ensure<MapScreen>(rig); ms.rig = rig;
            var fare = Ensure<FareSystem>(rig); fare.rig = rig;
            if (!fare.Load(g) || !ms.Load(g)) throw new InvalidOperationException("fares or map did not load");
            fare.Seed(stem.GetHashCode());
            var district = Array.Find(Textures.Districts, d => d.Stem == stem);
            var map = g.GetMap(district);
            float dt = 1f / t.tuning.tickRate;
            bool ok = true;
            var sb = new StringBuilder($"{stem}: ");

            // 1. The marker scan (not the forced spawn) puts a waiting fare at a fare cell near the cab.
            var first = ForceHailer(t, map, Cell(rig.cab.position), new Vector2Int(-1, -1));
            if (first == null) { log.AppendLine($"FAIL {stem}: no fare-marker cell with a walkway"); return false; }
            int scanCell = first.markerCell;
            rig.cab.Teleport(first.pos, rig.cab.yaw); rig.cab.ApplyTransform(1);
            t.peds.Board(first); // free the marker again, then let the scan find it
            for (int k = 0; k < 30 * 35 && !t.peds.MarkerInUse(scanCell); k++) t.Tick(dt, rig.cam);
            bool scanned = t.peds.peds.Any(p => p.active && p.fareMarker && p.markerCell == scanCell);
            ok &= scanned;
            sb.Append($"scan spawned a waiting fare at cell ({scanCell % map.Width},{scanCell / map.Width}) {scanned}; ");
            bool ambient = t.peds.peds.Any(p => p.active && !p.fareMarker && p.state == PedestrianSystem.State.Hail);
            ok &= !ambient;
            sb.Append($"ambient hailers {ambient}; ");

            // 2. Pick-up and on-time delivery.
            var ped = t.peds.peds.FirstOrDefault(p => p.active && p.fareMarker && p.markerCell == scanCell) ?? ForceHailer(t, map, Cell(rig.cab.position), new Vector2Int(-1, -1));
            int cash0 = st.cash, cool0 = st.fareCooldown;
            bool boarded = Board(fare, rig, ped, dt);
            var dest = fare.DestinationCell; var from = Cell(rig.cab.position);
            float cells = Vector2Int.Distance(dest, from);
            bool destOk = FareDestinationScan.IsFareMarker(map[dest.x, dest.y].Marker) && cells >= 8 && cells <= 49;
            int price = fare.Price, limit = fare.LimitSeconds;
            rig.cab.Teleport(fare.Destination, rig.cab.yaw); rig.cab.ApplyTransform(1);
            fare.Tick(dt);
            fare.Accept(); fare.CloseScreen(); // Accept: no-op unless the offer is waiting for Y/N
            fare.FlushPayout();
            bool onTime = boarded && destOk && fare.LastDelivery == FareSystem.Delivery.OnTime && st.cash == cash0 + price && st.fareCooldown == cool0 - 1 && !fare.Riding;
            ok &= onTime;
            sb.Append($"pick-up {boarded}, destination ({dest.x},{dest.y}) {cells:0.0} cells fare cell {destOk}, price {price}, limit {limit} s → {fare.LastDelivery}, cash {cash0} → {st.cash}, cooldown {cool0} → {st.fareCooldown}; ");

            // 3. Late: 30 s past the limit pays the decayed fare.
            ped = ForceHailer(t, map, Cell(rig.cab.position), Cell(rig.cab.position));
            bool b2 = ped != null && Board(fare, rig, ped, dt);
            price = fare.Price; limit = fare.LimitSeconds;
            fare.Tick(limit + 30.5f); // still stopped in the pick-up cell: only the clock runs
            int expect = FareRules.LateFare(price, Mathf.FloorToInt(limit + 30.5f + dt), limit);
            int cash1 = st.cash;
            rig.cab.Teleport(fare.Destination, rig.cab.yaw); rig.cab.ApplyTransform(1);
            fare.Tick(dt);
            fare.Accept(); fare.CloseScreen(); // Accept: no-op unless the offer is waiting for Y/N
            fare.FlushPayout();
            bool late = b2 && fare.LastDelivery == FareSystem.Delivery.Late && st.cash - cash1 == expect && expect == Math.Max(0, price - 300);
            ok &= late;
            sb.Append($"late: price {price}, paid {st.cash - cash1} (expected {expect}) {fare.LastDelivery}; ");

            // 4. A stop at another fare cell pays nothing and keeps the passenger.
            ped = ForceHailer(t, map, Cell(rig.cab.position), Cell(rig.cab.position));
            bool b3 = ped != null && Board(fare, rig, ped, dt);
            var wrong = ForceHailer(t, map, fare.DestinationCell + new Vector2Int(3, 3), fare.DestinationCell); // any other fare cell
            int cash2 = st.cash;
            bool wrongOk = false;
            if (b3 && wrong != null)
            {
                t.peds.Board(wrong); // only its position is needed
                // Walkway nodes can sit on the cell edge: stop a little inside the wrong fare's cell.
                int wc = wrong.markerCell;
                var centre = QuarantineWorld.Position(new System.Numerics.Vector3((wc % map.Width) * DistrictLayout.CellSize + 256, (wc / map.Width) * DistrictLayout.CellSize + 256, 0));
                var stop = Vector3.Lerp(wrong.pos, new Vector3(centre.x, wrong.pos.y, centre.z), 0.25f);
                rig.cab.Teleport(stop, rig.cab.yaw); rig.cab.ApplyTransform(1);
                fare.Tick(dt);
                fare.FlushPayout();
                wrongOk = fare.LastDelivery == FareSystem.Delivery.WrongPlace && st.cash == cash2 && fare.Riding;
            }
            ok &= wrongOk;
            sb.Append($"wrong cell: {fare.LastDelivery}, cash {cash2} → {st.cash}, still riding {fare.Riding}");

            log.AppendLine((ok ? "  " : "FAIL ") + sb);
            CampaignState.End();
            return ok;
        }
    }
}
