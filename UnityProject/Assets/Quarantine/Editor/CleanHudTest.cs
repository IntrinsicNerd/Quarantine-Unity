using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>Step 23 Clean HUD renders (play mode, with graphics; exits by itself, so no -quit).
    /// -executeMethod Quarantine.Editor.CleanHudTest.RunBatch -dataPath dir -outDir dir [-out log].
    /// KCITY spawn, riding a fare, weapons on, rear inset on. At 1280×720, 1920×1080 and 3440×1440, in both Visual Modes: every
    /// element on, every element off; at 1920×1080 Original also each element off alone, low integrity, scale 1.5 and the chase
    /// view. The UI panel renders into its own texture, composited over the camera image. Fails if a corner leaves the screen
    /// or overlaps another corner or the rear inset, or if the panel did not draw.</summary>
    public static class CleanHudTest
    {
        const string Key = "Quarantine.CleanHudTest";

        public static void RunBatch()
        {
            string data = BatchArgs.Get("-dataPath");
            if (!string.IsNullOrEmpty(data)) Environment.SetEnvironmentVariable(Quarantine.Formats.GameData.EnvVar, data);
            SessionState.SetString(Key + ".out", BatchArgs.Get("-outDir") ?? "");
            SessionState.SetString(Key + ".log", BatchArgs.Get("-out") ?? "");
            EditorSceneManager.OpenScene(DistrictImporter.ScenePath("KCITY"), OpenSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.isPlaying = true;
        }

        sealed class Shot { public string name; public int w, h; public Action setup; }

        [InitializeOnLoad]
        static class Hook
        {
            static readonly StringBuilder log = new StringBuilder(), errors = new StringBuilder();
            static readonly Queue<Shot> shots = new Queue<Shot>();
            static Shot current;
            static int wait, stage;
            static double start;
            static bool pass = true;
            static PlayerRig rig; static PlayerUI ui; static UIDocument doc; static PanelSettings panel, original;
            static RenderTexture camRt, uiRt;

            static Hook()
            {
                if (!SessionState.GetBool(Key, false)) return;
                Application.logMessageReceivedThreaded += (msg, stack, type) =>
                {
                    if (stack != null && stack.Contains("UnityEditor.Search.SearchDatabase")) return;
                    if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) lock (errors) errors.AppendLine($"{type}: {msg}");
                };
                EditorApplication.update += Step;
            }

            static void Step()
            {
                if (!EditorApplication.isPlaying) return;
                // As FreeRoamTest/CampaignTest: Error Pause trips on the editor's Search-indexer exception, and the project's
                // runInBackground is off; either stalls play mode while the editor is unfocused.
                if (EditorApplication.isPaused) EditorApplication.isPaused = false;
                Application.runInBackground = true;
                try { Tick(); }
                catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; End(); }
            }

            static void Tick()
            {
                if (start == 0) start = EditorApplication.timeSinceStartup;
                double t = EditorApplication.timeSinceStartup - start;
                if (stage == 0)
                {
                    rig = Object.FindAnyObjectByType<PlayerRig>(); ui = Object.FindAnyObjectByType<PlayerUI>();
                    var traffic = rig != null ? rig.GetComponent<TrafficSystem>() : null;
                    if (rig == null || ui == null || ui.Hud == null || traffic == null || !traffic.Ready || traffic.peds == null)
                    {
                        if (t > 60) throw new InvalidOperationException("KCITY not ready after 60 s");
                        return;
                    }
                    // The HUD is the subject, not the AI: Calm traffic and peds whatever the saved profiles are (Original peds are
                    // few, and the fare below needs a walker or hailer).
                    rig.Settings.carAi = AiProfile.Calm; rig.Settings.pedAi = AiProfile.Calm; rig.Settings.pedestrians = true;
                    if (t < 2) return; // let peds spawn
                    stage = 1;
                    Setup(traffic);
                    return;
                }
                if (current == null)
                {
                    if (shots.Count == 0) { End(); return; }
                    current = shots.Dequeue();
                    current.setup();
                    rig.ApplySettings();
                    Size(current.w, current.h);
                    wait = 4;
                    return;
                }
                ui.Hud.Update(Time.time); // the panel lays out and draws during the next frames
                if (--wait > 0) return;
                Capture(current);
                current = null;
            }

            static void Setup(TrafficSystem traffic)
            {
                var s = rig.Settings;
                s.prefix = "QuarantineTest."; // never saved, but keep it off the user's key anyway
                s.damageMultiplier = 0; s.weapons = true; s.ammo = Ammo.Limited; s.rearView = true; s.fares = true; s.fareTimer = true;
                s.hud = HudMode.Clean; s.guidance = GuidanceStyle.Off;
                rig.GetComponent<WeaponSystem>().Selected = 1; // the uzi
                DashReadouts.Money = 1234;
                // A fare: a hailer by the cab (forced as FareTest does), boarded, screen closed.
                var fare = rig.GetComponent<FareSystem>();
                var ped = traffic.peds.peds.FirstOrDefault(p => p.active && p.state == PedestrianSystem.State.Hail)
                          ?? traffic.peds.peds.First(p => p.active && p.state == PedestrianSystem.State.Walk);
                ped.state = PedestrianSystem.State.Hail; ped.timer = 60;
                var keep = rig.cab.position; float yaw = rig.cab.yaw;
                rig.cab.Teleport(ped.pos + new Vector3(2, 0, 0), yaw);
                fare.Tick(0.03f);
                fare.CloseScreen();
                rig.cab.Teleport(keep, yaw);
                log.AppendLine($"fare riding {fare.Riding}, {fare.DistanceKm:0.00} km, guidance target {(Guidance.Instance != null && Guidance.Instance.HasTarget)}");
                if (!fare.Riding) pass = false;

                doc = ui.GetComponent<UIDocument>();
                original = doc.panelSettings;
                panel = Object.Instantiate(original);
                panel.clearColor = true; panel.colorClearValue = Color.clear;
                doc.panelSettings = panel;

                var on = JsonUtility.ToJson(new CleanHudElements());
                void All(bool v) { var h = s.hudShow; h.integrity = h.speed = h.compass = h.money = h.clock = h.fare = h.weapon = h.radar = h.warning = v; }
                foreach (var mode in new[] { LightingPreset.Original, LightingPreset.Enhanced })
                    foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (3440, 1440) })
                    {
                        shots.Enqueue(new Shot { name = $"clean_all_{mode}_{w}x{h}", w = w, h = h, setup = () => { s.lighting = mode; All(true); s.hudScale = 1; s.view = CameraView.Cockpit; rig.damage.Integrity = 100; } });
                        shots.Enqueue(new Shot { name = $"clean_none_{mode}_{w}x{h}", w = w, h = h, setup = () => { s.lighting = mode; All(false); } });
                    }
                foreach (var f in typeof(CleanHudElements).GetFields())
                    shots.Enqueue(new Shot { name = $"clean_without_{f.Name}_1920x1080", w = 1920, h = 1080, setup = () => { s.lighting = LightingPreset.Original; All(true); f.SetValue(s.hudShow, false); rig.damage.Integrity = 18; } });
                shots.Enqueue(new Shot { name = "clean_low_integrity_1920x1080", w = 1920, h = 1080, setup = () => { All(true); rig.damage.Integrity = 18; } });
                shots.Enqueue(new Shot { name = "clean_low_integrity_3440x1440", w = 3440, h = 1440, setup = () => { All(true); rig.damage.Integrity = 18; } });
                shots.Enqueue(new Shot { name = "clean_scale150_1280x720", w = 1280, h = 720, setup = () => { All(true); s.hudScale = 1.5f; s.hudOpacity = 0.7f; rig.damage.Integrity = 100; } });
                shots.Enqueue(new Shot { name = "clean_guidance_both_1920x1080", w = 1920, h = 1080, setup = () => { All(true); s.hudScale = 1; s.hudOpacity = 0.9f; s.guidance = GuidanceStyle.Both; } });
                // Step 22: the heat meter (Reactive aggression), under the integrity bar.
                shots.Enqueue(new Shot { name = "clean_heat_1920x1080", w = 1920, h = 1080, setup = () => { s.guidance = GuidanceStyle.Off; s.aggressionSource = AggressionSource.Reactive; traffic.Heat.Add(s, 65 - traffic.Heat.Value, false); } });
                shots.Enqueue(new Shot { name = "clean_heat_low_integrity_3440x1440", w = 3440, h = 1440, setup = () => { rig.damage.Integrity = 18; traffic.Heat.Add(s, 100, false); } });
                shots.Enqueue(new Shot { name = "chase_original_hud_1920x1080", w = 1920, h = 1080, setup = () => { s.guidance = GuidanceStyle.Off; s.hud = HudMode.Original; s.view = CameraView.Chase; rig.damage.Integrity = 100; s.aggressionSource = AggressionSource.Fixed; } });
            }

            static void Size(int w, int h)
            {
                if (camRt != null && camRt.width == w && camRt.height == h) return;
                if (camRt != null) { camRt.Release(); uiRt.Release(); }
                camRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                uiRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                panel.targetTexture = uiRt;
            }

            static Texture2D Read(RenderTexture rt)
            {
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                return tex;
            }

            static void Capture(Shot shot)
            {
                var cam = rig.cam;
                cam.targetTexture = camRt;
                rig.PlaceCamera();
                cam.Render();
                var rear = rig.RearCamera;
                if (rear != null && rear.enabled) foreach (var c in new[] { rig.RearFrame, rear }) { c.targetTexture = camRt; c.Render(); c.targetTexture = null; }
                cam.targetTexture = null;
                var world = Read(camRt); var hud = Read(uiRt);
                var a = world.GetPixels32(); var b = hud.GetPixels32();
                int uiPx = 0;
                for (int i = 0; i < a.Length; i++)
                {
                    if (b[i].a == 0) continue;
                    uiPx++;
                    float k = b[i].a / 255f; // UI Toolkit writes premultiplied colour
                    a[i] = new Color32((byte)Mathf.Min(255, b[i].r + a[i].r * (1 - k)), (byte)Mathf.Min(255, b[i].g + a[i].g * (1 - k)), (byte)Mathf.Min(255, b[i].b + a[i].b * (1 - k)), 255);
                }
                world.SetPixels32(a); world.Apply();
                File.WriteAllBytes(Path.Combine(SessionState.GetString(Key + ".out", "."), shot.name + ".png"), world.EncodeToPNG());
                Object.Destroy(world); Object.Destroy(hud);

                // Layout: corners on screen, apart, and clear of the rear inset (viewport y up → panel y down).
                var root = ui.Hud.Root;
                var pr = root.panel.visualTree.worldBound;
                var corners = new[] { "hud-top-left", "hud-top-right", "hud-bottom-left", "hud-bottom-right" }
                    .Select(n => root.Q(n)).Where(e => e.resolvedStyle.display == DisplayStyle.Flex && root.resolvedStyle.display == DisplayStyle.Flex).ToList();
                var ins = PlayerRig.RearInsetClean;
                var inset = Rect.MinMaxRect(ins.xMin * pr.width, (1 - ins.yMax) * pr.height, ins.xMax * pr.width, (1 - ins.yMin) * pr.height);
                bool insetOn = rig.RearCamera != null && rig.RearCamera.enabled && rig.Settings.hud == HudMode.Clean;
                var problems = new List<string>();
                for (int i = 0; i < corners.Count; i++)
                {
                    var r = corners[i].worldBound;
                    if (r.xMin < -0.5f || r.yMin < -0.5f || r.xMax > pr.width + 0.5f || r.yMax > pr.height + 0.5f) problems.Add($"{corners[i].name} off screen {r}");
                    if (insetOn && r.Overlaps(inset)) problems.Add($"{corners[i].name} {r} overlaps the rear inset {inset}");
                    for (int j = i + 1; j < corners.Count; j++) if (r.Overlaps(corners[j].worldBound)) problems.Add($"{corners[i].name} overlaps {corners[j].name}");
                }
                bool shouldDraw = root.resolvedStyle.display == DisplayStyle.Flex && corners.Count > 0;
                if (shouldDraw && uiPx < 500) problems.Add($"panel drew only {uiPx} px");
                log.AppendLine($"{(problems.Count == 0 ? "ok   " : "FAIL ")}{shot.name}: panel {pr.width:0}x{pr.height:0}, hud {(root.resolvedStyle.display == DisplayStyle.Flex ? "shown" : "hidden")}, ui px {uiPx}, " +
                               string.Join(", ", corners.Select(c => $"{c.name} {c.worldBound.xMin:0},{c.worldBound.yMin:0} {c.worldBound.width:0}x{c.worldBound.height:0}")) +
                               (insetOn ? $", inset {inset.xMin:0},{inset.yMin:0}-{inset.xMax:0},{inset.yMax:0}" : "") + (problems.Count > 0 ? " — " + string.Join("; ", problems) : ""));
                if (problems.Count > 0) pass = false;
            }

            static void End()
            {
                EditorApplication.update -= Step;
                SessionState.EraseBool(Key);
                if (doc != null && original != null) doc.panelSettings = original;
                EditorApplication.isPlaying = false;
                string e; lock (errors) e = errors.ToString();
                if (e.Length > 0) { log.AppendLine("errors logged:\n" + e); pass = false; }
                log.AppendLine(pass ? "CLEAN HUD TEST PASS" : "CLEAN HUD TEST FAIL");
                string path = SessionState.GetString(Key + ".log", "");
                if (path.Length > 0) File.WriteAllText(path, log.ToString());
                if (pass) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
                EditorApplication.Exit(pass ? 0 : 1);
            }
        }
    }
}
