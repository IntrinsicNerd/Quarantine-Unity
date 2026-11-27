using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 12 play-mode harness (run with graphics and -dataPath; the editor must be closed).
    /// <c>SwitchBatch -out file [-visual Original|Enhanced]</c>: from the Boot scene, switches through all 6 districts twice via the Boot runtime
    /// build, then twice via the imported editor scenes. Per switch: time to the Player, scene GameObjects, lights, materials,
    /// textures, meshes, managed + native memory, the spawn floor. Fails on any error/exception, a round-2 count that differs
    /// from round 1, memory more than 10% off round 1, or a spawn without a floor under it.
    /// <c>MenuShotsBatch -outDir dir</c>: PNGs of the pause menu, district select and title screen.
    /// State crosses the play-mode domain reload through <see cref="SessionState"/>, like DriveTest.PlayModeBatch.
    /// </summary>
    [InitializeOnLoad]
    public static class FreeRoamTest
    {
        const string ModeKey = "Quarantine.FreeRoamTest";

        public static void SwitchBatch() => Enter("switch");
        public static void MenuShotsBatch() => Enter("shots");

        static void Enter(string mode)
        {
            string data = BatchArgs.Get("-dataPath");
            if (!string.IsNullOrEmpty(data)) Environment.SetEnvironmentVariable(GameData.EnvVar, data); // process only
            SessionState.SetString(ModeKey + ".last", FreeRoam.LastDistrict); // the switches overwrite the player's Continue district; put it back in Done
            if (!File.Exists(BuildTool.BootScene)) BuildTool.CreateBootScene();
            EditorSceneManager.OpenScene(BuildTool.BootScene, OpenSceneMode.Single);
            SessionState.SetString(ModeKey, mode);
            Hook();
            EditorApplication.isPlaying = true;
        }

        static FreeRoamTest() { if (SessionState.GetString(ModeKey, "") != "") Hook(); }

        static void Hook()
        {
            Application.logMessageReceivedThreaded -= OnLog; Application.logMessageReceivedThreaded += OnLog;
            EditorApplication.update -= Step; EditorApplication.update += Step;
        }

        static readonly StringBuilder errors = new StringBuilder();
        static void OnLog(string msg, string stack, LogType type)
        {
            if (stack != null && stack.Contains("UnityEditor.Search.SearchDatabase")) return; // Unity 6.6 indexer noise, not ours
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) lock (errors) errors.AppendLine($"{type}: {msg}");
        }

        static IEnumerator<object> routine;
        static void Step()
        {
            if (!EditorApplication.isPlaying) return;
            // The editor's own Search-indexer exception trips Error Pause, and the project's runInBackground is off: either
            // stalls play mode while the editor is unfocused (CampaignTest hit both).
            if (EditorApplication.isPaused) EditorApplication.isPaused = false;
            Application.runInBackground = true;
            if (routine == null)
            {
                string mode = SessionState.GetString(ModeKey, "");
                if (mode == "") return;
                routine = mode == "switch" ? Switch() : Shots();
            }
            bool more;
            try { more = routine.MoveNext(); }
            catch (Exception e) { lock (errors) errors.AppendLine("harness exception: " + e); Done(new StringBuilder(), false, BatchArgs.Get("-out")); return; }
            if (!more) routine = null;
        }

        static void Done(StringBuilder log, bool pass, string outPath)
        {
            SessionState.EraseString(ModeKey);
            PlayerPrefs.SetString(FreeRoam.LastDistrictKey, SessionState.GetString(ModeKey + ".last", "")); PlayerPrefs.Save();
            EditorApplication.update -= Step;
            string e; lock (errors) e = errors.ToString();
            pass &= e.Length == 0;
            log.AppendLine(e.Length == 0 ? "errors/exceptions: 0" : "ERRORS:\n" + e);
            log.AppendLine(pass ? "FREE ROAM TEST PASS" : "FREE ROAM TEST FAIL");
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, log.ToString());
            if (pass) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.isPlaying = false;
            EditorApplication.Exit(pass ? 0 : 1);
        }

        /// <summary>Yields editor frames until the Player of <paramref name="stem"/> is up (old one gone), or 60 s.</summary>
        static IEnumerable<object> WaitForPlayer(string stem, PlayerRig old)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 60)
            {
                var rig = Object.FindAnyObjectByType<PlayerRig>();
                var root = Object.FindAnyObjectByType<DistrictRoot>();
                if (rig != null && rig != old && (stem == null || root != null && root.stem == stem)) yield break;
                yield return null;
            }
            throw new TimeoutException($"no Player for {stem ?? "the first district"} after 60 s");
        }

        static IEnumerable<object> Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        // ---------- Switch test ----------
        sealed class Sample { public string path, stem; public int round, gos, lights, mats, texs, meshes; public double secs; public long managed, native; public bool floor; public List<string> names; }

        static IEnumerator<object> Switch()
        {
            string outPath = BatchArgs.Get("-out");
            string visual = BatchArgs.Get("-visual"); // Original | Enhanced; default: the saved settings
            var log = new StringBuilder($"Step 12 district switch test {DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.graphicsDeviceName}, visual mode {visual ?? "as saved"}\n");
            Time.captureDeltaTime = 1f / 60; // fixed steps: the car and ped pools then grow the same way every round
            foreach (var o in WaitForPlayer(null, null)) yield return o;
            foreach (var o in Frames(10)) yield return o;
            var samples = new List<Sample>();
            foreach (string path in new[] { "boot", "editor" })
                for (int round = 1; round <= 2; round++)
                    foreach (var d in Textures.Districts)
                    {
                        var old = Object.FindAnyObjectByType<PlayerRig>();
                        var sw = Stopwatch.StartNew();
                        if (path == "editor" && Object.FindAnyObjectByType<QuarantineBoot>() != null) { if (!FreeRoam.LoadEditorScene(d.Stem)) throw new FileNotFoundException("imported scene for " + d.Stem); }
                        else FreeRoam.Go(d.Stem);
                        foreach (var o in WaitForPlayer(d.Stem, old)) yield return o;
                        yield return null; // PlayerRig.Start (settings, cockpit, traffic, peds)
                        double secs = sw.Elapsed.TotalSeconds;
                        var rig = Object.FindAnyObjectByType<PlayerRig>();
                        if (visual != null) { rig.Settings.lighting = (LightingPreset)Enum.Parse(typeof(LightingPreset), visual); rig.ApplySettings(); } // not saved
                        foreach (var o in Frames(20)) yield return o;
                        var unload = Resources.UnloadUnusedAssets();
                        while (!unload.isDone) yield return null;
                        var s = new Sample { path = path, stem = d.Stem, round = round, secs = secs, managed = GC.GetTotalMemory(true), native = Profiler.GetTotalAllocatedMemoryLong() };
                        s.gos = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                        s.lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                        s.mats = Resources.FindObjectsOfTypeAll<Material>().Length;
                        s.texs = Resources.FindObjectsOfTypeAll<Texture>().Length;
                        s.meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
                        s.names = Names();
                        var root = Object.FindAnyObjectByType<DistrictRoot>();
                        // A district collider within 10 m under the cab (RaycastAll: the cab's own probe may be hit first).
                        foreach (var hit in Physics.RaycastAll(rig.cab.position + Vector3.up, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore))
                            s.floor |= root != null && hit.collider.transform.IsChildOf(root.transform);
                        samples.Add(s);
                        Debug.Log($"Quarantine switch {path} r{round} {d.Stem}: {secs:0.00} s");
                    }

            bool pass = true;
            var extra = new StringBuilder();
            log.AppendLine("path   round district  time s  GOs  lights  mats  texs  meshes  managed MB  native MB  floor  check");
            foreach (var s in samples)
            {
                string check = "";
                if (!s.floor) { check += " NO FLOOR"; pass = false; }
                if (s.round == 2)
                {
                    var r1 = samples.Find(x => x.path == s.path && x.round == 1 && x.stem == s.stem);
                    if (s.gos != r1.gos || s.lights != r1.lights || s.mats != r1.mats || s.texs != r1.texs || s.meshes != r1.meshes) { check += " COUNTS DIFFER FROM ROUND 1"; pass = false; extra.AppendLine($"{s.path} {s.stem} new in round 2: {string.Join(", ", Diff(s.names, r1.names))}"); }
                    // Managed alone swings ±30% in the editor (its own allocations); the 10% check is on managed + native.
                    if (Math.Abs(s.managed + s.native - r1.managed - r1.native) > 0.1 * (r1.managed + r1.native)) { check += " MEMORY > 10% OFF ROUND 1"; pass = false; }
                }
                log.AppendLine($"{s.path,-6} {s.round,5} {s.stem,-8} {s.secs,7:0.00} {s.gos,5} {s.lights,6} {s.mats,5} {s.texs,5} {s.meshes,7} {s.managed / 1048576.0,10:0.0} {s.native / 1048576.0,10:0.0}  {(s.floor ? "ok" : "NONE"),5} {(check.Length == 0 ? "ok" : check)}");
            }
            foreach (string path in new[] { "boot", "editor" })
            {
                double worst = 0; string at = "";
                foreach (var s in samples) if (s.path == path && s.secs > worst) { worst = s.secs; at = s.stem; }
                log.AppendLine($"{path}: slowest switch {worst:0.00} s ({at}){(worst > 5 ? "  (over the 5 s target)" : "")}");
            }
            log.Append(extra);
            Done(log, pass, outPath);
        }

        /// <summary>"Type:name" of every material, texture, mesh, light and GameObject, for the round-2 leak diff.</summary>
        static List<string> Names()
        {
            var l = new List<string>();
            foreach (var o in Resources.FindObjectsOfTypeAll<Material>()) l.Add("Material:" + o.name);
            foreach (var o in Resources.FindObjectsOfTypeAll<Texture>()) l.Add("Texture:" + o.name);
            foreach (var o in Resources.FindObjectsOfTypeAll<Mesh>()) l.Add("Mesh:" + o.name);
            foreach (var o in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)) l.Add("GO:" + o.name);
            return l;
        }

        static IEnumerable<string> Diff(List<string> now, List<string> before)
        {
            var left = new Dictionary<string, int>();
            foreach (var n in before) left[n] = left.TryGetValue(n, out int k) ? k + 1 : 1;
            foreach (var n in now) { if (left.TryGetValue(n, out int k) && k > 0) left[n] = k - 1; else yield return n; }
            foreach (var kv in left) for (int i = 0; i < kv.Value; i++) yield return "-" + kv.Key; // gone since round 1
        }

        // ---------- Menu screenshots ----------
        static IEnumerator<object> Shots()
        {
            string dir = BatchArgs.Get("-outDir") ?? "menu_shots";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder("Step 12 menu shots\n");
            const int W = 1280, H = 720;
            var uiRt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { name = "menu shot UI" };
            foreach (var o in WaitForPlayer(null, null)) yield return o;
            foreach (var o in Frames(30)) yield return o;

            var rig = Object.FindAnyObjectByType<PlayerRig>();
            var ui = Object.FindAnyObjectByType<PlayerUI>();
            ToRt(ui.GetComponent<UIDocument>(), uiRt);
            rig.MenuOpen = true;
            ui.Show(PlayerUI.Page.Pause);
            foreach (var o in Frames(5)) yield return o;
            Save(rig.cam, uiRt, Path.Combine(dir, "pause.png"), log);
            ui.Show(PlayerUI.Page.Districts);
            foreach (var o in Frames(5)) yield return o;
            Save(rig.cam, uiRt, Path.Combine(dir, "district_select.png"), log);
            ui.Show(PlayerUI.Page.Settings);
            foreach (var o in Frames(5)) yield return o;
            Save(rig.cam, uiRt, Path.Combine(dir, "settings.png"), log);
            foreach (var name in new[] { "Gameplay", "Audio" }) // the settings tabs: press one like a pad/keyboard submit
            {
                var tab = ui.GetComponent<UIDocument>().rootVisualElement.Q("settings-menu").Query<Button>().Where(b => b.text == name).First();
                using (var ev = NavigationSubmitEvent.GetPooled()) { ev.target = tab; tab.SendEvent(ev); }
                foreach (var o in Frames(5)) yield return o;
                Save(rig.cam, uiRt, Path.Combine(dir, $"settings_{name.ToLowerInvariant()}.png"), log);
            }

            FreeRoam.QuitToTitle();
            GameObject title = null;
            for (int i = 0; i < 600 && title == null; i++) { title = GameObject.Find("Title Screen"); yield return null; }
            if (title == null) throw new TimeoutException("no title screen");
            yield return null;
            ToRt(title.GetComponent<UIDocument>(), uiRt);
            foreach (var o in Frames(5)) yield return o;
            Save(Object.FindAnyObjectByType<Camera>(), uiRt, Path.Combine(dir, "title.png"), log);
            Done(log, true, Path.Combine(dir, "menu_shots.txt"));
        }

        /// <summary>Points a UIDocument at a copy of its panel settings that draws into <paramref name="rt"/> (never the asset).</summary>
        static void ToRt(UIDocument doc, RenderTexture rt)
        {
            var ps = Object.Instantiate(doc.panelSettings);
            ps.targetTexture = rt;
            ps.clearColor = true; ps.colorClearValue = Color.clear;
            doc.panelSettings = ps;
        }

        /// <summary>Camera frame with the UI layer composited on top (the UI is drawn into its own transparent texture).</summary>
        static void Save(Camera cam, RenderTexture uiRt, string path, StringBuilder log)
        {
            int w = uiRt.width, h = uiRt.height;
            var camRt = RenderTexture.GetTemporary(w, h, 24);
            var was = cam.targetTexture;
            cam.targetTexture = camRt; cam.Render(); cam.targetTexture = was;
            var a = Read(camRt); var b = Read(uiRt);
            RenderTexture.ReleaseTemporary(camRt);
            var pa = a.GetPixels32(); var pb = b.GetPixels32();
            for (int i = 0; i < pa.Length; i++) pa[i] = Color32.Lerp(pa[i], new Color32(pb[i].r, pb[i].g, pb[i].b, 255), pb[i].a / 255f);
            a.SetPixels32(pa);
            File.WriteAllBytes(path, a.EncodeToPNG());
            Object.DestroyImmediate(a); Object.DestroyImmediate(b);
            log.AppendLine("wrote " + Path.GetFullPath(path));
        }

        static Texture2D Read(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            return t;
        }
    }
}
