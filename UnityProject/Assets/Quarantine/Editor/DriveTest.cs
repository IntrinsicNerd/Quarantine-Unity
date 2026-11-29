using System;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>Batch checks for step 07. All read the imported scenes; the cockpit render also reads CAB.IMG (-dataPath).</summary>
    public static class DriveTest
    {
        static readonly string[] Districts = { "KCITY", "CITY", "WCITY" };

        /// <summary>-executeMethod Quarantine.Editor.DriveTest.RunBatch [-out log.txt]. Exit 0 = every district passed.</summary>
        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                foreach (var stem in Districts) pass &= Drive(stem, log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "DRIVE TEST PASS" : "DRIVE TEST FAIL");
            Finish(log, pass);
        }

        static SimulationMode? simulationWas;

        static void Finish(StringBuilder log, bool pass)
        {
            if (simulationWas.HasValue) Physics.simulationMode = simulationWas.Value; // it is a project setting: never leave Script behind
            string outPath = BatchArgs.Get("-out");
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, log.ToString());
            if (pass) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.Exit(pass ? 0 : 1);
        }

        static PlayerRig OpenDistrict(string stem, out Transform spawn)
        {
            EditorSceneManager.OpenScene(DistrictImporter.ScenePath(stem), OpenSceneMode.Single);
            var rig = Object.FindAnyObjectByType<PlayerRig>() ?? throw new InvalidOperationException($"no Player in {stem}; re-import");
            spawn = GameObject.Find(DistrictImporter.SpawnName)?.transform ?? throw new InvalidOperationException($"no Spawn in {stem}");
            simulationWas ??= Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            Physics.SyncTransforms();
            rig.cab.EnsureProbe();
            rig.cab.Teleport(spawn.position, spawn.eulerAngles.y);
            return rig;
        }

        static bool IsWall(Vector3 n) => Mathf.Abs(n.y) < 0.7f;

        static float Ground(Vector3 p, LayerMask mask)
        {
            float best = float.NaN;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 0.01f, Vector3.down, 5000f, mask, QueryTriggerInteraction.Ignore))
                if (!IsWall(h.normal) && (float.IsNaN(best) || h.point.y > best)) best = h.point.y;
            return best;
        }

        static bool Drive(string stem, StringBuilder log)
        {
            var rig = OpenDistrict(stem, out var spawn);
            var cab = rig.cab;
            var t = cab.tuning;
            float ride = t.rideHeight, dt = cab.TickDt;
            float street = Object.FindObjectsByType<MeshCollider>().Min(c => c.bounds.min.y);
            int ticks = 0, failures = 0, airborneTicks = 0, airborneRun = 0, maxAirborneRun = 0, reverseWallHits = 0;
            float maxSpeed = 0, minHover = float.MaxValue, maxHover = 0;
            string firstFailure = null;
            void Fail(string what) { failures++; firstFailure ??= $"tick {ticks} at {cab.position}: {what}"; }

            void Run(float seconds, Func<float, HovercabInput> input)
            {
                for (float time = 0; time < seconds; time += dt, ticks++)
                {
                    var prev = cab.position;
                    cab.Tick(input(time));
                    Physics.Simulate(dt);
                    var cur = cab.position;
                    maxSpeed = Mathf.Max(maxSpeed, Mathf.Abs(cab.speed));
                    float ground = Ground(cur, cab.mask);
                    if (float.IsNaN(ground)) Fail("no floor below");
                    else if (cab.Airborne || cab.hopState != 0) { airborneTicks++; airborneRun++; maxAirborneRun = Mathf.Max(maxAirborneRun, airborneRun); }
                    else
                    {
                        airborneRun = 0;
                        float hover = cur.y - ground;
                        minHover = Mathf.Min(minHover, hover); maxHover = Mathf.Max(maxHover, hover);
                        if (hover < 0.5f * ride || hover > 1.5f * ride) Fail($"hover {hover:0.00} m outside [{0.5f * ride:0.00}, {1.5f * ride:0.00}]");
                    }
                    if (airborneRun > 3f / dt) Fail("airborne > 3 s");
                    if (cur.y - ride < street - 0.01f) Fail($"below the street ({cur.y - ride:0.00} < {street:0.00})");
                    var seg = cur - prev;
                    if (seg.sqrMagnitude > 1e-8f)
                        foreach (var h in Physics.RaycastAll(prev, seg.normalized, seg.magnitude, cab.mask, QueryTriggerInteraction.Ignore))
                            if (IsWall(h.normal)) { Fail($"segment crossed a wall ({h.collider.name}) at {h.point}"); break; }
                }
            }

            var start = cab.position;
            Run(20, _ => new HovercabInput { throttle = 1 });
            float speedAfterStraight = cab.speed, straightDistance = Vector3.Distance(start, cab.position);
            int straightHits = cab.WallHits;
            Run(20, time => new HovercabInput { throttle = 1, steer = time < 10 ? 1 : -1 });
            int before = cab.WallHits;
            Run(40, _ => new HovercabInput { throttle = -1 }); // 40 s at 12.5 m/s reaches a wall in every district tested
            reverseWallHits = cab.WallHits - before;

            bool ok = failures == 0 && maxSpeed <= t.TopSpeed + t.thrustBand * 0.1f;
            log.AppendLine($"{stem,-6} spawn {spawn.position} yaw {spawn.eulerAngles.y:0}: {ticks} ticks, max speed {maxSpeed:0.00} m/s " +
                           $"(ported top {t.TopSpeed:0.00}; straight phase {straightDistance:0} m, {straightHits} wall contacts, end speed {speedAfterStraight:0.00}), hover min {minHover:0.000} max {maxHover:0.000} m " +
                           $"(ride {ride}), airborne {airborneTicks} ticks (longest {maxAirborneRun}), wall contacts {cab.WallHits} " +
                           $"(reverse phase {reverseWallHits}), end {cab.position}, failures {failures}{(firstFailure != null ? " first: " + firstFailure : "")} → {(ok ? "PASS" : "FAIL")}");
            return ok;
        }

        // ---------- Step 19: drift ----------
        /// <summary>-executeMethod Quarantine.Editor.DriveTest.SlalomBatch [-out log]: the same scripted slalom from the KCITY Spawn
        /// with Handling Arcade and Original (the nose weaves ±20°). Pass = Original's travel path turns measurably wider (mean radius >= 1.15x Arcade's)
        /// and neither run touches a wall (so the numbers compare handling only).</summary>
        public static void SlalomBatch()
        {
            var log = new StringBuilder();
            bool pass;
            try
            {
                var arcade = Slalom(false, log);
                var original = Slalom(true, log);
                pass = arcade.walls == 0 && original.walls == 0 && original.radius >= 1.15f * arcade.radius;
                log.AppendLine($"radius Original/Arcade = {original.radius / arcade.radius:0.00}; end points {Vector3.Distance(arcade.end, original.end):0.00} m apart");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "SLALOM TEST PASS" : "SLALOM TEST FAIL");
            Finish(log, pass);
        }

        static (float radius, int walls, Vector3 end) Slalom(bool drift, StringBuilder log)
        {
            var rig = OpenDistrict("KCITY", out _);
            var cab = rig.cab;
            cab.drift = drift;
            float dt = cab.TickDt;
            for (float t = 0; t < 3; t += dt) cab.Tick(new HovercabInput { throttle = 1 }); // straight run-up, identical in both
            int walls0 = cab.WallHits;
            float yaw0 = cab.yaw;
            var start = cab.position; var right0 = Quaternion.Euler(0, cab.yaw + 90, 0) * Vector3.forward;
            float dist = 0, turned = 0, maxSlip = 0, minLat = 0, maxLat = 0, startSpeed = cab.speed;
            float prevHeading = float.NaN;
            for (float t = 0; t < 6; t += dt)
            {
                var prev = cab.position;
                // The driver points the nose: ±20° about the start heading, 1.5 s period (same input rule in both handlings).
                float want = 20f * Mathf.Sin(2 * Mathf.PI * t / 1.5f), nose = Mathf.DeltaAngle(yaw0, cab.yaw);
                cab.Tick(new HovercabInput { throttle = 1, steer = Mathf.Clamp((want - nose) / 10f, -1, 1) });
                var d = cab.position - prev; d.y = 0;
                float heading = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                if (!float.IsNaN(prevHeading)) turned += Mathf.Abs(Mathf.DeltaAngle(prevHeading, heading)) * Mathf.Deg2Rad;
                prevHeading = heading;
                dist += d.magnitude;
                maxSlip = Mathf.Max(maxSlip, Mathf.Abs(cab.slip));
                float lat = Vector3.Dot(cab.position - start, right0);
                minLat = Mathf.Min(minLat, lat); maxLat = Mathf.Max(maxLat, lat);
            }
            float radius = dist / Mathf.Max(1e-4f, turned);
            int walls = cab.WallHits - walls0;
            log.AppendLine($"{(drift ? "Original" : "Arcade  ")}: run-up end speed {startSpeed:0.00} m/s; slalom 6 s: {dist:0.0} m, travel turned {turned * Mathf.Rad2Deg:0} deg, " +
                           $"mean radius {radius:0.00} m, lateral swing {minLat:0.00}..{maxLat:0.00} m, max slip {maxSlip:0.0} deg, end speed {cab.speed:0.00} m/s, " +
                           $"wall contacts {walls}, end {cab.position.x:0.000},{cab.position.z:0.000}");
            return (radius, walls, cab.position);
        }

        // ---------- Step 19: rear view, look back, chase camera ----------
        /// <summary>-executeMethod Quarantine.Editor.DriveTest.QolRenderBatch -dataPath dir -outDir dir (with graphics): KCITY Spawn with
        /// traffic, live readouts and radar; renders the rear inset in both HUDs, look back, and the chase camera. Look at the PNGs.</summary>
        public static void QolRenderBatch()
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
                rig.cab.ApplyTransform(1);
                // A parked car 15 m behind the cab, so the rear inset and look back have something to show.
                var parked = t.cars.FirstOrDefault(c => c.active);
                if (parked != null) { parked.pos = parked.prevPos = rig.cab.position - rig.cab.Forward * 15 - Vector3.up * rig.cab.tuning.rideHeight; parked.fwd = parked.prevFwd = rig.cab.Forward; }
                void Shot(string name)
                {
                    rig.PlaceCamera();
                    t.SyncTransforms(); // no traffic tick: the cars hold still (the parked one stays put)
                    t.FaceAll(rig.cam.transform.position);
                    rig.cockpit.RefreshReadouts();
                    Render(rig, Path.Combine(outDir, name), 1920, 1080, log);
                    var r = rig.RearCamera;
                    log.AppendLine($"  rear inset {(r != null && r.enabled ? $"on, viewport {r.rect}" : "off")}, cab sprite {(rig.CabSprite != null && rig.CabSprite.activeSelf ? "shown" : "hidden")}, radar dots {rig.cockpit.RadarDots.Count}");
                }
                rig.Settings.rearView = true;
                rig.Settings.hud = HudMode.Original; Shot("rear_original_1920x1080.png");
                pass &= rig.RearCamera != null && rig.RearCamera.enabled;
                rig.Settings.hud = HudMode.Clean; Shot("rear_clean_1920x1080.png");
                rig.LookingBack = true; rig.Settings.hud = HudMode.Original; Shot("lookback_original_1920x1080.png");
                pass &= !rig.RearCamera.enabled;
                rig.LookingBack = false;
                rig.Settings.view = CameraView.Chase; Shot("chase_1920x1080.png");
                pass &= rig.CabSprite != null && rig.CabSprite.activeSelf && !rig.RearCamera.enabled;
                for (int i = 0; i < 35 * 3; i++) rig.cab.Tick(new HovercabInput { throttle = 1, steer = i > 70 ? 0.6f : 0 });
                rig.cab.ApplyTransform(1);
                Shot("chase_middrive_1920x1080.png");
                rig.Settings.view = CameraView.Cockpit; Shot("cockpit_after_chase_1920x1080.png");
                pass &= !rig.CabSprite.activeSelf;
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "QOL RENDER PASS" : "QOL RENDER FAIL");
            Finish(log, pass);
        }

        // ---------- Cockpit ----------
        /// <summary>-executeMethod Quarantine.Editor.DriveTest.CockpitRenderBatch -dataPath dir -outDir dir. Run with graphics.</summary>
        public static void CockpitRenderBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                var g = new GameData(BatchArgs.Get("-dataPath") ?? QuarantinePaths.DataPath);
                var img = g.GetImg(CockpitOverlay.DashFile);
                var hist = new int[256];
                foreach (var i in img.Indices) hist[i]++;
                int centre = img.Indices[100 * img.ImageWidth + 160];
                log.AppendLine($"CAB.IMG {img.Width}x{img.Height} (image {img.ImageWidth}x{img.ImageHeight} at {img.Left},{img.Top}); " +
                               $"centre pixel index {centre} = rgb({img.Palette.R(centre)},{img.Palette.G(centre)},{img.Palette.B(centre)}), used {hist[centre]} px; " +
                               $"index 0 = rgb({img.Palette.R(0)},{img.Palette.G(0)},{img.Palette.B(0)}) used {hist[0]} px; WindowIndex const {CockpitOverlay.WindowIndex}");
                log.AppendLine("top indices: " + string.Join(", ", Enumerable.Range(0, 256).OrderByDescending(i => hist[i]).Take(6).Select(i => $"{i}:{hist[i]}")));
                File.WriteAllBytes(Path.Combine(outDir, "cab_dash_texture.png"), CockpitOverlay.BuildTexture(img, CockpitOverlay.WindowIndex).EncodeToPNG());

                var rig = OpenDistrict("KCITY", out _);
                rig.UseSettings(new GameSettings());
                if (!rig.cockpit.Load(g)) throw new InvalidOperationException("cockpit did not load");
                rig.cab.ApplyTransform(1);
                if (!rig.cockpit.ReadoutsLoaded) throw new InvalidOperationException($"{CockpitOverlay.FontFile} did not load");
                rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false); // what the dash shows at spawn

                rig.Settings.hud = HudMode.Original;
                Render(rig, Path.Combine(outDir, "cockpit_spawn_original_1600x1200.png"), 1600, 1200, log);
                Render(rig, Path.Combine(outDir, "cockpit_spawn_original_1920x1080.png"), 1920, 1080, log);
                rig.Settings.hud = HudMode.Clean;
                Render(rig, Path.Combine(outDir, "cockpit_spawn_clean_1920x1080.png"), 1920, 1080, log);

                // Step 13 readouts, filled with test values; the 320x200 dumps compare 1:1 with docs/screenshots/reference/image0001-raw.png.
                rig.Settings.hud = HudMode.Original;
                File.WriteAllBytes(Path.Combine(outDir, "dash_readouts_spawn_320x200.png"), rig.cockpit.Texture.EncodeToPNG());
                rig.cockpit.SetReadouts(20, 87, 0, 3725, rig.cab.yaw, false);
                File.WriteAllBytes(Path.Combine(outDir, "dash_readouts_87_320x200.png"), rig.cockpit.Texture.EncodeToPNG());
                Render(rig, Path.Combine(outDir, "cockpit_readouts_87_1920x1080.png"), 1920, 1080, log);
                rig.cockpit.SetReadouts(9.5f, 18.2f, 0, 3725, 135, false);
                File.WriteAllBytes(Path.Combine(outDir, "dash_readouts_19_320x200.png"), rig.cockpit.Texture.EncodeToPNG());
                rig.cockpit.SetReadouts(9.5f, 18.2f, 0, 3725, 135, true);
                File.WriteAllBytes(Path.Combine(outDir, "dash_readouts_19_blinkoff_320x200.png"), rig.cockpit.Texture.EncodeToPNG());
                rig.cockpit.SetReadouts(0, 100, 0, 0, rig.cab.yaw, false);
                for (int i = 0; i < 35 * 3; i++) rig.cab.Tick(new HovercabInput { throttle = 1, steer = i > 70 ? 0.4f : 0 });
                rig.cab.ApplyTransform(1);
                rig.cockpit.SetReadouts(rig.cab.speed, 100, 0, 0, rig.cab.yaw, false);
                rig.Settings.hud = HudMode.Original;
                Render(rig, Path.Combine(outDir, "cockpit_middrive_original_1920x1080.png"), 1920, 1080, log);
                log.AppendLine($"mid-drive: speed {rig.cab.speed:0.0} m/s at {rig.cab.position}");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            Finish(log, pass);
        }

        internal static void Render(PlayerRig rig, string path, int w, int h, StringBuilder log)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var cam = rig.cam;
            cam.targetTexture = rt;
            rig.PlaceCamera();
            cam.Render();
            var rear = rig.RearCamera;
            if (rear != null && rear.enabled) // step 19 inset (frame, then the view), over its corner
                foreach (var c in new[] { rig.RearFrame, rear }) { c.targetTexture = rt; c.Render(); c.targetTexture = null; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            log.AppendLine($"rendered {path} (hud {rig.Settings.hud}, vfov {cam.fieldOfView:0.0})");
        }

        // ---------- Play mode ----------
        /// <summary>-executeMethod Quarantine.Editor.DriveTest.PlayModeBatch [-dataPath dir] (with graphics): enters play mode in
        /// KCITY with the project's normal play-mode settings, toggles menu / debug HUD / fly mode through the rig, applies
        /// settings, runs 3 s, fails on any error or exception logged on any thread. <see cref="PlayModeTestHook"/> carries it
        /// across the domain reload.</summary>
        public static void PlayModeBatch()
        {
            string data = BatchArgs.Get("-dataPath");
            if (!string.IsNullOrEmpty(data)) Environment.SetEnvironmentVariable(GameData.EnvVar, data); // process only; EditorPrefs untouched
            // -scene boot: the build's path (Boot scene, runtime district build, Player spawned when it's done).
            if (BatchArgs.Get("-scene") == "boot") { if (!File.Exists(BuildTool.BootScene)) BuildTool.CreateBootScene(); EditorSceneManager.OpenScene(BuildTool.BootScene, OpenSceneMode.Single); }
            else EditorSceneManager.OpenScene(DistrictImporter.ScenePath("KCITY"), OpenSceneMode.Single);
            SessionState.SetBool(PlayModeTestHook.Key, true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoad]
        static class PlayModeTestHook
        {
            public const string Key = "Quarantine.PlayModeTest";
            static readonly StringBuilder errors = new StringBuilder();
            static double start, waitStart;
            static int stage;

            static PlayModeTestHook()
            {
                if (!SessionState.GetBool(Key, false)) return;
                Application.logMessageReceivedThreaded += (msg, stack, type) =>
                {
                    if (stack != null && stack.Contains("UnityEditor.Search.SearchDatabase")) return; // Unity 6.6 editor indexer bug at startup, not ours
                    if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) lock (errors) errors.AppendLine($"{type}: {msg}");
                };
                EditorApplication.update += Step;
            }

            static void Step()
            {
                if (!EditorApplication.isPlaying) return;
                var rig = Object.FindAnyObjectByType<PlayerRig>();
                if (rig == null) // Boot scene: still building the district
                {
                    if (waitStart == 0) waitStart = EditorApplication.timeSinceStartup;
                    if (EditorApplication.timeSinceStartup - waitStart < 60) return;
                    lock (errors) errors.AppendLine("no PlayerRig after 60 s");
                    stage = 3; start = 1; // fall through to the fail exit
                }
                else if (waitStart > 0 && start == 0) Debug.Log($"Quarantine play mode: Player spawned {EditorApplication.timeSinceStartup - waitStart:0.0} s after entering play mode");
                if (start == 0) start = EditorApplication.timeSinceStartup;
                double t = EditorApplication.timeSinceStartup - start;
                if (stage == 0 && t > 1)
                {
                    stage = 1;
                    rig.DebugHud = true; rig.MenuOpen = true;
                    rig.Settings.prefix = "QuarantineTest."; // never saved, but keep it off the user's key anyway
                    rig.Settings.renderScale = 1.5f; rig.Settings.mipmaps = false; rig.Settings.fog = true; rig.Settings.lighting = LightingPreset.Enhanced;
                    rig.Settings.view = CameraView.Chase; rig.Settings.rearView = true; rig.Settings.handling = Handling.Original; // step 19
                    rig.ApplySettings();
                    rig.SetMode(PlayerRig.Mode.Fly, false);
                }
                else if (stage == 1 && t > 2)
                {
                    stage = 2;
                    rig.SetMode(PlayerRig.Mode.Cab, true);
                    rig.MenuOpen = false;
                    Debug.Log("Quarantine play mode debug HUD:\n" + Object.FindAnyObjectByType<PlayerUI>().DebugText());
                    Debug.Log($"Quarantine play mode: cockpit loaded {rig.cockpit.Loaded}, cab at {rig.cab.position}, renderScale " +
                              $"{(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)?.renderScale}");
                }
                else if (stage == 2 && t > 2.5)
                {
                    stage = 3;
                    rig.PlaceCamera(); // a batch-mode editor may not run LateUpdate between these steps (CleanHudTest does the same)
                    bool sprite = rig.CabSprite != null && rig.CabSprite.activeSelf;
                    Debug.Log($"Quarantine play mode: chase view, cab sprite {(sprite ? "shown" : "missing")} (view {rig.Settings.view}, rearView {rig.Settings.rearView}, " +
                              $"looking back {rig.LookingBack}, side {rig.SideLook}, sprite object {(rig.CabSprite != null)}, traffic {(rig.TryGetComponent<TrafficSystem>(out var tr) ? tr.Status : "none")})");
                    if (!sprite) lock (errors) errors.AppendLine("chase view: no cab sprite");
                    rig.Settings.view = CameraView.Cockpit; // the rear inset camera renders from here on
                }
                else if (stage == 3 && t > 3.5)
                {
                    stage = 4;
                    if (rig != null)
                    {
                        rig.PlaceCamera();
                        bool rear = rig.RearCamera != null && rig.RearCamera.enabled;
                        Debug.Log($"Quarantine play mode: rear inset {(rear ? "on " + rig.RearCamera.rect : "missing")}");
                        if (!rear) lock (errors) errors.AppendLine("rear inset camera not enabled");
                    }
                    SessionState.EraseBool(Key);
                    EditorApplication.isPlaying = false;
                    string e; lock (errors) e = errors.ToString();
                    Debug.Log(e.Length == 0 ? "PLAY MODE TEST PASS" : "PLAY MODE TEST FAIL\n" + e);
                    EditorApplication.Exit(e.Length == 0 ? 0 : 1);
                }
            }
        }

        // ---------- Settings ----------
        /// <summary>-executeMethod Quarantine.Editor.DriveTest.SettingsBatch: save/reload round trip under a test prefix.</summary>
        /// <summary>The Z hop at the spawn (KCITY): it peaks 30 engine units (1.875 m) above the support at 12 fps (follow-up 2 ▸ 2:
        /// 8, 8, 5, 5, 2, 2 per frame, the speed dropping on every second frame's 1/12 s tick), and lands back on the support within 1 s; the airtime is reported. -executeMethod Quarantine.Editor.DriveTest.HopBatch</summary>
        public static void HopBatch()
        {
            var log = new StringBuilder();
            bool pass;
            try
            {
                var rig = OpenDistrict("KCITY", out _);
                var cab = rig.cab;
                const float dt = 1f / 120f;
                for (int i = 0; i < 60; i++) { Physics.SyncTransforms(); cab.Advance(dt, new HovercabInput()); } // settle on the floor
                float support = cab.position.y, peak = support, airtime = 0;
                for (int i = 0; i < 10 && cab.hopState == 0; i++) cab.Advance(dt, new HovercabInput { hop = true }); // held until a tick takes it (PlayerRig.hopQueued)
                for (int i = 0; i < 240 && cab.hopState != 0; i++) { Physics.SyncTransforms(); cab.Advance(dt, new HovercabInput()); peak = Mathf.Max(peak, cab.position.y); airtime += dt; }
                float rise = peak - support, expect = 30f / QuarantineWorld.EngineUnitsPerMetre;
                bool landed = cab.hopState == 0 && Mathf.Abs(cab.position.y - support) < 0.01f;
                pass = Mathf.Abs(rise - expect) < 0.01f && landed && airtime < 1f;
                log.AppendLine($"hop at {cab.tuning.hopFrameRate} original fps: peak {rise:0.000} m (expect {expect:0.000}), airtime {airtime:0.00} s, landed {landed}");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "HOP TEST PASS" : "HOP TEST FAIL");
            Finish(log, pass);
        }

        public static void SettingsBatch()
        {
            var log = new StringBuilder();
            const string prefix = "QuarantineTest.";
            bool pass;
            try
            {
                var s = GameSettings.Load(prefix);
                s.width = 1280; s.height = 720; s.fullScreenMode = FullScreenMode.Windowed; s.vSync = false; s.frameCap = 90;
                s.fov = 90; s.drawDistance = 1234; s.hud = HudMode.Clean; s.hudStretch = true; s.fog = true; s.fogDistance = 321;
                s.mipmaps = false; s.renderScale = 1.5f; s.lighting = LightingPreset.Enhanced; s.traffic = false; s.pedestrians = false;
                s.bounce = 0.08f; s.handling = Handling.Arcade; s.rearView = true; s.view = CameraView.Chase; s.subtitles = Subtitles.Large; // step 19
                s.Save();
                var r = GameSettings.Load(prefix);
                string a = JsonUtility.ToJson(s), b = JsonUtility.ToJson(r);
                pass = a == b && r.renderScale == 1.5f && r.hud == HudMode.Clean && !r.pedestrians;
                bool step19 = r.bounce == 0.08f && r.handling == Handling.Arcade && r.rearView && r.view == CameraView.Chase && r.subtitles == Subtitles.Large;
                var d = new GameSettings();
                bool defaults = d.bounce == 0.25f && d.handling == Handling.Original && d.carAi == AiProfile.Original && d.pedAi == AiProfile.Original
                    && !d.rearView && d.view == CameraView.Cockpit && d.subtitles == Subtitles.Off && d.hud == HudMode.Original && d.lighting == LightingPreset.Original
                    && d.crashDamage == Rules.Original && d.pedHitRule == Rules.Original && d.guidance == GuidanceStyle.Off;
                log.AppendLine($"step 19 fields round trip {step19}, first-launch defaults are the original game's {defaults}");
                pass &= step19 && defaults;
                bool userUntouched = PlayerPrefs.GetString(GameSettings.DefaultPrefix + "Settings", "") != a;
                pass &= userUntouched;
                log.AppendLine($"saved   {a}\nreloaded {b}\nuser prefs untouched: {userUntouched}");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            finally { PlayerPrefs.DeleteKey(prefix + "Settings"); PlayerPrefs.Save(); }
            log.AppendLine(pass ? "SETTINGS TEST PASS" : "SETTINGS TEST FAIL");
            Finish(log, pass);
        }
    }
}
