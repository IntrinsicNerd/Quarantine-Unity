using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>Step 10b post / display-filter harness. Run with graphics (no -nographics) and -dataPath for the cockpit and the
    /// VGA palette. Everything uses a fresh <see cref="GameSettings"/> under <see cref="TestPrefix"/>; the player's saved
    /// settings are never touched.</summary>
    public static class EnhancedTest
    {
        const string TestPrefix = "QuarantineTest.";
        const string RendererPath = "Assets/Quarantine/Settings/URP_Renderer.asset";

        // ---------- Renderer setup ----------
        /// <summary>-executeMethod Quarantine.Editor.EnhancedTest.SetupRendererBatch: Forward+, plus the SSAO (stored inactive)
        /// and Display-filter features on URP_Renderer.asset. Idempotent.</summary>
        public static void SetupRendererBatch()
        {
            try { SetupRenderer(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogError("Quarantine renderer setup failed: " + e); EditorApplication.Exit(1); }
        }

        [MenuItem("Quarantine/Enhanced/Set up renderer features")]
        public static void SetupRenderer()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath) ?? throw new FileNotFoundException(RendererPath);
            data.renderingMode = RenderingMode.ForwardPlus;
            data.copyDepthMode = CopyDepthMode.AfterOpaques; // SSAO (after opaque) reads it; nothing requests depth in Original
            var ao = data.rendererFeatures.OfType<ScreenSpaceAmbientOcclusion>().FirstOrDefault();
            if (ao == null) ao = AddFeature<ScreenSpaceAmbientOcclusion>(data, "SSAO (Enhanced)");
            ao.SetActive(false); // PostFx turns it on in Enhanced, in memory only
            var so = new SerializedObject(ao);
            // Depth-only + after-opaque: the district shaders are unlit and have no DepthNormals pass, so AO is multiplied over
            // the opaque colour using normals reconstructed from the copied depth.
            so.FindProperty("m_Settings.Source").intValue = 0;            // Depth
            so.FindProperty("m_Settings.NormalSamples").intValue = 1;     // Medium
            so.FindProperty("m_Settings.AfterOpaque").boolValue = true;
            so.FindProperty("m_Settings.Intensity").floatValue = 3f;
            so.FindProperty("m_Settings.Radius").floatValue = 2f;
            so.FindProperty("m_Settings.Falloff").floatValue = 300f;
            so.FindProperty("m_Settings.DirectLightingStrength").floatValue = 1f;
            so.ApplyModifiedPropertiesWithoutUndo();

            var retro = data.rendererFeatures.OfType<RetroFeature>().FirstOrDefault() ?? AddFeature<RetroFeature>(data, "Display filter (CRT/VGA)");
            retro.crtShader = Shader.Find("Quarantine/RetroCRT") ?? throw new InvalidOperationException("RetroCRT shader missing");
            retro.vgaShader = Shader.Find("Quarantine/RetroVGA") ?? throw new InvalidOperationException("RetroVGA shader missing");
            retro.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.AfterRenderingPostProcessing;
            retro.fetchColorBuffer = true;
            retro.SetActive(true);
            EditorUtility.SetDirty(retro); EditorUtility.SetDirty(ao); EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log($"Quarantine renderer: {data.renderingMode}, features: {string.Join(", ", data.rendererFeatures.Select(f => f.name + (f.isActive ? "" : " (inactive)")))}");
        }

        static T AddFeature<T>(UniversalRendererData data, string name) where T : ScriptableRendererFeature
        {
            var f = ScriptableObject.CreateInstance<T>();
            f.name = name;
            AssetDatabase.AddObjectToAsset(f, data);
            data.rendererFeatures.Add(f);
            var so = new SerializedObject(data);
            var map = so.FindProperty("m_RendererFeatureMap");
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out _, out long id);
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
            return f;
        }

        // ---------- Shared rig ----------
        sealed class Rig
        {
            public PlayerRig rig;
            public GameSettings s;
            public RenderPipelineAsset pipelineWas;
            public Quaternion spawnRot;
        }

        static Rig Open()
        {
            var r = new Rig { pipelineWas = QualitySettings.renderPipeline };
            EditorSceneManager.OpenScene(DistrictImporter.ScenePath("KCITY"), OpenSceneMode.Single);
            r.rig = Object.FindAnyObjectByType<PlayerRig>() ?? throw new InvalidOperationException("no Player in KCITY; re-import");
            var spawn = GameObject.Find(DistrictImporter.SpawnName)?.transform ?? throw new InvalidOperationException("no Spawn in KCITY");
            r.spawnRot = spawn.rotation;
            Physics.SyncTransforms();
            r.rig.cab.EnsureProbe();
            r.rig.cab.Teleport(spawn.position, spawn.eulerAngles.y);
            r.rig.cab.ApplyTransform(1);
            r.s = new GameSettings { prefix = TestPrefix };
            r.rig.UseSettings(r.s);
            var g = new GameData(BatchArgs.Get("-dataPath") ?? QuarantinePaths.DataPath);
            Environment.SetEnvironmentVariable(GameData.EnvVar, g.Root); // process only: lets PostFx find the VGA palette
            if (!r.rig.cockpit.Load(g)) throw new InvalidOperationException("cockpit did not load");
            PostFx.Init();
            return r;
        }

        static void Close(Rig r)
        {
            if (r == null) return;
            r.s.lighting = LightingPreset.Original; r.s.display = DisplayFilter.None;
            r.s.Apply(r.rig.cam); // SSAO back to inactive, filter off
            QualitySettings.renderPipeline = r.pipelineWas;
        }

        /// <summary>Enhanced with every post effect off (the lighting lane at its defaults), so one post effect can be judged on its own.</summary>
        static void PostBase(GameSettings s)
        {
            s.lighting = LightingPreset.Enhanced; s.display = DisplayFilter.None; s.hud = HudMode.Clean;
            var e = s.enhanced = new EnhancedSettings();
            e.tonemap = Tonemap.Neutral; e.grade = ColorGrade.OriginalIsh;
            e.bloom = e.ssao = e.vignette = e.filmGrain = e.motionBlur = e.chromaticAberration = false;
        }

        static void Original(GameSettings s, HudMode hud = HudMode.Clean)
        {
            s.lighting = LightingPreset.Original; s.display = DisplayFilter.None; s.hud = hud; s.enhanced = new EnhancedSettings();
        }

        /// <summary>-postOnly: after Apply, drop the lighting lane's shader keyword so the world shades as in Original and only
        /// post-processing differs (judges post while the lit path is being worked on).</summary>
        static readonly bool PostOnly = Environment.GetCommandLineArgs().Contains("-postOnly");

        static Texture2D Render(Rig r, int w, int h, float yawNudge = 0)
        {
            r.s.Apply(r.rig.cam);
            if (PostOnly) Shader.DisableKeyword(GameSettings.EnhancedKeyword);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var cam = r.rig.cam;
            cam.targetTexture = rt;
            r.rig.PlaceCamera();
            cam.Render();
            if (yawNudge != 0) { cam.transform.rotation *= Quaternion.Euler(0, yawNudge, 0); cam.Render(); } // motion for motion blur
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            rt.Release();
            return tex;
        }

        // ---------- Shots ----------
        /// <summary>-executeMethod Quarantine.Editor.EnhancedTest.ShotsBatch -outDir dir [-dataPath dir]: before|after pairs
        /// (side by side, 1280x720 each) at the KCITY spawn.</summary>
        public static void ShotsBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            Rig r = null;
            try
            {
                string outDir = BatchArgs.Get("-outDir") ?? throw new ArgumentException("pass -outDir <dir>");
                Directory.CreateDirectory(outDir);
                r = Open();
                var s = r.s;
                const int W = 1280, H = 720;
                Texture2D Shot(Action<GameSettings> set, float nudge = 0) { set(s); return Render(r, W, H, nudge); }
                void Pair(string name, Texture2D a, Texture2D b)
                {
                    var t = new Texture2D(W * 2, H, TextureFormat.RGB24, false);
                    t.SetPixels(0, 0, W, H, a.GetPixels()); t.SetPixels(W, 0, W, H, b.GetPixels());
                    string p = Path.Combine(outDir, name + ".png");
                    File.WriteAllBytes(p, t.EncodeToPNG());
                    log.AppendLine("wrote " + p);
                }
                var original = Shot(x => Original(x));
                var baseShot = Shot(PostBase);
                Pair("post_base_vs_original", original, baseShot);
                Pair("tonemap_aces", baseShot, Shot(x => { PostBase(x); x.enhanced.tonemap = Tonemap.ACES; }));
                Pair("grade_neonnoir", baseShot, Shot(x => { PostBase(x); x.enhanced.grade = ColorGrade.NeonNoir; }));
                Pair("grade_smog", baseShot, Shot(x => { PostBase(x); x.enhanced.grade = ColorGrade.Smog; }));
                Pair("bloom", baseShot, Shot(x => { PostBase(x); x.enhanced.bloom = true; }));
                Pair("ssao", baseShot, Shot(x => { PostBase(x); x.enhanced.ssao = true; }));
                Pair("vignette", baseShot, Shot(x => { PostBase(x); x.enhanced.vignette = true; }));
                Pair("filmgrain", baseShot, Shot(x => { PostBase(x); x.enhanced.filmGrain = true; }));
                Pair("motionblur", Shot(PostBase, 3f), Shot(x => { PostBase(x); x.enhanced.motionBlur = true; }, 3f));
                Pair("chromatic", baseShot, Shot(x => { PostBase(x); x.enhanced.chromaticAberration = true; }));
                Pair("enhanced_defaults", original, Shot(x => { Original(x); x.lighting = LightingPreset.Enhanced; }));
                var origDash = Shot(x => Original(x, HudMode.Original));
                Pair("cockpit_enhanced_defaults", origDash, Shot(x => { Original(x, HudMode.Original); x.lighting = LightingPreset.Enhanced; }));
                Pair("crt", original, Shot(x => { Original(x); x.display = DisplayFilter.CRT; }));
                Pair("vga", original, Shot(x => { Original(x); x.display = DisplayFilter.VGA; }));
                Pair("cockpit_crt", origDash, Shot(x => { Original(x, HudMode.Original); x.display = DisplayFilter.CRT; }));
                Pair("cockpit_vga", origDash, Shot(x => { Original(x, HudMode.Original); x.display = DisplayFilter.VGA; }));
                var again = Shot(x => Original(x));
                double diff = original.GetPixels32().Zip(again.GetPixels32(), (a, b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b)).Sum(v => (double)v);
                log.AppendLine($"Original before vs after the whole run: summed abs diff {diff} (0 = Original restored exactly)");
                if (diff > W * H * 0.05) { pass = false; log.AppendLine("FAIL: Original changed after toggling Enhanced/filters"); }
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            Close(r);
            TrafficTest.Finish(log, pass);
        }

        // ---------- Perf ----------
        /// <summary>-executeMethod Quarantine.Editor.EnhancedTest.PerfBatch -out file.txt [-frames 120] [-dataPath dir]</summary>
        public static void PerfBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            Rig r = null;
            try
            {
                string outPath = BatchArgs.Get("-out") ?? throw new ArgumentException("pass -out <file.txt>");
                int frames = int.Parse(BatchArgs.Get("-frames") ?? "120");
                const int W = 2560, H = 1440;
                r = Open();
                var cases = new List<(string, Action<GameSettings>)>
                {
                    ("Original", x => Original(x)),
                    ("Enhanced (all defaults)", x => { Original(x); x.lighting = LightingPreset.Enhanced; }),
                    ("Enhanced, every effect off", PostBase),
                    ("  + tonemap ACES", x => { PostBase(x); x.enhanced.tonemap = Tonemap.ACES; }),
                    ("  + grade Neon noir", x => { PostBase(x); x.enhanced.grade = ColorGrade.NeonNoir; }),
                    ("  + bloom", x => { PostBase(x); x.enhanced.bloom = true; }),
                    ("  + SSAO", x => { PostBase(x); x.enhanced.ssao = true; }),
                    ("  + vignette", x => { PostBase(x); x.enhanced.vignette = true; }),
                    ("  + film grain", x => { PostBase(x); x.enhanced.filmGrain = true; }),
                    ("  + motion blur", x => { PostBase(x); x.enhanced.motionBlur = true; }),
                    ("  + chromatic aberration", x => { PostBase(x); x.enhanced.chromaticAberration = true; }),
                    ("  + STP at render scale 0.67", x => { PostBase(x); x.renderScale = 0.67f; }),
                    ("Original + CRT", x => { Original(x); x.display = DisplayFilter.CRT; }),
                    ("Original + VGA", x => { Original(x); x.display = DisplayFilter.VGA; }),
                };
                log.AppendLine($"Quarantine 10b post perf {DateTime.Now:yyyy-MM-dd HH:mm}, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), {W}x{H} MSAA 4x, KCITY spawn (clean HUD), {frames} frames");
                log.AppendLine("Method: DistrictImporter.BenchmarkBatch's (Camera.Render into the RT, Blit to 1x1, AsyncGPUReadback.WaitForCompletion).");
                log.AppendLine($"{"case",-32} {"ms avg",7} {"ms max",7} {"fps",6}");
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                var tiny = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32);
                var cam = r.rig.cam;
                foreach (var (name, set) in cases)
                {
                    r.s.renderScale = 1;
                    set(r.s);
                    r.s.Apply(cam);
                    cam.targetTexture = rt;
                    r.rig.PlaceCamera();
                    double sum = 0, max = 0;
                    for (int f = -5; f < frames; f++)
                    {
                        var sw = Stopwatch.StartNew();
                        cam.Render();
                        Graphics.Blit(rt, tiny);
                        AsyncGPUReadback.Request(tiny).WaitForCompletion();
                        double ms = sw.Elapsed.TotalMilliseconds;
                        if (f >= 0) { sum += ms; max = Math.Max(max, ms); }
                    }
                    double avg = sum / frames;
                    log.AppendLine($"{name,-32} {avg,7:0.00} {max,7:0.00} {1000 / avg,6:0}");
                }
                cam.targetTexture = null;
                rt.Release(); tiny.Release();
                r.s.renderScale = 1;
                File.WriteAllText(outPath, log.ToString());
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            Close(r);
            TrafficTest.Finish(log, pass);
        }

        // ---------- Menu benchmark (S10b-T05) ----------
        /// <summary>-executeMethod Quarantine.Editor.EnhancedTest.MenuBenchmarkBatch -out file.txt [-dataPath dir] (with graphics):
        /// play mode in KCITY, Enhanced, then the menu's Run benchmark path (PlayerUI.RunBenchmark, 4 s) must finish with a
        /// summary on screen and append its report to the output file.</summary>
        public static void MenuBenchmarkBatch()
        {
            string data = BatchArgs.Get("-dataPath");
            if (!string.IsNullOrEmpty(data)) Environment.SetEnvironmentVariable(GameData.EnvVar, data);
            SessionState.SetString(MenuBenchHook.Key, Path.GetFullPath(BatchArgs.Get("-out") ?? "menu_benchmark.txt"));
            EditorSceneManager.OpenScene(DistrictImporter.ScenePath("KCITY"), OpenSceneMode.Single);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoad]
        static class MenuBenchHook
        {
            public const string Key = "Quarantine.MenuBenchTest";
            static BenchmarkRunner runner;
            static double start;

            static MenuBenchHook()
            {
                if (SessionState.GetString(Key, "") == "") return;
                EditorApplication.update += Step;
            }

            static void Step()
            {
                if (!EditorApplication.isPlaying) return;
                if (EditorApplication.isPaused) { Debug.Log("Quarantine menu benchmark: play mode was paused, resuming"); EditorApplication.isPaused = false; }
                string outPath = SessionState.GetString(Key, "");
                if (start == 0) start = EditorApplication.timeSinceStartup;
                double t = EditorApplication.timeSinceStartup - start;
                var ui = Object.FindAnyObjectByType<PlayerUI>();
                if (runner == null && ui != null && t > 1)
                {
                    ui.rig.Settings.prefix = TestPrefix; // never saved by the run, but keep it off the user's key anyway
                    ui.rig.Settings.lighting = LightingPreset.Enhanced;
                    ui.rig.ApplySettings();
                    ui.rig.MenuOpen = true;
                    if (File.Exists(outPath)) File.Delete(outPath);
                    runner = ui.RunBenchmark(4f, 1f);
                    runner.outPath = outPath; // the usual file would be UnityProject/benchmark.txt in the editor
                }
                bool done = runner != null && runner.Summary != null;
                if (!done && t < 60) return;
                string report = File.Exists(outPath) ? File.ReadAllText(outPath) : "";
                string label = ui != null ? ui.GetComponent<UIDocument>().rootVisualElement.Q<Label>("benchmark-result")?.text : null;
                bool pass = done && report.Contains("1% low") && report.Contains("visual mode Enhanced") && label != null && label.Contains("fps avg") && ui.rig.MenuOpen == false;
                Debug.Log($"MENU BENCHMARK {(pass ? "PASS" : "FAIL")} after {t:0.0} s (frame {Time.frameCount}, unscaled {Time.unscaledTime:0.0} s, runner {(runner != null ? (runner.enabled ? "enabled" : "disabled") : "null")})\nlabel: {label}\nreport:\n{report}");
                SessionState.EraseString(Key);
                EditorApplication.isPlaying = false;
                EditorApplication.Exit(pass ? 0 : 1);
            }
        }

        // ---------- Settings ----------
        /// <summary>-executeMethod Quarantine.Editor.EnhancedTest.SettingsBatch [-dataPath dir]: every EnhancedSettings field
        /// (by reflection, so new fields are covered) + Visual Mode + display filter survive Save/Load under a test prefix; then
        /// checks Original really turns everything off.</summary>
        public static void SettingsBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            Rig r = null;
            try
            {
                PlayerPrefs.DeleteKey(TestPrefix + "Settings");
                var s = new GameSettings { prefix = TestPrefix, lighting = LightingPreset.Enhanced, display = DisplayFilter.VGA };
                var defaults = new EnhancedSettings();
                foreach (var f in typeof(EnhancedSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    object v = f.GetValue(defaults), nv;
                    if (f.FieldType == typeof(bool)) nv = !(bool)v;
                    else if (f.FieldType == typeof(float)) nv = (float)v + 0.25f;
                    else if (f.FieldType.IsEnum) { var vals = Enum.GetValues(f.FieldType); nv = vals.GetValue((Array.IndexOf(vals, v) + 1) % vals.Length); }
                    else throw new NotSupportedException($"EnhancedSettings.{f.Name}: {f.FieldType} not covered by SettingsBatch");
                    f.SetValue(s.enhanced, nv);
                }
                s.Save();
                var back = GameSettings.Load(TestPrefix);
                foreach (var f in typeof(EnhancedSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    bool ok = Equals(f.GetValue(s.enhanced), f.GetValue(back.enhanced)) && !Equals(f.GetValue(back.enhanced), f.GetValue(defaults));
                    log.AppendLine($"{(ok ? "ok  " : "FAIL")} enhanced.{f.Name} = {f.GetValue(back.enhanced)} (default {f.GetValue(defaults)})");
                    pass &= ok;
                }
                bool top = back.lighting == LightingPreset.Enhanced && back.display == DisplayFilter.VGA;
                log.AppendLine($"{(top ? "ok  " : "FAIL")} lighting {back.lighting}, display {back.display}");
                pass &= top;
                PlayerPrefs.DeleteKey(TestPrefix + "Settings");
                PlayerPrefs.Save();
                log.AppendLine($"test key removed: {!PlayerPrefs.HasKey(TestPrefix + "Settings")}");

                // VGA LUT: black/white/red palette; mid grey goes to white or black, orange-red to red.
                var lut = PostFx.BuildPaletteLut(new byte[] { 0, 0, 0, 255, 255, 255, 200, 0, 0 });
                int N = PostFx.LutSize;
                Color32 At(int r, int g, int b) => lut.GetPixels32()[(b * N + g) * N + r];
                bool lutOk = At(0, 0, 0).r == 0 && At(N - 1, N - 1, N - 1).g == 255 && At(N - 1, 10, 0).r == 200 && At(N - 1, 10, 0).g == 0;
                log.AppendLine($"{(lutOk ? "ok  " : "FAIL")} VGA palette LUT nearest colours");
                pass &= lutOk;
                Object.DestroyImmediate(lut);

                // Live state per mode.
                r = Open();
                var cam = r.rig.cam;
                bool SsaoActive() => ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).rendererDataList.ToArray()
                    .SelectMany(d => d.rendererFeatures).OfType<ScreenSpaceAmbientOcclusion>().Any(f => f.isActive);
                Original(r.s); r.s.Apply(cam);
                bool offOk = !cam.GetUniversalAdditionalCameraData().renderPostProcessing && !cam.allowHDR && !PostFx.Volume.enabled && !SsaoActive() && RetroFeature.Filter == DisplayFilter.None;
                log.AppendLine($"{(offOk ? "ok  " : "FAIL")} Original: post {cam.GetUniversalAdditionalCameraData().renderPostProcessing}, HDR {cam.allowHDR}, volume {PostFx.Volume.enabled}, SSAO {SsaoActive()}, filter {RetroFeature.Filter}");
                r.s.lighting = LightingPreset.Enhanced; r.s.renderScale = 0.5f; r.s.Apply(cam);
                var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                bool onOk = cam.GetUniversalAdditionalCameraData().renderPostProcessing && cam.allowHDR && PostFx.Volume.enabled && SsaoActive() && urp.upscalingFilter == UpscalingFilterSelection.STP;
                log.AppendLine($"{(onOk ? "ok  " : "FAIL")} Enhanced: post, HDR, volume, SSAO on; scale 0.5 upscaler {urp.upscalingFilter} on '{urp.name}'");
                r.s.renderScale = 1; r.s.Apply(cam);
                bool scaleOk = urp.upscalingFilter == UpscalingFilterSelection.Auto;
                log.AppendLine($"{(scaleOk ? "ok  " : "FAIL")} Enhanced at scale 1: upscaler {urp.upscalingFilter}");
                pass &= offOk && onOk && scaleOk;
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            Close(r);
            TrafficTest.Finish(log, pass);
        }
    }
}
