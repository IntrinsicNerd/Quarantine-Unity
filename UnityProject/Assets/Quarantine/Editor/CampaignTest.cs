using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 24 play-mode harness (graphics, -dataPath; the editor must be closed; run WITHOUT -quit).
    /// <c>FoundationBatch -out file</c>: a new campaign starts in KCITY with GAME.ENC's cash. In every district the cab is
    /// driven into the exit bay wall, which must open the password screen. In KCITY three wrong passwords first: the screen
    /// closes. The right password puts the cab in SCITY at the tunnel start for that district. Parking in the nearest
    /// block-8 cell leaves the tunnel for the next district (KCITY → PCITY → CITY → JCITY → WCITY), and after WCITY the
    /// ending stub shows. Then Free Roam must run with no campaign director. The player's saved campaign and last district
    /// are put back afterwards.
    /// </summary>
    [InitializeOnLoad]
    public static partial class CampaignTest
    {
        const string ModeKey = "Quarantine.CampaignTest", CampaignKey = "Quarantine.Campaign";

        public static void FoundationBatch() => Launch("foundation");

        /// <summary>Enters play mode from the Boot scene and runs the routine named by <paramref name="mode"/> (foundation, story).</summary>
        static void Launch(string mode)
        {
            string data = BatchArgs.Get("-dataPath");
            if (!string.IsNullOrEmpty(data)) Environment.SetEnvironmentVariable(GameData.EnvVar, data);
            SessionState.SetString(ModeKey + ".last", FreeRoam.LastDistrict);
            SessionState.SetString(ModeKey + ".campaign", PlayerPrefs.GetString(CampaignKey, "\u0000"));
            if (!File.Exists(BuildTool.BootScene)) BuildTool.CreateBootScene();
            EditorSceneManager.OpenScene(BuildTool.BootScene, OpenSceneMode.Single);
            SessionState.SetString(ModeKey, mode);
            Hook();
            EditorApplication.isPlaying = true;
        }

        static CampaignTest() { if (SessionState.GetString(ModeKey, "") != "") Hook(); }

        static void Hook()
        {
            Application.logMessageReceivedThreaded -= OnLog; Application.logMessageReceivedThreaded += OnLog;
            EditorApplication.update -= Step; EditorApplication.update += Step;
        }

        static readonly StringBuilder errors = new StringBuilder();
        static void OnLog(string msg, string stack, LogType type)
        {
            if (stack != null && stack.Contains("UnityEditor.Search.SearchDatabase")) return;
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) lock (errors) errors.AppendLine($"{type}: {msg}");
        }

        static IEnumerator<object> routine;
        static int unpauses;
        static readonly StringBuilder log = new StringBuilder();
        static void Step()
        {
            if (!EditorApplication.isPlaying) return;
            if (EditorApplication.isPaused) { EditorApplication.isPaused = false; unpauses++; } // Error Pause trips on the editor's own Search-indexer exception
            if (routine == null) { if (SessionState.GetString(ModeKey, "") == "") return; routine = SessionState.GetString(ModeKey, "") == "story" ? Story() : Foundation(); }
            bool more;
            try { more = routine.MoveNext(); }
            catch (Exception e) { lock (errors) errors.AppendLine("harness exception: " + e); Done(false); return; }
            if (!more) routine = null;
        }

        static void Done(bool pass)
        {
            SessionState.EraseString(ModeKey);
            PlayerPrefs.SetString(FreeRoam.LastDistrictKey, SessionState.GetString(ModeKey + ".last", ""));
            string saved = SessionState.GetString(ModeKey + ".campaign", "\u0000");
            if (saved == "\u0000") PlayerPrefs.DeleteKey(CampaignKey); else PlayerPrefs.SetString(CampaignKey, saved);
            PlayerPrefs.Save();
            CampaignState.End();
            EditorApplication.update -= Step;
            string e; lock (errors) e = errors.ToString();
            pass &= e.Length == 0;
            log.AppendLine(e.Length == 0 ? "errors/exceptions: 0" : "ERRORS:\n" + e);
            log.AppendLine(pass ? "CAMPAIGN TEST PASS" : "CAMPAIGN TEST FAIL");
            string outPath = BatchArgs.Get("-out");
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, log.ToString());
            if (pass) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }

        static IEnumerable<object> WaitForPlayer(string stem, PlayerRig old)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 90)
            {
                var rig = Object.FindAnyObjectByType<PlayerRig>();
                var root = Object.FindAnyObjectByType<DistrictRoot>();
                if (rig != null && rig != old && (stem == null || root != null && root.stem == stem)) yield break;
                yield return null;
            }
            throw new TimeoutException($"no Player for {stem ?? "the first district"} after 90 s; {BootState()}");
        }

        static string BootState()
        {
            var b = QuarantineBoot.Instance;
            if (b == null) return "no QuarantineBoot";
            var t = typeof(QuarantineBoot); var f = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            return $"boot phase {t.GetField("phase", f)?.GetValue(b)}, status '{t.GetField("status", f)?.GetValue(b)}', message '{t.GetField("message", f)?.GetValue(b)}', " +
                   $"scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, timeScale {Time.timeScale}, frame {Time.frameCount}, paused {EditorApplication.isPaused} (unpaused {unpauses}×), data '{QuarantinePaths.DataPath}'";
        }

        static IEnumerable<object> Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static IEnumerable<object> Seconds(float s) { var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < s) yield return null; }

        static IEnumerator<object> Foundation()
        {
            log.Clear().AppendLine($"Step 24 campaign foundation test {DateTime.Now:yyyy-MM-dd HH:mm}");
            Time.captureDeltaTime = 1f / 60;
            Application.runInBackground = true; // the project setting is off: an unfocused editor would stall play mode
            bool pass = true;
            var g = QuarantinePaths.Open();
            var exe = File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
            foreach (var o in Frames(30)) yield return o; // the Boot scene (title, or a district in batch mode); the campaign loads its own

            // New campaign.
            var state = CampaignState.StartNew(g);
            int startCash = state.cash;
            var old = Object.FindAnyObjectByType<PlayerRig>();
            FreeRoam.Go(state.Stem);
            foreach (var o in WaitForPlayer("KCITY", old)) yield return o;
            foreach (var o in Frames(5)) yield return o;
            var dir = CampaignDirector.Instance;
            var gameEnc = File.ReadAllBytes(g.PathOf("GAME.ENC"));
            bool started = dir != null && dir.District == 1 && startCash == (short)(gameEnc[0] | gameEnc[1] << 8);
            log.AppendLine($"new campaign: KCITY, cash {startCash}, director {(dir != null ? dir.Status : "MISSING")} → {(started ? "PASS" : "FAIL")}");
            pass &= started;
            if (dir == null) { Done(false); yield break; }

            foreach (int d in Campaign.Order())
            {
                string stem = Textures.Districts[d].Stem;
                dir = CampaignDirector.Instance;
                var rig = Object.FindAnyObjectByType<PlayerRig>();
                // Drive into an exit bay wall: start 4 m out on its visible side, facing it, and push forward until the screen
                // opens. Try each exit face (a bay is a pair of images, some faces sit high or inside a block) until one works.
                bool hasBay = dir.FindBayFace(Campaign.BayType.Exit, 0, out _, out _);
                bool opened = false; int tried = 0; string why = "";
                for (int fi = 0; !opened && dir.FindBayFace(Campaign.BayType.Exit, fi / 2, out var c, out var n); fi++)
                {
                    tried++;
                    var flat = new Vector3(n.x, 0, n.z).normalized * (fi % 2 == 0 ? 1 : -1); // both sides of each face
                    var start = Floor(c + flat * 4f, rig);
                    rig.cab.Teleport(start, Mathf.Atan2(-flat.x, -flat.z) * Mathf.Rad2Deg);
                    float closest = float.MaxValue;
                    for (int k = 0; k < 240 && !dir.ExitScreenOpen; k++)
                    {
                        rig.cab.speed = 6; yield return null;
                        closest = Mathf.Min(closest, Vector3.Distance(rig.cab.position, c));
                    }
                    opened = dir.ExitScreenOpen;
                    if (!opened) why += $" face {fi / 2} side {(fi % 2 == 0 ? "front" : "back")}: centre y {c.y - start.y:+0.0;-0.0} m vs the cab, came within {closest:0.0} m;";
                }
                if (!opened) dir.EnterBay(Campaign.BayType.Exit); // keep the chain going; reported as a failure below
                string wrongs = "";
                if (d == 1)
                {
                    foreach (var _ in new[] { 0, 1, 2 }) wrongs += dir.Submit("NOT THE PASSWORD") + " ";
                    bool closed = dir.Gate != null && dir.Gate.Closed;
                    foreach (var o in Seconds(2.5f)) yield return o;
                    closed &= !dir.ExitScreenOpen;
                    wrongs += closed ? "(closed)" : "(STILL OPEN)";
                    pass &= closed;
                    // "Passwords must be earned": the right password is refused while KCITY's is not unlocked, then works.
                    rig.Settings.requireEarnedPasswords = true; // decided when the screen opens
                    dir.EnterBay(Campaign.BayType.Exit);
                    var refused = dir.Submit(Campaign.Password(exe, d));
                    dir.AbortExitScreen();
                    foreach (var o in Seconds(2f)) yield return o;
                    CampaignState.Current.passwordKnown[d] = true;
                    wrongs += $"; earned mode, not unlocked: {refused}";
                    pass &= refused == Campaign.ExitText.TwoLeft;
                    dir.EnterBay(Campaign.BayType.Exit);
                }
                Debug.Log($"CampaignTest {stem}: bay contact opened {opened}, frame {Time.frameCount}");
                var reply = dir.Submit(Campaign.Password(exe, d));
                bool right = reply == (d == 4 ? Campaign.ExitText.ExternalAccess : Campaign.ExitText.TunnelOpened);
                old = rig;
                foreach (var o in WaitForPlayer("SCITY", old)) yield return o;
                dir = CampaignDirector.Instance;
                for (int k = 0; k < 120 && (dir == null || !dir.Placed); k++) { yield return null; dir = CampaignDirector.Instance; }
                rig = Object.FindAnyObjectByType<PlayerRig>();
                HazardSystem.CellOf(rig.cab.position, out int cx, out int cy);
                var want = Campaign.TunnelStart[d];
                bool atStart = dir != null && dir.Placed && cx == want.X && cy == want.Y;
                // Park in the nearest block-8 cell and let the block script run (149 steps of 1/20 s ≈ 7.5 s game time).
                var map = g.GetMap(Textures.Districts[Campaign.Tunnel]);
                (int X, int Y) exit = (-1, -1); int best = int.MaxValue;
                for (int y = 0; y < map.Height; y++)
                    for (int x = 0; x < map.Width; x++)
                        if ((map.Words[x + y * map.Width] & 0x7F) == Campaign.TunnelExitCabBlock && Math.Abs(x - cx) + Math.Abs(y - cy) < best) { best = Math.Abs(x - cx) + Math.Abs(y - cy); exit = (x, y); }
                int nextIndex = Campaign.Next(d);
                bool left = false;
                if (exit.X >= 0)
                {
                    rig.cab.Teleport(dir.CellCentre(exit.X, exit.Y), 0);
                    old = rig;
                    if (nextIndex < 0)
                    {
                        for (int k = 0; k < 900 && !dir.EndingShown; k++) { rig.cab.speed = 0; yield return null; }
                        left = dir.EndingShown;
                    }
                    else
                    {
                        var sw = Stopwatch.StartNew(); PlayerRig now = null;
                        while (sw.Elapsed.TotalSeconds < 90)
                        {
                            now = Object.FindAnyObjectByType<PlayerRig>();
                            var root = Object.FindAnyObjectByType<DistrictRoot>();
                            if (now != null && now != old && root != null && root.stem == Textures.Districts[nextIndex].Stem) break;
                            if (now == old) rig.cab.speed = 0;
                            yield return null;
                        }
                        left = now != null && now != old;
                        foreach (var o in Frames(5)) yield return o;
                    }
                }
                bool ok = hasBay && opened && right && atStart && left;
                log.AppendLine($"{stem}: exit bay {(hasBay ? "found" : "MISSING")}, contact opened the screen {opened} (faces tried {tried}{(opened ? "" : ":" + why)}), {(d == 1 ? "wrong ×3: " + wrongs + ", " : "")}" +
                               $"password → {reply}; tunnel start ({cx},{cy}) want ({want.X},{want.Y}); exit block cell ({exit.X},{exit.Y}) {best} cells away; " +
                               $"{(nextIndex < 0 ? "ending stub shown " + left : $"left for {Textures.Districts[nextIndex].Stem} {left}")} → {(ok ? "PASS" : "FAIL")}");
                pass &= ok;
                if (!left) { Done(false); yield break; }
            }

            // Free Roam: no campaign.
            CampaignState.End();
            old = Object.FindAnyObjectByType<PlayerRig>();
            FreeRoam.Go("CITY");
            foreach (var o in WaitForPlayer("CITY", old)) yield return o;
            foreach (var o in Frames(5)) yield return o;
            bool free = Object.FindAnyObjectByType<CampaignDirector>() == null;
            log.AppendLine($"Free Roam after the campaign: no director {free} → {(free ? "PASS" : "FAIL")}");
            pass &= free;
            Done(pass);
        }

        /// <summary>The highest floor at or just below <paramref name="p"/> (bays on raised roads sit above the street).</summary>
        static Vector3 Floor(Vector3 p, PlayerRig rig)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * 30, Vector3.down, 80, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => b.point.y.CompareTo(a.point.y));
            foreach (var h in hits)
                if (h.collider.attachedRigidbody == null && !h.collider.transform.IsChildOf(rig.transform) && h.normal.y > 0.7f && h.point.y < p.y + 1)
                    return h.point + Vector3.up * rig.cab.tuning.rideHeight;
            return p;
        }
    }
}
