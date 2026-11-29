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
    /// Step 27 batch check (edit mode, exits by itself): -executeMethod Quarantine.Editor.CampaignTest.JobsBatch -dataPath dir -outDir dir.
    /// For the first job of every kind in the shipped files (all five districts together cover kinds 1, 3, 5–13): offer it as the next
    /// fare, meet its win condition by direct calls (destroy the targets, kill the job's thugs, drop inside the box, deliver), and
    /// check the pay and the index advance. In KCITY also: a failed job sets bit 7 and the re-offer uses its B text; the last job
    /// makes the password known and stops fares. Writes one briefing screen for a look (game art: keep the folder out of the repo).
    /// </summary>
    public static partial class CampaignTest
    {
        public static void JobsBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            string saved = PlayerPrefs.GetString(CampaignKey, "\u0000");
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = TrafficTest.Data();
                var done = new HashSet<int>();
                foreach (var stem in FareDistricts)
                {
                    var d = Array.Find(Textures.Districts, x => x.Stem == stem);
                    if (!JobSystem.Load(g, d.Index, out var jobs, out var recs)) throw new InvalidOperationException("jobs did not load for " + stem);
                    for (int i = 0; i < jobs.Count; i++)
                        if (done.Add(jobs[i].Kind)) pass &= PlayJob(stem, g, i, outDir, log, failFirst: false);
                }
                log.AppendLine($"  kinds played: {string.Join(", ", done.OrderBy(k => k))}");
                pass &= PlayJob("KCITY", g, 0, outDir, log, failFirst: true);
                if (JobSystem.Load(g, 1, out var kj, out _)) pass &= PlayJob("KCITY", g, kj.Count - 1, outDir, log, failFirst: false);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            finally
            {
                if (saved == "\u0000") PlayerPrefs.DeleteKey(CampaignKey); else PlayerPrefs.SetString(CampaignKey, saved);
                PlayerPrefs.Save();
                CampaignState.End();
                Time.timeScale = 1f;
            }
            log.AppendLine(pass ? "CAMPAIGN JOBS PASS" : "CAMPAIGN JOBS FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool PlayJob(string stem, GameData g, int index, string outDir, StringBuilder log, bool failFirst)
        {
            var district = Array.Find(Textures.Districts, d => d.Stem == stem);
            var st = CampaignState.StartNew(g);
            st.district = district.Index; st.jobProgress[district.Index] = index; st.fareCooldown = -1;
            var t = TrafficTest.Open(stem, g, out var rig);
            if (!rig.cab.TryGetComponent(out CabDamage dmg)) dmg = rig.cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            var ms = Ensure<MapScreen>(rig); ms.rig = rig;
            var fare = Ensure<FareSystem>(rig); fare.rig = rig;
            var js = Ensure<JobSystem>(rig); js.rig = rig;
            if (!fare.Load(g) || !ms.Load(g)) throw new InvalidOperationException("fares or map did not load");
            fare.Seed(index * 31 + 7);
            JobSystem.Load(g, district.Index, out var jobs, out var recs);
            var job = jobs[index]; var rec = recs[job.Record];
            var map = g.GetMap(district);
            float dt = 1f / 35f;
            var sb = new StringBuilder($"{stem} job {index} kind {job.Kind}{(failFirst ? " (fail, then B re-offer)" : "")}: ");
            bool ok = true;

            bool Offer()
            {
                var ped = ForceHailer(t, map, Cell(rig.cab.position), new Vector2Int(-1, -1));
                if (ped == null || !Board(fare, rig, ped, dt)) return false;
                return fare.ActiveJob == job && js.Active && fare.Price == rec.Pay;
            }

            // Offer: the job instead of an ordinary fare, its text without the code digits, the record's pay.
            bool offered = Offer();
            bool textA = offered && fare.Speaker == job.A && fare.OfferText == job.Line(false, FareLine.Offer);
            ok &= offered && textA && st.fareCooldown == 1;
            sb.Append($"offered {offered} (A text {textA}, cooldown {st.fareCooldown}), pay {rec.Pay}, clock {js.ClockLeft / 60}:{js.ClockLeft % 60:00}, targets {js.Spawned}; ");
            if (!offered) { log.AppendLine("FAIL " + sb); CampaignState.End(); return false; }
            if (index == 0 && stem == "CITY")
            {
                fare.RenderScreen();
                File.WriteAllBytes(Path.Combine(outDir, "job_briefing_CITY.png"), ms.Frame.EncodeToPNG());
            }
            log.AppendLine("    HUD: " + js.HudText.Split('\n')[0]);
            if (job.Kind == 8) // the hoverboy's hit points are the record's value after the count (DS:1314C)
            {
                var boy = t.cars.FirstOrDefault(c => c.active && c.hoverboy);
                bool hp = boy != null && rec.Values.Length > 7 && boy.hp == rec.Values[7];
                ok &= hp;
                sb.Append($"hoverboy hp {boy?.hp} (record {(rec.Values.Length > 7 ? rec.Values[7] : -1)}) {hp}; ");
            }

            if (failFirst)
            {
                // Let the job clock run out: failed, bit 7, and the next offer uses the B text.
                js.Tick(js.ClockLeft + 1);
                fare.Accept(); fare.CloseScreen(); // Accept: no-op unless the offer is waiting for Y/N
                bool failed = js.LastResult == JobSystem.Result.Failed && JobRules.UseB(st.jobProgress[district.Index]) && JobRules.Index(st.jobProgress[district.Index]) == index;
                string failNote = $"clock out → {js.LastResult} ({js.LastReason})";
                st.fareCooldown = -1;
                bool again = Offer();
                bool textB = again && fare.Speaker == job.B && fare.OfferText == job.Line(true, FareLine.Offer);
                ok &= failed && textB;
                sb.Append($"{failNote}, bit 7 {JobRules.UseB(st.jobProgress[district.Index])}; re-offer B text {textB}; ");
            }

            // Win it.
            int cash0 = st.cash, progress0 = st.jobProgress[district.Index];
            if (JobSystem.TargetJob(job.Kind))
                foreach (var c in t.cars.Where(c => c.active && c.jobTarget).ToList()) t.ShootCars(c.pos, c.pos, 1f, 9999f, HitMode.All, null);
            else if (JobSystem.KillJob(job.Kind))
                for (int k = 0; k < 400 && js.Active && js.Kills < JobRules.KillQuota(job.Kind); k++) // kind 13 needs 40
                {
                    js.Tick(1f); // spawns the next thug
                    foreach (var p in t.peds.peds.Where(p => p.active && p.jobTarget).ToList()) t.peds.ShootPeds(p.pos, p.pos, 0.5f, true, HitMode.All);
                }
            else if (JobSystem.DropJob(job.Kind))
            {
                var c = QuarantineWorld.Position(new System.Numerics.Vector3(rec.BoxCentre.X * DistrictLayout.CellSize, rec.BoxCentre.Y * DistrictLayout.CellSize, 0));
                rig.cab.Teleport(new Vector3(c.x, rig.cab.position.y + 50, c.z), rig.cab.yaw); rig.cab.ApplyTransform(1);
                js.Drop();
            }
            else if (job.Kind == 7)
            {
                var c = QuarantineWorld.Position(new System.Numerics.Vector3(rec.BoxCentre.X * DistrictLayout.CellSize, rec.BoxCentre.Y * DistrictLayout.CellSize, 0));
                rig.cab.Teleport(new Vector3(c.x, rig.cab.position.y + 50, c.z), rig.cab.yaw); rig.cab.ApplyTransform(1);
                fare.Tick(dt);
            }
            js.Tick(dt);
            fare.Accept(); fare.CloseScreen(); // Accept: no-op unless the offer is waiting for Y/N
            fare.FlushPayout();
            bool won = js.LastResult == JobSystem.Result.Won && !js.Active && !fare.Riding
                       && st.cash == cash0 + rec.Pay && st.jobProgress[district.Index] == JobRules.Won(progress0) && !JobRules.UseB(st.jobProgress[district.Index]);
            bool last = !rec.Last || (st.passwordKnown[district.Index] && st.fareGate == 0);
            ok &= won && last;
            sb.Append($"won {js.LastResult} ({js.LastReason}), cash {cash0} → {st.cash}, index {JobRules.Index(progress0)} → {JobRules.Index(st.jobProgress[district.Index])}" +
                      (rec.Last ? $", last job: password known {st.passwordKnown[district.Index]}, fare gate {st.fareGate}" : ""));
            log.AppendLine((ok ? "  " : "FAIL ") + sb);
            CampaignState.End();
            return ok;
        }
    }
}
