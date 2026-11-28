using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;
using Ped = Quarantine.PedestrianSystem.Ped;
using Corpse = Quarantine.PedestrianSystem.Corpse;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 14 batch (KCITY): the cab is driven straight through 10 pedestrians at 2, 5, 15 and 40 m/s (scripted, like the
    /// ped soak). Checks the frames per speed (2 = cower, 5/15 = death 18–21 to the corpse, 40 = gibs or PEDH4), corpses on
    /// the floor with the splat under them, front-only frames from every angle, Gore Reduced and hits Off, the corpse cap,
    /// fading, and no object growth over 5 simulated minutes of hits. Optional -outDir renders stills (graphics).
    /// -executeMethod Quarantine.Editor.PedHitTest.RunBatch -dataPath dir [-outDir dir] [-out log]. Prints PED HIT TEST PASS.
    /// </summary>
    public static class PedHitTest
    {
        static TrafficSystem t;
        static PlayerRig rig;
        static PedestrianSystem p;
        static float dt;
        static StringBuilder log;

        public static void RunBatch()
        {
            log = new StringBuilder();
            bool pass;
            try { pass = Run(); }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "PED HIT TEST PASS" : "PED HIT TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static void Tick(int n = 1) { for (int i = 0; i < n; i++) t.Tick(dt, rig.cam); }
        static int Ticks(float seconds) => Mathf.RoundToInt(seconds / dt);

        /// <summary>Freezes a live ped near the cab and drives the cab straight through it along its walkway.</summary>
        static readonly HashSet<Ped> used = new HashSet<Ped>();

        static Ped Through(float speed, out bool hit) => Through(speed, out hit, out _);

        static Ped Through(float speed, out bool hit, out bool respawned)
        {
            var cab = rig.cab.position;
            var ped = p.peds.Where(q => q.active && q.state != PedestrianSystem.State.Stumble && !used.Contains(q))
                .OrderBy(q => (q.pos - cab).sqrMagnitude).First();
            used.Add(ped);
            ped.state = PedestrianSystem.State.Idle; ped.timer = 999; ped.fleeing = false; // stands still (unless it flees)
            var d = ped.fwd; d.y = 0; d.Normalize();
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            var start = ped.pos - d * 4f;
            rig.cab.Teleport(start + Vector3.up * 1.5f, yaw);
            rig.PlaceCamera();
            Tick(); // the teleport tick (no hit or flee: too fast to be a drive)
            int killed = p.Killed, shoved = p.Shoved;
            hit = false;
            for (float s = 0; s < 10f && !hit; s += speed * dt)
            {
                rig.cab.Teleport(start + d * (s + speed * dt) + Vector3.up * 1.5f, yaw);
                rig.PlaceCamera();
                Tick();
                hit = !ped.active || ped.state == PedestrianSystem.State.Stumble;
            }
            if (p.Killed == killed && p.Shoved == shoved) hit = false;
            respawned = !hit && (ped.pos - start - d * 4f).sqrMagnitude > 1f; // trimmed out of view and reused elsewhere
            return ped;
        }

        static Corpse CorpseOf(Ped ped) => p.corpses.FirstOrDefault(c => c.active && (c.pos - ped.pos).sqrMagnitude < 1e-6f);

        /// <summary>Highest floor under p (ignoring the traffic/player hierarchy); NaN if none.</summary>
        static float Floor(Vector3 at)
        {
            float best = float.NaN;
            foreach (var h in Physics.RaycastAll(at + Vector3.up * 1.5f, Vector3.down, 10f, rig.cab.mask, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(t.transform) && h.normal.y > 0.7f && (float.IsNaN(best) || h.point.y > best)) best = h.point.y;
            return best;
        }

        /// <summary>Front-only: the same unflipped frame from 16 directions round the corpse.</summary>
        static bool AngleCheck(Corpse c)
        {
            int want = c.bb.fixedFrame;
            var o = c.go.transform.position;
            for (int k = 0; k < 16; k++)
            {
                float a = k * 22.5f * Mathf.Deg2Rad;
                c.bb.Face(o + new Vector3(Mathf.Sin(a), 0.3f, Mathf.Cos(a)) * 6f);
                if (c.bb.Frame != want || c.bb.Flipped) { log.AppendLine($"    angle {k * 22.5f}: frame {c.bb.Frame} flipped {c.bb.Flipped}, want {want}"); return false; }
            }
            return true;
        }

        static bool Speed(float v, int count, StringBuilder line)
        {
            bool ok = true;
            int hits = 0;
            used.Clear();
            var frames = new SortedSet<string>();
            float worstFloor = 0;
            int retries = 0;
            for (int i = 0; i < count; i++)
            {
                var ped = Through(v, out bool hit, out bool respawned);
                if (respawned && retries++ < 5) { log.AppendLine($"    {v} m/s: ped {p.peds.IndexOf(ped)} was trimmed and respawned before the cab got there; another"); i--; continue; }
                if (!hit) { log.AppendLine($"    {v} m/s: ped {p.peds.IndexOf(ped)} missed (state {ped.state}, fleeing {ped.fleeing})"); ok = false; continue; }
                hits++;
                bool reduced = rig.Settings.gore == Gore.Reduced;
                if (v < PedestrianSystem.ShoveSpeed)
                {
                    bool good = ped.active && ped.state == PedestrianSystem.State.Stumble && ped.bb.fixedFrame == PedSprites.Cower && CorpseOf(ped) == null;
                    frames.Add("cower" + ped.bb.fixedFrame);
                    Tick(Ticks(1.5f));
                    good &= ped.state != PedestrianSystem.State.Stumble && ped.bb.fixedFrame != PedSprites.Cower;
                    if (!good) { log.AppendLine($"    {v} m/s: shove wrong: active {ped.active} state {ped.state} frame {ped.bb.fixedFrame}"); ok = false; }
                    continue;
                }
                var c = CorpseOf(ped);
                if (c == null) { log.AppendLine($"    {v} m/s: killed but no corpse"); ok = false; continue; }
                var kind = c.kind;
                var expect = reduced ? PedestrianSystem.Kind.Reduced : v < PedestrianSystem.GibSpeed ? PedestrianSystem.Kind.Fall : (PedestrianSystem.Kind?)null;
                if (expect != null ? kind != expect : kind != PedestrianSystem.Kind.Gibs && kind != PedestrianSystem.Kind.Explode)
                { log.AppendLine($"    {v} m/s: kind {kind}"); ok = false; }
                if (c.splat.activeSelf == reduced) { log.AppendLine($"    {v} m/s: splat shown {c.splat.activeSelf} with gore {rig.Settings.gore}"); ok = false; }
                // Frames over the next 1.5 s (the hit tick already showed the first).
                var seq = new List<int> { c.bb.fixedFrame };
                for (int k = 0; k < Ticks(1.5f); k++) { Tick(); int f = c.go.activeSelf ? c.bb.fixedFrame : -1; if (f != seq[seq.Count - 1]) seq.Add(f); }
                string bank = c.bb.Bank.Name;
                frames.Add($"{kind}:{bank}[{string.Join(",", seq)}]".Replace("PEDK", "PED*").Replace("PEDL", "PED*").Replace("PEDH[", "PED*["));
                bool seqOk = kind switch
                {
                    PedestrianSystem.Kind.Fall => seq.SequenceEqual(Enumerable.Range(PedSprites.Death, PedSprites.DeathFrames)),
                    PedestrianSystem.Kind.Reduced => seq.Count == 1 && seq[0] == PedSprites.Corpse,
                    PedestrianSystem.Kind.Gibs => seq.SequenceEqual(Enumerable.Range(PedSprites.Gib, PedSprites.GibFrames).Append(-1)),
                    _ => bank == "PEDH4" && seq.SequenceEqual(Enumerable.Range(0, 10).Append(-1)),
                };
                if (!seqOk) { log.AppendLine($"    {v} m/s: {kind} frames {string.Join(",", seq)} in {bank}"); ok = false; }
                // On the floor; the splat flat under it.
                float floor = Floor(c.pos), y = c.go.transform.position.y;
                worstFloor = Mathf.Max(worstFloor, float.IsNaN(floor) ? 99 : Mathf.Abs(y - floor));
                var sp = c.splat.transform.position;
                if (float.IsNaN(floor) || Mathf.Abs(y - floor) > 0.3f || Mathf.Abs(sp.x - c.pos.x) + Mathf.Abs(sp.z - c.pos.z) > 1e-3f || sp.y - y < 0.01f || sp.y - y > 0.1f)
                { log.AppendLine($"    {v} m/s: corpse y {y:0.00} floor {floor:0.00} splat {sp}"); ok = false; }
                if (c.go.activeSelf && !AngleCheck(c)) ok = false;
            }
            line.Append($"{v,4} m/s gore {rig.Settings.gore,-7}: {hits}/{count} hit; floor offset max {worstFloor:0.00} m; frames {string.Join("  ", frames)}");
            return ok;
        }

        static int Count<T>() where T : Object => Resources.FindObjectsOfTypeAll<T>().Length;
        // The ped pool may grow to a new peak of live peds (one GameObject each, never freed by design); it is reported apart.
        static string Counts() => $"GameObjects {Count<GameObject>() - p.peds.Count} + ped pool, Materials {Count<Material>()}, Textures {Count<Texture>()}, Meshes {Count<Mesh>()}";

        static bool Run()
        {
            var g = TrafficTest.Data();
            t = TrafficTest.Open("KCITY", g, out rig);
            p = t.peds;
            dt = 1f / t.tuning.tickRate;
            var s = rig.Settings;
            s.pedDensity = 0.15f; // plenty of peds to run down
            s.pedHitRule = Rules.Ours; // the checks below are step 14's rule; the decoded one is checked after them
            log.AppendLine($"KCITY: {p.Status}");
            Tick(Ticks(10));
            log.AppendLine($"after 10 s: live {p.LivePeds}/{p.TargetPeds}");
            bool ok = true;

            // ---------- Speeds ----------
            foreach (float v in new[] { 2f, 5f, 15f, 40f })
            {
                var line = new StringBuilder();
                bool r = Speed(v, 10, line);
                log.AppendLine("  " + line + (r ? "  PASS" : "  FAIL"));
                ok &= r;
            }
            s.gore = Gore.Reduced;
            { var line = new StringBuilder(); bool r = Speed(40, 3, line); log.AppendLine("  " + line + (r ? "  PASS" : "  FAIL")); ok &= r; }
            s.gore = Gore.Full;

            // ---------- The decoded rule: every contact kills (no shove), gibs only from 22.6 m/s ----------
            s.pedHitRule = Rules.Original;
            {
                int s1 = p.Shoved, kills = 0, falls = 0;
                foreach (float v in new[] { 2f, 5f, 15f })
                {
                    var ped = Through(v, out bool hit);
                    var c = hit ? CorpseOf(ped) : null;
                    if (hit && !ped.active) kills++;
                    if (c != null && c.kind == PedestrianSystem.Kind.Fall) falls++;
                }
                var fast = Through(30, out bool fastHit);
                var fc = fastHit ? CorpseOf(fast) : null;
                bool origOk = kills == 3 && falls == 3 && p.Shoved == s1 && fc != null && fc.kind != PedestrianSystem.Kind.Fall;
                log.AppendLine($"  original rule: 2/5/15 m/s kills {kills}/3 (falls {falls}), shoves +{p.Shoved - s1}, 30 m/s {fc?.kind.ToString() ?? "no corpse"} → {(origOk ? "PASS" : "FAIL")}");
                ok &= origOk;
            }
            s.pedHitRule = Rules.Ours;

            // ---------- Hits off: the cab passes through ----------
            s.pedHits = false;
            int k0 = p.Killed, s0 = p.Shoved, through = 0;
            for (int i = 0; i < 3; i++) { var ped = Through(15, out bool hit); if (!hit && ped.active) through++; }
            bool offOk = through == 3 && p.Killed == k0 && p.Shoved == s0;
            log.AppendLine($"  hits off: {through}/3 passed through, kills +{p.Killed - k0} → {(offOk ? "PASS" : "FAIL")}");
            ok &= offOk;
            s.pedHits = true;

            // ---------- Cap ----------
            for (int i = 0; i < 20 && p.Killed <= PedestrianSystem.CorpseCap; i++) Through(15, out _); // overfill the pool
            bool capOk = p.Killed > PedestrianSystem.CorpseCap && p.corpses.Count <= PedestrianSystem.CorpseCap && p.Corpses <= PedestrianSystem.CorpseCap;
            log.AppendLine($"  cap: {p.Killed} killed, {p.Corpses} corpses shown, pool {p.corpses.Count} (cap {PedestrianSystem.CorpseCap}) → {(capOk ? "PASS" : "FAIL")}");
            ok &= capOk;

            // ---------- 5 minutes of hits: no growth ----------
            var speeds = new[] { 5f, 15f, 40f, 2f };
            float sim = 0; int n = 0, misses = 0, pool60 = 0; string at60 = null;
            int kills0 = p.Killed;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sim < 300)
            {
                if (n % 20 == 0) used.Clear();
                Through(speeds[n++ % speeds.Length], out bool hit);
                if (!hit) misses++;
                Tick(Ticks(2));
                sim += 3; // ≈ the drive (≤ 1 s) plus 2 s
                if (at60 == null && sim >= 60) { GC(); at60 = Counts(); pool60 = p.peds.Count; }
            }
            GC();
            string at300 = Counts();
            bool leakOk = at60 == at300 && p.corpses.Count <= PedestrianSystem.CorpseCap;
            log.AppendLine($"  soak: {n} drive-throughs ({misses} missed), {p.Killed - kills0} killed, pool {p.corpses.Count}, {sw.Elapsed.TotalSeconds:0} s wall");
            log.AppendLine($"    at ~1 min: {at60}");
            log.AppendLine($"    at ~5 min: {at300} (ped pool {pool60} → {p.peds.Count}) → {(leakOk ? "PASS" : "FAIL")}");
            ok &= leakOk;

            // ---------- Fade ----------
            Tick(Ticks(s.corpseSeconds + 1.5f));
            bool fadeOk = p.Corpses == 0 && p.corpses.All(c => !c.go.activeSelf && !c.splat.activeSelf);
            log.AppendLine($"  fade after {s.corpseSeconds} s: {p.Corpses} corpses left → {(fadeOk ? "PASS" : "FAIL")}");
            ok &= fadeOk;

            string outDir = BatchArgs.Get("-outDir");
            if (!string.IsNullOrEmpty(outDir)) Stills(outDir);
            return ok;
        }

        static void GC() { System.GC.Collect(); Resources.UnloadUnusedAssets(); }

        /// <summary>Street-level stills: mid-death, corpse + splat, gibs, explosion. The camera stands 7 m to the side.</summary>
        static void Stills(string outDir)
        {
            Directory.CreateDirectory(outDir);
            rig.Settings.hud = HudMode.Clean;
            rig.SetMode(PlayerRig.Mode.Fly, false);
            void Aim(Vector3 at, Vector3 fwd)
            {
                var side = Vector3.Cross(Vector3.up, fwd).normalized;
                var eye = at + Vector3.up * 1.7f;
                if (Physics.Raycast(eye, side, 7.5f)) side = -side; // something in the way: the other side
                rig.cam.transform.position = eye + side * 7;
                rig.cam.transform.rotation = Quaternion.LookRotation(at + Vector3.up * 0.5f - rig.cam.transform.position);
            }
            // Death mid-sequence, then the corpse with its splat.
            used.Clear();
            var ped = Through(15, out _);
            var c = CorpseOf(ped);
            if (c != null)
            {
                Aim(ped.pos, ped.fwd);
                Tick(5); // 0.14 s: frame 19
                t.SyncTransforms();
                TrafficTest.Shot(t, rig, Path.Combine(outDir, "ped_death_mid.png"), log, placeCamera: false);
                log.AppendLine($"    death mid: frame {c.bb.fixedFrame}");
                Tick(Ticks(1.5f));
                t.SyncTransforms();
                TrafficTest.Shot(t, rig, Path.Combine(outDir, "ped_corpse_splat.png"), log, placeCamera: false);
                log.AppendLine($"    corpse: frame {c.bb.fixedFrame}, at {c.pos}, splat {c.splat.transform.position}");
            }
            // Gibs and the PEDH4 explosion (40 m/s picks one at random; retry for each).
            foreach (var kind in new[] { PedestrianSystem.Kind.Gibs, PedestrianSystem.Kind.Explode })
                for (int tries = 0; tries < 12; tries++)
                {
                    var q = Through(40, out bool hit);
                    var qc = hit ? CorpseOf(q) : null;
                    if (qc == null || qc.kind != kind) continue;
                    Aim(q.pos, q.fwd);
                    Tick(kind == PedestrianSystem.Kind.Gibs ? 3 : 9); // early in the burst
                    t.SyncTransforms();
                    log.AppendLine($"    {kind}: frame {qc.bb.fixedFrame} of {qc.bb.Bank.Name}");
                    TrafficTest.Shot(t, rig, Path.Combine(outDir, kind == PedestrianSystem.Kind.Gibs ? "ped_gibs.png" : "ped_explode.png"), log, placeCamera: false);
                    break;
                }
        }
    }
}
