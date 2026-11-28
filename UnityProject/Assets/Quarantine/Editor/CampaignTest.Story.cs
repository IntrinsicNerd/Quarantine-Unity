using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Quarantine.Formats;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 28 play-mode check (graphics, -dataPath; the editor must be closed; run WITHOUT -quit):
    /// -executeMethod Quarantine.Editor.CampaignTest.StoryBatch -dataPath dir -out file.
    /// New campaign goes through Cutscene.PlayIntro to KCITY; the KCITY entry writes the autosave; a save to slot 1, then a change
    /// of cash, job and integrity, then loading slot 1 gives the identical state; a wreck shows game over without a respawn and
    /// "Load last save" restores the newest save; the alternate passwords open the gate only with the setting on; the ending
    /// (Cutscene.PlayEnding) reaches the title; a Free Roam wreck still respawns. Saves go to the batch-mode temp folder
    /// (<see cref="CampaignSaves.Folder"/>), never the player's; the saved campaign and last district are put back afterwards.
    /// The FLI frame checks are CutsceneTest's.
    /// </summary>
    public static partial class CampaignTest
    {
        public static void StoryBatch() => Launch("story");

        /// <summary>Lets a started cutscene run a few frames, then skips it all (its done must still fire). By reflection, so this
        /// file also compiles against the step-28 stub (the cutscene lane owns Cutscene.cs).</summary>
        static IEnumerable<object> SkipCutscene(List<string> note)
        {
            var t = Type.GetType("Quarantine.CutscenePlayer, Quarantine.Runtime");
            if (t == null) { note.Add("stub, done at once"); yield break; }
            foreach (var o in Frames(10)) yield return o;
            var p = Object.FindAnyObjectByType(t);
            if (p == null) { note.Add("no player, done at once"); yield break; }
            note.Add($"playing '{t.GetProperty("Section")?.GetValue(p)}', skipped");
            t.GetMethod("SkipAll")?.Invoke(p, null);
        }

        static IEnumerator<object> Story()
        {
            log.Clear().AppendLine($"Step 28 story test {DateTime.Now:yyyy-MM-dd HH:mm}");
            Time.captureDeltaTime = 1f / 60;
            Application.runInBackground = true;
            bool pass = true;
            var g = QuarantinePaths.Open();
            var exe = File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
            if (!Application.isBatchMode) throw new InvalidOperationException("run in batch mode: the saves folder would be the player's");
            if (Directory.Exists(CampaignSaves.Folder)) Directory.Delete(CampaignSaves.Folder, true);
            log.AppendLine("saves folder: " + CampaignSaves.Folder);
            foreach (var o in Frames(30)) yield return o;

            bool Check(string what, bool ok) { log.AppendLine($"{what} → {(ok ? "PASS" : "FAIL")}"); pass &= ok; return ok; }

            // New campaign: the intro's done starts KCITY.
            var old = Object.FindAnyObjectByType<PlayerRig>();
            var cut = new List<string>();
            QuarantineBoot.NewCampaign(g);
            foreach (var o in SkipCutscene(cut)) yield return o;
            foreach (var o in WaitForPlayer("KCITY", old)) yield return o;
            foreach (var o in Frames(5)) yield return o;
            var dir = CampaignDirector.Instance;
            var rig = Object.FindAnyObjectByType<PlayerRig>();
            if (!Check($"new campaign: intro ({cut.LastOrDefault()}) done → KCITY, director {(dir != null ? dir.Status : "MISSING")}", CampaignState.Active && dir != null && dir.District == 1)) { Done(false); yield break; }

            // Autosave on district entry.
            var auto = CampaignSaves.Read(CampaignSaves.Auto);
            Check($"autosave on KCITY entry: {(auto != null ? CampaignSaves.Describe(CampaignSaves.Auto) : "none")}",
                  auto != null && auto.district == 1 && !auto.inTunnel && JsonUtility.ToJson(auto) == JsonUtility.ToJson(CampaignState.Current));

            // Save mid-KCITY, change cash, job and integrity, load: identical.
            var st = CampaignState.Current;
            st.cash += 777; st.jobProgress[1] = 2; st.passwordKnown[1] = true; st.weaponItem[0] = 1; st.weaponAmmo[0] = 40; st.fareCooldown = 3;
            rig.damage.Integrity = 63;
            bool wrote = CampaignSaves.Save("1", rig.damage.Integrity);
            string saved = JsonUtility.ToJson(CampaignState.Current);
            st.cash += 5000; st.jobProgress[1] = 0x85; st.weaponAmmo[0] = 1; rig.damage.Integrity = 20;
            old = rig;
            bool loading = CampaignSaves.Load("1");
            foreach (var o in WaitForPlayer("KCITY", old)) yield return o;
            foreach (var o in Frames(5)) yield return o;
            rig = Object.FindAnyObjectByType<PlayerRig>(); dir = CampaignDirector.Instance;
            string now = JsonUtility.ToJson(CampaignState.Current);
            Check($"save slot 1 (written {wrote}), change, load (started {loading}): state identical {now == saved}, integrity {rig.damage.Integrity} (want 63)" +
                  (now == saved ? "" : $"\n    saved {saved}\n    now   {now}"), wrote && loading && now == saved && Mathf.Approximately(rig.damage.Integrity, 63));

            // Wreck: game over, no respawn; Load last save restores the newest save.
            float mult = rig.Settings.damageMultiplier; rig.Settings.damageMultiplier = 1;
            string newest = CampaignSaves.Newest();
            var expect = CampaignSaves.Read(newest);
            CampaignState.Current.cash += 999; // after the save: must be undone by the load
            var pos = rig.cab.position;
            rig.damage.ApplyDamage(1000, 1);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!dir.GameOverShown && sw.Elapsed.TotalSeconds < 10) yield return null;
            foreach (var o in Seconds(3)) yield return o; // longer than the wreck delay: a Free Roam cab would have respawned by now
            bool over = dir.GameOverShown && rig.damage.IsWrecked && rig.damage.Integrity <= 0 && Time.timeScale == 0 && Vector3.Distance(pos, rig.cab.position) < 1;
            var seq = dir.GameOver; // the original's sequence: 10 cracks, FOLDERF5 for 1.7 s, then FOLDERF6 waits for a key
            bool sequence = seq != null && seq.Cracks == 10 && seq.Current == GameOverSequence.Phase.Folder6;
            over &= sequence;
            rig.Settings.damageMultiplier = mult;
            old = rig;
            bool loadedLast = dir.LoadLastSave();
            foreach (var o in WaitForPlayer("KCITY", old)) yield return o;
            foreach (var o in Frames(5)) yield return o;
            rig = Object.FindAnyObjectByType<PlayerRig>(); dir = CampaignDirector.Instance;
            bool restored = loadedLast && expect != null && JsonUtility.ToJson(CampaignState.Current) == JsonUtility.ToJson(expect)
                            && Mathf.Approximately(rig.damage.Integrity, expect.integrity) && !rig.damage.IsWrecked && !dir.GameOverShown && Time.timeScale == 1;
            Check($"wreck: game over shown, still wrecked, time stopped, no respawn, sequence {seq?.Cracks} cracks / {seq?.Current}: {over}; load last save ({newest}): cash {CampaignState.Current.cash} want {expect?.cash}, integrity {rig.damage.Integrity} want {expect?.integrity}", over && restored);

            // Passwords: the alternates open the gate only with the setting on; the EXE's password always does.
            var s = rig.Settings;
            bool alt0 = s.acceptAltPasswords, earned0 = s.requireEarnedPasswords;
            s.requireEarnedPasswords = false;
            var variants = new List<(int d, string text)>();
            for (int d = 0; d < Campaign.Districts; d++) foreach (var v in Campaign.AlsoAccepted[d]) variants.Add((d, v));
            variants.Add((4, "kemo sity a nice place to visit"));
            string pwLog = "";
            bool pwOk = true;
            foreach (bool on in new[] { false, true })
            {
                s.acceptAltPasswords = on;
                int opened = 0;
                foreach (var (d, v) in variants) if (dir.NewGate(d).Submit(v, d == 4) != Campaign.ExitText.TwoLeft) opened++;
                bool real = true;
                for (int d = 0; d < Campaign.Districts; d++) real &= dir.NewGate(d).Submit(Campaign.Password(exe, d), d == 4) == (d == 4 ? Campaign.ExitText.ExternalAccess : Campaign.ExitText.TunnelOpened);
                pwOk &= real && opened == (on ? variants.Count : 0);
                pwLog += $"setting {(on ? "on" : "off")}: {opened}/{variants.Count} alternates open, EXE passwords open {real}; ";
            }
            s.acceptAltPasswords = alt0; s.requireEarnedPasswords = earned0;
            Check("passwords: " + pwLog, pwOk);

            // The ending: leaving the tunnel after WCITY plays PlayEnding, whose done goes to the title.
            CampaignState.Current.district = 4; CampaignState.Current.inTunnel = true;
            dir.LeaveTunnel();
            bool shown = dir.EndingShown;
            foreach (var o in SkipCutscene(cut)) yield return o;
            sw.Restart();
            string phase = "";
            while (sw.Elapsed.TotalSeconds < 60)
            {
                var b = QuarantineBoot.Instance;
                phase = b != null ? typeof(QuarantineBoot).GetField("phase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(b)?.ToString() : "";
                if (phase == "Title" && !CampaignState.Active) break;
                yield return null;
            }
            Check($"ending: shown {shown}, {cut.LastOrDefault()}, done → title (boot phase {phase}, campaign active {CampaignState.Active})", shown && phase == "Title" && !CampaignState.Active);

            // Free Roam keeps its respawn.
            CampaignState.End();
            old = Object.FindAnyObjectByType<PlayerRig>();
            FreeRoam.Go("CITY");
            foreach (var o in WaitForPlayer("CITY", old)) yield return o;
            foreach (var o in Frames(5)) yield return o;
            rig = Object.FindAnyObjectByType<PlayerRig>();
            rig.Settings.damageMultiplier = 1;
            int wrecks = rig.damage.Wrecks;
            rig.damage.ApplyDamage(1000, 1);
            foreach (var o in Seconds(4)) yield return o;
            Check($"Free Roam wreck: no director {CampaignDirector.Instance == null}, respawned (wrecks {wrecks} → {rig.damage.Wrecks}, integrity {rig.damage.Integrity})",
                  CampaignDirector.Instance == null && rig.damage.Wrecks == wrecks + 1 && !rig.damage.IsWrecked && rig.damage.Integrity == 100);
            log.AppendLine("save files: " + string.Join(", ", CampaignSaves.Slots.Where(CampaignSaves.Exists)));
            Done(pass);
        }
    }
}
