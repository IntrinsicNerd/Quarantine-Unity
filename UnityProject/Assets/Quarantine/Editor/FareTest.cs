using System;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>Step 17 batch check (edit mode, exits by itself). -executeMethod Quarantine.Editor.FareTest.RunBatch -dataPath dir -outDir dir.
    /// In every district with peds: a scripted pick-up and drop-off. Checks the destination is a road lane reachable both ways
    /// on the lane graph, the passenger screen renders (figure in the view, text in the panel box), the dialogue equals its decoded
    /// FARE.ENC line (compared by index, logged by index only), the dash fare panel stays inside its corner, and the money rises.</summary>
    public static class FareTest
    {
        static readonly string[] Districts = { "CITY", "KCITY", "PCITY", "JCITY", "WCITY" };

        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                var raw = File.ReadAllBytes(g.PathOf("FARE.ENC"));
                var decoded = Encoding.GetEncoding(28591).GetString(raw.Select(b => (byte)(b ^ 0x55)).ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
                foreach (var stem in Districts)
                {
                    pass &= Ride(stem, g, outDir, decoded, log, timer: false);
                    if (stem == "KCITY") pass &= Ride(stem, g, outDir, decoded, log, timer: true);
                }
                pass &= HailersNeedFares(g, log);
            }
            catch (Exception ex) { log.AppendLine("EXCEPTION " + ex); pass = false; }
            Time.timeScale = 1f;
            log.AppendLine(pass ? "FARE TEST PASS" : "FARE TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static T Ensure<T>(PlayerRig rig) where T : Component
        {
            var c = rig.GetComponent<T>();
            return c != null ? c : rig.gameObject.AddComponent<T>();
        }

        static bool Ride(string stem, GameData g, string outDir, string[] decoded, StringBuilder log, bool timer)
        {
            var t = TrafficTest.Open(stem, g, out var rig);
            rig.Settings.fareTimer = timer;
            if (!rig.cockpit.Load(g)) throw new InvalidOperationException("cockpit did not load");
            var ms = Ensure<MapScreen>(rig); ms.rig = rig;
            var fare = Ensure<FareSystem>(rig); fare.rig = rig;
            if (!fare.Load(g)) throw new InvalidOperationException("fares did not load");
            fare.Seed(stem.GetHashCode() ^ (timer ? 77 : 0));
            string tag = stem + (timer ? "_timer" : "");
            float dt = 1f / t.tuning.tickRate;
            if (!ms.Load(g)) throw new InvalidOperationException("map did not load");
            for (int k = 0; k < 60 * 35 && !t.peds.peds.Any(p => p.active && p.state == PedestrianSystem.State.Hail); k++) t.Tick(dt, rig.cam);

            // A hailer; force one (stand and wave) if none spawned yet.
            var ped = t.peds.peds.FirstOrDefault(p => p.active && p.state == PedestrianSystem.State.Hail);
            bool forced = ped == null;
            if (forced)
            {
                ped = t.peds.peds.First(p => p.active && p.state == PedestrianSystem.State.Walk);
                ped.state = PedestrianSystem.State.Hail; ped.timer = 60;
            }
            int money0 = DashReadouts.Money;
            rig.cab.Teleport(ped.pos + new Vector3(2, 0, 0), rig.cab.yaw);
            fare.Tick(dt);
            bool ok = fare.Riding && fare.ScreenOpen && fare.ScreenLine == FareLine.Offer && fare.AwaitingAnswer && !ped.active;
            string s = $"{tag}: hailer {(forced ? "forced" : "spawned")}, boarded {fare.Riding}, screen {fare.ScreenOpen}";
            if (!fare.Riding) { log.AppendLine("FAIL " + s); return false; }

            // The dialogue is the decoded line it came from (index check; no text in the log).
            var sp = fare.Speaker;
            int li = sp.LineIndex[(int)FareLine.Offer];
            string src = decoded[li].Trim().TrimEnd(',', ' ').Trim('"').Trim();
            bool textOk = fare.ScreenText == src && string.Join(" ", fare.ScreenLines) == string.Join(" ", src.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            ok &= textOk && fare.ScreenLines.Count >= 1 && fare.ScreenLines.Count <= MapView.DialogueLines;
            s += $"; FARE.ENC block {sp.Block} line {li} (offer) matches decoded {textOk}, wrapped {fare.ScreenLines.Count} lines";

            // Passenger screen vs the plain map at the same spot: the figure in the view, text only in the panel box.
            ms.Render();
            var plain = ms.Frame.GetPixels32();
            fare.RenderScreen();
            var shot = ms.Frame.GetPixels32();
            File.WriteAllBytes(Path.Combine(outDir, $"passenger_{tag}_board.png"), ms.Frame.EncodeToPNG());
            var r = fare.FigureRect;
            int inFig = 0, inBox = 0, outside = 0;
            for (int i = 0; i < shot.Length; i++)
            {
                if (shot[i].Equals(plain[i])) continue;
                int x = i % 320, y = 199 - i / 320;
                if (r.Contains(new Vector2Int(x, y))) inFig++;
                else if (x >= 48 && x <= 210 && y >= 163 && y <= 195) inBox++;
                else outside++;
            }
            bool screenOk = r.xMin >= 0 && r.xMax <= 320 && r.yMin >= 0 && r.yMax <= MapView.ViewH && inFig > 200 && inBox > 50 && outside == 0;
            ok &= screenOk;
            s += $"; screen figure {r.width}x{r.height} at ({r.x},{r.y}) body {fare.Figure.Body} layers [{string.Join(",", fare.Figure.Files)}], changed px figure {inFig} box {inBox} elsewhere {outside}";
            fare.Accept(); fare.CloseScreen(); // Accept: no-op unless the offer is waiting for Y/N

            // Destination: a road lane, reachable both ways, 8-49 cells away (2-49 on a small island).
            bool road = t.IsRoadCell(fare.Destination, out int dx, out int dy);
            bool reach = t.Reachable(rig.cab.position, fare.Destination) && t.Reachable(fare.Destination, rig.cab.position);
            bool range = fare.Cells >= 2 && fare.Cells <= FareSystem.MaxCells;
            ok &= road && reach && range;
            s += $"; destination cell ({dx},{dy}) road {road}, reachable {reach}, {fare.Cells:0.0} cells, {fare.DistanceKm:0.00} km, price ${fare.Price}, limit {fare.LimitSeconds} s";

            // Map with the destination, and the dash's fare panel (only the bottom-right corner may change; none = identical).
            ms.Render();
            File.WriteAllBytes(Path.Combine(outDir, $"map_{tag}_fare.png"), ms.Frame.EncodeToPNG());
            rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false);
            var dash0 = rig.cockpit.Texture.GetPixels32();
            var fd = new CockpitOverlay.FareDash { km = fare.DistanceKm, arrow = fare.Arrow, timer = timer, secondsLeft = Mathf.CeilToInt(fare.SecondsLeft) };
            rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false, null, fd);
            var dash1 = rig.cockpit.Texture.GetPixels32();
            File.WriteAllBytes(Path.Combine(outDir, $"dash_{tag}_fare.png"), rig.cockpit.Texture.EncodeToPNG());
            int dashChanged = 0, dashOutside = 0;
            for (int i = 0; i < dash1.Length; i++)
            {
                if (dash1[i].Equals(dash0[i])) continue;
                dashChanged++;
                int x = i % 320, y = 199 - i / 320;
                bool panel = x >= 255 && y >= 155;
                bool clock = timer && x >= 16 && x < 46 && y >= 169 && y < 176;
                if (!panel && !clock) dashOutside++;
            }
            rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false);
            bool dashBack = rig.cockpit.Texture.GetPixels32().SequenceEqual(dash0);
            ok &= dashChanged > 20 && dashOutside == 0 && dashBack;
            s += $"; dash arrow {fare.Arrow}, changed px {dashChanged}, outside the panel {dashOutside}, identical without a fare {dashBack}";

            // Drop-off: stop at the destination.
            rig.cab.Teleport(fare.Destination, rig.cab.yaw);
            fare.Tick(dt);
            int paid = DashReadouts.Money - money0;
            int expect = timer ? fare.Price + Mathf.RoundToInt(fare.Price * FareSystem.TipShare) : fare.Price;
            bool payOk = !fare.Riding && paid > 0 && paid == expect && fare.LastPay == paid && fare.ScreenOpen && fare.ScreenLine == FareLine.Thanks;
            int ti = sp.LineIndex[(int)FareLine.Thanks];
            payOk &= fare.ScreenText == decoded[ti].Trim().TrimEnd(',', ' ').Trim('"').Trim();
            if (fare.ScreenOpen) File.WriteAllBytes(Path.Combine(outDir, $"passenger_{tag}_arrive.png"), ms.Frame.EncodeToPNG());
            fare.Accept(); fare.CloseScreen(); // Accept: no-op unless the offer is waiting for Y/N
            ok &= payOk;
            s += $"; arrived: paid ${paid} (expected ${expect}), money ${money0} -> ${DashReadouts.Money}, thanks line {ti} matches {payOk}";
            log.AppendLine((ok ? "ok   " : "FAIL ") + s);
            Object.DestroyImmediate(fare);
            Object.DestroyImmediate(ms);
            return ok;
        }

        /// <summary>Fares off: no pedestrian waves. With every kerb spawn set to hail (hailShare 1, restored after), KCITY has
        /// hailers with fares on and none with fares off.</summary>
        static bool HailersNeedFares(GameData g, StringBuilder log)
        {
            bool ok = true;
            foreach (bool fares in new[] { true, false })
            {
                var t = TrafficTest.Open("KCITY", g, out var rig);
                float share = t.tuning.hailShare;
                try
                {
                    t.tuning.hailShare = 1;
                    rig.Settings.fares = fares;
                    t.Init(g);
                    float dt = 1f / t.tuning.tickRate;
                    int maxHail = 0, peds = 0;
                    for (int k = 0; k < 30 * 35; k++) { t.Tick(dt, rig.cam); maxHail = Mathf.Max(maxHail, t.peds.Hailing); peds = Mathf.Max(peds, t.peds.LivePeds); }
                    bool r = peds > 0 && (fares ? maxHail > 0 : maxHail == 0);
                    log.AppendLine($"{(r ? "ok   " : "FAIL ")}fares {(fares ? "on " : "off")}, KCITY 30 s, hailShare 1: up to {peds} peds, hailing at most {maxHail}");
                    ok &= r;
                }
                finally { t.tuning.hailShare = share; }
            }
            return ok;
        }
    }
}
